using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Races;

/// <summary>
/// Heritable genome of one elf. Each gene is a relative deviation from the matching <c>Elven*</c> slider value
/// (0 = exactly the slider value, +0.05 = five percent above it). The genome holds no absolute trait numbers,
/// so every expressed trait still derives from the slider bank (Law V).
/// Unmanaged, zero heap allocations, fully deterministic (SplitMix64).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElvenGenome : IEquatable<ElvenGenome>
{
    public float StatureGene;
    public float BuildGene;
    public float LegGene;
    public float GripGene;
    public float LongevityGene;
    public float CanopyGene;
    public float SkyGene;
    public float VigilanceGene;
    public float GriefGene;
    public float SongGene;

    /// <summary>Ancestry fingerprint. Also the seed of all per-individual noise.</summary>
    public ulong LineageHash;

    /// <summary>0 for founders, parent generation + 1 for children.</summary>
    public uint Generation;

    private const ulong SplitMixGamma = 0x9E3779B97F4A7C15UL;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong NextPrng(ref ulong state)
    {
        state += SplitMixGamma;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Stateless SplitMix64 finalizer for hashing a seed with an index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Mix(ulong seed, ulong index)
    {
        ulong state = seed ^ (index * 0xD6E8FEB86659FD93UL);
        return NextPrng(ref state);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float NextFloat01(ref ulong state) => (NextPrng(ref state) >> 40) * (1.0f / 16777216.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float NextGaussian(ref ulong state, float stdDev)
    {
        // Box-Muller transform.
        float u1 = MathF.Max(float.Epsilon, NextFloat01(ref state));
        float u2 = NextFloat01(ref state);
        return stdDev * MathF.Sqrt(-2.0f * MathF.Log(u1)) * MathF.Cos(2.0f * MathF.PI * u2);
    }

    /// <summary>
    /// Creates a founder genome. Each gene is Gaussian noise with standard deviation
    /// <paramref name="traitVariation"/> (the <c>ElvenTraitVariation</c> slider), seeded by the lineage seed.
    /// </summary>
    public static ElvenGenome CreateFounder(ulong lineageSeed, float traitVariation)
    {
        float sigma = MathF.Max(0.0f, traitVariation);
        ulong prng = lineageSeed;
        var genome = new ElvenGenome
        {
            StatureGene = NextGaussian(ref prng, sigma),
            BuildGene = NextGaussian(ref prng, sigma),
            LegGene = NextGaussian(ref prng, sigma),
            GripGene = NextGaussian(ref prng, sigma),
            LongevityGene = NextGaussian(ref prng, sigma),
            CanopyGene = NextGaussian(ref prng, sigma),
            SkyGene = NextGaussian(ref prng, sigma),
            VigilanceGene = NextGaussian(ref prng, sigma),
            GriefGene = NextGaussian(ref prng, sigma),
            SongGene = NextGaussian(ref prng, sigma),
            Generation = 0
        };
        genome.LineageHash = NextPrng(ref prng);
        return genome;
    }

    /// <summary>
    /// Sexual recombination. Each child gene is a random blend of the parent genes plus Gaussian drift.
    /// A uniform blend keeps two thirds of the parent variance, so the drift standard deviation is
    /// <paramref name="traitVariation"/> / sqrt(3): the population variance stays at the slider value
    /// under random mating, and a changed slider moves the population over generations.
    /// </summary>
    public static ElvenGenome Recombine(in ElvenGenome parentA, in ElvenGenome parentB, ulong stepSeed, float traitVariation)
    {
        float driftSigma = MathF.Max(0.0f, traitVariation) / MathF.Sqrt(3.0f);
        ulong prng = (parentA.LineageHash * 6364136223846793005UL)
                   ^ (parentB.LineageHash * 1442695040888963407UL)
                   ^ stepSeed;

        var child = new ElvenGenome
        {
            StatureGene = Blend(parentA.StatureGene, parentB.StatureGene, ref prng, driftSigma),
            BuildGene = Blend(parentA.BuildGene, parentB.BuildGene, ref prng, driftSigma),
            LegGene = Blend(parentA.LegGene, parentB.LegGene, ref prng, driftSigma),
            GripGene = Blend(parentA.GripGene, parentB.GripGene, ref prng, driftSigma),
            LongevityGene = Blend(parentA.LongevityGene, parentB.LongevityGene, ref prng, driftSigma),
            CanopyGene = Blend(parentA.CanopyGene, parentB.CanopyGene, ref prng, driftSigma),
            SkyGene = Blend(parentA.SkyGene, parentB.SkyGene, ref prng, driftSigma),
            VigilanceGene = Blend(parentA.VigilanceGene, parentB.VigilanceGene, ref prng, driftSigma),
            GriefGene = Blend(parentA.GriefGene, parentB.GriefGene, ref prng, driftSigma),
            SongGene = Blend(parentA.SongGene, parentB.SongGene, ref prng, driftSigma),
            Generation = Math.Max(parentA.Generation, parentB.Generation) + 1
        };
        child.LineageHash = NextPrng(ref prng);
        return child;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Blend(float a, float b, ref ulong prng, float driftSigma)
    {
        float alpha = NextFloat01(ref prng);
        return (alpha * a) + ((1.0f - alpha) * b) + NextGaussian(ref prng, driftSigma);
    }

    public readonly bool Equals(ElvenGenome other) =>
        LineageHash == other.LineageHash &&
        Generation == other.Generation &&
        StatureGene.Equals(other.StatureGene) &&
        BuildGene.Equals(other.BuildGene) &&
        LegGene.Equals(other.LegGene) &&
        GripGene.Equals(other.GripGene) &&
        LongevityGene.Equals(other.LongevityGene) &&
        CanopyGene.Equals(other.CanopyGene) &&
        SkyGene.Equals(other.SkyGene) &&
        VigilanceGene.Equals(other.VigilanceGene) &&
        GriefGene.Equals(other.GriefGene) &&
        SongGene.Equals(other.SongGene);

    public override readonly bool Equals(object? obj) => obj is ElvenGenome other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(LineageHash, Generation, StatureGene, BuildGene, LegGene, GripGene);
}
