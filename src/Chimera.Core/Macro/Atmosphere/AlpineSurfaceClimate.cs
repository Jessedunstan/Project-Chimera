using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Atmosphere;

/// <summary>
/// Slider values of the surface climate model. Read once from a <see cref="ContinuousParameterBank"/>.
/// </summary>
public readonly struct AlpineClimateSettings
{
    /// <summary>Mean air temperature at sea level where the climate temperature coordinate is 0 (K).</summary>
    public readonly float SeaLevelMeanTemperatureK;

    /// <summary>Temperature change for a climate temperature coordinate of 1 (K).</summary>
    public readonly float TemperatureAmplitudeK;

    /// <summary>Metres of climate altitude for each metre of world altitude (the world compresses mountain height).</summary>
    public readonly float AltitudeExaggeration;

    /// <summary>Frost index is 0 at this number of kelvin above the freezing point (grass starts to go dry).</summary>
    public readonly float FrostOnsetAboveFreezingK;

    /// <summary>Frost index is 1 at this number of kelvin below the freezing point (permanent snow).</summary>
    public readonly float DeepFrostBelowFreezingK;

    /// <summary>Cosine of the steepest slope that holds full snow.</summary>
    public readonly float SnowHoldSlopeCos;

    /// <summary>Cosine of the slope where all snow slides off.</summary>
    public readonly float SnowShedSlopeCos;

    public AlpineClimateSettings(
        float seaLevelMeanTemperatureK,
        float temperatureAmplitudeK,
        float altitudeExaggeration,
        float frostOnsetAboveFreezingK,
        float deepFrostBelowFreezingK,
        float snowHoldSlopeDeg,
        float snowShedSlopeDeg)
    {
        SeaLevelMeanTemperatureK = seaLevelMeanTemperatureK;
        TemperatureAmplitudeK = temperatureAmplitudeK;
        AltitudeExaggeration = altitudeExaggeration;
        FrostOnsetAboveFreezingK = frostOnsetAboveFreezingK;
        DeepFrostBelowFreezingK = deepFrostBelowFreezingK;
        SnowHoldSlopeCos = MathF.Cos(snowHoldSlopeDeg * (MathF.PI / 180f));
        SnowShedSlopeCos = MathF.Cos(MathF.Max(snowShedSlopeDeg, snowHoldSlopeDeg) * (MathF.PI / 180f));
    }

    public static AlpineClimateSettings FromBank(ContinuousParameterBank bank) => new(
        bank.GetSliderValue(SliderId.ClimateSeaLevelMeanTemperature),
        bank.GetSliderValue(SliderId.ClimateTemperatureAmplitude),
        bank.GetSliderValue(SliderId.ClimateAltitudeExaggeration),
        bank.GetSliderValue(SliderId.ClimateFrostOnsetAboveFreezing),
        bank.GetSliderValue(SliderId.ClimateDeepFrostBelowFreezing),
        bank.GetSliderValue(SliderId.ClimateSnowHoldSlope),
        bank.GetSliderValue(SliderId.ClimateSnowShedSlope));

    /// <summary>The settings from the registered slider defaults.</summary>
    public static AlpineClimateSettings Default { get; } = FromBank(new ContinuousParameterBank());
}

/// <summary>
/// Surface climate of the world: air temperature from the biome climate and the altitude, and from it the
/// frost index that drives dry alpine grass and snow cover. Pure functions, zero heap allocations.
/// There is no fixed snow altitude: the snow line moves with the climate (Law V).
/// </summary>
public static class AlpineSurfaceClimate
{
    /// <summary>Freezing point of water at standard pressure (K).</summary>
    public const float WaterFreezingPointK = 273.15f;

    /// <summary>Mean environmental lapse rate of the International Standard Atmosphere (K per metre).</summary>
    public const float EnvironmentalLapseRateKPerM = 0.0065f;

    /// <summary>Air temperature at a surface point (K).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SurfaceTemperatureK(ulong worldSeed, float worldX, float worldY, float worldZ, float seaLevelY, in AlpineClimateSettings settings)
    {
        float climate = ContinuousBiomeBlender.SampleTemperature(worldSeed, worldX, worldZ);
        return SurfaceTemperatureK(climate, worldY, seaLevelY, in settings);
    }

