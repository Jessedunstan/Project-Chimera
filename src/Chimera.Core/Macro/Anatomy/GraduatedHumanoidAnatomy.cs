using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Anatomy;

public enum ApparelContainerType : byte
{
    TrouserPocketLeft = 0,
    TrouserPocketRight = 1,
    BeltPouch = 2,
    ScabbardSheath = 3,
    Count = 4
}

public enum AnatomyHotbarItem : byte
{
    Scalpel = 0,
    MirrorInspector = 1,
    SeveredEar = 2,
    Empty = 255
}

/// <summary>
/// Authoritative unmanaged wearable container state with openable flap kinematic animation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WearablePocketContainer : IEquatable<WearablePocketContainer>
{
    public ApparelContainerType Type;
    public byte StoredItemCount;
    public byte MaxItemCapacity;
    public byte Flags; // Bit 0 = IsFlapOpen

    public float VolumeCapacityCm3;
    public float CurrentVolumeUsedCm3;
    public float FlapOpenRatio01; // 0.0 = Tightly closed, 1.0 = Fully open flap

    public bool IsFlapOpen
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public WearablePocketContainer(ApparelContainerType type, float volumeCm3, byte maxItems = 4)
    {
        Type = type;
        StoredItemCount = 0;
        MaxItemCapacity = maxItems;
        Flags = 0;
        VolumeCapacityCm3 = volumeCm3;
        CurrentVolumeUsedCm3 = 0f;
        FlapOpenRatio01 = 0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryInsertItem(float itemVolumeCm3)
    {
        if (StoredItemCount >= MaxItemCapacity) return false;
        if (CurrentVolumeUsedCm3 + itemVolumeCm3 > VolumeCapacityCm3) return false;

        CurrentVolumeUsedCm3 += itemVolumeCm3;
        StoredItemCount++;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryRemoveItem(float itemVolumeCm3)
    {
        if (StoredItemCount == 0) return false;

        CurrentVolumeUsedCm3 = Math.Max(0f, CurrentVolumeUsedCm3 - itemVolumeCm3);
        StoredItemCount--;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UpdateFlapAnimation(bool openDesired, float deltaSec, float flapSpeed = 6.0f)
    {
        if (openDesired)
        {
            FlapOpenRatio01 = Math.Min(1.0f, FlapOpenRatio01 + deltaSec * flapSpeed);
            if (FlapOpenRatio01 >= 0.95f) IsFlapOpen = true;
        }
        else
        {
            FlapOpenRatio01 = Math.Max(0.0f, FlapOpenRatio01 - deltaSec * flapSpeed);
            if (FlapOpenRatio01 <= 0.05f) IsFlapOpen = false;
        }
    }

    public bool Equals(WearablePocketContainer other) =>
        Type == other.Type &&
        StoredItemCount == other.StoredItemCount &&
        Flags == other.Flags &&
        MathF.Abs(FlapOpenRatio01 - other.FlapOpenRatio01) < 0.001f;

    public override bool Equals(object? obj) => obj is WearablePocketContainer other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Type, StoredItemCount, Flags);
}

/// <summary>
/// Individual tooth classification within the unmanaged dental arcade.
/// </summary>
public enum ToothType : byte
{
    CentralIncisor = 0,
    LateralIncisor = 1,
    Canine = 2,
    FirstPremolar = 3,
    SecondPremolar = 4,
    FirstMolar = 5,
    SecondMolar = 6,
    ThirdMolar = 7,
    Count = 8
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct UnmanagedTooth : IEquatable<UnmanagedTooth>
{
    public ToothType Type;
    public byte ArcadeSide; // 0 = Left Upper, 1 = Right Upper, 2 = Left Lower, 3 = Right Lower
    public byte Flags;      // Bit 0 = IsDetached, Bit 1 = IsFractured
    public byte EnamelIntegrityPercent; // 0-100%

    public Vector3 LocalOffsetMeters;
    public float RootAnchorDepthMm;
    public float ShearFractureKPa;

    public bool IsDetached
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool IsFractured
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x02) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public UnmanagedTooth(ToothType type, byte side, Vector3 localOffset, float shearYieldKPa = 120_000f)
    {
        Type = type;
        ArcadeSide = side;
        Flags = 0;
        EnamelIntegrityPercent = 100;
        LocalOffsetMeters = localOffset;
        RootAnchorDepthMm = 12.0f;
        ShearFractureKPa = shearYieldKPa;
    }

    public bool Equals(UnmanagedTooth other) =>
        Type == other.Type &&
        ArcadeSide == other.ArcadeSide &&
        Flags == other.Flags &&
        LocalOffsetMeters.Equals(other.LocalOffsetMeters);

    public override bool Equals(object? obj) => obj is UnmanagedTooth other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Type, ArcadeSide, Flags);
}

/// <summary>
/// Continuous Slider parameters specifically for craniofacial sensory micro-voxels.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FacialMorphSliders
{
    public float EarElongation01;
    public float EarFlare01;
    public float EarSag01;

    public float NoseBridgeHeight01;
    public float NoseNostrilWidth01;
    public float NoseTipHook01;
    public float NoseFlatten01;

    public float EyeBlink01;
    public float EyeSquint01;
    public float EyeEpicanthic01;
    public float EyeIrisDilation01;

    public float JawWidth01;
    public float JawPrognathism01;
    public float JawOpen01;

    public static FacialMorphSliders Default => new()
    {
        EarElongation01 = 0.0f,
        EarFlare01 = 0.2f,
        EarSag01 = 0.0f,
        NoseBridgeHeight01 = 0.5f,
        NoseNostrilWidth01 = 0.5f,
        NoseTipHook01 = 0.0f,
        NoseFlatten01 = 0.0f,
        EyeBlink01 = 0.0f,
        EyeSquint01 = 0.0f,
        EyeEpicanthic01 = 0.0f,
        EyeIrisDilation01 = 0.5f,
        JawWidth01 = 0.5f,
        JawPrognathism01 = 0.5f,
        JawOpen01 = 0.0f
    };

    public static FacialMorphSliders ElfPreset => new()
    {
        EarElongation01 = 1.0f,
        EarFlare01 = 0.35f,
        EarSag01 = 0.0f,
        NoseBridgeHeight01 = 0.7f,
        NoseNostrilWidth01 = 0.3f,
        NoseTipHook01 = 0.0f,
        NoseFlatten01 = 0.0f,
        EyeBlink01 = 0.0f,
        EyeSquint01 = 0.1f,
        EyeEpicanthic01 = 0.2f,
        EyeIrisDilation01 = 0.6f,
        JawWidth01 = 0.3f,
        JawPrognathism01 = 0.4f,
        JawOpen01 = 0.0f
    };

    public static FacialMorphSliders DwarfPreset => new()
    {
        EarElongation01 = 0.1f,
        EarFlare01 = 0.1f,
        EarSag01 = 0.2f,
        NoseBridgeHeight01 = 0.6f,
        NoseNostrilWidth01 = 0.85f,
        NoseTipHook01 = 0.25f,
        NoseFlatten01 = 0.2f,
        EyeBlink01 = 0.0f,
        EyeSquint01 = 0.25f,
        EyeEpicanthic01 = 0.0f,
        EyeIrisDilation01 = 0.45f,
        JawWidth01 = 0.95f,
        JawPrognathism01 = 0.8f,
        JawOpen01 = 0.0f
    };

    public static FacialMorphSliders GoblinPreset => new()
    {
        EarElongation01 = 0.75f,
        EarFlare01 = 0.95f,
        EarSag01 = 0.15f,
        NoseBridgeHeight01 = 0.3f,
        NoseNostrilWidth01 = 0.9f,
        NoseTipHook01 = 0.8f,
        NoseFlatten01 = 0.1f,
        EyeBlink01 = 0.0f,
        EyeSquint01 = 0.4f,
        EyeEpicanthic01 = 0.0f,
        EyeIrisDilation01 = 0.75f,
        JawWidth01 = 0.6f,
        JawPrognathism01 = 0.7f,
        JawOpen01 = 0.15f
    };
}

/// <summary>
/// Zero-allocation evaluator for continuous micro-voxel vertex deformation of facial features.
/// </summary>
public static class FacialMorphEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformEarVertex(in Vector3 baseVertex, bool isRightSide, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;
        float sideSign = isRightSide ? 1.0f : -1.0f;

        v.Y += sliders.EarElongation01 * 0.045f;
        v.Z -= sliders.EarElongation01 * 0.025f;
        v.X += sideSign * (sliders.EarFlare01 - 0.2f) * 0.035f;
        v.Y -= sliders.EarSag01 * 0.020f;

        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformNoseVertex(in Vector3 baseVertex, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;

        v.Z += (sliders.NoseBridgeHeight01 - 0.5f) * 0.022f;
        v.Y += (sliders.NoseBridgeHeight01 - 0.5f) * 0.012f;
        v.X *= 1.0f + (sliders.NoseNostrilWidth01 - 0.5f) * 0.60f;

        if (v.Z > 0.08f)
        {
            v.Y -= sliders.NoseTipHook01 * 0.018f;
            v.Z += sliders.NoseTipHook01 * 0.008f;
        }

        v.Z -= sliders.NoseFlatten01 * 0.015f;
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformEyelidVertex(in Vector3 baseVertex, bool isUpperLid, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;
        float blinkDelta = sliders.EyeBlink01 * 0.008f;
        v.Y += isUpperLid ? -blinkDelta : blinkDelta;

        float squintDelta = sliders.EyeSquint01 * 0.004f;
        v.Y += isUpperLid ? -squintDelta : squintDelta;
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformJawVertex(in Vector3 baseVertex, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;
        v.X *= 1.0f + (sliders.JawWidth01 - 0.5f) * 0.50f;
        v.Z += (sliders.JawPrognathism01 - 0.5f) * 0.025f;

        if (sliders.JawOpen01 > 0.001f)
        {
            float angleRad = sliders.JawOpen01 * 0.35f;
            float sinA = MathF.Sin(angleRad);
            float cosA = MathF.Cos(angleRad);

            float relY = v.Y - 1.48f;
            float relZ = v.Z - (-0.02f);

            v.Y = 1.48f + (relY * cosA - relZ * sinA);
            v.Z = -0.02f + (relY * sinA + relZ * cosA);
        }

        return v;
    }
}

public enum DigitId : byte
{
    Thumb = 0,
    Index = 1,
    Middle = 2,
    Ring = 3,
    Little = 4,
    Count = 5
}

/// <summary>
/// Articulated state of an individual finger with 3 phalanx flexion angles and fingernail integrity.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ArticulatedDigit : IEquatable<ArticulatedDigit>
{
    public DigitId Id;
    public byte Flags; // Bit 0 = IsAmputated, Bit 1 = FingernailIntact

    public float McpFlexionRad;
    public float PipFlexionRad;
    public float DipFlexionRad;
    public float AbductionRad;

    public bool IsAmputated
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool FingernailIntact
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x02) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public ArticulatedDigit(DigitId id)
    {
        Id = id;
        Flags = 0x02;
        McpFlexionRad = 0f;
        PipFlexionRad = 0f;
        DipFlexionRad = 0f;
        AbductionRad = 0f;
    }

    public void SetCurl(float curl01)
    {
        float c = Math.Clamp(curl01, 0f, 1f);
        McpFlexionRad = c * 1.57f;
        PipFlexionRad = c * 1.74f;
        DipFlexionRad = c * 1.20f;
    }

    public bool Equals(ArticulatedDigit other) =>
        Id == other.Id &&
        Flags == other.Flags &&
        MathF.Abs(McpFlexionRad - other.McpFlexionRad) < 0.001f &&
        MathF.Abs(PipFlexionRad - other.PipFlexionRad) < 0.001f &&
        MathF.Abs(DipFlexionRad - other.DipFlexionRad) < 0.001f;

    public override bool Equals(object? obj) => obj is ArticulatedDigit other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Id, Flags, McpFlexionRad);
}

/// <summary>
/// Authoritative unmanaged five-finger humanoid hand rig.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HumanoidHandRig
{
    public bool IsRightHand;
    public ArticulatedDigit Thumb;
    public ArticulatedDigit Index;
    public ArticulatedDigit Middle;
    public ArticulatedDigit Ring;
    public ArticulatedDigit Little;

    public HumanoidHandRig(bool isRight)
    {
        IsRightHand = isRight;
        Thumb = new ArticulatedDigit(DigitId.Thumb);
        Index = new ArticulatedDigit(DigitId.Index);
        Middle = new ArticulatedDigit(DigitId.Middle);
        Ring = new ArticulatedDigit(DigitId.Ring);
        Little = new ArticulatedDigit(DigitId.Little);
    }

    public void ApplyGrip(float gripCurl01)
    {
        Thumb.SetCurl(gripCurl01 * 0.85f);
        Index.SetCurl(gripCurl01);
        Middle.SetCurl(gripCurl01 * 1.05f);
        Ring.SetCurl(gripCurl01 * 1.02f);
        Little.SetCurl(gripCurl01 * 0.95f);
    }
}

/// <summary>
/// Analytical Two-Bone IK Solver for limbs (zero steady-state heap allocations).
/// </summary>
public static class TwoBoneAnalyticalIk
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool SolveTwoBoneIk(
        in Vector3 rootPos,
        in Vector3 targetPos,
        in Vector3 poleVector,
        float upperLength,
        float lowerLength,
        out Vector3 outMidPos,
        out Quaternion outUpperRot,
        out Quaternion outLowerRot)
    {
        Vector3 toTarget = targetPos - rootPos;
        float dist = toTarget.Length();
        float maxReach = upperLength + lowerLength;
        float minReach = MathF.Abs(upperLength - lowerLength);

        if (dist < 0.0001f)
        {
            dist = 0.0001f;
            toTarget = Vector3.UnitY * -0.0001f;
        }

        float clampedDist = Math.Clamp(dist, minReach + 0.001f, maxReach - 0.001f);
        Vector3 dirToTarget = toTarget / dist;

        float cosAlpha = (upperLength * upperLength + clampedDist * clampedDist - lowerLength * lowerLength)
                       / (2.0f * upperLength * clampedDist);
        cosAlpha = Math.Clamp(cosAlpha, -1.0f, 1.0f);
        float alpha = MathF.Acos(cosAlpha);

        Vector3 planeNormal = Vector3.Cross(dirToTarget, poleVector);
        if (planeNormal.LengthSquared() < 0.0001f)
        {
            planeNormal = Vector3.Cross(dirToTarget, Vector3.UnitX);
            if (planeNormal.LengthSquared() < 0.0001f)
            {
                planeNormal = Vector3.UnitZ;
            }
        }
        planeNormal = Vector3.Normalize(planeNormal);

        Vector3 bendDir = Vector3.Normalize(Vector3.Cross(planeNormal, dirToTarget));
        outMidPos = rootPos + (dirToTarget * (MathF.Cos(alpha) * upperLength)) + (bendDir * (MathF.Sin(alpha) * upperLength));

        outUpperRot = Quaternion.CreateFromAxisAngle(planeNormal, alpha);
        outLowerRot = Quaternion.CreateFromAxisAngle(planeNormal, MathF.PI - MathF.Acos(Math.Clamp(
            (upperLength * upperLength + lowerLength * lowerLength - clampedDist * clampedDist) / (2.0f * upperLength * lowerLength),
            -1.0f, 1.0f)));

        return dist <= maxReach;
    }
}

