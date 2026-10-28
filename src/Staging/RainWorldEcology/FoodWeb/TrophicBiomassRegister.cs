using System;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.FoodWeb;

namespace Chimera.Staging.RainWorldEcology.FoodWeb;

/// <summary>
/// Unmanaged record tracking regional trophic biomass state, capacity, and caloric flux.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TrophicBiomassRegister
{
    public byte SpeciesId;
    public TrophicLevel Level;
    public float CurrentBiomass;
    public float CarryingCapacity;
    public float BasalGrowthRate;
    public float CaloricDemandPerKg;
    public float LindemanEfficiency;

    public readonly float Saturation => CarryingCapacity > 0.001f ? CurrentBiomass / CarryingCapacity : 0.0f;

    public TrophicBiomassRegister(
        byte speciesId,
        TrophicLevel level,
        float initialBiomass,
        float carryingCapacity,
        float basalGrowthRate = 0.05f,
        float caloricDemandPerKg = 0.02f,
        float lindemanEfficiency = 0.10f)
    {
        SpeciesId = speciesId;
        Level = level;
        CurrentBiomass = MathF.Max(0.0f, initialBiomass);
        CarryingCapacity = MathF.Max(0.01f, carryingCapacity);
        BasalGrowthRate = basalGrowthRate;
        CaloricDemandPerKg = caloricDemandPerKg;
        LindemanEfficiency = lindemanEfficiency;
    }

    /// <summary>
    /// Steps natural logistic growth for primary producers.
    /// </summary>
    public void StepLogisticGrowth(float seasonalScarcityFactor = 0.0f)
    {
        if (Level != TrophicLevel.PrimaryProducer) return;

        float effectiveRate = BasalGrowthRate * (1.0f - Math.Clamp(seasonalScarcityFactor, 0.0f, 0.9f));
        float growth = effectiveRate * CurrentBiomass * (1.0f - (CurrentBiomass / CarryingCapacity));
        CurrentBiomass = Math.Clamp(CurrentBiomass + growth, 0.0f, CarryingCapacity);
    }

    /// <summary>
    /// Harvests biomass requested by a consumer, clamped to available biomass.
    /// </summary>
    public float HarvestBiomass(float demandedBiomass)
    {
        float available = MathF.Max(0.0f, CurrentBiomass);
        float harvested = MathF.Min(available, demandedBiomass);
        CurrentBiomass -= harvested;
        return harvested;
    }

    /// <summary>
    /// Ingests prey biomass with Lindeman efficiency conversion.
    /// </summary>
    public void IngestBiomass(float preyBiomass)
    {
        float converted = preyBiomass * LindemanEfficiency;
        CurrentBiomass = Math.Clamp(CurrentBiomass + converted, 0.0f, CarryingCapacity * 1.5f);
    }

    /// <summary>
    /// Applies metabolic burn (Kleiber's law / basal demand).
    /// </summary>
    public void StepMetabolicBurn()
    {
        float burn = CurrentBiomass * CaloricDemandPerKg;
        CurrentBiomass = MathF.Max(0.0f, CurrentBiomass - burn);
    }
}
