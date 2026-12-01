using System;
using Chimera.Core.WorldGen.CavernBiomes;
using Xunit;

namespace Chimera.Tests;

public sealed class MultiBiomeCavernWorldGenTests
{
    [Fact]
    public void GaussianBiomeWeights_PartitionOfUnity_Across10000Samples()
    {
        var engine = new CavernBiomeTensorEngine(1337UL);

        // Teleological Above-and-Beyond Sampling: N = 10,000 points across all depth bands (+40m to -1100m)
        for (int i = 0; i < 10000; i++)
        {
            float wx = (i % 100) * 17.3f - 850.0f;
            float wz = ((i / 100) % 100) * 19.1f - 950.0f;
            float wy = 40.0f - (i * 0.115f);

            CavernBiomeBlendSample sample = engine.SampleBiomeBlend(wx, wy, wz);
            float sum = sample.Weights.Sum;

            Assert.True(MathF.Abs(sum - 1.0f) < 1e-4f, $"Gaussian weights must sum to 1.0 at ({wx},{wy},{wz}), got {sum}");
            Assert.True(sample.Weights.UpperSilt >= 0f && sample.Weights.AbyssalFungi >= 0f &&
                        sample.Weights.CrystallineGeode >= 0f && sample.Weights.HydrothermalMagma >= 0f);
            Assert.False(float.IsNaN(sample.AmbientTemperatureK));
        }
    }

    [Fact]
    public void DepthStratification_SmoothContinuity_NoHardStepCliffs()
    {
        var engine = new CavernBiomeTensorEngine(1337UL);

        // Step continuously down a vertical shaft from Y=40m to Y=-1000m in 1m increments
        CavernBiomeBlendSample prev = engine.SampleBiomeBlend(128.0f, 40.0f, -64.0f);
        float maxWeightJump = 0f;

        for (int y = 39; y >= -1000; y--)
        {
            CavernBiomeBlendSample curr = engine.SampleBiomeBlend(128.0f, y, -64.0f);
            float dw0 = MathF.Abs(curr.Weights.UpperSilt - prev.Weights.UpperSilt);
            float dw1 = MathF.Abs(curr.Weights.AbyssalFungi - prev.Weights.AbyssalFungi);
            float dw2 = MathF.Abs(curr.Weights.CrystallineGeode - prev.Weights.CrystallineGeode);
            float dw3 = MathF.Abs(curr.Weights.HydrothermalMagma - prev.Weights.HydrothermalMagma);
            float stepMax = MathF.Max(MathF.Max(dw0, dw1), MathF.Max(dw2, dw3));

            if (stepMax > maxWeightJump) maxWeightJump = stepMax;
            prev = curr;
        }

        // Smooth Gaussian transitions cannot jump abruptly (> 0.08 per meter) anywhere along depth
        Assert.True(maxWeightJump < 0.08f, $"Depth biome blending must be smooth without step cliffs (max jump {maxWeightJump})");

        // Verify upper depth favors Upper Silt and deep crust favors Hydrothermal Magma
        var shallow = engine.SampleBiomeBlend(128.0f, 10.0f, -64.0f);
        var abyssal = engine.SampleBiomeBlend(128.0f, -950.0f, -64.0f);
        Assert.True(shallow.Weights.UpperSilt > abyssal.Weights.UpperSilt);
        Assert.True(abyssal.Weights.HydrothermalMagma > shallow.Weights.HydrothermalMagma);
        Assert.True(abyssal.AmbientTemperatureK > shallow.AmbientTemperatureK + 400.0f);
    }

    [Fact]
    public void KarstChasmErosion_VerticalShaftVoidAndFlare_Verified()
    {
        var chasm = new KarstChasmDescriptor(
            centerX: 480.0f,
            centerZ: -360.0f,
            surfaceRimElevation: 62.0f,
            cavernFloorElevation: 20.0f,
            radiusMeters: 8.5f,
            roughness: 0.30f,
            seed: 0x03249654F4F44954UL);

        var (rimR, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 62.0f);
        var (midR, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 41.0f);
        var (botR, _, _) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, 20.5f);

        Assert.True(rimR > midR, "Sinkhole rim must flare wider than midpoint constriction");
        Assert.True(botR > midR, "Cavern ceiling bell must flare wider than midpoint constriction");

        for (float y = 22.0f; y <= 60.0f; y += 2.0f)
        {
            var (_, ox, oz) = KarstChasmErosionEngine.EvaluateChasmGeometryAtY(in chasm, y);
            var sample = KarstChasmErosionEngine.SamplePoint(in chasm, chasm.CenterX + ox, y, chasm.CenterZ + oz);
            Assert.True(sample.IsVoid, $"Chasm spine must be open void at Y={y}");
        }
    }

    [Fact]
    public void MultiBiomeCavernEngine_SteadyStateZeroAllocation()
    {
        var engine = new CavernBiomeTensorEngine(1337UL);
        var chasm = new KarstChasmDescriptor(100f, -100f, 60f, 15f);

        // Warm up JIT
        for (int i = 0; i < 64; i++)
        {
            _ = engine.SampleBiomeBlend(i, -i * 5f, i);
            _ = KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, 100f, 30f, -100f);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        float checksum = 0f;
        for (int i = 0; i < 10000; i++)
        {
            var blend = engine.SampleBiomeBlend(i * 0.7f, 20f - (i % 900), -i * 0.5f);
            checksum += blend.AmbientTemperatureK + KarstChasmErosionEngine.EvaluateChasmDensityPerturbation(in chasm, 100f + (i & 15), 25f + (i & 31), -100f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.True(checksum > 0f);
    }
}
