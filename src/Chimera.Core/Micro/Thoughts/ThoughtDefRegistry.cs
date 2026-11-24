using System;

namespace Chimera.Core.Micro.Thoughts;

/// <summary>
/// Identifier for extensive RimWorld-inspired situational and memory thoughts.
/// </summary>
public enum StagedThoughtDefId : ushort
{
    None = 0,

    // Situational: Environment & Physical State
    AteWithoutTable = 1,
    ApparelNaked = 2,
    ApparelTattered = 3,
    InDarkness = 4,
    SoakedInRain = 5,
    SleptInBarracks = 6,
    SleptOutside = 7,
    SleptOnGround = 8,
    AwfulBedroom = 9,
    DecentBedroom = 10,
    ImpressiveBedroom = 11,

    // Situational: Personality & Expectations
    NightOwlInDaylight = 12,
    NightOwlAtNight = 13,
    UndergrounderIndoors = 14,
    UndergrounderOutdoors = 15,
    GreedyDiscontent = 16,
    JealousDiscontent = 17,

    // Memory: Moral & Violence
    AteHumanMeat = 18,
    AteCannibalFeast = 19,
    ButcheredHumanlikeCorpse = 20,
    WitnessedDeath = 21,
    KilledHumanlikeEnemy = 22,
    DefeatedHostileEntity = 23,
    KnowGuestOrganHarvested = 24,
    BloodlustKilledPawn = 25,
    BloodlustSawDeath = 26,

    // Memory: Social & Tragedy
    MyFriendDied = 27,
    MySpouseDied = 28,
    MyChildDied = 29,
    MyRivalDied = 30, // Schadenfreude
    AttendedParty = 31,
    RescuedByAlly = 32,
    Catharsis = 33,

    // Social Memories
    Chitchat = 34,
    DeepTalk = 35,
    Slighted = 36,
    Insulted = 37,
    KindWords = 38,

    // Subterranean Pharmacological Consumables (Law I, VIII, XI)
    HeartyDwarvenAleWarmth = 39,
    CinderTinctureRelief = 40,
    AlcoholHangover = 41
}

/// <summary>
/// Immutable definition metadata for a thought memory or situational effect.
/// </summary>
public readonly struct ThoughtMetadata
{
    public StagedThoughtDefId DefId { get; init; }
    public string Name { get; init; }
    public float BaseMoodOffset { get; init; }
    public float BaseOpinionOffset { get; init; }
    public long DefaultDurationTicks { get; init; }
    public float HalfLifeTicks { get; init; }
    public int MaxStackCount { get; init; }
    public float StackEffectMultiplier { get; init; }

    public ThoughtMetadata(
        StagedThoughtDefId defId,
        string name,
        float baseMoodOffset,
        float baseOpinionOffset,
        long defaultDurationTicks,
        float halfLifeTicks,
        int maxStackCount = 1,
        float stackEffectMultiplier = 1.0f)
    {
        DefId = defId;
        Name = name;
        BaseMoodOffset = baseMoodOffset;
        BaseOpinionOffset = baseOpinionOffset;
        DefaultDurationTicks = defaultDurationTicks;
        HalfLifeTicks = halfLifeTicks;
        MaxStackCount = maxStackCount;
        StackEffectMultiplier = stackEffectMultiplier;
    }
}

/// <summary>
/// Central registry providing O(1) metadata lookup for all codified thoughts.
/// </summary>
public static class ThoughtDefRegistry
{
    private const long TicksPerDay = 60_000L;

