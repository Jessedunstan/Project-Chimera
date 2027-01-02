using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Combat;
using Chimera.Core.MathEngine.Thermodynamics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

public enum SpellCastKind : byte
{
    PyreBolt = 0,       // High HeatSlider (+440K) ember bolt
    RimeLance = 1,      // Cryogenic (-115K) frost lance + moisture condensation
    ConcussiveOrb = 2,  // High kinetic blast (+320K, 12 m/s shockwave, ground crater)
    CloudburstCall = 3, // Saturated water deluge bomb (+0.45m water depth)
    GaleSurge = 4,      // Aerodynamic wind wave (13 m/s horizontal gust, dust/ripple scours)
    AetherVault = 5     // 1-Minute Charged Super-Jump self-buff (60s, charge-on-hold, skyward blast on release, landing cushion)
}

/// <summary>
/// Unmanaged 1-minute Charged Super-Jump self-buff state (Aether-Vault).
/// Fixed 60Hz deterministic tracking; 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SuperJumpBuffState
{
    public const byte FlagActive = 1 << 0;
    public const byte FlagCharging = 1 << 1;
    public const byte FlagBoostedAirborne = 1 << 2;
    public const byte FlagLandingCushion = 1 << 3;

    public float RemainingSeconds;
    public float ChargeSeconds;
    public float ChargeRatio;
    public float LastLaunchSpeedMps;
    public float FallDamageMultiplier;
    public int RemainingTicks;
    public byte Flags;

    public readonly bool IsActive => (Flags & FlagActive) != 0;
    public readonly bool IsCharging => (Flags & FlagCharging) != 0;
    public readonly bool IsBoostedAirborne => (Flags & FlagBoostedAirborne) != 0;
    public readonly bool IsLandingCushionActive => (Flags & FlagLandingCushion) != 0;
}

/// <summary>
/// Per-tick evaluation output from <see cref="SuperJumpBuffEngine.Step"/>.
/// Tells locomotion controllers whether to suppress premature normal jump while charging,
/// when a charged skyward impulse fired, and the active <see cref="FallDamageMultiplier"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SuperJumpStepResult
{
    public bool ShouldLaunch;
    public bool SuppressNormalJump;
    public bool DidLandFromBoost;
    public float LaunchSpeedMps;
    public float ChargeRatio;
    public float FallDamageMultiplier;
    public Vector3 LaunchImpulseVelocity;
    public Vector3 UpDirection;
}

/// <summary>
/// Pure C# 60Hz Charged Super-Jump Self-Spell ("Aether-Vault") engine.
/// Supports both flat overworld (+Y up) and radial Hollow Earth (up = -Normalize(pos - radialCenter)).
/// Zero heap allocations.
/// </summary>
public static class SuperJumpBuffEngine
{
    public const float DefaultDurationSeconds = 60.0f;
    public const int DefaultDurationTicks = 3600;
    public const float DefaultChargeDurationSeconds = 1.25f;
    public const float DefaultMinJumpHeightMeters = 2.0f;
    public const float DefaultMaxJumpHeightMeters = 16.0f;
    public const float MaxSafeDescentSpeedMps = 11.5f;

    public static void Activate(ref SuperJumpBuffState state, float durationSeconds = DefaultDurationSeconds)
    {
        float safeDuration = Math.Clamp(durationSeconds, 0.1f, 600.0f);
        byte preservedAirborne = (byte)(state.Flags & SuperJumpBuffState.FlagBoostedAirborne);

        state.RemainingSeconds = safeDuration;
        state.RemainingTicks = Math.Max(1, (int)MathF.Round(safeDuration * 60.0f));
        state.ChargeSeconds = 0.0f;
        state.ChargeRatio = 0.0f;
        state.FallDamageMultiplier = 0.0f;
        state.Flags = (byte)(SuperJumpBuffState.FlagActive | SuperJumpBuffState.FlagLandingCushion | preservedAirborne);
    }

    public static void Clear(ref SuperJumpBuffState state)
    {
        state = new SuperJumpBuffState
        {
            FallDamageMultiplier = 1.0f
        };
    }

