using System;

namespace Chimera.Core.Director;

/// <summary>
/// Storyteller personality profiles governing dramatic tension curves and incident pacing.
/// </summary>
public enum StorytellerArchetype : byte
{
    CassandraClassic = 0,
    RandyRandom = 1,
    PhoebeChillax = 2
}

/// <summary>
/// Current dramatic beat phase within the storyteller tension pacing cycle.
/// </summary>
public enum NarrativeBeatPhase : byte
{
    CalmBuilding = 0,
    TensionPeak = 1,
    ClimaxIncident = 2,
    PostIncidentGracePeriod = 3
}

/// <summary>
/// Immutable result of a dramatic tension and threat point budget evaluation.
/// Pure C# unmanaged struct, zero heap allocations.
/// </summary>
public readonly struct TensionEvaluationResult
{
    public float NormalizedTension { get; init; }      // 0.0 to 1.0
    public NarrativeBeatPhase BeatPhase { get; init; }
    public float ThreatPointsBudget { get; init; }     // e.g. 50.0 to 5000.0
    public bool IncidentTriggerRecommended { get; init; }

    public TensionEvaluationResult(
        float normalizedTension,
        NarrativeBeatPhase beatPhase,
        float threatPointsBudget,
        bool incidentTriggerRecommended)
    {
        NormalizedTension = Math.Clamp(normalizedTension, 0.0f, 1.0f);
        BeatPhase = beatPhase;
        ThreatPointsBudget = MathF.Max(0.0f, threatPointsBudget);
        IncidentTriggerRecommended = incidentTriggerRecommended;
    }
}

/// <summary>
/// Deterministic tension curve evaluator modeling RimWorld/Dwarf Fortress storyteller pacing.
/// Pure C# - no external dependencies, zero heap allocation.
/// </summary>
public static class TensionCurveModel
{
    // 60 Hz micro-ticks: 1 in-game hour = 3600 ticks, 1 in-game day = 86400 ticks (24 hours).
    public const ulong TicksPerHour = 3600;
    public const ulong TicksPerDay = 86400;

    // Cassandra cycle: ~10 in-game days per wave (864,000 ticks)
    public const ulong CassandraCycleLengthTicks = 10 * TicksPerDay;
    // Phoebe cycle: ~16 in-game days per wave
    public const ulong PhoebeCycleLengthTicks = 16 * TicksPerDay;

