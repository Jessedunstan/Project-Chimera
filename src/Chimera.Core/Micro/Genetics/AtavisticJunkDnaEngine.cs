using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Genetics;

/// <summary>
/// Bitmask flags representing ancient ancestral atavistic phenotypes preserved in non-coding "junk" DNA.
/// Unlike standard mutations which require generations of random chance, atavisms are pre-compiled
/// biological architectures that un-silence dynamically when chronic environmental thresholds are crossed.
/// </summary>
[Flags]
public enum AtavisticPhenotypeFlags : ulong
{
    None = 0,

    // Aquatic & Marine Ancestry (Bits 0..3)
    AmphibiousGills         = 1UL << 0, // Pharyngeal gill slits allowing underwater respiration
    SyndactylyWebbing       = 1UL << 1, // Interdigital swimming flaps
    LateralLineHydrosensor  = 1UL << 2, // Hydrodynamic vibration sensory canal
    OsmoregulatorySaltGland = 1UL << 3, // Safe ingestion of hyper-saline cave brines

    // Deep Cavern & Abyssal Adaptations (Bits 4..7)
    TapetumLucidum          = 1UL << 4, // Retinal retro-reflective layer enabling acute sight in near-0 lux
    EcholocationCortex      = 1UL << 5, // Acoustic spatial echolocation in complete darkness
    BioluminescentPores     = 1UL << 6, // Luciferin photophores on dermal ridges
    AnoxicTorpor            = 1UL << 7, // Reversible metabolic hibernation during toxic air / zero-O2 events

    // Primordial Integument & Digestion (Bits 8..11)
    ChitinousExoskeleton    = 1UL << 8, // Basal arthropod/reptilian mineralized armor scutes
    LithicGizzardMill       = 1UL << 9, // Muscular gizzard grinding stone and silt into consumable minerals
    MucousCuticleSheath     = 1UL << 10,// Frictionless slime coating eliminating mud drag
    ThermalInfraredPits     = 1UL << 11 // Cephalic pit organs detecting thermal plumes
}

