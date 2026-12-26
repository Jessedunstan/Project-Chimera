using System;
using System.Numerics;
using Chimera.Core.Voxels;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Sliders;
using Chimera.Core.Genetics;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Ecology.Kinematics;

/// <summary>
/// State of a King Vulture's pneumatic harpoon.
/// </summary>
public struct VultureHarpoon
{
    public bool IsFired;
    public bool IsEmbedded;
    public Vector3 Position;
    public Vector3 Velocity;
    public ulong TetheredEntityId;
    public float CableLength;

    public VultureHarpoon(Vector3 pylonPosition)
    {
        IsFired = false;
        IsEmbedded = false;
        Position = pylonPosition;
        Velocity = Vector3.Zero;
        TetheredEntityId = 0;
        CableLength = 0.0f;
    }
}

/// <summary>
/// 3D Vulture Winged Aerodynamics, Detachable Mask and King Vulture Harpoon Winch Engine.
/// Direct 3D adaptation of Rain World's Vultures and King Vultures:
/// - Thoracic gas sac buoyancy levitation and periodic 1.5Hz flapping aerodynamic lift impulses.
/// - Detachable bone mask deflecting kinetic strikes until shear stress exceeds fracture threshold.
/// - Twin pneumatic harpoon projectiles with laser target lock and high-tension winch retraction.
/// Discrete 60Hz micro-ticks with ZERO steady-state heap allocations.
/// </summary>
public sealed class VultureKinematicsAndHarpoonEngine
{
    public const float TotalMassKg = 90.0f;
    public const float FlapFrequencyHz = 1.5f;
    public const float MaskFractureShearMpa = 120.0f;
    public const float HarpoonLaunchSpeed = 45.0f;
    public const float WinchReelSpeed = 5.5f;

    public Vector3 TorsoPosition { get; set; }
    public Vector3 HeadPosition { get; set; }
    public Vector3 LeftWingPosition { get; set; }
    public Vector3 RightWingPosition { get; set; }
    public Vector3 Velocity { get; set; }

    public bool HasMask { get; private set; } = true;
    public CreatureEcologyVitality Vitality = CreatureEcologyVitality.Create(0xF1170u, TrophicLevel.ApexPredator, isNocturnal: false);
    public CreatureSomaticState Somatic = CreatureSomaticState.Create(0xF1170u, isNocturnal: false, isCarnivore: true);
    public bool IsDeMasked => !HasMask;
    public float MaskIntegrityMpa { get; private set; } = MaskFractureShearMpa;
    public float WingFlapMultiplier { get; set; } = 1.0f;
    public float TotalConsumedBiomassKg => Somatic.TotalConsumedBiomassKg;

    public void ApplyGenome(in MultiSpeciesGenome genome)
    {
        Somatic.ApplyGenome(in genome);
        Vitality.BodyScale = Somatic.SizeScale;
        Vitality.MetabolicRate = Somatic.MetabolismScale;
    }

    public void ApplyGenome(in DwarfGenome genome)
    {
        Somatic.ApplyGenome(in genome);
        Vitality.BodyScale = Somatic.SizeScale;
        Vitality.MetabolicRate = Somatic.MetabolismScale;
    }

    public float DrainConsumedBiomassDeltaKg() => Somatic.DrainBiomassDeltaKg();

    // King Vulture Pneumatic Harpoons (Left pylon, Right pylon)
    public VultureHarpoon LeftHarpoon;
    public VultureHarpoon RightHarpoon;
    public float LaserLockTimerSeconds { get; private set; }
    public ulong LaserTargetEntityId { get; private set; }

    public VultureKinematicsAndHarpoonEngine(Vector3 spawnPosition)
    {
        TorsoPosition = spawnPosition;
        HeadPosition = spawnPosition + new Vector3(0, 0.4f, 0.8f);
        LeftWingPosition = spawnPosition + new Vector3(-1.8f, 0.2f, 0);
        RightWingPosition = spawnPosition + new Vector3(1.8f, 0.2f, 0);
        LeftHarpoon = new VultureHarpoon(LeftWingPosition);
        RightHarpoon = new VultureHarpoon(RightWingPosition);
    }

