using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Physical tree felling: notches at the struck face with conserved chip mass, a structural rule that drops the part
/// above a cut, a rigid fall that lands as voxels, pushes by big bodies, and fluid displacement at landing.
/// </summary>
public class TreeFellingTests
{
    private const int GroundY = 0;

    /// <summary>Granite ground at y = 0 over x in [x0, x1], z in [-8, 16].</summary>
    private static void Ground(VoxelWorld world, int x0, int x1)
    {
        for (int x = x0; x <= x1; x++)
            for (int z = -8; z <= 16; z++)
                world.SetVoxel(x, GroundY, z, Voxel.CreateSolid(MaterialId.RockGranite));
    }

    /// <summary>A 1 x 1 trunk of oak from y = 1 to y = height, and a leaf ball of radius r around its top two cells.</summary>
    private static void Tree(VoxelWorld world, int x, int z, int height = 6, int r = 2)
    {
        for (int y = 1; y <= height; y++) world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.WoodOak));
        for (int y = height - 1; y <= height + 1; y++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    if (world.GetVoxel(x + dx, y, z + dz).IsAir) world.SetVoxel(x + dx, y, z + dz, Voxel.CreateSolid(MaterialId.FloraLeaves));
    }

    private static TreeFellingEngine Engine() => new(TreeFellingSettings.Default);

    private static StrikerGeometry Axe() => StrikerGeometry.CreateBattleaxe();

    /// <summary>Mass of all wood and leaves in a box, kg: whole voxels, carved cells and micro-voxel piles (Law X).</summary>
    private static double TreeMass(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x0, int x1, int y0, int y1, int z0, int z1)
    {
        double m = 0;
        for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    Voxel v = world.GetVoxel(x, y, z);
                    bool tree = MaterialRegistry.IsWood(v.Material) || v.Material == MaterialId.FloraLeaves;
                    if (pool.TryGetBrick(x, y, z, out var brick, out var pileMaterial))
                    {
                        m += brick.PopCount() * TreeChopEngine.MicroVoxelMassKg(v.IsAir ? pileMaterial : v.Material);
                    }
                    else if (tree && v.IsSolid)
                    {
                        m += MaterialRegistry.GetProperties(v.Material).SolidDensity;
                    }
                }
        return m;
    }

    private static TreeChopOutcome ChopFromPlusX(TreeFellingEngine engine, VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z, in StrikerGeometry striker, float hitY = 0.45f) =>
        engine.Chop(world, pool, x, y, z, new Vector3(1f, hitY, 0.5f), Vector3.UnitX, in striker);

    [Fact]
    public void StrikePoint_MapsToTheStruckCellAndFace_AndTheNotchIsThere()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -4, 12);
        Tree(world, 4, 4);
        var origin = new Vector3(8f, 2.3f, 4.5f);
        var dir = -Vector3.UnitX;
        Assert.True(VoxelRaycast.Cast(world, origin, dir, 10f, out var hit));
        Assert.Equal((4, 2, 4), (hit.VoxelX, hit.VoxelY, hit.VoxelZ));
        Assert.Equal((0, 1), TreeChopEngine.FaceOf(hit.Normal));
        Vector3 local = TreeChopEngine.LocalHitPoint(origin, dir, hit.Distance, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
        Assert.Equal(1f, local.X, 3);
        Assert.Equal(0.3f, local.Y, 3);

        var engine = Engine();
        var outcome = engine.Chop(world, pool, hit.VoxelX, hit.VoxelY, hit.VoxelZ, local, hit.Normal, Axe());
        Assert.True(outcome.MicroVoxelsCut > 0);
        Assert.True(world.GetVoxel(4, 2, 4).IsMicroCarved, "the struck cell keeps its wood and is marked as carved");
        Assert.True(pool.TryGetBrick(4, 2, 4, out var brick));
        // The micro-voxel at the struck face (x = 7) and at the hit height (0.3 m -> layer 2) is gone; the back face is whole.
        Assert.False(brick.GetSubVoxel(7, 2, 4));
        Assert.True(brick.GetSubVoxel(0, 2, 4));
        Assert.True(brick.GetSubVoxel(7, 7, 4), "the top of the cell, far from the hit, stays");
    }

    [Fact]
    public void CarvedCell_LeavesTheChunkMesh_SoTheBrickPresenterShowsTheGouge()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        chunk.SetVoxel(4, 4, 4, Voxel.CreateSolid(MaterialId.WoodOak));
        chunk.SetVoxel(9, 9, 9, Voxel.CreateSolid(MaterialId.WoodOak).WithMicroCarved());
        var mesh = new ChunkMeshData();
        new GreedyVoxelMesher().GenerateArchitecturalMeshOnly(chunk, mesh);
        Assert.Equal(6, mesh.QuadCount); // the whole cube only; the carved cube gives no faces
        Assert.True(chunk.GetVoxel(9, 9, 9).IsSolid, "the carved cell stays solid for physics");
    }

    [Fact]
    public void Chop_ConservesMass_TrunkPlusChips()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -4, 12);
        Tree(world, 4, 4);
        var engine = Engine();
        double before = TreeMass(world, pool, -2, 10, 1, 10, -2, 10);
        int cut = 0;
        for (int i = 0; i < 12; i++) cut += ChopFromPlusX(engine, world, pool, 4, 1, 4, Axe()).MicroVoxelsCut;
        double after = TreeMass(world, pool, -2, 10, 1, 10, -2, 10);
        Assert.True(cut > 0);
        Assert.Equal(before, after, 3);
        Assert.True(pool.TryGetBrick(5, 1, 4, out var pile, out var pileMaterial), "the chips lie on the ground in front of the struck face");
        Assert.Equal(MaterialId.WoodOak, pileMaterial);
        Assert.Equal(cut, pile.PopCount());
    }

    /// <summary>Strikes until the weakest layer of a fresh cell is empty, with the same carry rule as the engine.</summary>
    private static int StrikesToCutThrough(in StrikerGeometry striker, MaterialId material, out int removedTotal)
    {
        var wood = MaterialRegistry.GetProperties(material);
        float perStrike = TreeChopEngine.MicroVoxelsCutPerStrike(in striker, in wood);
        var brick = MicroVoxelBrick8x8x8.Full;
        float carry = 0f;
        removedTotal = 0;
        for (int strikes = 1; strikes < 10000; strikes++)
        {
            carry += perStrike;
            int n = (int)carry;
            carry -= n;
            removedTotal += TreeChopEngine.CarveNotch(ref brick, new Vector3(1f, 0.45f, 0.5f), Vector3.UnitX, n, in wood);
            TreeChopEngine.WeakestLayer(in brick, out int left);
            if (left == 0) return strikes;
        }
        return int.MaxValue;
    }

    [Fact]
    public void StrikesToCutThrough_DeriveFromStrikerEnergyAndWoodYield()
    {
        var axe = Axe();
        int oak = StrikesToCutThrough(in axe, MaterialId.WoodOak, out int removedOak);
        int pine = StrikesToCutThrough(in axe, MaterialId.WoodPine, out _);
        var heavy = axe.WithMass(axe.MassKg * 2f); // twice the kinetic energy
        int oakHeavy = StrikesToCutThrough(in heavy, MaterialId.WoodOak, out _);

        // N = removed volume / (E * sharpness / U_y): the count follows the material data, not a fixed number.
        var props = MaterialRegistry.GetProperties(MaterialId.WoodOak);
        float perStrike = axe.KineticEnergyJoules * axe.SharpnessRatio / TreeChopEngine.ShearYieldEnergyDensityJm3(in props) / TreeChopEngine.MicroVoxelVolumeM3;
        Assert.Equal(perStrike, TreeChopEngine.MicroVoxelsCutPerStrike(in axe, in props), 3);
        Assert.InRange(oak, (int)MathF.Floor(removedOak / perStrike), (int)MathF.Ceiling(removedOak / perStrike) + 1);
        Assert.True(oak > pine, $"oak ({oak} strikes) has a higher shear yield energy than pine ({pine} strikes)");
        Assert.InRange(oakHeavy, oak / 2 - 1, oak / 2 + 2);
        Assert.True(oak > 1 && oak < 1000, $"{oak} strikes");

        // A blunt hammer face hardly cuts: the striker engine deflects it or its sharpness gives almost no chips.
        var hammer = StrikerGeometry.CreateWarhammer();
        Assert.True(TreeChopEngine.MicroVoxelsCutPerStrike(in hammer, in props) < perStrike * 0.2f);
    }

    [Fact]
    public void SmallGouge_TreeStaysUp()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -4, 12);
        Tree(world, 4, 4);
        var engine = Engine();
        TreeChopOutcome last = default;
        for (int i = 0; i < 6; i++) last = ChopFromPlusX(engine, world, pool, 4, 1, 4, Axe());
        Assert.False(engine.IsFalling);
        Assert.Equal(TreeSectionState.Holds, last.Section.State);
        Assert.True(last.Section.TensionStressPa < last.Section.TensileFracturePa);
        Assert.True(last.Section.BodyMassKg > 1000f, $"the body above the cut is the whole tree ({last.Section.BodyMassKg:F0} kg)");
        Assert.True(world.GetVoxel(4, 2, 4).IsSolid && world.GetVoxel(4, 6, 4).IsSolid);
    }

    /// <summary>Chops from +X until the tree starts to fall (bounded).</summary>
    private static TreeChopOutcome ChopUntilFall(TreeFellingEngine engine, VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int z, out int strikes)
    {
        TreeChopOutcome outcome = default;
        for (strikes = 1; strikes <= 600 && !engine.IsFalling; strikes++) outcome = ChopFromPlusX(engine, world, pool, x, 1, z, Axe());
        return outcome;
    }

    private static TreeFallTick StepUntilLanded(TreeFellingEngine engine, VoxelWorld world, CopyOnWriteMicroBrickPool pool, Vector3 boxMin, Vector3 boxMax, Action<TreeFallTick>? each = null)
    {
        TreeFallTick tick = default;
        for (int i = 0; i < 2000 && engine.IsFalling; i++)
        {
            tick = engine.Step(world, pool, boxMin, boxMax);
            each?.Invoke(tick);
        }
        return tick;
    }

    [Fact]
    public void CutTree_FallsToTheCutSide_AndLandsAsVoxels_WithMassConserved()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 20);
        Tree(world, 4, 4);
        var engine = Engine();
        double before = TreeMass(world, pool, -8, 20, 1, 12, -8, 16);

        var outcome = ChopUntilFall(engine, world, pool, 4, 4, out int strikes);
        Assert.True(engine.IsFalling, $"the tree did not fall in {strikes} strikes; last state {outcome.Section.State}");
        Assert.Equal(TreeSectionState.Fails, outcome.Section.State);
        Assert.True(outcome.Section.FallDirection.X > 0.7f, $"fall direction {outcome.Section.FallDirection} (the notch faces +X)");
        Assert.True(world.GetVoxel(4, 3, 4).IsAir, "the body left the grid when it started to fall");

        var landed = StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        Assert.True(landed.Landed);
        Assert.True(landed.FallSeconds > 0.3f, $"the fall time comes from the physics ({landed.FallSeconds:F2} s)");
        Assert.True(landed.LandedVoxels > 10);
        Assert.Equal(0f, engine.FallUnplacedMassKg);
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);

        // Landed wood lies on the +X side of the stump, on the ground.
        int woodEast = 0;
        for (int x = 5; x <= 14; x++)
            for (int y = 1; y <= 3; y++)
                if (MaterialRegistry.IsWood(world.GetVoxel(x, y, 4).Material)) woodEast++;
        Assert.True(woodEast >= 3, $"{woodEast} wood voxels on the ground east of the stump; angle {engine.FallAngleRadians:F2} rad, {landed.FallSeconds:F2} s, landed {landed.LandedVoxels}, piled {landed.PiledMicroVoxels}, pivot {engine.FallPivot}, dir {engine.FallDirection}, strikes {strikes}");
        double after = TreeMass(world, pool, -8, 20, 1, 12, -8, 16);
        Assert.Equal(before, after, 1);
    }

    [Fact]
    public void FallingTree_HitsABodyUnderIt_ThroughTheAnatomicalStrikePath()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 20);
        Tree(world, 4, 4);
        var engine = Engine();
        ChopUntilFall(engine, world, pool, 4, 4, out _);
        Assert.True(engine.IsFalling);

        bool hit = false;
        StrikerGeometry striker = default;
        var boxMin = new Vector3(7.7f, 1f, 4.2f);
        var boxMax = new Vector3(8.3f, 2.8f, 4.8f);
        StepUntilLanded(engine, world, pool, boxMin, boxMax, t => { if (t.BodyHit) { hit = true; striker = t.BodyHitStriker; } });
        Assert.True(hit, $"a body 4 m from the stump on the fall line is hit; landed at {engine.FallAngleRadians:F2} rad, pivot {engine.FallPivot}");
        Assert.True(striker.MassKg > 100f && striker.VelocityMs > 1f, $"striker {striker.MassKg:F0} kg at {striker.VelocityMs:F1} m/s");

        var health = PawnHealthSet.CreateFresh();
        var report = AnatomicalCombatResolver.ResolveStrike(in striker, 7UL, AnatomicalCombatSettings.Default, new HumanoidCombatAnatomy(), ref health, victimPinned: true);
        Assert.True(report.DamageApplied > 0f, $"report {report}; striker {striker.MassKg} kg {striker.VelocityMs} m/s {striker.ContactAreaMm2} mm2 s {striker.SharpnessRatio}");
        Assert.True(health.GetOverallHealthFraction() < 1f);
    }

    [Fact]
    public void FallStep_AllocatesNothing()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 20);
        Tree(world, 4, 4);
        var engine = Engine();
        ChopUntilFall(engine, world, pool, 4, 4, out _);
        Assert.True(engine.IsFalling);
        engine.Step(world, pool, Vector3.Zero, Vector3.Zero); // warm up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5 && engine.IsFalling; i++) engine.Step(world, pool, Vector3.Zero, Vector3.Zero);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(engine.IsFalling, "the measured ticks are before the landing");
        Assert.Equal(0, bytes);
    }

    [Fact]
    public void Push_ABigBody_BreaksASmallTree_TheSameRuleKeepsAGiantTrunkAndAWeakPush()
    {
        var crabMassKg = 200000f;
        var crabVelocity = new Vector3(0f, 0f, 4f);

        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 20);
        Tree(world, 4, 4);
        var engine = Engine();
        var weak = engine.Push(world, pool, 4, 5, 3, new Vector3(0f, 0f, 1f), 10f);
        Assert.Equal(TreeSectionState.Holds, weak.State);
        Assert.False(engine.IsFalling);

        var strong = engine.Push(world, pool, 4, 5, 3, crabVelocity, crabMassKg); // a leaf cell on the -Z side
        Assert.Equal(TreeSectionState.Fails, strong.State);
        Assert.True(engine.IsFalling);
        Assert.True(strong.FallDirection.Z > 0.7f, $"fall direction {strong.FallDirection} (the push goes +Z)");
        StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);

        // A giant trunk: radius 4 m of redwood, 30 m tall.
        var giantWorld = new VoxelWorld();
        var giantPool = new CopyOnWriteMicroBrickPool();
        Ground(giantWorld, -8, 20);
        for (int y = 1; y <= 30; y++)
            for (int dx = -4; dx <= 4; dx++)
                for (int dz = -4; dz <= 4; dz++)
                    if ((dx * dx) + (dz * dz) <= 16) giantWorld.SetVoxel(4 + dx, y, 4 + dz, Voxel.CreateSolid(MaterialId.WoodRedwood));
        var giant = Engine();
        var verdict = giant.Push(giantWorld, giantPool, 4, 5, 0, crabVelocity, crabMassKg);
        Assert.Equal(TreeSectionState.Holds, verdict.State);
        Assert.False(giant.IsFalling);
        Assert.True(verdict.TensionStressPa < verdict.TensileFracturePa);
    }

    [Fact]
    public void CrabDeck_WalkingIntoASmallTree_PushesItOver_WithTheDeckMass()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -16, 24);
        Tree(world, 4, 8);
        MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(8, 8, MobilePlatformSettings.Default);
        // The deck front face (local +Z) stops 0.01 m short of the canopy (z = 6), level with the leaf cells.
        deck.Position = new Vector3(0f, 5f, 6f - deck.SizeZ - 0.01f);
        var engine = Engine();
        var verdict = engine.PushByPlatform(world, pool, deck, new Vector3(0f, 0f, 3f));
        Assert.Equal(TreeSectionState.Fails, verdict.State);
        Assert.True(engine.IsFalling);
        Assert.True(verdict.FallDirection.Z > 0.7f);

        var far = new MobileVoxelPlatform(8, 3, 8, MobilePlatformSettings.Default);
        far.Position = new Vector3(-40f, 5f, -40f);
        Assert.Equal(TreeSectionState.NotEvaluated, Engine().PushByPlatform(world, pool, far, new Vector3(0f, 0f, 3f)).State);
    }

    [Fact]
    public void Fall_AcrossAChunkBorder_LandsInTheNextChunk_WithMassConserved()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, 0, 31);
        Tree(world, 14, 4); // chunk x 0; it falls east into chunk x 1
        var engine = Engine();
        ChopUntilFall(engine, world, pool, 14, 4, out _);
        Assert.True(engine.IsFalling);
        StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        int woodInNextChunk = 0;
        for (int x = 16; x <= 24; x++)
            for (int y = 1; y <= 3; y++)
                if (MaterialRegistry.IsWood(world.GetVoxel(x, y, 4).Material)) woodInNextChunk++;
        Assert.True(woodInNextChunk > 0);
        Assert.Equal(0f, engine.FallUnplacedMassKg);
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);
    }

    [Fact]
    public void Fall_TowardAnUnloadedChunk_StopsAtTheLoadedEdge_WithMassConserved()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, 0, 15); // only chunk x 0 is loaded
        Tree(world, 13, 4);
        Assert.False(world.TryGetChunk(new ChunkCoord(1, 0, 0), out _));
        var engine = Engine();
        ChopUntilFall(engine, world, pool, 13, 4, out _);
        Assert.True(engine.IsFalling);
        StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        Assert.False(engine.IsFalling);
        Assert.False(world.TryGetChunk(new ChunkCoord(1, 0, 0), out _), "the landing does not create the unloaded chunk");
        Assert.Equal(0f, engine.FallUnplacedMassKg);
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);
    }

    [Fact]
    public void Fall_IntoWater_DisplacesTheWater_VolumeConserved_AndGivesASplash()
    {
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 24);
        Tree(world, 4, 4);
        // A pond east of the tree: full water cells at y = 1 (ground below, air above).
        for (int x = 6; x <= 14; x++)
            for (int z = 1; z <= 7; z++)
                world.SetVoxel(x, 1, z, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255));
        long water = FluidUnits(world);

        var engine = Engine();
        ChopUntilFall(engine, world, pool, 4, 4, out _);
        Assert.True(engine.IsFalling);
        var landed = StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        Assert.True(landed.FluidCellsEntered > 0, "the trunk landed in the pond");
        Assert.True(landed.SplashEnergyJoules > 0f);
        Assert.Equal(water, FluidUnits(world));
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);
    }

    [Theory]
    [InlineData(UniversalTreeSpeciesId.Oak)]
    [InlineData(UniversalTreeSpeciesId.Spruce)]
    public void GrownSurfaceTree_FellingFreesTheWholeLeafCrown(UniversalTreeSpeciesId species)
    {
        // A tree from the generator (broad leaves and needle leaves): every leaf cell leaves the grid with the falling body.
        var world = new VoxelWorld();
        var pool = new CopyOnWriteMicroBrickPool();
        Ground(world, -8, 20);
        ProceduralTreeGrowthEngine.GenerateTree(world, 4, 1, 4, species, TreeGrowthStage.Mature, 1234);
        var crown = new System.Collections.Generic.List<(int X, int Y, int Z)>();
        for (int x = -4; x <= 12; x++)
            for (int y = 1; y <= 16; y++)
                for (int z = -4; z <= 12; z++)
                    if (MaterialRegistry.IsLeaf(world.GetVoxel(x, y, z).Material)) crown.Add((x, y, z));
        Assert.NotEmpty(crown);
        var engine = Engine();
        var outcome = ChopUntilFall(engine, world, pool, 4, 4, out int strikes);
        Assert.True(engine.IsFalling, $"{species}: the tree did not fall in {strikes} strikes; last state {outcome.Section.State}");
        int left = 0;
        foreach (var c in crown) if (!world.GetVoxel(c.X, c.Y, c.Z).IsAir) left++;
        Assert.True(left == 0, $"{species}: {left} of {crown.Count} leaf cells stayed in the grid when the tree fell");
        var landed = StepUntilLanded(engine, world, pool, new Vector3(-100f), new Vector3(-99f));
        Assert.True(landed.Landed);
        Assert.Equal(engine.FallStartMassKg, engine.FallLandedMassKg, engine.FallStartMassKg * 1e-5f);
    }

    [Fact]
    public void TreeColumnRule_WithoutTheWorld_MatchesTheGenerator()
    {
        // A flat ground at y = 80 in every candidate column; the predicate must say yes exactly where the generator plants.
        var world = new VoxelWorld();
        const ulong seed = 0x3249654f4f44954UL;
        int planted = 0;
        for (int cx = -20; cx <= 20; cx++)
            for (int cz = -20; cz <= 20; cz++)
            {
                int x = (cx * VoxelChunk.SizeX) + 8, z = (cz * VoxelChunk.SizeZ) + 8;
                world.SetVoxel(x, 80, z, Voxel.CreateSolid(MaterialId.SoilLoam));
                var biome = Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.GetBiomeAt(seed, x, z);
                bool predicted = ProceduralTreeGrowthEngine.IsBiomeTreeColumn(seed, x, 80, z, biome);
                bool grew = ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(world, seed, x, 80, z, biome);
                Assert.Equal(predicted, grew);
                if (grew) planted++;
            }
        Assert.True(planted > 0, "some columns grow a tree");
    }

    private static long FluidUnits(VoxelWorld world)
    {
        long sum = 0;
        for (int x = -8; x <= 24; x++)
            for (int y = 0; y <= 12; y++)
                for (int z = -8; z <= 16; z++)
                {
                    Voxel v = world.GetVoxel(x, y, z);
                    if (v.IsFluid) sum += v.FluidVolume;
                }
        return sum;
    }
}
