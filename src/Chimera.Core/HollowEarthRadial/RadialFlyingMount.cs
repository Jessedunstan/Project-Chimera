using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.HollowEarthRadial;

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
    public float ThrottleSpeed;
    public float BankAngleRad;
    public float PitchAngleRad;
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
    public const float SprintFlightSpeed = 34.0f;
    public const float MinCruiseGlideSpeed = 6.5f;
    public const float DefaultClimbSpeed = 14.0f;
    public const float DefaultMaxStamina = 100.0f;
    public const float MountRadius = 0.65f;
    public const float MountHeight = 1.60f;
    public const float RiderSeatOffsetUp = 0.45f;

    public const float PitchDeadzoneNormalized = 0.30f;
    public const float MaxCameraPitchRad = 88.0f * (MathF.PI / 180.0f);
    public const float MaxMountPitchRad = 65.0f * (MathF.PI / 180.0f);
    public const float MaxPitchSteerRateRadPerSec = 1.35f;
    public const float MaxBankAngleRad = 32.0f * (MathF.PI / 180.0f);
    public const float BankResponseRate = 7.5f;
    public const float MaxYawTurnRateRadPerSec = 1.45f;
    public const float ThrottleAccelRate = 18.0f;
    public const float ThrottleDecelRate = 20.0f;
    public const float SprintAccelRate = 24.0f;
    public const float SprintThresholdMoveSpeed = 5.4f;

    /// <summary>
    /// Computes signed proportional pitch steering input in <c>[-1, +1]</c> from normalized
    /// camera pitch <paramref name="pitchNorm"/> (<c>[-1, +1]</c>).
    /// Inside <c>±30%</c>, returns <c>0</c> so the rider can look slightly up/down freely;
    /// beyond <c>±30%</c>, scales smoothly as <c>sign * (abs - 0.30f) / 0.70f</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeExcessPitchInput(float pitchNorm)
    {
        if (!float.IsFinite(pitchNorm))
        {
            return 0.0f;
        }

        float clamped = Math.Clamp(pitchNorm, -1.0f, 1.0f);
        float abs = MathF.Abs(clamped);
        if (abs <= PitchDeadzoneNormalized)
        {
            return 0.0f;
        }

        float sign = clamped >= 0.0f ? 1.0f : -1.0f;
        return sign * ((abs - PitchDeadzoneNormalized) / (1.0f - PitchDeadzoneNormalized));
    }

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
                        ThrottleSpeed = 0.0f,
                        BankAngleRad = 0.0f,
                        PitchAngleRad = 0.0f,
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
    /// Implements soaring bank-and-pitch flight controls:
    /// <list type="bullet">
    /// <item>Free-look L/R in <paramref name="aimDirection"/> never steers mount yaw.</item>
    /// <item>Camera pitch relative to <c>mount.Up</c> outside <c>±30%</c> smoothly pitches the mount.</item>
    /// <item><paramref name="moveInput"/>.X banks (rolls) the mount and carves a coordinated horizontal turn.</item>
    /// <item><paramref name="moveInput"/>.Y accelerates (<c>W</c>) or decelerates (<c>S</c> down to <see cref="MinCruiseGlideSpeed"/>), while sprint boosts speed.</item>
    /// </list>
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
        where TSdf : struct, RadialGravityCollider.IRadialSdfEvaluator =>
        StepPlane(
            world,
            in sdfEvaluator,
            ref mount,
            moveInput,
            aimDirection,
            jumpAscend,
            crouchDescend,
            requestedMoveSpeed,
            sprintBoost: float.IsFinite(requestedMoveSpeed) && requestedMoveSpeed >= SprintThresholdMoveSpeed,
            explicitPitchNorm: null);

    /// <summary>
    /// Advances a summoned flying mount by one fixed 60Hz tick with explicit sprint boost
    /// and optional normalized camera pitch override (<c>[-1, +1]</c>). Allocates 0 bytes.
    /// </summary>
    public static void StepPlane<TSdf>(
        IVoxelVolume world,
        in TSdf sdfEvaluator,
        ref RadialFlyingMountState mount,
        Vector2 moveInput,
        Vector3 aimDirection,
        bool jumpAscend,
        bool crouchDescend,
        float requestedMoveSpeed = RadialInput.DefaultMoveSpeed,
        bool sprintBoost = false,
        float? explicitPitchNorm = null)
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
            // Hover calmly in place when dismounted, resetting flight bank/pitch/throttle and regenerating stamina.
            mount.Velocity *= MathF.Exp(-6.0f * dt);
            if (mount.Velocity.LengthSquared() < 1e-6f)
            {
                mount.Velocity = Vector3.Zero;
            }

            Vector3 hoverFwd = SanitizeTangent(oldForward, localGravityUp, Vector3.UnitX);
            mount.Up = localGravityUp;
            mount.Forward = hoverFwd;
            mount.ThrottleSpeed = 0.0f;
            mount.BankAngleRad = 0.0f;
            mount.PitchAngleRad = 0.0f;
            mount.Position += mount.Velocity * dt;
            ResolveMountTerrainCollision(world, in sdfEvaluator, ref mount);

            mount.Stamina = MathF.Min(DefaultMaxStamina, mount.Stamina + (18.0f * dt));
            mount.WingPhase = (mount.WingPhase + (dt * 6.5f)) % (MathF.PI * 2.0f);
            return;
        }

        // 1. Decompose current heading in the local gravity tangent frame (preserves curvature around sphere).
        Vector3 flatFwd = SanitizeTangent(oldForward, localGravityUp, Vector3.UnitZ);
        Vector3 unbankedRight = SanitizeUnit(Vector3.Cross(localGravityUp, flatFwd), Vector3.UnitX);

        float sinOldPitch = Math.Clamp(Vector3.Dot(oldForward, localGravityUp), -1.0f, 1.0f);
        float currentPitchRad = Math.Clamp(MathF.Asin(sinOldPitch), -MaxMountPitchRad, MaxMountPitchRad);

        // 2. Camera pitch > ±30% deadzone steers flight pitch; free-look L/R yaw NEVER steers mount heading.
        float pitchNorm;
        if (explicitPitchNorm.HasValue)
        {
            pitchNorm = float.IsFinite(explicitPitchNorm.Value)
                ? Math.Clamp(explicitPitchNorm.Value, -1.0f, 1.0f)
                : 0.0f;
        }
        else if (IsFinite(aimDirection) && aimDirection.LengthSquared() > 1e-6f)
        {
            Vector3 aimUnit = Vector3.Normalize(aimDirection);
            float sinCamPitch = Math.Clamp(Vector3.Dot(aimUnit, oldUp), -1.0f, 1.0f);
            float camPitchRad = MathF.Asin(sinCamPitch);
            pitchNorm = Math.Clamp(camPitchRad / MaxCameraPitchRad, -1.0f, 1.0f);
        }
        else
        {
            pitchNorm = 0.0f;
        }

        float pitchExcess = ComputeExcessPitchInput(pitchNorm);
        float newPitchRad = Math.Clamp(
            currentPitchRad + (pitchExcess * MaxPitchSteerRateRadPerSec * dt),
            -MaxMountPitchRad,
            MaxMountPitchRad);

        // 3. Sanitize WASD flight controls (A/D = bank + coordinated yaw turn; W/S = throttle; Shift = sprint boost).
        Vector2 safeMove = moveInput;
        if (!float.IsFinite(safeMove.X) || !float.IsFinite(safeMove.Y))
        {
            safeMove = Vector2.Zero;
        }

        float moveSq = safeMove.LengthSquared();
        if (moveSq > 1.0f)
        {
            safeMove /= MathF.Sqrt(moveSq);
            moveSq = 1.0f;
        }

        // Preserve full turn & throttle authority on unit-circle diagonals (e.g. holding W + D simultaneously).
        float diagScale = (moveSq > 0.98f && MathF.Abs(safeMove.X) > 0.05f && MathF.Abs(safeMove.Y) > 0.05f)
            ? (1.0f / MathF.Max(MathF.Abs(safeMove.X), MathF.Abs(safeMove.Y)))
            : 1.0f;
        float turnInput = Math.Clamp(safeMove.X * diagScale, -1.0f, 1.0f);
        float throttleInput = Math.Clamp(safeMove.Y * diagScale, -1.0f, 1.0f);

        float prevBankRad = float.IsFinite(mount.BankAngleRad)
            ? Math.Clamp(mount.BankAngleRad, -MaxBankAngleRad, MaxBankAngleRad)
            : 0.0f;
        float targetBankRad = turnInput * MaxBankAngleRad;
        float bankBlend = 1.0f - MathF.Exp(-BankResponseRate * dt);
        float newBankRad = prevBankRad + ((targetBankRad - prevBankRad) * bankBlend);
        if (MathF.Abs(turnInput) < 1e-4f && MathF.Abs(newBankRad) < 1e-4f)
        {
            newBankRad = 0.0f;
        }

        // Coordinated horizontal yaw turn proportional to bank angle.
        float turnAuthority = MaxBankAngleRad > 1e-5f ? (newBankRad / MaxBankAngleRad) : turnInput;
        float deltaYaw = MaxYawTurnRateRadPerSec * turnAuthority * dt;
        Vector3 newFlatFwd = (flatFwd * MathF.Cos(deltaYaw)) + (unbankedRight * MathF.Sin(deltaYaw));
        newFlatFwd = SanitizeTangent(newFlatFwd, localGravityUp, flatFwd);
        Vector3 newUnbankedRight = SanitizeUnit(Vector3.Cross(localGravityUp, newFlatFwd), unbankedRight);

        // Reconstruct 3D pitched forward and banked up vector.
        Vector3 newForward = Vector3.Normalize((newFlatFwd * MathF.Cos(newPitchRad)) + (localGravityUp * MathF.Sin(newPitchRad)));
        Vector3 baseUp = SanitizeTangent(localGravityUp, newForward, oldUp);
        Vector3 newUp = Vector3.Normalize((baseUp * MathF.Cos(newBankRad)) + (newUnbankedRight * MathF.Sin(newBankRad)));

        mount.Forward = newForward;
        mount.Up = newUp;
        mount.BankAngleRad = newBankRad;
        mount.PitchAngleRad = newPitchRad;

        // 4. Throttle & sprint boost (W accelerates, S decelerates to MinCruiseGlideSpeed, Shift engages sprint).
        bool isSprint = sprintBoost || (float.IsFinite(requestedMoveSpeed) && requestedMoveSpeed >= SprintThresholdMoveSpeed);
        float throttleSpeed = float.IsFinite(mount.ThrottleSpeed) && mount.ThrottleSpeed >= 0.0f
            ? mount.ThrottleSpeed
            : 0.0f;

        if (throttleInput < -0.05f)
        {
            // S: decelerate smoothly down to gentle minimum cruise glide speed (never stall to 0 or reverse).
            throttleSpeed = MathF.Max(
                MinCruiseGlideSpeed,
                throttleSpeed - (ThrottleDecelRate * MathF.Abs(throttleInput) * dt));
        }
        else if (isSprint)
        {
            // Shift: engage sprint boost up to SprintFlightSpeed.
            throttleSpeed = MathF.Min(
                SprintFlightSpeed,
                MathF.Max(throttleSpeed, MinCruiseGlideSpeed) + (SprintAccelRate * dt));
        }
        else if (throttleInput > 0.05f)
        {
            // W: accelerate forward throttle up to DefaultFlightSpeed (or bleed down from sprint if Shift released).
            if (throttleSpeed <= DefaultFlightSpeed)
            {
                throttleSpeed = MathF.Min(
                    DefaultFlightSpeed,
                    throttleSpeed + (ThrottleAccelRate * throttleInput * dt));
            }
            else
            {
                throttleSpeed = MathF.Max(
                    DefaultFlightSpeed,
                    throttleSpeed - (ThrottleDecelRate * 0.65f * dt));
            }
        }
        else
        {
            // Neutral W/S without Shift: smoothly reach at least MinCruiseGlideSpeed and bleed excess sprint boost.
            if (throttleSpeed < MinCruiseGlideSpeed)
            {
                throttleSpeed = MathF.Min(MinCruiseGlideSpeed, throttleSpeed + (ThrottleAccelRate * dt));
            }
            else if (throttleSpeed > DefaultFlightSpeed)
            {
                throttleSpeed = MathF.Max(DefaultFlightSpeed, throttleSpeed - (ThrottleDecelRate * 0.65f * dt));
            }
        }

        mount.ThrottleSpeed = throttleSpeed;

        // 5. Compute 3D flight velocity along mount.Forward plus optional Space/Ctrl vertical climb/descend assist.
        float climbInput = (jumpAscend ? 1.0f : 0.0f) - (crouchDescend ? 1.0f : 0.0f);
        Vector3 wishVel = (newForward * throttleSpeed) + (localGravityUp * (climbInput * DefaultClimbSpeed));

        float response = 1.0f - MathF.Exp(-12.0f * dt);
        Vector3 vel = Vector3.Lerp(mount.Velocity, wishVel, response);
        if (!IsFinite(vel))
        {
            vel = wishVel;
        }

        mount.Velocity = vel;

        // 6. Sub-stepped 3D integration & smooth SDF collision so we never tunnel into shell or planetoids.
        Vector3 delta = vel * dt;
        float dist = delta.Length();
        int subSteps = Math.Max(1, (int)MathF.Ceiling(dist / (MountRadius * 0.5f)));
        Vector3 subDelta = delta / subSteps;

        for (int s = 0; s < subSteps; s++)
        {
            mount.Position += subDelta;
            ResolveMountTerrainCollision(world, in sdfEvaluator, ref mount);
        }

        // 7. Stamina & WingPhase animation update.
        if (isSprint || jumpAscend)
        {
            float drain = (isSprint ? 3.5f : 0.0f) + (jumpAscend ? 2.5f : 0.0f);
            mount.Stamina = MathF.Max(0.0f, mount.Stamina - (drain * dt));
        }
        else
        {
            mount.Stamina = MathF.Min(DefaultMaxStamina, mount.Stamina + (10.0f * dt));
        }

        float flapFreq = isSprint ? 13.0f : (jumpAscend ? 11.5f : (throttleSpeed > MinCruiseGlideSpeed + 2.0f ? 9.0f : 6.5f));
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
