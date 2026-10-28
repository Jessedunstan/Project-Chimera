using System;
using Chimera.Staging.DwarfFortress.Sliders;

namespace Chimera.Staging.DwarfFortress.Atmosphere;

/// <summary>
/// Deterministic 60Hz atmospheric weather and precipitation engine.
/// Simulates natural rainfall/snowfall cycles, thermal phase boundaries (Degrees Urist),
/// and evil biome sludge/blood precipitation hazards.
/// Zero heap allocations, pure unmanaged structs.
/// </summary>
public sealed class DfAtmosphericWeatherEngine
{
    private readonly DfAtmosphericCell[] _cells;
    public int Width { get; }
    public int Length { get; }

    public DfAtmosphericWeatherEngine(int width, int length)
    {
        Width = width;
        Length = length;
        _cells = new DfAtmosphericCell[width * length];

        for (int i = 0; i < _cells.Length; i++)
        {
            _cells[i] = new DfAtmosphericCell(DfPrecipitationType.None);
        }
    }

    public ref DfAtmosphericCell GetCell(int x, int z)
    {
        return ref _cells[z * Width + x];
    }

    /// <summary>
    /// Evaluates 1 discrete simulation step (e.g., at 60Hz microTicks).
    /// </summary>
    public void Step(
        float ambientTempUrist = 10050.0f, // 10050 Urist ~ 14 deg C
        float densitySliderVal = 0.5f,
        float evilFrequencySliderVal = 0.5f,
        float dtSeconds = 1.0f / 60.0f)
    {
        float densityMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.PrecipitationDensitySliderId, densitySliderVal);
        float evilMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.EvilWeatherFrequencySliderId, evilFrequencySliderVal);

        for (int i = 0; i < _cells.Length; i++)
        {
            ref DfAtmosphericCell cell = ref _cells[i];

            // Natural state transition based on ambient temperature
            if (cell.Precipitation == DfPrecipitationType.Rain && ambientTempUrist < 10000.0f)
            {
                cell.Precipitation = DfPrecipitationType.Snow;
            }
            else if (cell.Precipitation == DfPrecipitationType.Snow && ambientTempUrist >= 10005.0f)
            {
                cell.Precipitation = DfPrecipitationType.Rain;
            }

            // Evil weather transmutation
            float effectiveEvil = cell.EvilTaint * evilMult;
            if (effectiveEvil > 0.60f && (cell.Precipitation == DfPrecipitationType.Rain || cell.Precipitation == DfPrecipitationType.None))
            {
                cell.Precipitation = effectiveEvil > 0.85f ? DfPrecipitationType.ThrillingSludge : DfPrecipitationType.BloodRain;
                cell.PrecipitationIntensity = Math.Max(0.4f, cell.PrecipitationIntensity);
            }

            // Accumulate surface film / precipitation depth
            if (cell.Precipitation != DfPrecipitationType.None)
            {
                float rateMmPerSec = cell.Precipitation switch
                {
                    DfPrecipitationType.Rain => 5.0f,
                    DfPrecipitationType.Snow => 2.0f,
                    DfPrecipitationType.FreezingRain => 4.0f,
                    DfPrecipitationType.BloodRain => 6.0f,
                    DfPrecipitationType.ThrillingSludge => 3.0f,
                    DfPrecipitationType.FoulFog => 1.0f,
                    _ => 0.0f
                };

                cell.SurfaceAccumulationMm += rateMmPerSec * cell.PrecipitationIntensity * densityMult * dtSeconds;
            }
        }
    }
}
