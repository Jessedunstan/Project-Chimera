using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.History;

public enum DfThrallKind : byte
{
    FullCorpse = 0,
    SeveredLimb = 1,
    SeveredHead = 2,
    SeveredHandOrFoot = 3,
    SkeletalRemains = 4
}

[Flags]
public enum DfUndeadFlags : byte
{
    None = 0,
    Active = 1 << 0,
    Destroyed = 1 << 1,
    HasBoneMatrix = 1 << 2,
    HasBiteAttack = 1 << 3,
    HasGraspAttack = 1 << 4
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfReanimatedThrall
{
    public uint ThrallId;
    public uint SourceCreatureId;
    public DfThrallKind Kind;
    public DfUndeadFlags Flags;
    public Vector3 Position;
    public Vector3 Velocity;
    public float HeadingRadians;
    public float MovementSpeedMps;
    public float MassKg;
    public float VolumeM3;
    public float StructuralIntegrity; // 0..1
    public float BoneFractureThresholdKPa;
    public float NaturalContactAreaMm2;
    public float StrikeSharpnessRatio;
    public float AttackCooldownSeconds;

    public readonly bool IsActive => (Flags & DfUndeadFlags.Active) != 0;
    public readonly bool IsDestroyed => (Flags & DfUndeadFlags.Destroyed) != 0;
    public readonly bool HasBiteAttack => (Flags & DfUndeadFlags.HasBiteAttack) != 0;
}

/// <summary>
/// Pure-C# 60Hz necromancy & reanimation engine graduated into Chimera.Core.
/// Uses MaterialRegistry.GetProperties(MaterialId.Bone), VoxelWorld collision/gravity,
/// and bridges directly onto PawnHealthSet. 0-byte steady-state GC allocation.
/// </summary>
public static class DfNecromancyCoreEngine
{
    public const float MinReanimationVolumeM3 = 0.0004f;
    public const float HumanBoneFractureKPa = 130000.0f;

    public static bool CanReanimateLimb(in DfBodyPartAnatomy bodyPart, float volumeM3)
    {
        if (volumeM3 < MinReanimationVolumeM3) return false;
        bool hasBoneLayer = bodyPart.Layer0.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer1.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer2.TissueType == DfTissueType.Bone ||
                            bodyPart.Layer3.TissueType == DfTissueType.Bone;
        return bodyPart.HasBone && hasBoneLayer;
    }

    public static DfReanimatedThrall ReanimateLimb(
        uint thrallId,
        uint sourcePawnId,
        in DfBodyPartAnatomy bodyPart,
        Vector3 position,
        float massKg = 2.5f,
        float volumeM3 = 0.002f,
        float speedMultiplier = 1.0f) =>
        ReanimateLimb(thrallId, sourcePawnId, in bodyPart, position, massKg, volumeM3, speedMultiplier, durabilityMultiplier: 1.0f);

    public static DfReanimatedThrall ReanimateLimb(
        uint thrallId,
        uint sourcePawnId,
        in DfBodyPartAnatomy bodyPart,
        Vector3 position,
        float massKg,
        float volumeM3,
        float speedMultiplier,
        float durabilityMultiplier)
    {
        DfThrallKind kind = bodyPart.PartId == 1 ? DfThrallKind.SeveredHead
            : (bodyPart.PartId >= 4 ? DfThrallKind.SeveredHandOrFoot : DfThrallKind.SkeletalRemains);

        DfUndeadFlags flags = DfUndeadFlags.Active | DfUndeadFlags.HasBoneMatrix |
            (kind == DfThrallKind.SeveredHead ? DfUndeadFlags.HasBiteAttack : DfUndeadFlags.HasGraspAttack);

        float baseSpeed = kind switch
        {
            DfThrallKind.SeveredHandOrFoot => 2.1f,
            DfThrallKind.SeveredHead => 0.85f,
            _ => 1.6f
        };

        var boneProps = MaterialRegistry.GetProperties(MaterialId.Bone);
        float durMult = Math.Clamp(durabilityMultiplier, 0.5f, 5.0f);
        return new DfReanimatedThrall
        {
            ThrallId = thrallId,
            SourceCreatureId = sourcePawnId,
            Kind = kind,
            Flags = flags,
            Position = position,
            Velocity = Vector3.Zero,
            HeadingRadians = 0f,
            MovementSpeedMps = baseSpeed * Math.Clamp(speedMultiplier, 0.25f, 3.0f),
            MassKg = MathF.Max(0.25f, massKg),
            VolumeM3 = MathF.Max(0.0004f, volumeM3),
            StructuralIntegrity = 1.0f,
            BoneFractureThresholdKPa = MathF.Max(40000f, boneProps.ShearFracture * durMult),
            NaturalContactAreaMm2 = kind == DfThrallKind.SeveredHead ? 35.0f : 120.0f,
            StrikeSharpnessRatio = kind == DfThrallKind.SeveredHead ? 0.90f : 0.45f,
            AttackCooldownSeconds = 0.5f
        };
    }

