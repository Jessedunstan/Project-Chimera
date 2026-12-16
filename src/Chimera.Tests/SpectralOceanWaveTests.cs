using System;
using System.Numerics;
using Chimera.Core.Physics.Hydrology;
using Xunit;

namespace Chimera.Tests;

public class SpectralOceanWaveTests
{
    [Fact]
    public void WeatherCoupling_StrongerWindAndLowerPressure_ProduceLargerWaves()
    {
        var calm = SpectralOceanField.ComputeParametersFromWeather(
            windVelocityMs: new Vector3(2.0f, 0f, 0f),
            pressureHPa: 1015.0f,
            rainIntensity01: 0.0f,
            fetchKm: 12.0f,
            steepnessSlider: 0.45f,
            swellMultiplierSlider: 1.0f,
            rogueSolitonSlider: 0.0f);

        var gale = SpectralOceanField.ComputeParametersFromWeather(
            windVelocityMs: new Vector3(24.0f, 0f, 6.0f),
            pressureHPa: 968.0f,
            rainIntensity01: 0.9f,
            fetchKm: 25.0f,
            steepnessSlider: 0.75f,
            swellMultiplierSlider: 1.5f,
            rogueSolitonSlider: 0.4f);

        Assert.True(gale.SignificantWaveHeightM > calm.SignificantWaveHeightM * 4.0f);
        Assert.True(gale.SwellAmplitudeM > calm.SwellAmplitudeM * 4.0f);
        Assert.True(gale.StormSurgeMeters > calm.StormSurgeMeters);
        Assert.True(gale.Steepness01 > calm.Steepness01);
    }

    [Fact]
    public void SpectralOceanField_DampsUnderRoofAndNearShore_AndScalesWithRogueSoliton()
    {
        var field = new SpectralOceanField();
        field.UpdateFromWeather(
            new Vector3(20.0f, 0f, 4.0f),
            pressureHPa: 975.0f,
            rainIntensity01: 0.8f,
            fetchKm: 30.0f,
            steepnessSlider: 0.7f,
            swellMultiplierSlider: 1.2f,
            rogueSolitonSlider: 0.9f);

        float maxOpenDeep = 0f;
        float maxShallow = 0f;
        float maxUnderRoof = 0f;

        for (int i = 0; i < 120; i++)
        {
            float x = i * 3.5f;
            var deep = field.SampleSurface(x, 0f, microTickIndex: 300, waterDepthMeters: 80.0f, isUnderRoof: false);
            var shallow = field.SampleSurface(x, 0f, microTickIndex: 300, waterDepthMeters: 1.5f, isUnderRoof: false);
            var cavern = field.SampleSurface(x, 0f, microTickIndex: 300, waterDepthMeters: 80.0f, isUnderRoof: true);

            maxOpenDeep = MathF.Max(maxOpenDeep, MathF.Abs(deep.Displacement.Y));
            maxShallow = MathF.Max(maxShallow, MathF.Abs(shallow.Displacement.Y));
            maxUnderRoof = MathF.Max(maxUnderRoof, MathF.Abs(cavern.Displacement.Y));
        }

        Assert.True(maxOpenDeep > 2.0f, $"Expected towering open-sea wave > 2m, got {maxOpenDeep}");
        Assert.True(maxShallow < maxOpenDeep * 0.45f, $"Expected shallow damping, deep={maxOpenDeep}, shallow={maxShallow}");
        Assert.True(maxUnderRoof < 0.25f, $"Expected cavern pools under roof to stay calm, got {maxUnderRoof}");
    }

    [Fact]
    public void SpectralOceanField_IsDeterministicAndZeroAllocation()
    {
        var field = new SpectralOceanField();
        field.UpdateFromWeather(new Vector3(14f, 0f, -5f), 992f, 0.5f, 18f, 0.55f, 1.0f, 0.3f);

        var a = field.SampleSurface(42.5f, -19.25f, 1234UL, 55.0f, false);
        var b = field.SampleSurface(42.5f, -19.25f, 1234UL, 55.0f, false);
        Assert.Equal(a, b);

        // Warm JIT
        _ = field.SampleSurface(1f, 2f, 10UL, 40f, false);

        long before = GC.GetAllocatedBytesForCurrentThread();
        float accum = 0f;
        for (int i = 0; i < 1000; i++)
        {
            var s = field.SampleSurface(i * 1.1f, i * 0.7f, (ulong)(1000 + i), 50.0f, false);
            accum += s.Displacement.Y + s.JacobianFoam01;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(float.IsNaN(accum));
        Assert.Equal(0L, allocated);
    }
}
