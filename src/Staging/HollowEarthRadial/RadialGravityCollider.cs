using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.HollowEarthRadial;

/// <summary>
/// Per-tick radial collision flags written by <see cref="RadialGravityCollider.Step"/>.
/// </summary>
[Flags]
public enum RadialCollisionFlags : byte
{
    None = 0,

    /// <summary>Outward radial motion (+gDir) was supported by a solid voxel this tick.</summary>
    Grounded = 1 << 0,

    /// <summary>Inward radial motion (-gDir, toward Dragon Sun) was stopped by an overhead solid voxel.</summary>
    Ceiling = 1 << 1,

    /// <summary>Tangential motion was blocked by a solid voxel after step-up evaluation.</summary>
    Wall = 1 << 2,

    /// <summary>An automatic radial step-up along local up (-gDir) succeeded this tick.</summary>
    SteppedUp = 1 << 3
}

/// <summary>
/// Unmanaged radial kinematic body state for 360-degree Hollow Earth locomotion.
/// <see cref="Position"/> is the feet-center in world/voxel space; local <see cref="Up"/>
/// points radially inward toward the Dragon Sun (<c>-normalize(Position - sphereCenter)</c>).
/// Zero heap references; 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialBodyState
{
    /// <summary>Feet-center position in world/voxel units (1 unit = 1 m).</summary>
    public Vector3 Position;

    /// <summary>World-space velocity in m/s.</summary>
    public Vector3 Velocity;

    /// <summary>Local radial up unit vector pointing inward toward sphereCenter (-gDir).</summary>
    public Vector3 Up;

    /// <summary>Singularity-free tangent forward unit vector orthogonal to <see cref="Up"/>.</summary>
    public Vector3 Forward;

    /// <summary>Singularity-free tangent right unit vector (<c>normalize(cross(Up, Forward))</c>).</summary>
    public Vector3 Right;

    /// <summary>Oriented capsule radius in voxels/meters.</summary>
    public float Radius;

    /// <summary>Total oriented capsule height along <see cref="Up"/> in voxels/meters.</summary>
    public float Height;

    /// <summary>Maximum radial step-up height along <see cref="Up"/> in voxels/meters.</summary>
    public float StepHeight;

    /// <summary>Collision flags produced by the most recent tick.</summary>
    public RadialCollisionFlags Flags;

    public RadialBodyState(
        Vector3 feetPosition,
        Vector3 sphereCenter,
        float radius = RadialGravityCollider.DefaultRadius,
        float height = RadialGravityCollider.DefaultHeight,
        float stepHeight = RadialGravityCollider.StepHeight)
    {
        Position = feetPosition;
        Velocity = Vector3.Zero;
        Radius = MathF.Max(0.1f, radius);
        Height = MathF.Max((Radius * 2.0f) + 0.05f, height);
        StepHeight = MathF.Max(0.0f, stepHeight);
        Flags = RadialCollisionFlags.None;

        RadialGravityCollider.ComputeGravityAndUp(feetPosition, sphereCenter, -Vector3.UnitX, out _, out Vector3 up);
        Up = up;
        RadialGravityCollider.UpdateTangentFrame(up, up, Vector3.Zero, out Forward, out Right);
    }

    public readonly bool IsGrounded => (Flags & RadialCollisionFlags.Grounded) != 0;
    public readonly bool HitCeiling => (Flags & RadialCollisionFlags.Ceiling) != 0;
    public readonly bool HitWall => (Flags & RadialCollisionFlags.Wall) != 0;
    public readonly bool SteppedUp => (Flags & RadialCollisionFlags.SteppedUp) != 0;
    public readonly Vector3 GravityDirection => -Up;
}