    public static ThoughtMetadata GetMetadata(StagedThoughtDefId defId) => defId switch
    {
        // Situational
        StagedThoughtDefId.AteWithoutTable => new(defId, "Ate without table", -3.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.ApparelNaked => new(defId, "Naked", -6.0f, 0.0f, 0, 0),
        StagedThoughtDefId.ApparelTattered => new(defId, "Tattered apparel", -4.0f, 0.0f, 0, 0),
        StagedThoughtDefId.InDarkness => new(defId, "Darkness", -5.0f, 0.0f, 0, 0),
        StagedThoughtDefId.SoakedInRain => new(defId, "Soaked in rain", -4.0f, 0.0f, TicksPerDay / 12, TicksPerDay / 24),
        StagedThoughtDefId.SleptInBarracks => new(defId, "Slept in barracks", -4.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.SleptOutside => new(defId, "Slept outside", -4.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.SleptOnGround => new(defId, "Slept on ground", -4.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.AwfulBedroom => new(defId, "Awful bedroom", -4.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.DecentBedroom => new(defId, "Decent bedroom", 2.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.ImpressiveBedroom => new(defId, "Impressive bedroom", 5.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.NightOwlInDaylight => new(defId, "Night owl awake during day", -10.0f, 0.0f, 0, 0),
        StagedThoughtDefId.NightOwlAtNight => new(defId, "Night owl awake at night", 16.0f, 0.0f, 0, 0),
        StagedThoughtDefId.UndergrounderIndoors => new(defId, "Undergrounder comfortable indoors", 5.0f, 0.0f, 0, 0),
        StagedThoughtDefId.UndergrounderOutdoors => new(defId, "Undergrounder exposed outdoors", -8.0f, 0.0f, 0, 0),
        StagedThoughtDefId.GreedyDiscontent => new(defId, "Greedy for impressive room", -8.0f, 0.0f, 0, 0),
        StagedThoughtDefId.JealousDiscontent => new(defId, "Jealous of peer's bedroom", -8.0f, 0.0f, 0, 0),

        // Memory: Moral
        StagedThoughtDefId.AteHumanMeat => new(defId, "Ate cooked human meat", -15.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.AteCannibalFeast => new(defId, "Cannibal feast", 15.0f, 0.0f, TicksPerDay, TicksPerDay / 2),
        StagedThoughtDefId.ButcheredHumanlikeCorpse => new(defId, "We butchered humanlike", -6.0f, 0.0f, 6 * TicksPerDay, 3 * TicksPerDay),
        StagedThoughtDefId.WitnessedDeath => new(defId, "Witnessed death with blood", -5.0f, 0.0f, TicksPerDay, TicksPerDay / 2, 5, 0.8f),
        StagedThoughtDefId.KilledHumanlikeEnemy => new(defId, "Killed humanlike enemy", 4.0f, 0.0f, 3 * TicksPerDay, (long)(1.5f * TicksPerDay)),
        StagedThoughtDefId.DefeatedHostileEntity => new(defId, "Defeated hostile threat", 3.0f, 0.0f, 2 * TicksPerDay, TicksPerDay),
        StagedThoughtDefId.KnowGuestOrganHarvested => new(defId, "Guest organ harvested", -5.0f, 0.0f, 8 * TicksPerDay, 4 * TicksPerDay),
        StagedThoughtDefId.BloodlustKilledPawn => new(defId, "Bloodlust killed someone", 12.0f, 0.0f, 4 * TicksPerDay, 2 * TicksPerDay, 5, 0.8f),
        StagedThoughtDefId.BloodlustSawDeath => new(defId, "Bloodlust saw someone die", 8.0f, 0.0f, 2 * TicksPerDay, TicksPerDay, 3, 0.8f),

        // Memory: Social & Tragedy
        StagedThoughtDefId.MyFriendDied => new(defId, "My friend died", -10.0f, 0.0f, 20 * TicksPerDay, 10 * TicksPerDay),
        StagedThoughtDefId.MySpouseDied => new(defId, "My spouse died", -30.0f, 0.0f, 30 * TicksPerDay, 15 * TicksPerDay),
        StagedThoughtDefId.MyChildDied => new(defId, "My child died", -30.0f, 0.0f, 30 * TicksPerDay, 15 * TicksPerDay),
        StagedThoughtDefId.MyRivalDied => new(defId, "My rival died", 10.0f, 0.0f, 10 * TicksPerDay, 5 * TicksPerDay),
        StagedThoughtDefId.AttendedParty => new(defId, "Attended colony party", 8.0f, 0.0f, (long)(1.5f * TicksPerDay), (long)(0.75f * TicksPerDay)),
        StagedThoughtDefId.RescuedByAlly => new(defId, "Rescued by ally", 15.0f, 25.0f, 30 * TicksPerDay, 15 * TicksPerDay),
        StagedThoughtDefId.Catharsis => new(defId, "Catharsis post-break", 40.0f, 0.0f, (long)(2.5f * TicksPerDay), (long)(1.25f * TicksPerDay)),

        // Interpersonal
        StagedThoughtDefId.Chitchat => new(defId, "Chitchat", 0.0f, 0.66f, 5 * TicksPerDay, (long)(2.5f * TicksPerDay), 300, 1.0f),
        StagedThoughtDefId.DeepTalk => new(defId, "Deep talk", 0.0f, 15.0f, 20 * TicksPerDay, 10 * TicksPerDay, 10, 0.9f),
        StagedThoughtDefId.Slighted => new(defId, "Slighted", 0.0f, -5.0f, 20 * TicksPerDay, 10 * TicksPerDay, 10, 0.9f),
        StagedThoughtDefId.Insulted => new(defId, "Insulted", -5.0f, -15.0f, 20 * TicksPerDay, 10 * TicksPerDay, 10, 0.9f),
        StagedThoughtDefId.KindWords => new(defId, "Kind words", 5.0f, 15.0f, 20 * TicksPerDay, 10 * TicksPerDay, 10, 0.9f),

        // Subterranean Pharmacological Consumables
        StagedThoughtDefId.HeartyDwarvenAleWarmth => new(defId, "Warmth & Camaraderie", 10.0f, 5.0f, TicksPerDay / 4, TicksPerDay / 8),
        StagedThoughtDefId.CinderTinctureRelief => new(defId, "Soothing Herbal Warmth", 6.0f, 0.0f, TicksPerDay / 6, TicksPerDay / 12),
        StagedThoughtDefId.AlcoholHangover => new(defId, "Alcohol Hangover", -8.0f, -5.0f, TicksPerDay / 6, TicksPerDay / 12),

        _ => new(StagedThoughtDefId.None, "None", 0.0f, 0.0f, 0, 0)
    };
}
