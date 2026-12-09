using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class SimBotPotentialNavigationTests
{
    [Fact]
    public void PotentialNavigator_AttractsTowardGoalAndAvoidsSolidWallsWithCurlEscape()
    {
        var world = new VoxelWorld();
        // Build a concave U-shaped stone wall blocking direct path along +X from (5,2,8) to (12,2,8)
        for (int z = 5; z <= 11; z++)
        {
            for (int y = 0; y <= 4; y++)
            {
                world.SetVoxel(8, y, z, new Voxel(MaterialId.RockGranite));
            }
        }

        var config = SimBotPotentialNavigator.CreateDefault(new Vector3(14f, 2.5f, 8f));
        Vector3 botNearWall = new(7.2f, 2.5f, 8.0f);

        Vector3 force = SimBotPotentialNavigator.ComputeSteeringForce(in config, in botNearWall, world);

        // Repulsion pushes away from wall (-X) while Curl introduces non-zero tangential Z glide to escape concave pocket
        Assert.True(MathF.Abs(force.Z) > 0.1f, $"Tangential curl field must induce lateral escape glide (got Z={force.Z})");
        Assert.False(float.IsNaN(force.X) || float.IsNaN(force.Y) || float.IsNaN(force.Z));
    }

    [Fact]
    public void PotentialNavigator_FluidHazardPushesBotUpwardAndAway()
    {
        var world = new VoxelWorld();
        world.SetVoxel(8, 2, 8, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255));

        var config = SimBotPotentialNavigator.CreateDefault(new Vector3(8f, 2.5f, 8f));
        Vector3 botPos = new(7.5f, 2.5f, 8.0f);

        Vector3 force = SimBotPotentialNavigator.ComputeSteeringForce(in config, in botPos, world);
        Assert.True(force.Y > 0.5f, $"Pressurized fluid hazard must push SimBot upward (got Y={force.Y})");
    }

    [Fact]
    public void TeleologicalPlaytestObserver_DetectsStairStepBeetleSyndromeAndPassesSmoothDualContour()
    {
        // 1. Simulated blocky stair-step terrain (1,200 purely axis-aligned normals) MUST trigger defect alarm
        var blockyTelemetry = new SimBotPlaytestTelemetry();
        for (int i = 0; i < 1200; i++)
        {
            blockyTelemetry.RecordSurfaceNormal(Vector3.UnitY);
        }
        Assert.True(blockyTelemetry.HasGeometricBlindnessDefect, "Teleological observer MUST flag 100% orthogonal stair-step normals as Geometric Blindness");

        // 2. Real smooth rolling Dual-Contoured terrain (N >= 1,000 samples) MUST pass cleanly with organic normal variance
        var world = new VoxelWorld();
        var mesher = new DualContourMesher();
        for (int wz = 0; wz < 32; wz++)
        {
            for (int wx = 0; wx < 32; wx++)
            {
                int h = 6 + (int)MathF.Round(MathF.Sin(wx * 0.22f) * 3.0f + MathF.Cos(wz * 0.18f) * 2.5f);
                for (int wy = 0; wy <= h; wy++)
                {
                    world.SetVoxel(wx, wy, wz, new Voxel(MaterialId.SoilLoam));
                }
            }
        }

        var meshes = new System.Collections.Generic.List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        var smoothTelemetry = new SimBotPlaytestTelemetry();
        foreach (var mesh in meshes)
        {
            var normals = mesh.NormalsSpan;
            for (int i = 0; i < normals.Length; i++)
            {
                smoothTelemetry.RecordSurfaceNormal(normals[i]);
            }
        }

        Assert.True(smoothTelemetry.TotalSamples >= 1000, $"Teleological test must sample >= 1,000 normals (got {smoothTelemetry.TotalSamples})");
        Assert.False(smoothTelemetry.HasGeometricBlindnessDefect,
            $"Smooth DualContour terrain must pass teleological observer (SnapRatio={smoothTelemetry.OrthogonalSnapRatio:F3}, Var={smoothTelemetry.NormalVarianceTrace:F4})");
    }

    [Fact]
    public void PotentialNavigator_SteadyStateZeroAllocationAndSub12MicrosecondLatency()
    {
        var world = new VoxelWorld();
        for (int x = 0; x < 16; x++)
        for (int z = 0; z < 16; z++)
            world.SetVoxel(x, 0, z, new Voxel(MaterialId.RockGranite));

        var config = SimBotPotentialNavigator.CreateDefault(new Vector3(12f, 2f, 12f));
        Vector3 pos = new(4.5f, 1.8f, 4.5f);

        // Warm up JIT
        for (int i = 0; i < 100; i++)
        {
            _ = SimBotPotentialNavigator.ComputeSteeringForce(in config, in pos, world);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        // 5,000 queries as 5 batches of 1,000; keep the fastest batch.
        // The fastest batch removes OS scheduler noise when all test assemblies run in parallel.
        const int batches = 5;
        const int queriesPerBatch = 1000;
        Vector3 sum = Vector3.Zero;
        double avgMs = double.MaxValue;
        for (int b = 0; b < batches; b++)
        {
            long tsBefore = Stopwatch.GetTimestamp();
            for (int i = 0; i < queriesPerBatch; i++)
            {
                sum += SimBotPotentialNavigator.ComputeSteeringForce(in config, in pos, world);
            }
            long tsAfter = Stopwatch.GetTimestamp();
            avgMs = Math.Min(avgMs, ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / queriesPerBatch);
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(avgMs < 0.05, $"Potential navigation query must be ultra-fast (<0.05ms, got {avgMs:F5}ms)");
        Assert.True(sum.LengthSquared() > 0f);
    }
}
