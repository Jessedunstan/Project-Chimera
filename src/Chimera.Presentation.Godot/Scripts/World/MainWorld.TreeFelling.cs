using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels.Mobile;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Physical tree felling (Core: <see cref="TreeFellingEngine"/>). The Hero chops natural tree wood: the worker carves a
/// notch at the struck point and the structural rule decides when the tree falls. The fall steps on the worker; the
/// main thread draws the falling body from the published pose and plays the splash when it lands in water.
/// </summary>
public partial class MainWorld
{
    /// <summary>One Hero strike on natural tree wood: the cell, the hit point in the cell (0..1) and the face normal.</summary>
    private readonly record struct TreeChopRequest(int X, int Y, int Z, SVector3 LocalHit, SVector3 FaceNormal, StrikerGeometry Striker);

    /// <summary>Worker -> main thread: a fall started or a fall landed.</summary>
    private readonly record struct TreeFellEvent(bool Landed, int Serial, float MassKg, int BodyVoxels, SVector3 Pivot, SVector3 Direction,
        float FallSeconds, int LandedVoxels, int PiledMicroVoxels, int FluidCellsEntered, float FluidMovedM3, float FluidNotMovedM3,
        SVector3 SplashPoint, float SplashEnergyJoules, float UnplacedMassKg, bool HeroHit);

    private TreeFellingEngine? _treeFelling;                                   // simulation worker only
    private readonly ConcurrentQueue<TreeChopRequest> _pendingTreeChops = new();
    private readonly ConcurrentQueue<TreeFellEvent> _treeFellEvents = new();
    private readonly ConcurrentQueue<TreeFellEvent> _treeFellProofEvents = new(); // a copy for the tree fall proof
    private readonly PublishedValue<TreeFallPose> _publishedTreeFallPose = new();
    private readonly PublishedValue<TreeChopOutcome> _publishedTreeChop = new();
    private volatile MobileVoxelPlatform? _treeFallBodyHandoff;                // worker sets it at fall start; the main thread owns its pose
    private int _treeFallSerialSeen;                                           // worker
    private bool _treeFallHeroHit;                                             // worker
    private volatile int _treeChopCount;                                       // worker writes; proof reads
    private MobileVoxelPlatform? _treeFallBodyShown;                           // main thread
    private MobileVoxelPlatformPresenter? _treeFallPresenter;                  // main thread

    /// <summary>Simulation worker, each tick: applies queued chops, then steps a running fall.</summary>
    private void StepTreeFelling()
    {
        _treeFelling ??= new TreeFellingEngine(TreeFellingSettings.FromBank(_commandLineSliderBank));
        var engine = _treeFelling;
        while (_pendingTreeChops.TryDequeue(out var c))
        {
            TreeChopOutcome outcome = engine.Chop(_voxelWorld, _microBrickPool, c.X, c.Y, c.Z, c.LocalHit, c.FaceNormal, c.Striker);
            if (!outcome.IsTreeWood) continue;
            _treeChopCount++;
            _publishedTreeChop.Publish(in outcome);
            if (outcome.MicroVoxelsCut > 0) _needsRemesh = true;
            var s = outcome.Section;
            _lastMiningFeedback = outcome.Deflected
                ? "[TREE] The blade glances off the wood: no cut."
                : $"[TREE] Cut {outcome.MicroVoxelsCut} micro-voxels ({outcome.ChipMassKg:F2} kg chips) | section {s.State}: tension {s.TensionStressPa / 1e6f:F1}/{s.TensileFracturePa / 1e6f:F0} MPa, compression {s.CompressionStressPa / 1e6f:F1}/{s.CompressiveFracturePa / 1e6f:F0} MPa, {s.BodyMassKg:F0} kg above";
        }

        if (!engine.IsFalling) return;
        if (engine.FallSerial != _treeFallSerialSeen)
        {
            _treeFallSerialSeen = engine.FallSerial;
            _treeFallHeroHit = false;
            _treeFallBodyHandoff = engine.FallPlatform;
            _treesFelledCount++;
            _needsRemesh = true; // the body left the grid
            var start = new TreeFellEvent(false, engine.FallSerial, engine.FallStartMassKg, engine.BodyVoxelCount, engine.FallPivot, engine.FallDirection, 0f, 0, 0, 0, 0f, 0f, default, 0f, 0f, false);
            _treeFellEvents.Enqueue(start);
            _treeFellProofEvents.Enqueue(start);
        }

        SVector3 heroFeet, heroHalf;
        bool grounded;
        lock (_heroInputLock)
        {
            heroFeet = _heroKinematicBody.Position;
            heroHalf = _heroKinematicBody.HalfExtents;
            grounded = _heroKinematicBody.IsGrounded;
        }
        Chimera.Core.Physics.Aabb hero = Chimera.Core.Physics.Aabb.FromFeetCenter(heroFeet, heroHalf);
        TreeFallTick tick = engine.Step(_voxelWorld, _microBrickPool, hero.Min, hero.Max);
        if (tick.BodyHit)
        {
            // The falling voxel is the striker; a Hero on the ground is pinned under it (the existing strike path).
            ulong seed = _config.Seed ^ ((ulong)engine.FallSerial * 0x9E3779B97F4A7C15UL);
            Chimera.Core.Micro.Fantasy.PlayerBodyKind body = StrikePlayerBody(in tick.BodyHitStriker, seed, grounded, out AnatomicalStrikeReport report); // a free spirit is not hit
            _treeFallHeroHit = true;
            _lastMiningFeedback = $"[TREE] The falling tree hits you ({tick.BodyHitStriker.MassKg:F0} kg at {tick.BodyHitStriker.VelocityMs:F1} m/s) -> {report.Part}, {report.DamageApplied:F1} damage | {PlayerBodyName(body)} Health: {PlayerBodyHealthOnWorker(body).GetOverallHealthFraction():P0}";
        }
        _publishedTreeFallPose.Publish(engine.Pose());
        if (tick.Landed)
        {
            _needsRemesh = true;
            var landed = new TreeFellEvent(true, engine.FallSerial, engine.FallLandedMassKg, engine.BodyVoxelCount, engine.FallPivot, engine.FallDirection, tick.FallSeconds,
                tick.LandedVoxels, tick.PiledMicroVoxels, tick.FluidCellsEntered, tick.FluidVolumeMovedM3, tick.FluidVolumeNotMovedM3, tick.SplashPoint, tick.SplashEnergyJoules,
                engine.FallUnplacedMassKg, _treeFallHeroHit);
            _treeFellEvents.Enqueue(landed);
            _treeFellProofEvents.Enqueue(landed);
        }
    }