    /// <summary>
    /// Executes a discrete 60Hz aerodynamics and harpoon simulation step (backward-compatible overload).
    /// </summary>
    public void StepFlightSimulation(
        ulong microTickIndex,
        Vector3 desiredFlightDirection,
        float targetSpeed,
        float gravity = -9.81f,
        IVoxelVolume? voxelVolume = null)
    {
        StepFlightSimulation(microTickIndex, desiredFlightDirection, targetSpeed, gravity, voxelVolume, daylight01: 1.0f, foodWeb: null, preySpeciesId: null, preyMassKg: 25.0f);
    }

    /// <summary>
    /// Executes a discrete 60Hz aerodynamics and harpoon simulation step with diurnal roosting,
    /// somatic homeostasis, and real prey consumption upon harpoon winch retrieval.
    /// </summary>
    public void StepFlightSimulation(
        ulong microTickIndex,
        Vector3 desiredFlightDirection,
        float targetSpeed,
        float gravity,
        IVoxelVolume? voxelVolume,
        float daylight01,
        FoodWebEcosystem? foodWeb = null,
        string? preySpeciesId = null,
        float preyMassKg = 25.0f)
    {
        float dt = 1.0f / 60.0f;
        float timeSec = microTickIndex * dt;
        bool isExerting = desiredFlightDirection.LengthSquared() > 0.001f || LeftHarpoon.IsFired || RightHarpoon.IsFired;
        Somatic.StepSomatic(microTickIndex, dt, daylight01, isExerting, hasTarget: LeftHarpoon.IsFired || RightHarpoon.IsFired);
        Vitality.Step(dt, daylight01, isExerting);

        bool isRoosting = Somatic.BehaviorMode == CreatureBehaviorMode.Resting;
        float effectiveFlapMult = WingFlapMultiplier * (isRoosting ? 0.30f : (0.75f + 0.35f * Somatic.CircadianActivity01));

        // 1. Gas sac levitation: cancels 85% of downward gravity
        float levitationN = TotalMassKg * (-gravity) * 0.85f;
        Vector3 totalForce = new Vector3(0, TotalMassKg * gravity + levitationN, 0);

        // 2. Periodic aerodynamic wing flap impulse
        float flapPhase = MathF.Sin(2.0f * MathF.PI * FlapFrequencyHz * timeSec);
        if (flapPhase > 0)
        {
            float flapLiftN = TotalMassKg * 8.0f * flapPhase * effectiveFlapMult;
            totalForce += new Vector3(0, flapLiftN, 0);
        }

        // 3. Directional flight thrust
        float circadianSpeedMul = isRoosting ? 0.25f : (0.70f + 0.40f * Somatic.CircadianActivity01);
        float effectiveSpeed = targetSpeed * Somatic.SpeedScale * circadianSpeedMul;
        if (desiredFlightDirection.LengthSquared() > 0.001f)
        {
            Vector3 flightDir = Vector3.Normalize(desiredFlightDirection);
            Vector3 targetVel = flightDir * effectiveSpeed;
            Vector3 velError = targetVel - Velocity;
            totalForce += velError * (TotalMassKg * 4.0f);
        }

        // 4. Aerodynamic drag
        float speed = Velocity.Length();
        if (speed > 0.01f)
        {
            float aeroDrag = 0.5f * 1.225f * 0.45f * 2.5f * (speed * speed);
            totalForce -= Vector3.Normalize(Velocity) * aeroDrag;
        }

        // 5. Integrate velocity and position
        Vector3 accel = totalForce / TotalMassKg;
        Velocity += accel * dt;
        TorsoPosition += Velocity * dt;

        if (voxelVolume != null)
        {
            ResolveVultureVoxelCollision(voxelVolume);
        }

        // Sync auxiliary appendage transforms
        HeadPosition = TorsoPosition + new Vector3(0, 0.4f, 0.8f);
        LeftWingPosition = TorsoPosition + new Vector3(-1.8f, 0.2f + flapPhase * 0.4f, 0);
        RightWingPosition = TorsoPosition + new Vector3(1.8f, 0.2f + flapPhase * 0.4f, 0);

        // 6. Step active harpoons and consume winched prey
        StepHarpoon(ref LeftHarpoon, LeftWingPosition, dt, voxelVolume, microTickIndex, foodWeb, preySpeciesId, preyMassKg);
        StepHarpoon(ref RightHarpoon, RightWingPosition, dt, voxelVolume, microTickIndex, foodWeb, preySpeciesId, preyMassKg);

        Vitality.Hunger01 = Somatic.Hunger01;
        Vitality.Stamina01 = Somatic.Stamina01;
        Vitality.RestEnergy01 = 1.0f - Somatic.Fatigue01;
        Vitality.Fear01 = Somatic.Fear01;
    }

