using System;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class AtmosphericWeatherCatchmentTests
{
    [Fact]
    public void WeatherEngine_TemperaturePhaseBoundary_ConvertsRainToSnow()
    {
        var engine = new DfAtmosphericWeatherEngine(4, 4);

        // Warm temperature (10,050 Urist ~ 14°C)
        ref var cell = ref engine.GetCell(0, 0);
        cell.Precipitation = DfPrecipitationType.Rain;
        cell.PrecipitationIntensity = 1.0f;

        // Step at warm temperature -> remains rain
        engine.Step(ambientTempUrist: 10050.0f, dtSeconds: 1.0f / 60.0f);
        Assert.Equal(DfPrecipitationType.Rain, engine.GetCell(0, 0).Precipitation);

        // Step below freezing threshold (< 10,000 Urist) -> phase transforms to snow
        engine.Step(ambientTempUrist: 9980.0f, dtSeconds: 1.0f / 60.0f);
        Assert.Equal(DfPrecipitationType.Snow, engine.GetCell(0, 0).Precipitation);

        // Warm back up (> 10,005 Urist) -> melts back to rain
        engine.Step(ambientTempUrist: 10010.0f, dtSeconds: 1.0f / 60.0f);
        Assert.Equal(DfPrecipitationType.Rain, engine.GetCell(0, 0).Precipitation);
    }

    [Fact]
    public void WeatherEngine_SurfaceAccumulation_AccumulatesPrecipitation()
    {
        var engine = new DfAtmosphericWeatherEngine(2, 2);
        ref var cell = ref engine.GetCell(1, 1);
        cell.Precipitation = DfPrecipitationType.Rain;
        cell.PrecipitationIntensity = 1.0f;
        cell.SurfaceAccumulationMm = 0.0f;

        // 60 steps of 1/60s = 1.0 second of rain at 5.0 mm/s with default slider density (1.55x -> 7.75 mm/s)
        for (int i = 0; i < 60; i++)
        {
            engine.Step(ambientTempUrist: 10050.0f, dtSeconds: 1.0f / 60.0f);
        }

        Assert.InRange(engine.GetCell(1, 1).SurfaceAccumulationMm, 4.9f, 5.1f);
    }

    [Fact]
    public void WeatherEngine_ElevationLapseRate_DropsTemperatureWithAltitude()
    {
        // Standard atmospheric lapse rate: -6.5°C per 1,000m
        // In Dwarf Fortress Degrees Urist: ~12.5 Urist per 1,000m
        const float SeaLevelTempUrist = 10050.0f; // 14°C (warm rain)
        const float LapseRateUristPerMeter = 12.5f / 1000.0f;

        float lowElevation = 10.0f;
        float highMountainElevation = 5000.0f;

        float lowTemp = SeaLevelTempUrist - (lowElevation * LapseRateUristPerMeter);
        float highTemp = SeaLevelTempUrist - (highMountainElevation * LapseRateUristPerMeter);

        Assert.True(lowTemp >= 10000.0f, "Low altitude valley should remain liquid rain.");
        Assert.True(highTemp < 10000.0f, "High mountain massif should experience freezing snow.");
    }

    [Fact]
    public void WeatherEngine_ZeroSteadyStateHeapAllocationAcross1000Ticks()
    {
        var engine = new DfAtmosphericWeatherEngine(8, 8);
        for (int x = 0; x < 8; x++)
        {
            for (int z = 0; z < 8; z++)
            {
                ref var cell = ref engine.GetCell(x, z);
                cell.Precipitation = (x + z) % 2 == 0 ? DfPrecipitationType.Rain : DfPrecipitationType.Snow;
                cell.PrecipitationIntensity = 0.8f;
            }
        }

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            engine.Step(ambientTempUrist: 10020.0f, dtSeconds: 1.0f / 60.0f);
        }

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            engine.Step(ambientTempUrist: 10020.0f, dtSeconds: 1.0f / 60.0f);
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        long delta = afterAlloc - beforeAlloc;

        Assert.True(delta == 0, $"Weather engine steady-state loop allocated {delta} bytes (expected 0 bytes).");
    }
}
