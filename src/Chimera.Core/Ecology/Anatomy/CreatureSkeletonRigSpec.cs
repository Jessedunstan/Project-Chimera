using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Biomes;

namespace Chimera.Core.Ecology.Anatomy;

public enum RigSocketKind : byte
{
    None = 0,
    Jaw = 1,
    WeaponHand = 2,
    MountSaddle = 3,
    SensoryLure = 4,
    FinPropulsor = 5,
    BackpackCargo = 6,
    ClawPincer = 7
}

public enum CreatureKinematicsBinding : byte
{
    None = 0,
    AabbVoxelCollider = 1,
    VertebralSpineKinematicEngine = 2,
    AquaticCreatureKinematicsEngine = 3,
    SkyCreatureEcologyEngine = 4
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct BoneJointDef(
    int BoneId,
    int ParentBoneId,
    Vector3 LocalOffset,
    float LengthMeters,
    float RadiusMeters,
    float MassKg,
    DfTissueType TissueCategory,
    bool HasVitalOrgan);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct TendonConnectorDef(
    int TendonId,
    int OriginBoneId,
    int InsertionBoneId,
    float StiffnessNPerM,
    float TearStressKPa,
    float RestLengthMeters);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct RigSocketDef(
    int SocketId,
    int ParentBoneId,
    RigSocketKind Kind,
    Vector3 LocalOffset,
    float CapacityCm3);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct SeverDecapitationPointDef(
    int PointId,
    int TargetBoneId,
    bool IsDecapitation,
    bool IsFatalOnSever,
    float ShearFractureKPa,
    float ArterialBleedMlPerTick,
    float GibVolumeCm3);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct CreatureBiomeEnvelope(
    BiomeId PrimaryBiome,
    float MinDepthMeters,
    float MaxDepthMeters,
    float HydrostaticCrushToleranceMPa);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct CreatureRigScaledMetrics(
    float ScaleFactor,
    float ScaledMassKg,
    float KleiberMetabolicPowerW,
    float StrideFrequencyMultiplier,
    float EffectivePrimaryTendonStiffnessNPerM,
    float EffectivePrimaryDecapitationShearKPa);

[Flags]
public enum CreatureRigValidationFlags : uint
{
    Valid = 0,
    InvalidAssetIdLabel = 1 << 0,
    InvalidSpeciesRecord = 1 << 1,
    InvalidBoneHierarchy = 1 << 2,
    MissingOrInvalidTendons = 1 << 3,
    MissingRiggingSockets = 1 << 4,
    MissingFatalDecapitationOrSeverPoint = 1 << 5,
    InvalidTissueLayers = 1 << 6,
    InvalidKinematicsBinding = 1 << 7,
    InvalidBiomeEnvelope = 1 << 8,
    MissingReferenceImagePath = 1 << 9,
}

public readonly record struct CreatureRigValidationResult(
    bool IsValid,
    CreatureRigValidationFlags Flags,
    int BoneCount,
    int TendonCount,
    int SocketCount,
    int SeverPointCount);

/// <summary>
/// Authoritative blueprint uniting canonical asset labeling, hierarchical bones,
/// tensile tendons, rigging sockets, decapitation points, DF concentric tissue stacks,
/// continuous SliderId bindings (1148..1151), and reference imagery.
/// </summary>
public sealed record CreatureRigBlueprint(
    string AssetId,
    string Category,
    CreatureSpeciesId SpeciesId,
    string DisplayName,
    float BaseMassKg,
    float AdultStatureMeters,
    CreatureKinematicsBinding KinematicsBinding,
    CreatureBiomeEnvelope BiomeEnvelope,
    string ReferenceImageRelativePath,
    BoneJointDef[] Bones,
    TendonConnectorDef[] Tendons,
    RigSocketDef[] Sockets,
    SeverDecapitationPointDef[] SeverPoints,
    bool HasConcentricDfTissueStack);

/// <summary>
/// Programmatic enforcer of the Unified 12-Point Studio Creature Asset Criteria.
/// </summary>
public static class CreatureRigCriteriaValidator
{
    private static readonly Regex CanonicalCreatureAssetRegex =
        new(@"^cre_[a-z]+_[a-z0-9]+_[a-z0-9_]+_v[0-9]+$", RegexOptions.Compiled);

