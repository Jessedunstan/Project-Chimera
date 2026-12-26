using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.HollowEarthRadial;

/// <summary>
/// Unmanaged state for a summoned rideable flying mount (Cavern Wyvern / Sky Drake)
/// operating in 360-degree Hollow Earth and floating planetoid gravity frames.
/// Pure C# (<see cref="System.Numerics"/> only); zero heap references; 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RadialFlyingMountState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 Forward;
    public Vector3 Up;
    public float Stamina;
    public float WingPhase;
    private byte _isSummoned;
    private byte _isRidden;
    private ushort _reserved;

    public bool IsSummoned
    {
        readonly get => _isSummoned != 0;
        set => _isSummoned = value ? (byte)1 : (byte)0;
    }

    public bool IsRidden
    {
        readonly get => _isRidden != 0;
        set => _isRidden = value ? (byte)1 : (byte)0;
    }

    public readonly Vector3 Right
    {
        get
        {
            Vector3 r = Vector3.Cross(Up, Forward);
            float lenSq = r.LengthSquared();
            return (float.IsFinite(lenSq) && lenSq > 1e-8f) ? r / MathF.Sqrt(lenSq) : Vector3.UnitX;
        }
    }
}

/// <summary>
/// Pure C# 60Hz flight &amp; summon controller for the Rideable Flying Mount Spell
/// (Cavern Wyvern / Sky Drake). Traverses the 420m Hollow Earth cavity in full 3D
/// without falling and collides smoothly against composite SDF terrain. Allocates 0 bytes.
/// </summary>
public static class RadialFlyingMount
{
    public const float SummonDistanceMeters = 3.0f;
    public const float DefaultMaxMountDistance = 6.0f;
    public const float DefaultFlightSpeed = 24.0f;
    public const float DefaultClimbSpeed = 14.0f;
    public const float DefaultMaxStamina = 100.0f;
    public const float MountRadius = 0.65f;
    public const float MountHeight = 1.60f;
    public const float RiderSeatOffsetUp = 0.45f;

