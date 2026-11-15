using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Biomes;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>DO ALL M2: terrain height must follow the biome/climate field.</summary>
public sealed class BiomeAwareElevationTests
{
    private static double MeanElevation(BiomeId biome, ulong seed, out int samples)
    {
        double sum = 0; samples = 0;
        for (int x = -20000; x <= 20000; x += 200)
        for (int z = -20000; z <= 20000; z += 200)
        {
            if (ContinuousBiomeBlender.GetBiomeAt(seed, x, z) != biome) continue;
            sum += ContinuousBiomeBlender.CalculateSurfaceElevation(seed, x, z);
            samples++;
        }
        return samples == 0 ? double.NaN : sum / samples;
    }

    [Fact]
    public void Oceans_AreBelowSeaLevel_AndMountainsAboveLowlands()
    {
        const ulong seed = 1337UL;
        double ocean = MeanElevation(BiomeId.Ocean, seed, out int n1);
        double deep = MeanElevation(BiomeId.DeepOcean, seed, out int n2);
        double plains = MeanElevation(BiomeId.Plains, seed, out int n3);
        double hills = MeanElevation(BiomeId.WindsweptHills, seed, out int n4);

        Assert.True(n1 > 0 && n2 > 0 && n3 > 0 && n4 > 0, $"samples {n1},{n2},{n3},{n4}");
        Assert.True(ocean < 56.0, $"ocean mean {ocean}");
        Assert.True(deep < ocean, $"deep {deep} should be below ocean {ocean}");
        Assert.True(hills > plains, $"hills {hills} should exceed plains {plains}");
    }

    [Fact]
    public void Elevation_IsDeterministic_AndContinuous()
    {
        const ulong seed = 42UL;
        int maxStep = 0;
        int prev = ContinuousBiomeBlender.CalculateSurfaceElevation(seed, 0, 0);
        Assert.Equal(prev, ContinuousBiomeBlender.CalculateSurfaceElevation(seed, 0, 0));
        for (int x = 1; x < 4000; x++)
        {
            int h = ContinuousBiomeBlender.CalculateSurfaceElevation(seed, x, 0);
            maxStep = Math.Max(maxStep, Math.Abs(h - prev));
            prev = h;
        }
        Assert.True(maxStep <= 8, $"max 1m column step {maxStep}: terrain has cliffs/seams");
    }
}

public sealed class SpawnLandAvailabilityTests
{
    [Theory]
    [InlineData(1337UL)]
    [InlineData(42UL)]
    [InlineData(9001UL)]
    public void DefaultSeeds_HaveDryLandWithin500mOfOrigin(ulong seed)
    {
        bool found = false;
        for (int x = -500; x <= 500 && !found; x += 8)
        for (int z = -500; z <= 500 && !found; z += 8)
        {
            if (Chimera.Core.Macro.Biomes.ContinuousBiomeBlender.CalculateSurfaceElevation(seed, x, z) >= 58) found = true;
        }
        Assert.True(found, $"Seed {seed} has no dry land within 500m of origin");
    }
}
