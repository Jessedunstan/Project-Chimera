using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Micro.Physiology;

/// <summary>
/// Identifies bioactive chemical compounds found in consumable subterranean flora, topicals, and spore aerosols.
/// </summary>
public enum PlantCompoundType : byte
{
    None = 0,
    CaffeineAlkaloid = 1,       // Sweet Pod / Coffee Fungus: Acute alertness, chronic adrenal fatigue, withdrawal lethargy
    SlimeMoldAlkaloid = 2,      // Cave Slime / Lichen: Pain dampening, tissue mucus, teratogenic mutation burden
    ExoticFungalSpore = 3,      // Cavern Spores: Sensory neuro-enhancement, atavistic DNA un-silencing
    SwampMiasmaSulfur = 4       // Toxic Bog Gas: Cuticle hardening, pulmonary stress
}

/// <summary>
/// Unmanaged 32-byte struct tracking continuous cumulative pharmacokinetics, tolerance,
/// adrenal fatigue, withdrawal states, and gestational mutagenic burdens.
/// Strictly 0 GC allocation, discrete 60Hz tick ODE integration, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PawnToxicoKineticProfile : IEquatable<PawnToxicoKineticProfile>
{
    // Bioactive circulating concentrations [0.0 to 1.0] (12 bytes = 3 floats)
    public float CaffeineConcentration;       // Circulating stimulant [0.0 to 1.0]
    public float SlimeMoldAlkaloidLoad;       // Circulating lichen narcotic [0.0 to 1.0]
    public float FungalSporeAerosolTiter;     // Respiratory fungal particle load [0.0 to 1.0]

    // Chronic homeostatic adaptations & tolls [0.0 to 1.0] (12 bytes = 3 floats)
    public float AdrenalFatigue;              // Long-term neurological burnout from chronic stimulants [0.0 to 1.0]
    public float WithdrawalSeverity;          // Acute withdrawal shock when habitual compound drops [0.0 to 1.0]
    public float GestationalMutagenicBurden;  // Cumulative teratogen/mutagen passed down to offspring [0.0 to 1.0]

    // Exposure tracking & timers (8 bytes = 2 floats)
    public float ContinuousHabituationTimer;  // Continuous ticks under active substance influence
    public float TicksWithoutDose;            // Continuous ticks of abstinence

    public static PawnToxicoKineticProfile CreateDefault() => new()
    {
        CaffeineConcentration = 0f,
        SlimeMoldAlkaloidLoad = 0f,
        FungalSporeAerosolTiter = 0f,
        AdrenalFatigue = 0f,
        WithdrawalSeverity = 0f,
        GestationalMutagenicBurden = 0f,
        ContinuousHabituationTimer = 0f,
        TicksWithoutDose = 0f
    };

    /// <summary>
    /// Ingests, topically absorbs, or inhales a plant compound dose.
    /// </summary>
    public void IngestCompound(PlantCompoundType compound, float doseQuantity)
    {
        float clampedDose = Math.Clamp(doseQuantity, 0.0f, 1.0f);
        TicksWithoutDose = 0f;

        switch (compound)
        {
            case PlantCompoundType.CaffeineAlkaloid:
                CaffeineConcentration = Math.Min(1.0f, CaffeineConcentration + clampedDose);
                // Relief of withdrawal upon receiving a dose
                WithdrawalSeverity = Math.Max(0.0f, WithdrawalSeverity - clampedDose * 1.5f);
                break;

            case PlantCompoundType.SlimeMoldAlkaloid:
                SlimeMoldAlkaloidLoad = Math.Min(1.0f, SlimeMoldAlkaloidLoad + clampedDose);
                // Slime mold accumulation directly builds gestational mutagenic load
                GestationalMutagenicBurden = Math.Min(1.0f, GestationalMutagenicBurden + clampedDose * 0.15f);
                break;

            case PlantCompoundType.ExoticFungalSpore:
                FungalSporeAerosolTiter = Math.Min(1.0f, FungalSporeAerosolTiter + clampedDose);
                GestationalMutagenicBurden = Math.Min(1.0f, GestationalMutagenicBurden + clampedDose * 0.25f);
                break;

            case PlantCompoundType.SwampMiasmaSulfur:
                GestationalMutagenicBurden = Math.Min(1.0f, GestationalMutagenicBurden + clampedDose * 0.10f);
                break;
        }
    }

    /// <summary>
    /// Discrete 60Hz tick continuous pharmacokinetics ODE step.
    /// Integrates clearance, adrenal degradation, withdrawal shocks, and teratogen decay.
    /// </summary>
    public void StepSimulation(float deltaSeconds = 1.0f / 60.0f)
    {
        // 1. Metabolic Clearance ODEs (Exponential first-order decay)
        const float caffeineHalfLifeRate = 0.065f;
        const float slimeHalfLifeRate = 0.025f;
        const float sporeHalfLifeRate = 0.015f;

        CaffeineConcentration = Math.Max(0.0f, CaffeineConcentration - CaffeineConcentration * caffeineHalfLifeRate * deltaSeconds);
        SlimeMoldAlkaloidLoad = Math.Max(0.0f, SlimeMoldAlkaloidLoad - SlimeMoldAlkaloidLoad * slimeHalfLifeRate * deltaSeconds);
        FungalSporeAerosolTiter = Math.Max(0.0f, FungalSporeAerosolTiter - FungalSporeAerosolTiter * sporeHalfLifeRate * deltaSeconds);

        // 2. Habituation & Adrenal Fatigue:
        // High caffeine concentration (> 0.40) over extended time exhausts adrenal receptors
        if (CaffeineConcentration > 0.40f)
        {
            ContinuousHabituationTimer += deltaSeconds;
            // Chronic accumulation: adrenal fatigue climbs progressively
            AdrenalFatigue = Math.Min(1.0f, AdrenalFatigue + 0.018f * deltaSeconds * (CaffeineConcentration - 0.40f));
        }
        else
        {
            ContinuousHabituationTimer = Math.Max(0.0f, ContinuousHabituationTimer - deltaSeconds * 0.5f);
            // Slow natural recuperation from adrenal burnout when clean
            AdrenalFatigue = Math.Max(0.0f, AdrenalFatigue - 0.002f * deltaSeconds);
        }

        // 3. Withdrawal Syndrome:
        // When caffeine drops below 0.10 but adrenal fatigue is elevated (> 0.20), withdrawal sets in!
        if (CaffeineConcentration < 0.10f && AdrenalFatigue > 0.20f)
        {
            TicksWithoutDose += deltaSeconds * 60.0f;
            // Withdrawal ramps up rapidly to a peak proportional to adrenal dependence
            float targetWithdrawal = AdrenalFatigue * 0.90f;
            WithdrawalSeverity = Math.Min(targetWithdrawal, WithdrawalSeverity + 0.035f * deltaSeconds);
        }
        else
        {
            // Withdrawal subsides as body washes out or recovers
            WithdrawalSeverity = Math.Max(0.0f, WithdrawalSeverity - 0.005f * deltaSeconds);
        }

        // 4. Teratogen/Mutagen Persistence:
        // Mutagen burden decays very slowly (half-life of hours)
        GestationalMutagenicBurden = Math.Max(0.0f, GestationalMutagenicBurden - 0.0001f * deltaSeconds);
    }

    /// <summary>
    /// Calculates net locomotion velocity multiplier caused by active stimulants or acute withdrawals.
    /// </summary>
    public readonly float GetLocomotionVelocityMultiplier()
    {
        // Acute caffeine provides up to +25% burst
        float stimulantBonus = CaffeineConcentration * 0.25f;
        // Adrenal burnout reduces top speed by up to 20%
        float burnoutPenalty = AdrenalFatigue * 0.20f;
        // Acute withdrawal lethargy causes severe sluggishness (up to -45%)
        float withdrawalPenalty = WithdrawalSeverity * 0.45f;

        return Math.Clamp(1.0f + stimulantBonus - burnoutPenalty - withdrawalPenalty, 0.35f, 1.40f);
    }

    /// <summary>
    /// Epigenetically transmits maternal/paternal toxicokinetic mutagen burdens to newborn offspring genome.
    /// High spore and slime mold alkaloid loads stimulate morphological mutations.
    /// </summary>
    public readonly void ApplyGestationalTeratogenesis(ref DwarfGenome offspringGenome, float combinedParentalBurden)
    {
        float totalBurden = Math.Clamp(GestationalMutagenicBurden + combinedParentalBurden * 0.5f, 0.0f, 1.0f);
        if (totalBurden <= 0.05f) return;

        // 1. Elevates offspring base mutation rate
        offspringGenome.MutationRate = Math.Clamp(offspringGenome.MutationRate + totalBurden * 0.08f, 0.01f, 0.35f);

        // 2. Loosens pleiotropic coupling rigidity (allowing radical divergent body plans)
        float currentRigidity = offspringGenome.PleiotropicCouplingRigidity;
        offspringGenome.PleiotropicCouplingRigidity = Math.Max(0.15f, currentRigidity - totalBurden * 0.40f);

        // 3. High fungal spore burden skews pain sensitivity down (thickened callous tissue)
        offspringGenome.PainSensitivity = Math.Max(0.2f, offspringGenome.PainSensitivity - totalBurden * 0.35f);

        // 4. High burden shifts metabolic rate up to process exotic cave biochemistry
        offspringGenome.MetabolicRate = Math.Clamp(offspringGenome.MetabolicRate + totalBurden * 0.25f, 0.5f, 2.5f);
    }

    public readonly bool Equals(PawnToxicoKineticProfile other) =>
        CaffeineConcentration.Equals(other.CaffeineConcentration) &&
        SlimeMoldAlkaloidLoad.Equals(other.SlimeMoldAlkaloidLoad) &&
        FungalSporeAerosolTiter.Equals(other.FungalSporeAerosolTiter) &&
        AdrenalFatigue.Equals(other.AdrenalFatigue) &&
        WithdrawalSeverity.Equals(other.WithdrawalSeverity) &&
        GestationalMutagenicBurden.Equals(other.GestationalMutagenicBurden);

    public override readonly bool Equals(object? obj) => obj is PawnToxicoKineticProfile other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(CaffeineConcentration);
        hash.Add(AdrenalFatigue);
        hash.Add(WithdrawalSeverity);
        hash.Add(GestationalMutagenicBurden);
        return hash.ToHashCode();
    }
}
