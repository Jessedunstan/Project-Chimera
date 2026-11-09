using System;
using System.Numerics;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Realization;
using Chimera.Staging.RainWorldEcology.Hazards;

namespace Chimera.Staging.RainWorldEcology.Behavior;

/// <summary>
/// Dynamic Anti-Den Animal Disaster Evacuation Controller.
/// Governs creature locomotion and steering during emergent natural disasters.
/// Instead of fleeing to artificial scripted hibernation dens, creatures dynamically
/// navigate terrain elevation gradients (flooding) and clear cantilever overhangs (seismic).
/// 60Hz discrete tick determinism with zero steady-state heap allocations.
/// </summary>
public static class AntiDenDisasterBehavior
{
    public const float EvacuationSprintSpeedMultiplier = 1.65f;
    public const float JumpClimbImpulse = 4.5f;

    /// <summary>
    /// Evaluates and applies emergency hazard evacuation locomotion.
    /// Modifies <paramref name="velocity"/> and updates <paramref name="currentState"/>.
    /// </summary>
    public static void StepEvacuationKinematics(
        in CreatureHazardSensorState sensor,
        ref Vector3 velocity,
        ref RealizedBehaviorState currentState,
        float baseMoveSpeed)
    {
        // If safe, return without modifying behavior state
        if (sensor.IsInSafeZone || sensor.HazardUrgency <= 0.05f)
        {
            if (currentState == RealizedBehaviorState.ShelterSeeking)
            {
                currentState = RealizedBehaviorState.Idle;
            }
            return;
        }

        // Animal enters active evacuation flight
        currentState = RealizedBehaviorState.ShelterSeeking; // Re-purposed state enum for evacuation flight

        float speed = baseMoveSpeed * EvacuationSprintSpeedMultiplier * (0.8f + (0.4f * sensor.HazardUrgency));
        Vector3 desiredVel = sensor.EscapeDirection * speed;

        // Smooth acceleration towards escape vector
        velocity.X = MathF.FusedMultiplyAdd(desiredVel.X - velocity.X, 0.25f, velocity.X);
        velocity.Z = MathF.FusedMultiplyAdd(desiredVel.Z - velocity.Z, 0.25f, velocity.Z);

        // If climbing/jumping required to scale terrain ledge
        if (sensor.RequiresClimb && velocity.Y < 1.0f)
        {
            velocity.Y = MathF.Max(velocity.Y, JumpClimbImpulse);
        }
    }
}