    private void ResolveVultureVoxelCollision(IVoxelVolume voxelVolume)
    {
        const float rx = 0.75f;
        const float ry = 0.55f;
        const float rz = 0.75f;
        Vector3 pos = TorsoPosition;
        Vector3 vel = Velocity;

        int minX = (int)MathF.Floor(pos.X - rx);
        int maxX = (int)MathF.Floor(pos.X + rx);
        int minY = (int)MathF.Floor(pos.Y - ry);
        int maxY = (int)MathF.Floor(pos.Y + ry);
        int minZ = (int)MathF.Floor(pos.Z - rz);
        int maxZ = (int)MathF.Floor(pos.Z + rz);

        for (int vy = minY; vy <= maxY; vy++)
        {
            for (int vz = minZ; vz <= maxZ; vz++)
            {
                for (int vx = minX; vx <= maxX; vx++)
                {
                    if (!voxelVolume.GetVoxel(vx, vy, vz).IsSolid) continue;

                    float closestX = Math.Clamp(pos.X, vx, vx + 1.0f);
                    float closestY = Math.Clamp(pos.Y, vy, vy + 1.0f);
                    float closestZ = Math.Clamp(pos.Z, vz, vz + 1.0f);

                    Vector3 diff = pos - new Vector3(closestX, closestY, closestZ);
                    Vector3 scaled = new Vector3(diff.X / rx, diff.Y / ry, diff.Z / rz);
                    float lenSq = scaled.LengthSquared();
                    if (lenSq >= 1.0f) continue;

                    if (lenSq > 1e-6f)
                    {
                        float pen = 1.0f - MathF.Sqrt(lenSq);
                        Vector3 normal = Vector3.Normalize(diff);
                        pos += new Vector3(normal.X * rx, normal.Y * ry, normal.Z * rz) * pen;
                        float vn = Vector3.Dot(vel, normal);
                        if (vn < 0.0f) vel -= normal * vn;
                    }
                    else
                    {
                        pos.Y = vy + 1.0f + ry;
                        if (vel.Y < 0.0f) vel.Y = 0.0f;
                    }
                }
            }
        }

        TorsoPosition = pos;
        Velocity = vel;
    }

