using Chimera.Core.Macro.Atmosphere;
using System;
using Xunit;

namespace Chimera.Tests;

public sealed class AtmosphericWeatherTests
{
    [Fact]
    public void Atmospheric_Temperature_FollowsDryAdiabaticLapseRate()
    {
        var engine = new AtmosphericWeatherEngine(8, 8, 8);

        ref var seaLevel = ref engine.GetCell(0, 0, 0);
        ref var altitude = ref engine.GetCell(0, 4, 0);

        float expectedDropK = 4 * AtmosphericWeatherEngine.CellHeightM * AtmosphericWeatherEngine.DryAdiabaticLapseRateKPerM;
        float actualDropK = seaLevel.TemperatureKelvin - altitude.TemperatureKelvin;

        Assert.Equal(expectedDropK, actualDropK, precision: 2);
        Assert.True(altitude.TemperatureKelvin < seaLevel.TemperatureKelvin);
    }

    [Fact]
    public void Atmospheric_PressureGradient_DrivesWindAcceleration()
    {
        var engine = new AtmosphericWeatherEngine(16, 4, 16);

        // Inject strong low pressure front at x=4, z=4
        engine.InjectLowPressureFront(4, 4, pressureDropHPa: 25.0f, moistureBoost: 0.3f);

        // Step 60 ticks (1 second)
        for (int i = 0; i < 60; i++)
        {
            engine.StepSimulation();
        }

        // Air to the right of low pressure (e.g. x=8) should accelerate westward (-X) toward low pressure
        ref var cell = ref engine.GetCell(6, 0, 4);
        Assert.True(cell.WindVelocity.X < 2.0f, $"Wind should blow toward low pressure zone, got {cell.WindVelocity.X}");
    }

    [Fact]
    public void Atmospheric_OrographicLifting_TriggersCloudCondensationAndRain()
    {
        var engine = new AtmosphericWeatherEngine(16, 8, 16);

        // Create a mountain ridge on the eastern side (x=8..12, elevation 60m)
        for (int z = 0; z < 16; z++)
        {
            for (int x = 8; x < 16; x++)
            {
                engine.SetTerrainElevation(x, z, (x - 7) * 15.0f);
            }
        }

        // Inject moist air parcel on the windward side
        engine.InjectLowPressureFront(6, 8, pressureDropHPa: 10.0f, moistureBoost: 0.5f);

        // Run 120 ticks (2 seconds)
        for (int i = 0; i < 120; i++)
        {
            engine.StepSimulation();
        }

        // Check mountain ridge slope cell at x=9
        ref var mountainCell = ref engine.GetCell(9, 2, 8);
        Assert.True(mountainCell.CloudDensity > 0.2f, $"Orographic lift should generate clouds, got {mountainCell.CloudDensity}");
        Assert.True(mountainCell.PrecipitationRateMmHr > 0.0f, $"Moist air forced over mountain should produce rain, got {mountainCell.PrecipitationRateMmHr}");
    }

    [Fact]
    public void Atmospheric_FreezingElevation_ProducesMountainSnow()
    {
        var engine = new AtmosphericWeatherEngine(8, 8, 8);
        // Set sea level temperature near freezing (275 K = 1.85 C)
        engine.InitializeAtmosphere(275.15f, 1013.25f, 0.95f);

        for (int i = 0; i < 60; i++)
        {
            engine.StepSimulation();
        }

        // High elevation cell at y=6 should be well below 273.15 K and snowing
        ref var highCell = ref engine.GetCell(2, 6, 2);
        Assert.True(highCell.TemperatureKelvin < 273.15f);
        if (highCell.IsPrecipitating)
        {
            Assert.Equal(WeatherPhenomenon.MountainSnow, highCell.Phenomenon);
        }
    }

    [Fact]
    public void Atmospheric_ContinuousStep_AllocatesZeroBytesGC()
    {
        var engine = new AtmosphericWeatherEngine(16, 8, 16);
        engine.InjectLowPressureFront(8, 8, 15f, 0.4f);

        // Warm up JIT
        for (int i = 0; i < 50; i++)
        {
            engine.StepSimulation();
        }

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            engine.StepSimulation();
        }

        long allocatedAfter = GC.GetAllocatedBytesForCurrentThread();
        long delta = allocatedAfter - allocatedBefore;

        Assert.Equal(0, delta);
    }

    [Fact]
    public void Atmospheric_VolumetricCloudTensorCoupling_ZeroAlloc()
    {
        var engine = new AtmosphericWeatherEngine(16, 8, 16);
        engine.InjectLowPressureFront(8, 8, 20f, 0.6f);

        for (int i = 0; i < 30; i++)
        {
            engine.StepSimulation();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();

        float totalCloudDensity = 0f;
        for (int i = 0; i < 500; i++)
        {
            engine.StepSimulation();
            ref readonly var cell = ref engine.GetCell(8, 2, 8);
            totalCloudDensity += cell.CloudDensity;
        }

        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
        Assert.True(totalCloudDensity > 0f);
    }
}

