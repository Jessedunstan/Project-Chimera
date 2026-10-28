using System;
using System.Collections.Generic;

namespace Chimera.Core.Director;

/// <summary>
/// Focal pawn telemetry digest captured for narrative dramatic tension evaluation.
/// </summary>
public readonly struct FocalPawnDigest
{
    public uint PawnId { get; init; }
    public string Name { get; init; }
    public float MoodSlider { get; init; }        // 0.0 to 1.0
    public float MovingCapacity { get; init; }    // 0.0 to 1.0
    public float HealthPercentage { get; init; }  // 0.0 to 1.0
    public bool MentalBreakImminent { get; init; }
    public string DominantThought { get; init; }

    public FocalPawnDigest(
        uint pawnId,
        string name,
        float moodSlider,
        float movingCapacity,
        float healthPercentage,
        bool mentalBreakImminent,
        string dominantThought)
    {
        PawnId = pawnId;
        Name = name ?? string.Empty;
        MoodSlider = Math.Clamp(moodSlider, 0.0f, 1.0f);
        MovingCapacity = Math.Clamp(movingCapacity, 0.0f, 1.0f);
        HealthPercentage = Math.Clamp(healthPercentage, 0.0f, 1.0f);
        MentalBreakImminent = mentalBreakImminent;
        DominantThought = dominantThought ?? string.Empty;
    }
}

/// <summary>
/// Telemetry digest published by Chimera.Core for consumption by the asynchronous Narrative Director.
/// Zero lock contention; immutable snapshot data model.
/// </summary>
public sealed class SimTelemetrySnapshot
{
    public ulong MicroTickIndex { get; init; }
    public float AggregateTensionSlider { get; init; }
    public string CurrentArcName { get; init; } = "CalmBeforeStorm";
    public float ThreatPointsBudget { get; init; }
    public float AmbientTemperatureK { get; init; } = 293.15f;
    public float WeatherIntensity { get; init; }
    public IReadOnlyList<FocalPawnDigest> FocalPawns { get; init; } = Array.Empty<FocalPawnDigest>();
    public IReadOnlyList<string> RecentLedgerEvents { get; init; } = Array.Empty<string>();

    public SimTelemetrySnapshot(
        ulong microTickIndex,
        float aggregateTensionSlider,
        string currentArcName,
        float threatPointsBudget,
        float ambientTemperatureK,
        float weatherIntensity,
        IReadOnlyList<FocalPawnDigest>? focalPawns = null,
        IReadOnlyList<string>? recentLedgerEvents = null)
    {
        MicroTickIndex = microTickIndex;
        AggregateTensionSlider = Math.Clamp(aggregateTensionSlider, 0.0f, 1.0f);
        CurrentArcName = currentArcName ?? "Calm";
        ThreatPointsBudget = MathF.Max(0.0f, threatPointsBudget);
        AmbientTemperatureK = ambientTemperatureK;
        WeatherIntensity = Math.Clamp(weatherIntensity, 0.0f, 1.0f);
        FocalPawns = focalPawns ?? Array.Empty<FocalPawnDigest>();
        RecentLedgerEvents = recentLedgerEvents ?? Array.Empty<string>();
    }
}
