using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Combat;
using Chimera.Core.MathEngine.Thermodynamics;

namespace Chimera.Core.Physics;

public enum SpellCastKind : byte
{
    PyreBolt = 0,       // High HeatSlider (+440K) ember bolt
    RimeLance = 1,      // Cryogenic (-115K) frost lance + moisture condensation
    ConcussiveOrb = 2,  // High kinetic blast (+320K, 12 m/s shockwave, ground crater)
    CloudburstCall = 3, // Saturated water deluge bomb (+0.45m water depth)
    GaleSurge = 4       // Aerodynamic wind wave (13 m/s horizontal gust, dust/ripple scours)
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

    private readonly ActiveSpellProjectile[] _projectiles = new ActiveSpellProjectile[MaxActiveProjectiles];
    private readonly FluidVfxImpulseGpu[] _pendingImpulses = new FluidVfxImpulseGpu[MaxEmittedImpulsesPerTick];
    private readonly SpellImpactEvent[] _impactEvents = new SpellImpactEvent[MaxSpellImpactEvents];
    private int _pendingImpulseCount;
    private int _impactHead;
    private int _impactCount;

    public ReadOnlySpan<ActiveSpellProjectile> Projectiles => _projectiles;

    public bool CastSpell(SpellCastKind kind, Vector3 origin, Vector3 aimDirection)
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

    public int Step(float dt, Func<int, int, int, bool>? isSolidVoxel, UnifiedFluidVfxFieldEngine? cpuField = null)
    {
        float clampedDt = Math.Clamp(dt, 0.001f, 0.05f);
        int detonatedCount = 0;

        for (int i = 0; i < MaxActiveProjectiles; i++)
        {
            ref var p = ref _projectiles[i];
            if (!p.IsActive) continue;

            // Crisp ballistic arc gravity with 2x sub-stepping to prevent high-speed tunneling
            float subDt = clampedDt * 0.5f;
            bool hitSolid = false;
            for (int sub = 0; sub < 2; sub++)
            {
                p.VelocityMs.Y -= 1.4f * subDt;
                p.Position += p.VelocityMs * subDt;
                if (isSolidVoxel != null)
                {
                    int vx = (int)MathF.Floor(p.Position.X);
                    int vy = (int)MathF.Floor(p.Position.Y);
                    int vz = (int)MathF.Floor(p.Position.Z);
                    if (isSolidVoxel(vx, vy, vz))
                    {
                        hitSolid = true;
                        break;
                    }
                }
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