    /// <summary>Simulation worker, in the crab step: a crab deck that the world blocks pushes the tree in its way.</summary>
    private void PushTreeWithCrab(GiantCrabWalker crab)
    {
        if (!crab.Blocked || crab.LastBlockReason != CrabBlockReason.DeckOverlap || crab.BlockedTicks != 1) return; // once per contact
        _treeFelling ??= new TreeFellingEngine(TreeFellingSettings.FromBank(_commandLineSliderBank));
        var forward = new SVector3(MathF.Sin(crab.Heading), 0f, MathF.Cos(crab.Heading));
        TreeSectionVerdict verdict = _treeFelling.PushByPlatform(_voxelWorld, _microBrickPool, crab.Deck, forward * crab.Speed);
        if (verdict.State == TreeSectionState.NotEvaluated) return;
        GD.Print($"[TreeFelling] Crab push ({crab.Deck.MassKg:F0} kg at {crab.Speed:F2} m/s): {verdict.State}, tension {verdict.TensionStressPa / 1e6f:F1}/{verdict.TensileFracturePa / 1e6f:F0} MPa, {verdict.BodyMassKg:F0} kg tree.");
    }

    /// <summary>
    /// Self-test: the game settings and the Hero battleaxe chop a scratch oak (not the live world). The struck cell must
    /// show a gouge, and the wood mass before must equal the trunk plus the chip piles after.
    /// </summary>
    private (bool Pass, string Detail) RunTreeGougeSelfCheck()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var pool = new Chimera.Core.Voxels.CopyOnWriteMicroBrickPool();
        for (int x = -3; x <= 3; x++)
            for (int z = -3; z <= 3; z++)
                world.SetVoxel(x, 0, z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockGranite));
        for (int y = 1; y <= 4; y++) world.SetVoxel(0, y, 0, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.WoodOak));
        StrikerGeometry axe;
        lock (_hotbarLock) axe = _hotbarSlots[3].CurrentGeometry;
        var engine = new TreeFellingEngine(TreeFellingSettings.FromBank(_commandLineSliderBank));
        double before = ScratchWoodMass(world, pool);
        int cut = 0;
        const int strikes = 12;
        for (int i = 0; i < strikes; i++) cut += engine.Chop(world, pool, 0, 1, 0, new SVector3(1f, 0.4f, 0.5f), SVector3.UnitX, axe).MicroVoxelsCut;
        double after = ScratchWoodMass(world, pool);
        bool gouge = pool.TryGetBrick(0, 1, 0, out var brick, out _) && brick.PopCount() < TreeChopEngine.SubVoxelsPerCell && world.GetVoxel(0, 1, 0).IsMicroCarved;
        bool conserved = Math.Abs(before - after) < 1e-6 * before;
        return (cut > 0 && gouge && conserved, $"{strikes} strikes with the battleaxe ({axe.MassKg:F1} kg, {axe.VelocityMs:F1} m/s) cut {cut} micro-voxels; gouge {gouge}; wood mass {before:F3} kg before, {after:F3} kg after (trunk + chip piles)");
    }

    private static double ScratchWoodMass(Chimera.Core.Voxels.VoxelWorld world, Chimera.Core.Voxels.CopyOnWriteMicroBrickPool pool)
    {
        double m = 0;
        for (int x = -3; x <= 3; x++)
            for (int y = 1; y <= 6; y++)
                for (int z = -3; z <= 3; z++)
                {
                    var v = world.GetVoxel(x, y, z);
                    if (pool.TryGetBrick(x, y, z, out var brick, out var pileMaterial)) m += brick.PopCount() * TreeChopEngine.MicroVoxelMassKg(v.IsAir ? pileMaterial : v.Material);
                    else if (v.IsSolid && MaterialRegistry.IsWood(v.Material)) m += MaterialRegistry.GetProperties(v.Material).SolidDensity;
                }
        return m;
    }

    /// <summary>Main thread, each frame: draws the falling body and reports starts and landings.</summary>
    private void UpdateTreeFallPresentation()
    {
        MobileVoxelPlatform? body = _treeFallBodyHandoff;
        if (body != null && !ReferenceEquals(body, _treeFallBodyShown))
        {
            _treeFallPresenter?.QueueFree();
            _treeFallPresenter = new MobileVoxelPlatformPresenter { Name = "FallingTreePresenter" };
            AddChild(_treeFallPresenter);
            _treeFallPresenter.Initialize(body, _voxelPresentation.TerrainMaterial, legCount: 0, legLength: 1f);
            _treeFallBodyShown = body;
        }
        if (_treeFallPresenter != null && _treeFallBodyShown != null && _publishedTreeFallPose.TryRead(out TreeFallPose pose))
        {
            bool show = pose.Active && pose.Serial > 0;
            if (show)
            {
                _treeFallBodyShown.Position = pose.Position;
                _treeFallBodyShown.Orientation = pose.Orientation;
                _treeFallPresenter.UpdateDeck();
            }
            _treeFallPresenter.Visible = show;
        }

        while (_treeFellEvents.TryDequeue(out TreeFellEvent e))
        {
            if (!e.Landed)
            {
                GD.Print($"[TreeFelling] Fall {e.Serial} starts: {e.BodyVoxels} voxels, {e.MassKg:F0} kg, hinge ({e.Pivot.X:F2}, {e.Pivot.Y:F2}, {e.Pivot.Z:F2}), toward ({e.Direction.X:F2}, {e.Direction.Z:F2}).");
                _commandChat?.AddLogMessage($"[color=#a5d6a7]🌲 TIMBER! {e.MassKg:F0} kg of tree falls.[/color]");
                continue;
            }
            GD.Print($"[TreeFelling] Fall {e.Serial} landed after {e.FallSeconds:F2} s: {e.LandedVoxels} voxels, {e.PiledMicroVoxels} micro-voxels in piles, {e.MassKg:F0} kg placed, {e.UnplacedMassKg:F1} kg unplaced, {e.FluidCellsEntered} water cells entered ({e.FluidMovedM3:F2} m3 moved, {e.FluidNotMovedM3:F2} m3 not moved), splash {e.SplashEnergyJoules:F0} J, Hero hit {e.HeroHit}.");
            if (e.SplashEnergyJoules > 0f)
            {
                float full = _commandLineSliderBank.GetSliderValue(SliderId.TreeSplashFullEnergyJoules);
                TriggerFluidSplash(e.SplashPoint, inMagma: false, size01: Math.Clamp(e.SplashEnergyJoules / full, 0f, 1f));
            }
        }
    }

    private void UpdateMicroVoxelForestPresentation(float dt)
    {
        if (_microVoxelForestPresenter == null) return;
        if (_orographicWeatherEngine != null && _cameraController != null)
        {
            var hPos = _cameraController.HeroPosition;
            Vector2 wind = new Vector2(4.2f, 1.4f);
            lock (_orographicWeatherLock)
            {
                int ox = Math.Clamp((int)MathF.Floor(hPos.X / Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimX / 2), 0, _orographicWeatherEngine.DimX - 1);
                int oy = Math.Clamp((int)MathF.Floor(hPos.Y / Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine.CellHeightM), 0, _orographicWeatherEngine.DimY - 1);
                int oz = Math.Clamp((int)MathF.Floor(hPos.Z / Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimZ / 2), 0, _orographicWeatherEngine.DimZ - 1);
                ref readonly var cell = ref _orographicWeatherEngine.GetCell(ox, oy, oz);
                float speedSq = (cell.WindVelocity.X * cell.WindVelocity.X) + (cell.WindVelocity.Z * cell.WindVelocity.Z);
                if (speedSq > 0.04f)
                {
                    wind = new Vector2(cell.WindVelocity.X, cell.WindVelocity.Z);
                }
            }
            _microVoxelForestPresenter.SetWindVelocity(wind);
        }
        _microVoxelForestPresenter.UpdateFrame(dt, _currentSliceY);
    }
}
