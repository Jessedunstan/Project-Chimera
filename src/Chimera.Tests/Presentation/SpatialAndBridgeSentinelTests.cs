namespace Chimera.Tests.Presentation;

using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

/// <summary>
/// Programmatic enforcement suite for Option 1 (chimera-bridge-sentinel) and Option 2 (chimera-spatial-profiler).
/// Eliminates the "Paper Rule Fallacy" by turning presentation coverage tracking and 60Hz (16.66ms) spatial
/// meshing/physics budgets into permanent xUnit CI gates.
/// </summary>
[Collection(Chimera.Tests.PerfTestCollection.Name)]
public class SpatialAndBridgeSentinelTests
{
    [Fact]
    public void BridgeSentinel_CoverageMatrix_TracksAllCoreSubsystems()
    {
        string solutionDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string matrixPath = Path.Combine(solutionDir, "wiki", "presentation", "presentation_coverage_matrix.md");

        Assert.True(File.Exists(matrixPath), $"Presentation coverage matrix not found at {matrixPath}");

        string matrixContent = File.ReadAllText(matrixPath);

        string[] requiredCoreAnchors =
        {
            "GreedyVoxelMesher",
            "VoxelRaycast",
            "AabbVoxelCollider",
            "SpawnPointResolver",
            "VoxelShelterBuilder",
            "VoxelChunkStreamer",
            "GeologicalStratigraphyGenerator",
            "UniversalKineticStrikerEngine",
            "DfStructuralIntegrityScanner",
            "DfSubterraneanHydrologyEngine",
            "DfSubterraneanEcosystemEngine",
            "DfAtmosphericWeatherEngine",
            "SeveredLimbRenderEvent",
            "DfMinecartKinematicsEngine",
            "PawnNeedTracker",
            "PawnJobDriver3D",
            "EcologyRealizer",
            "DiluvianRainHazardEngine",
            "VoxelPathfinder",
            "AmbientMusicManager"
        };

        foreach (string anchor in requiredCoreAnchors)
        {
            Assert.Contains(anchor, matrixContent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void BridgeSentinel_WorldRenderSnapshot_ExposesAllRequiredChannelsWithoutNulls()
    {
        var snapshot = new WorldRenderSnapshot(microTickIndex: 120UL, simulationTickIndex: 2UL);

        Assert.Equal(120UL, snapshot.MicroTickIndex);
        Assert.Equal(2UL, snapshot.SimulationTickIndex);
        Assert.NotNull(snapshot.DirtyMeshes);
        Assert.NotNull(snapshot.Pawns);
        Assert.NotNull(snapshot.SeveredLimbs);
        Assert.NotNull(snapshot.CombatIkTargets);
        Assert.NotNull(snapshot.CaveInEvents);
    }

    [Fact]
    public void SpatialProfiler_GreedyVoxelMesher_AchievesOver75PercentQuadReduction_AndZeroSteadyStateAllocations()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));
        var granite = Voxel.CreateSolid(MaterialId.RockGranite);
        var water = new Voxel(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, VoxelFlags.Fluid | VoxelFlags.Transparent);

        // Fill bottom 8 layers with solid granite (16x8x16 = 2,048 solid voxels)
        for (int y = 0; y < 8; y++)
        {
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    chunk.SetVoxel(x, y, z, granite);
                }
            }
        }

        // Add a 4x1x4 subterranean water pool at y = 8
        for (int z = 4; z < 8; z++)
        {
            for (int x = 4; x < 8; x++)
            {
                chunk.SetVoxel(x, 8, z, water);
            }
        }

        var mesher = new GreedyVoxelMesher();
        var meshData = new ChunkMeshData(initialVertexCapacity: 2048, initialIndexCapacity: 3072);

        // Mandatory 64-iteration JIT warm-up to prevent cold-runner contention in CI
        for (int i = 0; i < 64; i++)
        {
            mesher.GenerateMesh(chunk, meshData);
        }

        // Verify dual-surface solid + fluid quad output
        Assert.True(meshData.QuadCount > 0, "Expected solid quads from greedy mesher.");
        Assert.True(meshData.FluidQuadCount > 0, "Expected fluid quads from greedy mesher.");

        // Naive outer surface of a 16x8x16 slab is 2*(16*16) + 4*(16*8) = 512 + 512 = 1,024 quads.
        // Greedy meshing merges coplanar faces into 6 quads for the slab (< 25 quads total with pool).
        const int naiveExposedFaces = 1024;
        float compressionRatio = 1.0f - ((float)meshData.QuadCount / naiveExposedFaces);
        Assert.True(compressionRatio >= 0.75f, $"Expected >= 75% quad reduction, got {compressionRatio:P1} ({meshData.QuadCount} quads).");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        const int benchmarkIterations = 20;
        for (int i = 0; i < benchmarkIterations; i++)
        {
            mesher.GenerateMesh(chunk, meshData);
        }

        sw.Stop();
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        double avgMsPerChunk = sw.Elapsed.TotalMilliseconds / benchmarkIterations;
        Assert.Equal(0, allocDelta);
        Assert.True(avgMsPerChunk < 15.0, $"Greedy chunk meshing exceeded budget: {avgMsPerChunk:F3} ms/chunk.");
    }

    [Fact]
    public void SpatialProfiler_GeologicalStratigraphy_SinglePassCavernSampling_WithinBudgetAndZeroAllocations()
    {
        var generator = new GeologicalStratigraphyGenerator(worldSeed: 1337420UL);

        // Warm-up
        for (int i = 0; i < 64; i++)
        {
            _ = generator.SampleVoxel(i, 24, i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        int airVoxels = 0;
        int solidVoxels = 0;

        // Sample a full 16x16x16 subterranean chunk volume (4,096 voxels) across cavern depth Y: 16..31
        for (int y = 16; y < 32; y++)
        {
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    StratumSample sample = generator.SampleVoxel(x, y, z);
                    if (sample.LayerType == StratigraphicLayerType.Air)
                    {
                        airVoxels++;
                    }
                    else
                    {
                        solidVoxels++;
                    }
                }
            }
        }

        sw.Stop();
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        Assert.Equal(0, allocDelta);
        Assert.Equal(VoxelChunk.TotalVoxels, airVoxels + solidVoxels);
#if DEBUG
        Assert.True(sw.Elapsed.TotalMilliseconds < 100.0, $"4,096-voxel 3D stratigraphy sampling took {sw.Elapsed.TotalMilliseconds:F2} ms in debug test runner.");
#else
        Assert.True(sw.Elapsed.TotalMilliseconds < 25.0, $"4,096-voxel 3D stratigraphy sampling took {sw.Elapsed.TotalMilliseconds:F2} ms.");
#endif
    }

    [Fact]
    public void SpatialProfiler_SweptAabbAndDdaRaycast_1000Iterations_Within60HzFrameBudget()
    {
        var world = new VoxelWorld();
        var limestone = Voxel.CreateSolid(MaterialId.RockLimestone);

        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 0, z, limestone);
            }
        }

        var body = new KinematicBodyState(new Vector3(8f, 1f, 8f), new Vector3(0.29f, 0.775f, 0.29f));
        var input = new KinematicInput(new Vector2(0.5f, 0.5f), false);
        var rayOrigin = new Vector3(8.5f, 10.0f, 8.5f);
        var rayDir = new Vector3(0f, -1f, 0f);

        // Mandatory 64-iteration JIT warm-up
        for (int i = 0; i < 64; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
            _ = VoxelRaycast.Cast(world, rayOrigin, rayDir, 20f, out _);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var sw = Stopwatch.StartNew();
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            AabbVoxelCollider.Step(world, ref body, input);
            _ = VoxelRaycast.Cast(world, rayOrigin, rayDir, 20f, out _);
        }

        sw.Stop();
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        Assert.Equal(0, allocDelta);
        // Debug builds under test harness without compiler optimizations allow a realistic threshold; Release runs < 1ms.