    public static Vector3 ComputeUpDirection(
        Vector3 position,
        bool useRadialGravity,
        Vector3 radialCenter,
        Vector3 fallbackUp = default)
    {
        if (!useRadialGravity)
        {
            return Vector3.UnitY;
        }

        // Hollow Earth gravity pulls outward toward shell: gDir = Normalize(pos - radialCenter).
        // Skyward up direction is -gDir = Normalize(radialCenter - pos).
        Vector3 inward = radialCenter - position;
        float lenSq = inward.LengthSquared();
        if (float.IsFinite(lenSq) && lenSq > 1e-8f)
        {
            return inward / MathF.Sqrt(lenSq);
        }

        float fbSq = fallbackUp.LengthSquared();
        return float.IsFinite(fbSq) && fbSq > 1e-8f
            ? fallbackUp / MathF.Sqrt(fbSq)
            : Vector3.UnitY;
    }

    public static float ComputeLaunchSpeed(float chargeRatio, float gravityAccelMps2, float baseJumpSpeedMps)
    {
        float safeGravity = Math.Clamp(float.IsFinite(gravityAccelMps2) ? gravityAccelMps2 : 9.81f, 1.0f, 80.0f);
        float safeBase = Math.Clamp(float.IsFinite(baseJumpSpeedMps) ? baseJumpSpeedMps : 7.0f, 1.0f, 40.0f);
        float c = Math.Clamp(float.IsFinite(chargeRatio) ? chargeRatio : 0.0f, 0.0f, 1.0f);

        float targetHeightM = DefaultMinJumpHeightMeters +
            (DefaultMaxJumpHeightMeters - DefaultMinJumpHeightMeters) * MathF.Pow(c, 1.25f);
        float kinematicSpeed = MathF.Sqrt(2.0f * safeGravity * targetHeightM);
        return MathF.Max(safeBase, kinematicSpeed);
    }