public enum InternalOrganId : byte
{
    Heart = 0,
    LeftLung = 1,
    RightLung = 2,
    Liver = 3,
    Ribcage = 4,
    Count = 5
}

/// <summary>
/// Unmanaged physical state of an amputated limb or severed organ gib.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SeveredGibEntity : IEquatable<SeveredGibEntity>
{
    public uint EntityId;
    public byte PartId;
    public byte SourcePawnId;
    public byte Flags; // Bit 0 = IsOnGround, Bit 1 = InPocket, Bit 2 = HasArterialStump

    public Vector3 PositionMeters;
    public Vector3 VelocityMs;
    public Quaternion Orientation;

    public float MassGrams;
    public float VolumeCm3;
    public float ArterialBleedMlPerTick;
    public float CoagulationProgress01;

    public bool IsOnGround
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool InPocket
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x02) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public SeveredGibEntity(
        uint entityId,
        byte partId,
        byte pawnId,
        in Vector3 origin,
        in Vector3 initialVelocity,
        float massGrams,
        float volumeCm3,
        float initialBleedRateMlPerTick)
    {
        EntityId = entityId;
        PartId = partId;
        SourcePawnId = pawnId;
        Flags = 0x04;

        PositionMeters = origin;
        VelocityMs = initialVelocity;
        Orientation = Quaternion.Identity;

        MassGrams = massGrams;
        VolumeCm3 = volumeCm3;
        ArterialBleedMlPerTick = initialBleedRateMlPerTick;
        CoagulationProgress01 = 0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepSimulationTick(float gravityMs2 = 9.81f, float groundY = 0f)
    {
        if (InPocket)
        {
            CoagulationProgress01 = Math.Min(1.0f, CoagulationProgress01 + 0.0005f);
            ArterialBleedMlPerTick = Math.Max(0f, ArterialBleedMlPerTick * (1.0f - CoagulationProgress01));
            return;
        }

        if (!IsOnGround)
        {
            VelocityMs.Y -= gravityMs2 * (1f / 60f);
            PositionMeters += VelocityMs * (1f / 60f);

            if (PositionMeters.Y <= groundY)
            {
                PositionMeters.Y = groundY;
                VelocityMs = Vector3.Zero;
                IsOnGround = true;
            }
        }

        if (ArterialBleedMlPerTick > 0.001f)
        {
            CoagulationProgress01 = Math.Min(1.0f, CoagulationProgress01 + 0.002f);
            ArterialBleedMlPerTick = Math.Max(0f, ArterialBleedMlPerTick * 0.995f);
        }
    }

    public bool Equals(SeveredGibEntity other) =>
        EntityId == other.EntityId &&
        PartId == other.PartId &&
        Flags == other.Flags &&
        PositionMeters.Equals(other.PositionMeters);

    public override bool Equals(object? obj) => obj is SeveredGibEntity other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(EntityId, PartId, Flags);
}

/// <summary>
/// Cross-sectional concentric micro-voxel tissue stump generator for amputations.
/// </summary>
public static class VoxelTissueCapGenerator
{
    public const int CapRadiusVoxels = 8;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte GetTissueAtRadius(float radiusMm)
    {
        if (radiusMm <= 12f) return 1; // Bone core
        if (radiusMm <= 30f) return 2; // Muscle meat
        if (radiusMm <= 36f) return 3; // Subcutaneous fat
        if (radiusMm <= 40f) return 4; // Epidermal skin ring
        return 0;
    }
}
