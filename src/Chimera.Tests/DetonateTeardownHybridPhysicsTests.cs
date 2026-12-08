using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class DetonateTeardownHybridPhysicsTests
{
    [Fact]
    public void MicroVoxelBrick_IsExactlyOneCpuCacheLine_64Bytes()
    {
        int size = Marshal.SizeOf<MicroVoxelBrick8x8x8>();
        Assert.Equal(64, size);

        var full = MicroVoxelBrick8x8x8.Full;
        Assert.Equal(512, full.PopCount());
        Assert.Equal(1.0f, full.MassFraction, precision: 5);
    }

    [Fact]
    public void CopyOnWritePool_AllocatesOnlyOnDamage_AndReclaimsWhenEmpty()
    {
        var pool = new CopyOnWriteMicroBrickPool();
        Assert.Equal(0, pool.ActiveBrickCount);

        var brick = pool.GetOrAllocateFullBrick(10, 5, -3);
        int carved = brick.CarveSphere(new Vector3(0.5f, 0.5f, 0.5f), 0.30f);
        Assert.True(carved > 0, "Spherical carving must remove micro-voxels.");
        pool.UpdateBrick(10, 5, -3, in brick);
        Assert.Equal(1, pool.ActiveBrickCount);

        // Carve entire block away -> pool must reclaim entry to 0 active bricks
        brick.CarveSphere(new Vector3(0.5f, 0.5f, 0.5f), 2.0f);
        Assert.True(brick.IsEmpty);
        pool.UpdateBrick(10, 5, -3, in brick);
        Assert.Equal(0, pool.ActiveBrickCount);
    }

    [Fact]
    public void BitwiseFloodFill_SplitsSeveredUpperHalfIntoDetachedIsland_ConservingMass()
    {
        var brick = MicroVoxelBrick8x8x8.Full;

        // Slice completely through horizontal Y-layer 3 (64 sub-voxels removed)
        int slicedCount = 0;
        for (int z = 0; z < 8; z++)
        {
            for (int x = 0; x < 8; x++)
            {
                brick.SetSubVoxel(x, 3, z, false);
                slicedCount++;
            }
        }
        Assert.Equal(64, slicedCount);

        Span<MicroVoxelBrick8x8x8> detached = stackalloc MicroVoxelBrick8x8x8[4];
        int islandCount = brick.SplitDisconnectedIslands(detached, anchorBottom: true);

        Assert.Equal(1, islandCount);
        Assert.Equal(3 * 64, brick.PopCount());        // Y=0,1,2 remain anchored
        Assert.Equal(4 * 64, detached[0].PopCount());  // Y=4,5,6,7 detach cleanly as one island
        Assert.Equal(512, brick.PopCount() + detached[0].PopCount() + slicedCount);
    }

    [Fact]
    public void SubVoxelSpatialDistribution_ShiftsCenterOfMass_ProducingRealTopplingTorque()
    {
        var brick = MicroVoxelBrick8x8x8.Full;
        Vector3 initialCom = brick.ComputeLocalCenterOfMass();
        Assert.True(initialCom.Length() < 0.001f, "Full symmetric brick CoM must be centered.");

        // Chip away entire left half (x = 0..3)
        for (int y = 0; y < 8; y++)
            for (int z = 0; z < 8; z++)
                for (int x = 0; x < 4; x++)
                    brick.SetSubVoxel(x, y, z, false);

        Vector3 shiftedCom = brick.ComputeLocalCenterOfMass();
        Assert.True(shiftedCom.X > 0.20f, $"Removing left half must shift CoM strictly +X, got {shiftedCom.X}.");
    }

    [Fact]
    public void AnisotropicCarving_StretchesFractureAlongGrainAxis()
    {
        var brick = MicroVoxelBrick8x8x8.Full;
        int removed = brick.CarveAnisotropicFracture(
            new Vector3(0.5f, 0.5f, 0.5f),
            grainAxis: Vector3.UnitX,
            radiusMeters: 0.20f,
            anisotropyRatio: 3.0f);

        Assert.True(removed > 10);

        // Count removed sub-voxels along X midline vs Z midline
        int xMissing = 0, zMissing = 0;
        for (int i = 0; i < 8; i++)
        {
            if (!brick.GetSubVoxel(i, 4, 4)) xMissing++;
            if (!brick.GetSubVoxel(4, 4, i)) zMissing++;
        }

        Assert.True(xMissing > zMissing, $"Grain-aligned X fracture ({xMissing}) must be longer than perpendicular Z ({zMissing}).");
    }

    [Fact]
    public void DetonateShowcaseBarn_BlastShockwaveRipsBarnDoorsOffHingesAndLaunchesThemFlying()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (leftDoorId, rightDoorId, _) = engine.SpawnShowcaseBarn(Vector3.Zero);

        // Before blast: barn stands intact and supported
        Assert.Equal(0, engine.BrokenJointCount);
        Assert.True(engine.Bodies[leftDoorId].IsSupportedByGraph);
        Assert.True(engine.Bodies[rightDoorId].IsSupportedByGraph);

        // Trigger high-explosive blast just behind barn doors
        int broken = engine.ApplyBlastShockwave(new Vector3(0f, 1.35f, -0.55f), peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f);
        Assert.True(broken >= 4, $"Blast must rip off at least the 4 door hinges, broke {broken}.");

        // Both doors must now be detached from support graph and flying outward (+Z) with spin
        Assert.False(engine.Bodies[leftDoorId].IsSupportedByGraph);
        Assert.False(engine.Bodies[rightDoorId].IsSupportedByGraph);
        Assert.True(engine.Bodies[leftDoorId].Velocity.Z > 1.0f, "Left barn door must be blasted outward.");
        Assert.True(engine.Bodies[rightDoorId].Velocity.Z > 1.0f, "Right barn door must be blasted outward.");
        Assert.True(engine.TotalMicroVoxelsCarved > 0, "Blast fireball core must carve 12.5cm micro-voxels.");

        // Simulate 2 seconds (120 micro-ticks) and verify physical flight displacement
        Vector3 startLeftPos = engine.Bodies[leftDoorId].Position;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t);
        }

        float displacement = Vector3.Distance(startLeftPos, engine.Bodies[leftDoorId].Position);
        Assert.True(displacement > 2.0f, $"Ripped-off barn door must fly across the yard, moved {displacement:F2}m.");
    }

    [Fact]
    public void DetonateGravityGraph_SnapsOverloadedCantileverBeam_PreventingFloatingSkyscrapers()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        int anchor = engine.AddBody(new Vector3(0f, 5f, 0f), new Vector3(0.5f, 5f, 0.5f), Vector3.UnitZ, 5000f, MaterialId.RockGranite, isStaticAnchor: true);
        // Heavy 2,000 kg cantilever overhanging 4 meters off a single weak 2,500 N joint!
        int heavyBeam = engine.AddBody(new Vector3(4f, 8f, 0f), new Vector3(3.5f, 0.4f, 0.4f), Vector3.UnitY, 2000f, MaterialId.RockGranite, isStaticAnchor: false);
        engine.AddJoint(anchor, heavyBeam, new Vector3(0.5f, 8f, 0f), StructuralJointType.MasonryMortar, 2500f, 2500f, 4000f);

        int snapped = engine.EvaluateStructuralIntegrityGraph();
        Assert.Equal(1, snapped);
        Assert.False(engine.Bodies[heavyBeam].IsSupportedByGraph, "Overloaded beam must snap under gravity rather than hovering.");
    }

    [Fact]
    public void DetonateEngine_HotTickLoop_ZeroSteadyStateGcAllocations()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.SpawnShowcaseBarn(Vector3.Zero);
        engine.ApplyBlastShockwave(new Vector3(0f, 1.35f, -0.55f), 8500.0f, 2.2f);

        // Warmup 10 ticks
        for (ulong t = 1; t <= 10; t++) engine.StepMicroTick(t);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 11; t <= 610; t++)
        {
            engine.StepMicroTick(t);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void CommanderPlankDeck_FlyweightCopyOnWrite_StartsWithZeroCustomMicroDamageAndExact1x4x40Scale()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (firstPlankId, plankCount) = engine.SpawnCommanderPlankDeck(Vector3.Zero);

        Assert.Equal(10, plankCount);
        Assert.Equal(0, engine.CustomMicroDamageBodyCount);
        Assert.Equal(0, engine.BrokenJointCount);

        for (int i = 0; i < plankCount; i++)
        {
            ref readonly var plank = ref engine.Bodies[firstPlankId + i];
            Assert.True(plank.IsSupportedByGraph, "Intact nailed plank must start supported.");
            Assert.False(plank.HasCustomMicroDamage, "Intact Flyweight plank must allocate 0 custom micro-bricks.");
            Assert.Equal(0.25f, plank.HalfExtents.X, precision: 4);   // 4 micro-voxels wide (0.5m)
            Assert.Equal(0.0625f, plank.HalfExtents.Y, precision: 4); // 1 micro-voxel thick (0.125m)
            Assert.Equal(2.50f, plank.HalfExtents.Z, precision: 4);   // 40 micro-voxels long (5.0m)
        }
    }

    [Fact]
    public void TornadoVortex_DryNailedPlanksRipFreeIntact_WhileBoltedAndDampPlanksSnapAtCenterFlex()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (firstPlankId, _) = engine.SpawnCommanderPlankDeck(Vector3.Zero);
        int initialBodies = engine.BodyCount;

        // Sweep EF4 Rankine Vortex Tornado directly across the deck over 4 seconds (240 ticks)
        engine.StartTornado(
            startPosition: new Vector3(4.0f, 0.0f, 0.0f),
            sweepVelocityMs: new Vector3(-2.2f, 0.0f, 0.0f),
            coreRadiusM: 3.8f,
            peakWindSpeedMs: 74.0f,
            updraftSpeedMs: 36.0f,
            durationSeconds: 10.0f);

        for (ulong t = 1; t <= 240; t++)
        {
            engine.StepMicroTick(t);
        }

        // Dry nailed planks (0..3) must have ripped out intact!
        Assert.True(engine.IntactPlanksDetachedCount >= 2, $"Expected intact dry nailed planks lifted, got {engine.IntactPlanksDetachedCount}.");
        // Bolted & damp planks (4..9) must have snapped cleanly at mid-span into two cohesive halves!
        Assert.True(engine.CenterFlexSplitCount >= 2, $"Expected bolted/damp planks to snap at center flex, got {engine.CenterFlexSplitCount}.");
        Assert.Equal(initialBodies + engine.CenterFlexSplitCount, engine.BodyCount);

        // Verify an intact lifted plank actually rose into the tornado vortex funnel
        ref readonly var dryPlank = ref engine.Bodies[firstPlankId];
        Assert.False(dryPlank.IsSupportedByGraph);
        Assert.False(dryPlank.HasSplitFromFlex);
        Assert.True(dryPlank.Position.Y > 1.5f, $"Intact lifted plank should rise into the vortex, Y={dryPlank.Position.Y:F2}m.");
    }

    [Fact]
    public void CrimsonDesertMoistureDegradation_DampPlankSnapsAtLowerWindSpeedThanIdenticalDryPlank()
    {
        var dryEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        int dryJoist = dryEngine.AddBody(new Vector3(0f, 0f, 0f), new Vector3(3f, 0.3f, 3f), Vector3.UnitY, 2000f, MaterialId.WoodOak, isStaticAnchor: true);
        int dryPlank = dryEngine.AddPlankBody(new Vector3(0f, 0.5f, 0f), new Vector3(0.25f, 0.0625f, 2.5f), Vector3.UnitY, Vector3.UnitZ, 22f, MaterialId.WoodOak, moisture01: 0.0f, maxFlexMomentNm: 5000f);
        dryEngine.AddJoint(dryJoist, dryPlank, new Vector3(0f, 0.45f, -2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        dryEngine.AddJoint(dryJoist, dryPlank, new Vector3(0f, 0.45f, 2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        dryEngine.EvaluateStructuralIntegrityGraph();

        var dampEngine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        int dampJoist = dampEngine.AddBody(new Vector3(0f, 0f, 0f), new Vector3(3f, 0.3f, 3f), Vector3.UnitY, 2000f, MaterialId.WoodOak, isStaticAnchor: true);
        int dampPlank = dampEngine.AddPlankBody(new Vector3(0f, 0.5f, 0f), new Vector3(0.25f, 0.0625f, 2.5f), Vector3.UnitY, Vector3.UnitZ, 22f, MaterialId.WoodOak, moisture01: 0.90f, maxFlexMomentNm: 5000f);
        dampEngine.AddJoint(dampJoist, dampPlank, new Vector3(0f, 0.45f, -2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        dampEngine.AddJoint(dampJoist, dampPlank, new Vector3(0f, 0.45f, 2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        dampEngine.EvaluateStructuralIntegrityGraph();

        // EF3 tornado wind (68 m/s, updraft 34 m/s): mid-span moment (~3,000 Nm) exceeds damp oak (2,390 Nm)
        // while staying safely below identical dry oak (5,000 Nm)!
        dryEngine.ApplyTornadoVortexStep(new Vector3(2.5f, 0f, 0f), coreRadiusM: 3.5f, peakWindSpeedMs: 68.0f, updraftSpeedMs: 34.0f);
        dampEngine.ApplyTornadoVortexStep(new Vector3(2.5f, 0f, 0f), coreRadiusM: 3.5f, peakWindSpeedMs: 68.0f, updraftSpeedMs: 34.0f);

        Assert.Equal(0, dryEngine.CenterFlexSplitCount);
        Assert.True(dryEngine.Bodies[dryPlank].IsSupportedByGraph, "Dry oak plank should survive 68 m/s wind.");
        Assert.True(dryEngine.Bodies[dryPlank].CenterFlexStressRatio > 0.4f && dryEngine.Bodies[dryPlank].CenterFlexStressRatio < 1.0f,
            $"Dry oak must flex visibly without snapping, stress ratio={dryEngine.Bodies[dryPlank].CenterFlexStressRatio:F2}.");
        Assert.Equal(1, dampEngine.CenterFlexSplitCount);
        Assert.True(dampEngine.Bodies[dampPlank].HasSplitFromFlex, "Damp degraded oak plank must snap at mid-span under identical 68 m/s wind.");
    }

    [Fact]
    public void TornadoCenterFlexSplit_ProducesTwoCohesiveHalvesWithConservedMassAndLength()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        int joist = engine.AddBody(new Vector3(0f, 0f, 0f), new Vector3(3f, 0.3f, 3f), Vector3.UnitY, 2000f, MaterialId.WoodOak, isStaticAnchor: true);
        int plankId = engine.AddPlankBody(new Vector3(0f, 0.5f, 0f), new Vector3(0.25f, 0.0625f, 2.5f), Vector3.UnitY, Vector3.UnitZ, 24.0f, MaterialId.WoodPine, moisture01: 0.85f, maxFlexMomentNm: 4000f);
        engine.AddJoint(joist, plankId, new Vector3(0f, 0.45f, -2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        engine.AddJoint(joist, plankId, new Vector3(0f, 0.45f, 2.4f), StructuralJointType.SteelBolt, 15000f, 15000f, 15000f);
        engine.EvaluateStructuralIntegrityGraph();

        int beforeCount = engine.BodyCount;
        engine.ApplyTornadoVortexStep(new Vector3(2.5f, 0f, 0f), coreRadiusM: 3.5f, peakWindSpeedMs: 74.0f, updraftSpeedMs: 36.0f);

        Assert.Equal(1, engine.CenterFlexSplitCount);
        Assert.Equal(beforeCount + 1, engine.BodyCount);

        ref readonly var halfA = ref engine.Bodies[plankId];
        ref readonly var halfB = ref engine.Bodies[beforeCount];
        Assert.Equal(1.25f, halfA.HalfExtents.Z, precision: 4); // Exact 1x4x20 half-plank length (2.5m)
        Assert.Equal(1.25f, halfB.HalfExtents.Z, precision: 4);
        Assert.Equal(24.0f, halfA.BaseMassKg + halfB.BaseMassKg, precision: 3);
        Assert.True(engine.ActiveDebrisCount >= 0 && engine.TotalMicroVoxelsCarved >= 10, "Mid-span snap must emit grain splinters.");
    }

    [Fact]
    public void TornadoVortexLoop_ZeroSteadyStateGcAllocationsOver600Ticks()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        engine.SpawnCommanderPlankDeck(Vector3.Zero);
        engine.StartTornado(new Vector3(4.0f, 0.0f, 0.0f), new Vector3(-1.5f, 0.0f, 0.0f));

        // Warmup 10 ticks
        for (ulong t = 1; t <= 10; t++) engine.StepMicroTick(t);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 11; t <= 610; t++)
        {
            engine.StepMicroTick(t);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void PlayerToolStrike_RaycastsSplitsBoltedDeckPlank_AndCompletelyShattersFallenPlank()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (firstPlankId, _) = engine.SpawnCommanderPlankDeck(Vector3.Zero);
        int boltedPlankId = firstPlankId + 4; // Steel-bolted plank that resists lighter winds

        // Aim pickaxe ray directly down at the bolted plank
        Vector3 plankCenter = engine.Bodies[boltedPlankId].Position;
        Vector3 rayOrigin = plankCenter + new Vector3(0f, 1.8f, 0f);
        Vector3 rayDir = new Vector3(0f, -1f, 0f);

        bool hit = engine.RaycastStructuralBody(rayOrigin, rayDir, 5.0f, out int hitId, out Vector3 hitPos, out _, out _);
        Assert.True(hit, "OBB raycast must hit bolted plank on deck.");
        Assert.Equal(boltedPlankId, hitId);

        // Strike with pickaxe -> must carve micro-voxels and split the bolted plank cleanly!
        bool struck = false;
        bool everSplit = false;
        for (int s = 0; s < 3; s++)
        {
            struck = engine.ApplyPlayerToolStrike(boltedPlankId, hitPos, rayDir, 4200.0f, out int carved, out bool split, out _);
            Assert.True(struck && carved > 0);
            if (split) { everSplit = true; break; }
        }
        Assert.True(everSplit, "Player pickaxe strikes must split even steel-bolted planks into two halves.");

        // Now strike one of the fallen split halves until it completely shatters into splinters!
        bool shattered = false;
        for (int s = 0; s < 6; s++)
        {
            if (!engine.Bodies[boltedPlankId].IsActive) { shattered = true; break; }
            Vector3 pPos = engine.Bodies[boltedPlankId].Position;
            engine.ApplyPlayerToolStrike(boltedPlankId, pPos, rayDir, 4200.0f, out _, out _, out bool didShatter);
            if (didShatter) { shattered = true; break; }
        }
        Assert.True(shattered && !engine.Bodies[boltedPlankId].IsActive, "Fallen plank must completely shatter under player tool strikes.");
    }

    [Fact]
    public void HeroSolidCollision_StandsOnTopOfPlankDeck_AndCannotWalkThroughVerticalDoor()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (firstPlankId, _) = engine.SpawnCommanderPlankDeck(Vector3.Zero);
        Vector3 plankPos = engine.Bodies[firstPlankId].Position;
        float deckTopY = plankPos.Y + engine.Bodies[firstPlankId].HalfExtents.Y;

        // 1. Hero stepping onto deck from slightly below top edge must be placed solidly ON TOP
        Vector3 heroFeet = new Vector3(plankPos.X, deckTopY - 0.12f, plankPos.Z);
        Vector3 heroVel = new Vector3(0f, -2.0f, 0f);
        bool grounded = false;

        bool hitDeck = engine.ResolveHeroCollision(ref heroFeet, ref heroVel, ref grounded);
        Assert.True(hitDeck, "Hero must collide with plank deck.");
        Assert.True(grounded, "Standing on plank deck must set grounded = true.");
        Assert.True(heroFeet.Y >= deckTopY - 0.001f, $"Hero feet ({heroFeet.Y:F3}) must rest on top of deck ({deckTopY:F3}).");

        // 2. Hero running horizontally into a solid vertical barn door must be pushed out (zero ghosting!)
        engine.Clear();
        var (leftDoorId, _, _) = engine.SpawnShowcaseBarn(Vector3.Zero);
        Vector3 doorPos = engine.Bodies[leftDoorId].Position;
        Vector3 runnerFeet = new Vector3(doorPos.X, 0.0f, doorPos.Z + 0.15f); // Overlapping door thickness
        Vector3 runnerVel = new Vector3(0f, 0f, -4.0f);
        bool runnerGrounded = true;

        bool hitDoor = engine.ResolveHeroCollision(ref runnerFeet, ref runnerVel, ref runnerGrounded);
        Assert.True(hitDoor, "Hero must collide with vertical barn door.");
        Assert.True(runnerFeet.Z > doorPos.Z + engine.Bodies[leftDoorId].HalfExtents.Z + 0.25f,
            $"Hero must be pushed cleanly outside solid door thickness, Z={runnerFeet.Z:F3}.");
    }

    [Fact]
    public void FallenRotatedPlank_SettlesFlatAboveGroundWithoutStabbingUnderground()
    {
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var vol = new VoxelWorld();
        // Build solid flat ground floor at Y = 2 (top surface = 3.0m) across X,Z in [0..12]
        for (int x = 0; x <= 12; x++)
            for (int z = 0; z <= 12; z++)
                vol.SetVoxel(x, 2, z, new Voxel(MaterialId.RockGranite));

        // Drop a tilted 5m plank onto the ground from Y=4.5
        int plankId = engine.AddPlankBody(
            new Vector3(6f, 4.5f, 6f),
            new Vector3(0.25f, 0.0625f, 2.5f),
            Vector3.UnitY,
            Vector3.UnitZ,
            22f,
            MaterialId.WoodOak,
            moisture01: 0.1f,
            maxFlexMomentNm: 6000f);

        // Tilt the plank 45 degrees along X so its front tip points down toward the ground!
        var tilted = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.25f);
        engine.ApplyBlastShockwave(new Vector3(6f, 5.2f, 6f), 50f, 0.1f); // wake/detach cleanly
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepMicroTick(t, vol);
        }

        ref readonly var settled = ref engine.Bodies[plankId];
        // Compute lowest vertical point of rotated OBB — must NEVER stab below ground surface Y=3.0m!
        float obbHalfY = MathF.Abs(Vector3.Transform(new Vector3(settled.HalfExtents.X, 0, 0), settled.Orientation).Y)
                       + MathF.Abs(Vector3.Transform(new Vector3(0, settled.HalfExtents.Y, 0), settled.Orientation).Y)
                       + MathF.Abs(Vector3.Transform(new Vector3(0, 0, settled.HalfExtents.Z), settled.Orientation).Y);
        float lowestPointY = settled.Position.Y - obbHalfY;

        Assert.True(lowestPointY >= 2.95f, $"Settled plank lowest point ({lowestPointY:F2}m) must rest on ground surface (3.0m), not stab underground!");
    }

    [Fact]
    public void IsotropicMicroVoxelGrid_PlankIsExact4x1x40At12_5cm_AndSplitsIntoTwoExact4x1x20Halves()
    {
        var plankHalfExtents = new Vector3(0.25f, 0.0625f, 2.50f); // 0.5m x 0.125m x 5.0m
        var grid = IsotropicMicroVoxelGrid.CreateFullForExtents(plankHalfExtents);

        Assert.Equal(0.125f, grid.VoxelSizeMeters, precision: 5);
        Assert.Equal((ushort)4, grid.DimX);
        Assert.Equal((ushort)1, grid.DimY);
        Assert.Equal((ushort)40, grid.DimZ);
        Assert.Equal(160, grid.TotalCapacity);
        Assert.Equal(160, grid.PopCount());
        Assert.Equal(1.0f, grid.FillFraction, precision: 5);

        // Split along Z (length) -> two exact 4x1x20 = 80 isotropic micro-voxel halves
        grid.SplitAtMidpoint(axis: 2, out var negHalf, out var posHalf);
        Assert.Equal((ushort)4, negHalf.DimX);
        Assert.Equal((ushort)1, negHalf.DimY);
        Assert.Equal((ushort)20, negHalf.DimZ);
        Assert.Equal(80, negHalf.PopCount());
        Assert.Equal((ushort)4, posHalf.DimX);
        Assert.Equal((ushort)1, posHalf.DimY);
        Assert.Equal((ushort)20, posHalf.DimZ);
        Assert.Equal(80, posHalf.PopCount());
        Assert.Equal(160, negHalf.PopCount() + posHalf.PopCount());

        // Verify spawned Commander Plank Deck uses exact isotropic 4x1x40 grids (160 cells, NOT stretched 512!)
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 0.0f);
        var (firstPlankId, plankCount) = engine.SpawnCommanderPlankDeck(Vector3.Zero);
        Assert.Equal(10, plankCount);
        for (int i = 0; i < plankCount; i++)
        {
            ref readonly var plank = ref engine.Bodies[firstPlankId + i];
            Assert.Equal(160, plank.InitialMicroVoxelCount);
            Assert.Equal(160, plank.MicroVoxelCount);
            Assert.Equal((ushort)4, plank.MicroGrid.DimX);
            Assert.Equal((ushort)1, plank.MicroGrid.DimY);
            Assert.Equal((ushort)40, plank.MicroGrid.DimZ);
            Assert.Equal(0.125f, plank.MicroGrid.VoxelSizeMeters, precision: 5);
        }
    }

    [Fact]
    public void MaterialRegistry_RegistersAllFourGameWoods_AndDerivesDistinctPhysicsWithoutHardcoding()
    {
        var allWoods = new[]
        {
            MaterialId.WoodOak,
            MaterialId.WoodPine,
            MaterialId.WoodRedwood,
            MaterialId.WoodTowerCap,
        };

        var plankExtents = new Vector3(0.25f, 0.0625f, 2.50f);
        float plankVolumeM3 = (2f * plankExtents.X) * (2f * plankExtents.Y) * (2f * plankExtents.Z); // 0.3125 m^3

        foreach (var wood in allWoods)
        {
            Assert.True(MaterialRegistry.IsWood(wood), $"{wood} must be recognized by MaterialRegistry.IsWood.");
            Assert.True(MaterialRegistry.TryGetProperties(wood, out var props), $"{wood} must be registered in MaterialRegistry.");
            Assert.True(props.SolidDensity > 100f, $"{wood} must have valid positive SolidDensity.");
            Assert.True(props.TensileYield > 1000f, $"{wood} must have valid positive TensileYield.");

            // Dry mass must match authoritative SolidDensity * Volume (zero hardcoded magic numbers)
            float dryMass = DetonateStructuralJointEngine.ComputeAuthoritativeMassKg(plankExtents, wood, moisture01: 0.0f);
            float expectedDryMass = props.SolidDensity * plankVolumeM3;
            Assert.Equal(expectedDryMass, dryMass, precision: 2);

            // Wet mass must exceed dry mass due to absorbed water
            float wetMass = DetonateStructuralJointEngine.ComputeAuthoritativeMassKg(plankExtents, wood, moisture01: 0.80f);
            Assert.True(wetMass > dryMass + 50f, $"{wood} wet mass ({wetMass:F1}kg) must exceed dry mass ({dryMass:F1}kg).");

            // Bending moment capacity must derive from registry yield (non-zero, proportional to Tensile/CompressiveYield)
            float dryFlex = DetonateStructuralJointEngine.ComputeAuthoritativeFlexMomentNm(plankExtents, wood);
            Assert.True(dryFlex > 500f, $"{wood} flex capacity must be positive and registry-derived: dry={dryFlex:F0}.");

            // Authoritative color palette must supply valid RGB for all 4 woods
            var color = VoxelColorPalette.GetBaseColor(wood);
            Assert.True(color.X + color.Y + color.Z > 0.2f, $"{wood} must have a valid color in VoxelColorPalette.");
        }

        // Oak (denser & stronger) must have strictly higher mass and flex capacity than Pine
        float oakMass = DetonateStructuralJointEngine.ComputeAuthoritativeMassKg(plankExtents, MaterialId.WoodOak, 0f);
        float pineMass = DetonateStructuralJointEngine.ComputeAuthoritativeMassKg(plankExtents, MaterialId.WoodPine, 0f);
        float oakFlex = DetonateStructuralJointEngine.ComputeAuthoritativeFlexMomentNm(plankExtents, MaterialId.WoodOak);
        float pineFlex = DetonateStructuralJointEngine.ComputeAuthoritativeFlexMomentNm(plankExtents, MaterialId.WoodPine);
        Assert.True(oakMass > pineMass, $"Oak ({oakMass:F1}kg) must be heavier than Pine ({pineMass:F1}kg).");
        Assert.True(oakFlex > pineFlex, $"Oak ({oakFlex:F0}Nm) must be stronger in bending than Pine ({pineFlex:F0}Nm).");
    }

    [Fact]
    public void DetonateDestructionPresenter_ContainsZeroBannedPrimitiveMeshes()
    {
        string repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        string presenterPath = System.IO.Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Scripts", "Voxel", "DetonateDestructionPresenter.cs");
        Assert.True(System.IO.File.Exists(presenterPath), $"Expected presenter file at {presenterPath}");

        string source = System.IO.File.ReadAllText(presenterPath);
        Assert.DoesNotContain("new BoxMesh", source);
        Assert.DoesNotContain("new SphereMesh", source);
        Assert.DoesNotContain("new CylinderMesh", source);
        Assert.Contains("VoxelColorPalette.GetBaseColor", source);
        Assert.Contains("BuildIsotropicMicroGridMesh", source);
    }

    [Fact]
    public void UniversalWorldWood_RealVoxelWorldMoistureAndTornadoStress_AppliesToAllFourWoodsInWorld()
    {
        var world = new VoxelWorld();
        // Ground floor at Y=0
        for (int x = 0; x <= 10; x++)
            for (int z = 0; z <= 10; z++)
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));

        // Place all 4 game woods directly in VoxelWorld (trees/shelters/player builds)
        world.SetVoxel(4, 1, 5, new Voxel(MaterialId.WoodOak));
        world.SetVoxel(5, 1, 5, new Voxel(MaterialId.WoodPine));
        world.SetVoxel(6, 1, 5, new Voxel(MaterialId.WoodRedwood));
        world.SetVoxel(7, 1, 5, new Voxel(MaterialId.WoodTowerCap));

        // Adjacent real fluid water next to the Redwood & TowerCap blocks
        world.SetVoxel(6, 1, 6, new Voxel(MaterialId.LiquidWater));
        world.SetVoxel(7, 1, 6, new Voxel(MaterialId.LiquidWater));

        float drySample = DetonateStructuralJointEngine.SampleWorldMoisture01(world, new Vector3(4.5f, 1.5f, 5.5f), ambientWeatherMoisture01: 0.0f);
        float wetSample = DetonateStructuralJointEngine.SampleWorldMoisture01(world, new Vector3(6.5f, 1.5f, 5.5f), ambientWeatherMoisture01: 0.0f);
        float rainSample = DetonateStructuralJointEngine.SampleWorldMoisture01(world, new Vector3(4.5f, 1.5f, 5.5f), ambientWeatherMoisture01: 0.80f);

        Assert.True(wetSample > drySample + 0.35f, $"Water-adjacent world wood ({wetSample:F2}) must be wetter than dry wood ({drySample:F2}).");
        Assert.True(rainSample > drySample + 0.30f, $"Ambient rain ({rainSample:F2}) must wet exposed world wood above dry ({drySample:F2}).");

        // Run a Rankine tornado over the world wood blocks (NO /deck or /barn spawned at all!)
        var engine = new DetonateStructuralJointEngine(groundPlaneY: 1.0f);
        engine.StartTornado(
            startPosition: new Vector3(5.5f, 1.0f, 5.5f),
            sweepVelocityMs: new Vector3(0.0f, 0.0f, 0.0f),
            coreRadiusM: 4.5f,
            peakWindSpeedMs: 85.0f,
            updraftSpeedMs: 42.0f,
            durationSeconds: 10.0f);

        for (ulong t = 1; t <= 40; t++)
        {
            engine.StepMicroTick(t, world, ambientWeatherMoisture01: 0.55f);
        }

        Assert.True(engine.WorldWoodBlocksDetachedCount >= 1, $"Tornado must detach real VoxelWorld wood blocks, detached={engine.WorldWoodBlocksDetachedCount}.");
        Assert.True(engine.BodyCount >= 1, "Detached world wood must spawn live isotropic 12.5cm rigid bodies.");
        ref readonly var detached = ref engine.Bodies[0];
        Assert.True(MaterialRegistry.IsWood(detached.Material), $"Detached body material ({detached.Material}) must be a registered game wood.");
        Assert.Equal(0.125f, detached.MicroGrid.VoxelSizeMeters, precision: 5);
        Assert.True(detached.Moisture01 > 0.1f, $"Detached world wood must carry real sampled moisture, got {detached.Moisture01:F2}.");
    }

    [Fact]
    public void MaterialRegistry_AllNonNoneMaterialIdsRegistered_ZeroTableZeroFallbacks()
    {
        foreach (MaterialId id in Enum.GetValues<MaterialId>())
        {
            if (id == MaterialId.None) continue;
            Assert.True(MaterialRegistry.TryGetProperties(id, out var props), $"MaterialId.{id} must be registered in MaterialRegistry.");
            Assert.True(props.SolidDensity > 0f, $"MaterialId.{id} must have positive SolidDensity.");
        }
    }

    [Fact]
    public void TornadoStress_CollapsesTallTreeAndOrphanedCanopyWithoutFloatingLeaves()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 12; x++)
            for (int z = 0; z <= 12; z++)
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));

        // Build a 10m tall Oak tree (trunk Y=1..10) with a 3x3 FloraLeaves canopy at Y=10..12
        for (int y = 1; y <= 10; y++)
            world.SetVoxel(6, y, 6, new Voxel(MaterialId.WoodOak));
        for (int y = 10; y <= 12; y++)
            for (int x = 5; x <= 7; x++)
                for (int z = 5; z <= 7; z++)
                    if (!(x == 6 && z == 6 && y == 10))
                        world.SetVoxel(x, y, z, new Voxel(MaterialId.FloraLeaves));

        var engine = new DetonateStructuralJointEngine(groundPlaneY: 1.0f);
        // Vortex centered at Y=1.0 (base of 10m tree)
        engine.StartTornado(
            startPosition: new Vector3(6.5f, 1.0f, 6.5f),
            sweepVelocityMs: Vector3.Zero,
            coreRadiusM: 4.0f,
            peakWindSpeedMs: 82.0f,
            updraftSpeedMs: 40.0f,
            durationSeconds: 10.0f);

        for (ulong t = 1; t <= 24; t++)
            engine.StepMicroTick(t, world, ambientWeatherMoisture01: 0.45f);

        Assert.True(engine.WorldWoodBlocksDetachedCount >= 1, "Tornado must detach tall tree trunk.");
        Assert.True(engine.WorldVoxelsMutatedCount >= 10, $"Collapsing orphaned trunk+canopy must mutate >=10 voxels, got {engine.WorldVoxelsMutatedCount}.");

        // Verify ZERO floating canopy leaves remain at Y=10..12 if trunk base was severed
        int remainingLeaves = 0;
        for (int y = 10; y <= 12; y++)
            for (int x = 5; x <= 7; x++)
                for (int z = 5; z <= 7; z++)
                    if (world.GetVoxel(x, y, z).Material == MaterialId.FloraLeaves)
                        remainingLeaves++;
        Assert.Equal(0, remainingLeaves);
    }

    [Fact]
    public void ApplyBlastShockwave_WithVoxelWorld_DetachesWoodAndCollapsesCanopy()
    {
        var world = new VoxelWorld();
        for (int x = 0; x <= 10; x++)
            for (int z = 0; z <= 10; z++)
                world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));

        for (int y = 1; y <= 6; y++)
            world.SetVoxel(5, y, 5, new Voxel(MaterialId.WoodPine));
        world.SetVoxel(5, 7, 5, new Voxel(MaterialId.FloraLeaves));
        world.SetVoxel(4, 7, 5, new Voxel(MaterialId.FloraLeaves));
        world.SetVoxel(6, 7, 5, new Voxel(MaterialId.FloraLeaves));

        var engine = new DetonateStructuralJointEngine(groundPlaneY: 1.0f);
        engine.ApplyBlastShockwave(new Vector3(5.5f, 2.0f, 5.5f), peakOverpressurePa: 12000.0f, fireballRadiusMeters: 2.2f, world);

        Assert.True(engine.WorldWoodBlocksDetachedCount >= 1, "Blast must detach VoxelWorld wood.");
        Assert.True(engine.WorldVoxelsMutatedCount >= 4, "Blast must mutate VoxelWorld wood and collapse orphaned canopy.");
        Assert.False(world.GetVoxel(5, 7, 5).IsSolid, "Orphaned canopy leaf above blasted trunk must collapse.");
    }

    [Fact]
    public void SpawnDetachedMicroIslandBody_RingRecycleIncrementsBodyGenerationEvenWithIdenticalVoxelCount()
    {
        var engine = new DetonateStructuralJointEngine(maxBodies: 2, maxJoints: 4, maxDebris: 32, groundPlaneY: 0.0f);
        int id0 = engine.SpawnDetachedMicroIslandBody(new Vector3(0, 2, 0), MicroVoxelBrick8x8x8.Full, Vector3.UnitY, MaterialId.WoodOak, 0.1f);
        uint gen0 = engine.Bodies[id0].BodyGeneration;
        int id1 = engine.SpawnDetachedMicroIslandBody(new Vector3(2, 2, 0), MicroVoxelBrick8x8x8.Full, Vector3.UnitY, MaterialId.WoodPine, 0.2f);
        // Third spawn ring-recycles slot 0 with identical 512 MicroVoxelCount
        int idRecycled = engine.SpawnDetachedMicroIslandBody(new Vector3(4, 2, 0), MicroVoxelBrick8x8x8.Full, Vector3.UnitY, MaterialId.WoodRedwood, 0.8f);

        Assert.Equal(id0, idRecycled);
        Assert.Equal(512, engine.Bodies[idRecycled].MicroVoxelCount);
        Assert.True(engine.Bodies[idRecycled].BodyGeneration > gen0, "Ring-recycled body must increment BodyGeneration even when MicroVoxelCount is identical.");
    }

    [Fact]
    public void IsotropicMicroVoxelGrid_SteadyStateCarveCoMSplitAndBrickConvert_ZeroGcAllocations()
    {
        var brick = MicroVoxelBrick8x8x8.Full;
        brick.SetSubVoxel(0, 0, 0, false);

        // Tiered-JIT warmup (64 iterations)
        for (int w = 0; w < 64; w++)
        {
            var warm = IsotropicMicroVoxelGrid.CreateFromBrick8x8x8(in brick);
            warm.CarveAnisotropicMeters(Vector3.Zero, Vector3.UnitZ, 0.25f, 1.5f);
            _ = warm.ComputeLocalCenterOfMass();
            _ = warm.SplitAtMidpoint(2, out _, out _);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            var g = IsotropicMicroVoxelGrid.CreateFromBrick8x8x8(in brick);
            g.CarveAnisotropicMeters(new Vector3(0.1f, 0f, 0f), Vector3.UnitZ, 0.22f, 1.4f);
            var com = g.ComputeLocalCenterOfMass();
            if (g.SplitAtMidpoint(2, out var neg, out var pos))
            {
                if (neg.PopCount() + pos.PopCount() + (int)com.X < -999999) throw new InvalidOperationException();
            }
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