    /// <summary>
    /// Summons the flying mount ~3m ahead of the player with verified 2-block clearance,
    /// oriented to the player's local <c>(Up, Forward)</c> frame. Allocates 0 bytes.
    /// </summary>
    public static bool TrySummon<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        in RadialBodyState playerBody,
        Vector3 preferredForward,
        out RadialFlyingMountState mount)
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator
    {
        ArgumentNullException.ThrowIfNull(world);

        Vector3 up = SanitizeUnit(playerBody.Up, Vector3.UnitY);
        Vector3 fwd = playerBody.Forward;
        if (IsFinite(preferredForward) && preferredForward.LengthSquared() > 1e-6f)
        {
            Vector3 proj = preferredForward - (up * Vector3.Dot(preferredForward, up));
            if (proj.LengthSquared() > 1e-6f)
            {
                fwd = Vector3.Normalize(proj);
            }
        }
        fwd = SanitizeTangent(fwd, up, playerBody.Forward);
        Vector3 right = SanitizeUnit(Vector3.Cross(up, fwd), Vector3.UnitX);

        // Candidate radial offsets around 3m ahead in the player's tangent frame + slight radial lift options.
        ReadOnlySpan<float> angleOffsets = [0.0f, 0.5236f, -0.5236f, 1.0472f, -1.0472f, 1.5708f, -1.5708f, MathF.PI];
        ReadOnlySpan<float> liftOffsets = [0.35f, 0.85f, 1.35f, 0.0f];

        for (int li = 0; li < liftOffsets.Length; li++)
        {
            float lift = liftOffsets[li];
            for (int ai = 0; ai < angleOffsets.Length; ai++)
            {
                float ang = angleOffsets[ai];
                Vector3 dir = (fwd * MathF.Cos(ang)) + (right * MathF.Sin(ang));
                Vector3 candPos = playerBody.Position + (dir * SummonDistanceMeters) + (up * lift);

                if (HasTwoBlockClearance(world, in sdfEvaluator, candPos, up))
                {
                    Vector3 mountFwd = SanitizeTangent(fwd, up, dir);
                    mount = new RadialFlyingMountState
                    {
                        Position = candPos,
                        Velocity = Vector3.Zero,
                        Forward = mountFwd,
                        Up = up,
                        Stamina = DefaultMaxStamina,
                        WingPhase = 0.0f,
                        IsSummoned = true,
                        IsRidden = false
                    };
                    return true;
                }
            }
        }

        mount = default;
        return false;
    }

    /// <summary>
    /// Advances a summoned flying mount by one fixed 60Hz tick (<see cref="RadialGravityCollider.Dt"/>)
    /// using <see cref="IRadialSdfEvaluator"/> for smooth 3D SDF terrain collision and local gravity framing.
    /// Zero steady-state GC allocations.
    /// </summary>
    public static void Step<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ref RadialFlyingMountState mount,
        Vector2 moveInput,
        Vector3 aimDirection,
        bool jumpAscend,
        bool crouchDescend,
        float requestedMoveSpeed = RadialInput.DefaultMoveSpeed)
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator
    {
        ArgumentNullException.ThrowIfNull(world);

        if (!mount.IsSummoned)
        {
            return;
        }

        const float dt = RadialGravityCollider.Dt;

        sdfEvaluator.EvaluateGravityAndUp(
            mount.Position,
            mount.Up,
            RadialGravityCollider.DefaultGravityAccel,
            out _,
            out Vector3 localGravityUp,
            out _);

        localGravityUp = SanitizeUnit(localGravityUp, Vector3.UnitY);
        Vector3 oldForward = SanitizeUnit(mount.Forward, Vector3.UnitZ);
        Vector3 oldUp = SanitizeUnit(mount.Up, localGravityUp);

        // Ensure oldUp is orthogonal to oldForward.
        oldUp = SanitizeTangent(oldUp, oldForward, localGravityUp);

        if (!mount.IsRidden)
        {
            // Hover calmly in place when dismounted, regenerating stamina.
            mount.Velocity *= MathF.Exp(-6.0f * dt);
            if (mount.Velocity.LengthSquared() < 1e-6f)
            {
                mount.Velocity = Vector3.Zero;
            }

            Vector3 hoverFwd = SanitizeTangent(oldForward, localGravityUp, Vector3.UnitX);
            mount.Up = localGravityUp;
            mount.Forward = hoverFwd;
            mount.Position += mount.Velocity * dt;
            ResolveMountTerrainCollision(world, in sdfEvaluator, ref mount);

            mount.Stamina = MathF.Min(DefaultMaxStamina, mount.Stamina + (18.0f * dt));
            mount.WingPhase = (mount.WingPhase + (dt * 6.5f)) % (MathF.PI * 2.0f);
            return;
        }

        // 1. Orient 3D flight heading from aimDirection (if supplied) or parallel-transport in local gravity frame.
        Vector3 newForward = oldForward;
        Vector3 newUp = oldUp;

        if (IsFinite(aimDirection) && aimDirection.LengthSquared() > 1e-6f)
        {
            Vector3 targetFwd = Vector3.Normalize(aimDirection);
            float blend = 1.0f - MathF.Exp(-14.0f * dt);
            Vector3 blended = Vector3.Lerp(oldForward, targetFwd, blend);
            if (blended.LengthSquared() > 1e-6f)
            {
                newForward = Vector3.Normalize(blended);
            }
            else
            {
                newForward = targetFwd;
            }

            newUp = TransportUpBetweenForwards(oldForward, newForward, oldUp, localGravityUp);

            // Gently level roll toward localGravityUp when not pitching vertically near poles.
            float fwdDotGrav = MathF.Abs(Vector3.Dot(newForward, localGravityUp));
            if (fwdDotGrav < 0.95f)
            {
                Vector3 desiredRollUp = Vector3.Normalize(localGravityUp - (newForward * Vector3.Dot(localGravityUp, newForward)));
                Vector3 rollBlend = Vector3.Lerp(newUp, desiredRollUp, 1.0f - MathF.Exp(-5.0f * dt));
                if (rollBlend.LengthSquared() > 1e-6f)
                {
                    newUp = SanitizeTangent(rollBlend, newForward, desiredRollUp);
                }
            }
        }
        else
        {
            newUp = localGravityUp;
            newForward = SanitizeTangent(oldForward, newUp, Vector3.UnitX);
        }

        Vector3 right = SanitizeUnit(Vector3.Cross(newUp, newForward), Vector3.UnitX);
        mount.Forward = newForward;
        mount.Up = newUp;

        // 2. Compute 3D flight velocity (WASD + Jump ascend toward -gDir + Crouch descend toward +gDir).
        Vector2 safeMove = moveInput;
        if (!float.IsFinite(safeMove.X) || !float.IsFinite(safeMove.Y))
        {
            safeMove = Vector2.Zero;
        }
        float moveSq = safeMove.LengthSquared();
        if (moveSq > 1.0f)
        {
            safeMove /= MathF.Sqrt(moveSq);
        }

        float speedScale = (float.IsFinite(requestedMoveSpeed) && requestedMoveSpeed > 0.0f)
            ? Math.Clamp(requestedMoveSpeed / RadialInput.DefaultMoveSpeed, 0.25f, 3.0f)
            : 1.0f;

        float flightSpeed = DefaultFlightSpeed * speedScale;
        float climbSpeed = DefaultClimbSpeed * speedScale;

        float climbInput = (jumpAscend ? 1.0f : 0.0f) - (crouchDescend ? 1.0f : 0.0f);
        Vector3 wishVel =
            (newForward * (safeMove.Y * flightSpeed)) +
            (right * (safeMove.X * flightSpeed)) +
            (localGravityUp * (climbInput * climbSpeed));

        bool hasControlInput = moveSq > 1e-5f || MathF.Abs(climbInput) > 0.5f;
        float response = hasControlInput ? (1.0f - MathF.Exp(-10.0f * dt)) : (1.0f - MathF.Exp(-7.5f * dt));
        Vector3 vel = Vector3.Lerp(mount.Velocity, wishVel, response);
        if (!IsFinite(vel))
        {
            vel = wishVel;
        }
        if (!hasControlInput && vel.LengthSquared() < 1e-4f)
        {
            vel = Vector3.Zero;
        }

        mount.Velocity = vel;

        // 3. Sub-stepped 3D integration & smooth SDF collision so we never tunnel into shell or planetoids.
        Vector3 delta = vel * dt;
        float dist = delta.Length();
        int subSteps = Math.Max(1, (int)MathF.Ceiling(dist / (MountRadius * 0.5f)));
        Vector3 subDelta = delta / subSteps;

        for (int s = 0; s < subSteps; s++)
        {
            mount.Position += subDelta;
            ResolveMountTerrainCollision(world, in sdfEvaluator, ref mount);
        }

        // 4. Stamina & WingPhase animation update.
        if (jumpAscend)
        {
            mount.Stamina = MathF.Max(0.0f, mount.Stamina - (2.5f * dt));
        }
        else
        {
            mount.Stamina = MathF.Min(DefaultMaxStamina, mount.Stamina + (10.0f * dt));
        }

        float flapFreq = hasControlInput ? (jumpAscend ? 11.5f : 9.0f) : 6.5f;
        mount.WingPhase = (mount.WingPhase + (dt * flapFreq)) % (MathF.PI * 2.0f);
    }

    /// <summary>
    /// Ensures a 2-block outward clearance envelope around <paramref name="pos"/> along <paramref name="up"/>
    /// in both the active SDF and voxel world. Allocates 0 bytes.
    /// </summary>
    public static bool HasTwoBlockClearance<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        Vector3 pos,
        Vector3 up)
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator
    {
        if (!IsFinite(pos) || !IsFinite(up))
        {
            return false;
        }

        Vector3 unitUp = SanitizeUnit(up, Vector3.UnitY);

        // Check vertical 2-block column [0.0m .. 2.0m] along local up.
        ReadOnlySpan<float> heights = [0.25f, 0.75f, 1.25f, 1.75f, 2.15f];
        for (int i = 0; i < heights.Length; i++)
        {
            Vector3 probe = pos + (unitUp * heights[i]);
            float sdf = sdfEvaluator.EvaluateSdf(probe);
            if (!float.IsFinite(sdf) || sdf < MountRadius * 0.75f)
            {
                return false;
            }

            if (IsLoadedOrProceduralVoxelSolid(world, in sdfEvaluator, probe))
            {
                return false;
            }
        }

        return true;
    }

    private static void ResolveMountTerrainCollision<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ref RadialFlyingMountState mount)
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator
    {
        for (int iter = 0; iter < 3; iter++)
        {
            float sdf = sdfEvaluator.EvaluateSdf(mount.Position);
            float pen = MountRadius - sdf;
            if (pen <= 1e-4f)
            {
                break;
            }

            Vector3 normal = sdfEvaluator.EvaluateSdfNormal(mount.Position);
            if (!IsFinite(normal) || normal.LengthSquared() < 1e-6f)
            {
                normal = mount.Up;
            }
            else
            {
                normal = Vector3.Normalize(normal);
            }

            mount.Position += normal * pen;
            float vn = Vector3.Dot(mount.Velocity, normal);
            if (vn < 0.0f)
            {
                mount.Velocity -= normal * vn;
            }
        }

        // Also guard against player-placed solid voxels inside the mount sphere center.
        int vx = (int)MathF.Floor(mount.Position.X);
        int vy = (int)MathF.Floor(mount.Position.Y);
        int vz = (int)MathF.Floor(mount.Position.Z);
        if (IsLoadedOrProceduralVoxelSolid(world, in sdfEvaluator, mount.Position))
        {
            Vector3 normal = sdfEvaluator.EvaluateSdfNormal(mount.Position);
            if (!IsFinite(normal) || normal.LengthSquared() < 1e-6f)
            {
                normal = mount.Up;
            }
            mount.Position += Vector3.Normalize(normal) * 0.5f;
        }
        _ = vx;
        _ = vy;
        _ = vz;
    }

    private static bool IsLoadedOrProceduralVoxelSolid<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        Vector3 pos)
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator
    {
        int vx = (int)MathF.Floor(pos.X);
        int vy = (int)MathF.Floor(pos.Y);
        int vz = (int)MathF.Floor(pos.Z);

        if (world is VoxelWorld vw && vw.StreamsChunks)
        {
            ChunkCoord cc = VoxelWorld.WorldToChunk(vx, vy, vz, out int lx, out int ly, out int lz);
            if (vw.TryGetChunk(cc, out VoxelChunk? chunk))
            {
                return chunk.GetVoxel(lx, ly, lz).IsSolid;
            }

            return sdfEvaluator.EvaluateVoxelIsSolid(vx, vy, vz);
        }

        return world.GetVoxel(vx, vy, vz).IsSolid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 TransportUpBetweenForwards(
        Vector3 oldForward,
        Vector3 newForward,
        Vector3 oldUp,
        Vector3 fallbackUp)
    {
        float dot = Math.Clamp(Vector3.Dot(oldForward, newForward), -1.0f, 1.0f);
        Vector3 transported = oldUp;
        if (dot > -0.999f)
        {
            Vector3 axis = Vector3.Cross(oldForward, newForward);
            var q = new Quaternion(axis, 1.0f + dot);
            if (q.LengthSquared() > 1e-10f)
            {
                transported = Vector3.Transform(oldUp, Quaternion.Normalize(q));
            }
        }
        else
        {
            transported = -oldUp;
        }

        return SanitizeTangent(transported, newForward, fallbackUp);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeTangent(Vector3 candidate, Vector3 axis, Vector3 fallback)
    {
        Vector3 proj = IsFinite(candidate)
            ? candidate - (axis * Vector3.Dot(candidate, axis))
            : Vector3.Zero;

        float projSq = proj.LengthSquared();
        if (float.IsFinite(projSq) && projSq > 1e-6f)
        {
            return proj / MathF.Sqrt(projSq);
        }

        Vector3 fbProj = IsFinite(fallback)
            ? fallback - (axis * Vector3.Dot(fallback, axis))
            : Vector3.Zero;
        float fbSq = fbProj.LengthSquared();
        if (float.IsFinite(fbSq) && fbSq > 1e-6f)
        {
            return fbProj / MathF.Sqrt(fbSq);
        }

        float ax = MathF.Abs(axis.X);
        float ay = MathF.Abs(axis.Y);
        float az = MathF.Abs(axis.Z);
        Vector3 seed = (ax <= ay && ax <= az)
            ? Vector3.UnitX
            : (ay <= az ? Vector3.UnitY : Vector3.UnitZ);

        Vector3 ortho = seed - (axis * Vector3.Dot(seed, axis));
        return Vector3.Normalize(ortho);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeUnit(Vector3 v, Vector3 fallback)
    {
        if (IsFinite(v))
        {
            float sq = v.LengthSquared();
            if (sq > 1e-8f)
            {
                return v / MathF.Sqrt(sq);
            }
        }
        return fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
