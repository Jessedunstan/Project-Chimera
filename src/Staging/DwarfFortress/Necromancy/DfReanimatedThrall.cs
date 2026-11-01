using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Staging.DwarfFortress.Anatomy;

namespace Chimera.Staging.DwarfFortress.Necromancy;

public enum DfThrallKind : byte
{
    FullCorpse = 0,
    SeveredLimb = 1,
    SeveredHead = 2,
    SeveredHandOrFoot = 3,
    TorsoHusk = 4,
    SkeletalRemains = 5
}

[Flags]
public enum DfUndeadFlags : byte
{
    None = 0,
    Active = 1 << 0,
    Destroyed = 1 << 1,
    HasBoneMatrix = 1 << 2,
    HasBiteAttack = 1 << 3,
    HasGraspAttack = 1 << 4,
    IsSkeletal = 1 << 5
}

/// <summary>
/// Unmanaged descriptor of an autonomous reanimated thrall or micro-anatomical appendage.
/// Zero heap allocations, contiguous memory layout.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfReanimatedThrall : IEquatable<DfReanimatedThrall>
{
    public uint ThrallId;
    public uint SourceCreatureId;
    public DfThrallKind Kind;
    public DfUndeadFlags Flags;

    // Kinematics & Spatial State
    public Vector3 Position;
    public Vector3 Velocity;
    public float MovementSpeedMps;

    // Physical Biomechanics
    public float MassKg;
    public float VolumeM3;
    public float StructuralIntegrity; // 0.0 (pulverized) to 1.0 (intact)
    public float BoneFractureThresholdKPa;
    public float NaturalContactAreaMm2;
    public float StrikeSharpnessRatio;
    public float BiteOrGraspTorqueNm;

    // Target Locking
    public uint TargetEntityId;
    public Vector3 TargetPosition;

    public bool IsActive => (Flags & DfUndeadFlags.Active) != 0;
    public bool IsDestroyed => (Flags & DfUndeadFlags.Destroyed) != 0;
    public bool HasBoneMatrix => (Flags & DfUndeadFlags.HasBoneMatrix) != 0;
    public bool HasBiteAttack => (Flags & DfUndeadFlags.HasBiteAttack) != 0;
    public bool HasGraspAttack => (Flags & DfUndeadFlags.HasGraspAttack) != 0;

    public DfReanimatedThrall(
        uint thrallId,
        uint sourceCreatureId,
        DfThrallKind kind,
        DfUndeadFlags flags,
        Vector3 position,
        float massKg,
        float volumeM3,
        float speedMps,
        float boneFractureKPa,
        float contactAreaMm2,
        float sharpnessRatio,
        float torqueNm)
    {
        ThrallId = thrallId;
        SourceCreatureId = sourceCreatureId;
        Kind = kind;
        Flags = flags | DfUndeadFlags.Active;
        Position = position;
        Velocity = Vector3.Zero;
        MovementSpeedMps = speedMps;
        MassKg = MathF.Max(0.05f, massKg);
        VolumeM3 = MathF.Max(0.0001f, volumeM3);
        StructuralIntegrity = 1.0f;
        BoneFractureThresholdKPa = boneFractureKPa;
        NaturalContactAreaMm2 = contactAreaMm2;
        StrikeSharpnessRatio = sharpnessRatio;
        BiteOrGraspTorqueNm = torqueNm;
        TargetEntityId = 0;
        TargetPosition = position;
    }

    /// <summary>
    /// Applies physical damage from an impact. Undead ignore pain, blood loss, and organ puncture;
    /// they are destroyed strictly when compressive/shear stress fractures structural bone/matrix.
    /// </summary>
    public bool ApplyKineticStrike(float appliedStressKPa, float transferredJoules)
    {
        if (IsDestroyed) return false;

        // Pulverizing check: if strike stress exceeds bone fracture threshold
        if (appliedStressKPa >= BoneFractureThresholdKPa)
        {
            float damage = (appliedStressKPa / MathF.Max(1.0f, BoneFractureThresholdKPa)) * 0.5f;
            damage += (transferredJoules / MathF.Max(1.0f, MassKg * 50.0f)) * 0.5f;
            StructuralIntegrity = MathF.Max(0.0f, StructuralIntegrity - damage);

            if (StructuralIntegrity <= 0.0f)
            {
                Flags |= DfUndeadFlags.Destroyed;
                Flags &= ~DfUndeadFlags.Active;
                return true; // Obliterated / Pulverized
            }
        }

        return false;
    }

    public bool Equals(DfReanimatedThrall other) => ThrallId == other.ThrallId;
    public override bool Equals(object? obj) => obj is DfReanimatedThrall other && Equals(other);
    public override int GetHashCode() => (int)ThrallId;
}
