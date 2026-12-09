using System;
using System.Numerics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;
using Chimera.Core.Voxels;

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

        // Loss fraction proportional to target mass vs projectile mass, modulated by BallistaPiercingMomentumLossSliderId
        float lossMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.BallistaPiercingMomentumLossSliderId, lossSliderVal);
        float speedDropFraction = Math.Clamp((targetResistanceKg / (targetResistanceKg + projectile.MassKg * 3.0f)) * 0.40f * lossMult, 0.05f, 0.90f);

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

    /// <summary>
    /// Swept 60Hz world-coupled ballistics step: uses <see cref="VoxelRaycast.Cast"/> along (prevPos -> nextPos)
    /// so high-velocity ballista bolts never tunnel through walls, pierces live <see cref="DfBeastInstance"/>s,
    /// and craters <see cref="VoxelWorld"/> on high-energy catapult impacts. Zero steady-state GC allocation.
    /// </summary>
    public static void StepWorld(
        Span<DfSiegeProjectile> projectiles,
        VoxelWorld world,
        Span<DfBeastInstance> beasts,
        out int terrainImpacts,
        out int beastHits,
        float gravity = 9.81f,
        float airDensity = 1.225f,
        float piercingLossSliderVal = 0.5f)
    {
        terrainImpacts = 0;
        beastHits = 0;

        for (int i = 0; i < projectiles.Length; i++)
        {
            ref DfSiegeProjectile proj = ref projectiles[i];
            if (!proj.IsActive) continue;

            Vector3 prevPos = proj.Position;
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
            Vector3 nextPos = prevPos + proj.Velocity * DeltaTime;
            Vector3 stepVec = nextPos - prevPos;
            float stepLen = stepVec.Length();

            // 1. Swept segment-vs-beast piercing check
            if (stepLen > 1e-4f && beasts.Length > 0)
            {
                Vector3 segDir = stepVec / stepLen;
                for (int b = 0; b < beasts.Length; b++)
                {
                    ref var beast = ref beasts[b];
                    if (beast.IsAlive == 0) continue;

                    Vector3 beastCenter = beast.Position + new Vector3(0f, beast.BoundingRadiusMeters * 0.6f, 0f);
                    Vector3 toBeast = beastCenter - prevPos;
                    float projT = Math.Clamp(Vector3.Dot(toBeast, segDir), 0f, stepLen);
                    float distSq = (prevPos + segDir * projT - beastCenter).LengthSquared();
                    float hitR = beast.BoundingRadiusMeters + 0.35f;
                    bool enteredFromOutside = (prevPos - beastCenter).LengthSquared() > hitR * hitR;

                    if (enteredFromOutside && distSq <= hitR * hitR)
                    {
                        float strikeForceN = MathF.Max(1500f, proj.Momentum * 80.0f);
                        DfBeastSimulationEngine.ApplyKineticStrike(
                            ref beast,
                            strikeForceN,
                            proj.Type == DfSiegeEngineType.Ballista ? 15.0f : 1500.0f,
                            proj.Type == DfSiegeEngineType.Ballista ? 1.15f : 0.05f,
                            out _,
                            out _);
                        beastHits++;

                        if (proj.Type == DfSiegeEngineType.Ballista)
                        {
                            SimulatePiercing(ref proj, MathF.Min(600.0f, beast.Descriptor.MassKg * 0.1f), piercingLossSliderVal);
                            if (!proj.IsActive) break;
                        }
                        else
                        {
                            proj.IsActive = false;
                            break;
                        }
                    }
                }
            }

            if (!proj.IsActive) continue;

            // 2. Swept VoxelRaycast terrain collision (prevents wall tunneling)
            if (stepLen > 1e-4f && VoxelRaycast.Cast(world, prevPos, stepVec / stepLen, stepLen, out var hit))
            {
                proj.Position = prevPos + (stepVec / stepLen) * hit.Distance;
                terrainImpacts++;

                if (proj.Type == DfSiegeEngineType.Catapult && proj.KineticEnergyJoules > 4000.0f)
                {
                    int radius = proj.KineticEnergyJoules > 20000.0f ? 2 : 1;
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        for (int dz = -radius; dz <= radius; dz++)
                        {
                            for (int dx = -radius; dx <= radius; dx++)
                            {
                                if (dx * dx + dy * dy + dz * dz > radius * radius + 1) continue;
                                int vx = hit.VoxelX + dx;
                                int vy = hit.VoxelY + dy;
                                int vz = hit.VoxelZ + dz;
                                var v = world.GetVoxel(vx, vy, vz);
                                if (!v.IsSolid) continue;
                                float shearKPa = MaterialRegistry.TryGetProperties(v.Material, out var props) ? props.ShearFracture : 25000f;
                                if (proj.KineticEnergyJoules * 3.0f >= shearKPa)
                                {
                                    world.SetVoxel(vx, vy, vz, Voxel.Air);
                                }
                            }
                        }
                    }
                }

                proj.IsActive = false;
                continue;
            }

            proj.Position = nextPos;
        }
    }
}
