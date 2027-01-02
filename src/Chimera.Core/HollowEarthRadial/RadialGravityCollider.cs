using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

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
    SteppedUp = 1 << 3,

    /// <summary>The body capsule is currently overlapping fluid water voxels.</summary>
    InWater = 1 << 4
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

    /// <summary>Most recent smooth contact surface normal (points outward from solid into air; equals <see cref="Up"/> when airborne).</summary>
    public Vector3 SurfaceNormal;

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
        float stepHeight = RadialGravityCollider.StepHeight,
        float gravitySign = 1.0f)
    {
        Position = feetPosition;
        Velocity = Vector3.Zero;
        Radius = MathF.Max(0.1f, radius);
        Height = MathF.Max((Radius * 2.0f) + 0.05f, height);
        StepHeight = MathF.Max(0.0f, stepHeight);
        Flags = RadialCollisionFlags.None;

        RadialGravityCollider.ComputeGravityAndUp(feetPosition, sphereCenter, -Vector3.UnitX, out _, out Vector3 up, gravitySign);
        Up = up;
        SurfaceNormal = up;
        RadialGravityCollider.UpdateTangentFrame(up, up, Vector3.Zero, out Forward, out Right);
    }

    public readonly bool IsGrounded => (Flags & RadialCollisionFlags.Grounded) != 0;
    public readonly bool HitCeiling => (Flags & RadialCollisionFlags.Ceiling) != 0;
    public readonly bool HitWall => (Flags & RadialCollisionFlags.Wall) != 0;
    public readonly bool SteppedUp => (Flags & RadialCollisionFlags.SteppedUp) != 0;
    public readonly bool IsInWater => (Flags & RadialCollisionFlags.InWater) != 0;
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
    /// Computes radial gravity direction <c>gDir = gravitySign * normalize(position - sphereCenter)</c>
    /// (<c>+1f</c> outward for Hollow Earth, <c>-1f</c> inward for Spherical Portal Planets)
    /// and local up <c>up = -gDir</c>. Uses a center-safe fallback (never <c>+Y</c>-biased).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeGravityAndUp(
        Vector3 position,
        Vector3 sphereCenter,
        Vector3 fallbackUp,
        out Vector3 gDir,
        out Vector3 up,
        float gravitySign = 1.0f)
    {
        float sign = (float.IsFinite(gravitySign) && gravitySign < 0.0f) ? -1.0f : 1.0f;
        Vector3 radial = position - sphereCenter;
        float distSq = radial.LengthSquared();
        if (float.IsFinite(distSq) && distSq > 1e-8f)
        {
            gDir = (radial / MathF.Sqrt(distSq)) * sign;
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

        // Neutral -X/+X fallback strictly at exact sphere center singularity (zero +Y gravity bias).
        up = sign < 0.0f ? Vector3.UnitX : -Vector3.UnitX;
        gDir = -up;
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
        float gravityAccel = DefaultGravityAccel,
        float gravitySign = 1.0f) =>
        StepCore(world, sphereCenter, ref body, in input, floraField: null, gravityAccel, gravitySign);

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) under radial gravity
    /// with physical collision against solid voxels and <see cref="RadialFloraField.AllTrees"/> trunks and
    /// giant mushrooms (excluding leaves and fern bushes). Allocates 0 bytes.
    /// </summary>
    public static void Step(
        IVoxelVolume world,
        Vector3 sphereCenter,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        float gravitySign = 1.0f) =>
        StepCore(world, sphereCenter, ref body, in input, floraField, gravityAccel, gravitySign);

    private readonly struct RawSphereFallback : IRadialSdfEvaluator
    {
        private readonly Vector3 _sphereCenter;
        private readonly float _gravitySign;

        public RawSphereFallback(Vector3 sphereCenter, float gravitySign)
        {
            _sphereCenter = sphereCenter;
            _gravitySign = gravitySign;
        }

        public float EvaluateSdf(Vector3 worldPos) => 1.0f;
        public Vector3 EvaluateSdfNormal(Vector3 worldPos) => Vector3.UnitY;
        public bool EvaluateVoxelIsSolid(int wx, int wy, int wz) => false;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel)
        {
            ComputeGravityAndUp(worldPos, _sphereCenter, fallbackUp, out gDir, out up, _gravitySign);
            localGravityAccel = baseGravityAccel;
        }
    }

    private static void StepCore(
        IVoxelVolume world,
        Vector3 sphereCenter,
        ref RadialBodyState body,
        in RadialInput input,
        RadialFloraField? floraField,
        float gravityAccel,
        float gravitySign)
    {
        var fallback = new RawSphereFallback(sphereCenter, gravitySign);
        StepDiscreteCore(world, in fallback, useAnalyticalFallback: false, floraField, ref body, in input, gravityAccel);
    }

    private static void StepDiscreteCore<TSdf>(
        IVoxelVolume world,
        in TSdf fallbackEvaluator,
        bool useAnalyticalFallback,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel)
        where TSdf : struct, IRadialSdfEvaluator
    {
        ArgumentNullException.ThrowIfNull(world);

        float radius = body.Radius > 0.05f ? body.Radius : DefaultRadius;
        float height = body.Height >= (radius * 2.0f) + 0.05f ? body.Height : DefaultHeight;
        float stepHeight = body.StepHeight >= 0.0f ? body.StepHeight : StepHeight;
        body.Radius = radius;
        body.Height = height;
        body.StepHeight = stepHeight;

        Vector3 pos = body.Position;
        fallbackEvaluator.EvaluateGravityAndUp(pos, body.Up, gravityAccel, out Vector3 gDir, out Vector3 up, out float localGravityAccel);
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
        bool inWater = IsCapsuleInWater(world, pos, up, height);
        if (inWater)
        {
            if (input.Jump)
            {
                vUp = MathF.Max(vUp, 4.2f);
            }
            vUp = (vUp * 0.90f) - (localGravityAccel * 0.15f * Dt);
            tangentVel *= 0.72f;
        }
        else
        {
            if (jumped)
            {
                vUp = input.JumpSpeed;
            }

            // Radial gravity accelerates along +gDir (which is -up).
            vUp -= localGravityAccel * Dt;
        }

        float term = MathF.Abs(input.TerminalVelocity);
        vUp = Math.Clamp(vUp, -term, term);

        bool isGrounded = false;
        bool hitCeiling = false;
        bool hitWall = false;
        bool steppedUp = false;

        ReadOnlySpan<RadialTreeInstance> floraTrees = floraField != null
            ? floraField.AllTrees
            : ReadOnlySpan<RadialTreeInstance>.Empty;
        Span<int> nearbyFloraBuf = stackalloc int[32];
        float floraQueryPad = (MathF.Abs(vUp) * Dt) + (input.MoveSpeed * Dt) + stepHeight + 2.0f;
        int nearbyFloraCount = floraTrees.IsEmpty
            ? 0
            : GatherNearbyCollidableFlora(floraTrees, pos, height, radius, floraQueryPad, nearbyFloraBuf);
        ReadOnlySpan<int> nearbyFlora = nearbyFloraBuf.Slice(0, nearbyFloraCount);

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
                in fallbackEvaluator,
                useAnalyticalFallback,
                floraTrees,
                nearbyFlora,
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
                in fallbackEvaluator,
                useAnalyticalFallback,
                floraTrees,
                nearbyFlora,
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
                    in fallbackEvaluator,
                    useAnalyticalFallback,
                    floraTrees,
                    nearbyFlora,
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
                        in fallbackEvaluator,
                        useAnalyticalFallback,
                        floraTrees,
                        nearbyFlora,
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
        fallbackEvaluator.EvaluateGravityAndUp(pos, up, gravityAccel, out Vector3 finalGDir, out Vector3 finalUp, out _);
        UpdateTangentFrame(finalUp, up, forward, out Vector3 finalForward, out Vector3 finalRight);

        // Keep tangential velocity tangent to curved surface when grounded; preserve world-space momentum when airborne
        // so bodies crossing r -> 0 (planetoid core) do not invert velocity.
        if (isGrounded)
        {
            tangentVel -= finalUp * Vector3.Dot(tangentVel, finalUp);
            if (vUp < 0.0f)
            {
                vUp = 0.0f;
            }
            body.Velocity = tangentVel + (finalUp * vUp);
        }
        else
        {
            body.Velocity = tangentVel + (up * vUp);
        }

        body.Position = pos;
        body.Up = finalUp;
        body.Forward = finalForward;
        body.Right = finalRight;
        body.SurfaceNormal = finalUp;

        RadialCollisionFlags flags = RadialCollisionFlags.None;
        if (isGrounded) flags |= RadialCollisionFlags.Grounded;
        if (hitCeiling) flags |= RadialCollisionFlags.Ceiling;
        if (hitWall) flags |= RadialCollisionFlags.Wall;
        if (steppedUp) flags |= RadialCollisionFlags.SteppedUp;
        if (inWater) flags |= RadialCollisionFlags.InWater;
        body.Flags = flags;

        _ = finalGDir;
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) using either continuous
    /// smooth SDF + local voxel occupancy collision (<see cref="StepSmooth"/>) when <paramref name="useSmoothSdf"/> is true,
    /// or discrete 1x1x1 voxel AABB collision (with analytical fallback for unloaded chunks) when false. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Step(
        IVoxelVolume world,
        in HollowSphereConfig config,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        bool useSmoothSdf = true)
    {
        if (useSmoothSdf)
        {
            StepSmooth(world, in config, ref body, in input, gravityAccel);
        }
        else
        {
            var eval = new HollowSphereSdfEvaluator(in config);
            StepDiscreteCore(world, in eval, useAnalyticalFallback: true, floraField: null, ref body, in input, gravityAccel);
        }
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) on a spherical portal planetoid
    /// (<see cref="PlanetoidConfig"/>, inward <c>GravitySign = -1.0f</c>) using either smooth SDF or discrete voxel
    /// collision (with analytical fallback for unloaded chunks). Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Step(
        IVoxelVolume world,
        in PlanetoidConfig config,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        bool useSmoothSdf = true)
    {
        if (useSmoothSdf)
        {
            StepSmooth(world, in config, ref body, in input, gravityAccel);
        }
        else
        {
            var eval = new PlanetoidSdfEvaluator(in config);
            StepDiscreteCore(world, in eval, useAnalyticalFallback: true, floraField: null, ref body, in input, gravityAccel);
        }
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) inside a composite Hollow Earth
    /// + floating planetoids world, checking BOTH loaded <see cref="VoxelWorld"/> voxels AND <see cref="FloatingPlanetoidField"/>
    /// analytical/voxel fallback when chunks are not yet loaded. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Step(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        bool useSmoothSdf = true) =>
        Step(world, in hollowConfig, in planetoids, floraField: null, ref body, in input, gravityAccel, useSmoothSdf);

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) inside a composite Hollow Earth
    /// + floating planetoids world with optional <see cref="RadialFloraField"/> colliders, checking BOTH loaded
    /// <see cref="VoxelWorld"/> voxels AND <see cref="FloatingPlanetoidField"/> analytical/voxel fallback when chunks
    /// are not yet loaded. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Step(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        bool useSmoothSdf = true)
    {
        if (useSmoothSdf)
        {
            StepSmooth(world, in hollowConfig, in planetoids, floraField, ref body, in input, gravityAccel);
        }
        else
        {
            var eval = new CompositeHollowEarthSdfEvaluator(in hollowConfig, in planetoids);
            StepDiscreteCore(world, in eval, useAnalyticalFallback: true, floraField, ref body, in input, gravityAccel);
        }
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) against a pure
    /// <see cref="FloatingPlanetoidField"/>, checking BOTH loaded <see cref="VoxelWorld"/> voxels AND
    /// analytical/voxel fallback when chunks are not yet loaded. Allocates 0 bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Step(
        IVoxelVolume world,
        in FloatingPlanetoidField planetoids,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel,
        bool useSmoothSdf = true)
    {
        var eval = new PlanetoidFieldSdfEvaluator(in planetoids);
        if (useSmoothSdf)
        {
            StepSmoothCore(world, in eval, floraField: null, ref body, in input, gravityAccel);
        }
        else
        {
            StepDiscreteCore(world, in eval, useAnalyticalFallback: true, floraField: null, ref body, in input, gravityAccel);
        }
    }

    /// <summary>
    /// Resolves immediate physical capsule collision for <paramref name="body"/> against BOTH loaded
    /// <see cref="VoxelWorld"/> voxels AND <see cref="FloatingPlanetoidField"/> analytical/voxel fallback
    /// when chunks are not yet loaded (zero heap allocations).
    /// </summary>
    public static void ResolvePlanetoidCollision(
        IVoxelVolume world,
        in FloatingPlanetoidField planetoids,
        ref RadialBodyState body,
        bool useSmoothSdf = true)
    {
        var eval = new PlanetoidFieldSdfEvaluator(in planetoids);
        ResolvePlanetoidCollisionCore(world, in eval, ref body, useSmoothSdf);
    }

    /// <summary>
    /// Resolves immediate physical capsule collision for <paramref name="body"/> against BOTH loaded
    /// <see cref="VoxelWorld"/> voxels AND composite Hollow Earth + <see cref="FloatingPlanetoidField"/>
    /// analytical/voxel fallback when chunks are not yet loaded (zero heap allocations).
    /// </summary>
    public static void ResolvePlanetoidCollision(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        ref RadialBodyState body,
        bool useSmoothSdf = true)
    {
        var eval = new CompositeHollowEarthSdfEvaluator(in hollowConfig, in planetoids);
        ResolvePlanetoidCollisionCore(world, in eval, ref body, useSmoothSdf);
    }

    private static void ResolvePlanetoidCollisionCore<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ref RadialBodyState body,
        bool useSmoothSdf)
        where TSdf : struct, IRadialSdfEvaluator
    {
        ArgumentNullException.ThrowIfNull(world);

        float radius = body.Radius > 0.05f ? body.Radius : DefaultRadius;
        float height = body.Height >= (radius * 2.0f) + 0.05f ? body.Height : DefaultHeight;
        body.Radius = radius;
        body.Height = height;

        Vector3 pos = body.Position;
        sdfEvaluator.EvaluateGravityAndUp(pos, body.Up, DefaultGravityAccel, out _, out Vector3 up, out _);
        UpdateTangentFrame(up, body.Up, body.Forward, out Vector3 forward, out Vector3 right);

        bool hitGround;
        bool hitCeiling;
        Vector3 wallPush;
        Vector3 groundNormal = up;

        if (useSmoothSdf)
        {
            ResolveSmoothCapsuleOverlaps(
                world,
                in sdfEvaluator,
                ReadOnlySpan<RadialTreeInstance>.Empty,
                ReadOnlySpan<int>.Empty,
                ref pos,
                up,
                radius,
                height,
                out hitGround,
                out hitCeiling,
                out wallPush,
                out groundNormal);
        }
        else
        {
            ResolveCapsuleOverlaps(
                world,
                in sdfEvaluator,
                useAnalyticalFallback: true,
                ReadOnlySpan<RadialTreeInstance>.Empty,
                ReadOnlySpan<int>.Empty,
                ref pos,
                up,
                radius,
                height,
                out hitGround,
                out hitCeiling,
                out wallPush);
        }

        body.Position = pos;
        body.Up = up;
        body.Forward = forward;
        body.Right = right;
        body.SurfaceNormal = hitGround ? groundNormal : up;

        if (hitGround)
        {
            body.Flags |= RadialCollisionFlags.Grounded;
            float vn = Vector3.Dot(body.Velocity, body.SurfaceNormal);
            if (vn < 0.0f)
            {
                body.Velocity -= body.SurfaceNormal * vn;
            }
        }
        if (hitCeiling)
        {
            body.Flags |= RadialCollisionFlags.Ceiling;
            float vUp = Vector3.Dot(body.Velocity, up);
            if (vUp > 0.0f)
            {
                body.Velocity -= up * vUp;
            }
        }
        if (wallPush.LengthSquared() > 1e-8f)
        {
            body.Flags |= RadialCollisionFlags.Wall;
            Vector3 pushHoriz = wallPush - (up * Vector3.Dot(wallPush, up));
            float pushSq = pushHoriz.LengthSquared();
            if (pushSq > 1e-8f)
            {
                Vector3 pushUnit = pushHoriz / MathF.Sqrt(pushSq);
                float intoWall = Vector3.Dot(body.Velocity, pushUnit);
                if (intoWall < 0.0f)
                {
                    body.Velocity -= pushUnit * intoWall;
                }
            }
        }
    }

    public interface IRadialSdfEvaluator
    {
        float EvaluateSdf(Vector3 worldPos);
        Vector3 EvaluateSdfNormal(Vector3 worldPos);
        bool EvaluateVoxelIsSolid(int wx, int wy, int wz);
        void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel);
    }

    public readonly struct HollowSphereSdfEvaluator : IRadialSdfEvaluator
    {
        private readonly HollowSphereConfig _config;

        public HollowSphereSdfEvaluator(in HollowSphereConfig config) => _config = config;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float EvaluateSdf(Vector3 worldPos) => HollowSphereGenerator.EvaluateSdf(worldPos, in _config);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 EvaluateSdfNormal(Vector3 worldPos) => HollowSphereGenerator.EvaluateSdfNormal(worldPos, in _config);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool EvaluateVoxelIsSolid(int wx, int wy, int wz) => HollowSphereGenerator.EvaluateVoxelIsSolid(in _config, wx, wy, wz);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel)
        {
            ComputeGravityAndUp(worldPos, _config.SphereCenter, fallbackUp, out gDir, out up, 1.0f);
            localGravityAccel = baseGravityAccel;
        }
    }

    public readonly struct PlanetoidSdfEvaluator : IRadialSdfEvaluator
    {
        private readonly PlanetoidConfig _config;

        public PlanetoidSdfEvaluator(in PlanetoidConfig config) => _config = config;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float EvaluateSdf(Vector3 worldPos) => PlanetoidGenerator.EvaluateSdf(worldPos, in _config);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 EvaluateSdfNormal(Vector3 worldPos) => PlanetoidGenerator.EvaluateSdfNormal(worldPos, in _config);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool EvaluateVoxelIsSolid(int wx, int wy, int wz) => PlanetoidGenerator.EvaluateVoxelIsSolid(in _config, wx, wy, wz);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel)
        {
            ComputeGravityAndUp(worldPos, _config.SphereCenter, fallbackUp, out gDir, out up, _config.GravitySign);
            localGravityAccel = baseGravityAccel;
        }
    }

    /// <summary>
    /// Value-type pure <see cref="FloatingPlanetoidField"/> SDF &amp; proximity multi-well gravity evaluator
    /// (independent of <see cref="HollowSphereConfig"/>). Zero heap allocations.
    /// </summary>
    public readonly struct PlanetoidFieldSdfEvaluator : IRadialSdfEvaluator
    {
        private readonly FloatingPlanetoidField _planetoids;

        public PlanetoidFieldSdfEvaluator(in FloatingPlanetoidField planetoids) => _planetoids = planetoids;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float EvaluateSdf(Vector3 worldPos) =>
            _planetoids.EvaluatePlanetoidSdf(worldPos, out _);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 EvaluateSdfNormal(Vector3 worldPos) =>
            _planetoids.EvaluatePlanetoidNormal(worldPos);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool EvaluateVoxelIsSolid(int wx, int wy, int wz) =>
            _planetoids.IsSolidPlanetoidVoxel(wx, wy, wz);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel)
        {
            _planetoids.EvaluateGravity(worldPos, out gDir, out localGravityAccel, out _, baseGravityAccel);
            if (!IsFinite(gDir) || gDir.LengthSquared() < 1e-8f)
            {
                ComputeGravityAndUp(worldPos, _planetoids.HollowCenter, fallbackUp, out gDir, out up, 1.0f);
                return;
            }
            up = -gDir;
        }
    }

    /// <summary>
    /// Value-type composite SDF &amp; proximity multi-well gravity evaluator combining a Hollow Earth shell
    /// with <see cref="FloatingPlanetoidField"/>. Zero heap allocations.
    /// </summary>
    public readonly struct CompositeHollowEarthSdfEvaluator : IRadialSdfEvaluator
    {
        private readonly HollowSphereConfig _hollowConfig;
        private readonly FloatingPlanetoidField _planetoids;

        public CompositeHollowEarthSdfEvaluator(
            in HollowSphereConfig hollowConfig,
            in FloatingPlanetoidField planetoids)
        {
            _hollowConfig = hollowConfig;
            _planetoids = planetoids;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float EvaluateSdf(Vector3 worldPos) =>
            _planetoids.EvaluateCompositeSdf(worldPos, in _hollowConfig);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector3 EvaluateSdfNormal(Vector3 worldPos) =>
            _planetoids.EvaluateCompositeNormal(worldPos, in _hollowConfig);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool EvaluateVoxelIsSolid(int wx, int wy, int wz) =>
            _planetoids.EvaluateCompositeVoxelIsSolid(in _hollowConfig, wx, wy, wz);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EvaluateGravityAndUp(
            Vector3 worldPos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gDir,
            out Vector3 up,
            out float localGravityAccel)
        {
            _planetoids.EvaluateGravity(worldPos, out gDir, out localGravityAccel, out _, baseGravityAccel);
            if (!IsFinite(gDir) || gDir.LengthSquared() < 1e-8f)
            {
                ComputeGravityAndUp(worldPos, _hollowConfig.SphereCenter, fallbackUp, out gDir, out up, 1.0f);
                return;
            }
            up = -gDir;
        }
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) using smooth SDF /
    /// trilinear-isosurface collision (<see cref="HollowSphereGenerator.EvaluateSdf"/> blended with local
    /// <see cref="VoxelWorld"/> edits) and resolves the oriented capsule along the smooth surface normal
    /// <c>normalize(grad(SDF))</c> to eliminate 1x1x1 voxel stair-step jitter. Allocates 0 bytes.
    /// </summary>
    public static void StepSmooth(
        IVoxelVolume world,
        in HollowSphereConfig config,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new HollowSphereSdfEvaluator(in config);
        StepSmoothCore(world, in evaluator, floraField: null, ref body, in input, gravityAccel);
    }

    public static void StepSmooth(
        IVoxelVolume world,
        in HollowSphereConfig config,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new HollowSphereSdfEvaluator(in config);
        StepSmoothCore(world, in evaluator, floraField, ref body, in input, gravityAccel);
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) on a spherical portal planetoid
    /// (<see cref="PlanetoidGenerator.EvaluateSdf"/> blended with local <see cref="VoxelWorld"/> edits,
    /// <c>GravitySign = -1.0f</c> inward). Allocates 0 bytes.
    /// </summary>
    public static void StepSmooth(
        IVoxelVolume world,
        in PlanetoidConfig config,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new PlanetoidSdfEvaluator(in config);
        StepSmoothCore(world, in evaluator, floraField: null, ref body, in input, gravityAccel);
    }

    public static void StepSmooth(
        IVoxelVolume world,
        in PlanetoidConfig config,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new PlanetoidSdfEvaluator(in config);
        StepSmoothCore(world, in evaluator, floraField, ref body, in input, gravityAccel);
    }

    /// <summary>
    /// Advances <paramref name="body"/> by one fixed 60Hz tick (<see cref="Dt"/>) inside a composite Hollow Earth
    /// + floating spherical planetoids world with smooth proximity gravity takeover. Allocates 0 bytes.
    /// </summary>
    public static void StepSmooth(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new CompositeHollowEarthSdfEvaluator(in hollowConfig, in planetoids);
        StepSmoothCore(world, in evaluator, floraField: null, ref body, in input, gravityAccel);
    }

    public static void StepSmooth(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel = DefaultGravityAccel)
    {
        var evaluator = new CompositeHollowEarthSdfEvaluator(in hollowConfig, in planetoids);
        StepSmoothCore(world, in evaluator, floraField, ref body, in input, gravityAccel);
    }

    private static void StepSmoothCore<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        RadialFloraField? floraField,
        ref RadialBodyState body,
        in RadialInput input,
        float gravityAccel)
        where TSdf : struct, IRadialSdfEvaluator
    {
        ArgumentNullException.ThrowIfNull(world);

        float radius = body.Radius > 0.05f ? body.Radius : DefaultRadius;
        float height = body.Height >= (radius * 2.0f) + 0.05f ? body.Height : DefaultHeight;
        float stepHeight = body.StepHeight >= 0.0f ? body.StepHeight : StepHeight;
        body.Radius = radius;
        body.Height = height;
        body.StepHeight = stepHeight;

        Vector3 pos = body.Position;
        sdfEvaluator.EvaluateGravityAndUp(pos, body.Up, gravityAccel, out Vector3 gDir, out Vector3 up, out float localGravityAccel);
        UpdateTangentFrame(up, body.Up, body.Forward, out Vector3 forward, out Vector3 right);

        bool wasGrounded = body.IsGrounded;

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
        bool inWater = IsCapsuleInWater(world, pos, up, height);
        if (inWater)
        {
            if (input.Jump)
            {
                vUp = MathF.Max(vUp, 4.2f);
            }
            vUp = (vUp * 0.90f) - (localGravityAccel * 0.15f * Dt);
            tangentVel *= 0.72f;
        }
        else
        {
            if (jumped)
            {
                vUp = input.JumpSpeed;
            }

            vUp -= localGravityAccel * Dt;
        }

        float term = MathF.Abs(input.TerminalVelocity);
        vUp = Math.Clamp(vUp, -term, term);

        bool isGrounded = false;
        bool hitCeiling = false;
        bool hitWall = false;
        bool steppedUp = false;
        Vector3 contactNormal = up;

        ReadOnlySpan<RadialTreeInstance> floraTrees = floraField != null
            ? floraField.AllTrees
            : ReadOnlySpan<RadialTreeInstance>.Empty;
        Span<int> nearbyFloraBuf = stackalloc int[32];
        float floraQueryPad = (MathF.Abs(vUp) * Dt) + (input.MoveSpeed * Dt) + stepHeight + 2.0f;
        int nearbyFloraCount = floraTrees.IsEmpty
            ? 0
            : GatherNearbyCollidableFlora(floraTrees, pos, height, radius, floraQueryPad, nearbyFloraBuf);
        ReadOnlySpan<int> nearbyFlora = nearbyFloraBuf.Slice(0, nearbyFloraCount);

        // --- Phase 1: Swept radial motion along local (up / +gDir) ---
        float dUp = vUp * Dt;
        float maxSubDist = MathF.Max(0.05f, radius * 0.45f);
        int radialSubSteps = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(dUp) / maxSubDist));
        float subUp = dUp / radialSubSteps;

        for (int s = 0; s < radialSubSteps; s++)
        {
            pos += up * subUp;
            ResolveSmoothCapsuleOverlaps(
                world,
                in sdfEvaluator,
                floraTrees,
                nearbyFlora,
                ref pos,
                up,
                radius,
                height,
                out bool stepGrounded,
                out bool stepCeiling,
                out _,
                out Vector3 stepNormal);

            if (stepGrounded && subUp <= 0.0f)
            {
                isGrounded = true;
                contactNormal = stepNormal;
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

        // Pre-tangential gentle ground snap probe for continuous curved-shell contact.
        if (wasGrounded && !jumped && !isGrounded && vUp <= 0.0f)
        {
            if (TrySnapRadiallyToSmoothGround(world, in sdfEvaluator, ref pos, up, gDir, radius, GroundSnapProbeDist, out Vector3 probeNormal))
            {
                isGrounded = true;
                contactNormal = probeNormal;
                vUp = 0.0f;
            }
        }

        // --- Phase 2: Swept tangential motion along smooth SDF surface ---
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
                Vector3 stepDelta = subDelta;
                if ((wasGrounded || isGrounded) && Vector3.Dot(contactNormal, up) >= GroundNormalThreshold)
                {
                    Vector3 slopeProjected = subDelta - (contactNormal * Vector3.Dot(subDelta, contactNormal));
                    float projSq = slopeProjected.LengthSquared();
                    if (projSq > 1e-12f)
                    {
                        stepDelta = slopeProjected * (subDeltaLen / MathF.Sqrt(projSq));
                    }
                }

                Vector3 directPos = pos + stepDelta;
                ResolveSmoothCapsuleOverlaps(
                    world,
                    in sdfEvaluator,
                    floraTrees,
                    nearbyFlora,
                    ref directPos,
                    up,
                    radius,
                    height,
                    out bool directGrounded,
                    out bool directCeiling,
                    out Vector3 directWallPush,
                    out Vector3 directNormal);

                if (directGrounded)
                {
                    isGrounded = true;
                    contactNormal = directNormal;
                }
                if (directCeiling)
                {
                    hitCeiling = true;
                }

                float directProgress = Vector3.Dot(directPos - pos, subDeltaDir);
                bool blocked = directProgress < (subDeltaLen * 0.85f) && directWallPush.LengthSquared() > 1e-8f;

                if (blocked && (wasGrounded || isGrounded) && stepHeight > 0.0f)
                {
                    if (TrySmoothStepUp(
                        world,
                        in sdfEvaluator,
                        floraTrees,
                        nearbyFlora,
                        pos,
                        stepDelta,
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
                        out bool steppedGrounded,
                        out Vector3 steppedNormal))
                    {
                        pos = steppedPos;
                        steppedUp = true;
                        if (steppedGrounded)
                        {
                            isGrounded = true;
                            contactNormal = steppedNormal;
                        }
                        continue;
                    }
                }

                pos = directPos;
                if (blocked)
                {
                    hitWall = true;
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

            // Post-tangential downhill surface follow: only when tangential step lifted feet slightly off a descending slope.
            if (wasGrounded && !isGrounded && !jumped && vUp <= 0.0f)
            {
                const float downhillProbeDist = 0.16f;
                if (TrySnapRadiallyToSmoothGround(world, in sdfEvaluator, ref pos, up, gDir, radius, downhillProbeDist, out Vector3 probeNormal))
                {
                    isGrounded = true;
                    contactNormal = probeNormal;
                    vUp = 0.0f;
                }
            }
        }

        // Recompute frame at updated position so body.Up/Forward/Right match final radial position.
        sdfEvaluator.EvaluateGravityAndUp(pos, up, gravityAccel, out _, out Vector3 finalUp, out _);
        UpdateTangentFrame(finalUp, up, forward, out Vector3 finalForward, out Vector3 finalRight);

        if (isGrounded)
        {
            tangentVel -= finalUp * Vector3.Dot(tangentVel, finalUp);
            if (vUp < 0.0f)
            {
                vUp = 0.0f;
            }
            body.Velocity = tangentVel + (finalUp * vUp);
        }
        else
        {
            contactNormal = finalUp;
            body.Velocity = tangentVel + (up * vUp);
        }

        body.Position = pos;
        body.Up = finalUp;
        body.Forward = finalForward;
        body.Right = finalRight;
        body.SurfaceNormal = contactNormal;

        RadialCollisionFlags flags = RadialCollisionFlags.None;
        if (isGrounded) flags |= RadialCollisionFlags.Grounded;
        if (hitCeiling) flags |= RadialCollisionFlags.Ceiling;
        if (hitWall) flags |= RadialCollisionFlags.Wall;
        if (steppedUp) flags |= RadialCollisionFlags.SteppedUp;
        if (inWater) flags |= RadialCollisionFlags.InWater;
        body.Flags = flags;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsCapsuleInWater(IVoxelVolume world, Vector3 feetPos, Vector3 up, float height)
    {
        for (int k = 0; k < 3; k++)
        {
            Vector3 probe = feetPos + (up * (0.2f + k * (height * 0.35f)));
            int wx = (int)MathF.Floor(probe.X);
            int wy = (int)MathF.Floor(probe.Y);
            int wz = (int)MathF.Floor(probe.Z);
            Voxel v = world.GetVoxel(wx, wy, wz);
            if (v.IsFluid && v.FluidVolume > 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Evaluates the continuous hybrid SDF (procedural <see cref="HollowSphereGenerator.EvaluateSdf"/> blended with
    /// local <paramref name="world"/> mined/placed voxel edits via trilinear interpolation) and smooth outward
    /// unit normal <c>normalize(grad(SDF))</c> at <paramref name="worldPos"/>. Allocates 0 bytes.
    /// </summary>
    public static void EvaluateSmoothSurfaceAt(
        IVoxelVolume world,
        in HollowSphereConfig config,
        Vector3 worldPos,
        out float sdf,
        out Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(world);
        var evaluator = new HollowSphereSdfEvaluator(in config);
        EvaluateHybridSdfAndNormal(world, in evaluator, worldPos, out sdf, out normal);
    }

    /// <summary>
    /// Evaluates the continuous hybrid SDF for a <see cref="PlanetoidConfig"/> blended with local
    /// <paramref name="world"/> voxel edits. Allocates 0 bytes.
    /// </summary>
    public static void EvaluateSmoothSurfaceAt(
        IVoxelVolume world,
        in PlanetoidConfig config,
        Vector3 worldPos,
        out float sdf,
        out Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(world);
        var evaluator = new PlanetoidSdfEvaluator(in config);
        EvaluateHybridSdfAndNormal(world, in evaluator, worldPos, out sdf, out normal);
    }

    /// <summary>
    /// Evaluates the continuous hybrid SDF for a composite Hollow Earth + floating planetoids field blended
    /// with local <paramref name="world"/> voxel edits. Allocates 0 bytes.
    /// </summary>
    public static void EvaluateSmoothSurfaceAt(
        IVoxelVolume world,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        Vector3 worldPos,
        out float sdf,
        out Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(world);
        var evaluator = new CompositeHollowEarthSdfEvaluator(in hollowConfig, in planetoids);
        EvaluateHybridSdfAndNormal(world, in evaluator, worldPos, out sdf, out normal);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDiscreteVoxelSolid<TSdf>(
        IVoxelVolume world,
        in TSdf fallbackEvaluator,
        bool useAnalyticalFallback,
        int vx,
        int vy,
        int vz)
        where TSdf : struct, IRadialSdfEvaluator
    {
        if (!useAnalyticalFallback)
        {
            return world.GetVoxel(vx, vy, vz).IsSolid;
        }

        if (world is VoxelWorld vw)
        {
            ChunkCoord cc = VoxelWorld.WorldToChunk(vx, vy, vz, out int lx, out int ly, out int lz);
            if (vw.TryGetChunk(cc, out VoxelChunk? chunk))
            {
                Voxel v = chunk.GetVoxel(lx, ly, lz);
                if (v.IsSolid)
                {
                    return true;
                }
                if (!chunk.IsAwaitingTerrain)
                {
                    return false;
                }
            }

            return fallbackEvaluator.EvaluateVoxelIsSolid(vx, vy, vz);
        }

        if (world.GetVoxel(vx, vy, vz).IsSolid)
        {
            return true;
        }

        return fallbackEvaluator.EvaluateVoxelIsSolid(vx, vy, vz);
    }

    private static bool TryRadialStepUp<TSdf>(
        IVoxelVolume world,
        in TSdf fallbackEvaluator,
        bool useAnalyticalFallback,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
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
        where TSdf : struct, IRadialSdfEvaluator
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
            ResolveCapsuleOverlaps(world, in fallbackEvaluator, useAnalyticalFallback, floraTrees, nearbyFlora, ref lifted, up, radius, height, out _, out bool liftCeiling, out _);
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
            if (OverlapsSolidVoxel(world, in fallbackEvaluator, useAnalyticalFallback, floraTrees, nearbyFlora, probePos, up, radius, height))
            {
                return false;
            }
        }

        // 2. Advance tangentially at the lifted elevation.
        lifted += subDelta;
        ResolveCapsuleOverlaps(world, in fallbackEvaluator, useAnalyticalFallback, floraTrees, nearbyFlora, ref lifted, up, radius, height, out bool advGrounded, out _, out _);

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
            if (!OverlapsSolidVoxel(world, in fallbackEvaluator, useAnalyticalFallback, floraTrees, nearbyFlora, next, up, radius, height))
            {
                lifted = next;
                continue;
            }

            float lo = 0.0f;
            float hi = dropInc;
            for (int b = 0; b < 5; b++)
            {
                float mid = 0.5f * (lo + hi);
                if (OverlapsSolidVoxel(world, in fallbackEvaluator, useAnalyticalFallback, floraTrees, nearbyFlora, lifted + (gDir * mid), up, radius, height))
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

    private static bool OverlapsSolidVoxel<TSdf>(
        IVoxelVolume world,
        in TSdf fallbackEvaluator,
        bool useAnalyticalFallback,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
        Vector3 pos,
        Vector3 up,
        float radius,
        float height)
        where TSdf : struct, IRadialSdfEvaluator
    {
        float segLen = MathF.Max(0.0f, height - (2.0f * radius));
        Vector3 segA = pos + (up * radius);
        Vector3 segB = segA + (up * segLen);

        if (!nearbyFlora.IsEmpty && OverlapsFloraColliders(floraTrees, nearbyFlora, segA, segB, radius))
        {
            return true;
        }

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
                    if (!IsDiscreteVoxelSolid(world, in fallbackEvaluator, useAnalyticalFallback, vx, vy, vz))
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

    private static void ResolveCapsuleOverlaps<TSdf>(
        IVoxelVolume world,
        in TSdf fallbackEvaluator,
        bool useAnalyticalFallback,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
        ref Vector3 pos,
        Vector3 up,
        float radius,
        float height,
        out bool hitGround,
        out bool hitCeiling,
        out Vector3 accumulatedWallPush)
        where TSdf : struct, IRadialSdfEvaluator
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
                        if (!IsDiscreteVoxelSolid(world, in fallbackEvaluator, useAnalyticalFallback, vx, vy, vz))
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

            if (!nearbyFlora.IsEmpty)
            {
                Vector3 dummyNormal = up;
                float floraPen = ResolveFloraCapsuleOverlaps(
                    floraTrees,
                    nearbyFlora,
                    ref pos,
                    up,
                    radius,
                    height,
                    ref hitGround,
                    ref hitCeiling,
                    ref accumulatedWallPush,
                    ref dummyNormal);
                if (floraPen > maxPenetration)
                {
                    maxPenetration = floraPen;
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

    private static bool TrySnapRadiallyToSmoothGround<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ref Vector3 pos,
        Vector3 up,
        Vector3 gDir,
        float radius,
        float maxProbeDist,
        out Vector3 groundNormal)
        where TSdf : struct, IRadialSdfEvaluator
    {
        Vector3 segA = pos + (up * radius);
        EvaluateHybridSdfAndNormal(world, in sdfEvaluator, segA, out float startSdf, out Vector3 startNormal);

        if (startSdf <= radius + 0.002f && Vector3.Dot(startNormal, up) >= GroundNormalThreshold)
        {
            groundNormal = startNormal;
            return true;
        }

        Vector3 probeSegA = segA + (gDir * maxProbeDist);
        EvaluateHybridSdfAndNormal(world, in sdfEvaluator, probeSegA, out float endSdf, out Vector3 endNormal);
        if (endSdf > radius || Vector3.Dot(endNormal, up) < GroundNormalThreshold)
        {
            groundNormal = up;
            return false;
        }

        float lo = 0.0f;
        float hi = maxProbeDist;
        for (int i = 0; i < 6; i++)
        {
            float mid = 0.5f * (lo + hi);
            EvaluateHybridSdfAndNormal(world, in sdfEvaluator, segA + (gDir * mid), out float midSdf, out _);
            if (midSdf > radius)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        pos += gDir * lo;
        EvaluateHybridSdfAndNormal(world, in sdfEvaluator, pos + (up * radius), out _, out groundNormal);
        if (Vector3.Dot(groundNormal, up) < GroundNormalThreshold)
        {
            groundNormal = endNormal;
        }
        return true;
    }

    private static bool TrySmoothStepUp<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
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
        out bool outGrounded,
        out Vector3 outNormal)
        where TSdf : struct, IRadialSdfEvaluator
    {
        outPos = startPos;
        outGrounded = false;
        outNormal = up;

        Vector3 lifted = startPos;
        int liftSteps = Math.Max(1, (int)MathF.Ceiling(stepHeight / maxSubDist));
        float liftInc = stepHeight / liftSteps;

        for (int i = 0; i < liftSteps; i++)
        {
            lifted += up * liftInc;
            ResolveSmoothCapsuleOverlaps(world, in sdfEvaluator, floraTrees, nearbyFlora, ref lifted, up, radius, height, out _, out bool liftCeiling, out _, out _);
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

        float probeDist = (radius * 2.0f) + subDeltaLen;
        for (int p = 1; p <= 3; p++)
        {
            Vector3 probePos = lifted + (subDeltaDir * (probeDist * (p / 3.0f)));
            if (OverlapsSmoothSurface(world, in sdfEvaluator, floraTrees, nearbyFlora, probePos, up, radius, height))
            {
                return false;
            }
        }

        lifted += subDelta;
        ResolveSmoothCapsuleOverlaps(world, in sdfEvaluator, floraTrees, nearbyFlora, ref lifted, up, radius, height, out bool advGrounded, out _, out _, out Vector3 advNormal);

        float liftedProgress = Vector3.Dot(lifted - startPos, subDeltaDir);
        if (liftedProgress <= directProgress + 1e-4f || liftedProgress < subDeltaLen * 0.35f)
        {
            return false;
        }

        float maxDrop = actualLift + 0.05f;
        int dropSteps = Math.Max(1, (int)MathF.Ceiling(maxDrop / maxSubDist));
        float dropInc = maxDrop / dropSteps;
        bool landed = advGrounded;
        Vector3 landedNormal = advNormal;

        for (int i = 0; i < dropSteps; i++)
        {
            Vector3 next = lifted + (gDir * dropInc);
            if (!OverlapsSmoothSurface(world, in sdfEvaluator, floraTrees, nearbyFlora, next, up, radius, height))
            {
                lifted = next;
                continue;
            }

            float lo = 0.0f;
            float hi = dropInc;
            for (int b = 0; b < 5; b++)
            {
                float mid = 0.5f * (lo + hi);
                if (OverlapsSmoothSurface(world, in sdfEvaluator, floraTrees, nearbyFlora, lifted + (gDir * mid), up, radius, height))
                {
                    hi = mid;
                }
                else
                {
                    lo = mid;
                }
            }

            lifted += gDir * lo;
            ResolveSmoothCapsuleOverlaps(world, in sdfEvaluator, floraTrees, nearbyFlora, ref lifted, up, radius, height, out bool snapGrounded, out _, out _, out Vector3 snapNormal);
            landed = snapGrounded || true;
            landedNormal = snapNormal;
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
        outNormal = landedNormal;
        return true;
    }

    private static bool OverlapsSmoothSurface<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
        Vector3 pos,
        Vector3 up,
        float radius,
        float height)
        where TSdf : struct, IRadialSdfEvaluator
    {
        float segLen = MathF.Max(0.0f, height - (2.0f * radius));
        Vector3 segA = pos + (up * radius);
        Vector3 segB = segA + (up * segLen);
        if (!nearbyFlora.IsEmpty && OverlapsFloraColliders(floraTrees, nearbyFlora, segA, segB, radius))
        {
            return true;
        }

        const int SampleCount = 4;

        for (int i = 0; i < SampleCount; i++)
        {
            float t = i / (float)(SampleCount - 1);
            Vector3 sampleCenter = segA + (up * (segLen * t));
            EvaluateHybridSdfAndNormal(world, in sdfEvaluator, sampleCenter, out float sdf, out _);
            if (sdf < radius - Skin)
            {
                return true;
            }
        }

        return false;
    }

    private static void ResolveSmoothCapsuleOverlaps<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ReadOnlySpan<RadialTreeInstance> floraTrees,
        ReadOnlySpan<int> nearbyFlora,
        ref Vector3 pos,
        Vector3 up,
        float radius,
        float height,
        out bool hitGround,
        out bool hitCeiling,
        out Vector3 accumulatedWallPush,
        out Vector3 dominantGroundNormal)
        where TSdf : struct, IRadialSdfEvaluator
    {
        hitGround = false;
        hitCeiling = false;
        accumulatedWallPush = Vector3.Zero;
        dominantGroundNormal = up;

        float segLen = MathF.Max(0.0f, height - (2.0f * radius));
        const int SampleCount = 4;
        const float ContactTolerance = 0.002f;

        for (int iter = 0; iter < OverlapSolverIterations; iter++)
        {
            Vector3 segA = pos + (up * radius);
            float maxPenetration = 0.0f;

            for (int i = 0; i < SampleCount; i++)
            {
                float t = i / (float)(SampleCount - 1);
                Vector3 sampleCenter = segA + (up * (segLen * t));
                EvaluateHybridSdfAndNormal(world, in sdfEvaluator, sampleCenter, out float sdf, out Vector3 normal);

                float pen = radius - sdf;
                if (pen > 1e-5f)
                {
                    if (pen > maxPenetration)
                    {
                        maxPenetration = pen;
                    }

                    Vector3 push = normal * pen;
                    pos += push;
                    segA += push;

                    float upDot = Vector3.Dot(normal, up);
                    if (upDot >= GroundNormalThreshold)
                    {
                        hitGround = true;
                        if (i == 0 || dominantGroundNormal == up)
                        {
                            dominantGroundNormal = normal;
                        }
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
                else if (i == 0 && sdf <= radius + ContactTolerance)
                {
                    float upDot = Vector3.Dot(normal, up);
                    if (upDot >= GroundNormalThreshold)
                    {
                        hitGround = true;
                        dominantGroundNormal = normal;
                    }
                }
            }

            if (!nearbyFlora.IsEmpty)
            {
                float floraPen = ResolveFloraCapsuleOverlaps(
                    floraTrees,
                    nearbyFlora,
                    ref pos,
                    up,
                    radius,
                    height,
                    ref hitGround,
                    ref hitCeiling,
                    ref accumulatedWallPush,
                    ref dominantGroundNormal);
                if (floraPen > maxPenetration)
                {
                    maxPenetration = floraPen;
                }
            }

            if (maxPenetration < 1e-5f)
            {
                break;
            }
        }
    }

    private static void EvaluateHybridSdfAndNormal<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        Vector3 p,
        out float sdf,
        out Vector3 normal)
        where TSdf : struct, IRadialSdfEvaluator
    {
        int vx0 = (int)MathF.Floor(p.X - 0.5f);
        int vy0 = (int)MathF.Floor(p.Y - 0.5f);
        int vz0 = (int)MathF.Floor(p.Z - 0.5f);

        Span<bool> edited = stackalloc bool[8];
        Span<bool> actualSolid = stackalloc bool[8];
        bool anyEdited = false;

        VoxelWorld? vw = world as VoxelWorld;

        for (int dz = 0; dz < 2; dz++)
        {
            int vz = vz0 + dz;
            for (int dy = 0; dy < 2; dy++)
            {
                int vy = vy0 + dy;
                for (int dx = 0; dx < 2; dx++)
                {
                    int vx = vx0 + dx;
                    int idx = (dz << 2) | (dy << 1) | dx;

                    bool hasVoxel = true;
                    Voxel actual = default;

                    if (vw != null)
                    {
                        ChunkCoord cc = VoxelWorld.WorldToChunk(vx, vy, vz, out int lx, out int ly, out int lz);
                        if (!vw.TryGetChunk(cc, out VoxelChunk? chunk))
                        {
                            hasVoxel = false;
                        }
                        else
                        {
                            actual = chunk.GetVoxel(lx, ly, lz);
                            if (chunk.IsAwaitingTerrain && !actual.IsSolid)
                            {
                                hasVoxel = false;
                            }
                        }
                    }
                    else
                    {
                        actual = world.GetVoxel(vx, vy, vz);
                    }

                    if (!hasVoxel)
                    {
                        edited[idx] = false;
                        actualSolid[idx] = false;
                        continue;
                    }

                    bool expectedSolid = sdfEvaluator.EvaluateVoxelIsSolid(vx, vy, vz);
                    bool solid = actual.IsSolid;
                    actualSolid[idx] = solid;
                    if (solid != expectedSolid)
                    {
                        edited[idx] = true;
                        anyEdited = true;
                    }
                    else
                    {
                        edited[idx] = false;
                    }
                }
            }
        }

        if (!anyEdited)
        {
            sdf = sdfEvaluator.EvaluateSdf(p);
            normal = sdfEvaluator.EvaluateSdfNormal(p);
            return;
        }

        Span<float> c = stackalloc float[8];
        for (int dz = 0; dz < 2; dz++)
        {
            float cz = vz0 + dz + 0.5f;
            for (int dy = 0; dy < 2; dy++)
            {
                float cy = vy0 + dy + 0.5f;
                for (int dx = 0; dx < 2; dx++)
                {
                    float cx = vx0 + dx + 0.5f;
                    int idx = (dz << 2) | (dy << 1) | dx;
                    float baseCorner = sdfEvaluator.EvaluateSdf(new Vector3(cx, cy, cz));
                    if (!edited[idx])
                    {
                        c[idx] = baseCorner;
                    }
                    else if (actualSolid[idx])
                    {
                        c[idx] = MathF.Min(baseCorner, -MathF.Max(0.75f, MathF.Abs(baseCorner)));
                    }
                    else
                    {
                        c[idx] = MathF.Max(baseCorner, MathF.Max(0.75f, MathF.Abs(baseCorner)));
                    }
                }
            }
        }

        float tx = p.X - (vx0 + 0.5f);
        float ty = p.Y - (vy0 + 0.5f);
        float tz = p.Z - (vz0 + 0.5f);
        float omx = 1.0f - tx;
        float omy = 1.0f - ty;
        float omz = 1.0f - tz;

        float d000 = c[0], d100 = c[1], d010 = c[2], d110 = c[3];
        float d001 = c[4], d101 = c[5], d011 = c[6], d111 = c[7];

        float x00 = (d000 * omx) + (d100 * tx);
        float x10 = (d010 * omx) + (d110 * tx);
        float x01 = (d001 * omx) + (d101 * tx);
        float x11 = (d011 * omx) + (d111 * tx);
        float y0 = (x00 * omy) + (x10 * ty);
        float y1 = (x01 * omy) + (x11 * ty);
        sdf = (y0 * omz) + (y1 * tz);

        float gx = ((d100 - d000) * omy * omz) +
                   ((d110 - d010) * ty * omz) +
                   ((d101 - d001) * omy * tz) +
                   ((d111 - d011) * ty * tz);

        float gy = ((d010 - d000) * omx * omz) +
                   ((d110 - d100) * tx * omz) +
                   ((d011 - d001) * omx * tz) +
                   ((d111 - d101) * tx * tz);

        float gz = ((d001 - d000) * omx * omy) +
                   ((d101 - d100) * tx * omy) +
                   ((d011 - d010) * omx * ty) +
                   ((d111 - d110) * tx * ty);

        Vector3 grad = new(gx, gy, gz);
        float lenSq = grad.LengthSquared();
        if (float.IsFinite(lenSq) && lenSq > 1e-10f)
        {
            normal = grad / MathF.Sqrt(lenSq);
        }
        else
        {
            normal = sdfEvaluator.EvaluateSdfNormal(p);
        }
    }

    /// <summary>
    /// Resolves solid physical capsule collisions against <see cref="RadialFloraField.AllTrees"/> trunks and
    /// giant mushroom stems/caps (excluding leaves, fern bushes, and creature legs). Allocates 0 bytes.
    /// </summary>
    public static void ResolveFloraCollisions(RadialFloraField? floraField, ref RadialBodyState body)
    {
        if (floraField == null || floraField.Count == 0)
        {
            return;
        }

        ReadOnlySpan<RadialTreeInstance> floraTrees = floraField.AllTrees;
        float radius = body.Radius > 0.05f ? body.Radius : DefaultRadius;
        float height = body.Height >= (radius * 2.0f) + 0.05f ? body.Height : DefaultHeight;
        Vector3 up = body.Up.LengthSquared() > 1e-6f ? Vector3.Normalize(body.Up) : -Vector3.UnitX;

        Span<int> nearbyBuf = stackalloc int[32];
        int nearbyCount = GatherNearbyCollidableFlora(floraTrees, body.Position, height, radius, 2.0f, nearbyBuf);
        if (nearbyCount == 0)
        {
            return;
        }

        ReadOnlySpan<int> nearby = nearbyBuf.Slice(0, nearbyCount);
        bool hitGround = body.IsGrounded;
        bool hitCeiling = body.HitCeiling;
        Vector3 wallPush = Vector3.Zero;
        Vector3 groundNormal = body.SurfaceNormal.LengthSquared() > 1e-6f ? body.SurfaceNormal : up;
        Vector3 pos = body.Position;

        for (int iter = 0; iter < OverlapSolverIterations; iter++)
        {
            float pen = ResolveFloraCapsuleOverlaps(
                floraTrees,
                nearby,
                ref pos,
                up,
                radius,
                height,
                ref hitGround,
                ref hitCeiling,
                ref wallPush,
                ref groundNormal);
            if (pen < 1e-5f)
            {
                break;
            }
        }

        body.Position = pos;
        body.SurfaceNormal = groundNormal;
        if (hitGround) body.Flags |= RadialCollisionFlags.Grounded;
        if (hitCeiling) body.Flags |= RadialCollisionFlags.Ceiling;
        if (wallPush.LengthSquared() > 1e-8f)
        {
            body.Flags |= RadialCollisionFlags.Wall;
            Vector3 pushHoriz = wallPush - (up * Vector3.Dot(wallPush, up));
            float pushSq = pushHoriz.LengthSquared();
            if (pushSq > 1e-8f)
            {
                Vector3 pushUnit = pushHoriz / MathF.Sqrt(pushSq);
                float intoWall = Vector3.Dot(body.Velocity, pushUnit);
                if (intoWall < 0.0f)
                {
                    body.Velocity -= pushUnit * intoWall;
                }
            }
        }
    }

    private static int GatherNearbyCollidableFlora(
        ReadOnlySpan<RadialTreeInstance> trees,
        Vector3 pos,
        float bodyHeight,
        float bodyRadius,
        float padding,
        Span<int> destination)
    {
        int written = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance tree = ref trees[i];
            if (tree.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                continue; // Exclude fern bushes and ground shrubs.
            }

            float radialExtent = tree.Archetype == RadialFloraArchetype.BioluminescentMushroom
                ? MathF.Max(tree.TrunkRadiusMeters, MathF.Min(2.2f, tree.CanopyRadiusMeters))
                : tree.TrunkRadiusMeters;
            float maxDist = tree.HeightMeters + radialExtent + bodyHeight + bodyRadius + padding;
            if (Vector3.DistanceSquared(pos, tree.RootPosition) <= maxDist * maxDist)
            {
                destination[written++] = i;
                if (written >= destination.Length)
                {
                    break;
                }
            }
        }
        return written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetCollidableTrunkGeometry(
        in RadialTreeInstance tree,
        Vector3 fallbackUp,
        out Vector3 trunkBase,
        out Vector3 trunkTop,
        out float trunkRadius,
        out bool hasMushroomCap,
        out Vector3 capMid,
        out float capRadius,
        out float capHalfHeight,
        out Vector3 treeUp)
    {
        float upLenSq = tree.UpDirection.LengthSquared();
        treeUp = upLenSq > 1e-6f ? tree.UpDirection / MathF.Sqrt(upLenSq) : fallbackUp;

        float trunkHeight;
        switch (tree.Archetype)
        {
            case RadialFloraArchetype.BioluminescentMushroom:
                trunkHeight = MathF.Max(0.8f, tree.HeightMeters * 0.78f);
                trunkRadius = MathF.Max(0.18f, tree.TrunkRadiusMeters);
                hasMushroomCap = true;
                capRadius = MathF.Min(2.2f, MathF.Max(0.6f, tree.CanopyRadiusMeters));
                float capThick = MathF.Max(0.35f, capRadius * 0.44f);
                capHalfHeight = capThick * 0.5f;
                capMid = tree.RootPosition + (treeUp * (trunkHeight + capHalfHeight));
                break;

            case RadialFloraArchetype.VolcanicBasaltVent:
            case RadialFloraArchetype.AmethystCrystalSpire:
                trunkHeight = MathF.Max(0.8f, tree.HeightMeters);
                trunkRadius = MathF.Max(0.25f, tree.TrunkRadiusMeters * 0.95f);
                hasMushroomCap = false;
                capMid = Vector3.Zero;
                capRadius = 0.0f;
                capHalfHeight = 0.0f;
                break;

            case RadialFloraArchetype.MesaSaguaroCactus:
                trunkHeight = MathF.Max(0.8f, tree.HeightMeters);
                trunkRadius = MathF.Max(0.22f, tree.TrunkRadiusMeters);
                hasMushroomCap = false;
                capMid = Vector3.Zero;
                capRadius = 0.0f;
                capHalfHeight = 0.0f;
                break;

            default:
                // Solid tree trunks only (canopy leaves are excluded).
                trunkHeight = MathF.Max(0.8f, tree.HeightMeters * 0.75f);
                trunkRadius = MathF.Max(0.20f, tree.TrunkRadiusMeters);
                hasMushroomCap = false;
                capMid = Vector3.Zero;
                capRadius = 0.0f;
                capHalfHeight = 0.0f;
                break;
        }

        trunkBase = tree.RootPosition - (treeUp * 0.5f);
        trunkTop = tree.RootPosition + (treeUp * trunkHeight);
    }

    private static bool OverlapsFloraColliders(
        ReadOnlySpan<RadialTreeInstance> trees,
        ReadOnlySpan<int> nearbyIndices,
        Vector3 segA,
        Vector3 segB,
        float radius)
    {
        for (int k = 0; k < nearbyIndices.Length; k++)
        {
            ref readonly RadialTreeInstance tree = ref trees[nearbyIndices[k]];
            GetCollidableTrunkGeometry(
                in tree,
                Vector3.UnitY,
                out Vector3 trunkBase,
                out Vector3 trunkTop,
                out float trunkRadius,
                out bool hasMushroomCap,
                out Vector3 capMid,
                out float capRadius,
                out float capHalfHeight,
                out Vector3 treeUp);

            ClosestPointsBetweenSegments(segA, segB, trunkBase, trunkTop, out Vector3 pBody, out Vector3 pTrunk);
            float minSep = radius + trunkRadius - Skin;
            if (Vector3.DistanceSquared(pBody, pTrunk) < minSep * minSep)
            {
                return true;
            }

            if (hasMushroomCap && ComputeCapsuleCylinderPush(segA, segB, radius, capMid, treeUp, capHalfHeight, capRadius, out _))
            {
                return true;
            }
        }
        return false;
    }

    private static float ResolveFloraCapsuleOverlaps(
        ReadOnlySpan<RadialTreeInstance> trees,
        ReadOnlySpan<int> nearbyIndices,
        ref Vector3 pos,
        Vector3 up,
        float radius,
        float height,
        ref bool hitGround,
        ref bool hitCeiling,
        ref Vector3 accumulatedWallPush,
        ref Vector3 dominantGroundNormal)
    {
        float segLen = MathF.Max(0.0f, height - (2.0f * radius));
        Vector3 segA = pos + (up * radius);
        Vector3 segB = segA + (up * segLen);
        float maxPenetration = 0.0f;

        for (int k = 0; k < nearbyIndices.Length; k++)
        {
            ref readonly RadialTreeInstance tree = ref trees[nearbyIndices[k]];
            GetCollidableTrunkGeometry(
                in tree,
                up,
                out Vector3 trunkBase,
                out Vector3 trunkTop,
                out float trunkRadius,
                out bool hasMushroomCap,
                out Vector3 capMid,
                out float capRadius,
                out float capHalfHeight,
                out Vector3 treeUp);

            // 1. Trunk / stem capsule collision
            ClosestPointsBetweenSegments(segA, segB, trunkBase, trunkTop, out Vector3 pBody, out Vector3 pTrunk);
            Vector3 diff = pBody - pTrunk;
            float distSq = diff.LengthSquared();
            float minSep = radius + trunkRadius;
            if (distSq < (minSep - Skin) * (minSep - Skin))
            {
                Vector3 pushDir;
                float dist;
                if (distSq > 1e-10f)
                {
                    dist = MathF.Sqrt(distSq);
                    pushDir = diff / dist;
                }
                else
                {
                    dist = 0.0f;
                    Vector3 refAxis = MathF.Abs(treeUp.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
                    Vector3 radialFallback = Vector3.Cross(refAxis, treeUp);
                    pushDir = radialFallback.LengthSquared() > 1e-8f ? Vector3.Normalize(radialFallback) : Vector3.UnitX;
                }

                float pen = minSep - dist;
                if (pen > maxPenetration)
                {
                    maxPenetration = pen;
                }

                Vector3 push = pushDir * pen;
                pos += push;
                segA += push;
                segB += push;

                float upDot = Vector3.Dot(pushDir, up);
                if (upDot >= GroundNormalThreshold)
                {
                    hitGround = true;
                    dominantGroundNormal = pushDir;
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

            // 2. Giant mushroom cap disc collision
            if (hasMushroomCap && ComputeCapsuleCylinderPush(segA, segB, radius, capMid, treeUp, capHalfHeight, capRadius, out Vector3 capPush))
            {
                float capPenSq = capPush.LengthSquared();
                if (capPenSq > 1e-12f)
                {
                    float capPen = MathF.Sqrt(capPenSq);
                    if (capPen > maxPenetration)
                    {
                        maxPenetration = capPen;
                    }

                    pos += capPush;
                    segA += capPush;
                    segB += capPush;

                    Vector3 capPushDir = capPush / capPen;
                    float upDot = Vector3.Dot(capPushDir, up);
                    if (upDot >= GroundNormalThreshold)
                    {
                        hitGround = true;
                        dominantGroundNormal = capPushDir;
                    }
                    else if (upDot <= CeilingNormalThreshold)
                    {
                        hitCeiling = true;
                    }
                    else
                    {
                        accumulatedWallPush += capPush;
                    }
                }
            }
        }

        return maxPenetration;
    }

    private static bool ComputeCapsuleCylinderPush(
        Vector3 segA,
        Vector3 segB,
        float capsuleRadius,
        Vector3 cylMid,
        Vector3 cylUp,
        float cylHalfHeight,
        float cylRadius,
        out Vector3 bestPush)
    {
        bestPush = Vector3.Zero;
        float bestPenSq = 0.0f;
        bool hit = false;

        Vector3 ab = segB - segA;
        // Include segment parameter closest to cylMid plane so capsule mid-span catches thin cap rims.
        float abLenSq = ab.LengthSquared();
        float tPlane = 0.5f;
        if (abLenSq > 1e-8f)
        {
            float abUp = Vector3.Dot(ab, cylUp);
            if (MathF.Abs(abUp) > 1e-5f)
            {
                tPlane = Math.Clamp(Vector3.Dot(cylMid - segA, cylUp) / abUp, 0.0f, 1.0f);
            }
        }

        Span<float> sampleTs = stackalloc float[4];
        sampleTs[0] = 0.0f;
        sampleTs[1] = 0.5f;
        sampleTs[2] = 1.0f;
        sampleTs[3] = tPlane;

        for (int i = 0; i < 4; i++)
        {
            Vector3 p = segA + (ab * sampleTs[i]);
            Vector3 d = p - cylMid;
            float ax = Vector3.Dot(d, cylUp);
            Vector3 radVec = d - (cylUp * ax);
            float radLenSq = radVec.LengthSquared();
            float radLen = radLenSq > 1e-10f ? MathF.Sqrt(radLenSq) : 0.0f;

            float axClamped = Math.Clamp(ax, -cylHalfHeight, cylHalfHeight);
            bool insideAxial = MathF.Abs(ax) <= cylHalfHeight;
            bool insideRadial = radLen <= cylRadius;

            Vector3 push;
            if (!insideAxial || !insideRadial)
            {
                Vector3 radClamped = radLen > cylRadius ? radVec * (cylRadius / radLen) : radVec;
                Vector3 q = cylMid + (cylUp * axClamped) + radClamped;
                Vector3 diff = p - q;
                float distSq = diff.LengthSquared();
                if (distSq >= (capsuleRadius - Skin) * (capsuleRadius - Skin))
                {
                    continue;
                }

                if (distSq > 1e-10f)
                {
                    float dist = MathF.Sqrt(distSq);
                    push = (diff / dist) * (capsuleRadius - dist);
                }
                else
                {
                    push = cylUp * capsuleRadius;
                }
            }
            else
            {
                float dTop = cylHalfHeight - ax;
                float dBot = ax + cylHalfHeight;
                float dRim = cylRadius - radLen;

                if (dTop <= dBot && dTop <= dRim)
                {
                    push = cylUp * (dTop + capsuleRadius);
                }
                else if (dBot <= dRim)
                {
                    push = -cylUp * (dBot + capsuleRadius);
                }
                else
                {
                    Vector3 radDir = radLen > 1e-6f ? radVec / radLen : Vector3.UnitX;
                    push = radDir * (dRim + capsuleRadius);
                }
            }

            float pSq = push.LengthSquared();
            if (pSq > bestPenSq)
            {
                bestPenSq = pSq;
                bestPush = push;
                hit = true;
            }
        }

        return hit;
    }

    private static void ClosestPointsBetweenSegments(
        Vector3 p1,
        Vector3 q1,
        Vector3 p2,
        Vector3 q2,
        out Vector3 c1,
        out Vector3 c2)
    {
        Vector3 d1 = q1 - p1;
        Vector3 d2 = q2 - p2;
        Vector3 r = p1 - p2;
        float a = Vector3.Dot(d1, d1);
        float e = Vector3.Dot(d2, d2);
        float f = Vector3.Dot(d2, r);

        float s, t;
        if (a <= 1e-8f && e <= 1e-8f)
        {
            c1 = p1;
            c2 = p2;
            return;
        }

        if (a <= 1e-8f)
        {
            s = 0.0f;
            t = Math.Clamp(f / e, 0.0f, 1.0f);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f)
            {
                t = 0.0f;
                s = Math.Clamp(-c / a, 0.0f, 1.0f);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = (a * e) - (b * b);
                s = denom != 0.0f ? Math.Clamp(((b * f) - (c * e)) / denom, 0.0f, 1.0f) : 0.0f;
                t = ((b * s) + f) / e;
                if (t < 0.0f)
                {
                    t = 0.0f;
                    s = Math.Clamp(-c / a, 0.0f, 1.0f);
                }
                else if (t > 1.0f)
                {
                    t = 1.0f;
                    s = Math.Clamp((b - c) / a, 0.0f, 1.0f);
                }
            }
        }

        c1 = p1 + (d1 * s);
        c2 = p2 + (d2 * t);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
