using System;
using System.Diagnostics;
using Chimera.Core.Ecology;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class SimdEcosystemKernelsTests
{
    [Fact]
    public void TerritoryScentAndIntrusionSimd_MatchesExactScalarMath_WithTailElements()
    {
        // Use non-power-of-two count (263) to stress both full SIMD lanes AND scalar tail
        const int count = 263;
        var ax = new float[count];
        var ay = new float[count];
        var az = new float[count];
        var rates = new float[count];
        var scent = new float[count];
        var distSq = new float[count];

        for (int i = 0; i < count; i++)
        {
            ax[i] = i * 1.3f - 100f;
            ay[i] = (i % 15) * 2.0f;
            az[i] = -i * 0.7f + 50f;
            rates[i] = 0.02f + (i % 10) * 0.01f;
            scent[i] = 0.5f + (i % 5) * 0.1f;
        }

        var expectedScent = (float[])scent.Clone();
        const float ix = 12.5f, iy = 8.0f, iz = -14.2f, dt = 1.0f / 60.0f;

        SimdEcosystemKernels.EvaluateTerritoryScentAndIntrusionSimd(ax, ay, az, rates, scent, distSq, ix, iy, iz, dt);

        for (int i = 0; i < count; i++)
        {
            float dx = ix - ax[i];
            float dy = iy - ay[i];
            float dz = iz - az[i];
            float expDistSq = dx * dx + dy * dy + dz * dz;
            float expScent = expectedScent[i] * MathF.Exp(-rates[i] * dt);

            Assert.True(MathF.Abs(distSq[i] - expDistSq) < 1e-2f, $"DistSq mismatch at {i}: {distSq[i]} vs {expDistSq}");
            Assert.True(MathF.Abs(scent[i] - expScent) < 1e-5f, $"Scent decay mismatch at {i}: {scent[i]} vs {expScent}");
        }
    }

    [Fact]
    public void VertebralChainSimd_ConvergesSmoothlyToTargetAngle()
    {
        const int count = 131;
        var targets = new float[count];
        var inertia = new float[count];
        var angles = new float[count];
        var velocities = new float[count];

        for (int i = 0; i < count; i++)
        {
            targets[i] = 0.45f;
            inertia[i] = 1.2f;
            angles[i] = 0.0f;
            velocities[i] = 0.0f;
        }

        // Step 180 ticks (3 seconds at 60Hz) under critically damped spring
        for (int t = 0; t < 180; t++)
        {
            SimdEcosystemKernels.StepVertebralChainSimd(targets, inertia, angles, velocities, stiffnessK: 24.0f, dampingC: 10.0f, dt: 1.0f / 60.0f);
        }

        for (int i = 0; i < count; i++)
        {
            Assert.True(MathF.Abs(angles[i] - 0.45f) < 0.01f, $"Vertebra {i} failed to converge (got {angles[i]})");
        }
    }

    [Fact]
    public void AllometricFearSimd_ZeroAllocAndSubFrameBudgetFor256Entities()
    {
        const int count = 256;
        var baseFear = new float[count];
        var obsMass = new float[count];
        var tgtMass = new float[count];
        var health = new float[count];
        var memFear = new float[count];
        var outFear = new float[count];

        var ax = new float[count];
        var ay = new float[count];
        var az = new float[count];
        var rates = new float[count];
        var scent = new float[count];
        var distSq = new float[count];
        var targets = new float[count];
        var inertia = new float[count];
        var angles = new float[count];
        var vels = new float[count];

        for (int i = 0; i < count; i++)
        {
            baseFear[i] = 0.35f;
            obsMass[i] = 40.0f + (i % 50);
            tgtMass[i] = 120.0f + (i % 80);
            health[i] = 0.8f;
            memFear[i] = 0.1f;
            inertia[i] = 1.0f;
            scent[i] = 1.0f;
            rates[i] = 0.05f;
        }

        // Warm up JIT
        for (int w = 0; w < 50; w++)
        {
            SimdEcosystemKernels.EvaluateAllometricFearSimd(baseFear, obsMass, tgtMass, health, memFear, outFear);
            SimdEcosystemKernels.EvaluateTerritoryScentAndIntrusionSimd(ax, ay, az, rates, scent, distSq, 0f, 0f, 0f, 1f / 60f);
            SimdEcosystemKernels.StepVertebralChainSimd(targets, inertia, angles, vels, 20f, 8f, 1f / 60f);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        const int ticks = 1000;
        for (int t = 0; t < ticks; t++)
        {
            SimdEcosystemKernels.EvaluateAllometricFearSimd(baseFear, obsMass, tgtMass, health, memFear, outFear);
            SimdEcosystemKernels.EvaluateTerritoryScentAndIntrusionSimd(ax, ay, az, rates, scent, distSq, t * 0.1f, 0f, 0f, 1f / 60f);
            SimdEcosystemKernels.StepVertebralChainSimd(targets, inertia, angles, vels, 20f, 8f, 1f / 60f);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        double avgMs = ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / ticks;
        Assert.True(avgMs < 0.55, $"Combined 256-entity SIMD ecosystem kernels must stay < 0.55ms/tick (got {avgMs:F4}ms)");
        Assert.True(outFear[0] > 0.5f && outFear[0] <= 1.0f);
    }
}
