using System;

namespace Chimera.Core.Micro.Needs;

/// <summary>
/// Primary need types modeled after RimWorld pawn physiology and psychology.
/// </summary>
public enum NeedKind : byte
{
    Food = 0,
    Rest = 1,
    Joy = 2,
    Comfort = 3,
    Beauty = 4,
    Outdoors = 5,
    RoomSize = 6
}

/// <summary>
/// Recreation categories. Pawns build tolerance to repeated recreation types.
/// </summary>
public enum RecreationKind : byte
{
    Social = 0,
    Dexterity = 1,
    Literary = 2,
    Meditative = 3,
    Chemical = 4,
    Gluttonous = 5,
    Music = 6,
    Count = 7
}

/// <summary>
/// Chemical dependencies and drug addictions.
/// </summary>
public enum ChemicalKind : byte
{
    Alcohol = 0,
    Smokeleaf = 1,
    Psychite = 2,
    WakeUp = 3,
    GoJuice = 4,
    Count = 5
}

/// <summary>
/// Need threshold indicators for discrete alert states while preserving continuous underlying dynamics.
/// </summary>
public enum HungerStage : byte
{
    Satiated = 0,
    Hungry = 1,
    Ravenous = 2,
    MalnourishedInitial = 3,
    BadlyMalnourished = 4,
    Starving = 5,
    AdvancedStarvation = 6,
    ExtremeStarvation = 7
}

public enum RestStage : byte
{
    Rested = 0,
    Drowsy = 1,
    Tired = 2,
    Exhausted = 3
}

public static class NeedConstants
{
    // Rates per 1Hz simulation tick (1 day = 60,000 ticks)
    public const long TicksPerDay = 60_000L;
    public const long TicksPerHour = 2_500L;

    // Food decay: standard human pawn consumes ~1.6 nutrition per day
    public const float BaseFoodDecayPerDay = 1.0f;
    public const float BaseFoodDecayPerTick = BaseFoodDecayPerDay / TicksPerDay;

    // Rest decay: pawn tires over ~16 hours awake (0.667 days)
    public const float BaseRestDecayPerDay = 1.0f / 0.667f;
    public const float BaseRestDecayPerTick = BaseRestDecayPerDay / TicksPerDay;

    // Rest gain during sleep in standard bed: ~8 hours to fully rest (3.0 per day)
    public const float BaseRestGainPerTick = (1.0f / 0.333f) / TicksPerDay;

    // Joy decay: pawn seeks recreation every ~12-16 hours
    public const float BaseJoyDecayPerDay = 1.5f;
    public const float BaseJoyDecayPerTick = BaseJoyDecayPerDay / TicksPerDay;

    // Outdoors / Cabin fever decay: takes ~2 days indoors to develop severe cabin fever
    public const float OutdoorsDecayPerDay = 0.5f;
    public const float OutdoorsDecayPerTick = OutdoorsDecayPerDay / TicksPerDay;
    public const float OutdoorsRecoveryPerTick = (2.0f) / TicksPerDay;

    // Comfort approach rate: approaches target furniture comfort with half-life ~30 seconds (1,800 micro-ticks or 30 sim ticks)
    public const float ComfortApproachHalfLifeSeconds = 25.0f;

    // Beauty approach rate: fast eye adaptation half-life ~5 seconds
    public const float BeautyApproachHalfLifeSeconds = 5.0f;

    // Recreation tolerance build rate and recovery half life (approx 2 days to recover tolerance)
    public const float RecreationToleranceDecayPerTick = (1.0f / 2.0f) / TicksPerDay;
    public const float RecreationToleranceBuildPerJoyPoint = 0.25f;
}
