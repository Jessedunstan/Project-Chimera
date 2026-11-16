using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 52-byte struct representing the heritable genome of a Dwarf.
/// Governs biological homeostatic boundaries, social mimicry, and evolutionary mutability.
/// Strictly 0 GC allocation, pure C# (Law I & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarfGenome : IEquatable<DwarfGenome>
{
    // Evolutionary & Biological Bounds (16 bytes = 4 floats)
    public float PainSensitivity;        // Scales nociceptive response (0.1 to 3.0)
    public float MetabolicRate;          // Caloric drain per micro-tick (0.5 to 2.5)
    public float CaloricEfficiency;      // Work output per calorie (0.5 to 2.0)
    public float ThermalToleranceWidth;  // Temperature resistance span in Kelvin (e.g. 30K to 90K)

    // Social & Behavioral Invariants (20 bytes = 5 floats)
    public float SocialMimicryDrive;     // Tendency to copy peer norms (0.0 to 1.0)
    public float ConformityWeight;       // Sensitivity to peer disapproval / ostracization (0.0 to 1.0)
    public float TeachingWillingness;    // Drive to share skills with offspring (0.0 to 1.0)
    public float TeachingJoyBonus;       // Neurochemical reward from teaching (0.0 to 1.0)
    public float TeachingCooldownTicks;  // Interval between teaching sessions in discrete 60Hz ticks

    // Evolutionary Mutability & Lineage (16 bytes = 1 float (4B) + 1 uint (4B) + 1 ulong (8B))
    public float MutationRate;           // Variance applied during meiosis (e.g. 0.01 to 0.15)
    public uint GenerationIndex;         // Lineage depth (0 = primordial ancestor)
    public ulong LineageHash;            // Immutable ancestry fingerprint hash

    /// <summary>
    /// Constructs a primordial default genome with balanced parameters.
    /// </summary>
    public static DwarfGenome CreateDefault(ulong lineageSeed = 1337UL)
    {
        return new DwarfGenome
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
            GenerationIndex = 0,
            LineageHash = lineageSeed
        };
    }

    /// <summary>
    /// Executes obligate sexual recombination (meiosis) between two parent genomes.
    /// Clamping and deterministic Gaussian-like mutation applied via a deterministic pseudo-random seed.
    /// </summary>
    public static DwarfGenome Recombine(in DwarfGenome parentA, in DwarfGenome parentB, ulong stepSeed)
    {
        uint childGen = Math.Max(parentA.GenerationIndex, parentB.GenerationIndex) + 1;
        float avgMut = Math.Clamp((parentA.MutationRate + parentB.MutationRate) * 0.5f, 0.005f, 0.30f);

        // Deterministic linear-congruential pseudo-random generator
        ulong state = stepSeed ^ parentA.LineageHash ^ (parentB.LineageHash << 13);
        
        float NextFloat()
        {
            state = state * 6364136223846793005UL + 1442695040888963407UL;
            return (float)((state >> 40) & 0xFFFFFF) / 16777215.0f;
        }

        float Mutate(float val, float min, float max)
        {
            float delta = (NextFloat() * 2.0f - 1.0f) * avgMut * (max - min);
            return Math.Clamp(val + delta, min, max);
        }

        float Blend(float a, float b, float min, float max)
        {
            float alpha = NextFloat();
            float blended = a * alpha + b * (1.0f - alpha);
            return Mutate(blended, min, max);
        }

        ulong childHash = (parentA.LineageHash * 31UL) ^ (parentB.LineageHash * 101UL) ^ (ulong)childGen ^ state;

        return new DwarfGenome
        {
            PainSensitivity = Blend(parentA.PainSensitivity, parentB.PainSensitivity, 0.1f, 3.0f),
            MetabolicRate = Blend(parentA.MetabolicRate, parentB.MetabolicRate, 0.5f, 2.5f),
            CaloricEfficiency = Blend(parentA.CaloricEfficiency, parentB.CaloricEfficiency, 0.5f, 2.0f),
            ThermalToleranceWidth = Blend(parentA.ThermalToleranceWidth, parentB.ThermalToleranceWidth, 20.0f, 120.0f),
            SocialMimicryDrive = Blend(parentA.SocialMimicryDrive, parentB.SocialMimicryDrive, 0.0f, 1.0f),
            ConformityWeight = Blend(parentA.ConformityWeight, parentB.ConformityWeight, 0.0f, 1.0f),
            TeachingWillingness = Blend(parentA.TeachingWillingness, parentB.TeachingWillingness, 0.0f, 1.0f),
            TeachingJoyBonus = Blend(parentA.TeachingJoyBonus, parentB.TeachingJoyBonus, 0.0f, 1.0f),
            TeachingCooldownTicks = Blend(parentA.TeachingCooldownTicks, parentB.TeachingCooldownTicks, 600f, 18000f),
            MutationRate = Blend(parentA.MutationRate, parentB.MutationRate, 0.01f, 0.20f),
            GenerationIndex = childGen,
            LineageHash = childHash
        };
    }

    public bool Equals(DwarfGenome other)
    {
        return LineageHash == other.LineageHash &&
               GenerationIndex == other.GenerationIndex &&
               PainSensitivity.Equals(other.PainSensitivity) &&
               MetabolicRate.Equals(other.MetabolicRate) &&
               CaloricEfficiency.Equals(other.CaloricEfficiency);
    }

    public override bool Equals(object? obj) => obj is DwarfGenome other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(LineageHash, GenerationIndex, PainSensitivity, MetabolicRate);
}
