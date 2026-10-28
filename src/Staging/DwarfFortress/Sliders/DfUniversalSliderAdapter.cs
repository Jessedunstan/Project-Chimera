using System;
using Chimera.Staging.DwarfFortress.Hydrology;
using Chimera.Staging.DwarfFortress.Thermodynamics;

namespace Chimera.Staging.DwarfFortress.Sliders;

/// <summary>
/// Continuous mathematical slider integration adapter for Dwarf Fortress simulation systems.
/// Adheres to the core Chimera invariant: "Everything is a continuous mathematical slider."
/// Zero allocations during parameter re-evaluation.
/// </summary>
public sealed class DfUniversalSliderAdapter
{
    // Normalized slider values [0.0 .. 1.0]
    public float GeologicalAge { get; private set; } = 0.5f;
    public float TectonicActivity { get; private set; } = 0.5f;
    public float AquiferPermeability { get; private set; } = 0.5f;
    public float GeothermalGradient { get; private set; } = 0.5f;
    public float MetalTensileMultiplier { get; private set; } = 0.5f;
    public float MineralVeinAbundance { get; private set; } = 0.5f;
    public float CavernFrequency { get; private set; } = 0.5f;
    public float HydrologyFlowRate { get; private set; } = 0.5f;
    public float AtmosphericConduction { get; private set; } = 0.5f;

    /// <summary>
    /// Sets a continuous slider by SliderId and returns whether the slider was recognized.
    /// </summary>
    public bool SetSlider(ushort sliderId, float normalizedValue)
    {
        float val = Math.Clamp(normalizedValue, 0.0f, 1.0f);
        switch (sliderId)
        {
            case DfSliderDefinitions.GeologicalAgeSliderId:
                GeologicalAge = val;
                return true;
            case DfSliderDefinitions.TectonicActivitySliderId:
                TectonicActivity = val;
                return true;
            case DfSliderDefinitions.AquiferPermeabilitySliderId:
                AquiferPermeability = val;
                return true;
            case DfSliderDefinitions.GeothermalGradientSliderId:
                GeothermalGradient = val;
                return true;
            case DfSliderDefinitions.MetalTensileMultiplierSliderId:
                MetalTensileMultiplier = val;
                return true;
            case DfSliderDefinitions.MineralVeinAbundanceSliderId:
                MineralVeinAbundance = val;
                return true;
            case DfSliderDefinitions.CavernFrequencySliderId:
                CavernFrequency = val;
                return true;
            case DfSliderDefinitions.HydrologyFlowRateSliderId:
                HydrologyFlowRate = val;
                return true;
            case DfSliderDefinitions.AtmosphericConductionSliderId:
                AtmosphericConduction = val;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Synchronizes continuous sliders directly into active subterranean hydrology engine parameters.
    /// Zero allocations.
    /// </summary>
    public void SynchronizeHydrology(DfSubterraneanHydrologyEngine hydrologyEngine)
    {
        hydrologyEngine.PermeabilityMultiplier = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.AquiferPermeabilitySliderId, AquiferPermeability);

        hydrologyEngine.FlowRateMultiplier = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.HydrologyFlowRateSliderId, HydrologyFlowRate);
    }

    /// <summary>
    /// Computes effective geothermal gradient per meter (Urist) based on active slider.
    /// </summary>
    public float GetEffectiveGeothermalGradient(float baselineGradient = 15.0f)
    {
        float multiplier = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.GeothermalGradientSliderId, GeothermalGradient);
        return baselineGradient * multiplier;
    }

    /// <summary>
    /// Computes effective tensile strength multiplier based on active slider.
    /// </summary>
    public float GetEffectiveTensileMultiplier()
    {
        return DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.MetalTensileMultiplierSliderId, MetalTensileMultiplier);
    }
}
