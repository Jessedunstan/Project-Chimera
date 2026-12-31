using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Combat;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>
/// Pure C# zero-allocation evaluator mapping severed hands and individual digits from
/// <see cref="DfBodyPartAnatomy"/> / <see cref="HumanoidHandRig"/> into 5-bit finger masks,
/// firm-grip checks, continuous grip-strength factors, and <see cref="HeroShieldingIkState"/> synchronization.
/// </summary>
public static class AnatomicalGrasperSeverance
{
    public const byte AllFingersMask = 0x1F; // Bits 0..4 = Thumb, Index, Middle, Ring, Little

    private const byte GrasperFlagBit = 0x08; // DfBodyPartAnatomy.Flags Bit 3 = IsGrasper
    private const byte ThumbAndIndexMask = 0b0000_0011;

    private const float ThumbGripWeight = 0.35f;
    private const float IndexGripWeight = 0.25f;
    private const float MiddleGripWeight = 0.20f;
    private const float RingGripWeight = 0.12f;
    private const float LittleGripWeight = 0.08f;

    /// <summary>
    /// Computes the 5-bit severed finger mask (bits 0..4 = Thumb..Little) from a <see cref="DfBodyPartAnatomy"/> part.
    /// Returns <see cref="AllFingersMask"/> (0x1F) when the matching hand itself is amputated,
    /// the single digit bit when a matching finger (<see cref="AnatomicalPartId"/>) is amputated, or 0 otherwise.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ComputeSeveredFingerMask(in DfBodyPartAnatomy anatomy, bool isLeftHand)
    {
        if (!anatomy.IsAmputated)
        {
            return 0;
        }

        byte partId = anatomy.PartId;

        if (isLeftHand)
        {
            if (partId is >= (byte)AnatomicalPartId.LeftThumb and <= (byte)AnatomicalPartId.LeftLittle)
            {
                int digitIndex = partId - (byte)AnatomicalPartId.LeftThumb;
                return (byte)(1 << digitIndex);
            }

            if (partId == (byte)AnatomicalPartId.LeftHand ||
                partId == (byte)PawnBodyPartIndex.LeftHand)
            {
                return AllFingersMask;
            }

            // Explicitly ignore opposite-hand grasper parts
            if (partId is >= (byte)AnatomicalPartId.RightHand and <= (byte)AnatomicalPartId.RightLittle ||
                partId == (byte)PawnBodyPartIndex.RightHand)
            {
                return 0;
            }
        }
        else
        {
            if (partId is >= (byte)AnatomicalPartId.RightThumb and <= (byte)AnatomicalPartId.RightLittle)
            {
                int digitIndex = partId - (byte)AnatomicalPartId.RightThumb;
                return (byte)(1 << digitIndex);
            }

            if (partId == (byte)AnatomicalPartId.RightHand ||
                partId == (byte)PawnBodyPartIndex.RightHand)
            {
                return AllFingersMask;
            }

            // Explicitly ignore opposite-hand grasper parts
            if (partId is >= (byte)AnatomicalPartId.LeftHand and <= (byte)AnatomicalPartId.LeftLittle ||
                partId == (byte)PawnBodyPartIndex.LeftHand)
            {
                return 0;
            }
        }

        return (anatomy.Flags & GrasperFlagBit) != 0 ? AllFingersMask : (byte)0;
    }

    /// <summary>
    /// Computes the 5-bit severed finger mask (bits 0..4 = Thumb..Little) from an articulated <see cref="HumanoidHandRig"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ComputeSeveredFingerMask(in HumanoidHandRig handRig)
    {
        byte mask = 0;
        if (handRig.Thumb.IsAmputated) mask |= 1 << (int)DigitId.Thumb;
        if (handRig.Index.IsAmputated) mask |= 1 << (int)DigitId.Index;
        if (handRig.Middle.IsAmputated) mask |= 1 << (int)DigitId.Middle;
        if (handRig.Ring.IsAmputated) mask |= 1 << (int)DigitId.Ring;
        if (handRig.Little.IsAmputated) mask |= 1 << (int)DigitId.Little;
        return mask;
    }

