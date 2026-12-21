using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Anatomy;

public enum HumanoidRace : byte
{
    Human = 0,
    Elf = 1,
    Dwarf = 2,
    Goblin = 3,
    Giant = 4
}

public enum BiologicalSex : byte
{
    Male = 0,
    Female = 1
}

/// <summary>
/// Unmanaged, zero-allocation facial and body morph weights projected from Core genetics
/// to Godot Humanizer / MPFB2 .glb blend shapes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HumanoidMorphWeights
{
    public readonly HumanoidRace Race;
    public readonly BiologicalSex Sex;
    public readonly float BrowRidge;
    public readonly float NoseBridge;
    public readonly float JawWidth;
    public readonly float Cheekbones;
    public readonly float EarPoint;
    public readonly float Stature;
    public readonly float Muscularity;
    public readonly float Age;
    public readonly float HeightMeters;
    public readonly float ShoulderScale;
    public readonly float HipScale;

    public HumanoidMorphWeights(
        HumanoidRace race,
        BiologicalSex sex,
        float browRidge,
        float noseBridge,
        float jawWidth,
        float cheekbones,
        float earPoint,
        float stature,
        float muscularity,
        float age,
        float heightMeters,
        float shoulderScale,
        float hipScale)
    {
        Race = race;
        Sex = sex;
        BrowRidge = Math.Clamp(browRidge, -1f, 1f);
        NoseBridge = Math.Clamp(noseBridge, -1f, 1f);
        JawWidth = Math.Clamp(jawWidth, -1f, 1f);
        Cheekbones = Math.Clamp(cheekbones, -1f, 1f);
        EarPoint = Math.Clamp(earPoint, -1f, 1f);
        Stature = Math.Clamp(stature, -1f, 1f);
        Muscularity = Math.Clamp(muscularity, -1f, 1f);
        Age = Math.Clamp(age, 0f, 1f);
        HeightMeters = Math.Clamp(heightMeters, 0.9f, 3.6f);
        ShoulderScale = Math.Clamp(shoulderScale, 0.7f, 1.5f);
        HipScale = Math.Clamp(hipScale, 0.7f, 1.5f);
    }
}