#if DEBUG
        Assert.True(sw.Elapsed.TotalMilliseconds < 100.0, $"1,000 swept AABB + 3D DDA raycast steps exceeded debug threshold ({sw.Elapsed.TotalMilliseconds:F2} ms).");
#else
        Assert.True(sw.Elapsed.TotalMilliseconds < 16.66, $"1,000 swept AABB + 3D DDA raycast steps exceeded 16.66ms frame budget ({sw.Elapsed.TotalMilliseconds:F2} ms).");
#endif
    }

    [Fact]
    public void BridgeSentinel_VoxelWorldRemeshLifecycle_SuccessiveEditsProduceUpdatedDirtyMeshesWithoutLoss()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var dirtyMeshes = new List<ChunkMeshData>();

        // 1. Initial floor generation
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockLimestone));
            }
        }

        int count1 = world.RemeshDirty(mesher, dirtyMeshes);
        Assert.Equal(1, count1);
        Assert.Single(dirtyMeshes);
        int initialQuads = dirtyMeshes[0].QuadCount;
        Assert.True(initialQuads > 0);

        // 2. Place a block on top of floor (0, 1, 0)
        dirtyMeshes.Clear();
        bool placed = world.PlaceOrSealVoxel(0, 1, 0, MaterialId.RockGranite, out _);
        Assert.True(placed);

        int count2 = world.RemeshDirty(mesher, dirtyMeshes);
        Assert.Equal(1, count2);
        Assert.Single(dirtyMeshes);
        int postPlaceQuads = dirtyMeshes[0].QuadCount;
        // Placing a 1x1 block on a planar floor introduces exposed vertical side faces
        Assert.NotEqual(initialQuads, postPlaceQuads);

        // 3. Successive edit: Mine that same block (0, 1, 0)
        dirtyMeshes.Clear();
        bool mined = world.MineVoxel(0, 1, 0, out var minedMat);
        Assert.True(mined);
        Assert.Equal(MaterialId.RockGranite, minedMat);

        int count3 = world.RemeshDirty(mesher, dirtyMeshes);
        Assert.Equal(1, count3);
        Assert.Single(dirtyMeshes);
        int postMineQuads = dirtyMeshes[0].QuadCount;
        // Once mined, mesh returns back to planar floor quad count
        Assert.Equal(initialQuads, postMineQuads);
    }

    [Fact]
    public void BridgeSentinel_MultiTickRemeshQueue_GuaranteesLosslessDeliveryAcrossFrames()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();
        var meshQueue = new System.Collections.Concurrent.ConcurrentQueue<ChunkMeshData>();

        // Simulate 3 consecutive 60Hz worker ticks editing distinct chunk columns (interior voxel)
        for (int tick = 0; tick < 3; tick++)
        {
            int cx = tick * 16;
            world.SetVoxel(cx + 8, 8, 8, Voxel.CreateSolid(MaterialId.RockGranite));

            var dirtyMeshes = new List<ChunkMeshData>();
            world.RemeshDirty(mesher, dirtyMeshes);
            foreach (var m in dirtyMeshes)
            {
                meshQueue.Enqueue(m);
            }
        }

        // Simulate a frame render step occurring after all 3 worker ticks completed
        var receivedMeshes = new List<ChunkMeshData>();
        while (meshQueue.TryDequeue(out var mesh))
        {
            receivedMeshes.Add(mesh);
        }

        // Lossless Invariant: Exactly 3 chunk meshes were produced and 100% were delivered
        Assert.Equal(3, receivedMeshes.Count);
        Assert.Contains(receivedMeshes, m => m.Coord == new ChunkCoord(0, 0, 0));
        Assert.Contains(receivedMeshes, m => m.Coord == new ChunkCoord(1, 0, 0));
        Assert.Contains(receivedMeshes, m => m.Coord == new ChunkCoord(2, 0, 0));
    }
}