    private void StepHarpoon(
        ref VultureHarpoon harpoon,
        Vector3 pylonOrigin,
        float dt,
        IVoxelVolume? voxelVolume,
        ulong microTickIndex,
        FoodWebEcosystem? foodWeb,
        string? preySpeciesId,
        float preyMassKg)
    {
        if (!harpoon.IsFired)
        {
            harpoon.Position = pylonOrigin;
            harpoon.Velocity = Vector3.Zero;
            return;
        }

        if (harpoon.IsEmbedded)
        {
            // Winch retracting tethered prey or pulling vulture toward solid rock
            harpoon.CableLength = MathF.Max(0.5f, harpoon.CableLength - WinchReelSpeed * dt);
            if (harpoon.TetheredEntityId != 0 && harpoon.CableLength <= 1.25f)
            {
                ConsumeReeledPrey(preyMassKg, foodWeb, preySpeciesId, microTickIndex);
                harpoon.IsFired = false;
                harpoon.IsEmbedded = false;
                harpoon.TetheredEntityId = 0;
            }
            return;
        }

        // Free projectile flight
        harpoon.Position += harpoon.Velocity * dt;
        harpoon.CableLength = Vector3.Distance(pylonOrigin, harpoon.Position);

        if (voxelVolume != null)
        {
            int hx = (int)MathF.Floor(harpoon.Position.X);
            int hy = (int)MathF.Floor(harpoon.Position.Y);
            int hz = (int)MathF.Floor(harpoon.Position.Z);
            if (voxelVolume.GetVoxel(hx, hy, hz).IsSolid)
            {
                harpoon.IsEmbedded = true;
                harpoon.Velocity = Vector3.Zero;
                return;
            }
        }

        // Max tether reach: 35 meters
        if (harpoon.CableLength > 35.0f)
        {
            harpoon.IsFired = false; // Cable snapped or auto-retracted
        }
    }

    /// <summary>
    /// Consumes reeled-in prey biomass (updating FoodWebEcosystem if supplied) to restore Hunger01 & Stamina01.
    /// </summary>
    public float ConsumeReeledPrey(
        float preyMassKg,
        FoodWebEcosystem? foodWeb = null,
        string? preySpeciesId = null,
        ulong microTickIndex = 0)
    {
        float bodyMass = TotalMassKg * Somatic.SizeScale;
        float consumed = Somatic.ConsumePreyBiomass(preyMassKg, bodyMass, foodWeb, "Vulture", preySpeciesId, TrophicLevel.SecondaryConsumer, microTickIndex);
        if (consumed > 0.0f)
        {
            Vitality.ConsumeMeal(Math.Clamp(consumed / MathF.Max(1.0f, bodyMass * 0.20f), 0.05f, 1.0f), microTickIndex);
            Vitality.Hunger01 = Somatic.Hunger01;
            Vitality.Stamina01 = Somatic.Stamina01;
        }
        return consumed;
    }

    /// <summary>
    /// Fires a pneumatic harpoon toward target position.
    /// </summary>
    public bool TryFireHarpoon(Vector3 targetPos, ulong targetId, bool useLeftPylon = true)
    {
        ref var harpoon = ref useLeftPylon ? ref LeftHarpoon : ref RightHarpoon;
        if (harpoon.IsFired) return false;

        Vector3 pylon = useLeftPylon ? LeftWingPosition : RightWingPosition;
        Vector3 aimDir = targetPos - pylon;
        if (aimDir.LengthSquared() < 0.01f) return false;

        harpoon.IsFired = true;
        harpoon.IsEmbedded = false;
        harpoon.Position = pylon;
        harpoon.Velocity = Vector3.Normalize(aimDir) * HarpoonLaunchSpeed;
        harpoon.TetheredEntityId = targetId;
        harpoon.CableLength = 0.0f;
        return true;
    }

    /// <summary>
    /// Convenience alias for firing King Vulture harpoons.
    /// </summary>
    public bool FireHarpoons(Vector3 targetPos, ulong targetEntityId)
    {
        return TryFireHarpoon(targetPos, targetEntityId, useLeftPylon: true);
    }

    /// <summary>
    /// Evaluates impact against the vulture's head/mask.
    /// Deflects strikes unless shear stress exceeds MaskFractureShearMpa.
    /// </summary>
    public bool EvaluateMaskKineticStrike(float incomingShearStressMpa, out bool maskKnockedOff)
    {
        maskKnockedOff = false;
        if (!HasMask) return false; // Already de-masked

        if (incomingShearStressMpa >= MaskFractureShearMpa)
        {
            HasMask = false;
            maskKnockedOff = true;
            return true; // Mask cracked and flew off!
        }

        MaskIntegrityMpa -= incomingShearStressMpa * 0.1f;
        if (MaskIntegrityMpa <= 0)
        {
            HasMask = false;
            maskKnockedOff = true;
        }

        return true; // Deflected by mask
    }
}
