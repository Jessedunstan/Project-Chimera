using System;
using System.Numerics;
using Chimera.Core.Voxels;
using Chimera.Staging.RainWorldEcology.Sliders;

namespace Chimera.Staging.RainWorldEcology.Kinematics;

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
    public bool IsDeMasked => !HasMask;
    public float MaskIntegrityMpa { get; private set; } = MaskFractureShearMpa;
    public float WingFlapMultiplier { get; set; } = 1.0f;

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
    /// Executes a discrete 60Hz aerodynamics and harpoon simulation step.
    /// </summary>
    public void StepFlightSimulation(
        ulong microTickIndex,
        Vector3 desiredFlightDirection,
        float targetSpeed,
        float gravity = -9.81f)
    {
        float dt = 1.0f / 60.0f;
        float timeSec = microTickIndex * dt;

        // 1. Gas sac levitation: cancels 85% of downward gravity
        float levitationN = TotalMassKg * (-gravity) * 0.85f;
        Vector3 totalForce = new Vector3(0, TotalMassKg * gravity + levitationN, 0);

        // 2. Periodic aerodynamic wing flap impulse
        float flapPhase = MathF.Sin(2.0f * MathF.PI * FlapFrequencyHz * timeSec);
        if (flapPhase > 0)
        {
            float flapLiftN = TotalMassKg * 8.0f * flapPhase * WingFlapMultiplier;
            totalForce += new Vector3(0, flapLiftN, 0);
        }

        // 3. Directional flight thrust
        if (desiredFlightDirection.LengthSquared() > 0.001f)
        {
            Vector3 flightDir = Vector3.Normalize(desiredFlightDirection);
            Vector3 targetVel = flightDir * targetSpeed;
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

        // Sync auxiliary appendage transforms
        HeadPosition = TorsoPosition + new Vector3(0, 0.4f, 0.8f);
        LeftWingPosition = TorsoPosition + new Vector3(-1.8f, 0.2f + flapPhase * 0.4f, 0);
        RightWingPosition = TorsoPosition + new Vector3(1.8f, 0.2f + flapPhase * 0.4f, 0);

        // 6. Step active harpoons
        StepHarpoon(ref LeftHarpoon, LeftWingPosition, dt);
        StepHarpoon(ref RightHarpoon, RightWingPosition, dt);
    }

    private void StepHarpoon(ref VultureHarpoon harpoon, Vector3 pylonOrigin, float dt)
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
            return;
        }

        // Free projectile flight
        harpoon.Position += harpoon.Velocity * dt;
        harpoon.CableLength = Vector3.Distance(pylonOrigin, harpoon.Position);

        // Max tether reach: 35 meters
        if (harpoon.CableLength > 35.0f)
        {
            harpoon.IsFired = false; // Cable snapped or auto-retracted
        }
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
    /// Fires harpoons toward target position (convenience method).
    /// </summary>
    public void FireHarpoons(Vector3 targetPos, ulong targetEntityId)
    {
        TryFireHarpoon(targetPos, targetEntityId, useLeftPylon: true);
        TryFireHarpoon(targetPos, targetEntityId, useLeftPylon: false);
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