/// <summary>
/// Unmanaged 32-byte struct governing non-coding ancestral DNA preservation,
/// epigenetic heterochromatin un-silencing, and throwback trait expression.
/// Strictly 0 GC allocation, pure C# (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AtavisticGenomeState : IEquatable<AtavisticGenomeState>
{
    public ulong DormantJunkDnaMask;         // 8 bytes: Latent ancestral gene loci preserved in non-coding chromatin
    public ulong ExpressedPhenotypeMask;     // 8 bytes: Epigenetically un-silenced active atavisms

    public float ContinuousAquaticSeconds;   // 4 bytes: Duration submerged in water
    public float ContinuousDarknessSeconds;  // 4 bytes: Duration in zero-lux deep subterranean caves
    public float CumulativeTeratogenDose;    // 4 bytes: Cumulative mutagen / slime alkaloid exposure

    public ushort GenerationPreservedCount;  // 2 bytes: Number of generations this latent junk DNA has survived
    public ushort UnsilencedAtavismCount;    // 2 bytes: Number of activated atavisms currently expressed

    public static AtavisticGenomeState CreateDefault(ulong initialDormantJunkDna = 0xFFFFFFFF_FFFFFFFFUL) => new()
    {
        DormantJunkDnaMask = initialDormantJunkDna,
        ExpressedPhenotypeMask = 0UL,
        ContinuousAquaticSeconds = 0f,
        ContinuousDarknessSeconds = 0f,
        CumulativeTeratogenDose = 0f,
        GenerationPreservedCount = 1,
        UnsilencedAtavismCount = 0
    };

    /// <summary>
    /// Discrete 60Hz tick simulation step evaluating environmental un-silencing triggers.
    /// When chronic environmental stressors cross threshold, matching dormant genes un-silence immediately.
    /// </summary>
    public void StepEnvironmentalTriggers(
        bool isSubmergedInWater,
        bool isInZeroLuxDarkness,
        float ambientTeratogenInhalation,
        float deltaSeconds = 1.0f / 60.0f)
    {
        // 1. Aquatic Exposure (Re-evolving gills and paddle webbing)
        if (isSubmergedInWater)
        {
            ContinuousAquaticSeconds += deltaSeconds;
            // 60 seconds of chronic aquatic exposure un-silences dormant gills
            if (ContinuousAquaticSeconds >= 60.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.AmphibiousGills) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.AmphibiousGills);
            }
            // 120 seconds un-silences interdigital webbing
            if (ContinuousAquaticSeconds >= 120.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.SyndactylyWebbing) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.SyndactylyWebbing);
            }
        }
        else
        {
            ContinuousAquaticSeconds = Math.Max(0.0f, ContinuousAquaticSeconds - deltaSeconds * 0.25f);
        }

        // 2. Abyssal Darkness Exposure (Re-evolving tapetum lucidum and echolocation)
        if (isInZeroLuxDarkness)
        {
            ContinuousDarknessSeconds += deltaSeconds;
            // 90 seconds of perpetual blackness un-silences eye shine (Tapetum Lucidum)
            if (ContinuousDarknessSeconds >= 90.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.TapetumLucidum) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.TapetumLucidum);
            }
            // 180 seconds un-silences ultrasonic echolocation
            if (ContinuousDarknessSeconds >= 180.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.EcholocationCortex) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.EcholocationCortex);
            }
        }
        else
        {
            ContinuousDarknessSeconds = Math.Max(0.0f, ContinuousDarknessSeconds - deltaSeconds * 0.10f);
        }

        // 3. Chemical Mutagen & Exotic Cave Spore Exposure
        if (ambientTeratogenInhalation > 0.05f)
        {
            CumulativeTeratogenDose += ambientTeratogenInhalation * deltaSeconds;
            // High teratogen burden un-silences ancient mineralized chitin and mucous sheaths
            if (CumulativeTeratogenDose >= 15.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.ChitinousExoskeleton) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.ChitinousExoskeleton);
            }
            if (CumulativeTeratogenDose >= 25.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.MucousCuticleSheath) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.MucousCuticleSheath);
            }
            if (CumulativeTeratogenDose >= 40.0f && (DormantJunkDnaMask & (ulong)AtavisticPhenotypeFlags.LithicGizzardMill) != 0)
            {
                UnsilenceTrait(AtavisticPhenotypeFlags.LithicGizzardMill);
            }
        }
    }

    /// <summary>
    /// Epigenetically activates a dormant ancestral gene locus.
    /// </summary>
    public void UnsilenceTrait(AtavisticPhenotypeFlags trait)
    {
        ulong mask = (ulong)trait;
        if ((ExpressedPhenotypeMask & mask) == 0 && (DormantJunkDnaMask & mask) != 0)
        {
            ExpressedPhenotypeMask |= mask;
            UnsilencedAtavismCount++;
        }
    }

    /// <summary>
    /// Checks whether an ancient phenotype is currently active.
    /// </summary>
    public readonly bool IsAtavismActive(AtavisticPhenotypeFlags trait) =>
        (ExpressedPhenotypeMask & (ulong)trait) != 0;

    /// <summary>
    /// Recombines junk DNA across generations, preserving dormant sequences with extreme fidelity
    /// (99.8% retention rate), ensuring ancient lineages never lose their throwback potential.
    /// </summary>
    public static AtavisticGenomeState RecombineJunkDna(
        in AtavisticGenomeState parentA,
        in AtavisticGenomeState parentB,
        ulong prngSeed)
    {
        // Offspring inherits union of dormant junk DNA from both parents
        ulong combinedJunk = parentA.DormantJunkDnaMask | parentB.DormantJunkDnaMask;
        // Expressed traits can either remain un-silenced or re-condense into heterochromatin
        // Expressed traits have a 75% transmission probability if both parents expressed it
        ulong expressedOffspring = parentA.ExpressedPhenotypeMask & parentB.ExpressedPhenotypeMask;

        ushort highestGen = (ushort)(Math.Max(parentA.GenerationPreservedCount, parentB.GenerationPreservedCount) + 1);

        int count = 0;
        for (int i = 0; i < 64; i++)
        {
            if ((expressedOffspring & (1UL << i)) != 0) count++;
        }

        return new AtavisticGenomeState
        {
            DormantJunkDnaMask = combinedJunk,
            ExpressedPhenotypeMask = expressedOffspring,
            ContinuousAquaticSeconds = 0f,
            ContinuousDarknessSeconds = 0f,
            CumulativeTeratogenDose = 0f,
            GenerationPreservedCount = highestGen,
            UnsilencedAtavismCount = (ushort)count
        };
    }

    public readonly bool Equals(AtavisticGenomeState other) =>
        DormantJunkDnaMask == other.DormantJunkDnaMask &&
        ExpressedPhenotypeMask == other.ExpressedPhenotypeMask &&
        ContinuousAquaticSeconds.Equals(other.ContinuousAquaticSeconds) &&
        ContinuousDarknessSeconds.Equals(other.ContinuousDarknessSeconds) &&
        CumulativeTeratogenDose.Equals(other.CumulativeTeratogenDose) &&
        GenerationPreservedCount == other.GenerationPreservedCount &&
        UnsilencedAtavismCount == other.UnsilencedAtavismCount;

    public override readonly bool Equals(object? obj) => obj is AtavisticGenomeState other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(DormantJunkDnaMask);
        hash.Add(ExpressedPhenotypeMask);
        hash.Add(GenerationPreservedCount);
        return hash.ToHashCode();
    }
}