    public static SuperJumpStepResult Step(
        ref SuperJumpBuffState state,
        float dt,
        bool jumpHeld,
        bool isGrounded,
        Vector3 position,
        ref Vector3 velocity,
        float gravityAccelMps2,
        float baseJumpSpeedMps,
        bool useRadialGravity = false,
        Vector3 radialCenter = default)
    {
        float clampedDt = Math.Clamp(float.IsFinite(dt) ? dt : (1.0f / 60.0f), 0.0f, 0.1f);
        Vector3 upDir = ComputeUpDirection(position, useRadialGravity, radialCenter, Vector3.UnitY);

        bool wasActive = state.IsActive;
        bool wasCharging = state.IsCharging;
        bool wasBoostedAirborne = state.IsBoostedAirborne;

        var result = new SuperJumpStepResult
        {
            UpDirection = upDir,
            FallDamageMultiplier = 1.0f
        };

        if (wasActive)
        {
            if (isGrounded)
            {
                if (wasBoostedAirborne)
                {
                    state.Flags &= unchecked((byte)~SuperJumpBuffState.FlagBoostedAirborne);
                    result.DidLandFromBoost = true;
                }

                if (jumpHeld)
                {
                    state.Flags |= SuperJumpBuffState.FlagCharging;
                    state.ChargeSeconds = MathF.Min(DefaultChargeDurationSeconds, state.ChargeSeconds + clampedDt);
                    state.ChargeRatio = Math.Clamp(state.ChargeSeconds / DefaultChargeDurationSeconds, 0.0f, 1.0f);
                    result.SuppressNormalJump = true;
                    result.ChargeRatio = state.ChargeRatio;
                }
                else if (wasCharging)
                {
                    LaunchAlongUp(ref state, ref result, ref velocity, upDir, gravityAccelMps2, baseJumpSpeedMps);
                }
            }
            else
            {
                if (wasCharging && !jumpHeld)
                {
                    LaunchAlongUp(ref state, ref result, ref velocity, upDir, gravityAccelMps2, baseJumpSpeedMps);
                }
                else if (wasCharging && jumpHeld)
                {
                    result.SuppressNormalJump = true;
                    result.ChargeRatio = state.ChargeRatio;
                }
            }

            // Advance 60s (3600 fixed 60Hz ticks) duration
            if (clampedDt > 0.0f)
            {
                if (MathF.Abs(clampedDt - (1.0f / 60.0f)) < 1e-4f)
                {
                    state.RemainingTicks = Math.Max(0, state.RemainingTicks - 1);
                    state.RemainingSeconds = state.RemainingTicks * (1.0f / 60.0f);
                }
                else
                {
                    state.RemainingSeconds = MathF.Max(0.0f, state.RemainingSeconds - clampedDt);
                    if (state.RemainingSeconds < 1e-4f)
                    {
                        state.RemainingSeconds = 0.0f;
                    }
                    state.RemainingTicks = (int)MathF.Ceiling(state.RemainingSeconds * 60.0f);
                }

                if (state.RemainingSeconds <= 0.0f || state.RemainingTicks <= 0)
                {
                    state.RemainingSeconds = 0.0f;
                    state.RemainingTicks = 0;
                    state.ChargeSeconds = 0.0f;
                    state.ChargeRatio = 0.0f;
                    state.Flags &= unchecked((byte)~(SuperJumpBuffState.FlagActive | SuperJumpBuffState.FlagCharging));
                }
            }
        }
        else
        {
            if (wasCharging)
            {
                state.Flags &= unchecked((byte)~SuperJumpBuffState.FlagCharging);
                state.ChargeSeconds = 0.0f;
                state.ChargeRatio = 0.0f;
            }

            if (isGrounded && wasBoostedAirborne)
            {
                state.Flags &= unchecked((byte)~SuperJumpBuffState.FlagBoostedAirborne);
                result.DidLandFromBoost = true;
            }
        }

        bool cushionActive = state.IsActive || state.IsBoostedAirborne || result.DidLandFromBoost;
        if (cushionActive)
        {
            state.Flags |= SuperJumpBuffState.FlagLandingCushion;
            state.FallDamageMultiplier = 0.0f;
            result.FallDamageMultiplier = 0.0f;

            if (!isGrounded && !result.ShouldLaunch)
            {
                float vUp = Vector3.Dot(velocity, upDir);
                if (vUp < -MaxSafeDescentSpeedMps)
                {
                    float dampedUp = vUp + (-MaxSafeDescentSpeedMps - vUp) * MathF.Min(1.0f, clampedDt * 8.0f);
                    velocity += upDir * (dampedUp - vUp);
                }
            }
            else if (result.DidLandFromBoost)
            {
                float vUp = Vector3.Dot(velocity, upDir);
                if (vUp < 0.0f)
                {
                    velocity -= upDir * vUp;
                }
            }
        }
        else
        {
            state.Flags &= unchecked((byte)~SuperJumpBuffState.FlagLandingCushion);
            state.FallDamageMultiplier = 1.0f;
            result.FallDamageMultiplier = 1.0f;
        }

        return result;
    }

    private static void LaunchAlongUp(
        ref SuperJumpBuffState state,
        ref SuperJumpStepResult result,
        ref Vector3 velocity,
        Vector3 upDir,
        float gravityAccelMps2,
        float baseJumpSpeedMps)
    {
        float chargeRatio = state.ChargeRatio;
        float launchSpeed = ComputeLaunchSpeed(chargeRatio, gravityAccelMps2, baseJumpSpeedMps);
        float currentUp = Vector3.Dot(velocity, upDir);
        velocity += upDir * (launchSpeed - currentUp);

        state.LastLaunchSpeedMps = launchSpeed;
        state.ChargeSeconds = 0.0f;
        state.ChargeRatio = 0.0f;
        state.Flags &= unchecked((byte)~SuperJumpBuffState.FlagCharging);
        state.Flags |= SuperJumpBuffState.FlagBoostedAirborne;

        result.ShouldLaunch = true;
        result.SuppressNormalJump = true;
        result.LaunchSpeedMps = launchSpeed;
        result.ChargeRatio = chargeRatio;
        result.LaunchImpulseVelocity = upDir * launchSpeed;
    }
}