    public static CreatureRigValidationResult Validate(in CreatureRigBlueprint bp)
    {
        var flags = CreatureRigValidationFlags.Valid;

        if (string.IsNullOrWhiteSpace(bp.AssetId) ||
            !string.Equals(bp.Category, "creatures", StringComparison.Ordinal) ||
            !CanonicalCreatureAssetRegex.IsMatch(bp.AssetId))
        {
            flags |= CreatureRigValidationFlags.InvalidAssetIdLabel;
        }

        if (bp.SpeciesId == CreatureSpeciesId.None || bp.BaseMassKg <= 0f || bp.AdultStatureMeters <= 0f)
        {
            flags |= CreatureRigValidationFlags.InvalidSpeciesRecord;
        }

        var bones = bp.Bones ?? Array.Empty<BoneJointDef>();
        if (bones.Length < 2)
        {
            flags |= CreatureRigValidationFlags.InvalidBoneHierarchy;
        }
        else
        {
            int rootCount = 0;
            for (int i = 0; i < bones.Length; i++)
            {
                ref readonly var b = ref bones[i];
                if (b.MassKg <= 0f || b.LengthMeters <= 0f || b.RadiusMeters <= 0f)
                {
                    flags |= CreatureRigValidationFlags.InvalidBoneHierarchy;
                }
                if (b.ParentBoneId == -1) rootCount++;
                else if (!ContainsBone(bones, b.ParentBoneId) || HasCycle(bones, b.BoneId))
                {
                    flags |= CreatureRigValidationFlags.InvalidBoneHierarchy;
                }
            }
            if (rootCount != 1)
            {
                flags |= CreatureRigValidationFlags.InvalidBoneHierarchy;
            }
        }

        var tendons = bp.Tendons ?? Array.Empty<TendonConnectorDef>();
        if (tendons.Length == 0)
        {
            flags |= CreatureRigValidationFlags.MissingOrInvalidTendons;
        }
        else
        {
            for (int i = 0; i < tendons.Length; i++)
            {
                ref readonly var t = ref tendons[i];
                if (t.OriginBoneId == t.InsertionBoneId ||
                    !ContainsBone(bones, t.OriginBoneId) ||
                    !ContainsBone(bones, t.InsertionBoneId) ||
                    t.StiffnessNPerM <= 0f ||
                    t.TearStressKPa <= 0f ||
                    t.RestLengthMeters <= 0f)
                {
                    flags |= CreatureRigValidationFlags.MissingOrInvalidTendons;
                }
            }
        }

        var sockets = bp.Sockets ?? Array.Empty<RigSocketDef>();
        if (sockets.Length == 0)
        {
            flags |= CreatureRigValidationFlags.MissingRiggingSockets;
        }
        else
        {
            for (int i = 0; i < sockets.Length; i++)
            {
                if (!ContainsBone(bones, sockets[i].ParentBoneId))
                {
                    flags |= CreatureRigValidationFlags.MissingRiggingSockets;
                }
            }
        }

        var severs = bp.SeverPoints ?? Array.Empty<SeverDecapitationPointDef>();
        bool hasFatalOrDecap = false;
        if (severs.Length == 0)
        {
            flags |= CreatureRigValidationFlags.MissingFatalDecapitationOrSeverPoint;
        }
        else
        {
            for (int i = 0; i < severs.Length; i++)
            {
                ref readonly var s = ref severs[i];
                if (!ContainsBone(bones, s.TargetBoneId) || s.ShearFractureKPa <= 0f || s.GibVolumeCm3 <= 0f)
                {
                    flags |= CreatureRigValidationFlags.MissingFatalDecapitationOrSeverPoint;
                }
                if (s.IsDecapitation || s.IsFatalOnSever) hasFatalOrDecap = true;
            }
            if (!hasFatalOrDecap)
            {
                flags |= CreatureRigValidationFlags.MissingFatalDecapitationOrSeverPoint;
            }
        }

        if (!bp.HasConcentricDfTissueStack)
        {
            flags |= CreatureRigValidationFlags.InvalidTissueLayers;
        }

        if (bp.KinematicsBinding == CreatureKinematicsBinding.None)
        {
            flags |= CreatureRigValidationFlags.InvalidKinematicsBinding;
        }

        if (bp.BiomeEnvelope.PrimaryBiome == BiomeId.None || bp.BiomeEnvelope.HydrostaticCrushToleranceMPa <= 0f)
        {
            flags |= CreatureRigValidationFlags.InvalidBiomeEnvelope;
        }

        if (string.IsNullOrWhiteSpace(bp.ReferenceImageRelativePath) ||
            !bp.ReferenceImageRelativePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            flags |= CreatureRigValidationFlags.MissingReferenceImagePath;
        }

        return new CreatureRigValidationResult(
            IsValid: flags == CreatureRigValidationFlags.Valid,
            Flags: flags,
            BoneCount: bones.Length,
            TendonCount: tendons.Length,
            SocketCount: sockets.Length,
            SeverPointCount: severs.Length);
    }

