using System;
using System.Numerics;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests;

public class GroundClastAndTurfWearTests
{
    private static (int TotalCount, float TotalMass) SumMacroClasts(GroundClastAndTurfWearEngine engine)
    {
        int count = 0;
        float mass = 0.0f;
        var cells = engine.Cells;
        for (int i = 0; i < cells.Length; i++)
        {
            count += cells[i].SettledClastCount;
            mass += cells[i].SettledClastMassKg;
        }
        return (count, mass);
    }

    [Fact]
    public void GrassToPathToMud_EmergesFromTrampleAndMoisture()
    {
        var engine = new GroundClastAndTurfWearEngine(gridSize: 16, cellSpacingMeters: 1.0f);
        engine.ConfigureOrigin(0.0f, 0.0f);
        engine.InitializeCell(8, 8, baseElevationM: 10.0f, turfCover01: 1.0f, moisture01: 0.72f, settledClastCount: 12, avgClastMassKg: 0.8f, surfaceKind: 0);

        float initialTurf = engine.Cells[(8 * 16) + 8].TurfCover01;
        float initialHeight = engine.SampleEffectiveHeight(0.5f, 0.5f);

        int totalAwakened = 0;
        for (int step = 0; step < 30; step++)
        {
            totalAwakened += engine.ApplyActorFootstepOrKick(
                worldX: 0.5f,
                worldZ: 0.5f,
                contactAreaM2: 0.025f,
                normalForceNewtons: 1100.0f,
                tangentVelX: 3.2f,
                tangentVelZ: 0.4f,
                isInsideActiveBubble: true,
                dt: 0.05f);
        }

        // Negative normal force must never regrow grass
        float turfBeforeNegative = engine.Cells[(8 * 16) + 8].TurfCover01;
        engine.ApplyActorFootstepOrKick(0.5f, 0.5f, 0.025f, -500.0f, 0.0f, 0.0f, true, 0.05f);
        Assert.Equal(turfBeforeNegative, engine.Cells[(8 * 16) + 8].TurfCover01);

        ref readonly var cell = ref engine.Cells[(8 * 16) + 8];
        Assert.True(cell.TurfCover01 < initialTurf * 0.35f);
        Assert.True(cell.MudSlurry01 > 0.45f);
        Assert.True(engine.SampleEffectiveHeight(0.5f, 0.5f) < initialHeight);
        Assert.True(totalAwakened > 0);
        Assert.True(engine.ActiveClastCount > 0);
    }

