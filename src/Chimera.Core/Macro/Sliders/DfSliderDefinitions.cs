using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Sliders;

/// <summary>
/// Universal continuous slider identifiers for Dwarf Fortress macro-simulation subsystems.
/// Follows the core rule: "Everything is a continuous mathematical slider."
/// Identified by strongly typed SliderId : ushort.
/// </summary>
public static class DfSliderDefinitions
{
    // Formally registered in Chimera.Core.MathEngine.SliderId (500-599 block)
    public const ushort GeologicalAgeSliderId = (ushort)SliderId.GeologyAge;
    public const ushort TectonicActivitySliderId = (ushort)SliderId.GeologyTectonicActivity;
    public const ushort AquiferPermeabilitySliderId = (ushort)SliderId.HydrologyAquiferPermeability;
    public const ushort GeothermalGradientSliderId = (ushort)SliderId.GeologyGeothermalGradient;
    public const ushort MetalTensileMultiplierSliderId = (ushort)SliderId.MaterialMetalTensileMultiplier;
    public const ushort MineralVeinAbundanceSliderId = (ushort)SliderId.GeologyMineralVeinAbundance;
    public const ushort CavernFrequencySliderId = (ushort)SliderId.GeologyCavernFrequency;
    public const ushort HydrologyFlowRateSliderId = (ushort)SliderId.HydrologyFlowRate;
    public const ushort AtmosphericConductionSliderId = (ushort)SliderId.ThermodynamicsAtmosphericConduction;
    public const ushort SyndromeIncubationRateSliderId = (ushort)SliderId.SyndromeIncubationRate;
    public const ushort SyndromeSeverityMultiplierSliderId = (ushort)SliderId.SyndromeSeverityMultiplier;
    public const ushort MetabolicClearanceRateSliderId = (ushort)SliderId.MetabolicClearanceRate;
    public const ushort StrangeMoodFrequencySliderId = (ushort)SliderId.StrangeMoodFrequency;
    public const ushort ArtifactValueMultiplierSliderId = (ushort)SliderId.ArtifactValueMultiplier;
    public const ushort MoodInsanityBerserkRatioSliderId = (ushort)SliderId.MoodInsanityBerserkRatio;
    public const ushort SiegeEngineTensionForceSliderId = (ushort)SliderId.SiegeEngineTensionForce;
    public const ushort StrikerMassMultiplierSliderId = (ushort)SliderId.StrikerMassMultiplier;
    public const ushort StrikerVelocityMultiplierSliderId = (ushort)SliderId.StrikerVelocityMultiplier;
    public const ushort StrikerSharpnessMultiplierSliderId = (ushort)SliderId.StrikerSharpnessMultiplier;
    public const ushort ExcavationShearThresholdModifierSliderId = (ushort)SliderId.ExcavationShearThresholdModifier;
    public const ushort AnatomicalShearToughnessModifierSliderId = (ushort)SliderId.AnatomicalShearToughnessModifier;
    public const ushort StrikerDullingRateModifierSliderId = (ushort)SliderId.StrikerDullingRateModifier;
    public const ushort StrikerDragMultiplierSliderId = (ushort)SliderId.StrikerDragMultiplier;
    public const ushort ShrapnelDispersionMultiplierSliderId = (ushort)SliderId.ShrapnelDispersionMultiplier;

    /// <summary>
    /// Evaluates continuous scalar modifier for a given slider value [0.0..1.0].
    /// </summary>
    public static float EvaluateSliderMultiplier(ushort sliderId, float normalizedValue)
    {
        float clamped = Math.Clamp(normalizedValue, 0.0f, 1.0f);
        return sliderId switch
        {
            GeologicalAgeSliderId => MathF.Pow(10.0f, (clamped - 0.5f) * 2.0f), // 0.1x to 10x world age
            TectonicActivitySliderId => clamped * 2.0f,                        // 0x to 2x fault lines
            AquiferPermeabilitySliderId => clamped * 3.0f,                     // 0x to 3x seepage speed
            GeothermalGradientSliderId => 0.5f + (clamped * 1.5f),             // 0.5x to 2.0x heat gradient
            MetalTensileMultiplierSliderId => 0.5f + (clamped * 1.0f),         // 0.5x to 1.5x strength
            MineralVeinAbundanceSliderId => clamped * 2.5f,                    // 0x to 2.5x vein frequency
            CavernFrequencySliderId => 0.2f + (clamped * 1.8f),                // 0.2x to 2.0x cavern volume
            HydrologyFlowRateSliderId => 0.1f + (clamped * 2.0f),              // 0.1x to 2.1x fluid equalization
            AtmosphericConductionSliderId => 0.2f + (clamped * 2.0f),          // 0.2x to 2.2x heat spread
            SyndromeIncubationRateSliderId => 0.1f + (clamped * 4.9f),         // 0.1x to 5.0x incubation speed
            SyndromeSeverityMultiplierSliderId => 0.2f + (clamped * 2.8f),     // 0.2x to 3.0x symptom severity
            MetabolicClearanceRateSliderId => 0.1f + (clamped * 2.9f),         // 0.1x to 3.0x toxin clearance
            StrangeMoodFrequencySliderId => 0.1f + (clamped * 2.9f),           // 0.1x to 3.0x inspiration chance
            ArtifactValueMultiplierSliderId => 10.0f + (clamped * 290.0f),      // 10x to 300x value multiplier
            MoodInsanityBerserkRatioSliderId => clamped,                       // 0.0 to 1.0
            SiegeEngineTensionForceSliderId => 0.5f + (clamped * 2.0f),        // 0.5x to 2.5x launch impulse
            StrikerMassMultiplierSliderId => 0.2f + (clamped * 2.8f),           // 0.2x to 3.0x mass
            StrikerVelocityMultiplierSliderId => 0.2f + (clamped * 2.8f),       // 0.2x to 3.0x swing speed
            StrikerSharpnessMultiplierSliderId => 0.1f + (clamped * 3.9f),      // 0.1x to 4.0x edge sharpness
            ExcavationShearThresholdModifierSliderId => 0.5f + (clamped * 1.5f),// 0.5x to 2.0x rock toughness
            AnatomicalShearToughnessModifierSliderId => 0.5f + (clamped * 1.5f),// 0.5x to 2.0x flesh/bone resistance
            StrikerDullingRateModifierSliderId => 0.1f + (clamped * 4.9f),      // 0.1x to 5.0x fatigue wear rate
            StrikerDragMultiplierSliderId => 0.2f + (clamped * 2.8f),           // 0.2x to 3.0x aerodynamic drag
            ShrapnelDispersionMultiplierSliderId => 0.2f + (clamped * 2.8f),    // 0.2x to 3.0x shrapnel velocity/mass
            _ => 1.0f
        };
    }
}