/// <summary>
/// Pure C# deterministic appearance projector (Tenet I & II: zero Godot refs, zero System.Random).
/// </summary>
public static class HumanoidAppearanceProjector
{
    public static HumanoidMorphWeights ProjectFromSeed(
        ulong worldSeed,
        ulong genomeSeed,
        HumanoidRace race,
        BiologicalSex sex)
    {
        float r0 = HashUnit(worldSeed, genomeSeed, 1);
        float r1 = HashUnit(worldSeed, genomeSeed, 2);
        float r2 = HashUnit(worldSeed, genomeSeed, 3);
        float r3 = HashUnit(worldSeed, genomeSeed, 4);
        float r4 = HashUnit(worldSeed, genomeSeed, 5);
        float r5 = HashUnit(worldSeed, genomeSeed, 6);
        float r6 = HashUnit(worldSeed, genomeSeed, 7);

        float sexDimorph = sex == BiologicalSex.Male ? 0.18f : -0.18f;

        return race switch
        {
            HumanoidRace.Elf => new HumanoidMorphWeights(
                race, sex,
                browRidge: -0.20f + r0 * 0.30f + sexDimorph * 0.4f,
                noseBridge: 0.25f + r1 * 0.40f,
                jawWidth: -0.25f + r2 * 0.30f + sexDimorph * 0.5f,
                cheekbones: 0.45f + r3 * 0.40f,
                earPoint: 0.75f + r4 * 0.25f,
                stature: 0.30f + r5 * 0.35f,
                muscularity: -0.10f + r6 * 0.40f + sexDimorph * 0.5f,
                age: Math.Abs(r0) * 0.35f,
                heightMeters: 1.90f + r5 * 0.18f,
                shoulderScale: sex == BiologicalSex.Male ? 1.02f : 0.92f,
                hipScale: sex == BiologicalSex.Female ? 1.05f : 0.94f),

            HumanoidRace.Dwarf => new HumanoidMorphWeights(
                race, sex,
                browRidge: 0.40f + r0 * 0.40f + sexDimorph * 0.5f,
                noseBridge: 0.30f + r1 * 0.40f,
                jawWidth: 0.55f + r2 * 0.35f + sexDimorph * 0.4f,
                cheekbones: 0.20f + r3 * 0.30f,
                earPoint: -0.10f + r4 * 0.15f,
                stature: -0.55f + r5 * 0.20f,
                muscularity: 0.50f + r6 * 0.40f + sexDimorph * 0.3f,
                age: 0.20f + Math.Abs(r1) * 0.50f,
                heightMeters: 1.32f + r5 * 0.12f,
                shoulderScale: sex == BiologicalSex.Male ? 1.28f : 1.14f,
                hipScale: sex == BiologicalSex.Female ? 1.18f : 1.08f),

            HumanoidRace.Goblin => new HumanoidMorphWeights(
                race, sex,
                browRidge: 0.60f + r0 * 0.35f,
                noseBridge: -0.40f + r1 * 0.40f,
                jawWidth: 0.15f + r2 * 0.40f,
                cheekbones: 0.50f + r3 * 0.40f,
                earPoint: 0.85f + r4 * 0.15f,
                stature: -0.70f + r5 * 0.20f,
                muscularity: -0.20f + r6 * 0.45f,
                age: Math.Abs(r2) * 0.65f,
                heightMeters: 1.12f + r5 * 0.14f,
                shoulderScale: 0.94f,
                hipScale: 0.92f),

            HumanoidRace.Giant => new HumanoidMorphWeights(
                race, sex,
                browRidge: 0.55f + r0 * 0.35f,
                noseBridge: 0.40f + r1 * 0.35f,
                jawWidth: 0.65f + r2 * 0.30f,
                cheekbones: 0.30f + r3 * 0.30f,
                earPoint: 0.0f + r4 * 0.15f,
                stature: 0.95f,
                muscularity: 0.75f + r6 * 0.25f,
                age: 0.25f + Math.Abs(r3) * 0.5f,
                heightMeters: 3.05f + r5 * 0.35f,
                shoulderScale: 1.38f,
                hipScale: 1.22f),

            _ => new HumanoidMorphWeights(
                race, sex,
                browRidge: r0 * 0.45f + sexDimorph,
                noseBridge: r1 * 0.50f,
                jawWidth: r2 * 0.45f + sexDimorph,
                cheekbones: r3 * 0.45f,
                earPoint: r4 * 0.10f,
                stature: r5 * 0.30f,
                muscularity: r6 * 0.45f + sexDimorph,
                age: Math.Abs(r0) * 0.55f,
                heightMeters: (sex == BiologicalSex.Male ? 1.78f : 1.66f) + r5 * 0.12f,
                shoulderScale: sex == BiologicalSex.Male ? 1.08f : 0.94f,
                hipScale: sex == BiologicalSex.Female ? 1.08f : 0.95f)
        };
    }

    public static HumanoidRace ParseRace(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "elf" => HumanoidRace.Elf,
        "dwarf" => HumanoidRace.Dwarf,
        "goblin" => HumanoidRace.Goblin,
        "giant" => HumanoidRace.Giant,
        _ => HumanoidRace.Human
    };

    public static BiologicalSex ParseSex(string? sex) =>
        string.Equals(sex?.Trim(), "female", StringComparison.OrdinalIgnoreCase)
            ? BiologicalSex.Female
            : BiologicalSex.Male;

    private static float HashUnit(ulong seed, ulong genome, ulong channel)
    {
        ulong z = seed ^ (genome * 0x9E3779B97F4A7C15UL) ^ (channel * 0xBF58476D1CE4E5B9UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return ((z & 0xFFFFFFUL) / (float)0x7FFFFFUL) - 1.0f; // [-1, +1]
    }
}
