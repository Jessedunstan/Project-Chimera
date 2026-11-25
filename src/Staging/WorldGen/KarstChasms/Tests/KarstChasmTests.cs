using System;
using Xunit;

namespace Chimera.Staging.WorldGen.KarstChasms.Tests;

public class KarstChasmTests
{
    private static KarstChasmDescriptor CreateTestChasm()
    {
        return new KarstChasmDescriptor(
            centerX: 480.0f,
            centerZ: -360.0f,
            surfaceRimElevation: 62.0f,
            cavernFloorElevation: 20.0f,
            radiusMeters: 8.5f,
            roughness: 0.30f,
            seed: 0x03249654F4F44954UL);
    }

    [Fact]
    public void KarstChasm_ShaftCenterIsVoidFromSurfaceToCavern()
    {
        var chasm = CreateTestChasm();

        // Step down every 1 meter from surface (Y = 60m) to cavern floor (Y = 22m)
        for (float y = 22.0f; y <= 60.0f; y += 1.0f)
        {
            var (effectiveRadius, offsetX, offsetZ) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, y);
            float centerX = chasm.CenterX + offsetX;
            float centerZ = chasm.CenterZ + offsetZ;

            var sample = KarstChasmErosionEngine.SamplePoint(in chasm, centerX, y, centerZ);

            Assert.True(sample.IsVoid, $"Chasm center must be open air void at Y={y}");
            Assert.True(sample.DistanceToWall < -3.0f, $"Center must be well inside shaft at Y={y}");
        }
    }

    [Fact]
    public void KarstChasm_RimAndCavernFlareWiderThanShaftMidpoint()
    {
        var chasm = CreateTestChasm();

        var (rimRadius, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 62.0f);
        var (midRadius, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 41.0f);
        var (cavernRadius, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 20.5f);

        Assert.True(rimRadius > midRadius, $"Rim radius ({rimRadius}) must flare wider than midpoint ({midRadius})");
        Assert.True(cavernRadius > midRadius, $"Cavern ceiling ({cavernRadius}) must bell flare wider than midpoint ({midRadius})");
    }

    [Fact]
    public void KarstChasm_DensityPerturbationIsNegativeInsideVoid()
    {
        var chasm = CreateTestChasm();

        float centerDelta = KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, chasm.CenterX, 40.0f, chasm.CenterZ);
        float farAwayDelta = KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, chasm.CenterX + 50.0f, 40.0f, chasm.CenterZ);

        Assert.True(centerDelta < -5.0f, $"Center density perturbation must be strongly negative (got {centerDelta})");
        Assert.Equal(0.0f, farAwayDelta);
    }

    [Fact]
    public void KarstChasm_SteadyStateZeroAllocation()
    {
        var chasm = CreateTestChasm();

        // JIT warm-up
        for (int i = 0; i < 20; i++)
        {
            _ = KarstChasmErosionEngine.SamplePoint(in chasm, 480.0f, 40.0f, -360.0f);
            _ = KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, 480.0f, 40.0f, -360.0f);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            float x = 470.0f + (i % 20);
            float y = 20.0f + ((i / 20) % 45);
            float z = -370.0f + ((i / 45) % 20);

            _ = KarstChasmErosionEngine.SamplePoint(in chasm, x, y, z);
            _ = KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, x, y, z);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long deltaAlloc = afterAlloc - beforeAlloc;

        Assert.Equal(0L, deltaAlloc);
    }
}
