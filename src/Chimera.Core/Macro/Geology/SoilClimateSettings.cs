using System;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Climate limits for the topsoil of the stratigraphy. Soil gets thin above the freezing level and frost strips it
/// to bare rock higher up. Both lines come from the surface climate model (<see cref="AlpineSurfaceClimate"/>) at the
/// mean climate (temperature coordinate 0), so the lines do not depend on the position and move with the climate sliders.
/// </summary>
public readonly struct SoilClimateSettings
{
    /// <summary>The surface climate model (sliders 630 to 636).</summary>
    public readonly AlpineClimateSettings Climate;

    /// <summary>Mean air temperature below the freezing point where frost strips all topsoil (K, slider 700).</summary>
    public readonly float BareRockBelowFreezingK;

    public SoilClimateSettings(in AlpineClimateSettings climate, float bareRockBelowFreezingK)
    {
        Climate = climate;
        BareRockBelowFreezingK = bareRockBelowFreezingK;
    }

    public static SoilClimateSettings FromBank(ContinuousParameterBank bank) => new(
        AlpineClimateSettings.FromBank(bank),
        bank.GetSliderValue(SliderId.SoilBareRockBelowFreezing));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static SoilClimateSettings Default { get; } = FromBank(new ContinuousParameterBank());

    /// <summary>World Y of the mean freezing level. Above it, the soil is thin (high mountain shoulders).</summary>
    public float ThinSoilLineWorldY(float seaLevelY) => LineWorldY(seaLevelY, AlpineSurfaceClimate.WaterFreezingPointK);

    /// <summary>World Y where the mean air temperature is <see cref="BareRockBelowFreezingK"/> below freezing. Above it, there is no soil.</summary>
    public float BareRockLineWorldY(float seaLevelY) => LineWorldY(seaLevelY, AlpineSurfaceClimate.WaterFreezingPointK - BareRockBelowFreezingK);

    /// <summary>World Y where the mean surface air temperature falls to <paramref name="temperatureK"/>.</summary>
    private float LineWorldY(float seaLevelY, float temperatureK)
    {
        float coolingPerWorldMetre = AlpineSurfaceClimate.EnvironmentalLapseRateKPerM * Climate.AltitudeExaggeration;
        float warmthK = Climate.SeaLevelMeanTemperatureK - temperatureK;
        if (coolingPerWorldMetre <= 0f) return warmthK <= 0f ? seaLevelY : float.PositiveInfinity;
        return seaLevelY + MathF.Max(warmthK / coolingPerWorldMetre, 0f);
    }
}