    /// <summary>
    /// Simple 3D kinematic steering tick for reanimated thralls (0-byte GC allocation).
    /// </summary>
    public static void StepThrall(
        ref DfReanimatedThrall thrall,
        Vector3 targetPos,
        float dtSeconds = 1.0f / 60.0f)
    {
        if (!thrall.IsActive || thrall.IsDestroyed) return;

        Vector3 toTarget = targetPos - thrall.Position;
        float distSq = toTarget.LengthSquared();

        if (distSq > 0.04f)
        {
            Vector3 dir = Vector3.Normalize(toTarget);
            thrall.HeadingRadians = MathF.Atan2(dir.X, dir.Z);
            thrall.Velocity = dir * thrall.MovementSpeedMps;
            thrall.Position += thrall.Velocity * dtSeconds;
        }
        else
        {
            thrall.Velocity = Vector3.Zero;
        }
    }

    /// <summary>
    /// Evaluates a physical bite/grasp strike against a target <see cref="DfBodyPartAnatomy"/>
    /// using <see cref="MaterialRegistry"/> bone properties and <see cref="DfAnatomicalDamageEvaluator"/>.
    /// </summary>
    public static DfWoundOutcome ExecuteThrallStrike(
        in DfReanimatedThrall thrall,
        ref DfBodyPartAnatomy targetPart)
    {
        var boneProps = MaterialRegistry.GetProperties(MaterialId.Bone);
        float strikingVelocity = MathF.Max(6.0f, thrall.MovementSpeedMps * 4.0f);
        float areaMm2 = MathF.Min(thrall.NaturalContactAreaMm2, 25.0f);
        float sharpness = thrall.HasBiteAttack ? thrall.StrikeSharpnessRatio : 0.02f;
        var striker = new StrikerGeometry(thrall.MassKg, strikingVelocity, areaMm2, sharpness, MaterialId.Bone);

        return DfAnatomicalDamageEvaluator.EvaluateStrike(
            bodyPart: ref targetPart,
            striker: in striker,
            tissueToughnessModifier: 1.0f,
            strikerDensityKgM3: boneProps.SolidDensity);
    }

    public static CreatureSpeciesId GetSpeciesId(DfThrallKind kind) => kind switch
    {
        DfThrallKind.SeveredHead => CreatureSpeciesId.ThrallSeveredHead,
        DfThrallKind.SeveredHandOrFoot => CreatureSpeciesId.ThrallSeveredHand,
        _ => CreatureSpeciesId.ThrallSkeletalRemains
    };

