using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AssetStudio.HumanoidAnatomy;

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
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ArticulatedDigit : IEquatable<ArticulatedDigit>
{
    public DigitId Id;
    public byte Flags; // Bit 0 = IsAmputated, Bit 1 = FingernailIntact

    public float McpFlexionRad; // Metacarpophalangeal base knuckle joint (0 to 1.57 rad)
    public float PipFlexionRad; // Proximal interphalangeal middle joint (0 to 1.74 rad)
    public float DipFlexionRad; // Distal interphalangeal fingertip joint (0 to 1.40 rad)
    public float AbductionRad;  // Splay between fingers (-0.35 to +0.35 rad)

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
        Flags = 0x02; // Fingernail intact by default
        McpFlexionRad = 0f;
        PipFlexionRad = 0f;
        DipFlexionRad = 0f;
        AbductionRad = 0f;
    }

    public void SetCurl(float curl01)
    {
        float c = Math.Clamp(curl01, 0f, 1f);
        McpFlexionRad = c * 1.57f; // ~90 degrees
        PipFlexionRad = c * 1.74f; // ~100 degrees
        DipFlexionRad = c * 1.20f; // ~70 degrees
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
/// Analytical Two-Bone IK Solver for limbs (Shoulder -> Elbow -> Wrist, or Hip -> Knee -> Ankle).
/// Law VIII Kinematics: Guarantees exact, continuous, zero-allocation analytical solution.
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

        // Clamp distance to reachable range
        float clampedDist = Math.Clamp(dist, minReach + 0.001f, maxReach - 0.001f);
        Vector3 dirToTarget = toTarget / dist;

        // Law of Cosines: a^2 = b^2 + c^2 - 2bc*cos(A)
        // Upper bone angle (alpha)
        float cosAlpha = (upperLength * upperLength + clampedDist * clampedDist - lowerLength * lowerLength)
                       / (2.0f * upperLength * clampedDist);
        cosAlpha = Math.Clamp(cosAlpha, -1.0f, 1.0f);
        float alpha = MathF.Acos(cosAlpha);

        // Plane normal defined by target dir and pole vector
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

        // Bend direction in plane
        Vector3 bendDir = Vector3.Normalize(Vector3.Cross(planeNormal, dirToTarget));

        // Mid joint position
        outMidPos = rootPos + (dirToTarget * (MathF.Cos(alpha) * upperLength)) + (bendDir * (MathF.Sin(alpha) * upperLength));

        // Authoritative rotations
        Vector3 upperDir = Vector3.Normalize(outMidPos - rootPos);
        Vector3 lowerDir = Vector3.Normalize(targetPos - outMidPos);

        outUpperRot = Quaternion.CreateFromAxisAngle(planeNormal, alpha);
        outLowerRot = Quaternion.CreateFromAxisAngle(planeNormal, MathF.PI - MathF.Acos(Math.Clamp(
            (upperLength * upperLength + lowerLength * lowerLength - clampedDist * clampedDist) / (2.0f * upperLength * lowerLength),
            -1.0f, 1.0f)));

        return dist <= maxReach;
    }
}