    /// <summary>
    /// Evaluates Kleiber's Law allometric mass/metabolism scaling and SliderId 1148/1150/1151 modulation.
    /// Zero heap allocations.
    /// </summary>
    public static CreatureRigScaledMetrics EvaluateScaledRig(
        in CreatureRigBlueprint bp,
        float allometricScaleSlider,
        float tendonElasticitySlider,
        float decapitationShearMultiplierSlider)
    {
        float s = Math.Clamp(allometricScaleSlider, 0.1f, 25.0f);
        float elast = Math.Clamp(tendonElasticitySlider, 0.1f, 5.0f);
        float shearMult = Math.Clamp(decapitationShearMultiplierSlider, 0.05f, 5.0f);

        float massKg = bp.BaseMassKg * s * s * s;
        // Kleiber's Law: basal metabolic rate ~ 3.4 * M^0.75 (W)
        float kleiberW = 3.4f * MathF.Pow(MathF.Max(0.01f, massKg), 0.75f);
        float strideFreqMult = 1.0f / MathF.Sqrt(s);

        float baseStiffness = bp.Tendons.Length > 0 ? bp.Tendons[0].StiffnessNPerM : 10000f;
        float effStiffness = (baseStiffness * s) / elast;

        float baseShear = bp.SeverPoints.Length > 0 ? bp.SeverPoints[0].ShearFractureKPa : 5000f;
        for (int i = 0; i < bp.SeverPoints.Length; i++)
        {
            if (bp.SeverPoints[i].IsDecapitation)
            {
                baseShear = bp.SeverPoints[i].ShearFractureKPa;
                break;
            }
        }
        float effShear = baseShear * shearMult;

        return new CreatureRigScaledMetrics(
            ScaleFactor: s,
            ScaledMassKg: massKg,
            KleiberMetabolicPowerW: kleiberW,
            StrideFrequencyMultiplier: strideFreqMult,
            EffectivePrimaryTendonStiffnessNPerM: effStiffness,
            EffectivePrimaryDecapitationShearKPa: effShear);
    }

    private static bool ContainsBone(BoneJointDef[] bones, int boneId)
    {
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i].BoneId == boneId) return true;
        }
        return false;
    }

    private static bool HasCycle(BoneJointDef[] bones, int startBoneId)
    {
        int cur = startBoneId;
        for (int steps = 0; steps <= bones.Length; steps++)
        {
            int parent = -2;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i].BoneId == cur)
                {
                    parent = bones[i].ParentBoneId;
                    break;
                }
            }
            if (parent == -1) return false;
            if (parent == -2) return true;
            cur = parent;
        }
        return true;
    }
}
