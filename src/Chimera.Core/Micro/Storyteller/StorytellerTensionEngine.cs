using System;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Needs;

namespace Chimera.Core.Micro.Storyteller;

/// <summary>
/// Storyteller narrative pacing engine modeling RimWorld's tension cycles, colony adaptation points,
/// wealth-scaled raid sizing, and psychological feedback dampening (Cassandra, Phoebe, Randy).
/// Zero steady-state heap allocations.
/// </summary>
public sealed class StorytellerTensionEngine
{
    public StorytellerPersonality Personality { get; set; } = StorytellerPersonality.CassandraClassic;
    public float DifficultyMultiplier { get; set; } = 1.0f;
    public float TimeScaleMultiplier { get; set; } = 1.0f;

    // Cycle tracking
    public long CycleTicksElapsed { get; private set; } = 0;
    public long LullTicksRemaining { get; private set; } = 0;
    public float CurrentTension { get; private set; } = 0.0f;
    private bool _minorIncidentFiredInCycle;

    // Baseline cycle lengths in discrete simulation ticks (1 day = 60,000 ticks)
    // Cassandra: 4.6 days ramp/on-phase (276,000 ticks), then 6.0 days lull (360,000 ticks)
    public const long CassandraOnPhaseTicks = (long)(4.6f * NeedConstants.TicksPerDay);
    public const long CassandraLullTicks = (long)(6.0f * NeedConstants.TicksPerDay);

    // Phoebe: 8.0 days on-phase, then 12.0 days lull (720,000 ticks)
    public const long PhoebeOnPhaseTicks = (long)(8.0f * NeedConstants.TicksPerDay);
    public const long PhoebeLullTicks = (long)(12.0f * NeedConstants.TicksPerDay);

    /// <summary>
    /// Computes threat/raid points based on colonist population, colony wealth, difficulty,
    /// and psychological feedback dampening from colony average mood.
    /// P = (pawnCount * 40 + wealth * 0.005) * difficulty * moodDampener.
    /// </summary>
    public float ComputeThreatPoints(int colonistCount, float colonyWealth, float averageColonyMood01)
    {
        float popPoints = MathF.Max(1, colonistCount) * 40.0f;
        float wealthPoints = MathF.Max(0.0f, colonyWealth) * 0.005f;
        float basePoints = (popPoints + wealthPoints) * MathF.Max(0.1f, DifficultyMultiplier);

        // Psychological sympathy dampening:
        // If colonists are deeply stressed / broken (mood < 0.25), scale threat down by up to 50%
        float mood = Math.Clamp(averageColonyMood01, 0.0f, 1.0f);
        float moodMultiplier = 1.0f;
        if (mood < 0.25f)
        {
            float stressSeverity = (0.25f - mood) / 0.25f; // 0.0 to 1.0
            moodMultiplier = 1.0f - (stressSeverity * 0.50f); // Drops down to 0.50x
        }
        else if (mood > 0.75f)
        {
            // Complacent colony with high mood receives slight threat bonus (+15%)
            float excessMood = (mood - 0.75f) / 0.25f;
            moodMultiplier = 1.0f + (excessMood * 0.15f);
        }

        return MathF.Max(35.0f, basePoints * moodMultiplier);
    }

    /// <summary>
    /// Advances storyteller pacing over simulation ticks (1Hz) and evaluates potential incidents.
    /// </summary>
    public IncidentEvaluationResult StepStoryteller(
        ulong currentTick,
        int colonistCount,
        float colonyWealth,
        float averageColonyMood01,
        long elapsedTicks = 1,
        float pseudoRandomRoll01 = 0.5f)
    {
        long scaledTicks = Math.Max(1L, (long)(elapsedTicks * Math.Clamp(TimeScaleMultiplier, 0.1f, 120.0f)));
        CycleTicksElapsed += scaledTicks;

        switch (Personality)
        {
            case StorytellerPersonality.CassandraClassic:
                return StepCassandraPacing(colonistCount, colonyWealth, averageColonyMood01, scaledTicks, pseudoRandomRoll01);

            case StorytellerPersonality.PhoebeChillax:
                return StepPhoebePacing(colonistCount, colonyWealth, averageColonyMood01, scaledTicks, pseudoRandomRoll01);

            case StorytellerPersonality.RandyRandom:
                return StepRandyPacing(colonistCount, colonyWealth, averageColonyMood01, scaledTicks, pseudoRandomRoll01);

            default:
                return IncidentEvaluationResult.NoIncident;
        }
    }

