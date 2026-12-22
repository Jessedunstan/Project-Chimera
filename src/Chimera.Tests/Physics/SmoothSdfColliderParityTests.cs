using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Physics;

/// <summary>
/// Phase 1A verification: Authoritative Core Smooth SDF (<see cref="SmoothVoxelSdfEvaluator"/>)
/// shared between <see cref="DualContourMesher"/> and <see cref="AabbVoxelCollider.Step"/>.
/// </summary>
public sealed class SmoothSdfColliderParityTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private readonly ITestOutputHelper _output;

    public SmoothSdfColliderParityTests(ITestOutputHelper output) => _output = output;

    private static VoxelWorld CreatePure27TapRampWorld(int minX, int maxX, int minZ, int maxZ, float baseHeight, float slopeX, float slopeZ)
    {
        var world = new VoxelWorld();
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                int topY = (int)MathF.Floor(baseHeight + slopeX * x + slopeZ * z);
                for (int y = 0; y <= topY; y++)
                {
                    MaterialId mat = y == topY ? MaterialId.SoilLoam : MaterialId.RockGranite;
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(mat));
                }
            }
        }
        return world;
    }

    private static bool TrySampleMeshHeightAt(
        IReadOnlyList<ChunkMeshData> meshes,
        float worldX,
        float worldZ,
        float expectedY,
        out float meshY)
    {
        meshY = 0f;
        float bestDist = float.MaxValue;
        bool found = false;

        for (int m = 0; m < meshes.Count; m++)
        {
            ChunkMeshData mesh = meshes[m];
            int cx = mesh.Coord.X * VoxelChunk.SizeX;
            int cy = mesh.Coord.Y * VoxelChunk.SizeY;
            int cz = mesh.Coord.Z * VoxelChunk.SizeZ;

            if (worldX < cx - 0.5f || worldX > cx + VoxelChunk.SizeX + 0.5f ||
                worldZ < cz - 0.5f || worldZ > cz + VoxelChunk.SizeZ + 0.5f)
            {
                continue;
            }

            var verts = mesh.VerticesSpan;
            var indices = mesh.IndicesSpan;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = verts[indices[i]];
                Vector3 b = verts[indices[i + 1]];
                Vector3 c = verts[indices[i + 2]];

                float ax = cx + a.X, az = cz + a.Z;
                float bx = cx + b.X, bz = cz + b.Z;
                float cxv = cx + c.X, czv = cz + c.Z;

                if (PointInTriangle2D(worldX, worldZ, ax, az, bx, bz, cxv, czv, out float u, out float v, out float w))
                {
                    float y = cy + (u * a.Y + v * b.Y + w * c.Y);
                    float dist = MathF.Abs(y - expectedY);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        meshY = y;
                        found = true;
                    }
                }
            }
        }

        return found;
    }

    private static bool PointInTriangle2D(
        float px, float pz,
        float ax, float az,
        float bx, float bz,
        float cx, float cz,
        out float u, out float v, out float w)
    {
        float v0x = bx - ax, v0z = bz - az;
        float v1x = cx - ax, v1z = cz - az;
        float v2x = px - ax, v2z = pz - az;

        float denom = (v0x * v1z) - (v1x * v0z);
        if (MathF.Abs(denom) < 1e-7f)
        {
            u = v = w = 0f;
            return false;
        }

        float invDenom = 1.0f / denom;
        v = ((v2x * v1z) - (v1x * v2z)) * invDenom;
        w = ((v0x * v2z) - (v2x * v0z)) * invDenom;
        u = 1.0f - v - w;

        const float eps = -1e-4f;
        return u >= eps && v >= eps && w >= eps;
    }

    [Fact]
    public void SmoothSdfSurfaceHeight_MatchesColliderRestingY_OnPure27TapSlope_AndStratigraphyTerrain()
    {
        // Case 1: Pure 27-tap sloped ramp (stratigraphy == null) — previously snapped to 1m stair-steps!
        var rampWorld = CreatePure27TapRampWorld(-4, 24, -4, 24, baseHeight: 8.0f, slopeX: 0.35f, slopeZ: 0.15f);
        var rampMesher = new DualContourMesher(stratigraphy: null) { EnableAdaptiveOctreeCollapse = false };
        var rampMeshes = new List<ChunkMeshData>();
        rampWorld.RemeshDirty(rampMesher, rampMeshes);

        var heroHalf = new Vector3(0.29f, 0.775f, 0.29f);
        float maxSdfDeltaRamp = 0f;
        float maxMeshDeltaRamp = 0f;

        float[] sampleCoords = { 4.25f, 6.50f, 8.75f, 11.30f, 13.80f };
        foreach (float sx in sampleCoords)
        {
            float sz = 8.40f + 0.3f * sx;
            Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
                rampWorld, null, sx, sz, 4.0f, 22.0f, null, out float sdfY, out _));

            // Drop hero 1.5m above the ramp and let it settle via AabbVoxelCollider.Step
            var body = new KinematicBodyState(new Vector3(sx, sdfY + 1.5f, sz), heroHalf);
            for (int t = 0; t < 120; t++)
            {
                AabbVoxelCollider.Step(rampWorld, ref body, KinematicInput.Idle, stratigraphy: null);
            }

            Assert.True(body.IsGrounded, $"Hero must settle grounded at ({sx:F2}, {sz:F2}).");

            float densityAtFeet = SmoothVoxelSdfEvaluator.SampleDensity(rampWorld, null, body.Position.X, body.Position.Y, body.Position.Z);
            float sdfDelta = MathF.Abs(body.Position.Y - sdfY);
            maxSdfDeltaRamp = MathF.Max(maxSdfDeltaRamp, sdfDelta);

            Assert.True(MathF.Abs(densityAtFeet - SmoothVoxelSdfEvaluator.IsoLevel) < 1e-3f,
                $"Resting feet density ({densityAtFeet:F5}) must match IsoLevel.");
            Assert.True(sdfDelta < 0.005f, $"Resting Y ({body.Position.Y:F4}) must match SmoothSDF ({sdfY:F4}) within 5mm.");

            if (TrySampleMeshHeightAt(rampMeshes, sx, sz, sdfY, out float meshY))
            {
                float meshDelta = MathF.Abs(body.Position.Y - meshY);
                maxMeshDeltaRamp = MathF.Max(maxMeshDeltaRamp, meshDelta);
                Assert.True(meshDelta < 0.08f, $"Resting Y ({body.Position.Y:F4}) must closely match DualContourMesher surface ({meshY:F4}).");
            }
        }

        // Case 2: Intact TEST SEED stratigraphy terrain (centered at seed's dry SpawnPointResolver location)
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        Vector3 spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, TestSeed);
        var spawnChunk = VoxelWorld.WorldToChunk((int)spawn.X, (int)spawn.Y, (int)spawn.Z, out _, out _, out _);
        var stratWorld = new VoxelWorld();
        stratWorld.GenerateRegion(
            strat,
            new ChunkCoord(spawnChunk.X - 2, Math.Max(0, spawnChunk.Y - 2), spawnChunk.Z - 2),
            new ChunkCoord(spawnChunk.X + 2, spawnChunk.Y + 2, spawnChunk.Z + 2));
        var stratMesher = new DualContourMesher(strat) { EnableAdaptiveOctreeCollapse = false };
        var stratMeshes = new List<ChunkMeshData>();
        stratWorld.RemeshDirty(stratMesher, stratMeshes);

        float maxSdfDeltaStrat = 0f;
        float maxMeshDeltaStrat = 0f;
        int testedStratPoints = 0;

        for (int i = 0; i < 6; i++)
        {
            float wx = spawn.X + 1.2f + (i * 2.1f);
            float wz = spawn.Z + 1.4f + (i * 1.6f);
            float approxY = strat.GetContinuousSurfaceElevation(wx, wz);
            if (approxY <= strat.SeaLevelY + 1.0f) continue;
            if (!SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(stratWorld, strat, wx, wz, approxY - 3.0f, approxY + 3.0f, approxY, out float sdfY, out Vector3 norm) ||
                norm.Y < 0.72f)
            {
                continue;
            }

            var body = new KinematicBodyState(new Vector3(wx, sdfY + 1.5f, wz), heroHalf);
            for (int t = 0; t < 120; t++)
            {
                AabbVoxelCollider.Step(stratWorld, ref body, KinematicInput.Idle, strat);
            }

            Assert.False(body.InFluid);
            Assert.True(body.IsGrounded, $"Hero must settle grounded at ({wx:F2}, {wz:F2}), y={body.Position.Y:F3}, sdfY={sdfY:F3}.");
            float sdfDelta = MathF.Abs(body.Position.Y - sdfY);
            maxSdfDeltaStrat = MathF.Max(maxSdfDeltaStrat, sdfDelta);
            Assert.True(sdfDelta < 0.005f, $"Strat resting Y ({body.Position.Y:F4}) vs SmoothSDF ({sdfY:F4}) delta={sdfDelta:F5}");

            if (TrySampleMeshHeightAt(stratMeshes, wx, wz, sdfY, out float meshY))
            {
                float meshDelta = MathF.Abs(body.Position.Y - meshY);
                maxMeshDeltaStrat = MathF.Max(maxMeshDeltaStrat, meshDelta);
                Assert.True(meshDelta < 0.08f, $"Strat resting Y ({body.Position.Y:F4}) vs DualContourMesher ({meshY:F4}) delta={meshDelta:F5}");
            }
            testedStratPoints++;
        }

        Assert.True(testedStratPoints >= 3);
        _output.WriteLine($"Ramp maxSdfDelta={maxSdfDeltaRamp:F5}m maxMeshDelta={maxMeshDeltaRamp:F4}m | Strat({testedStratPoints}) maxSdfDelta={maxSdfDeltaStrat:F5}m maxMeshDelta={maxMeshDeltaStrat:F4}m");
    }

    [Fact]
    public void SmoothSlopeTraversal_1200Steps_ZeroByteSteadyStateGc_AndNoStuckOrFallThrough()
    {
        var world = CreatePure27TapRampWorld(-8, 64, -8, 64, baseHeight: 8.0f, slopeX: 0.25f, slopeZ: 0.10f);
        var heroHalf = new Vector3(0.29f, 0.775f, 0.29f);

        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, null, 2.5f, 2.5f, 4.0f, 16.0f, null, out float startY, out _));
        var body = new KinematicBodyState(new Vector3(2.5f, startY, 2.5f), heroHalf)
        {
            Flags = KinematicCollisionFlags.Grounded
        };

        var walkUphill = new KinematicInput(new Vector2(1.0f, 0.4f), jump: false, moveSpeed: 4.3f);

        // Mandatory JIT warm-up
        for (int i = 0; i < 64; i++)
        {
            AabbVoxelCollider.Step(world, ref body, in walkUphill, stratigraphy: null);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        float maxTickDy = 0f;
        float minStepProgress = float.MaxValue;
        float prevY = body.Position.Y;
        Vector3 prevPos = body.Position;

        bool allGrounded = true;
        bool neverFellThrough = true;
        int failedTick = -1;

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 1200; t++)
        {
            // Walk uphill for 600 ticks, then reverse downhill for 600 ticks
            KinematicInput input = t < 600
                ? new KinematicInput(new Vector2(1.0f, 0.4f), jump: false, moveSpeed: 4.3f)
                : new KinematicInput(new Vector2(-1.0f, -0.4f), jump: false, moveSpeed: 4.3f);

            AabbVoxelCollider.Step(world, ref body, in input, stratigraphy: null);

            float dy = MathF.Abs(body.Position.Y - prevY);
            maxTickDy = MathF.Max(maxTickDy, dy);
            float horizMove = Vector2.Distance(new Vector2(body.Position.X, body.Position.Z), new Vector2(prevPos.X, prevPos.Z));
            minStepProgress = MathF.Min(minStepProgress, horizMove);

            if (!body.IsGrounded && allGrounded) { allGrounded = false; failedTick = t; }
            if (body.Position.Y <= 6.0f && neverFellThrough) { neverFellThrough = false; failedTick = t; }
            prevY = body.Position.Y;
            prevPos = body.Position;
        }
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        Assert.Equal(0, allocDelta);
        Assert.True(allGrounded, $"Body lost ground at tick {failedTick} ({body.Position})");
        Assert.True(neverFellThrough, $"Body fell through slope at tick {failedTick} ({body.Position.Y:F2})");
        Assert.True(maxTickDy < 0.08f, $"Slope traversal must be smooth without 1m jumps (maxTickDy={maxTickDy:F4}m).");
        Assert.True(minStepProgress > 0.02f, $"Body must never get stuck on voxel seams (minHorizStep={minStepProgress:F4}m).");
        _output.WriteLine($"1200 smooth steps: alloc={allocDelta}B, maxTickDy={maxTickDy:F4}m, minHorizStep={minStepProgress:F4}m, endPos={body.Position}");
    }

    [Fact]
    public void StratigraphySlopeTraversal_1200Steps_ZeroByteSteadyStateGc_AndSmoothParity()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        Vector3 spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, TestSeed);
        int baseX = (int)MathF.Floor(spawn.X);
        int baseZ = (int)MathF.Floor(spawn.Z);

        var world = new VoxelWorld();
        for (int z = baseZ - 12; z <= baseZ + 80; z++)
        {
            for (int x = baseX - 12; x <= baseX + 80; x++)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                for (int y = Math.Max(0, surfY - 4); y <= surfY; y++)
                {
                    MaterialId mat = y == surfY ? MaterialId.SoilLoam : MaterialId.RockGranite;
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(mat));
                }
            }
        }

        float startX = spawn.X;
        float startZ = spawn.Z;
        float approxY = strat.GetContinuousSurfaceElevation(startX, startZ);
        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(world, strat, startX, startZ, approxY - 3.0f, approxY + 3.0f, approxY, out float startY, out _));

        var body = new KinematicBodyState(new Vector3(startX, startY, startZ), new Vector3(0.29f, 0.775f, 0.29f))
        {
            Flags = KinematicCollisionFlags.Grounded
        };

        // Pick a walkable direction from spawn (avoiding both sea and steep >0.7m/m cliffs)
        Vector2 walkDir = new(0.8f, 0.6f);
        foreach (var cand in new[] { new Vector2(0.8f, 0.6f), new Vector2(-0.8f, 0.6f), new Vector2(0.8f, -0.6f), new Vector2(-0.8f, -0.6f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(-1f, 0f), new Vector2(0f, -1f) })
        {
            bool ok = true;
            float prevH = strat.GetContinuousSurfaceElevation(spawn.X, spawn.Z);
            for (int d = 2; d <= 36; d += 2)
            {
                float sy = strat.GetContinuousSurfaceElevation(spawn.X + cand.X * d, spawn.Z + cand.Y * d);
                if (sy <= strat.SeaLevelY + 1.5f || MathF.Abs(sy - prevH) > 1.2f) { ok = false; break; }
                prevH = sy;
            }
            if (ok) { walkDir = cand; break; }
        }
        var walk = new KinematicInput(walkDir, jump: false, moveSpeed: 4.3f);
        for (int i = 0; i < 64; i++)
        {
            AabbVoxelCollider.Step(world, ref body, in walk, strat);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        float maxWalkableTickDy = 0f;
        float prevY = body.Position.Y;
        Vector2 startXZ = new(body.Position.X, body.Position.Z);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 1200; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in walk, strat);
            float dy = MathF.Abs(body.Position.Y - prevY);
            // Measure smoothness on walkable ground (excluding steep >53 deg cliff slides where traction == 0)
            if (dy < 0.25f)
            {
                maxWalkableTickDy = MathF.Max(maxWalkableTickDy, dy);
            }
            prevY = body.Position.Y;
        }
        long allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        float movedDist = Vector2.Distance(startXZ, new Vector2(body.Position.X, body.Position.Z));
        Assert.Equal(0, allocDelta);
        Assert.True(movedDist > 25.0f, $"Hero must traverse smoothly across stratigraphy terrain (moved {movedDist:F2}m).");
        Assert.True(body.IsGrounded);
        Assert.True(maxWalkableTickDy < 0.15f, $"Walkable single-tick vertical delta ({maxWalkableTickDy:F4}m) must remain smooth.");

        Assert.True(SmoothVoxelSdfEvaluator.TryFindSurfaceInColumn(
            world, strat, body.Position.X, body.Position.Z, body.Position.Y - 2.0f, body.Position.Y + 2.0f, body.Position.Y,
            out float finalSdfY, out _));
        Assert.True(MathF.Abs(body.Position.Y - finalSdfY) < 0.005f);
        _output.WriteLine($"Strat 1200 steps: alloc={allocDelta}B, movedDist={movedDist:F2}m, maxWalkableTickDy={maxWalkableTickDy:F4}m, finalDelta={MathF.Abs(body.Position.Y - finalSdfY):F5}m");
    }
}
