using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Combat;

/// <summary>
/// Unmanaged, blittable per-hero inverse-kinematics state for left-hand wall shielding,
/// bipedal stride/foot ground placement, and severed hand/finger masking.
/// Zero steady-state heap allocations; 100% pure C# Model-View isolated.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HeroShieldingIkState
{
    public Vector3 LeftHandOffset;
    public Vector3 LeftHandWallNormal;
    public float WallProximity;
    public byte IsWallShielding;
    public float LeftHandBraceAngle;
    public Vector3 LeftFootOffset;
    public Vector3 RightFootOffset;
    public float StridePhase;
    public byte LeftFootGrounded;
    public byte RightFootGrounded;
    public byte SeveredFingerMaskLeft;
    public byte SeveredFingerMaskRight;
    public byte LeftHandSevered;
    public byte RightHandSevered;
    public ulong LastMicroTick;
}

/// <summary>
/// Fixed 60 Hz solver updating <see cref="HeroShieldingIkState"/> against <see cref="VoxelWorld"/> geometry.
/// Uses real voxel raycasts for left/front-left wall bracing and downward foot-ground probing.
/// </summary>
public static class HeroShieldingIkSolver
{
    public const float FixedDt = 1.0f / 60.0f;

    private const float WallSmoothRate = 14.0f;
    private const float WallReleaseRate = 12.0f;
    private const float FootSmoothRate = 22.0f;
    private const float MaxReachClampMeters = 3.0f;
    private const float DefaultEyeHeightMeters = 1.6f;
    private const float HalfStanceWidthMeters = 0.14f;
    private const float MaxStrideSwingMeters = 0.24f;
    private const float MaxFootLiftMeters = 0.11f;
    private const float FootProbeStartHeightMeters = 0.45f;
    private const float FootProbeLengthMeters = 0.75f;