    private IncidentEvaluationResult StepCassandraPacing(
        int colonistCount,
        float colonyWealth,
        float averageColonyMood,
        long elapsedTicks,
        float randomRoll)
    {
        // If in lull phase, count down lull
        if (LullTicksRemaining > 0)
        {
            LullTicksRemaining -= elapsedTicks;
            CurrentTension = MathF.Max(0.0f, CurrentTension - (0.0001f * elapsedTicks));
            return IncidentEvaluationResult.NoIncident;
        }

        // On-phase: tension ramps up linearly from 0.0 to 1.0
        float progress = Math.Clamp((float)CycleTicksElapsed / CassandraOnPhaseTicks, 0.0f, 1.0f);
        CurrentTension = progress;

        // If cycle completes on-phase or tension reaches peak, roll for major threat
        if (CycleTicksElapsed >= CassandraOnPhaseTicks)
        {
            // Trigger major threat incident and enter lull
            CycleTicksElapsed = 0;
            LullTicksRemaining = CassandraLullTicks;
            CurrentTension = 1.0f;
            _minorIncidentFiredInCycle = false;

            float points = ComputeThreatPoints(colonistCount, colonyWealth, averageColonyMood);
            IncidentDefId id = (randomRoll > 0.5f) ? IncidentDefId.HostileRaid : IncidentDefId.ManhunterPack;

            return new IncidentEvaluationResult
            {
                IncidentId = id,
                Category = IncidentCategory.MajorThreat,
                ThreatPoints = points,
                Triggered = true
            };
        }

        // Minor incidents during on-phase ramp (e.g. at 50% tension), latched once per cycle
        if (!_minorIncidentFiredInCycle && progress >= 0.50f && progress <= 0.52f && randomRoll < 0.20f)
        {
            _minorIncidentFiredInCycle = true;
            float points = ComputeThreatPoints(colonistCount, colonyWealth, averageColonyMood) * 0.4f;
            return new IncidentEvaluationResult
            {
                IncidentId = IncidentDefId.MadAnimal,
                Category = IncidentCategory.MinorThreat,
                ThreatPoints = points,
                Triggered = true
            };
        }

        return IncidentEvaluationResult.NoIncident;
    }

    private IncidentEvaluationResult StepPhoebePacing(
        int colonistCount,
        float colonyWealth,
        float averageColonyMood,
        long elapsedTicks,
        float randomRoll)
    {
        if (LullTicksRemaining > 0)
        {
            LullTicksRemaining -= elapsedTicks;
            CurrentTension = 0.0f;
            return IncidentEvaluationResult.NoIncident;
        }

        float progress = Math.Clamp((float)CycleTicksElapsed / PhoebeOnPhaseTicks, 0.0f, 1.0f);
        CurrentTension = progress;

        if (CycleTicksElapsed >= PhoebeOnPhaseTicks)
        {
            CycleTicksElapsed = 0;
            LullTicksRemaining = PhoebeLullTicks;
            CurrentTension = 1.0f;

            float points = ComputeThreatPoints(colonistCount, colonyWealth, averageColonyMood);
            return new IncidentEvaluationResult
            {
                IncidentId = IncidentDefId.HostileRaid,
                Category = IncidentCategory.MajorThreat,
                ThreatPoints = points,
                Triggered = true
            };
        }

        return IncidentEvaluationResult.NoIncident;
    }

    private IncidentEvaluationResult StepRandyPacing(
        int colonistCount,
        float colonyWealth,
        float averageColonyMood,
        long elapsedTicks,
        float randomRoll)
    {
        // Randy Random: tension varies stochastically with no fixed lulls
        CurrentTension = randomRoll;

        // Roll probability per hour (~every 2,500 ticks)
        if (CycleTicksElapsed % NeedConstants.TicksPerHour < elapsedTicks)
        {
            if (randomRoll < 0.05f) // 5% chance per hour of a major or minor threat
            {
                float points = ComputeThreatPoints(colonistCount, colonyWealth, averageColonyMood) * (0.5f + randomRoll * 1.5f);
                IncidentDefId id = (randomRoll < 0.025f) ? IncidentDefId.HostileRaid : IncidentDefId.Infestation;

                return new IncidentEvaluationResult
                {
                    IncidentId = id,
                    Category = IncidentCategory.MajorThreat,
                    ThreatPoints = points,
                    Triggered = true
                };
            }
            else if (randomRoll > 0.95f) // 5% chance of positive cargo drop or trader
            {
                return new IncidentEvaluationResult
                {
                    IncidentId = IncidentDefId.CargoPods,
                    Category = IncidentCategory.MiscPositive,
                    ThreatPoints = 0.0f,
                    Triggered = true
                };
            }
        }

        return IncidentEvaluationResult.NoIncident;
    }
}
