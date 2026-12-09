using System;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Sliders;

namespace Chimera.Core.Macro.Brewing;

/// <summary>
/// Unmanaged fermentation and subterranean brewing engine for Dwarf Fortress.
/// Models enzyme kinetics, thermal sensitivity, seed preservation invariants, and dwarven alcohol dependency.
/// Zero heap allocations in DoD loops.
/// </summary>
public static class DfBrewingEngine
{
    public const float OptimalFermentTempUrist = 10040.0f; // ~16 C cellar temperature
    public const float FreezingTempUrist = 10000.0f; // Freezing threshold
    public const float ScaldingTempUrist = 11000.0f; // Scalding / Yeast death threshold

    public static void GetBeverageSpecs(
        DfBeverageType beverage,
        out float abvPercent,
        out float baseRatePerSecond,
        out byte drinkUnitsPerCrop)
    {
        switch (beverage)
        {
            case DfBeverageType.DwarvenWine: // From Plump Helmets
                abvPercent = 12.0f;
                baseRatePerSecond = 0.08f;
                drinkUnitsPerCrop = 5;
                break;
            case DfBeverageType.DwarvenBeer: // From Cave Wheat
                abvPercent = 6.5f;
                baseRatePerSecond = 0.06f;
                drinkUnitsPerCrop = 5;
                break;
            case DfBeverageType.DwarvenAle: // From Pig Tails
                abvPercent = 8.0f;
                baseRatePerSecond = 0.07f;
                drinkUnitsPerCrop = 5;
                break;
            case DfBeverageType.DwarvenRum: // From Sweet Pods
            default:
                abvPercent = 18.0f;
                baseRatePerSecond = 0.05f;
                drinkUnitsPerCrop = 5;
                break;
        }
    }

    public static DfFermentationVat CreateVat(
        uint vatId,
        DfBeverageType beverage,
        float currentTempUrist = OptimalFermentTempUrist,
        byte inputCrops = 1)
    {
        GetBeverageSpecs(beverage, out float abv, out float rate, out byte drinkUnitsPerCrop);
        byte totalDrink = (byte)(inputCrops * drinkUnitsPerCrop);
        byte totalSeeds = inputCrops; // 1:1 invariant

        return new DfFermentationVat(
            vatId: vatId,
            beverageType: beverage,
            currentTempUrist: currentTempUrist,
            baseRatePerSecond: rate,
            abvPercent: abv,
            inputCropUnits: inputCrops,
            outputDrinkUnits: totalDrink,
            outputSeedUnits: totalSeeds
        );
    }

    /// <summary>
    /// Discrete 60Hz evaluation of fermentation progress.
    /// Thermal bell-curve governs yeast kinetics; extreme heat kills yeast.
    /// </summary>
    public static void StepVat(ref DfFermentationVat vat, float dtSeconds, float sliderMultiplier = 1.0f)
    {
        if (!vat.IsActive || vat.IsCompleted || vat.SpoiledThermal)
            return;

        // Thermal guards
        if (vat.CurrentTemperatureUrist >= ScaldingTempUrist)
        {
            vat.Flags |= 0x8; // Spoiled by excessive heat
            vat.Flags &= unchecked((byte)~0x1); // Clear active
            return;
        }

        if (vat.CurrentTemperatureUrist <= FreezingTempUrist)
        {
            // Freezing stalls yeast activity without spoiling
            return;
        }

        // Bell curve around optimal cellar temperature (10040 Urist)
        float tempDelta = MathF.Abs(vat.CurrentTemperatureUrist - OptimalFermentTempUrist);
        float thermalEfficiency = MathF.Max(0.05f, 1.0f - (tempDelta / 800.0f));

        float effectiveRate = vat.BaseRatePerSecond * thermalEfficiency * MathF.Max(0.1f, sliderMultiplier);
        vat.FermentationProgress += effectiveRate * dtSeconds;

        if (vat.FermentationProgress >= 1.0f)
        {
            vat.FermentationProgress = 1.0f;
            vat.Flags |= 0x4; // Completed
            vat.Flags &= unchecked((byte)~0x1); // Clear active
        }
    }

    /// <summary>
    /// Evaluates dwarven work speed efficiency modifier based on blood alcohol, withdrawal time,
    /// and continuous <see cref="DfSliderDefinitions.DwarvenAlcoholDependencySliderId"/>.
    /// </summary>
    public static float CalculateDwarvenWorkModifier(float bloodAlcoholPercent, float secondsSinceLastDrink, float alcoholDependencySlider = 0.5f)
    {
        // 1. Inebriation drunkenness penalty
        if (bloodAlcoholPercent >= 0.15f)
        {
            float drunkExcess = (bloodAlcoholPercent - 0.15f) / 0.15f;
            return Math.Clamp(1.0f - drunkExcess * 0.50f, 0.40f, 1.0f);
        }

        // 2. Pleasant buzz: +10% work speed
        if (bloodAlcoholPercent >= 0.02f)
        {
            return 1.10f;
        }

        // 3. Withdrawal penalty modulated by continuous Alcohol Dependency slider
        float depMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.DwarvenAlcoholDependencySliderId, alcoholDependencySlider);
        float withdrawalStartSec = 1800.0f / MathF.Max(0.25f, depMult);
        if (secondsSinceLastDrink > withdrawalStartSec)
        {
            float penaltyRatio = Math.Clamp((secondsSinceLastDrink - withdrawalStartSec) / 3600.0f, 0.0f, 1.0f);
            return 1.0f - penaltyRatio * 0.50f;
        }

        return 1.0f;
    }

    public static SimItemArchetypeId MapBeverageToArchetype(DfBeverageType beverage) => beverage switch
    {
        DfBeverageType.DwarvenWine => SimItemArchetypeId.DwarvenWine,
        DfBeverageType.DwarvenBeer => SimItemArchetypeId.DwarvenBeer,
        DfBeverageType.DwarvenAle => SimItemArchetypeId.HeartyDwarvenAle,
        DfBeverageType.DwarvenRum => SimItemArchetypeId.DwarvenRum,
        _ => SimItemArchetypeId.HeartyDwarvenAle
    };

    /// <summary>
    /// Continuous hepatic clearance of blood alcohol content over time.
    /// Standard clearance: ~0.015% BAC per hour (~0.00000416% per second).
    /// </summary>
    public static float StepBloodAlcoholClearance(float currentBac, float dtSeconds, float liverEfficiency = 1.0f)
    {
        const float BaseClearancePerSecond = 0.00000416f; // ~0.015% per hour
        float clearance = BaseClearancePerSecond * MathF.Max(0.1f, liverEfficiency) * dtSeconds;
        return MathF.Max(0.0f, currentBac - clearance);
    }
}
