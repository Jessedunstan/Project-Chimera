using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;

namespace Chimera.Core.Macro.Siege;

/// <summary>
/// Deterministic 60Hz ballistics engine for heavy Dwarf Fortress siege engines (Catapults & Ballistas).
/// Implements parabolic trajectory, true aerodynamic drag via StrikerGeometry, continuous slider tension force,
/// piercing multi-target penetration, and explosive rock shrapnel dispersion upon rock fracture.
/// Zero heap allocations, pure unmanaged structs and System.Numerics.
/// </summary>
public static class DfSiegeBallisticsEngine
{
    public const float DeltaTime = 1.0f / 60.0f; // Fixed 60Hz discrete microTick interval

    /// <summary>
    /// Winds up a siege engine by 1 tick. Returns true if fully primed.
    /// </summary>
    public static bool Windup(ref DfSiegeEngineState engine)
    {
        if (!engine.IsLoaded || engine.IsPrimed) return engine.IsPrimed;

        engine.CurrentWindupTicks++;
        if (engine.CurrentWindupTicks >= engine.RequiredWindupTicks)
        {
            engine.IsPrimed = true;
        }
        return engine.IsPrimed;
    }

    /// <summary>
    /// Fires a primed siege engine, launching a projectile with tension-scaled velocity.
    /// </summary>
    public static bool Fire(
        ref DfSiegeEngineState engine,
        out DfSiegeProjectile projectile,
        uint projectileId,
        float tensionSliderVal = 0.5f)
    {
        if (!engine.IsPrimed || !engine.IsLoaded)
        {
            projectile = default;
            return false;
        }

        float tensionMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.SiegeEngineTensionForceSliderId, tensionSliderVal);

        Vector3 launchVelocity;
        Vector3 launchOrigin = engine.Position + new Vector3(0, 1.0f, 0);

        if (engine.Type == DfSiegeEngineType.Catapult)
        {
            // Catapult launches a high-arc parabolic lob (approx 40 deg elevation)
            Vector3 horizontalDir = Vector3.Normalize(new Vector3(engine.AimDirection.X, 0, engine.AimDirection.Z));
            float baseSpeed = 28.0f * tensionMult; // ~28 m/s base lob
            launchVelocity = (horizontalDir * MathF.Cos(0.70f) + Vector3.UnitY * MathF.Sin(0.70f)) * baseSpeed;
        }
        else // Ballista
        {
            // Ballista fires a high-velocity direct horizontal shot
            float baseSpeed = 55.0f * tensionMult; // ~55 m/s base spear speed
            launchVelocity = engine.AimDirection * baseSpeed;
        }

        projectile = new DfSiegeProjectile(
            projectileId: projectileId,
            type: engine.Type,
            materialId: engine.AmmoMaterialId,
            massKg: engine.AmmoMassKg,
            position: launchOrigin,
            velocity: launchVelocity
        );

        // Reset engine state
        engine.IsLoaded = false;
        engine.IsPrimed = false;
        engine.CurrentWindupTicks = 0;
        return true;
    }

    /// <summary>
    /// Steps active projectiles by 1 discrete 60Hz tick, applying gravity and aerodynamic ballistic drag.
    /// </summary>
    public static void Step(
        Span<DfSiegeProjectile> projectiles,
        float floorY = 0.0f,
        float gravity = 9.81f,
        float airDensity = 1.225f)
    {
        for (int i = 0; i < projectiles.Length; i++)
        {
            ref DfSiegeProjectile proj = ref projectiles[i];
            if (!proj.IsActive) continue;

            var striker = proj.ToStrikerGeometry();
            float speed = proj.Speed;
            Vector3 dragAccel = Vector3.Zero;

            if (speed > 1e-4f && striker.SectionalDensity > 1e-4f)
            {
                float dragMag = 0.5f * airDensity * (speed * speed) * (striker.BallisticDragCoefficient / striker.SectionalDensity);
                dragAccel = -Vector3.Normalize(proj.Velocity) * dragMag;
            }

            Vector3 totalAccel = dragAccel - new Vector3(0, gravity, 0);
            proj.Velocity += totalAccel * DeltaTime;
            proj.Position += proj.Velocity * DeltaTime;

            // Floor collision check
            if (proj.Position.Y <= floorY)
            {
                proj.Position.Y = floorY;
                proj.IsActive = false; // Impacts ground and halts
            }
        }
    }

    /// <summary>
    /// Simulates a ballista arrow piercing an entity in its trajectory.
    /// Deducts kinetic energy/velocity according to target resistance and slider drag loss.
    /// </summary>
    public static bool SimulatePiercing(
        ref DfSiegeProjectile projectile,
        float targetResistanceKg = 70.0f,
        float lossSliderVal = 0.5f)
    {
        if (!projectile.IsActive || projectile.Type != DfSiegeEngineType.Ballista)
        {
            return false;
        }

        // Loss fraction proportional to target mass vs projectile mass
        float speedDropFraction = Math.Clamp((targetResistanceKg / (targetResistanceKg + projectile.MassKg * 3.0f)) * 0.40f, 0.05f, 0.90f);

        projectile.Velocity *= (1.0f - speedDropFraction);
        projectile.PenetratedTargetsCount++;

        // If kinetic energy drops below lethal ballistic limit (approx 200 Joules), arrow stops
        if (projectile.KineticEnergyJoules < 200.0f)
        {
            projectile.IsActive = false;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Evaluates impact of an active siege projectile against a solid rock face:
    /// Unifies with UniversalKineticStrikerEngine. If tau >= ShearFracture, generates secondary shrapnel
    /// carrying residual kinetic energy into nearby pawn anatomy.
    /// </summary>
    public static int ImpactSolidRock(
        ref DfSiegeProjectile projectile,
        in DfMaterialTensor rockMaterial,
        in Vector3 impactNormal,
        Span<ShrapnelFragment> outFragments,
        Span<DfBodyPartAnatomy> nearbyPawnParts,
        ReadOnlySpan<Vector3> pawnPartPositions,
        Span<DfWoundOutcome> outWounds,
        out VoxelExcavationOutcome excavationOutcome)
    {
        var striker = projectile.ToStrikerGeometry();
        int woundCount = UniversalKineticStrikerEngine.EvaluateHighKineticRockImpactWithShrapnel(
            in striker,
            in rockMaterial,
            projectile.Position,
            impactNormal,
            outFragments,
            nearbyPawnParts,
            pawnPartPositions,
            outWounds,
            out excavationOutcome,
            sourceMaterialCode: projectile.MaterialId
        );

        // Projectile expends its forward momentum on impact and halts
        projectile.IsActive = false;
        return woundCount;
    }
}