    /// <summary>
    /// Advances the hero's wall-shielding and foot-grounding IK state by one fixed 60 Hz simulation tick.
    /// </summary>
    public static void Step(
        ref HeroShieldingIkState state,
        VoxelWorld world,
        Vector3 heroFeetPos,
        Vector3 heroForward,
        Vector3 heroRight,
        Vector3 heroVelocity,
        float eyeHeight,
        float reachRadius,
        ulong microTickIndex)
    {
        ArgumentNullException.ThrowIfNull(world);

        SanitizeState(ref state);

        Vector3 feetPos = SanitizeVector(heroFeetPos, Vector3.Zero);
        Vector3 forward = NormalizeHorizontalOrFallback(heroForward, Vector3.UnitZ);
        Vector3 right = NormalizeHorizontalOrFallback(
            heroRight,
            Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)));
        Vector3 velocity = SanitizeVector(heroVelocity, Vector3.Zero);

        float safeEyeHeight = float.IsFinite(eyeHeight)
            ? Math.Clamp(eyeHeight, 0.2f, 4.0f)
            : DefaultEyeHeightMeters;
        float safeReach = float.IsFinite(reachRadius)
            ? Math.Clamp(reachRadius, 0.0f, MaxReachClampMeters)
            : 0.0f;

        SolveLeftHandWallShielding(
            ref state,
            world,
            feetPos,
            forward,
            right,
            safeEyeHeight,
            safeReach);

        SolveFootPlacementAndStride(
            ref state,
            world,
            feetPos,
            forward,
            right,
            velocity);

        state.LastMicroTick = microTickIndex;
        SanitizeState(ref state);
    }

    private static void SolveLeftHandWallShielding(
        ref HeroShieldingIkState state,
        VoxelWorld world,
        in Vector3 feetPos,
        in Vector3 forward,
        in Vector3 right,
        float eyeHeight,
        float reachRadius)
    {
        if (state.LeftHandSevered != 0)
        {
            state.LeftHandOffset = Vector3.Zero;
            state.LeftHandWallNormal = Vector3.Zero;
            state.WallProximity = 0.0f;
            state.IsWallShielding = 0;
            state.LeftHandBraceAngle = 0.0f;
            return;
        }

        Vector3 shoulderFrameOrigin = feetPos + new Vector3(0.0f, eyeHeight * 0.84f, 0.0f);
        Vector3 shoulderOrigin = shoulderFrameOrigin - (right * 0.22f) + (forward * 0.08f);
        Vector3 chestOrigin = feetPos + new Vector3(0.0f, eyeHeight * 0.62f, 0.0f) - (right * 0.20f) + (forward * 0.08f);

        bool foundWall = false;
        float bestDist = float.MaxValue;
        Vector3 bestNormal = Vector3.Zero;
        Vector3 bestOrigin = shoulderOrigin;
        Vector3 bestDir = -right;

        if (reachRadius > 0.001f)
        {
            // Five-ray horizontal fan across the left and front-left arc at shoulder height,
            // plus two chest-height probes for waist-high ledges and parapets.
            ProbeWallRay(world, shoulderOrigin, -right, reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
            ProbeWallRay(world, shoulderOrigin, Vector3.Normalize(-right * 0.92388f + forward * 0.38268f), reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
            ProbeWallRay(world, shoulderOrigin, Vector3.Normalize(-right * 0.70711f + forward * 0.70711f), reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
            ProbeWallRay(world, shoulderOrigin, Vector3.Normalize(-right * 0.38268f + forward * 0.92388f), reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
            ProbeWallRay(world, shoulderOrigin, Vector3.Normalize(-right * 0.96593f - forward * 0.25882f), reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);

            ProbeWallRay(world, chestOrigin, -right, reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
            ProbeWallRay(world, chestOrigin, Vector3.Normalize(-right * 0.70711f + forward * 0.70711f), reachRadius, ref foundWall, ref bestDist, ref bestNormal, ref bestOrigin, ref bestDir);
        }

        if (foundWall)
        {
            float targetProximity = Math.Clamp(1.0f - (bestDist / MathF.Max(reachRadius, 0.001f)), 0.0f, 1.0f);
            Vector3 contactWorld = bestOrigin + (bestDir * bestDist) + (bestNormal * 0.03f);
            Vector3 delta = contactWorld - shoulderFrameOrigin;

            Vector3 targetOffset = new(
                Math.Clamp(Vector3.Dot(delta, right), -reachRadius, 0.25f),
                Math.Clamp(Vector3.Dot(delta, Vector3.UnitY), -0.55f, 0.45f),
                Math.Clamp(Vector3.Dot(delta, forward), -0.35f, reachRadius));

            float alignment = Math.Clamp(Vector3.Dot(-right, -bestNormal), 0.0f, 1.0f);
            float targetBraceAngle = Math.Clamp(targetProximity * (0.35f + (0.90f * alignment)), 0.0f, 1.45f);

            float alpha = 1.0f - MathF.Exp(-WallSmoothRate * FixedDt);
            state.WallProximity = Math.Clamp(Lerp(state.WallProximity, targetProximity, alpha), 0.0f, 1.0f);
            state.LeftHandOffset = Vector3.Lerp(state.LeftHandOffset, targetOffset, alpha);
            state.LeftHandBraceAngle = Lerp(state.LeftHandBraceAngle, targetBraceAngle, alpha);
            state.LeftHandWallNormal = bestNormal;
            state.IsWallShielding = (state.WallProximity >= 0.04f || targetProximity >= 0.05f) ? (byte)1 : (byte)0;
        }
        else
        {
            float alpha = 1.0f - MathF.Exp(-WallReleaseRate * FixedDt);
            state.WallProximity = Lerp(state.WallProximity, 0.0f, alpha);
            state.LeftHandOffset = Vector3.Lerp(state.LeftHandOffset, Vector3.Zero, alpha);
            state.LeftHandBraceAngle = Lerp(state.LeftHandBraceAngle, 0.0f, alpha);

            if (state.WallProximity < 0.01f)
            {
                state.WallProximity = 0.0f;
                state.LeftHandBraceAngle = 0.0f;
                state.LeftHandWallNormal = Vector3.Zero;
                state.IsWallShielding = 0;
            }
        }
    }

    private static void ProbeWallRay(
        VoxelWorld world,
        in Vector3 origin,
        in Vector3 dir,
        float reachRadius,
        ref bool foundWall,
        ref float bestDist,
        ref Vector3 bestNormal,
        ref Vector3 bestOrigin,
        ref Vector3 bestDir)
    {
        if (!VoxelRaycast.Cast(world, origin, dir, reachRadius, out VoxelRaycastHit hit))
        {
            return;
        }

        float dist = float.IsFinite(hit.Distance) ? Math.Clamp(hit.Distance, 0.0f, reachRadius) : reachRadius;
        if (!foundWall || dist < bestDist)
        {
            Vector3 normal = SanitizeNormal(hit.Normal, -dir);
            foundWall = true;
            bestDist = dist;
            bestNormal = normal;
            bestOrigin = origin;
            bestDir = dir;
        }
    }

    private static void SolveFootPlacementAndStride(
        ref HeroShieldingIkState state,
        VoxelWorld world,
        in Vector3 feetPos,
        in Vector3 forward,
        in Vector3 right,
        in Vector3 velocity)
    {
        float speedXZ = MathF.Sqrt((velocity.X * velocity.X) + (velocity.Z * velocity.Z));
        if (!float.IsFinite(speedXZ))
        {
            speedXZ = 0.0f;
        }

        if (speedXZ > 0.05f)
        {
            float omega = Math.Clamp(speedXZ * 2.6f, 0.0f, 24.0f);
            state.StridePhase = WrapRadians(state.StridePhase + (omega * FixedDt));
        }

        float moveFactor = Math.Clamp(speedXZ / 4.5f, 0.0f, 1.0f);
        float alphaFoot = 1.0f - MathF.Exp(-FootSmoothRate * FixedDt);

        Vector3 targetLeft = SolveSingleFoot(
            world,
            feetPos,
            forward,
            right,
            sideSign: -1.0f,
            phase: state.StridePhase,
            moveFactor: moveFactor,
            out byte leftGrounded);

        Vector3 targetRight = SolveSingleFoot(
            world,
            feetPos,
            forward,
            right,
            sideSign: 1.0f,
            phase: state.StridePhase + MathF.PI,
            moveFactor: moveFactor,
            out byte rightGrounded);

        state.LeftFootOffset = Vector3.Lerp(state.LeftFootOffset, targetLeft, alphaFoot);
        state.RightFootOffset = Vector3.Lerp(state.RightFootOffset, targetRight, alphaFoot);
        state.LeftFootGrounded = leftGrounded;
        state.RightFootGrounded = rightGrounded;
    }

    private static Vector3 SolveSingleFoot(
        VoxelWorld world,
        in Vector3 feetPos,
        in Vector3 forward,
        in Vector3 right,
        float sideSign,
        float phase,
        float moveFactor,
        out byte grounded)
    {
        float localX = sideSign * HalfStanceWidthMeters;
        float swingZ = MathF.Sin(phase) * MaxStrideSwingMeters * moveFactor;
        float liftY = MathF.Max(0.0f, MathF.Cos(phase)) * MaxFootLiftMeters * moveFactor;

        Vector3 worldHorizontalOffset = (right * localX) + (forward * swingZ);
        Vector3 probeOrigin = feetPos + worldHorizontalOffset + new Vector3(0.0f, FootProbeStartHeightMeters, 0.0f);

        bool hitGround = VoxelRaycast.Cast(
            world,
            probeOrigin,
            -Vector3.UnitY,
            FootProbeLengthMeters,
            out VoxelRaycastHit hit);

        float localY;
        if (hitGround && float.IsFinite(hit.Distance))
        {
            float groundDeltaY = (probeOrigin.Y - hit.Distance) - feetPos.Y;
            groundDeltaY = Math.Clamp(groundDeltaY, -0.25f, 0.35f);

            bool inSwingLift = moveFactor >= 0.05f && liftY >= 0.02f;
            if (inSwingLift)
            {
                localY = groundDeltaY + liftY;
                grounded = 0;
            }
            else
            {
                localY = groundDeltaY;
                grounded = MathF.Abs(groundDeltaY) <= 0.25f ? (byte)1 : (byte)0;
            }
        }
        else
        {
            localY = moveFactor >= 0.05f ? liftY - 0.04f : -0.04f;
            grounded = 0;
        }

        return new Vector3(localX, localY, swingZ);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float WrapRadians(float radians)
    {
        if (!float.IsFinite(radians)) return 0.0f;
        float wrapped = radians % MathF.Tau;
        return wrapped < 0.0f ? wrapped + MathF.Tau : wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector(in Vector3 v, in Vector3 fallback)
    {
        return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) ? v : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeHorizontalOrFallback(in Vector3 v, in Vector3 fallback)
    {
        if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
        {
            return fallback;
        }

        Vector3 flat = new(v.X, 0.0f, v.Z);
        float lenSq = flat.LengthSquared();
        if (lenSq > 1e-6f)
        {
            return flat / MathF.Sqrt(lenSq);
        }

        lenSq = v.LengthSquared();
        return lenSq > 1e-6f ? v / MathF.Sqrt(lenSq) : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeNormal(in Vector3 normal, in Vector3 fallback)
    {
        if (!float.IsFinite(normal.X) || !float.IsFinite(normal.Y) || !float.IsFinite(normal.Z))
        {
            return fallback;
        }

        float lenSq = normal.LengthSquared();
        return lenSq > 1e-6f ? normal / MathF.Sqrt(lenSq) : fallback;
    }

    private static void SanitizeState(ref HeroShieldingIkState state)
    {
        state.LeftHandOffset = SanitizeVector(state.LeftHandOffset, Vector3.Zero);
        state.LeftHandWallNormal = SanitizeVector(state.LeftHandWallNormal, Vector3.Zero);
        state.WallProximity = float.IsFinite(state.WallProximity) ? Math.Clamp(state.WallProximity, 0.0f, 1.0f) : 0.0f;
        state.LeftHandBraceAngle = float.IsFinite(state.LeftHandBraceAngle) ? Math.Clamp(state.LeftHandBraceAngle, 0.0f, MathF.PI) : 0.0f;
        state.LeftFootOffset = SanitizeVector(state.LeftFootOffset, Vector3.Zero);
        state.RightFootOffset = SanitizeVector(state.RightFootOffset, Vector3.Zero);
        state.StridePhase = WrapRadians(state.StridePhase);
        state.SeveredFingerMaskLeft &= 0x1F;
        state.SeveredFingerMaskRight &= 0x1F;
        state.LeftHandSevered = state.LeftHandSevered != 0 ? (byte)1 : (byte)0;
        state.RightHandSevered = state.RightHandSevered != 0 ? (byte)1 : (byte)0;
        state.IsWallShielding = state.IsWallShielding != 0 ? (byte)1 : (byte)0;
        state.LeftFootGrounded = state.LeftFootGrounded != 0 ? (byte)1 : (byte)0;
        state.RightFootGrounded = state.RightFootGrounded != 0 ? (byte)1 : (byte)0;
    }
}
