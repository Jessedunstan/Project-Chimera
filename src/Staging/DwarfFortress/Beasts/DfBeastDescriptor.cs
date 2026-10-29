using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Beasts;

public enum DfBeastMaterialClass : byte
{
    OrganicFlesh = 0,
    SolidMineral = 1,
    SolidMetal = 2,
    EphemeralFlame = 3,
    EphemeralSteam = 4,
    EphemeralGrime = 5,
    CrystallineGem = 6
}

public enum DfBeastMorphology : byte
{
    Quadruped = 0,
    Serpent = 1,
    Blob = 2,
    Arthropod = 3,
    Avian = 4,
    Humanoid = 5
}

[Flags]
public enum DfBeastAttackVector : byte
{
    None = 0,
    RotSporeDust = 1 << 0,
    DeadlyWeb = 1 << 1,
    FireBreath = 1 << 2,
    PoisonSting = 1 << 3,
    ParalyzingBreath = 1 << 4,
    FrostBreath = 1 << 5
}

/// <summary>
/// Unmanaged descriptor representing a procedurally generated Titan or Forgotten Beast.
/// Fully blittable with zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfBeastDescriptor : IEquatable<DfBeastDescriptor>
{
    public uint BeastId { get; }
    public DfBeastMaterialClass MaterialClass { get; }
    public DfBeastMorphology Morphology { get; }
    public DfBeastAttackVector AttackVector { get; }
    public byte Flags { get; } // 0x1 = CanFly, 0x2 = Aquatic, 0x4 = MagmaImmune

    // Physical Dimensions & Kinematics
    public float MassKg { get; }
    public float VolumeM3 { get; }
    public float TemperatureUrist { get; }
    public float NaturalArmorShearFractureKPa { get; }
    public float NaturalSharpnessRatio { get; }
    public float StrikerContactAreaMm2 { get; }
    public ushort InjectedSyndromeId { get; }
    public bool IsImmuneToPainAndSyndromes { get; }

    public bool CanFly => (Flags & 0x1) != 0;
    public bool IsAquatic => (Flags & 0x2) != 0;
    public bool IsMagmaImmune => (Flags & 0x4) != 0;

    public DfBeastDescriptor(
        uint beastId,
        DfBeastMaterialClass materialClass,
        DfBeastMorphology morphology,
        DfBeastAttackVector attackVector,
        byte flags,
        float massKg,
        float volumeM3,
        float temperatureUrist,
        float naturalArmorShearFractureKPa,
        float naturalSharpnessRatio,
        float strikerContactAreaMm2,
        ushort injectedSyndromeId,
        bool isImmuneToPainAndSyndromes)
    {
        BeastId = beastId;
        MaterialClass = materialClass;
        Morphology = morphology;
        AttackVector = attackVector;
        Flags = flags;
        MassKg = massKg;
        VolumeM3 = volumeM3;
        TemperatureUrist = temperatureUrist;
        NaturalArmorShearFractureKPa = naturalArmorShearFractureKPa;
        NaturalSharpnessRatio = naturalSharpnessRatio;
        StrikerContactAreaMm2 = strikerContactAreaMm2;
        InjectedSyndromeId = injectedSyndromeId;
        IsImmuneToPainAndSyndromes = isImmuneToPainAndSyndromes;
    }

    /// <summary>
    /// Calculates blunt transferred momentum (impulse) upon impact: J = m * v (N*s).
    /// </summary>
    public float CalculateKineticStrikeImpulse(float strikingVelocityMps)
    {
        return MassKg * MathF.Max(0.0f, strikingVelocityMps);
    }

    /// <summary>
    /// Calculates contact shear stress in kPa: tau = (m * v * sharpness) / (Area_m2 * dt).
    /// </summary>
    public float CalculateContactShearStressKPa(float strikingVelocityMps, float contactDurationSeconds = 0.001f)
    {
        float areaM2 = MathF.Max(1e-6f, StrikerContactAreaMm2 * 1e-6f);
        float dt = MathF.Max(1e-5f, contactDurationSeconds);
        float impulse = CalculateKineticStrikeImpulse(strikingVelocityMps);
        float forceN = impulse / dt;
        float effectiveForce = forceN * MathF.Max(0.1f, NaturalSharpnessRatio);
        return (effectiveForce / areaM2) * 0.001f; // Pa to kPa
    }

    public bool Equals(DfBeastDescriptor other) => BeastId == other.BeastId;
    public override bool Equals(object? obj) => obj is DfBeastDescriptor other && Equals(other);
    public override int GetHashCode() => (int)BeastId;
}
