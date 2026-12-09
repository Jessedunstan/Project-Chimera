using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class SimBotPlaytestHarnessTests
{
    [Fact]
    public void SimBotPlaytest_10000Ticks_OnRealSeed1337Terrain_TraversesSmoothWatertightWorldWithZeroAlloc()
    {
        // 1. Generate an authentic 4x4 chunk patch of Seed 1337UL rolling terrain (zero synthetic walls)
        const ulong seed = 1337UL;
        var stratigraphy = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(seed);
        var world = new VoxelWorld();

        // Procedurally resolve a dry-land spawn anchor above SeaLevelY on Seed 1337UL (Law V: zero hardcoded spawn coords)
        int spawnX = 16;
        int spawnZ = 16;
        int surfY = stratigraphy.GetSurfaceElevation(spawnX, spawnZ);
        for (int radius = 0; radius <= 96 && surfY <= stratigraphy.SeaLevelY + 3; radius += 8)
        {
            for (int dz = -radius; dz <= radius && surfY <= stratigraphy.SeaLevelY + 3; dz += 8)
            {
                for (int dx = -radius; dx <= radius; dx += 8)
                {
                    int candidateY = stratigraphy.GetSurfaceElevation(16 + dx, 16 + dz);
                    if (candidateY > stratigraphy.SeaLevelY + 3)
                    {
                        spawnX = 16 + dx;
                        spawnZ = 16 + dz;
                        surfY = candidateY;
                        break;
                    }
                }
            }
        }
        int baseChunkX = (int)MathF.Floor(spawnX / 16.0f);
        int baseChunkY = (int)MathF.Floor(surfY / 16.0f);
        int baseChunkZ = (int)MathF.Floor(spawnZ / 16.0f);

        for (int cy = baseChunkY - 1; cy <= baseChunkY + 1; cy++)
        {
            for (int cz = baseChunkZ - 2; cz <= baseChunkZ + 2; cz++)
            {
                for (int cx = baseChunkX - 2; cx <= baseChunkX + 2; cx++)
                {
                    world.GenerateSingleChunk(stratigraphy, cavernGen, new ChunkCoord(cx, cy, cz));
                }
            }
        }

        // 2. Mesh the entire real-seed region via watertight 17x17x17 DualContourMesher
        var mesher = new DualContourMesher();
        var meshes = new List<ChunkMeshData>(128);
        world.RemeshDirty(mesher, meshes);

        // 3. Instantiate embodied SimBot at real surface spawn elevation
        var spawnFeet = new Vector3(spawnX + 0.5f, surfY + 1.5f, spawnZ + 0.5f);
        var harness = new SimBotPlaytestHarness(spawnFeet, stratigraphy, patrolRadiusMeters: 18.0f);

        // Teleological Anti-Beetle audit over the real-seed meshes (N >= 1,000 normals + seam continuity)
        harness.AuditMeshesTeleologically(meshes, world);

        // Warm up JIT for 60 ticks
        for (ulong t = 0; t < 60; t++)
        {
            harness.StepMicroTick(t, world);
        }

        // 4. Execute 10,000 discrete 60Hz ticks (~2.78 minutes of simulated gameplay) with strict 0-byte GC check
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        const ulong simTicks = 10000UL;
        for (ulong t = 60; t < 60 + simTicks; t++)
        {
            harness.StepMicroTick(t, world);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;

        SimBotPlaytestReport report = harness.BuildReport();

        // Assertions: 0-byte GC, genuine physical locomotion, >=1,000 normals sampled, 0 seam cracks, 0 trapped headroom
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(report.TotalDistanceMeters > 50.0f, $"SimBot must traverse significant real terrain distance (got {report.TotalDistanceMeters:F1}m)");
        Assert.True(report.WaypointsReached >= 2, $"SimBot must reach multiple procedural waypoints (got {report.WaypointsReached})");
        Assert.True(report.ChunksVisited >= 2, $"SimBot must cross multiple chunk boundaries (got {report.ChunksVisited})");
        Assert.True(report.Telemetry.TotalSamples >= 1000, $"Teleological audit must sample >= 1,000 normals (got {report.Telemetry.TotalSamples})");
        Assert.Equal(0, report.Telemetry.SeamCrackViolations);
        Assert.Equal(0, report.Telemetry.TrappedHeadroomViolations);
        Assert.False(report.Telemetry.HasGeometricBlindnessDefect,
            $"Real Seed 1337 DualContour terrain must pass Anti-Beetle audit (SnapRatio={report.Telemetry.OrthogonalSnapRatio:F3}, Var={report.Telemetry.NormalVarianceTrace:F4})");
        Assert.True(report.PassedAllPlaytestGates, "All SimBot automated playtest gates must pass green");
        Assert.True(elapsedMs < 1500.0, $"10,000 SimBot playtest ticks must finish rapidly (took {elapsedMs:F1}ms)");
    }
}
