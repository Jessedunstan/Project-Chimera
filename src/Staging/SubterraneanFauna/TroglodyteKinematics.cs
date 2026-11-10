using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.SubterraneanFauna;

/// <summary>
/// 60Hz discrete tick kinematics and state transitions for subterranean troglodyte wildlife.
/// Implements:
/// 1. Tower Cap woody stem climbing and bioluminescent canopy nesting.
/// 2. Buoyant Archimedes water swimming and bank-climbing traction across subterranean channels.
/// 3. Dynamic Rain World-style environmental hazard sensing (zero cyclic clocks, zero scripted dens).
/// 4. 0-byte steady-state GC allocation across 1,000+ ticks.
/// </summary>
public static class TroglodyteKinematics
{
    public const float WaterViscousDrag = 3.8f;
    public const float BankClimbAscentVelocity = 4.5f;

    /// <summary>
    /// Discrete 60Hz tick simulation step for a single troglodyte agent.
    /// Pure stack execution with zero heap allocations.
    /// </summary>
    public static void StepTick(
        ref TroglodyteState state,
        IVoxelVolume world,
        float floodWaterLevelY,
        ulong tickIndex)
    {
        const float dt = TroglodyteState.FixedDt;

        // 1. Environmental Sensing
        TroglodyteSensoryEvaluator.SampleSubterraneanWater(
            in state.Position,
            world,
            floodWaterLevelY,
            out float submersion,
            out float waterSurfaceY,
            out bool inWater);

        state.SubmersionFraction = submersion;
        state.IsInWater = inWater;

        // Dynamic hazard sensing: if floodwaters are rising, or a ground-dwelling troglodyte is caught in rising water
        bool inFloodingHazard = (floodWaterLevelY > 0f && floodWaterLevelY > state.Position.Y) ||
                                (inWater && state.Behavior != TroglodyteBehavior.SwimmingChannel && submersion > 0.15f);
        if (inFloodingHazard)
        {
            state.HazardUrgency = MathF.Min(1.0f, state.HazardUrgency + dt * 2.5f);
        }
        else
        {
            state.HazardUrgency = MathF.Max(0.0f, state.HazardUrgency - dt * 0.5f);
        }

        // If high hazard urgency and not yet in canopy, switch to FleeingHazard
        if (state.HazardUrgency > 0.4f && !state.IsInCanopy && state.Behavior != TroglodyteBehavior.ClimbingStem)
        {
            state.Behavior = TroglodyteBehavior.FleeingHazard;
        }

        // 2. Behavioral State Machine
        switch (state.Behavior)
        {
            case TroglodyteBehavior.Idle:
            case TroglodyteBehavior.Stalking:
                StepGroundLocomotion(ref state, world, inWater, tickIndex, dt);
                break;

            case TroglodyteBehavior.ApproachingTrunk:
            case TroglodyteBehavior.FleeingHazard:
                StepApproachingTrunk(ref state, world, inWater, dt);
                break;

            case TroglodyteBehavior.ClimbingStem:
                StepClimbingStem(ref state, world, dt);
                break;

            case TroglodyteBehavior.NestingInCanopy:
                StepNestingInCanopy(ref state, dt);
                break;

            case TroglodyteBehavior.DescendingStem:
                StepDescendingStem(ref state, world, dt);
                break;

            case TroglodyteBehavior.SwimmingChannel:
                StepSwimmingChannel(ref state, world, waterSurfaceY, dt);
                break;

            case TroglodyteBehavior.ClimbingBank:
                StepClimbingBank(ref state, world, dt);
                break;
        }
    }

    private static void StepGroundLocomotion(
        ref TroglodyteState state,
        IVoxelVolume world,
        bool inWater,
        ulong tickIndex,
        float dt)
    {
        if (inWater)
        {
            state.Behavior = TroglodyteBehavior.SwimmingChannel;
            return;
        }

        // If wandering and near a Tower Cap trunk, occasionally decide to climb
        if ((tickIndex % 300 == 0) || state.TargetPosition == state.Position)
        {
            if (TroglodyteSensoryEvaluator.FindNearestTowerCapStem(
                in state.Position, world, radius: 10, out Vector3 trunkBase, out float canopyTopY))
            {
                state.TrunkBase = trunkBase;
                state.CanopyTopY = canopyTopY;
                state.TargetPosition = trunkBase;
                state.Behavior = TroglodyteBehavior.ApproachingTrunk;
                return;
            }
        }

        // Move horizontally toward target
        Vector3 delta = state.TargetPosition - state.Position;
        delta.Y = 0f;
        float dist = delta.Length();

        if (dist > 0.2f)
        {
            Vector3 dir = delta / dist;
            state.Velocity.X = dir.X * TroglodyteState.WalkSpeed;
            state.Velocity.Z = dir.Z * TroglodyteState.WalkSpeed;
            state.Yaw = MathF.Atan2(dir.X, dir.Z);
        }
        else
        {
            state.Velocity.X = 0f;
            state.Velocity.Z = 0f;
        }

        // Apply simple gravity and ground snapping
        ApplyGravityAndVoxelFloor(ref state, world, dt);
    }

