using System;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

public class AlpineSurfaceClimateTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private const float SeaLevelY = GeologicalStratigraphyGenerator.DefaultSeaLevelY;
    private readonly ITestOutputHelper _output;

    public AlpineSurfaceClimateTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SampleTemperature_IsEqualToTheFullClimateSample()
    {
        for (int i = 0; i < 400; i++)
        {
            float x = (i * 37.31f) - 5000f;
            float z = (i * -91.7f) + 2400f;
            Assert.Equal(ContinuousBiomeBlender.SampleClimate(TestSeed, x, z).Temperature, ContinuousBiomeBlender.SampleTemperature(TestSeed, x, z));
        }
    }

    [Fact]
    public void Temperature_FallsWithAltitude_AtTheLapseRate()
    {
        var s = AlpineClimateSettings.Default;
        float atSea = AlpineSurfaceClimate.SurfaceTemperatureK(0f, SeaLevelY, SeaLevelY, in s);
        float up100 = AlpineSurfaceClimate.SurfaceTemperatureK(0f, SeaLevelY + 100f, SeaLevelY, in s);

        Assert.Equal(s.SeaLevelMeanTemperatureK, atSea, 3);
        Assert.Equal(100f * s.AltitudeExaggeration * AlpineSurfaceClimate.EnvironmentalLapseRateKPerM, atSea - up100, 2);
        // Below sea level (lake beds) the model does not get warmer: altitude is clamped at sea level.
        Assert.Equal(atSea, AlpineSurfaceClimate.SurfaceTemperatureK(0f, SeaLevelY - 20f, SeaLevelY, in s), 3);
    }

    [Fact]
    public void FrostIndex_IsZeroWhenWarm_OneInDeepFrost_AndTheFreezeValueAtFreezing()
    {
        var s = AlpineClimateSettings.Default;
        float freeze = AlpineSurfaceClimate.FreezeFrostIndex(in s);

        Assert.Equal(0f, AlpineSurfaceClimate.FrostIndex01(AlpineSurfaceClimate.WaterFreezingPointK + s.FrostOnsetAboveFreezingK + 1f, in s));
        Assert.Equal(1f, AlpineSurfaceClimate.FrostIndex01(AlpineSurfaceClimate.WaterFreezingPointK - s.DeepFrostBelowFreezingK - 1f, in s));
        Assert.Equal(freeze, AlpineSurfaceClimate.FrostIndex01(AlpineSurfaceClimate.WaterFreezingPointK, in s), 4);
        Assert.InRange(freeze, 0.01f, 0.99f);
    }

    [Fact]
    public void Snow_StaysOnGentleGround_AndSlidesOffCliffs()
    {
        var s = AlpineClimateSettings.Default;
        const float deepFrost = 1f;

        Assert.Equal(1f, AlpineSurfaceClimate.SnowCover01(deepFrost, normalY: 1f, in s), 4);
        Assert.Equal(1f, AlpineSurfaceClimate.SnowCover01(deepFrost, s.SnowHoldSlopeCos, in s), 4);
        Assert.Equal(0f, AlpineSurfaceClimate.SnowCover01(deepFrost, s.SnowShedSlopeCos, in s), 4);
        Assert.Equal(0f, AlpineSurfaceClimate.SnowCover01(deepFrost, normalY: 0f, in s), 4);

        float mid = AlpineSurfaceClimate.SnowCover01(deepFrost, (s.SnowHoldSlopeCos + s.SnowShedSlopeCos) * 0.5f, in s);
        Assert.InRange(mid, 0.2f, 0.8f);

        // No snow above freezing, on any slope.
        Assert.Equal(0f, AlpineSurfaceClimate.SnowCover01(AlpineSurfaceClimate.FreezeFrostIndex(in s), 1f, in s), 4);
        Assert.Equal(0f, AlpineSurfaceClimate.SnowCover01(0f, 1f, in s), 4);
    }

    [Fact]
    public void SnowLine_IsNotAFixedAltitude_ItMovesWithTheClimate()
    {
        var s = AlpineClimateSettings.Default;
        float min = float.MaxValue;
        float max = float.MinValue;
        for (int i = 0; i < 64; i++)
        {
            float line = AlpineSurfaceClimate.SnowLineWorldY(TestSeed, i * 900f, i * -700f, SeaLevelY, in s);
            min = MathF.Min(min, line);
            max = MathF.Max(max, line);

            // The frost index at the snow line is the freeze value.
            if (line > SeaLevelY && !float.IsInfinity(line))
            {
                float t = AlpineSurfaceClimate.SurfaceTemperatureK(TestSeed, i * 900f, line, i * -700f, SeaLevelY, in s);
                Assert.Equal(AlpineSurfaceClimate.WaterFreezingPointK, t, 1);
            }
        }

        _output.WriteLine($"Snow line over 64 regions: {min:F1} .. {max:F1} world Y");
        Assert.True(max - min > 20f, $"The snow line is almost constant ({min:F1}..{max:F1}); it must follow the climate.");
    }

    [Fact]
    public void Sliders_ChangeTheSnowLine()
    {
        var bank = new ContinuousParameterBank();
        var normal = AlpineClimateSettings.FromBank(bank);
        bank.SetSliderValue(SliderId.ClimateSeaLevelMeanTemperature, normal.SeaLevelMeanTemperatureK - 8f);
        var iceAge = AlpineClimateSettings.FromBank(bank);

        float lineNormal = AlpineSurfaceClimate.SnowLineWorldY(TestSeed, 474f, -347f, SeaLevelY, in normal);
        float lineIceAge = AlpineSurfaceClimate.SnowLineWorldY(TestSeed, 474f, -347f, SeaLevelY, in iceAge);

        _output.WriteLine($"TEST SEED shelter: climate T {ContinuousBiomeBlender.SampleTemperature(TestSeed, 474f, -347f):F3}, snow line {lineNormal:F1}, ice age {lineIceAge:F1}");
        Assert.True(lineIceAge < lineNormal);
    }

    [Fact]
    public void SteppeAridity_IsHighWhereTheClimateIsDry_AndStaysInRange()
    {
        float driest = float.MinValue, wettest = float.MaxValue;
        float driestMoisture = 0f, wettestMoisture = 0f;
        for (int i = 0; i < 400; i++)
        {
            float x = (i % 20) * 900f - 9000f;
            float z = (i / 20) * 900f - 9000f;
            float aridity = AlpineSurfaceClimate.SteppeAridity01(TestSeed, x, z);
            Assert.InRange(aridity, 0f, 1f);
            float moisture = ContinuousBiomeBlender.SampleClimate(TestSeed, x, z).Moisture;
            if (aridity > driest) { driest = aridity; driestMoisture = moisture; }
            if (aridity < wettest) { wettest = aridity; wettestMoisture = moisture; }
        }

        Assert.True(driest > wettest, "The aridity must change across the world.");
        Assert.True(driestMoisture < wettestMoisture, "The driest grass must be in the place with the lowest climate moisture.");
    }

    [Fact]
    public void ClimateModel_DoesNotAllocate()
    {
        var s = AlpineClimateSettings.Default;
        float sum = 0f;
        for (int i = 0; i < 64; i++) sum += AlpineSurfaceClimate.SurfaceTemperatureK(TestSeed, i, 80f, -i, SeaLevelY, in s);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20_000; i++)
        {
            float t = AlpineSurfaceClimate.SurfaceTemperatureK(TestSeed, i * 0.7f, 60f + (i % 90), i * -0.4f, SeaLevelY, in s);
            float f = AlpineSurfaceClimate.FrostIndex01(t, in s);
            sum += AlpineSurfaceClimate.SnowCover01(f, 0.9f, in s);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.False(float.IsNaN(sum));
    }
}
