using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Unmanaged 64-byte struct representing the simulation state of an evolutionary robot level-tester.
/// Uses continuous somatic polar sliders to navigate 3D levels and evaluate traversal friction.
/// Recombination and reproduction driven by the Decaying Carrot reward function (up to 5 offspring cap).
/// 100% pure C# with 0 GC allocations (Law I & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct EvolutionaryRobotState : IEquatable<EvolutionaryRobotState>
{
    public uint RobotId;
    public Vector3 Position;
    public Vector3 Velocity;
    public DwarfGenome Genome;
    public SomaticPolarSliderVector SomaticState;
    public float ElapsedSurvivalSeconds;
    public float AccumulatedDiscomfort;
    public uint OffspringEarned;
    public byte IsActive;
    public byte ReachedGoal;
    public ushort StepCount;

    public static EvolutionaryRobotState Create(uint id, Vector3 spawnPos, ulong lineageSeed = 1337UL)
    {
        return new EvolutionaryRobotState
        {
            RobotId = id,
            Position = spawnPos,
            Velocity = Vector3.Zero,
            Genome = DwarfGenome.CreateDefault(lineageSeed),
            SomaticState = SomaticPolarSliderVector.Neutral,
            ElapsedSurvivalSeconds = 0f,
            AccumulatedDiscomfort = 0f,
            OffspringEarned = 0,
            IsActive = 1,
            ReachedGoal = 0,
            StepCount = 0
        };
    }

    /// <summary>
    /// Discrete 60Hz micro-tick simulation step for the robot.
    /// Updates sensory flash, homeostatic discomfort, and goal evaluation.
    /// </summary>
    public void StepSimulation(Vector3 goalPos, float terrainRoughness, float ambientHazard, float deltaSeconds = 1.0f / 60.0f)
    {
        if (IsActive == 0 || ReachedGoal == 1) return;

        ElapsedSurvivalSeconds += deltaSeconds;
        StepCount++;

        // Evaluate distance to target
        Vector3 toGoal = goalPos - Position;
        float distSq = toGoal.LengthSquared();

        if (distSq <= 1.5f * 1.5f)
        {
            ReachedGoal = 1;
            // Evaluate decaying carrot reward: early arrival grants up to 5 offspring
            float reward = SomaticPolarSliderVector.EvaluateDecayingCarrot(ElapsedSurvivalSeconds, 5.0f, 0.05f);
            OffspringEarned = (uint)Math.Clamp((int)MathF.Ceiling(reward), 1, 5);

            // Reaching goal spikes flow and safety
            SomaticState.FlowVsFriction = 1.0f;
            SomaticState.SafetyVsLethality = 1.0f;
            return;
        }

        // Steer toward goal along normalized vector
        float dist = MathF.Sqrt(distSq);
        Vector3 dir = dist > 0.001f ? toGoal / dist : Vector3.Zero;

        // Kinematics impacted by genome and terrain friction
        float speed = (Genome.CaloricEfficiency * 3.5f) / (1.0f + terrainRoughness * 1.5f);
        Velocity = dir * speed;
        Position += Velocity * deltaSeconds;

        // Update continuous somatic polar sliders
        SomaticState.FlowVsFriction = Math.Clamp(1.0f - (terrainRoughness * 1.8f), -1.0f, 1.0f);
        SomaticState.SafetyVsLethality = Math.Clamp(1.0f - (ambientHazard * 2.0f), -1.0f, 1.0f);
        SomaticState.EnergyVsDepletion = Math.Clamp(1.0f - (ElapsedSurvivalSeconds * 0.02f * Genome.MetabolicRate), -1.0f, 1.0f);

        // Accumulate homeostatic discomfort
        var setpoint = SomaticPolarSliderVector.Neutral;
        var weights = new SomaticPolarSliderVector
        {
            FlowVsFriction = 1.0f,
            SafetyVsLethality = Genome.PainSensitivity,
            NoveltyVsStagnation = 0.5f,
            EnergyVsDepletion = 1.5f,
            SpatialVsClaustrophobia = 1.0f
        };

        AccumulatedDiscomfort += SomaticState.ComputeDiscomfort(setpoint, weights, 1.0f) * deltaSeconds;

        // Terminal timeout: carrot decayed to 0 after 120 seconds of failure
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
