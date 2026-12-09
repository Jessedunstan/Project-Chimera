using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class Wave2EmergentUnificationTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    [Fact]
    public void Recipe6_CoulombSlopeTractionAndTangentProjection_MatchesAnalyticalPhysics()
    {
        // Flat ground: normal = (0, 1, 0) -> traction = mu0, velocity preserved
        var flatNormal = Vector3.UnitY;
        float flatTraction = AabbVoxelCollider.EvaluateCoulombSlopeTraction(in flatNormal);
        Assert.Equal(AabbVoxelCollider.DefaultSlopeFrictionMu0, flatTraction, 4);

        var vel = new Vector3(4.0f, 0f, 0f);
        var flatProj = AabbVoxelCollider.ProjectOntoSlopeTangent(in vel, in flatNormal, flatTraction);
        Assert.Equal(4.0f, flatProj.X, 4);
        Assert.Equal(0.0f, flatProj.Y, 4);

        // 30-degree uphill slope: cos(30)=0.866, sin(30)=0.5 -> positive traction, uphill Y > 0
        float rad30 = MathF.PI / 6.0f;
        var slope30Normal = Vector3.Normalize(new Vector3(-MathF.Sin(rad30), MathF.Cos(rad30), 0f));
        float traction30 = AabbVoxelCollider.EvaluateCoulombSlopeTraction(in slope30Normal);
        Assert.True(traction30 > 0.5f, $"Expected positive traction on 30-deg slope, got {traction30:F3}");

        var proj30 = AabbVoxelCollider.ProjectOntoSlopeTangent(in vel, in slope30Normal, traction30);
        Assert.True(proj30.Y > 0.1f, "Tangent projection uphill must produce positive vertical climb.");
        Assert.True(MathF.Abs(Vector3.Dot(proj30, slope30Normal)) < 1e-4f, "Projected velocity must be orthogonal to surface normal.");

        // 70-degree sheer cliff: tan(70) = 2.747 > mu0 (1.35) -> traction == 0, uphill climb stalled
        float rad70 = 70f * MathF.PI / 180f;
        var cliffNormal = Vector3.Normalize(new Vector3(-MathF.Sin(rad70), MathF.Cos(rad70), 0f));
        float cliffTraction = AabbVoxelCollider.EvaluateCoulombSlopeTraction(in cliffNormal);
        Assert.Equal(0.0f, cliffTraction, 4);

        var cliffProj = AabbVoxelCollider.ProjectOntoSlopeTangent(in vel, in cliffNormal, cliffTraction);
        Assert.Equal(0.0f, cliffProj.Length(), 4);
    }

    [Fact]
    public void Recipe7_BlueNoiseLandmarkPotential_DeClustersOverlappingCandidatesWithZeroGc()
    {
        var streamer = new VoxelChunkStreamer(new WorldConfig(TestSeed, renderDistanceChunks: 6));

        // Register an initial landmark at (0, 0)
        var lm0 = new LandmarkChunkEntry(0, 0, 4, 28f, 3);
        Assert.True(streamer.TryRegisterDeClusteredLandmark(in lm0, exclusionRadiusChunks: 3.0f));

        // Adjacent candidate at (1, 0) has Phi = 9 / (1 + 1e-4) ≈ 9.0 > 1.25 -> rejected
        var lmTooClose = new LandmarkChunkEntry(1, 0, 4, 24f, 3);
        Assert.False(streamer.TryRegisterDeClusteredLandmark(in lmTooClose, exclusionRadiusChunks: 3.0f));

        // Well-separated candidate at (4, 0) has Phi = 9 / 16 = 0.5625 <= 1.25 -> accepted
        var lmFar = new LandmarkChunkEntry(4, 0, 4, 30f, 2);
        Assert.True(streamer.TryRegisterDeClusteredLandmark(in lmFar, exclusionRadiusChunks: 3.0f));
        Assert.Equal(2, streamer.LandmarkCount);

        // Batch SplitMix64 blue-noise solver over 24 dense candidates
        var raw = new LandmarkChunkEntry[24];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = new LandmarkChunkEntry((i % 6) * 2, (i / 6) * 2, 4, 15f + i, (byte)((i % 5) + 1));
        }
        var output = new LandmarkChunkEntry[24];

        // Warmup
        _ = VoxelChunkStreamer.ResolveBlueNoiseDeClusteredCandidates(raw, output, TestSeed, exclusionRadiusChunks: 3.0f);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        int count = VoxelChunkStreamer.ResolveBlueNoiseDeClusteredCandidates(raw, output, TestSeed, exclusionRadiusChunks: 3.0f);
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;

        Assert.Equal(0L, gcDelta);
        Assert.True(count >= 4 && count < raw.Length, $"Expected de-clustered subset from dense grid (got {count}/{raw.Length}).");

        // Verify pairwise separation across all accepted landmarks
        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                float dx = output[i].ChunkX - output[j].ChunkX;
                float dz = output[i].ChunkZ - output[j].ChunkZ;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                Assert.True(dist >= 2.5f, $"De-clustered landmarks ({i},{j}) too close: {dist:F2} chunks.");
            }
        }
    }

    [Fact]
    public void Recipe8_SimdColonistLogisticsAndShelterDistance_MatchesScalarAndBeatsFrameBudgetWithZeroGc()
    {
        const int n = 256;
        var needs = new float[n];
        var dists = new float[n];
        var outSimd = new float[n];

        for (int i = 0; i < n; i++)
        {
            needs[i] = (i % 100) * 0.01f;
            dists[i] = 5f + (i % 40) * 1.5f;
        }

        ColonistLogisticsEngine.EvaluateQuadraticUtilitySimd(needs, dists, outSimd, 1.35f, 0.0045f);
        for (int i = 0; i < n; i++)
        {
            float expected = ColonistLogisticsEngine.EvaluateActionUtility(needs[i], 1.35f, dists[i], 0.0045f);
            Assert.Equal(expected, outSimd[i], 4);
        }

        // Verify ShelterEvacuationController SIMD distance-squared parity
        var ex = new float[n];
        var ey = new float[n];
        var ez = new float[n];
        var d2Simd = new float[n];
        var anchor = new Vector3(12f, 60f, -8f);
        for (int i = 0; i < n; i++)
        {
            ex[i] = i * 0.5f;
            ey[i] = 60f;
            ez[i] = -i * 0.25f;
        }
        ShelterEvacuationController.EvaluateShelterDistancesSqSimd(ex, ey, ez, anchor, d2Simd);
        for (int i = 0; i < n; i++)
        {
            float expectedD2 = Vector3.DistanceSquared(new Vector3(ex[i], ey[i], ez[i]), anchor);
            Assert.Equal(expectedD2, d2Simd[i], 3);
        }

        // Benchmark 256-colonist SIMD StepMicroTick: strictly < 0.12 ms/tick & 0B GC
        var engine = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);
        for (ulong t = 0; t < 65; t++) engine.StepMicroTick(t);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();
        for (ulong t = 65; t < 365; t++)
        {
            engine.StepMicroTick(t);
        }
        long tsAfter = Stopwatch.GetTimestamp();
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;

        double avgMsPerTick = ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / 300.0;
        Assert.Equal(0L, gcDelta);
        Assert.True(avgMsPerTick < 0.12, $"Expected 256-colonist SIMD tick < 0.12 ms/tick, got {avgMsPerTick:F4} ms/tick.");
    }

    [Fact]
    public void Recipe8_ColonistRenderSnapshotProjection_ReanchorsAndProjectsZeroGc()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var engine = new ColonistLogisticsEngine(colonistCount: 64, stockpileCapacity: 64);
        var settlement = new Vector3(478f, 58f, -173f);
        engine.ReanchorSettlement(settlement);

        // Step through a decision epoch so colonists pick diverse actions & haul payloads
        for (ulong t = 0; t <= 65; t++)
            engine.StepMicroTick(t);

        var buffer = new ColonistRenderState[64];
        int written = engine.ProjectRenderStates(buffer, strat);
        Assert.Equal(64, written);

        // Warmup + verify strictly 0B steady-state GC for ProjectRenderStates
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            engine.ProjectRenderStates(buffer, strat);
        }
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;
        Assert.Equal(0L, gcDelta);

        // Verify projected colonists live near settlement and wrap cleanly in WorldRenderSnapshot
        var snapshot = new WorldRenderSnapshot(microTickIndex: 65, simulationTickIndex: 1, colonists: buffer);
        Assert.Equal(64, snapshot.Colonists.Count);
        for (int i = 0; i < snapshot.Colonists.Count; i++)
        {
            var c = snapshot.Colonists[i];
            float distXZ = Vector2.Distance(new Vector2(c.Position.X, c.Position.Z), new Vector2(settlement.X, settlement.Z));
            Assert.True(distXZ < 45.0f, $"Reanchored colonist #{i} should stay near settlement (distXZ={distXZ:F1}m).");
            Assert.True(float.IsFinite(c.Position.Y) && float.IsFinite(c.YawRad));
        }
    }
}
