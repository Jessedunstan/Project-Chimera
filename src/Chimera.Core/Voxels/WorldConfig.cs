using System;
using System.Security.Cryptography;
using System.Text;

namespace Chimera.Core.Voxels;

/// <summary>
/// Immutable configuration for procedural world generation, seed determinism, and streaming budgets.
/// Decoupled from presentation runtimes adhering to pure C# Model-View invariants.
/// </summary>
public readonly struct WorldConfig : IEquatable<WorldConfig>
{
    public readonly ulong Seed;
    public readonly string SeedString;
    public readonly int RenderDistanceChunks;   // Radius of active chunks around the player (e.g. 6 to 12)
    public readonly int UnloadDistanceChunks; // Radius beyond which chunks are retired (RenderDistance + 2)
    public readonly int SurfaceBandBelowChunks; // Vertical chunks below local surface kept when above ground
    public readonly int SurfaceBandAboveChunks; // Vertical chunks above local surface kept when above ground
    public readonly int SurfaceSpreadRadiusChunks; // Expanded horizontal surface-band radius when above ground
    public readonly float CavernDensity;      // Cavern void frequency multiplier [0.5 to 2.0]
    public float CavernScale => CavernDensity;
    public readonly int WaterSeaLevelY;       // World Y elevation for surface/cavern water basins
    public readonly bool EnableAtmosphere;    // Whether DF dynamic weather is simulated
    public readonly int MaxMeshUploadsPerTick;// Rate-limit for GPU mesh uploads per tick to prevent frame drops
    public readonly float AgeBond;            // Playable coming-of-age threshold (orb bonding & origin-portal quest)
    public readonly float AgeOpenWorld;       // Adulthood departure & Narrative Director activation age
    public readonly int CodexRedeemMin;       // Discovered creatures required to unlock Codex 'Redeem' (became)
    public readonly float ConspiracyDelaySec; // Post-bond delay in seconds before Conspiracy Director activates

    public WorldConfig(
        ulong seed,
        string? seedString = null,
        int renderDistanceChunks = 8,
        float cavernDensity = 1.0f,
        int waterSeaLevelY = 56,
        bool enableAtmosphere = true,
        int maxMeshUploadsPerTick = 4,
        float ageBond = 16.0f,
        float ageOpenWorld = 18.0f,
        int codexRedeemMin = 30,
        float conspiracyDelaySec = 7200.0f,
        int surfaceBandBelowChunks = 2,
        int surfaceBandAboveChunks = 3,
        int surfaceSpreadExtraChunks = 2)
    {
        Seed = seed;
        SeedString = string.IsNullOrWhiteSpace(seedString) ? seed.ToString() : seedString;
        RenderDistanceChunks = Math.Clamp(renderDistanceChunks, 3, 16);
        SurfaceBandBelowChunks = Math.Clamp(surfaceBandBelowChunks, 1, 6);
        SurfaceBandAboveChunks = Math.Clamp(surfaceBandAboveChunks, 1, 8);
        SurfaceSpreadRadiusChunks = Math.Clamp(RenderDistanceChunks + Math.Clamp(surfaceSpreadExtraChunks, 0, 6), RenderDistanceChunks, 20);
        UnloadDistanceChunks = Math.Max(RenderDistanceChunks + 2, SurfaceSpreadRadiusChunks + 2);
        CavernDensity = Math.Clamp(cavernDensity, 0.2f, 3.0f);
        WaterSeaLevelY = waterSeaLevelY;
        EnableAtmosphere = enableAtmosphere;
        MaxMeshUploadsPerTick = Math.Clamp(maxMeshUploadsPerTick, 1, 16);
        AgeBond = Math.Clamp(ageBond, 1.0f, 30.0f);
        AgeOpenWorld = Math.Clamp(MathF.Max(ageOpenWorld, AgeBond), 1.0f, 40.0f);
        CodexRedeemMin = Math.Clamp(codexRedeemMin, 1, 256);
        ConspiracyDelaySec = Math.Clamp(conspiracyDelaySec, 1.0f, 86400.0f);
    }

    /// <summary>
    /// Computes a deterministic 64-bit unsigned integer seed from an arbitrary string.
    /// Supports classic Minecraft-style alphanumeric seeds (e.g. "DwarfFortress40d", "RainWorldRefuge").
    /// </summary>
    public static ulong HashSeed(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return 1337UL;
        }

        input = input.Trim();

        if (ulong.TryParse(input, out ulong numericSeed))
        {
            return numericSeed;
        }

        string cleanHex = input.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? input[2..] : input;
        if (cleanHex.Length <= 16 && ulong.TryParse(cleanHex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ulong hexSeed))
        {
            return hexSeed;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(input);
        byte[] hash = SHA256.HashData(bytes);
        return BitConverter.ToUInt64(hash, 0);
    }

    /// <summary>
    /// Generates a randomized seed based on current high-resolution UTC timestamp and cryptographic randomness.
    /// </summary>
    public static (ulong Seed, string SeedString) GenerateRandomSeed()
    {
        byte[] randomBytes = new byte[8];
        RandomNumberGenerator.Fill(randomBytes);
        ulong seed = BitConverter.ToUInt64(randomBytes, 0);
        return (seed, seed.ToString("X16"));
    }

    /// <summary>Default development configuration.</summary>
    public static WorldConfig Default => new(1337UL, "1337", renderDistanceChunks: 8);

    public bool Equals(WorldConfig other) =>
        Seed == other.Seed &&
        RenderDistanceChunks == other.RenderDistanceChunks &&
        UnloadDistanceChunks == other.UnloadDistanceChunks &&
        MathF.Abs(CavernDensity - other.CavernDensity) < 0.001f &&
        WaterSeaLevelY == other.WaterSeaLevelY;

    public override bool Equals(object? obj) => obj is WorldConfig other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Seed, RenderDistanceChunks, WaterSeaLevelY);
    public static bool operator ==(WorldConfig left, WorldConfig right) => left.Equals(right);
    public static bool operator !=(WorldConfig left, WorldConfig right) => !left.Equals(right);
}