    private static void StepApproachingTrunk(
        ref TroglodyteState state,
        IVoxelVolume world,
        bool inWater,
        float dt)
    {
        if (state.TrunkBase == Vector3.Zero || state.CanopyTopY == 0f)
        {
            if (TroglodyteSensoryEvaluator.FindNearestTowerCapStem(
                in state.Position, world, radius: 16, out Vector3 trunkBase, out float canopyTopY))
            {
                state.TrunkBase = trunkBase;
                state.CanopyTopY = canopyTopY;
            }
            else
            {
                state.Behavior = TroglodyteBehavior.Idle;
                return;
            }
        }

        Vector3 toTrunk = state.TrunkBase - state.Position;
        toTrunk.Y = 0f;
        float dist = toTrunk.Length();

        // If adjacent to Tower Cap trunk, begin vertical climbing!
        if (dist <= 0.85f || TroglodyteSensoryEvaluator.IsAdjacentToTowerCapStem(in state.Position, world, out _))
        {
            state.IsGrippingStem = true;
            state.IsOnGround = false;
            state.Velocity = new Vector3(0f, TroglodyteState.ClimbSpeed, 0f);
            state.Behavior = TroglodyteBehavior.ClimbingStem;
            return;
        }

        // Run toward trunk
        float speed = (state.Behavior == TroglodyteBehavior.FleeingHazard)
            ? TroglodyteState.WalkSpeed * 1.35f
            : TroglodyteState.WalkSpeed;

        Vector3 dir = toTrunk / dist;
        state.Velocity.X = dir.X * speed;
        state.Velocity.Z = dir.Z * speed;
        state.Yaw = MathF.Atan2(dir.X, dir.Z);

        if (inWater)
        {
            // Buoyancy in water while approaching trunk
            ApplyWaterBuoyancyAndDrag(ref state, state.Position.Y + 0.5f, dt);
            state.Position += state.Velocity * dt;
        }
        else
        {
            ApplyGravityAndVoxelFloor(ref state, world, dt);
        }
    }

    private static void StepClimbingStem(
        ref TroglodyteState state,
        IVoxelVolume world,
        float dt)
    {
        state.IsGrippingStem = true;
        state.IsOnGround = false;

        // Ascend vertically up the Tower Cap stem
        state.Velocity = new Vector3(0f, TroglodyteState.ClimbSpeed, 0f);
        state.Position += state.Velocity * dt;

        // Adhere horizontally to trunk surface
        if (state.TrunkBase != Vector3.Zero)
        {
            Vector3 offset = state.Position - state.TrunkBase;
            offset.Y = 0f;
            float dist = offset.Length();
            if (dist > 0.05f)
            {
                Vector3 radialDir = offset / dist;
                Vector3 adhered = state.TrunkBase + radialDir * 0.55f;
                state.Position.X = adhered.X;
                state.Position.Z = adhered.Z;
            }
        }

        // Check if reached canopy top or Spore Cap
        bool inCanopy = (state.Position.Y >= state.CanopyTopY - 0.2f) ||
                        (state.Position.Y >= state.CanopyTopY - 0.8f && TroglodyteSensoryEvaluator.IsInFloraSporeCapCanopy(in state.Position, world));

        if (inCanopy)
        {
            state.IsGrippingStem = false;
            state.IsInCanopy = true;
            state.Velocity = Vector3.Zero;
            state.CanopyPerchTimer = 0f;
            state.Behavior = TroglodyteBehavior.NestingInCanopy;
        }
    }

    private static void StepNestingInCanopy(
        ref TroglodyteState state,
        float dt)
    {
        state.IsInCanopy = true;
        state.Velocity = Vector3.Zero;
        state.CanopyPerchTimer += dt;

        // Nest safely in the glowing canopy
        // If perched for long enough (e.g. 8s) and hazard urgency has passed, descend to floor
        if (state.CanopyPerchTimer >= 8.0f && state.HazardUrgency < 0.2f)
        {
            state.Behavior = TroglodyteBehavior.DescendingStem;
        }
    }

    private static void StepDescendingStem(
        ref TroglodyteState state,
        IVoxelVolume world,
        float dt)
    {
        state.IsGrippingStem = true;
        state.IsInCanopy = false;

        // Descend vertically
        state.Velocity = new Vector3(0f, -TroglodyteState.ClimbSpeed * 0.8f, 0f);
        state.Position += state.Velocity * dt;

        // Check if ground reached
        int px = (int)MathF.Floor(state.Position.X);
        int py = (int)MathF.Floor(state.Position.Y);
        int pz = (int)MathF.Floor(state.Position.Z);

        Voxel below = world.GetVoxel(px, py - 1, pz);
        if (below.IsSolid && below.Material != MaterialId.WoodTowerCap)
        {
            state.IsGrippingStem = false;
            state.IsOnGround = true;
            state.Position.Y = py;
            state.Velocity = Vector3.Zero;
            state.Behavior = TroglodyteBehavior.Idle;
        }
    }

