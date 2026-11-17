using System;
using System.Numerics;
using Chimera.Core.Navigation;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Kinematics;

/// <summary>
/// Unified 3D humanoid locomotion and pathfinding engine for RimWorld-derived agents.
/// Connects physical bodily health capacities (Moving, Spine, Legs) directly to
/// <see cref="ZeroAllocPathfinderSteering"/> and 3D voxel terrain traversal.
/// Operates at 60Hz discrete micro-ticks with zero steady-state heap allocations.
/// </summary>
public sealed class UnifiedHumanoidLocomotionEngine
{
    private readonly ZeroAllocPathfinderSteering _steering = new();
    private float _walkCycleProgress = 0.0f;

    public bool HasActivePath => _steering.HasActivePath;
    public Vector3 CurrentTarget => _steering.CurrentTarget;
    public int RemainingWaypoints => _steering.RemainingWaypoints;

    /// <summary>
    /// Requests a new 3D voxel path to <paramref name="destination"/> using pre-allocated buffers.
    /// </summary>
    public bool RequestPath(
        VoxelPathfinder pathfinder,
        IVoxelVolume volume,
        Vector3 currentPosition,
        Vector3 destination,
        ulong currentTick,
        int maxSteps = 512)
    {
        return _steering.RequestPath(pathfinder, volume, currentPosition, destination, currentTick, maxSteps);
    }

    /// <summary>
    /// Cancels current path and halts movement.
    /// </summary>
    public void CancelPath()
    {
        _steering.CancelPath();
        _walkCycleProgress = 0.0f;
    }

    /// <summary>
    /// Discrete 60Hz micro-tick locomotion step.
    /// Translates pawn health set moving capacity into real-time 3D velocity and procedural limb swing.
    /// </summary>
    public bool StepMicroTick(
        ulong microTickIndex,
        IVoxelVolume volume,
        in PawnHealthSet health,
        ref Vector3 position,
        ref Vector3 velocity,
        out float legSwingAngleRad,
        out float armSwingAngleRad,
        float dt = 1.0f / 60.0f)
    {
        legSwingAngleRad = 0.0f;
        armSwingAngleRad = 0.0f;

        // 1. Check bodily physical capacity
        health.CalculateCapacities(out _, out float movingCapacity, out _, out _, out _, out _, out _, out _);

        // If paralyzed, downed, or dead, halt immediately
        if (health.IsDead || health.IsDowned || movingCapacity <= 0.05f)
        {
            velocity = Vector3.Zero;
            return false;
        }

        // 2. Evaluate continuous move speed in meters/sec (blocks/sec)
        float maxSpeedMps = ContinuousCapacityCalculations.CalculateMoveSpeedMps(movingCapacity);

        // 3. Step steering controller
        Vector3 desiredVelocity = _steering.StepSteering(position, maxSpeedMps);
        bool hasSteering = _steering.HasActivePath && desiredVelocity.LengthSquared() >= 1e-4f;
        if (!hasSteering)
        {
            velocity = Vector3.Zero;
            return false;
        }

        // 4. Kinematic step & 1-block auto-step-up check (never levitate upward in open air; step-up requires solid block contact)
        Vector3 stepVel = desiredVelocity;
        if (stepVel.Y > 0.0f)
        {
            stepVel.Y = 0.0f;
        }

        // Substrate friction, mud silt, and fluid drag attenuation (Law V & Law IX Primacy)
        int currentFootX = (int)MathF.Floor(position.X);
        int currentFootY = (int)MathF.Floor(position.Y);
        int currentFootZ = (int)MathF.Floor(position.Z);

        Voxel groundVoxel = volume.GetVoxel(currentFootX, currentFootY - 1, currentFootZ);
        Voxel immersionVoxel = volume.GetVoxel(currentFootX, currentFootY, currentFootZ);

        float moistureDrag = 1.0f - (groundVoxel.Sliders.MoistureSlider * 0.35f);
        float siltDrag = 1.0f - (groundVoxel.Sliders.MudSiltLevel / 3.0f * 0.40f);
        float fluidDrag = 1.0f - (immersionVoxel.FluidSlider * 0.70f);

        float terrainDragMultiplier = Math.Clamp(moistureDrag * siltDrag * fluidDrag, 0.20f, 1.0f);
        desiredVelocity.X *= terrainDragMultiplier;
        desiredVelocity.Z *= terrainDragMultiplier;
        stepVel.X *= terrainDragMultiplier;
        stepVel.Z *= terrainDragMultiplier;

        Vector3 nextPos = position + (stepVel * dt);

        // Check if foot level is blocked by a 1-block obstacle
        int footX = (int)MathF.Floor(nextPos.X);
        int footY = (int)MathF.Floor(position.Y);
        int footZ = (int)MathF.Floor(nextPos.Z);

        if (volume.GetVoxel(footX, footY, footZ).IsSolid)
        {
            // Auto-step-up if overhead block is open
            if (!volume.GetVoxel(footX, footY + 1, footZ).IsSolid && !volume.GetVoxel(footX, footY + 2, footZ).IsSolid)
            {
                nextPos.Y = footY + 1.0f; // Step up 1 block
            }
            else
            {
                // Wall blocked; stop forward progress
                desiredVelocity.X = 0.0f;
                desiredVelocity.Z = 0.0f;
                nextPos = position;
            }
        }

        position = nextPos;
        velocity = desiredVelocity;

        // 5. Procedural limb swing calculation for Godot presentation
        float speed = desiredVelocity.Length();
        _walkCycleProgress += speed * dt * 4.0f; // Walk cadence proportional to speed
        legSwingAngleRad = MathF.Sin(_walkCycleProgress) * 0.60f;
        armSwingAngleRad = -legSwingAngleRad * 0.50f; // Natural counter-swing

        return true;
    }
}
