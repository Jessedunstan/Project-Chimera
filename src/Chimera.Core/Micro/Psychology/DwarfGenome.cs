using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 52-byte struct representing the heritable genome of a Dwarf.
/// Governs biological homeostatic boundaries, social mimicry, pleiotropic hypergraph coupling,
/// and deterministic environmental epigenetic biasing.
/// Strictly 52 bytes (Pack = 4), 0 GC allocation, pure C# (Law I, Law V & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarfGenome : IEquatable<DwarfGenome>
{
    public const int MaxSolitaryOffspringCap = 5;

    // Evolutionary & Biological Bounds (16 bytes = 4 floats)
    public float PainSensitivity;        // Scales nociceptive response (0.1 to 3.0)
    public float MetabolicRate;          // Caloric drain per micro-tick (0.5 to 2.5)
    public float CaloricEfficiency;      // Work output per calorie (0.5 to 2.0)
    public float ThermalToleranceWidth;  // Temperature resistance span in Kelvin (e.g. 20K to 120K)

    // Social & Behavioral Invariants (20 bytes = 5 floats)
    public float SocialMimicryDrive;     // Tendency to copy peer norms (0.0 to 1.0)
    public float ConformityWeight;       // Sensitivity to peer disapproval / ostracization (0.0 to 1.0)
    public float TeachingWillingness;    // Drive to share skills with offspring (0.0 to 1.0)
    public float TeachingJoyBonus;       // Neurochemical reward from teaching (0.0 to 1.0)
    public float TeachingCooldownTicks;  // Interval between teaching sessions in discrete 60Hz ticks

    // Evolutionary Mutability & Packed Lineage (16 bytes = 1 float (4B) + 1 uint (4B) + 1 ulong (8B) = 16B)
    public float MutationRate;           // Variance applied during meiosis (e.g. 0.01 to 0.20)
    public uint PackedLineageData;       // Bits 0..15: Generation (65k), Bits 16..19: OffspringCount (15), Bits 20..25: FemalePropensity (64), Bits 26..31: CouplingRigidity (64)
    public ulong LineageHash;            // Immutable ancestry fingerprint hash

    public uint GenerationIndex
    {
        readonly get => PackedLineageData & 0xFFFF;
        set => PackedLineageData = (PackedLineageData & ~0xFFFFu) | (value & 0xFFFFu);
    }

    public uint OffspringCount
    {
        readonly get => (PackedLineageData >> 16) & 0x0F;
        set => PackedLineageData = (PackedLineageData & ~(0x0Fu << 16)) | ((value & 0x0Fu) << 16);
    }

    public float FemaleOffspringPropensity
    {
        readonly get => ((PackedLineageData >> 20) & 0x3F) / 63.0f;
        set => PackedLineageData = (PackedLineageData & ~(0x3Fu << 20)) | ((uint)Math.Clamp((int)(value * 63.0f), 0, 63) << 20);
    }

    /// <summary>
    /// Evolvable slider governing how strongly traits are coupled in the hypergraph manifold.
    /// At 0.0, traits decouple completely and mutate independently; at 1.0, biological trade-offs are strictly locked.
    /// </summary>
    public float PleiotropicCouplingRigidity
    {
        readonly get => ((PackedLineageData >> 26) & 0x3F) / 63.0f;
        set => PackedLineageData = (PackedLineageData & ~(0x3Fu << 26)) | ((uint)Math.Clamp((int)(value * 63.0f), 0, 63) << 26);
    }

    public readonly bool CanReproduceSolitary => OffspringCount < MaxSolitaryOffspringCap;

    /// <summary>
    /// Constructs a primordial default genome with balanced parameters.
    /// </summary>
    public static DwarfGenome CreateDefault(ulong lineageSeed = 1337UL)
    {
        var genome = new DwarfGenome
        {
            PainSensitivity = 1.0f,
            MetabolicRate = 1.0f,
            CaloricEfficiency = 1.0f,
            ThermalToleranceWidth = 50.0f,

            SocialMimicryDrive = 0.75f,
            ConformityWeight = 0.65f,
            TeachingWillingness = 0.80f,
            TeachingJoyBonus = 0.50f,
            TeachingCooldownTicks = 3600f, // ~60 seconds at 60Hz

            MutationRate = 0.05f,
            PackedLineageData = 0,
            LineageHash = lineageSeed
        };
        genome.GenerationIndex = 0;
        genome.OffspringCount = 0;
        genome.FemaleOffspringPropensity = 0.50f;
        genome.PleiotropicCouplingRigidity = 0.80f;
        return genome;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong NextPrng(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextFloat01(ref ulong state)
    {
        return (NextPrng(ref state) >> 40) * (1.0f / 16777216.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextGaussian(ref ulong state, float mean, float stdDev)
    {
        float u1 = MathF.Max(1e-6f, NextFloat01(ref state));
        float u2 = NextFloat01(ref state);
        float randStdNormal = MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Cos(2.0f * MathF.PI * u2);
        return mean + stdDev * randStdNormal;
    }

    /// <summary>
    /// Executes obligate sexual recombination (meiosis) between two parent genomes.
    /// Incorporates:
    /// 1. 100% Deterministic SplitMix PRNG (zero floating RNG seed drift).
    /// 2. Pleiotropic Hypergraph Coupling: moving one slider tensions interconnected sliders in biological trade-off space.
    /// 3. Epigenetic Environmental Biasing: maternal caloric reserve, ambient temperature, and volcanic gas shift
    ///    offspring phenotypes deterministically (Trivers-Willard sex ratio & thrifty phenotype).
    /// </summary>
    public static DwarfGenome Recombine(
        in DwarfGenome parentA,
        in DwarfGenome parentB,
        ulong stepSeed,
        float maternalCaloricReserve = 1.0f,
        float ambientTemperatureKelvin = 293.15f,
        float sulfurHydrologyLevel = 0.0f)
    {
        uint childGen = Math.Max(parentA.GenerationIndex, parentB.GenerationIndex) + 1;
        float avgMut = Math.Clamp((parentA.MutationRate + parentB.MutationRate) * 0.5f, 0.005f, 0.20f);

        ulong prng = (parentA.LineageHash * 6364136223846793005UL)
                   ^ (parentB.LineageHash * 1442695040888963407UL)
                   ^ stepSeed;

        float Blend(float a, float b, float min, float max)
        {
            float alpha = NextFloat01(ref prng);
            float baseVal = (alpha * a) + ((1.0f - alpha) * b);
            float delta = NextGaussian(ref prng, 0.0f, avgMut * (max - min) * 0.25f);
            return Math.Clamp(baseVal + delta, min, max);
        }

        float pain = Blend(parentA.PainSensitivity, parentB.PainSensitivity, 0.1f, 3.0f);
        float metabolic = Blend(parentA.MetabolicRate, parentB.MetabolicRate, 0.5f, 2.5f);
        float efficiency = Blend(parentA.CaloricEfficiency, parentB.CaloricEfficiency, 0.5f, 2.0f);
        float thermal = Blend(parentA.ThermalToleranceWidth, parentB.ThermalToleranceWidth, 20.0f, 120.0f);
        float femalePropensity = Blend(parentA.FemaleOffspringPropensity, parentB.FemaleOffspringPropensity, 0.05f, 0.95f);

        float mimicry = Blend(parentA.SocialMimicryDrive, parentB.SocialMimicryDrive, 0.0f, 1.0f);
        float conformity = Blend(parentA.ConformityWeight, parentB.ConformityWeight, 0.0f, 1.0f);
        float teachingWillingness = Blend(parentA.TeachingWillingness, parentB.TeachingWillingness, 0.0f, 1.0f);
        float teachingJoy = Blend(parentA.TeachingJoyBonus, parentB.TeachingJoyBonus, 0.0f, 1.0f);
        float teachingCooldown = Blend(parentA.TeachingCooldownTicks, parentB.TeachingCooldownTicks, 600f, 18000f);
        float coupling = Blend(parentA.PleiotropicCouplingRigidity, parentB.PleiotropicCouplingRigidity, 0.0f, 1.0f);

        // Pleiotropic Hypergraph Manifold Coupling (Biological Trade-offs, scaled continuously by coupling rigidity)
        thermal += (metabolic - 1.0f) * 10.0f * coupling; // Higher metabolic heat expands cold tolerance
        metabolic -= (efficiency - 1.0f) * 0.15f * coupling; // High efficiency dampens metabolic drain requirement
        teachingJoy += (teachingWillingness - 1.0f) * 0.30f * coupling;
        teachingCooldown = Math.Clamp(teachingCooldown - (teachingWillingness - 1.0f) * 600.0f * coupling, 600.0f, 18000.0f);

        // Epigenetic Environmental Biasing (Deterministic Environment-to-Phenotype Mapping)
        // A. Thrifty Phenotype (Maternal Caloric Deprivation):
        if (maternalCaloricReserve < 0.50f)
        {
            float starvationDeficit = 0.50f - maternalCaloricReserve;
            efficiency += starvationDeficit * 0.40f;
            metabolic = MathF.Max(0.5f, metabolic - (starvationDeficit * 0.25f));
            // Trivers-Willard Hypothesis: under severe maternal starvation, maternal investment skews
            femalePropensity = Math.Clamp(femalePropensity + (starvationDeficit * 0.30f), 0.05f, 0.95f);
        }

        // B. Deep Subterranean Cold Adaptation:
        if (ambientTemperatureKelvin < 280.0f)
        {
            float chillDelta = (280.0f - ambientTemperatureKelvin) / 50.0f;
            thermal += chillDelta * 15.0f;
        }

        // C. Volcanic Sulfur Cuticle Hardening:
        if (sulfurHydrologyLevel > 0.40f)
        {
            pain = Math.Clamp(pain - (sulfurHydrologyLevel * 0.20f), 0.20f, 2.5f);
        }

        ulong childHash = NextPrng(ref prng);

        var child = new DwarfGenome
        {
            PainSensitivity = Math.Clamp(pain, 0.1f, 3.0f),
            MetabolicRate = Math.Clamp(metabolic, 0.5f, 2.5f),
            CaloricEfficiency = Math.Clamp(efficiency, 0.5f, 2.0f),
            ThermalToleranceWidth = Math.Clamp(thermal, 20.0f, 120.0f),

            SocialMimicryDrive = Math.Clamp(mimicry, 0.0f, 1.0f),
            ConformityWeight = Math.Clamp(conformity, 0.0f, 1.0f),
            TeachingWillingness = Math.Clamp(teachingWillingness, 0.0f, 1.0f),
            TeachingJoyBonus = Math.Clamp(teachingJoy, 0.0f, 1.0f),
            TeachingCooldownTicks = teachingCooldown,

            MutationRate = Math.Clamp(avgMut + NextGaussian(ref prng, 0.0f, 0.01f), 0.01f, 0.20f),
            PackedLineageData = 0,
            LineageHash = childHash
        };
        child.GenerationIndex = childGen;
        child.OffspringCount = 0;
        child.FemaleOffspringPropensity = Math.Clamp(femalePropensity, 0.05f, 0.95f);
        child.PleiotropicCouplingRigidity = Math.Clamp(coupling, 0.0f, 1.0f);
        return child;
    }

    public bool Equals(DwarfGenome other)
    {
        return LineageHash == other.LineageHash &&
               PackedLineageData == other.PackedLineageData &&
               PainSensitivity.Equals(other.PainSensitivity) &&
               MetabolicRate.Equals(other.MetabolicRate) &&
               CaloricEfficiency.Equals(other.CaloricEfficiency);
    }

    public override bool Equals(object? obj) => obj is DwarfGenome other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(LineageHash, PackedLineageData, PainSensitivity, MetabolicRate);
}
