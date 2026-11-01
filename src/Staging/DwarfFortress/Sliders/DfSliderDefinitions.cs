using System;
using Chimera.Core.MathEngine;

namespace Chimera.Staging.DwarfFortress.Sliders;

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

    // Advanced Anatomy & Engineering Sliders (509-514)
    public const ushort TissueThicknessMultiplierSliderId = 509;
    public const ushort BoneMineralizationSliderId = 510;
    public const ushort BleedingRateMultiplierSliderId = 511;
    public const ushort PainToleranceSliderId = 512;
    public const ushort MechanicalFrictionSliderId = 513;
    public const ushort FluidPumpCapacitySliderId = 514;

    // Minecarts & Subterranean Ecology Sliders (515-518)
    public const ushort RailFrictionCoefficientSliderId = 515;
    public const ushort DerailmentSpeedThresholdSliderId = 516;
    public const ushort FungalGrowthRateSliderId = 517;
    public const ushort NetherCapChillFactorSliderId = 518;

    // Syndromes, Moods & Siege Sliders (519-526)
    public const ushort SyndromeIncubationRateSliderId = 519;
    public const ushort SyndromeSeverityMultiplierSliderId = 520;
    public const ushort MetabolicClearanceRateSliderId = 521;
    public const ushort StrangeMoodFrequencySliderId = 522;
    public const ushort ArtifactValueMultiplierSliderId = 523;
    public const ushort MoodInsanityBerserkRatioSliderId = 524;
    public const ushort SiegeEngineTensionForceSliderId = 525;
    public const ushort BallistaPiercingMomentumLossSliderId = 526;

    // Atmospheric Weather, Fluvial Hydrology & Engineering (527-533)
    public const ushort PrecipitationDensitySliderId = 527;
    public const ushort EvilWeatherFrequencySliderId = 528;
    public const ushort FluvialErosionRateSliderId = 529;
    public const ushort DrainageBasinThresholdSliderId = 530;
    public const ushort BridgeOperationSpeedSliderId = 531;
    public const ushort PressurePlateSensitivitySliderId = 532;
    public const ushort StrikerDullingRateModifier = 533;

    // Metallurgy, Brewing, Diplomacy & Procedural Beasts (534-540)
    public const ushort SmeltingReactionRateSliderId = 534;
    public const ushort FluxCatalysisEfficiencySliderId = 535;
    public const ushort FermentationKineticsSliderId = 536;
    public const ushort DwarvenAlcoholDependencySliderId = 537;
    public const ushort CaravanWagonCapacitySliderId = 538;
    public const ushort DiplomaticFrictionRateSliderId = 539;
    public const ushort ProceduralBeastThreatSliderId = 540;

    // Necromancy & Micro-Anatomical Reanimation (541-545)
    public const ushort NecromanticAuraRadiusSliderId = 541;
    public const ushort ReanimationSpeedMultiplierSliderId = 542;
    public const ushort UndeadStructuralDurabilitySliderId = 543;
    public const ushort SeveredPartBiteTorqueModifierSliderId = 544;
    public const ushort EvilBiomeReanimationChanceSliderId = 545;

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
            TissueThicknessMultiplierSliderId => 0.5f + (clamped * 1.5f),      // 0.5x to 2.0x tissue thickness
            BoneMineralizationSliderId => 0.5f + (clamped * 1.5f),             // 0.5x to 2.0x bone hardness
            BleedingRateMultiplierSliderId => 0.1f + (clamped * 2.9f),         // 0.1x to 3.0x bleed velocity
            PainToleranceSliderId => 0.2f + (clamped * 1.8f),                  // 0.2x to 2.0x pain threshold
            MechanicalFrictionSliderId => 0.2f + (clamped * 2.3f),             // 0.2x to 2.5x transmission loss
            FluidPumpCapacitySliderId => 0.5f + (clamped * 1.5f),              // 0.5x to 2.0x pump volume
            RailFrictionCoefficientSliderId => 0.1f + (clamped * 2.9f),        // 0.1x to 3.0x track drag
            DerailmentSpeedThresholdSliderId => 0.5f + (clamped * 1.5f),       // 0.5x to 2.0x speed limit
            FungalGrowthRateSliderId => 0.1f + (clamped * 2.9f),               // 0.1x to 3.0x crop growth
            NetherCapChillFactorSliderId => 0.2f + (clamped * 2.8f),           // 0.2x to 3.0x cooling power
            SyndromeIncubationRateSliderId => 0.1f + (clamped * 4.9f),         // 0.1x to 5.0x incubation speed
            SyndromeSeverityMultiplierSliderId => 0.2f + (clamped * 2.8f),     // 0.2x to 3.0x symptom severity
            MetabolicClearanceRateSliderId => 0.1f + (clamped * 2.9f),         // 0.1x to 3.0x toxin clearance
            StrangeMoodFrequencySliderId => 0.1f + (clamped * 2.9f),           // 0.1x to 3.0x inspiration chance
            ArtifactValueMultiplierSliderId => 10.0f + (clamped * 290.0f),      // 10x to 300x value multiplier
            MoodInsanityBerserkRatioSliderId => clamped,                       // 0.0 (all Melancholy) to 1.0 (all Berserk)
            SiegeEngineTensionForceSliderId => 0.5f + (clamped * 2.0f),        // 0.5x to 2.5x launch impulse
            BallistaPiercingMomentumLossSliderId => 0.2f + (clamped * 1.8f),    // 0.2x to 2.0x drag loss
            PrecipitationDensitySliderId => 0.1f + (clamped * 2.9f),           // 0.1x to 3.0x rainfall density
            EvilWeatherFrequencySliderId => clamped * 2.5f,                    // 0x to 2.5x evil weather
            FluvialErosionRateSliderId => 0.1f + (clamped * 4.9f),             // 0.1x to 5.0x erosion speed
            DrainageBasinThresholdSliderId => 0.2f + (clamped * 1.8f),         // 0.2x to 2.0x basin threshold
            BridgeOperationSpeedSliderId => 0.5f + (clamped * 2.5f),           // 0.5x to 3.0x transition speed
            PressurePlateSensitivitySliderId => 0.2f + (clamped * 1.8f),       // 0.2x to 2.0x plate trigger sensitivity
            StrikerDullingRateModifier => 0.1f + (clamped * 4.9f),             // 0.1x to 5.0x wear rate
            SmeltingReactionRateSliderId => 0.1f + (clamped * 2.9f),           // 0.1x to 3.0x reaction speed
            FluxCatalysisEfficiencySliderId => 0.5f + (clamped * 1.5f),        // 0.5x to 2.0x flux purification
            FermentationKineticsSliderId => 0.1f + (clamped * 2.9f),           // 0.1x to 3.0x brewing speed
            DwarvenAlcoholDependencySliderId => 0.2f + (clamped * 1.8f),       // 0.2x to 2.0x sobriety penalty
            CaravanWagonCapacitySliderId => 0.5f + (clamped * 2.5f),           // 0.5x to 3.0x trade capacity
            DiplomaticFrictionRateSliderId => 0.2f + (clamped * 4.8f),         // 0.2x to 5.0x tension escalation
            ProceduralBeastThreatSliderId => 0.2f + (clamped * 4.8f),          // 0.2x to 5.0x titan mass
            NecromanticAuraRadiusSliderId => 2.0f + (clamped * 48.0f),         // 2.0m to 50.0m pulse radius
            ReanimationSpeedMultiplierSliderId => 0.2f + (clamped * 2.8f),     // 0.2x to 3.0x undead crawl speed
            UndeadStructuralDurabilitySliderId => 0.5f + (clamped * 4.5f),     // 0.5x to 5.0x bone durability
            SeveredPartBiteTorqueModifierSliderId => 0.2f + (clamped * 2.3f),  // 0.2x to 2.5x bite torque
            EvilBiomeReanimationChanceSliderId => clamped,                     // 0.0 to 1.0 chance
            _ => 1.0f
        };
    }
}