    private static void StepSwimmingChannel(
        ref TroglodyteState state,
        IVoxelVolume world,
        float waterSurfaceY,
        float dt)
    {
        state.IsInWater = true;
        state.IsOnGround = false;

        // 1. Archimedes Buoyancy & Viscous Water Drag
        ApplyWaterBuoyancyAndDrag(ref state, waterSurfaceY, dt);

        // 2. Swim Propulsion towards target or bank
        if (TroglodyteSensoryEvaluator.FindNearestSolidBank(in state.Position, world, radius: 8, out Vector3 bankPos))
        {
            Vector3 toBank = bankPos - state.Position;
            toBank.Y = 0f;
            float dist = toBank.Length();

            if (dist > 0.8f)
            {
                Vector3 swimDir = toBank / dist;
                state.Velocity.X += swimDir.X * TroglodyteState.SwimSpeed * dt * 4.0f;
                state.Velocity.Z += swimDir.Z * TroglodyteState.SwimSpeed * dt * 4.0f;
                state.Yaw = MathF.Atan2(swimDir.X, swimDir.Z);
            }
            else
            {
                // Near bank: initiate bank-climbing traction!
                state.TargetPosition = bankPos;
                state.Behavior = TroglodyteBehavior.ClimbingBank;
                state.Velocity.Y = BankClimbAscentVelocity;
                return;
            }
        }

        state.Position += state.Velocity * dt;
    }

    private static void StepClimbingBank(
        ref TroglodyteState state,
        IVoxelVolume world,
        float dt)
    {
        // Pull up onto dry shore
        Vector3 toTarget = state.TargetPosition - state.Position;
        float horizontalDist = MathF.Sqrt(toTarget.X * toTarget.X + toTarget.Z * toTarget.Z);

        if (horizontalDist > 0.1f)
        {
            Vector3 hDir = new Vector3(toTarget.X, 0f, toTarget.Z) / horizontalDist;
            state.Velocity.X = hDir.X * TroglodyteState.WalkSpeed;
            state.Velocity.Z = hDir.Z * TroglodyteState.WalkSpeed;
        }

        // Ascend onto bank
        state.Velocity.Y = MathF.Max(state.Velocity.Y - TroglodyteState.Gravity * dt, 0f);
        state.Position += state.Velocity * dt;

        if (state.Position.Y >= state.TargetPosition.Y - 0.1f)
        {
            state.Position = state.TargetPosition;
            state.Velocity = Vector3.Zero;
            state.IsOnGround = true;
            state.IsInWater = false;
            state.ReachedBank = true;
            state.Behavior = TroglodyteBehavior.Idle;
        }
    }

    private static void ApplyWaterBuoyancyAndDrag(ref TroglodyteState state, float waterSurfaceY, float dt)
    {
        // Archimedes Buoyancy Calculation:
        // Density ratio: Troglodyte (880 kg/m3) / Water (1000 kg/m3) -> buoyant!
        float bodyVolume = TroglodyteState.TroglodyteMassKg / TroglodyteState.TroglodyteDensityKgPerM3;
        float displacedVolume = bodyVolume * state.SubmersionFraction;
        float buoyancyForce = displacedVolume * TroglodyteState.WaterDensityKgPerM3 * TroglodyteState.Gravity;
        float gravityForce = TroglodyteState.TroglodyteMassKg * TroglodyteState.Gravity;

        float netVerticalAcceleration = (buoyancyForce - gravityForce) / TroglodyteState.TroglodyteMassKg;

        state.Velocity.Y += netVerticalAcceleration * dt;

        // Viscous damping
        float dragDamp = MathF.Max(0f, 1.0f - WaterViscousDrag * dt);
        state.Velocity.X *= dragDamp;
        state.Velocity.Z *= dragDamp;
        state.Velocity.Y *= dragDamp;
    }

    private static void ApplyGravityAndVoxelFloor(ref TroglodyteState state, IVoxelVolume world, float dt)
    {
        state.Velocity.Y -= TroglodyteState.Gravity * dt;
        state.Position += state.Velocity * dt;

        int px = (int)MathF.Floor(state.Position.X);
        int py = (int)MathF.Floor(state.Position.Y);
        int pz = (int)MathF.Floor(state.Position.Z);

        Voxel under = world.GetVoxel(px, py, pz);
        if (under.IsSolid)
        {
            state.Position.Y = py + 1.0f;
            state.Velocity.Y = 0f;
            state.IsOnGround = true;
        }
        else
        {
            Voxel floor = world.GetVoxel(px, py - 1, pz);
            if (floor.IsSolid)
            {
                if (state.Position.Y < py)
                {
                    state.Position.Y = py;
                    state.Velocity.Y = 0f;
                    state.IsOnGround = true;
                }
            }
        }
    }
}
