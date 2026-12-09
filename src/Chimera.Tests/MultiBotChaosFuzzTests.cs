using System;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Navigation;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class MultiBotChaosFuzzTests
{
    [Fact]
    public void MultiBotChaos_16SimBots_2000Ticks_OnTestSeed3249654f4f44954_ZeroNaN_ZeroSeamCracks_ZeroHeadroomTraps()
    {
        var orchestrator = new MultiBotChaosOrchestrator(
            worldSeed: MultiBotChaosOrchestrator.CanonicalTestSeed,
            botCount: 16,
            anchorWorldX: 16,
            anchorWorldZ: 16);

        // Execute 2,000 discrete 60Hz ticks with mid-run crater excavation across chunk seam x=16 & pressurized water flood surge
        for (ulong t = 0; t < 2000UL; t++)
        {
            if (t == 400UL)
            {
                // Excavate directly straddling the x=16, z=16 4-way chunk seam and verify watertight DualContour remesh!
                orchestrator.ExcavateCraterAndRemesh(centerX: 16, centerZ: 16, radius: 4);
            }
            else if (t == 800UL)
            {
                // Flood the excavated seam crater with pressurized liquid water
                orchestrator.InjectFloodSurge(centerX: 16, centerZ: 16, radius: 4);
            }
            else if (t == 1300UL)
            {
                // Second deformation along +X boundary seam
                orchestrator.ExcavateCraterAndRemesh(centerX: 32, centerZ: 16, radius: 3);
            }

            orchestrator.StepCombinedTick(t);
        }

        MultiBotChaosReport report = orchestrator.BuildReport();

        Assert.Equal(16, report.BotCount);
        Assert.Equal(2000UL, report.TicksExecuted);
        Assert.Equal(0, report.NanPositionCount);
        Assert.Equal(0, report.TotalSeamViolations);
        Assert.Equal(0, report.TotalHeadroomViolations);
        Assert.Equal((byte)0, report.GeometricBlindnessFlag);
        Assert.True(report.TotalVoxelsExcavated > 20, $"Chaos crater must excavate real voxels (got {report.TotalVoxelsExcavated})");
        Assert.True(report.TotalFluidVoxelsInjected > 10, $"Flood surge must inject real fluid voxels (got {report.TotalFluidVoxelsInjected})");
        Assert.True(report.TotalNormalsSampled >= 1000, $"Teleological audit must sample >= 1,000 normals (got {report.TotalNormalsSampled})");
        Assert.True(report.AggregateDistanceMeters > 400.0f, $"16 SimBots must traverse > 400m aggregate distance (got {report.AggregateDistanceMeters:F1}m)");
        Assert.True(report.PassedAllChaosInvariants, "All multi-pillar chaos invariants must pass green");
    }

    [Fact]
    public void MultiBotChaos_SteadyStateTick_ZeroBytesGC_AndUnder2MsFrameBudget()
    {
        var orchestrator = new MultiBotChaosOrchestrator(
            worldSeed: MultiBotChaosOrchestrator.CanonicalTestSeed,
            botCount: 16,
            anchorWorldX: 16,
            anchorWorldZ: 16);

        // Warm up JIT across all 4 pillars (16 SimBots + 256 Colonists + 4D Cavern Tensor + 256 SIMD Ecology)
        for (ulong t = 0; t < 120UL; t++)
        {
            orchestrator.StepCombinedTick(t);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        const ulong ticks = 600UL; // 10 seconds at 60Hz
        for (ulong t = 120UL; t < 120UL + ticks; t++)
        {
            orchestrator.StepCombinedTick(t);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);

        double avgMsPerTick = ((tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency) / ticks;
        Assert.True(avgMsPerTick < 2.0, $"Combined 16-Bot + 256-Colonist + 256-SIMD tick must stay < 2.0ms (got {avgMsPerTick:F4}ms)");
    }

    [Fact]
    public void MultiBotChaos_Determinism_IdenticalTestSeedProducesBitExactTrajectories()
    {
        var runA = new MultiBotChaosOrchestrator(MultiBotChaosOrchestrator.CanonicalTestSeed, botCount: 8, anchorWorldX: 16, anchorWorldZ: 16);
        var runB = new MultiBotChaosOrchestrator(MultiBotChaosOrchestrator.CanonicalTestSeed, botCount: 8, anchorWorldX: 16, anchorWorldZ: 16);

        for (ulong t = 0; t < 300UL; t++)
        {
            runA.StepCombinedTick(t);
            runB.StepCombinedTick(t);
        }

        for (int i = 0; i < 8; i++)
        {
            Vector3 posA = runA.GetBotPosition(i);
            Vector3 posB = runB.GetBotPosition(i);
            Assert.Equal(posA, posB);
        }
    }
}
