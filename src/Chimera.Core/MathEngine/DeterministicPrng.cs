using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.MathEngine;

/// <summary>
/// High-performance 64-bit SplitMix64 deterministic pseudo-random number generator.
/// Fully deterministic, 0-byte GC allocations, 8-byte unmanaged struct layout.
/// Replaces non-deterministic System.Random across simulation loops (Law I & Law V).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct DeterministicPrng
{
    private ulong _state;

    public DeterministicPrng(ulong seed)
    {
        _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
    }

    public DeterministicPrng(int seed) : this((ulong)(seed >= 0 ? seed : -seed))
    {
    }

    /// <summary>Generates 64 bits of pseudo-randomness via SplitMix64.</summary>
    public ulong NextUInt64()
    {
        ulong z = (_state += 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Returns floating-point value in [0.0f, 1.0f).</summary>
    public float NextFloat01()
    {
        return (NextUInt64() >> 40) * (1.0f / 16777216.0f);
    }

    /// <summary>Returns double-precision floating-point value in [0.0, 1.0).</summary>
    public double NextDouble()
    {
        return (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
    }

    /// <summary>Returns non-negative random integer strictly less than maxValue.</summary>
    public int Next(int maxValue)
    {
        if (maxValue <= 0) return 0;
        return (int)(NextDouble() * maxValue);
    }

    /// <summary>Returns random integer within [minValue, maxValue).</summary>
    public int Next(int minValue, int maxValue)
    {
        if (maxValue <= minValue) return minValue;
        return minValue + (int)(NextDouble() * (maxValue - minValue));
    }
}
