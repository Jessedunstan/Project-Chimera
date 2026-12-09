using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Unmanaged struct representing the simulation state of an evolutionary robot level-tester.
/// Uses continuous somatic polar sliders and 60Hz swept AABB physics against VoxelWorld.
/// 100% pure C# with 0 GC allocations (Law I & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EvolutionaryRobotState : IEquatable<EvolutionaryRobotState>
{
    public uint RobotId;
    public Vector3 Position;
    public Vector3 Velocity;
    public KinematicBodyState Body;
    public DwarfGenome Genome;
    public SomaticPolarSliderVector SomaticState;
    public float ElapsedSurvivalSeconds;
    public float AccumulatedDiscomfort;
    public float BestGoalDistanceSq;
    public float LastActualStepDistSq;
    public uint OffspringEarned;
    public uint JumpCount;
    public byte IsActive;
    public byte ReachedGoal;
    public ushort StepCount;

    public static Vector3 ResolveGroundedSpawn(Vector3 rawPos, VoxelWorld? world, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (world == null) return rawPos;
        int ix = (int)MathF.Floor(rawPos.X);
        int iz = (int)MathF.Floor(rawPos.Z);
        int baseY = stratigraphy != null ? stratigraphy.GetSurfaceElevation(ix, iz) : (int)MathF.Floor(rawPos.Y);

        for (int y = baseY - 2; y <= baseY + 12; y++)
        {
            var ground = world.GetVoxel(ix, y - 1, iz);
            var feet = world.GetVoxel(ix, y, iz);
            var head = world.GetVoxel(ix, y + 1, iz);
            if (ground.IsSolid && !feet.IsSolid && !head.IsSolid)
            {
                return new Vector3(ix + 0.5f, y + 0.01f, iz + 0.5f);
            }
        }
        return rawPos;
    }

    public static EvolutionaryRobotState Create(uint id, Vector3 spawnPos, ulong lineageSeed = 1337UL)
    {
        return new EvolutionaryRobotState
        {
            RobotId = id,
            Position = spawnPos,
            Velocity = Vector3.Zero,
            Body = new KinematicBodyState
            {
                Position = spawnPos,
                Velocity = Vector3.Zero,
                HalfExtents = new Vector3(0.35f, 0.45f, 0.35f)
            },
            Genome = DwarfGenome.CreateDefault(lineageSeed),
            SomaticState = SomaticPolarSliderVector.Neutral,
            ElapsedSurvivalSeconds = 0f,
            AccumulatedDiscomfort = 0f,
            BestGoalDistanceSq = float.MaxValue,
            LastActualStepDistSq = 0f,
            OffspringEarned = 0,
            JumpCount = 0,
            IsActive = 1,
            ReachedGoal = 0,
            StepCount = 0
        };
    }

    /// <summary>
    /// Authoritative fixed-60Hz world simulation step using AabbVoxelCollider.Step and live VoxelWorld sampling (0B GC).
    /// </summary>
    public void StepWorldSimulation(VoxelWorld world, Vector3 goalPos, ulong microTickIndex, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        if (IsActive == 0 || ReachedGoal == 1) return;

        const float dt = SimulationConstants.FixedMicroDeltaTime;
        ElapsedSurvivalSeconds += dt;
        StepCount++;

        Vector3 toGoal = goalPos - Body.Position;
        float distSq = toGoal.LengthSquared();
        if (distSq < BestGoalDistanceSq) BestGoalDistanceSq = distSq;

        if (distSq <= 1.75f * 1.75f)
        {
            ReachedGoal = 1;
            float reward = SomaticPolarSliderVector.EvaluateDecayingCarrot(ElapsedSurvivalSeconds, 5.0f, 0.05f);
            OffspringEarned = (uint)Math.Clamp((int)MathF.Ceiling(reward), 1, 5);
            SomaticState.FlowVsFriction = 1.0f;
            SomaticState.SafetyVsLethality = 1.0f;
            return;
        }

        // Sample real terrain & environmental hazard at robot position via MaterialRegistry (zero hardcoded ternaries)
        int bx = (int)MathF.Floor(Body.Position.X);
        int by = (int)MathF.Floor(Body.Position.Y);
        int bz = (int)MathF.Floor(Body.Position.Z);
        Voxel cell = world.GetVoxel(bx, by, bz);
        Voxel ground = world.GetVoxel(bx, by - 1, bz);

        float matFriction = 0.25f;
        if (ground.IsSolid && MaterialRegistry.TryGetProperties(ground.Material, out var matProps))
        {
            matFriction = Math.Clamp(1.0f - (matProps.ImpactYield / 150000.0f), 0.1f, 0.9f);
        }
        float siltPenalty = ground.Sliders.MudSiltLevel * 0.12f;
        float gravelPenalty = ground.Sliders.AggregateGravelSlider * 0.25f;
        float fluidDrag = Body.InFluid ? (cell.FluidVolume / 7.0f) * 0.45f : 0.0f;
        float terrainRoughness = Math.Clamp((matFriction * 0.4f) + siltPenalty + gravelPenalty + fluidDrag, 0.0f, 1.0f);

        float tempDelta = MathF.Abs((float)cell.TemperatureK - 293.0f);
        float thermalStress = MathF.Max(0.0f, tempDelta - MathF.Max(15.0f, Genome.ThermalToleranceWidth)) / 120.0f;
        float magmaHazard = Body.InMagma ? 0.95f : 0.0f;
        float drowningHazard = Body.HeadSubmerged ? 0.65f : 0.0f;
        float ambientHazard = Math.Clamp(thermalStress + magmaHazard + drowningHazard, 0.0f, 1.0f);

        Vector2 horizToGoal = new(toGoal.X, toGoal.Z);
        float horizDist = horizToGoal.Length();
        Vector2 wishDir = horizDist > 0.05f ? horizToGoal / horizDist : Vector2.Zero;
        float desiredSpeed = (Genome.CaloricEfficiency * 4.0f) / (1.0f + terrainRoughness * 1.2f);
        float expectedStepDistSq = (desiredSpeed * dt) * (desiredSpeed * dt);

        bool wantJump = Body.InFluid
            || Body.HeadSubmerged
            || Body.HitWallX
            || Body.HitWallZ
            || (Body.IsGrounded && desiredSpeed > 0.25f && StepCount > 4 && LastActualStepDistSq < expectedStepDistSq * 0.04f);

        if (wantJump && (Body.IsGrounded || Body.InFluid))
        {
            JumpCount++;
        }

        Vector3 prevPos = Body.Position;
        var input = new KinematicInput(wishDir, jump: wantJump, moveSpeed: desiredSpeed, gravity: KinematicInput.DefaultGravity);
        AabbVoxelCollider.Step(world, ref Body, in input, stratigraphy, bodyDryMassKg: 45.0f);

        Vector3 moved = Body.Position - prevPos;
        LastActualStepDistSq = (moved.X * moved.X) + (moved.Z * moved.Z);
        Position = Body.Position;
        Velocity = Body.Velocity;

        UpdateSomaticAndTimeout(terrainRoughness, ambientHazard, dt);
    }

    /// <summary>
    /// Legacy synthetic step preserved for baseline unit tests; prefer <see cref="StepWorldSimulation"/>.
    /// </summary>
    public void StepSimulation(Vector3 goalPos, float terrainRoughness, float ambientHazard, float deltaSeconds = 1.0f / 60.0f)
    {
        if (IsActive == 0 || ReachedGoal == 1) return;

        ElapsedSurvivalSeconds += deltaSeconds;
        StepCount++;

        Vector3 toGoal = goalPos - Position;
        float distSq = toGoal.LengthSquared();
        if (distSq < BestGoalDistanceSq) BestGoalDistanceSq = distSq;

        if (distSq <= 1.5f * 1.5f)
        {
            ReachedGoal = 1;
            float reward = SomaticPolarSliderVector.EvaluateDecayingCarrot(ElapsedSurvivalSeconds, 5.0f, 0.05f);
            OffspringEarned = (uint)Math.Clamp((int)MathF.Ceiling(reward), 1, 5);
            SomaticState.FlowVsFriction = 1.0f;
            SomaticState.SafetyVsLethality = 1.0f;
            return;
        }

        float dist = MathF.Sqrt(distSq);
        Vector3 dir = dist > 0.001f ? toGoal / dist : Vector3.Zero;
        float speed = (Genome.CaloricEfficiency * 3.5f) / (1.0f + terrainRoughness * 1.5f);
        Velocity = dir * speed;
        Position += Velocity * deltaSeconds;
        Body.Position = Position;
        Body.Velocity = Velocity;

        UpdateSomaticAndTimeout(terrainRoughness, ambientHazard, deltaSeconds);
    }

    private void UpdateSomaticAndTimeout(float terrainRoughness, float ambientHazard, float dt)
    {
        SomaticState.FlowVsFriction = Math.Clamp(1.0f - (terrainRoughness * 1.8f), -1.0f, 1.0f);
        SomaticState.SafetyVsLethality = Math.Clamp(1.0f - (ambientHazard * 2.0f), -1.0f, 1.0f);
        SomaticState.EnergyVsDepletion = Math.Clamp(1.0f - (ElapsedSurvivalSeconds * 0.02f * Genome.MetabolicRate), -1.0f, 1.0f);

        var setpoint = SomaticPolarSliderVector.Neutral;
        var weights = new SomaticPolarSliderVector
        {
            FlowVsFriction = 1.0f,
            SafetyVsLethality = Genome.PainSensitivity,
            NoveltyVsStagnation = 0.5f,
            EnergyVsDepletion = 1.5f,
            SpatialVsClaustrophobia = 1.0f
        };

        AccumulatedDiscomfort += SomaticState.ComputeDiscomfort(setpoint, weights, 1.0f) * dt;

        if (ElapsedSurvivalSeconds >= 120.0f)
        {
            IsActive = 0;
            OffspringEarned = 0;
        }
    }

    public bool Equals(EvolutionaryRobotState other)
    {
        return RobotId == other.RobotId &&
               Position.Equals(other.Position) &&
               Genome.Equals(other.Genome) &&
               OffspringEarned == other.OffspringEarned &&
               ReachedGoal == other.ReachedGoal;
    }

    public override bool Equals(object? obj) => obj is EvolutionaryRobotState other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(RobotId, Position, OffspringEarned, ReachedGoal);
}
