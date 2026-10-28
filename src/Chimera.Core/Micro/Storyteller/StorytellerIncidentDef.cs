using System;

namespace Chimera.Core.Micro.Storyteller;

public enum StorytellerPersonality : byte
{
    CassandraClassic = 0,
    PhoebeChillax = 1,
    RandyRandom = 2
}

public enum IncidentCategory : byte
{
    None = 0,
    MajorThreat = 1,
    MinorThreat = 2,
    MiscPositive = 3,
    ClimateHazard = 4
}

public enum IncidentDefId : ushort
{
    None = 0,
    HostileRaid = 1,
    ManhunterPack = 2,
    Infestation = 3,
    MadAnimal = 4,
    Eclipse = 5,
    SolarFlare = 6,
    ToxicFallout = 7,
    HeatWave = 8,
    ColdSnap = 9,
    WandererJoins = 10,
    TradeCaravan = 11,
    CargoPods = 12
}

public readonly struct IncidentEvaluationResult
{
    public IncidentDefId IncidentId { get; init; }
    public IncidentCategory Category { get; init; }
    public float ThreatPoints { get; init; }
    public bool Triggered { get; init; }

    public static IncidentEvaluationResult NoIncident => new()
    {
        IncidentId = IncidentDefId.None,
        Category = IncidentCategory.None,
        ThreatPoints = 0.0f,
        Triggered = false
    };
}
