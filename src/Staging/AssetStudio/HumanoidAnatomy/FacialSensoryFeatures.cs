using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AssetStudio.HumanoidAnatomy;

/// <summary>
/// Individual tooth classification within the unmanaged dental arcade.
/// Dwarf Fortress combat tracks individual teeth; kinetic strikes can shatter or extract them.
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
    ThirdMolar = 7, // Wisdom tooth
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
    // Ears
    public float EarElongation01; // 0.0 = Round human, 1.0 = High Elf tip (upward & posterior)
    public float EarFlare01;      // 0.0 = Flush, 1.0 = Goblin lateral flare
    public float EarSag01;        // 0.0 = Taut youth, 1.0 = Elder pendulous lobe

    // Nose
    public float NoseBridgeHeight01; // Dorsal bridge projection
    public float NoseNostrilWidth01; // Alar flare
    public float NoseTipHook01;      // Aquiline curve (downward hook)
    public float NoseFlatten01;      // Pug/flat nose profile

    // Eyes
    public float EyeBlink01;        // 0.0 = Open, 1.0 = Fully closed eyelids
    public float EyeSquint01;       // 0.0 = Relaxed, 1.0 = Tense narrow palpebral fissure
    public float EyeEpicanthic01;   // Palpebral skin fold
    public float EyeIrisDilation01; // Pupil / Iris diameter ratio

    // Jaw
    public float JawWidth01;        // Lateral mandibular angle
    public float JawPrognathism01;  // Chin anterior projection
    public float JawOpen01;         // Speech / scream mastication opening (radians or [0..1])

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
        JawWidth01 = 0.3f, // Gracile narrow jaw
        JawPrognathism01 = 0.4f,
        JawOpen01 = 0.0f
    };

    public static FacialMorphSliders DwarfPreset => new()
    {
        EarElongation01 = 0.1f,
        EarFlare01 = 0.1f,
        EarSag01 = 0.2f,
        NoseBridgeHeight01 = 0.6f,
        NoseNostrilWidth01 = 0.85f, // Broad pugnacious nose
        NoseTipHook01 = 0.25f,
        NoseFlatten01 = 0.2f,
        EyeBlink01 = 0.0f,
        EyeSquint01 = 0.25f,
        EyeEpicanthic01 = 0.0f,
        EyeIrisDilation01 = 0.45f,
        JawWidth01 = 0.95f, // Massive robust mandible
        JawPrognathism01 = 0.8f,
        JawOpen01 = 0.0f
    };

    public static FacialMorphSliders GoblinPreset => new()
    {
        EarElongation01 = 0.75f,
        EarFlare01 = 0.95f, // Huge horizontal flare
        EarSag01 = 0.15f,
        NoseBridgeHeight01 = 0.3f,
        NoseNostrilWidth01 = 0.9f,
        NoseTipHook01 = 0.8f, // Hooked predatory beak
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
/// Evaluator for continuous micro-voxel vertex deformation of facial features.
/// Guarantees zero heap allocation in 60Hz tick loop.
/// </summary>
public static class FacialMorphEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformEarVertex(in Vector3 baseVertex, bool isRightSide, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;
        float sideSign = isRightSide ? 1.0f : -1.0f;

        // 1. Elongation: Elongates tip upward (Y) and sweeps posterior (Z)
        v.Y += sliders.EarElongation01 * 0.045f;
        v.Z -= sliders.EarElongation01 * 0.025f;

        // 2. Flare: Flared outward laterally (X)
        v.X += sideSign * (sliders.EarFlare01 - 0.2f) * 0.035f;

        // 3. Sag: Lobular droop downward (Y)
        v.Y -= sliders.EarSag01 * 0.020f;

        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformNoseVertex(in Vector3 baseVertex, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;

        // 1. Bridge Height: Projects anteriorly (Z) and elevates dorsal root (Y)
        v.Z += (sliders.NoseBridgeHeight01 - 0.5f) * 0.022f;
        v.Y += (sliders.NoseBridgeHeight01 - 0.5f) * 0.012f;

        // 2. Nostril Width: Radial flare (X)
        v.X *= 1.0f + (sliders.NoseNostrilWidth01 - 0.5f) * 0.60f;

        // 3. Hook: Downward curvature along tip
        if (v.Z > 0.08f) // Tip region
        {
            v.Y -= sliders.NoseTipHook01 * 0.018f;
            v.Z += sliders.NoseTipHook01 * 0.008f;
        }

        // 4. Flatten: Compresses anterior projection into face
        v.Z -= sliders.NoseFlatten01 * 0.015f;

        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformEyelidVertex(in Vector3 baseVertex, bool isUpperLid, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;

        // Blink closes the eyelids toward the center
        float blinkDelta = sliders.EyeBlink01 * 0.008f;
        if (isUpperLid)
        {
            v.Y -= blinkDelta;
        }
        else
        {
            v.Y += blinkDelta;
        }

        // Squint narrows both lids slightly
        float squintDelta = sliders.EyeSquint01 * 0.004f;
        v.Y += isUpperLid ? -squintDelta : squintDelta;

        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 DeformJawVertex(in Vector3 baseVertex, in FacialMorphSliders sliders)
    {
        Vector3 v = baseVertex;

        // Mandibular width
        v.X *= 1.0f + (sliders.JawWidth01 - 0.5f) * 0.50f;

        // Prognathism (anterior chin)
        v.Z += (sliders.JawPrognathism01 - 0.5f) * 0.025f;

        // Open jaw rotation around temporomandibular joint (condyle)
        if (sliders.JawOpen01 > 0.001f)
        {
            float angleRad = sliders.JawOpen01 * 0.35f; // Up to ~20 degrees
            float sinA = MathF.Sin(angleRad);
            float cosA = MathF.Cos(angleRad);

            // Pivot relative to TMJ (~ Y = 1.48, Z = -0.02)
            float relY = v.Y - 1.48f;
            float relZ = v.Z - (-0.02f);

            v.Y = 1.48f + (relY * cosA - relZ * sinA);
            v.Z = -0.02f + (relY * sinA + relZ * cosA);
        }

        return v;
    }
}