    /// <summary>
    /// Aggregates severed finger bits across a contiguous span of <see cref="DfBodyPartAnatomy"/> parts with zero allocations.
    /// </summary>
    public static byte ComputeSeveredFingerMask(ReadOnlySpan<DfBodyPartAnatomy> parts, bool isLeftHand)
    {
        byte mask = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            mask |= ComputeSeveredFingerMask(in parts[i], isLeftHand);
            if (mask == AllFingersMask)
            {
                return AllFingersMask;
            }
        }

        return mask;
    }

    /// <summary>
    /// Computes the severed finger mask from a <see cref="HumanoidCombatAnatomy"/> body instance.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ComputeSeveredFingerMask(HumanoidCombatAnatomy anatomy, bool isLeftHand)
    {
        ArgumentNullException.ThrowIfNull(anatomy);
        PawnBodyPartIndex handPart = isLeftHand ? PawnBodyPartIndex.LeftHand : PawnBodyPartIndex.RightHand;
        return anatomy.GetPart(handPart).IsAmputated ? AllFingersMask : (byte)0;
    }

    /// <summary>
    /// Returns true if the hand retains enough intact digits for a firm tool or weapon grip.
    /// Losing the hand, 3 or more fingers, or both thumb and index finger prevents firm grip.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool CanGripWithHand(byte handSevered, byte severedFingerMask)
    {
        if (handSevered != 0)
        {
            return false;
        }

        byte mask = (byte)(severedFingerMask & AllFingersMask);
        if (mask == AllFingersMask)
        {
            return false;
        }

        if ((mask & ThumbAndIndexMask) == ThumbAndIndexMask)
        {
            return false;
        }

        return BitOperations.PopCount(mask) < 3;
    }

    /// <summary>
    /// Computes a continuous [0.0..1.0] grip strength factor accounting for hand severance and missing digits.
    /// Weighted by biomechanical grip contribution (Thumb 0.35, Index 0.25, Middle 0.20, Ring 0.12, Little 0.08).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeGripStrengthFactor(byte handSevered, byte severedFingerMask)
    {
        if (handSevered != 0)
        {
            return 0.0f;
        }

        byte mask = (byte)(severedFingerMask & AllFingersMask);
        if (mask == 0)
        {
            return 1.0f;
        }

        if (mask == AllFingersMask)
        {
            return 0.0f;
        }

        float loss = 0.0f;
        if ((mask & (1 << (int)DigitId.Thumb)) != 0) loss += ThumbGripWeight;
        if ((mask & (1 << (int)DigitId.Index)) != 0) loss += IndexGripWeight;
        if ((mask & (1 << (int)DigitId.Middle)) != 0) loss += MiddleGripWeight;
        if ((mask & (1 << (int)DigitId.Ring)) != 0) loss += RingGripWeight;
        if ((mask & (1 << (int)DigitId.Little)) != 0) loss += LittleGripWeight;

        float strength = Math.Clamp(1.0f - loss, 0.0f, 1.0f);
        return float.IsFinite(strength) ? strength : 0.0f;
    }

    /// <summary>
    /// Synchronizes left/right hand and digit severance flags onto <see cref="HeroShieldingIkState"/>.
    /// Clears active left-hand wall shielding immediately if the left hand is severed.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void SyncSeveranceToIk(
        ref HeroShieldingIkState ikState,
        byte leftHandSevered,
        byte rightHandSevered,
        byte leftFingerMask,
        byte rightFingerMask)
    {
        ikState.LeftHandSevered = leftHandSevered != 0 ? (byte)1 : (byte)0;
        ikState.RightHandSevered = rightHandSevered != 0 ? (byte)1 : (byte)0;
        ikState.SeveredFingerMaskLeft = (byte)(leftFingerMask & AllFingersMask);
        ikState.SeveredFingerMaskRight = (byte)(rightFingerMask & AllFingersMask);

        if (ikState.LeftHandSevered != 0)
        {
            ikState.LeftHandOffset = Vector3.Zero;
            ikState.LeftHandWallNormal = Vector3.Zero;
            ikState.WallProximity = 0.0f;
            ikState.IsWallShielding = 0;
            ikState.LeftHandBraceAngle = 0.0f;
        }
    }
}