/// <summary>
/// Unmanaged real-time physical spell projectile state. Zero heap allocations.
/// Color and thermodynamic reactivity come directly from SpellPhysicsMath.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ActiveSpellProjectile
{
    public SpellCastKind Kind;
    public Vector3 Position;
    public Vector3 VelocityMs;
    public float RadiusMeters;
    public float DeltaTempK;
    public float DeltaWaterH;
    public float RadialBlastSpeedMs;
    public float ImpactDeformationD;
    public float CoreTemperatureK;
    public Vector4 ColorRgba;
    public float RemainingLifetimeS;
    public bool IsActive;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpellImpactEvent
{
    public SpellCastKind Kind;
    public Vector3 Position;
    public Vector3 VelocityMs;
    public float RadiusMeters;
    public float DeltaTempK;
    public float DeltaWaterH;
    public float RadialBlastSpeedMs;
    public float ImpactDeformationD;
    public bool HitSolid;
}

/// <summary>
/// Pure C# Core Physical Spell Engine:
/// Every heat/cold/blast/rain/wind command or cast launches a real ballistic spell entity
/// that sweeps trails through air, collides with solid voxels, and emits emergent FluidVfxImpulseGpu
/// packets (shared identically with both CPU and Vulkan GPU Compute fluid solvers).
/// </summary>
public sealed class PhysicalSpellEngine
{
    public const int MaxActiveProjectiles = 32;
    public const int MaxEmittedImpulsesPerTick = 32;
    public const int MaxSpellImpactEvents = 32;
    public const float BallisticGravityAccelMps2 = 1.4f;

    private readonly ActiveSpellProjectile[] _projectiles = new ActiveSpellProjectile[MaxActiveProjectiles];
    private readonly FluidVfxImpulseGpu[] _pendingImpulses = new FluidVfxImpulseGpu[MaxEmittedImpulsesPerTick];
    private readonly SpellImpactEvent[] _impactEvents = new SpellImpactEvent[MaxSpellImpactEvents];
    private int _pendingImpulseCount;
    private int _impactHead;
    private int _impactCount;
    private SuperJumpBuffState _heroSuperJumpBuff = new() { FallDamageMultiplier = 1.0f };

    public ReadOnlySpan<ActiveSpellProjectile> Projectiles => _projectiles;
    public ref readonly SuperJumpBuffState HeroSuperJumpBuff => ref _heroSuperJumpBuff;

    public void ActivateHeroSuperJump(float durationSeconds = SuperJumpBuffEngine.DefaultDurationSeconds)
    {
        SuperJumpBuffEngine.Activate(ref _heroSuperJumpBuff, durationSeconds);
    }

    public void ClearHeroSuperJump()
    {
        SuperJumpBuffEngine.Clear(ref _heroSuperJumpBuff);
    }

    public SuperJumpStepResult StepHeroSuperJump(
        float dt,
        bool jumpHeld,
        bool isGrounded,
        Vector3 position,
        ref Vector3 velocity,
        float gravityAccelMps2,
        float baseJumpSpeedMps,
        bool useRadialGravity = false,
        Vector3 radialCenter = default)
    {
        return SuperJumpBuffEngine.Step(
            ref _heroSuperJumpBuff,
            dt,
            jumpHeld,
            isGrounded,
            position,
            ref velocity,
            gravityAccelMps2,
            baseJumpSpeedMps,
            useRadialGravity,
            radialCenter);
    }

    public bool CastSpell(SpellCastKind kind, Vector3 origin, Vector3 aimDirection)
    {
        if (kind == SpellCastKind.AetherVault)
        {
            ActivateHeroSuperJump(SuperJumpBuffEngine.DefaultDurationSeconds);
            return true;
        }

        Vector3 dir = aimDirection.LengthSquared() > 1e-5f
            ? Vector3.Normalize(aimDirection)
            : new Vector3(0.0f, -0.15f, -1.0f);

        int freeIdx = -1;
        for (int i = 0; i < MaxActiveProjectiles; i++)
        {
            if (!_projectiles[i].IsActive)
            {
                freeIdx = i;
                break;
            }
        }
        if (freeIdx < 0) freeIdx = 0;

        float speed;
        float coreTempK;
        float deltaTempK;
        float deltaWaterH;
        float blastSpeed;
        float deform;
        float radius;

        switch (kind)
        {
            case SpellCastKind.PyreBolt:
                speed = 34.0f;
                coreTempK = 1450.0f;
                deltaTempK = 440.0f;
                deltaWaterH = 0.0f;
                blastSpeed = 4.5f;
                deform = 0.12f;
                radius = 3.8f;
                break;
            case SpellCastKind.RimeLance:
                speed = 38.0f;
                coreTempK = 140.0f;
                deltaTempK = -115.0f;
                deltaWaterH = 0.14f;
                blastSpeed = 0.6f;
                deform = 0.05f;
                radius = 3.8f;
                break;
            case SpellCastKind.ConcussiveOrb:
                speed = 28.0f;
                coreTempK = 980.0f;
                deltaTempK = 320.0f;
                deltaWaterH = 0.0f;
                blastSpeed = 12.0f;
                deform = 0.65f;
                radius = 4.8f;
                break;
            case SpellCastKind.CloudburstCall:
                speed = 30.0f;
                coreTempK = 282.0f;
                deltaTempK = -12.0f;
                deltaWaterH = 0.42f;
                blastSpeed = 2.8f;
                deform = 0.10f;
                radius = 4.5f;
                break;
            case SpellCastKind.GaleSurge:
            default:
                speed = 40.0f;
                coreTempK = 290.0f;
                deltaTempK = -6.0f;
                deltaWaterH = 0.0f;
                blastSpeed = 13.0f;
                deform = 0.18f;
                radius = 5.0f;
                break;
        }

        _projectiles[freeIdx] = new ActiveSpellProjectile
        {
            Kind = kind,
            Position = origin + dir * 0.65f,
            VelocityMs = dir * speed,
            RadiusMeters = radius,
            DeltaTempK = deltaTempK,
            DeltaWaterH = deltaWaterH,
            RadialBlastSpeedMs = blastSpeed,
            ImpactDeformationD = deform,
            CoreTemperatureK = coreTempK,
            ColorRgba = SpellPhysicsMath.MapTemperatureToParticleColor(coreTempK),
            RemainingLifetimeS = 2.6f,
            IsActive = true
        };
        return true;
    }

    /// <summary>
    /// Casts a spell evaluated via <see cref="OrbSpellcraftDisparityEngine"/> (REQ-ORB-04),
    /// applying <c>OrbSpellcraft</c> synergy or <c>NpcWizardSpell</c> <c>SpellcraftEfficiency</c> disparity directly to physical ballistic deltas.
    /// </summary>
    public bool CastOrbSpellcraft(in SpellcraftEvaluationResult eval, Vector3 origin, Vector3 aimDirection)
    {
        Vector3 dir = aimDirection.LengthSquared() > 1e-5f
            ? Vector3.Normalize(aimDirection)
            : new Vector3(0.0f, -0.15f, -1.0f);

        int freeIdx = -1;
        for (int i = 0; i < MaxActiveProjectiles; i++)
        {
            if (!_projectiles[i].IsActive)
            {
                freeIdx = i;
                break;
            }
        }
        if (freeIdx < 0) freeIdx = 0;

        float speed = 28.0f * Math.Clamp(eval.SpellcraftEfficiency, 0.45f, 2.5f);
        float coreTempK = Math.Clamp(293.15f + eval.EffectiveDeltaTempK * 2.2f, 50.0f, 3200.0f);
        float deform = eval.ResultingCastKind == SpellCastKind.ConcussiveOrb
            ? 0.65f * Math.Clamp(eval.CombinedPotencyMultiplier, 0.2f, 2.5f)
            : 0.12f * Math.Clamp(eval.CombinedPotencyMultiplier, 0.2f, 2.5f);

        _projectiles[freeIdx] = new ActiveSpellProjectile
        {
            Kind = eval.ResultingCastKind,
            Position = origin + dir * 0.65f,
            VelocityMs = dir * speed,
            RadiusMeters = Math.Clamp(eval.EffectiveRadiusMeters, 1.5f, 12.0f),
            DeltaTempK = eval.EffectiveDeltaTempK,
            DeltaWaterH = eval.EffectiveDeltaWaterH,
            RadialBlastSpeedMs = eval.EffectiveBlastSpeedMs,
            ImpactDeformationD = deform,
            CoreTemperatureK = coreTempK,
            ColorRgba = SpellPhysicsMath.MapTemperatureToParticleColor(coreTempK),
            RemainingLifetimeS = 2.6f,
            IsActive = true
        };
        return true;
    }

    public int Step(
        float dt,
        Func<int, int, int, bool>? isSolidVoxel,
        UnifiedFluidVfxFieldEngine? cpuField = null,
        bool useRadialGravity = false,
        Vector3 radialCenter = default)
    {
        return StepCore(dt, voxelVolume: null, isSolidVoxel, cpuField, useRadialGravity, radialCenter);
    }

    public int Step(
        float dt,
        IVoxelVolume? voxelVolume,
        UnifiedFluidVfxFieldEngine? cpuField = null,
        bool useRadialGravity = false,
        Vector3 radialCenter = default)
    {
        return StepCore(dt, voxelVolume, isSolidVoxel: null, cpuField, useRadialGravity, radialCenter);
    }

    private int StepCore(
        float dt,
        IVoxelVolume? voxelVolume,
        Func<int, int, int, bool>? isSolidVoxel,
        UnifiedFluidVfxFieldEngine? cpuField,
        bool useRadialGravity,
        Vector3 radialCenter)
    {
        float clampedDt = Math.Clamp(dt, 0.001f, 0.05f);
        int detonatedCount = 0;
        bool hasCollision = voxelVolume != null || isSolidVoxel != null;

        for (int i = 0; i < MaxActiveProjectiles; i++)
        {
            ref var p = ref _projectiles[i];
            if (!p.IsActive) continue;

            // Crisp ballistic arc gravity with 2x sub-stepping + swept segment check to prevent tunneling
            float subDt = clampedDt * 0.5f;
            bool hitSolid = false;
            for (int sub = 0; sub < 2; sub++)
            {
                Vector3 gravAccel;
                if (useRadialGravity)
                {
                    // Pull toward the outer Hollow Earth shell (away from radialCenter)
                    Vector3 radialOffset = p.Position - radialCenter;
                    float distSq = radialOffset.LengthSquared();
                    Vector3 gravDir = float.IsFinite(distSq) && distSq > 1e-8f
                        ? radialOffset / MathF.Sqrt(distSq)
                        : new Vector3(0.0f, -1.0f, 0.0f);
                    gravAccel = gravDir * BallisticGravityAccelMps2;
                }
                else
                {
                    gravAccel = new Vector3(0.0f, -BallisticGravityAccelMps2, 0.0f);
                }

                p.VelocityMs += gravAccel * subDt;
                Vector3 prevPos = p.Position;
                Vector3 nextPos = prevPos + p.VelocityMs * subDt;

                if (hasCollision)
                {
                    Vector3 seg = nextPos - prevPos;
                    float segLen = seg.Length();
                    int sampleCount = Math.Clamp((int)MathF.Ceiling(segLen / 0.40f), 1, 16);
                    for (int s = 1; s <= sampleCount; s++)
                    {
                        float t = s / (float)sampleCount;
                        Vector3 samplePos = prevPos + seg * t;
                        int vx = (int)MathF.Floor(samplePos.X);
                        int vy = (int)MathF.Floor(samplePos.Y);
                        int vz = (int)MathF.Floor(samplePos.Z);
                        bool solid = voxelVolume != null
                            ? voxelVolume.GetVoxel(vx, vy, vz).IsSolid
                            : isSolidVoxel!(vx, vy, vz);
                        if (solid)
                        {
                            p.Position = samplePos;
                            hitSolid = true;
                            break;
                        }
                    }
                    if (!hitSolid)
                    {
                        p.Position = nextPos;
                    }
                }
                else
                {
                    p.Position = nextPos;
                }

                if (hitSolid) break;
            }
            p.RemainingLifetimeS -= clampedDt;

            // Subtle wake over the surface directly beneath the flight path (zero crater deformation while airborne!)
            float wakeTemp = p.DeltaTempK * 0.06f;
            float wakeVel = p.Kind == SpellCastKind.GaleSurge ? 5.5f : 1.1f;
            EmitImpulse(p.Position.X, p.Position.Z, p.RadiusMeters * 0.48f, wakeTemp, p.DeltaWaterH * 0.03f, wakeVel, deltaSediment: 0.0f, deltaDeform: 0.0f, kind: 0.0f, cpuField);

            if (hitSolid || p.RemainingLifetimeS <= 0.0f)
            {
                detonatedCount++;
                EmitImpulse(p.Position.X, p.Position.Z, p.RadiusMeters, p.DeltaTempK, p.DeltaWaterH, p.RadialBlastSpeedMs, p.ImpactDeformationD > 0.25f ? 0.22f : 0.0f, p.ImpactDeformationD, 0.0f, cpuField);
                EnqueueImpactEvent(in p, hitSolid);
                p.IsActive = false;
            }
        }

        return detonatedCount;
    }

    public int DrainImpulses(Span<FluidVfxImpulseGpu> dest)
    {
        int count = Math.Min(_pendingImpulseCount, dest.Length);
        for (int i = 0; i < count; i++)
        {
            dest[i] = _pendingImpulses[i];
        }
        _pendingImpulseCount = 0;
        return count;
    }

    public bool TryDequeueSpellImpact(out SpellImpactEvent impact)
    {
        if (_impactCount <= 0)
        {
            impact = default;
            return false;
        }

        impact = _impactEvents[_impactHead];
        _impactHead = (_impactHead + 1) % MaxSpellImpactEvents;
        _impactCount--;
        return true;
    }

    private void EnqueueImpactEvent(in ActiveSpellProjectile p, bool hitSolid)
    {
        if (_impactCount == MaxSpellImpactEvents)
        {
            _impactHead = (_impactHead + 1) % MaxSpellImpactEvents;
            _impactCount--;
        }

        int tail = (_impactHead + _impactCount) % MaxSpellImpactEvents;
        _impactEvents[tail] = new SpellImpactEvent
        {
            Kind = p.Kind,
            Position = p.Position,
            VelocityMs = p.VelocityMs,
            RadiusMeters = p.RadiusMeters,
            DeltaTempK = p.DeltaTempK,
            DeltaWaterH = p.DeltaWaterH,
            RadialBlastSpeedMs = p.RadialBlastSpeedMs,
            ImpactDeformationD = p.ImpactDeformationD,
            HitSolid = hitSolid
        };
        _impactCount++;
    }

    private void EmitImpulse(
        float x,
        float z,
        float radiusOrArea,
        float deltaTempK,
        float deltaWaterH,
        float radialSpeedMs,
        float deltaSediment,
        float deltaDeform,
        float kind,
        UnifiedFluidVfxFieldEngine? cpuField)
    {
        cpuField?.InjectSliderImpulse(x, z, radiusOrArea, deltaTempK, deltaWaterH, radialSpeedMs, deltaSediment, deltaDeform);

        if (_pendingImpulseCount < MaxEmittedImpulsesPerTick)
        {
            _pendingImpulses[_pendingImpulseCount++] = new FluidVfxImpulseGpu
            {
                WorldX = x,
                WorldZ = z,
                RadiusOrArea = radiusOrArea,
                ForceOrDeltaH = deltaWaterH,
                DeltaTempK = deltaTempK,
                VelX = radialSpeedMs,
                VelZ = deltaDeform,
                Kind = kind
            };
        }
    }
}