    /// <summary>Air temperature for a known climate temperature coordinate [-1..1] (K).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SurfaceTemperatureK(float climateTemperature, float worldY, float seaLevelY, in AlpineClimateSettings settings)
    {
        float climateAltitudeM = MathF.Max(worldY - seaLevelY, 0f) * settings.AltitudeExaggeration;
        return settings.SeaLevelMeanTemperatureK
            + (climateTemperature * settings.TemperatureAmplitudeK)
            - (EnvironmentalLapseRateKPerM * climateAltitudeM);
    }

    /// <summary>
    /// Frost index: 0 where the air is warm, <see cref="FreezeFrostIndex"/> at the freezing point, 1 in deep frost.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FrostIndex01(float temperatureK, in AlpineClimateSettings settings)
    {
        float onsetK = WaterFreezingPointK + settings.FrostOnsetAboveFreezingK;
        float span = settings.FrostOnsetAboveFreezingK + settings.DeepFrostBelowFreezingK;
        if (span <= 0f) return temperatureK <= WaterFreezingPointK ? 1f : 0f;
        return Math.Clamp((onsetK - temperatureK) / span, 0f, 1f);
    }

    /// <summary>The frost index at the freezing point. Snow can stay where the frost index is above this value.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FreezeFrostIndex(in AlpineClimateSettings settings)
    {
        float span = settings.FrostOnsetAboveFreezingK + settings.DeepFrostBelowFreezingK;
        return span <= 0f ? 1f : Math.Clamp(settings.FrostOnsetAboveFreezingK / span, 0f, 1f);
    }

    /// <summary>Share of snow that a slope holds: 1 on gentle ground, 0 on a cliff. <paramref name="normalY"/> is the up component of the unit surface normal.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SlopeRetention01(float normalY, in AlpineClimateSettings settings)
    {
        float range = settings.SnowHoldSlopeCos - settings.SnowShedSlopeCos;
        if (range <= 0f) return normalY >= settings.SnowHoldSlopeCos ? 1f : 0f;
        float t = Math.Clamp((normalY - settings.SnowShedSlopeCos) / range, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>Snow cover [0..1] from the frost index and the slope.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SnowCover01(float frostIndex, float normalY, in AlpineClimateSettings settings)
    {
        float freeze = FreezeFrostIndex(in settings);
        if (freeze >= 1f) return 0f;
        float thermal = Math.Clamp((frostIndex - freeze) / (1f - freeze), 0f, 1f);
        return thermal * SlopeRetention01(normalY, in settings);
    }

    /// <summary>
    /// Regional dryness of the grass [0..1] from the climate moisture coordinate: 0 in a rainforest climate,
    /// 1 in a desert climate. Dry regions show cured steppe grass in place of green meadow.
    /// </summary>
    public static float SteppeAridity01(ulong worldSeed, float worldX, float worldZ)
    {
        float moisture = ContinuousBiomeBlender.SampleClimate(worldSeed, worldX, worldZ).Moisture;
        return Math.Clamp(0.5f - (moisture * 0.5f), 0f, 1f);
    }

    /// <summary>World Y of the freezing level at a point. Above it, gentle ground holds snow.</summary>
    public static float SnowLineWorldY(ulong worldSeed, float worldX, float worldZ, float seaLevelY, in AlpineClimateSettings settings)
    {
        float seaLevelTempK = settings.SeaLevelMeanTemperatureK
            + (ContinuousBiomeBlender.SampleTemperature(worldSeed, worldX, worldZ) * settings.TemperatureAmplitudeK);
        float perWorldMetre = EnvironmentalLapseRateKPerM * settings.AltitudeExaggeration;
        if (perWorldMetre <= 0f) return seaLevelTempK <= WaterFreezingPointK ? seaLevelY : float.PositiveInfinity;
        return seaLevelY + MathF.Max((seaLevelTempK - WaterFreezingPointK) / perWorldMetre, 0f);
    }
}
