using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Micro.Physiology;

/// <summary>
/// Discrete stages of blood alcohol intoxication and neuro-motor impairment.
/// </summary>
public enum AlcoholIntoxicationStage : byte
{
    Sober = 0,         // BAC < 0.02
    Tipsy = 1,         // BAC 0.02 - 0.08 (+10 Warmth & Camaraderie, claustrophobia relief)
    Inebriated = 2,    // BAC 0.08 - 0.16 (Pain dampening, mild motor clumsiness)
    Stupor = 3,        // BAC 0.16 - 0.28 (Heavy ataxia, deep analgesia, slurred speech)
    Blackout = 4       // BAC >= 0.28 (Severe consciousness depression, downing hazard)
}

/// <summary>
/// Unmanaged 36-byte blittable struct modeling colonist digestion, bloodstream pharmacokinetics,
/// Dwarf alcohol dehydrogenase kinetics, Cinder Tincture analgesia, and cellular wound repair.
/// Zero steady-state heap allocations, discrete 60Hz tick ODE integration (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistPharmacokineticsRecord : IEquatable<ColonistPharmacokineticsRecord>
{
    public SubterraneanSpeciesKind Species;
    public float GutAlcoholReservoir;           // Ingested alcohol awaiting absorption [0.0 to 2.0]
    public float BloodAlcoholConcentration;      // Circulating Blood Alcohol Content (BAC) [0.0 to 1.0]
    public float AlcoholTolerance;              // Hepatic & neuro-tolerance dampening motor clumsiness [0.0 to 1.0]
    public float ActiveTinctureAntisepticLevel;  // Circulating Cinder Tincture concentration [0.0 to 1.0]
    public ulong ContinuousTicksIntoxicated;     // Continuous 60Hz ticks under BAC influence
    public ulong ContinuousTicksTinctureActive;  // Continuous 60Hz ticks under Cinder Tincture influence

    public static ColonistPharmacokineticsRecord Create(SubterraneanSpeciesKind species = SubterraneanSpeciesKind.Dwarf)
    {
        return new ColonistPharmacokineticsRecord
        {
            Species = species,
            GutAlcoholReservoir = 0.0f,
            BloodAlcoholConcentration = 0.0f,
            AlcoholTolerance = species == SubterraneanSpeciesKind.Dwarf ? 0.20f : 0.0f, // Dwarfs have baseline genetic tolerance
            ActiveTinctureAntisepticLevel = 0.0f,
            ContinuousTicksIntoxicated = 0,
            ContinuousTicksTinctureActive = 0
        };
    }

    /// <summary>
    /// Ingests a flagon of Hearty Dwarven Ale into the gut digestive reservoir.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void IngestAle(float volumeUnits = 1.0f)
    {
        // 1 standard flagon delivers 0.080 units of alcohol into the stomach/gut
        GutAlcoholReservoir = Math.Clamp(GutAlcoholReservoir + (volumeUnits * 0.080f), 0.0f, 2.0f);
    }

    /// <summary>
    /// Topically applies or administers Cinder Tincture for wound sanitization and analgesia.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyCinderTincture(float doseUnits = 1.0f)
    {
        // 1 dose of Cinder Tincture elevates circulating antiseptic/analgesic by 0.60
        ActiveTinctureAntisepticLevel = Math.Clamp(ActiveTinctureAntisepticLevel + (doseUnits * 0.60f), 0.0f, 1.0f);
    }

    /// <summary>
    /// Discrete 60Hz tick continuous pharmacokinetics ODE step.
    /// Integrates gut gastric absorption, hepatic clearance (Dwarf 2.5x advantage), and topical metabolic decay.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepSimulation(float deltaSeconds = 1.0f / 60.0f)
    {
        // 1. Gastric Absorption ODE (First-order transfer from gut reservoir into bloodstream)
        if (GutAlcoholReservoir > 0.0001f)
        {
            const float gastricAbsorptionRate = 0.25f; // ~10 seconds to fully absorb flagon
            float absorbed = GutAlcoholReservoir * gastricAbsorptionRate * deltaSeconds;
            GutAlcoholReservoir = Math.Max(0.0f, GutAlcoholReservoir - absorbed);
            BloodAlcoholConcentration = Math.Min(1.0f, BloodAlcoholConcentration + absorbed);
        }

        // 2. Hepatic Clearance (Alcohol Dehydrogenase enzyme kinetics)
        // Law XI: Dwarf Fortress anatomical depth - Dwarfs possess 2.5x hepatic alcohol dehydrogenase rate!
        float baseClearanceRate = Species switch
        {
            SubterraneanSpeciesKind.Dwarf => 0.0030f,  // Clears ~0.18 BAC per minute
            SubterraneanSpeciesKind.Human => 0.0012f,  // Clears ~0.072 BAC per minute
            SubterraneanSpeciesKind.Elf => 0.0008f,    // Clears ~0.048 BAC per minute
            _ => 0.0012f
        };

        // Long-term tolerance increases liver clearance efficiency by up to +50%
        float effectiveClearance = baseClearanceRate * (1.0f + (AlcoholTolerance * 0.50f));
        BloodAlcoholConcentration = Math.Max(0.0f, BloodAlcoholConcentration - (effectiveClearance * deltaSeconds));

        // 3. Tolerance Adaptation
        if (BloodAlcoholConcentration >= 0.03f)
        {
            // Gradual neuro-hepatic adaptation under chronic alcohol exposure
            AlcoholTolerance = Math.Min(1.0f, AlcoholTolerance + (0.00015f * deltaSeconds * BloodAlcoholConcentration));
            ContinuousTicksIntoxicated++;
        }
        else
        {
            // Slow tolerance decay during sobriety
            AlcoholTolerance = Math.Max(0.0f, AlcoholTolerance - (0.000015f * deltaSeconds));
            ContinuousTicksIntoxicated = 0;
        }

        // 4. Cinder Tincture Pharmacokinetics (Antiseptic/Analgesic metabolic clearance)
        if (ActiveTinctureAntisepticLevel > 0.0001f)
        {
            const float tinctureMetabolicDecayRate = 0.020f; // Lasts ~50 seconds per dose
            ActiveTinctureAntisepticLevel = Math.Max(0.0f, ActiveTinctureAntisepticLevel - (tinctureMetabolicDecayRate * deltaSeconds));
            ContinuousTicksTinctureActive++;
        }
        else
        {
            ContinuousTicksTinctureActive = 0;
        }
    }

    /// <summary>
    /// Current clinical stage of alcohol intoxication.
    /// </summary>
    public readonly AlcoholIntoxicationStage IntoxicationStage
    {
        get
        {
            if (BloodAlcoholConcentration < 0.020f) return AlcoholIntoxicationStage.Sober;
            if (BloodAlcoholConcentration < 0.080f) return AlcoholIntoxicationStage.Tipsy;
            if (BloodAlcoholConcentration < 0.160f) return AlcoholIntoxicationStage.Inebriated;
            if (BloodAlcoholConcentration < 0.280f) return AlcoholIntoxicationStage.Stupor;
            return AlcoholIntoxicationStage.Blackout;
        }
    }

    /// <summary>
    /// Mood bonus [0.0, +12.0] granted by Hearty Dwarven Ale.
    /// Provides +10 (+12 for Dwarfs) "Warmth & Camaraderie" during Tipsy and Inebriated stages,
    /// tapering off during extreme Stupor/Blackout.
    /// </summary>
    public readonly float WarmthAndCamaraderieMood
    {
        get
        {
            float maxMood = Species == SubterraneanSpeciesKind.Dwarf ? 12.0f : 10.0f;
            return IntoxicationStage switch
            {
                AlcoholIntoxicationStage.Sober => 0.0f,
                AlcoholIntoxicationStage.Tipsy => Math.Min(maxMood, 4.0f + ((BloodAlcoholConcentration / 0.080f) * (maxMood - 4.0f))),
                AlcoholIntoxicationStage.Inebriated => maxMood,
                AlcoholIntoxicationStage.Stupor => maxMood * 0.60f,
                AlcoholIntoxicationStage.Blackout => -5.0f, // Severe nausea/confusion
                _ => 0.0f
            };
        }
    }

    /// <summary>
    /// Ratio [0.0, 1.0] by which subterranean claustrophobia panic, low headroom anxiety,
    /// and sky deprivation Poisson hazard rates are suppressed.
    /// </summary>
    public readonly float ClaustrophobiaSuppression
    {
        get
        {
            // Tipsy & Inebriated states rapidly soothe subterranean claustrophobic terror
            return Math.Clamp(BloodAlcoholConcentration * 12.5f, 0.0f, 1.0f);
        }
    }

    /// <summary>
    /// Total bodily pain dampening ratio [0.0, 0.75].
    /// Combines Cinder Tincture analgesic properties with alcohol central nervous system numbing.
    /// </summary>
    public readonly float PainDampeningRatio
    {
        get
        {
            // Cinder Tincture provides up to 40% direct analgesic relief
            float tinctureAnalgesia = ActiveTinctureAntisepticLevel * 0.40f;

            // Alcohol provides progressive analgesia during Inebriation and Stupor
            float alcoholAnalgesia = BloodAlcoholConcentration >= 0.050f
                ? Math.Min(0.35f, (BloodAlcoholConcentration - 0.050f) * 1.5f)
                : 0.0f;

            return Math.Clamp(tinctureAnalgesia + alcoholAnalgesia, 0.0f, 0.75f);
        }
    }

    /// <summary>
    /// Multiplier on natural cellular tissue regeneration rate [1.0, 2.5].
    /// Active Cinder Tincture accelerates cellular repair up to +150%.
    /// </summary>
    public readonly float CellularHealingMultiplier
    {
        get
        {
            return 1.0f + (ActiveTinctureAntisepticLevel * 1.50f);
        }
    }

    /// <summary>
    /// Locomotion velocity multiplier [0.15, 1.0] accounting for intoxication ataxia.
    /// </summary>
    public readonly float LocomotionMultiplier
    {
        get
        {
            // Tolerance mitigates motor ataxia by up to 40%
            float toleranceMitigation = AlcoholTolerance * 0.40f;
            return IntoxicationStage switch
            {
                AlcoholIntoxicationStage.Sober => 1.0f,
                AlcoholIntoxicationStage.Tipsy => 0.98f,
                AlcoholIntoxicationStage.Inebriated => Math.Clamp(0.85f + (toleranceMitigation * 0.10f), 0.70f, 0.95f),
                AlcoholIntoxicationStage.Stupor => Math.Clamp(0.55f + (toleranceMitigation * 0.20f), 0.40f, 0.75f),
                AlcoholIntoxicationStage.Blackout => 0.15f,
                _ => 1.0f
            };
        }
    }

    /// <summary>
    /// Hand-eye manipulation efficiency multiplier [0.10, 1.0].
    /// </summary>
    public readonly float ManipulationMultiplier
    {
        get
        {
            float toleranceMitigation = AlcoholTolerance * 0.35f;
            return IntoxicationStage switch
            {
                AlcoholIntoxicationStage.Sober => 1.0f,
                AlcoholIntoxicationStage.Tipsy => 0.96f,
                AlcoholIntoxicationStage.Inebriated => Math.Clamp(0.80f + (toleranceMitigation * 0.10f), 0.65f, 0.90f),
                AlcoholIntoxicationStage.Stupor => Math.Clamp(0.45f + (toleranceMitigation * 0.15f), 0.30f, 0.60f),
                AlcoholIntoxicationStage.Blackout => 0.10f,
                _ => 1.0f
            };
        }
    }

    /// <summary>
    /// Consciousness multiplier [0.0, 1.0].
    /// </summary>
    public readonly float ConsciousnessMultiplier
    {
        get
        {
            return IntoxicationStage switch
            {
                AlcoholIntoxicationStage.Blackout => Math.Max(0.05f, 1.0f - (BloodAlcoholConcentration * 2.8f)),
                AlcoholIntoxicationStage.Stupor => 0.70f,
                _ => 1.0f
            };
        }
    }

    public readonly bool Equals(ColonistPharmacokineticsRecord other) =>
        Species == other.Species &&
        GutAlcoholReservoir.Equals(other.GutAlcoholReservoir) &&
        BloodAlcoholConcentration.Equals(other.BloodAlcoholConcentration) &&
        AlcoholTolerance.Equals(other.AlcoholTolerance) &&
        ActiveTinctureAntisepticLevel.Equals(other.ActiveTinctureAntisepticLevel);

    public override readonly bool Equals(object? obj) => obj is ColonistPharmacokineticsRecord other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Species);
        hash.Add(GutAlcoholReservoir);
        hash.Add(BloodAlcoholConcentration);
        hash.Add(AlcoholTolerance);
        hash.Add(ActiveTinctureAntisepticLevel);
        return hash.ToHashCode();
    }
}