    [Fact]
    public void ActiveClast_ConservesMassAcrossSleepAndBubbleExit_ZeroAlloc()
    {
        var engine = new GroundClastAndTurfWearEngine(gridSize: 16, cellSpacingMeters: 1.0f);
        engine.ConfigureOrigin(0.0f, 0.0f);
        for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
                engine.InitializeCell(x, z, baseElevationM: 5.0f, turfCover01: 0.2f, moisture01: 0.1f, settledClastCount: 4, avgClastMassKg: 1.2f, surfaceKind: 1);

        var (initialCount, initialMass) = SumMacroClasts(engine);

        int awakened = engine.ApplyActorFootstepOrKick(
            worldX: 0.5f,
            worldZ: 0.5f,
            contactAreaM2: 0.028f,
            normalForceNewtons: 950.0f,
            tangentVelX: 2.5f,
            tangentVelZ: 0.0f,
            isInsideActiveBubble: true,
            dt: 0.016f);

        Assert.True(awakened >= 2);
        Assert.Equal(awakened, engine.ActiveClastCount);

        // Step physics until all kicked clasts land, lose energy, and sleep back into macro ground cells
        int sleptTotal = 0;
        for (int tick = 0; tick < 240; tick++)
        {
            sleptTotal += engine.StepActiveClasts(new Vector2(0.0f, 0.0f), observerX: 0.5f, observerZ: 0.5f, dt: 1.0f / 60.0f);
        }

        Assert.Equal(awakened, sleptTotal);
        Assert.Equal(0, engine.ActiveClastCount);

        // Verify strict conservation of total SettledClastCount & SettledClastMassKg (even across grid/bubble boundaries)
        var (finalCount, finalMass) = SumMacroClasts(engine);
        Assert.Equal(initialCount, finalCount);
        Assert.InRange(finalMass, initialMass - 0.01f, initialMass + 0.01f);

        // Verify bubble-exit sleep & hydraulic flood entrainment
        engine.BubbleRadiusMeters = 6.0f;
        Assert.True(engine.SpawnDynamicClast(new Vector3(0.5f, 6.0f, 0.5f), new Vector3(15.0f, 2.0f, 0.0f), 0.08f, 1.5f, 0));
        int sleptOutOfBubble = 0;
        for (int tick = 0; tick < 60; tick++)
        {
            sleptOutOfBubble += engine.StepActiveClasts(Vector2.Zero, observerX: -12.0f, observerZ: 0.0f, dt: 1.0f / 60.0f);
        }
        Assert.Equal(1, sleptOutOfBubble);
        Assert.Equal(0, engine.ActiveClastCount);

        int floodAwakened = 0;
        for (int tick = 0; tick < 60; tick++)
        {
            floodAwakened += engine.StepErosionAndRecovery(0.8f, new Vector2(4.0f, 0.0f), 0.5f, 0.5f, 1.0f / 60.0f);
        }
        Assert.True(floodAwakened > 0);
        engine.ClearActiveClasts();

        // Warmup + strict 0-byte steady-state GC allocation check across all 3 simulation loops
        engine.ApplyActorFootstepOrKick(0.5f, 0.5f, 0.028f, 800.0f, 1.0f, 0.0f, false, 1.0f / 60.0f);
        engine.StepErosionAndRecovery(0.1f, Vector2.Zero, 0.5f, 0.5f, 1.0f / 60.0f);
        engine.StepActiveClasts(Vector2.Zero, 0.5f, 0.5f, 1.0f / 60.0f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            engine.ApplyActorFootstepOrKick(0.5f, 0.5f, 0.028f, 800.0f, 1.0f, 0.0f, false, 1.0f / 60.0f);
            engine.StepErosionAndRecovery(0.1f, Vector2.Zero, 0.5f, 0.5f, 1.0f / 60.0f);
            engine.StepActiveClasts(Vector2.Zero, 0.5f, 0.5f, 1.0f / 60.0f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void SyncWearToVoxelCell_MutatesTurfMoistureAndMudSilt()
    {
        var engine = new GroundClastAndTurfWearEngine(gridSize: 16, cellSpacingMeters: 1.0f);
        engine.ConfigureOrigin(0.0f, 0.0f);
        engine.InitializeCell(8, 8, baseElevationM: 10.0f, turfCover01: 0.95f, moisture01: 0.80f, settledClastCount: 2, avgClastMassKg: 0.5f, surfaceKind: 0);

        for (int i = 0; i < 25; i++)
        {
            engine.ApplyActorFootstepOrKick(0.5f, 0.5f, 0.025f, 1100.0f, 3.0f, 0.0f, false, 0.05f);
        }

        var vox = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam).WithFloraTurfGrowth(0.95f).WithMoisture(0.10f);
        int changed = engine.SyncWearToVoxelCell(0.5f, 0.5f, ref vox);

        Assert.Equal(1, changed);
        Assert.True(vox.Sliders.FloraTurfGrowthByte < 115);
        Assert.True(vox.Sliders.MoistureByte >= 180);
        byte siltLevel = (byte)((vox.Sliders.StructuralStrainAndSiltByte & Chimera.Core.Voxels.VoxelSliderVector.SiltMask) >> Chimera.Core.Voxels.VoxelSliderVector.SiltShift);
        Assert.True(siltLevel >= 1);
        Assert.Equal(0, engine.SyncWearToVoxelCell(0.5f, 0.5f, ref vox));

        // Guard edge cases: Air, MaterialId.None, out-of-bounds/NaN, and Bedrock (SurfaceKind == 2) must return 0
        var airVox = Chimera.Core.Voxels.Voxel.Air;
        Assert.Equal(0, engine.SyncWearToVoxelCell(0.5f, 0.5f, ref airVox));

        var noneVox = new Chimera.Core.Voxels.Voxel(Chimera.Core.Macro.Materials.MaterialId.None, 10000, 0, 0, 0, 0, default);
        Assert.Equal(0, engine.SyncWearToVoxelCell(0.5f, 0.5f, ref noneVox));

        var solidVox = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam);
        Assert.Equal(0, engine.SyncWearToVoxelCell(9999.0f, 0.5f, ref solidVox));
        Assert.Equal(0, engine.SyncWearToVoxelCell(float.NaN, 0.5f, ref solidVox));

        engine.InitializeCell(8, 8, 10.0f, 0.0f, 0.0f, 0, 0.5f, surfaceKind: 2);
        Assert.Equal(0, engine.SyncWearToVoxelCell(0.5f, 0.5f, ref solidVox));
    }

    [Fact]
    public void GreedyVoxelMesher_EncodesZeroTurfAndMudSiltWithoutFallbackCheat()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var mesher = new Chimera.Core.Voxels.GreedyVoxelMesher();
        var coord = new Chimera.Core.Voxels.ChunkCoord(0, 0, 0);
        var chunk = world.GetOrCreateChunk(coord);

        // Two isolated topsoil voxels inside air: lush turf (x=2) vs completely trampled wet muddy path (x=6)
        var lushSoil = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam)
            .WithFloraTurfGrowth(0.85f)
            .WithMoisture(0.30f)
            .WithMudSiltLevel(0);
        var trampledMud = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.SoilLoam)
            .WithFloraTurfGrowth(0.0f)
            .WithMoisture(0.85f)
            .WithMudSiltLevel(3);

        chunk.SetVoxel(2, 14, 2, lushSoil);
        chunk.SetVoxel(6, 14, 2, trampledMud);

        var mesh = new Chimera.Core.Voxels.ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        bool foundLush = false;
        bool foundTrampledMud = false;
        var normals = mesh.NormalsSpan;
        var uv2s = mesh.UV2sSpan;

        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (normals[i].Y < 0.7f) continue;

            float moisture = uv2s[i].X;
            float floraByte = MathF.Floor(uv2s[i].Y % Chimera.Core.Voxels.GreedyVoxelMesher.LookCodeStride);

            if (floraByte > 200.0f && moisture >= 0.25f && moisture <= 0.35f)
            {
                foundLush = true;
            }
            if (floraByte == 0.0f && moisture >= 0.80f)
            {
                foundTrampledMud = true;
            }
        }

        Assert.True(foundLush, "Expected upward face encoding lush turf (flora > 200).");
        Assert.True(foundTrampledMud, "Expected upward face encoding trampled muddy path (flora=0, moisture>=0.80) without fake 0->217 fallback.");
    }

    [Fact]
    public void CaveIn_StampsShatterSlidersAndEmitsSettlingRockfallClasts_ZeroAlloc()
    {
        var world = new Chimera.Core.Voxels.VoxelWorld();
        var chunk = world.GetOrCreateChunk(new Chimera.Core.Voxels.ChunkCoord(0, 0, 0));

        // Solid bedrock floor at y = 0..5 across scan area
        var granite = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockGranite);
        for (int z = 2; z <= 12; z++)
            for (int x = 2; x <= 12; x++)
                for (int y = 0; y <= 5; y++)
                    chunk.SetVoxel(x, y, z, granite);

        // Unsupported floating overhang of sandstone at y = 12 above air void
        var sandstone = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockSandstone);
        chunk.SetVoxel(7, 12, 7, sandstone);
        chunk.SetVoxel(8, 12, 7, sandstone);
        chunk.SetVoxel(9, 12, 7, sandstone);

        Span<Chimera.Core.Macro.Geology.DfCaveInEvent> events = new Chimera.Core.Macro.Geology.DfCaveInEvent[16];
        int evCount = Chimera.Core.Macro.Geology.DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(world, 7, 12, 7, events, scanRadius: 4, scanHeight: 6);

        Assert.True(evCount >= 1);
        Assert.True(events[0].TriggeredCollapse);

        // Landed cave-in voxel at y = 6 must carry physical impact shatter strain + aggregate gravel
        var landed = world.GetVoxel(events[0].X, events[0].ImpactY, events[0].Z);
        Assert.True(landed.IsSolid);
        Assert.True(landed.Sliders.AggregateGravelByte > 0);
        Assert.True(landed.Sliders.StrainQuantum > 0);

        // Forward into GroundClastAndTurfWearEngine and verify clasts spawn, bounce, and settle cleanly (0-alloc)
        var clastEngine = new GroundClastAndTurfWearEngine(32, 1.0f);
        clastEngine.ConfigureOrigin(7.5f, 7.5f);
        for (int gz = 0; gz < 32; gz++)
            for (int gx = 0; gx < 32; gx++)
                clastEngine.InitializeCell(gx, gz, 6.0f, 0.0f, 0.1f, 0, 1.0f, 1);

        var (beforeMacroCount, _) = SumMacroClasts(clastEngine);
        int emitted = clastEngine.EmitCaveInRockfallClasts(in events[0], 7.5f, 7.5f);
        Assert.True(emitted >= 2);
        Assert.Equal(emitted, clastEngine.ActiveClastCount);

        for (int tick = 0; tick < 300; tick++)
            clastEngine.StepActiveClasts(Vector2.Zero, 7.5f, 7.5f, 1.0f / 60.0f);

        Assert.Equal(0, clastEngine.ActiveClastCount);
        var (afterMacroCount, _) = SumMacroClasts(clastEngine);
        Assert.Equal(beforeMacroCount + emitted, afterMacroCount);

        // 0-byte steady-state GC allocation check across active EmitCaveInRockfallClasts + StepActiveClasts cycles
        clastEngine.EmitCaveInRockfallClasts(in events[0], 7.5f, 7.5f);
        clastEngine.StepActiveClasts(Vector2.Zero, 7.5f, 7.5f, 1.0f / 60.0f);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            if (i % 50 == 0) clastEngine.EmitCaveInRockfallClasts(in events[0], 7.5f, 7.5f);
            clastEngine.StepActiveClasts(Vector2.Zero, 7.5f, 7.5f, 1.0f / 60.0f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }
}
