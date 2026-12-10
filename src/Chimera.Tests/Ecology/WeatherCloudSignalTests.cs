using System;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Ecology;

/// <summary>
/// Measures the cloud water that the game gives to the storm water budget (StepStormTick), on the TEST SEED, with the
/// weather engines set up and stepped as the game does it. A storm needs cloud water that changes with time.
/// </summary>
public sealed class WeatherCloudSignalTests
{
    private const ulong TestSeed = 0x03249654F4F44954UL;
    private readonly ITestOutputHelper _output;

    public WeatherCloudSignalTests(ITestOutputHelper output) => _output = output;

    private string Describe(string name, float[] samples)
    {
        var sorted = (float[])samples.Clone();
        Array.Sort(sorted);
        float Above(float v) { int n = 0; foreach (float s in samples) if (s > v) n++; return (float)n / samples.Length; }
        string line = $"{name}: {samples.Length} samples, min {sorted[0]:F3}, median {sorted[sorted.Length / 2]:F3}, p90 {sorted[(int)(sorted.Length * 0.9)]:F3}, max {sorted[^1]:F3}, time above 0.5 {Above(0.5f):P1}, above 0.6 {Above(0.6f):P1}, above 0.7 {Above(0.7f):P1}";
        _output.WriteLine(line);
        return line;
    }

    [Fact]
    public void DfWeatherEngine_CloudDensityNeverChanges_SoNoThresholdMakesNaturalStorms()
    {
        // As MainWorld.Startup.Environment: 16 x 16 cells, the centre cell rains. As the worker: one step each second.
        var weather = new DfAtmosphericWeatherEngine(16, 16);
        ref var centre = ref weather.GetCell(8, 8);
        centre.Precipitation = DfPrecipitationType.Rain;
        centre.PrecipitationIntensity = 0.5f;
        float urist = DfMaterialTensor.KelvinToUrist(293.15f);

        const int seconds = 2 * 24 * 3600; // two days of game seconds at the 1 Hz hazard step
        var samples = new float[seconds];
        for (int s = 0; s < seconds; s++)
        {
            weather.Step(ambientTempUrist: urist, densitySliderVal: 0.5f, evilFrequencySliderVal: 0.2f, dtSeconds: 1.0f);
            float sum = 0f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    sum += weather.GetCell(8 + dx, 8 + dz).CloudDensity;
            samples[s] = sum / 9f;
        }
        Describe("DfAtmosphericWeatherEngine 3x3 mean CloudDensity at the shelter", samples);

        // The engine has no writer of CloudDensity after its constructor: the field is 0.5 everywhere, at every second.
        Assert.All(samples, v => Assert.Equal(0.5f, v));
    }

    [Fact]
    public void OrographicWeatherEngine_CloudDensityAtTheShelter_IsMeasured()
    {
        // As MainWorld.Startup.Environment: terrain heights of the seed around the shelter, one low-pressure front at
        // the centre. As MainWorld.HeroPhysics: one StepSimulation for each rendered frame (here 60 per second).
        var strat = new GeologicalStratigraphyGenerator(TestSeed);
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(strat, TestSeed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        var oro = new AtmosphericWeatherEngine(16, 8, 16);
        for (int oz = 0; oz < 16; oz++)
            for (int ox = 0; ox < 16; ox++)
                oro.SetTerrainElevation(ox, oz, strat.GetSurfaceElevation((int)spawn.X - 8 + ox, (int)spawn.Z - 8 + oz));
        oro.InjectLowPressureFront(8, 8, pressureDropHPa: 18.0f, moistureBoost: 0.55f);

        const int seconds = 180;
        var samples = new float[seconds];
        for (int s = 0; s < seconds; s++)
        {
            for (int f = 0; f < 60; f++) oro.StepSimulation();
            float sum = 0f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    sum += oro.GetCell(8 + dx, 2, 8 + dz).CloudDensity;
            samples[s] = sum / 9f;
        }
        Describe("AtmosphericWeatherEngine 3x3 mean CloudDensity at the shelter (y = 2)", samples);

        // After the first minute the field does not change by more than 0.01: there is no weather cycle.
        float min = float.MaxValue, max = float.MinValue;
        for (int s = 60; s < seconds; s++) { min = MathF.Min(min, samples[s]); max = MathF.Max(max, samples[s]); }
        _output.WriteLine($"After the first minute: min {min:F3}, max {max:F3}");
        Assert.True(max - min <= 0.01f, $"The orographic cloud field changed by {max - min:F3} after the first minute.");
    }
}