/// <summary>
/// Unmanaged per-tick tangential and radial jump intent for <see cref="RadialGravityCollider.Step"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadialInput
{
    public const float DefaultMoveSpeed = 4.3f;
    public const float DefaultJumpSpeed = 7.0f;
    public const float DefaultTerminalVelocity = 78.4f;

    /// <summary>Tangential intent in the local (Right, Forward) plane: X -> Right, Y -> Forward.</summary>
    public readonly Vector2 MoveDirection;

    /// <summary>Jump requested this tick (applies -gDir * JumpSpeed when grounded).</summary>
    public readonly bool Jump;

    /// <summary>Tangential walking speed in m/s.</summary>
    public readonly float MoveSpeed;

    /// <summary>Radial jump impulse speed along local up (-gDir) in m/s.</summary>
    public readonly float JumpSpeed;

    /// <summary>Maximum radial speed magnitude in m/s.</summary>
    public readonly float TerminalVelocity;

    public RadialInput(
        Vector2 moveDirection,
        bool jump = false,
        float moveSpeed = DefaultMoveSpeed,
        float jumpSpeed = DefaultJumpSpeed,
        float terminalVelocity = DefaultTerminalVelocity)
    {
        MoveDirection = moveDirection;
        Jump = jump;
        MoveSpeed = moveSpeed;
        JumpSpeed = jumpSpeed;
        TerminalVelocity = terminalVelocity;
    }

    public static RadialInput Idle => new(Vector2.Zero, false);
}

/// <summary>
/// Pure C# 60Hz radial gravity &amp; oriented capsule collider for Hollow Earth interiors.
/// Gravity points outward toward the shell (<c>gDir = normalize(pos - sphereCenter)</c>);
/// local up points inward toward the central Dragon Sun (<c>up = -gDir</c>).
/// Maintains a singularity-free orthonormal tangent frame across all poles (<c>+/-X, +/-Y, +/-Z</c>)
/// via parallel transport and resolves oriented capsule collisions along local <c>(up, tangent)</c>
/// axes with radial step-up (<see cref="StepHeight"/>) and 0-byte steady-state GC allocation.
/// </summary>
public static class RadialGravityCollider
{
    /// <summary>Fixed 60Hz micro-tick duration in seconds.</summary>
    public const float Dt = 1.0f / 60.0f;

    /// <summary>Default outward radial gravitational acceleration in m/s^2.</summary>
    public const float DefaultGravityAccel = 9.81f;

    /// <summary>Default capsule radius in voxel/meter units.</summary>
    public const float DefaultRadius = 0.35f;

    /// <summary>Default capsule height in voxel/meter units.</summary>
    public const float DefaultHeight = 1.8f;

    /// <summary>Maximum automatic radial step-up height along local up (-gDir).</summary>
    public const float StepHeight = 1.25f;

    /// <summary>Skin tolerance for voxel separation queries.</summary>
    public const float Skin = 1e-4f;

    private const int OverlapSolverIterations = 4;
    private const float GroundNormalThreshold = 0.40f;
    private const float CeilingNormalThreshold = -0.45f;
    private const float GroundSnapProbeDist = 0.22f;

