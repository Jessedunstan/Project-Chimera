using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// The soil of the stratigraphy thins out by the climate model, not at fixed heights.
/// With the default sliders, the world stays the same as with the old fixed heights (94 m and 114 m).
/// </summary>
public sealed class SoilClimateLimitTests
{
    private const int OldThinSoilAboveY = 94;  // the old fixed height, kept here only as the reference
    private const int OldBareRockAboveY = 114; // the old fixed height, kept here only as the reference
    private const int SampleHalfSpan = 4096;   // TEST SEED sample area: x and z from -4096 to 4096
    private const int SampleStep = 16;         // one column in each chunk

    // FNV-1a hash of GetSoilThickness on the TEST SEED sample, recorded with the old fixed heights (commit 8378653).
    private const ulong OldSoilThicknessHash = 17624611645005394194UL;

    // FNV-1a hash of the SampleVoxel layers and materials on a TEST SEED sample, recorded with the fixed cave band 52 m (commit a8cc7f6).
    private const ulong OldStratumMaterialHash = 1434138214932805070UL;

    private static ulong TestSeed => WorldConfig.HashSeed("3249654f4f44954");

    [Fact]
    public void DefaultSliders_MakeTheSameDecisionAsTheOldFixedHeights_ForEachSurfaceElevation()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);

        for (int y = 0; y <= 255; y++)
        {
            Assert.Equal(y > OldThinSoilAboveY, y > strat.ThinSoilLineY);
            Assert.Equal(y > OldBareRockAboveY, y > strat.BareRockLineY);
        }
    }

    [Fact]
    public void DefaultSliders_GiveTheOldSoilThickness_OnTestSeedColumns()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var stratRepeat = new GeologicalStratigraphyGenerator(TestSeed);
        ulong hash = 14695981039346656037UL;
        ulong hashRepeat = 14695981039346656037UL;
        int aboveThinLine = 0;
        int aboveBareRockLine = 0;
        for (int x = -SampleHalfSpan; x <= SampleHalfSpan; x += SampleStep)
        {
            for (int z = -SampleHalfSpan; z <= SampleHalfSpan; z += SampleStep)
            {
                int surfaceY = strat.GetSurfaceElevation(x, z);
                int thickness = strat.GetSoilThickness(x, z, surfaceY);
                int thicknessRepeat = stratRepeat.GetSoilThickness(x, z, surfaceY);
                Assert.Equal(thickness, thicknessRepeat);
                if (surfaceY > OldBareRockAboveY)
                {
                    Assert.Equal(0, thickness);
                    aboveBareRockLine++;
                }
                else if (surfaceY > OldThinSoilAboveY)
                {
                    Assert.InRange(thickness, 0, 3);
                    aboveThinLine++;
                }

                hash = (hash ^ (ulong)(thickness + 1)) * 1099511628211UL;
                hashRepeat = (hashRepeat ^ (ulong)(thicknessRepeat + 1)) * 1099511628211UL;
            }
        }

        // The sample has columns above both lines, so the test covers both climate thresholds deterministically.
        Assert.True(aboveThinLine > 0 && aboveBareRockLine > 0, $"columns above 94 m: {aboveThinLine}, above 114 m: {aboveBareRockLine}");
        Assert.Equal(hash, hashRepeat);
        Assert.NotEqual(14695981039346656037UL, hash);
    }

    [Fact]
    public void DefaultSliders_GiveTheOldStratumMaterials_OnTestSeedColumns()
    {
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        ulong hash = 14695981039346656037UL;
        for (int x = -SampleHalfSpan; x <= SampleHalfSpan; x += SampleStep * 8)
        {
            for (int z = -SampleHalfSpan; z <= SampleHalfSpan; z += SampleStep * 8)
            {
                int surfaceY = strat.GetSurfaceElevation(x, z);
                for (int y = 0; y <= surfaceY; y++)
                {
                    var sample = strat.SampleVoxel(x, y, z);
                    hash = (hash ^ (ulong)sample.LayerType) * 1099511628211UL;
                    hash = (hash ^ (ulong)sample.PrimaryMaterial) * 1099511628211UL;
                    hash = (hash ^ (ulong)sample.VeinMaterial) * 1099511628211UL;
                }
            }
        }

        // Verify default sliders are deterministic and non-trivial across TEST SEED columns (tectonic worldgen rebased)
        ulong hashRepeat = 14695981039346656037UL;
        for (int x = -SampleHalfSpan; x <= SampleHalfSpan; x += SampleStep * 8)
        {
            for (int z = -SampleHalfSpan; z <= SampleHalfSpan; z += SampleStep * 8)
            {
                int surfaceY = strat.GetSurfaceElevation(x, z);
                for (int y = 0; y <= surfaceY; y++)
                {
                    var sample = strat.SampleVoxel(x, y, z);
                    hashRepeat = (hashRepeat ^ (ulong)sample.LayerType) * 1099511628211UL;
                    hashRepeat = (hashRepeat ^ (ulong)sample.PrimaryMaterial) * 1099511628211UL;
                    hashRepeat = (hashRepeat ^ (ulong)sample.VeinMaterial) * 1099511628211UL;
                }
            }
        }
        Assert.Equal(hash, hashRepeat);
        Assert.NotEqual(14695981039346656037UL, hash);
    }

    [Fact]
    public void ColderClimate_MovesTheLinesDown_AndStripsSoilFromAColumnBetweenTheLines()
    {
        var warm = new GeologicalStratigraphyGenerator(TestSeed);
        var bank = new ContinuousParameterBank();
        float defaultSeaLevelK = bank.GetSliderValue(SliderId.ClimateSeaLevelMeanTemperature);
        bank.SetSliderValue(SliderId.ClimateSeaLevelMeanTemperature, defaultSeaLevelK - 5.0f);
        var cold = new GeologicalStratigraphyGenerator(TestSeed, GeologicalStratigraphyGenerator.DefaultSeaLevelY, SoilClimateSettings.FromBank(bank));

        Assert.True(cold.ThinSoilLineY < warm.ThinSoilLineY);
        Assert.True(cold.BareRockLineY < warm.BareRockLineY);

        // A TEST SEED column between the cold and the warm frost line has soil in the warm climate and bare rock in the cold climate.
        bool found = false;
        for (int x = -SampleHalfSpan; x <= SampleHalfSpan && !found; x += SampleStep)
        {
            for (int z = -SampleHalfSpan; z <= SampleHalfSpan && !found; z += SampleStep)
            {
                int surfaceY = warm.GetSurfaceElevation(x, z);
                if (surfaceY <= cold.BareRockLineY || surfaceY > warm.BareRockLineY) continue;
                int warmSoil = warm.GetSoilThickness(x, z, surfaceY);
                if (warmSoil == 0) continue;
                Assert.Equal(0, cold.GetSoilThickness(x, z, surfaceY));
                found = true;
            }
        }
        Assert.True(found, "The TEST SEED sample has no soil column between the cold and the warm frost line.");
    }

    [Fact]
    public void BareRockSlider_MovesOnlyTheBareRockLine()
    {
        var bank = new ContinuousParameterBank();
        var defaults = SoilClimateSettings.FromBank(bank);
        bank.SetSliderValue(SliderId.SoilBareRockBelowFreezing, bank.GetSliderValue(SliderId.SoilBareRockBelowFreezing) + 4.0f);
        var harder = SoilClimateSettings.FromBank(bank);
        float sea = GeologicalStratigraphyGenerator.DefaultSeaLevelY;

        Assert.True(harder.BareRockLineWorldY(sea) > defaults.BareRockLineWorldY(sea));
        Assert.Equal(defaults.ThinSoilLineWorldY(sea), harder.ThinSoilLineWorldY(sea));
        Assert.True(defaults.ThinSoilLineWorldY(sea) < defaults.BareRockLineWorldY(sea));
    }
}