    /// <summary>
    /// Evaluates current dramatic tension, active beat phase, and threat point budget.
    /// </summary>
    public static TensionEvaluationResult Evaluate(
        ulong currentMicroTick,
        ulong lastMajorIncidentTick,
        StorytellerArchetype archetype,
        float colonyWealth,
        int pawnCount,
        uint randomSeed = 1337)
    {
        colonyWealth = MathF.Max(0.0f, colonyWealth);
        pawnCount = Math.Max(1, pawnCount);

        // Wealth scaling: logarithmic-linear hybrid wealth curve
        float wealthFactor = 1.0f + MathF.Log10(1.0f + colonyWealth / 1000.0f) * 0.75f;
        float pawnFactor = 1.0f + (pawnCount - 1) * 0.25f;
        float baseThreatPoints = 80.0f * wealthFactor * pawnFactor;

        ulong ticksSinceIncident = currentMicroTick >= lastMajorIncidentTick
            ? (currentMicroTick - lastMajorIncidentTick)
            : 0;

        float normalizedTension;
        NarrativeBeatPhase beatPhase;
        bool recommendIncident = false;

        switch (archetype)
        {
            case StorytellerArchetype.RandyRandom:
            {
                // Pseudo-random pseudo-chaotic Poisson-like distribution seeded by tick chunk (every 10 minutes = 36,000 ticks)
                ulong tickInterval = currentMicroTick / 36000UL;
                uint hash = HashTick(tickInterval, randomSeed);
                float randValue = (hash % 10000) / 10000.0f; // 0.0 to 1.0

                // Tension wanders unpredictably
                normalizedTension = Math.Clamp(randValue, 0.05f, 0.98f);

                if (normalizedTension > 0.82f && ticksSinceIncident > TicksPerHour * 3)
                {
                    beatPhase = NarrativeBeatPhase.ClimaxIncident;
                    recommendIncident = true;
                }
                else if (normalizedTension > 0.60f)
                {
                    beatPhase = NarrativeBeatPhase.TensionPeak;
                }
                else if (ticksSinceIncident < TicksPerHour * 2)
                {
                    beatPhase = NarrativeBeatPhase.PostIncidentGracePeriod;
                }
                else
                {
                    beatPhase = NarrativeBeatPhase.CalmBuilding;
                }
                break;
            }

            case StorytellerArchetype.PhoebeChillax:
            {
                // Extended calm, long grace periods
                ulong cycleOffset = currentMicroTick % PhoebeCycleLengthTicks;
                float cycleFraction = (float)cycleOffset / PhoebeCycleLengthTicks; // 0.0 to 1.0

                if (cycleFraction < 0.65f)
                {
                    beatPhase = NarrativeBeatPhase.CalmBuilding;
                    normalizedTension = 0.15f + cycleFraction * 0.40f; // 0.15 to 0.41
                }
                else if (cycleFraction < 0.85f)
                {
                    beatPhase = NarrativeBeatPhase.TensionPeak;
                    normalizedTension = 0.41f + (cycleFraction - 0.65f) * 2.0f; // 0.41 to 0.81
                }
                else if (cycleFraction < 0.90f)
                {
                    beatPhase = NarrativeBeatPhase.ClimaxIncident;
                    normalizedTension = 0.85f;
                    recommendIncident = ticksSinceIncident > TicksPerDay * 2;
                }
                else
                {
                    beatPhase = NarrativeBeatPhase.PostIncidentGracePeriod;
                    normalizedTension = 0.20f;
                }
                break;
            }

            case StorytellerArchetype.CassandraClassic:
            default:
            {
                // Structured sine wave with grace periods
                ulong cycleOffset = currentMicroTick % CassandraCycleLengthTicks;
                float cycleFraction = (float)cycleOffset / CassandraCycleLengthTicks; // 0.0 to 1.0

                if (cycleFraction < 0.45f)
                {
                    beatPhase = NarrativeBeatPhase.CalmBuilding;
                    // Gradual linear rise from 0.20 to 0.60
                    normalizedTension = 0.20f + (cycleFraction / 0.45f) * 0.40f;
                }
                else if (cycleFraction < 0.70f)
                {
                    beatPhase = NarrativeBeatPhase.TensionPeak;
                    // Climbing into high dramatic pressure
                    float peakFraction = (cycleFraction - 0.45f) / 0.25f;
                    normalizedTension = 0.60f + peakFraction * 0.25f; // 0.60 to 0.85
                }
                else if (cycleFraction < 0.85f)
                {
                    beatPhase = NarrativeBeatPhase.ClimaxIncident;
                    normalizedTension = 0.85f + ((cycleFraction - 0.70f) / 0.15f) * 0.10f; // 0.85 to 0.95
                    recommendIncident = ticksSinceIncident > TicksPerHour * 8;
                }
                else
                {
                    beatPhase = NarrativeBeatPhase.PostIncidentGracePeriod;
                    float graceFraction = (cycleFraction - 0.85f) / 0.15f;
                    normalizedTension = 0.95f - graceFraction * 0.75f; // Drops back to 0.20
                }
                break;
            }
        }

        // Threat point budget modulates with dramatic tension
        float finalThreatPoints = baseThreatPoints * (0.4f + normalizedTension * 1.2f);

        return new TensionEvaluationResult(
            normalizedTension: normalizedTension,
            beatPhase: beatPhase,
            threatPointsBudget: finalThreatPoints,
            incidentTriggerRecommended: recommendIncident
        );
    }

    private static uint HashTick(ulong tick, uint seed)
    {
        uint h = seed ^ (uint)(tick & 0xFFFFFFFF);
        h ^= (uint)(tick >> 32);
        h ^= h >> 16;
        h *= 0x85ebca6b;
        h ^= h >> 13;
        h *= 0xc2b2ae35;
        h ^= h >> 16;
        return h;
    }
}