    /// <summary>
    /// Computes outward radial gravity direction <c>gDir = normalize(position - sphereCenter)</c>
    /// and inward local up <c>up = -gDir</c>. Uses a center-safe fallback (never <c>+Y</c>-biased).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeGravityAndUp(
        Vector3 position,
        Vector3 sphereCenter,
        Vector3 fallbackUp,
        out Vector3 gDir,
        out Vector3 up)
    {
        Vector3 radial = position - sphereCenter;
        float distSq = radial.LengthSquared();
        if (float.IsFinite(distSq) && distSq > 1e-8f)
        {
            gDir = radial / MathF.Sqrt(distSq);
            up = -gDir;
            return;
        }

        float fbSq = fallbackUp.LengthSquared();
        if (float.IsFinite(fbSq) && fbSq > 1e-8f)
        {
            up = fallbackUp / MathF.Sqrt(fbSq);
            gDir = -up;
            return;
        }

        // Neutral -X fallback strictly at exact sphere center singularity (zero +Y gravity bias).
        up = -Vector3.UnitX;
        gDir = Vector3.UnitX;
    }

    /// <summary>
    /// Computes a singularity-free orthonormal tangent frame (<paramref name="forward"/>, <paramref name="right"/>)
    /// perpendicular to <paramref name="up"/> using parallel transport from <paramref name="previousUp"/> and
    /// <paramref name="previousForward"/>, with a least-aligned cardinal axis fallback at poles.
    /// </summary>
    public static void UpdateTangentFrame(
        Vector3 up,
        Vector3 previousUp,
        Vector3 previousForward,
        out Vector3 forward,
        out Vector3 right)
    {
        float prevFwdSq = previousForward.LengthSquared();
        Vector3 candidateForward = Vector3.Zero;

        if (float.IsFinite(prevFwdSq) && prevFwdSq > 1e-6f)
        {
            Vector3 unitPrevFwd = previousForward / MathF.Sqrt(prevFwdSq);
            float prevUpSq = previousUp.LengthSquared();

            if (float.IsFinite(prevUpSq) && prevUpSq > 1e-6f)
            {
                Vector3 unitPrevUp = previousUp / MathF.Sqrt(prevUpSq);
                float dotUp = Math.Clamp(Vector3.Dot(unitPrevUp, up), -1.0f, 1.0f);

                if (dotUp > -0.999f)
                {
                    // Minimal-angle quaternion parallel transport from unitPrevUp to up.
                    Vector3 axis = Vector3.Cross(unitPrevUp, up);
                    var q = new Quaternion(axis, 1.0f + dotUp);
                    float qLenSq = q.LengthSquared();
                    if (qLenSq > 1e-10f)
                    {
                        q = Quaternion.Normalize(q);
                        candidateForward = Vector3.Transform(unitPrevFwd, q);
                    }
                    else
                    {
                        candidateForward = unitPrevFwd;
                    }
                }
            }
            else
            {
                candidateForward = unitPrevFwd;
            }

            // Project onto tangent plane perpendicular to up.
            candidateForward -= up * Vector3.Dot(candidateForward, up);
        }

        float candSq = candidateForward.LengthSquared();
        if (!float.IsFinite(candSq) || candSq < 1e-6f)
        {
            // Pole-safe fallback: pick cardinal axis least aligned with up (never biased toward +Y).
            float ax = MathF.Abs(up.X);
            float ay = MathF.Abs(up.Y);
            float az = MathF.Abs(up.Z);
            Vector3 seedAxis = (ax <= ay && ax <= az)
                ? Vector3.UnitX
                : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);

            candidateForward = seedAxis - (up * Vector3.Dot(seedAxis, up));
            candSq = candidateForward.LengthSquared();
        }

        forward = candidateForward / MathF.Sqrt(candSq);
        Vector3 crossRight = Vector3.Cross(up, forward);
        float rightSq = crossRight.LengthSquared();
        right = rightSq > 1e-8f ? crossRight / MathF.Sqrt(rightSq) : Vector3.Zero;

        // Re-orthogonalize forward for strict unit-length and orthogonality.
        Vector3 orthoFwd = Vector3.Cross(right, up);
        float orthoSq = orthoFwd.LengthSquared();
        if (orthoSq > 1e-8f)
        {
            forward = orthoFwd / MathF.Sqrt(orthoSq);
        }
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) under radial gravity
    /// toward the shell (<c>+gDir * gravityAccel</c>), radial jump (<c>-gDir * jumpSpeed</c>),
    /// and tangential movement in the singularity-free <c>(Forward, Right)</c> plane with oriented
    /// capsule collision resolution and radial step-up against solid voxels in <paramref name="world"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public static void Step(
        IVoxelVolume world,
        Vector3 sphereCenter,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        ArgumentNullException.ThrowIfNull(world);

        float radius = body.Radius > 0.05f ? body.Radius : DefaultRadius;
        float height = body.Height >= (radius * 2.0f) + 0.05f ? body.Height : DefaultHeight;
        float stepHeight = body.StepHeight >= 0.0f ? body.StepHeight : StepHeight;
        body.Radius = radius;
        body.Height = height;
        body.StepHeight = stepHeight;

        Vector3 pos = body.Position;
        ComputeGravityAndUp(pos, sphereCenter, body.Up, out Vector3 gDir, out Vector3 up);
        UpdateTangentFrame(up, body.Up, body.Forward, out Vector3 forward, out Vector3 right);

        bool wasGrounded = body.IsGrounded;

        // Normalize tangential input in the local (Right, Forward) plane.
        Vector2 moveDir = input.MoveDirection;
        float moveLenSq = moveDir.LengthSquared();
        if (moveLenSq > 1.0f)
        {
            moveDir /= MathF.Sqrt(moveLenSq);
            moveLenSq = 1.0f;
        }

        float vUp = Vector3.Dot(body.Velocity, up);
        if (!float.IsFinite(vUp))
        {
            vUp = 0.0f;
        }

        Vector3 tangentVel;
        if (moveLenSq > 1e-8f)
        {
            tangentVel = ((right * moveDir.X) + (forward * moveDir.Y)) * input.MoveSpeed;
        }
        else if (wasGrounded)
        {
            tangentVel = Vector3.Zero;
        }
        else
        {
            tangentVel = body.Velocity - (up * vUp);
            if (!IsFinite(tangentVel))
            {
                tangentVel = Vector3.Zero;
            }
        }

        bool jumped = input.Jump && wasGrounded;
        if (jumped)
        {
            vUp = input.JumpSpeed;
        }

        // Radial gravity accelerates along +gDir (which is -up).
        vUp -= gravityAccel * Dt;

        float term = MathF.Abs(input.TerminalVelocity);
        vUp = Math.Clamp(vUp, -term, term);

        bool isGrounded = false;
        bool hitCeiling = false;
        bool hitWall = false;
        bool steppedUp = false;

        // --- Phase 1: Swept radial motion along local (up / +gDir) ---
        float dUp = vUp * Dt;
        float maxSubDist = MathF.Max(0.05f, radius * 0.45f);
        int radialSubSteps = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(dUp) / maxSubDist));
        float subUp = dUp / radialSubSteps;

        for (int s = 0; s < radialSubSteps; s++)
        {
            pos += up * subUp;
            ResolveCapsuleOverlaps(
                world,
                ref pos,
                up,
                radius,
                height,
                out bool stepGrounded,
                out bool stepCeiling,
                out _);

            if (stepGrounded && subUp <= 0.0f)
            {
                isGrounded = true;
                if (vUp < 0.0f)
                {
                    vUp = 0.0f;
                }
            }

            if (stepCeiling && subUp > 0.0f)
            {
                hitCeiling = true;
                if (vUp > 0.0f)
                {
                    vUp = 0.0f;
                }
            }
        }

        // If already resting on ground and radial sweep yielded zero displacement, probe lightly along +gDir
        // so walking across gentle curved dips maintains Grounded continuity without affecting jumps/falls.
        if (wasGrounded && !jumped && !isGrounded && vUp <= 0.0f)
        {
            Vector3 probePos = pos + (gDir * GroundSnapProbeDist);
            Vector3 resolvedProbe = probePos;
            ResolveCapsuleOverlaps(
                world,
                ref resolvedProbe,
                up,
                radius,
                height,
                out bool probeGrounded,
                out _,
                out _);

            if (probeGrounded)
            {
                float netRadial = Vector3.Dot(resolvedProbe - pos, up);
                if (netRadial <= 0.02f && netRadial >= -GroundSnapProbeDist - 0.02f)
                {
                    pos = resolvedProbe;
                    isGrounded = true;
                    vUp = 0.0f;
                }
            }
        }

        // --- Phase 2: Swept tangential motion with radial StepHeight ---
        Vector3 tangentDelta = tangentVel * Dt;
        float tangentDist = tangentDelta.Length();
        if (tangentDist > 1e-6f)
        {
            int tanSubSteps = Math.Max(1, (int)MathF.Ceiling(tangentDist / maxSubDist));
            Vector3 subDelta = tangentDelta / tanSubSteps;
            float subDeltaLen = tangentDist / tanSubSteps;
            Vector3 subDeltaDir = subDelta / subDeltaLen;

            for (int s = 0; s < tanSubSteps; s++)
            {
                Vector3 directPos = pos + subDelta;
                ResolveCapsuleOverlaps(
                    world,
                    ref directPos,
                    up,
                    radius,
                    height,
                    out bool directGrounded,
                    out bool directCeiling,
                    out Vector3 directWallPush);

                if (directGrounded)
                {
                    isGrounded = true;
                }
                if (directCeiling)
                {
                    hitCeiling = true;
                }

                float directProgress = Vector3.Dot(directPos - pos, subDeltaDir);
                bool blocked = directProgress < (subDeltaLen * 0.85f) && directWallPush.LengthSquared() > 1e-8f;

                if (blocked && (wasGrounded || isGrounded) && stepHeight > 0.0f)
                {
                    if (TryRadialStepUp(
                        world,
                        pos,
                        subDelta,
                        subDeltaDir,
                        subDeltaLen,
                        up,
                        gDir,
                        radius,
                        height,
                        stepHeight,
                        maxSubDist,
                        directProgress,
                        out Vector3 steppedPos,
                        out bool steppedGrounded))
                    {
                        pos = steppedPos;
                        steppedUp = true;
                        if (steppedGrounded)
                        {
                            isGrounded = true;
                        }
                        continue;
                    }
                }

                pos = directPos;
                if (blocked)
                {
                    hitWall = true;
                    // Slide smoothly by removing velocity component opposing wall push.
                    Vector3 pushHoriz = directWallPush - (up * Vector3.Dot(directWallPush, up));
                    float pushSq = pushHoriz.LengthSquared();
                    if (pushSq > 1e-8f)
                    {
                        Vector3 pushUnit = pushHoriz / MathF.Sqrt(pushSq);
                        float intoWall = Vector3.Dot(tangentVel, pushUnit);
                        if (intoWall < 0.0f)
                        {
                            tangentVel -= pushUnit * intoWall;
                        }
                    }
                }
            }
        }

        // Recompute frame at updated position so body.Up/Forward/Right match final radial position.
        ComputeGravityAndUp(pos, sphereCenter, up, out Vector3 finalGDir, out Vector3 finalUp);
        UpdateTangentFrame(finalUp, up, forward, out Vector3 finalForward, out Vector3 finalRight);

        // Keep tangential velocity tangent to curved surface when grounded.
        if (isGrounded)
        {
            tangentVel -= finalUp * Vector3.Dot(tangentVel, finalUp);
            if (vUp < 0.0f)
            {
                vUp = 0.0f;
            }
        }

        body.Position = pos;
        body.Velocity = tangentVel + (finalUp * vUp);
        body.Up = finalUp;
        body.Forward = finalForward;
        body.Right = finalRight;

        RadialCollisionFlags flags = RadialCollisionFlags.None;
        if (isGrounded) flags |= RadialCollisionFlags.Grounded;
        if (hitCeiling) flags |= RadialCollisionFlags.Ceiling;
        if (hitWall) flags |= RadialCollisionFlags.Wall;
        if (steppedUp) flags |= RadialCollisionFlags.SteppedUp;
        body.Flags = flags;

        _ = finalGDir;
    }

    private static bool TryRadialStepUp(
        IVoxelVolume world,
        Vector3 startPos,
        Vector3 subDelta,
        Vector3 subDeltaDir,
        float subDeltaLen,
        Vector3 up,
        Vector3 gDir,
        float radius,
        float height,
        float stepHeight,
        float maxSubDist,
        float directProgress,
        out Vector3 outPos,
        out bool outGrounded)
    {
        outPos = startPos;
        outGrounded = false;

        // 1. Sweep upward along local up (-gDir) up to stepHeight, respecting headroom.
        Vector3 lifted = startPos;
        int liftSteps = Math.Max(1, (int)MathF.Ceiling(stepHeight / maxSubDist));
        float liftInc = stepHeight / liftSteps;

        for (int i = 0; i < liftSteps; i++)
        {
            lifted += up * liftInc;
            ResolveCapsuleOverlaps(world, ref lifted, up, radius, height, out _, out bool liftCeiling, out _);
            if (liftCeiling)
            {
                break;
            }
        }

        float actualLift = Vector3.Dot(lifted - startPos, up);
        if (actualLift <= 0.05f)
        {
            return false;
        }

        // Verify the obstacle blocking this step actually clears at stepHeight (prevents climbing 2+ voxel walls).
        float probeDist = (radius * 2.0f) + subDeltaLen;
        for (int p = 1; p <= 3; p++)
        {
            Vector3 probePos = lifted + (subDeltaDir * (probeDist * (p / 3.0f)));
            if (OverlapsSolidVoxel(world, probePos, up, radius, height))
            {
                return false;
            }
        }

        // 2. Advance tangentially at the lifted elevation.
        lifted += subDelta;
        ResolveCapsuleOverlaps(world, ref lifted, up, radius, height, out bool advGrounded, out _, out _);

        float liftedProgress = Vector3.Dot(lifted - startPos, subDeltaDir);
        if (liftedProgress <= directProgress + 1e-4f || liftedProgress < subDeltaLen * 0.35f)
        {
            return false;
        }

        // 3. Settle downward along +gDir via binary-refined contact check (no backward slide off step corner).
        float maxDrop = actualLift + 0.05f;
        int dropSteps = Math.Max(1, (int)MathF.Ceiling(maxDrop / maxSubDist));
        float dropInc = maxDrop / dropSteps;
        bool landed = advGrounded;

        for (int i = 0; i < dropSteps; i++)
        {
            Vector3 next = lifted + (gDir * dropInc);
            if (!OverlapsSolidVoxel(world, next, up, radius, height))
            {
                lifted = next;
                continue;
            }

            float lo = 0.0f;
            float hi = dropInc;
            for (int b = 0; b < 5; b++)
            {
                float mid = 0.5f * (lo + hi);
                if (OverlapsSolidVoxel(world, lifted + (gDir * mid), up, radius, height))
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }

            lifted += gDir * lo;
            landed = true;
            break;
        }

        float finalUpOffset = Vector3.Dot(lifted - startPos, up);
        if (finalUpOffset > stepHeight + 0.05f || finalUpOffset < -stepHeight - 0.1f)
        {
            return false;
        }

        float finalProgress = Vector3.Dot(lifted - startPos, subDeltaDir);
        if (finalProgress <= directProgress + 1e-4f)
        {
            return false;
        }

        outPos = lifted;
        outGrounded = landed;
        return true;
    }

    private static bool OverlapsSolidVoxel(
        IVoxelVolume world,
        Vector3 pos,
        Vector3 up,
        float radius,
        float height)
    {
        float segLen = MathF.Max(0.0f, height - (2.0f * radius));
        Vector3 segA = pos + (up * radius);
        Vector3 segB = segA + (up * segLen);

        float minX = MathF.Min(segA.X, segB.X) - radius - Skin;
        float maxX = MathF.Max(segA.X, segB.X) + radius + Skin;
        float minY = MathF.Min(segA.Y, segB.Y) - radius - Skin;
        float maxY = MathF.Max(segA.Y, segB.Y) + radius + Skin;
        float minZ = MathF.Min(segA.Z, segB.Z) - radius - Skin;
        float maxZ = MathF.Max(segA.Z, segB.Z) + radius + Skin;

        int vxMin = (int)MathF.Floor(minX);
        int vxMax = (int)MathF.Floor(maxX);
        int vyMin = (int)MathF.Floor(minY);
        int vyMax = (int)MathF.Floor(maxY);
        int vzMin = (int)MathF.Floor(minZ);
        int vzMax = (int)MathF.Floor(maxZ);

        for (int vz = vzMin; vz <= vzMax; vz++)
        {
            for (int vy = vyMin; vy <= vyMax; vy++)
            {
                for (int vx = vxMin; vx <= vxMax; vx++)
                {
                    if (!world.GetVoxel(vx, vy, vz).IsSolid)
                    {
                        continue;
                    }

                    var bMin = new Vector3(vx, vy, vz);
                    var bMax = new Vector3(vx + 1.0f, vy + 1.0f, vz + 1.0f);
                    if (ComputeCapsuleBoxPush(segA, segB, radius, bMin, bMax, out _))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static void ResolveCapsuleOverlaps(
        IVoxelVolume world,
        ref Vector3 pos,
        Vector3 up,
        float radius,
        float height,
        out bool hitGround,
        out bool hitCeiling,
        out Vector3 accumulatedWallPush)
    {
        hitGround = false;
        hitCeiling = false;
        accumulatedWallPush = Vector3.Zero;

        float segLen = MathF.Max(0.0f, height - (2.0f * radius));

        for (int iter = 0; iter < OverlapSolverIterations; iter++)
        {
            Vector3 segA = pos + (up * radius);
            Vector3 segB = segA + (up * segLen);

            float minX = MathF.Min(segA.X, segB.X) - radius - Skin;
            float maxX = MathF.Max(segA.X, segB.X) + radius + Skin;
            float minY = MathF.Min(segA.Y, segB.Y) - radius - Skin;
            float maxY = MathF.Max(segA.Y, segB.Y) + radius + Skin;
            float minZ = MathF.Min(segA.Z, segB.Z) - radius - Skin;
            float maxZ = MathF.Max(segA.Z, segB.Z) + radius + Skin;

            int vxMin = (int)MathF.Floor(minX);
            int vxMax = (int)MathF.Floor(maxX);
            int vyMin = (int)MathF.Floor(minY);
            int vyMax = (int)MathF.Floor(maxY);
            int vzMin = (int)MathF.Floor(minZ);
            int vzMax = (int)MathF.Floor(maxZ);

            float maxPenetration = 0.0f;

            for (int vz = vzMin; vz <= vzMax; vz++)
            {
                for (int vy = vyMin; vy <= vyMax; vy++)
                {
                    for (int vx = vxMin; vx <= vxMax; vx++)
                    {
                        Voxel voxel = world.GetVoxel(vx, vy, vz);
                        if (!voxel.IsSolid)
                        {
                            continue;
                        }

                        var bMin = new Vector3(vx, vy, vz);
                        var bMax = new Vector3(vx + 1.0f, vy + 1.0f, vz + 1.0f);

                        if (ComputeCapsuleBoxPush(segA, segB, radius, bMin, bMax, out Vector3 push))
                        {
                            float penSq = push.LengthSquared();
                            if (penSq > 1e-12f)
                            {
                                float pen = MathF.Sqrt(penSq);
                                if (pen > maxPenetration)
                                {
                                    maxPenetration = pen;
                                }

                                pos += push;
                                segA += push;
                                segB += push;

                                Vector3 pushDir = push / pen;
                                float upDot = Vector3.Dot(pushDir, up);
                                if (upDot >= GroundNormalThreshold)
                                {
                                    hitGround = true;
                                }
                                else if (upDot <= CeilingNormalThreshold)
                                {
                                    hitCeiling = true;
                                }
                                else
                                {
                                    accumulatedWallPush += push;
                                }
                            }
                        }
                    }
                }
            }

            if (maxPenetration < 1e-5f)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Computes the exact minimum separation push vector from an axis-aligned voxel box
    /// <c>[bMin, bMax]</c> to an oriented capsule segment <c>(segA, segB, radius)</c>.
    /// Uses convex derivative bisection of <c>0.5 * dist(P(t), AABB)^2</c> with zero allocations.
    /// </summary>
    private static bool ComputeCapsuleBoxPush(
        Vector3 segA,
        Vector3 segB,
        float radius,
        Vector3 bMin,
        Vector3 bMax,
        out Vector3 push)
    {
        Vector3 d = segB - segA;
        float tStar;

        if (d.LengthSquared() < 1e-10f)
        {
            tStar = 0.0f;
        }
        else
        {
            float deriv0 = Vector3.Dot(segA - Vector3.Clamp(segA, bMin, bMax), d);
            if (deriv0 >= 0.0f)
            {
                tStar = 0.0f;
            }
            else
            {
                float deriv1 = Vector3.Dot(segB - Vector3.Clamp(segB, bMin, bMax), d);
                if (deriv1 <= 0.0f)
                {
                    tStar = 1.0f;
                }
                else
                {
                    float lo = 0.0f;
                    float hi = 1.0f;
                    for (int i = 0; i < 12; i++)
                    {
                        float mid = 0.5f * (lo + hi);
                        Vector3 pm = segA + (d * mid);
                        float deriv = Vector3.Dot(pm - Vector3.Clamp(pm, bMin, bMax), d);
                        if (deriv < 0.0f)
                        {
                            lo = mid;
                        }
                        else
                        {
                            hi = mid;
                        }
                    }
                    tStar = 0.5f * (lo + hi);
                }
            }
        }

        Vector3 p = segA + (d * tStar);
        Vector3 q = Vector3.Clamp(p, bMin, bMax);
        Vector3 diff = p - q;
        float distSq = diff.LengthSquared();

        if (distSq >= (radius - Skin) * (radius - Skin))
        {
            push = Vector3.Zero;
            return false;
        }

        if (distSq > 1e-10f)
        {
            float dist = MathF.Sqrt(distSq);
            float pen = radius - dist;
            push = (diff / dist) * pen;
            return true;
        }

        // Segment point lies inside the voxel AABB: push out along nearest box face.
        float dLeft = p.X - bMin.X;
        float dRight = bMax.X - p.X;
        float dBottom = p.Y - bMin.Y;
        float dTop = bMax.Y - p.Y;
        float dBack = p.Z - bMin.Z;
        float dFront = bMax.Z - p.Z;

        float minFace = dLeft;
        Vector3 faceNormal = -Vector3.UnitX;

        if (dRight < minFace) { minFace = dRight; faceNormal = Vector3.UnitX; }
        if (dBottom < minFace) { minFace = dBottom; faceNormal = -Vector3.UnitY; }
        if (dTop < minFace) { minFace = dTop; faceNormal = Vector3.UnitY; }
        if (dBack < minFace) { minFace = dBack; faceNormal = -Vector3.UnitZ; }
        if (dFront < minFace) { minFace = dFront; faceNormal = Vector3.UnitZ; }

        push = faceNormal * (minFace + radius);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
