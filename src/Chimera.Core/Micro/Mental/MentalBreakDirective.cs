using System;

namespace Chimera.Core.Micro.Mental;

public enum StagedBreakTier : byte
{
    None = 0,
    Minor = 1,
    Major = 2,
    Extreme = 3
}

public enum StagedBreakKind : byte
{
    None = 0,

    // Minor breaks
    BingingFood = 1,
    InsultingSpree = 2,
    WanderingSad = 3,
    HideInOwnRoom = 4,

    // Major breaks
    Tantrum = 5,
    TargetedTantrum = 6,
    CorpseObsession = 7,
    WanderingPsychotic = 8,

    // Extreme breaks
    Berserk = 9,
    FireStartingSpree = 10,
    Slaughterer = 11,
    BingingDrugExtreme = 12,
    MurderousRage = 13,
    Catatonia = 14
}

/// <summary>
/// Actionable directive issued by the mental break state machine to drive AI behavior during breakdown.
/// Blittable unmanaged struct.
/// </summary>
public struct MentalBreakDirective
{
    public StagedBreakKind Kind;
    public StagedBreakTier Tier;
    public ulong TargetEntityId;      // For MurderousRage, TargetedTantrum, InsultingSpree
    public long StartTick;
    public long DurationTicks;
    public long RemainingTicks;
    public bool IsViolent;
    public bool AllowsArrest;
    public float CatharsisBonus;

    public readonly bool IsActive => Kind != StagedBreakKind.None && RemainingTicks > 0;

    public static MentalBreakDirective None => default;
}
