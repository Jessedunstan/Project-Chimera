using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Micro.Social;

/// <summary>
/// Unmanaged 32-byte struct tracking the physiological and emotional state of an elder dwarf instructor.
/// Models the causal feedback loop of teaching:
/// - Teaching depletes metabolic and cognitive energy (dEnergy/dt < 0).
/// - Elder stops teaching when energy drains below exhaustion threshold.
/// - Teaching delivers dopaminergic/emotional joy scaled by DwarfGenome.TeachingJoyBonus.
/// - Dwarfs with high joy bonuses persist in teaching despite fatigue, turning it into a cherished life habit.
/// Strictly 0 GC allocation, pure C# (Law I & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ElderTeachingState : IEquatable<ElderTeachingState>
{
    public float CognitiveEnergy;           // Current teaching stamina [0.0 = Exhausted, 1.0 = Fully Rested]
    public float CumulativeJoyAccumulator;  // Total life joy earned from mentorship
    public float TeachingHabitStrength;     // Habit reinforcement [0.0 = Reluctant, 1.0 = Ingrained Passion]
    public float CurrentTeachingSessionTicks;// Continuous duration of current teaching interaction
    public uint TotalLessonsDelivered;       // Lifetime count of completed lessons
    public byte IsActivelyTeaching;         // 1 if currently imparting wisdom, 0 if resting
    public byte FatigueHaltTriggered;       // 1 if last session ended due to exhaustion
    public ushort Padding;

    public static ElderTeachingState CreateDefault() => new()
    {
        CognitiveEnergy = 1.0f,
        CumulativeJoyAccumulator = 0.0f,
        TeachingHabitStrength = 0.0f,
        CurrentTeachingSessionTicks = 0f,
        TotalLessonsDelivered = 0,
        IsActivelyTeaching = 0,
        FatigueHaltTriggered = 0,
        Padding = 0
    };

    /// <summary>
    /// Discrete 60Hz micro-tick simulation step for elder dwarf teaching.
    /// Evaluates metabolic exhaustion vs. psychological joy and habit reinforcement.
    /// </summary>
    public void StepTeachingSession(
        in DwarfGenome genome,
        float deltaSeconds = 1.0f / 60.0f,
        float studentEngagement = 0.85f)
    {
        if (IsActivelyTeaching == 1)
        {
            CurrentTeachingSessionTicks += deltaSeconds * 60.0f;

            // 1. Metabolic & Cognitive Energy Drain:
            // High metabolic rate burns energy faster; high student engagement reduces teacher strain.
            float baseDrainRate = 0.045f * genome.MetabolicRate / (0.5f + 0.5f * studentEngagement);
            // High habit strength makes teaching more fluid and less exhausting (up to 40% reduction)
            float habitEfficiency = 1.0f - (TeachingHabitStrength * 0.40f);
            CognitiveEnergy -= baseDrainRate * habitEfficiency * deltaSeconds;

            // 2. Dopaminergic Joy Feedback:
            // Teaching grants profound life satisfaction scaled by TeachingJoyBonus
            float joyEarned = genome.TeachingJoyBonus * studentEngagement * 0.08f * deltaSeconds;
            CumulativeJoyAccumulator += joyEarned;

            // Habit reinforcement: joy turns teaching into a persistent lifelong habit
            TeachingHabitStrength = Math.Clamp(TeachingHabitStrength + (joyEarned * 0.15f), 0.0f, 1.0f);

            // 3. Exhaustion & Cessation Threshold:
            // Most dwarfs stop at 20% energy. High joy bonus dwarfs push through fatigue, teaching down to 5% energy.
            float exhaustionThreshold = Math.Clamp(0.25f - (genome.TeachingJoyBonus * 0.20f), 0.05f, 0.30f);

            if (CognitiveEnergy <= exhaustionThreshold)
            {
                IsActivelyTeaching = 0;
                FatigueHaltTriggered = 1;
                TotalLessonsDelivered++;
            }
        }
        else
        {
            // Resting phase: recover cognitive stamina
            float recoveryRate = 0.035f * genome.CaloricEfficiency;
            CognitiveEnergy = Math.Clamp(CognitiveEnergy + (recoveryRate * deltaSeconds), 0.0f, 1.0f);

            if (CognitiveEnergy >= 0.70f)
            {
                FatigueHaltTriggered = 0;
            }
        }
    }

    /// <summary>
    /// Checks whether the elder is willing and able to begin a new lesson.
    /// </summary>
    public readonly bool CanBeginLesson(in DwarfGenome genome)
    {
        if (IsActivelyTeaching == 1) return false;
        if (FatigueHaltTriggered == 1) return false;

        // Willingness check: requires sufficient energy and base genetic willingness or established habit
        float threshold = Math.Max(0.15f, (1.0f - genome.TeachingWillingness) * 0.6f * (1.0f - TeachingHabitStrength));
        return CognitiveEnergy >= threshold;
    }

    /// <summary>
    /// Begins an active mentoring interaction with an offspring or apprentice.
    /// </summary>
    public void StartLesson()
    {
        IsActivelyTeaching = 1;
        CurrentTeachingSessionTicks = 0f;
        FatigueHaltTriggered = 0;
    }

    public bool Equals(ElderTeachingState other)
    {
        return CognitiveEnergy.Equals(other.CognitiveEnergy) &&
               CumulativeJoyAccumulator.Equals(other.CumulativeJoyAccumulator) &&
               TotalLessonsDelivered == other.TotalLessonsDelivered &&
               IsActivelyTeaching == other.IsActivelyTeaching;
    }

    public override bool Equals(object? obj) => obj is ElderTeachingState other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(CognitiveEnergy, CumulativeJoyAccumulator, TotalLessonsDelivered, IsActivelyTeaching);
}