    public static void StepThrallMicroTick(
        ref DfReanimatedThrall thrall,
        VoxelWorld? world,
        in Vector3 targetPos,
        ulong microTick,
        out bool meleeStrikeTriggered)
    {
        meleeStrikeTriggered = false;
        if (!thrall.IsActive || thrall.IsDestroyed) return;

        const float dt = 1.0f / 60.0f;
        if (thrall.AttackCooldownSeconds > 0f)
            thrall.AttackCooldownSeconds = MathF.Max(0f, thrall.AttackCooldownSeconds - dt);

        if (world != null)
        {
            int cx = (int)MathF.Floor(thrall.Position.X) >> 4;
            int cy = (int)MathF.Floor(thrall.Position.Y) >> 4;
            int cz = (int)MathF.Floor(thrall.Position.Z) >> 4;
            if (!world.TryGetChunk(new ChunkCoord(cx, cy, cz), out _)) return;
        }

        Vector3 toTarget = targetPos - thrall.Position;
        Vector3 horiz = new Vector3(toTarget.X, 0f, toTarget.Z);
        float distSq = horiz.LengthSquared();

        if (distSq <= 1.6f * 1.6f && MathF.Abs(toTarget.Y) <= 1.8f)
        {
            thrall.Velocity.X = 0f;
            thrall.Velocity.Z = 0f;
            if (thrall.AttackCooldownSeconds <= 0f)
            {
                thrall.AttackCooldownSeconds = 1.4f;
                meleeStrikeTriggered = true;
            }
        }
        else if (distSq <= 32.0f * 32.0f && distSq > 0.04f)
        {
            Vector3 dir = Vector3.Normalize(horiz);
            thrall.HeadingRadians = MathF.Atan2(dir.X, dir.Z);
            float nextX = thrall.Position.X + dir.X * thrall.MovementSpeedMps * dt;
            float nextZ = thrall.Position.Z + dir.Z * thrall.MovementSpeedMps * dt;
            if (world == null || !world.GetVoxel((int)MathF.Floor(nextX), (int)MathF.Floor(thrall.Position.Y + 0.3f), (int)MathF.Floor(nextZ)).IsSolid)
            {
                thrall.Position.X = nextX;
                thrall.Position.Z = nextZ;
                thrall.Velocity.X = dir.X * thrall.MovementSpeedMps;
                thrall.Velocity.Z = dir.Z * thrall.MovementSpeedMps;
            }
        }

        if (world != null)
        {
            int tx = (int)MathF.Floor(thrall.Position.X);
            int ty = (int)MathF.Floor(thrall.Position.Y);
            int tz = (int)MathF.Floor(thrall.Position.Z);
            if (!world.GetVoxel(tx, ty - 1, tz).IsSolid)
            {
                thrall.Velocity.Y = MathF.Max(-14.0f, thrall.Velocity.Y - 9.81f * dt);
                thrall.Position.Y += thrall.Velocity.Y * dt;
            }
            else
            {
                thrall.Velocity.Y = 0f;
                thrall.Position.Y = MathF.Max(thrall.Position.Y, ty);
            }
        }
    }

    public static void ExecuteThrallStrikeOnHealth(in DfReanimatedThrall thrall, ref PawnHealthSet targetHealth)
    {
        if (!thrall.IsActive || thrall.IsDestroyed) return;
        var boneProps = MaterialRegistry.GetProperties(MaterialId.Bone);
        float vel = MathF.Max(5.0f, thrall.MovementSpeedMps * 3.5f);
        float forceN = thrall.MassKg * vel * 30.0f;
        float shearKPa = (forceN * thrall.StrikeSharpnessRatio) / MathF.Max(1e-6f, thrall.NaturalContactAreaMm2 * 1e-6f) * 0.001f;
        float dmg = Math.Clamp(shearKPa / MathF.Max(1000f, boneProps.ShearFracture) * 18.0f, 3.0f, 16.0f);

        targetHealth.InflictDamage(PawnBodyPartIndex.LeftHand, dmg * 0.6f);
        targetHealth.InflictDamage(PawnBodyPartIndex.Torso, dmg * 0.4f);
        if (thrall.HasBiteAttack)
        {
            targetHealth.BloodLoss = Math.Clamp(targetHealth.BloodLoss + 0.025f, 0f, 1f);
        }
    }

    public static bool ApplyKineticStrikeToThrall(
        ref DfReanimatedThrall thrall,
        float strikeForceN,
        float contactAreaMm2,
        float sharpness,
        out float appliedShearKPa)
    {
        if (!thrall.IsActive || thrall.IsDestroyed) { appliedShearKPa = 0f; return false; }
        appliedShearKPa = (MathF.Max(100f, strikeForceN) * MathF.Max(0.25f, sharpness)) / MathF.Max(1e-6f, contactAreaMm2 * 1e-6f) * 0.001f;
        float dmg = Math.Clamp(appliedShearKPa / MathF.Max(5000f, thrall.BoneFractureThresholdKPa) * 0.65f, 0.15f, 1.0f);
        thrall.StructuralIntegrity = MathF.Max(0f, thrall.StructuralIntegrity - dmg);
        if (thrall.StructuralIntegrity <= 0.01f)
        {
            thrall.Flags = (thrall.Flags & ~DfUndeadFlags.Active) | DfUndeadFlags.Destroyed;
        }
        return true;
    }
}
