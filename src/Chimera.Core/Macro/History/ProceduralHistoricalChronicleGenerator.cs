using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Social;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.History;

public enum HistoricalEraKind : byte
{
    AgeOfMyth = 0,
    AgeOfLegends = 1,
    AgeOfHeroes = 2,
    AgeOfNecromancy = 3
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalCivilizationRecord
{
    public readonly int CivilizationId;
    public readonly byte SpeciesId;
    public readonly ushort FoundedYear;
    public readonly FixedString64 Name;
    public readonly FixedString64 RulerName;
    public readonly int CapitalX;
    public readonly int CapitalY;
    public readonly int CapitalZ;
    public readonly byte IsActive;

    public HistoricalCivilizationRecord(
        int civilizationId,
        byte speciesId,
        ushort foundedYear,
        FixedString64 name,
        FixedString64 rulerName,
        int capitalX, int capitalY, int capitalZ,
        bool isActive = true)
    {
        CivilizationId = civilizationId;
        SpeciesId = speciesId;
        FoundedYear = foundedYear;
        Name = name;
        RulerName = rulerName;
        CapitalX = capitalX;
        CapitalY = capitalY;
        CapitalZ = capitalZ;
        IsActive = (byte)(isActive ? 1 : 0);
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalArtifactRecord
{
    public readonly int ArtifactId;
    public readonly SimItemArchetypeId ArchetypeId;
    public readonly MaterialId Material;
    public readonly ushort CreatedYear;
    public readonly FixedString64 Name;
    public readonly FixedString64 CreatorName;
    public readonly int LocationX;
    public readonly int LocationY;
    public readonly int LocationZ;

    public HistoricalArtifactRecord(
        int artifactId,
        SimItemArchetypeId archetypeId,
        MaterialId material,
        ushort createdYear,
        FixedString64 name,
        FixedString64 creatorName,
        int locationX, int locationY, int locationZ)
    {
        ArtifactId = artifactId;
        ArchetypeId = archetypeId;
        Material = material;
        CreatedYear = createdYear;
        Name = name;
        CreatorName = creatorName;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct NecromancerSpireRecord
{
    public readonly int TowerId;
    public readonly ushort YearErected;
    public readonly FixedString64 TowerName;
    public readonly FixedString64 NecromancerName;
    public readonly FixedString64 DeathSlabName;
    public readonly int LocationX;
    public readonly int LocationY;
    public readonly int LocationZ;
    public readonly int UndeadMinions;

    public NecromancerSpireRecord(
        int towerId,
        ushort yearErected,
        FixedString64 towerName,
        FixedString64 necromancerName,
        FixedString64 deathSlabName,
        int locationX, int locationY, int locationZ,
        int undeadMinions)
    {
        TowerId = towerId;
        YearErected = yearErected;
        TowerName = towerName;
        NecromancerName = necromancerName;
        DeathSlabName = deathSlabName;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
        UndeadMinions = undeadMinions;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct LiveChronicleEntry
{
    public readonly uint EntryId;
    public readonly ulong MicroTick;
    public readonly int Year;
    public readonly uint DayIndex;
    public readonly HistoricalEventType EventType;
    public readonly byte IsPeerNote;
    public readonly byte Severity; // 0 = Info, 1 = Positive, 2 = Alert
    public readonly int PrimaryId;
    public readonly int SecondaryId;
    public readonly FixedString64 Headline;

    public LiveChronicleEntry(
        uint entryId,
        ulong microTick,
        int year,
        uint dayIndex,
        HistoricalEventType eventType,
        bool isPeerNote,
        byte severity,
        int primaryId,
        int secondaryId,
        FixedString64 headline)
    {
        EntryId = entryId;
        MicroTick = microTick;
        Year = year;
        DayIndex = dayIndex;
        EventType = eventType;
        IsPeerNote = (byte)(isPeerNote ? 1 : 0);
        Severity = severity;
        PrimaryId = primaryId;
        SecondaryId = secondaryId;
        Headline = headline;
    }
}

/// <summary>
/// Deterministic procedural world history chronicle generator.
/// Simulates 2,000+ years (a slider) before play starts. Realms grow, and they fall to famine, war, plague or schism.
/// Successor realms rise from the ruins or split off, so the world at the last year is not empty or frozen.
/// The ledger keeps detailed events only for the most recent years (the detail window). The older history stays
/// as compact fixed-size era summaries in pre-sized arrays. After start-up, a year step makes no heap allocation.
/// Satisfies Law I (Model-View Invariants), Law IV (Voxel Primacy), Law V (Zero Hardcoding), and Law XI (The DF Test).
/// </summary>
public sealed class ProceduralHistoricalChronicleGenerator
{
    public const ulong MicroTicksPerYear = 2_592_000UL; // 12 discrete 60Hz days per historical year

    /// <summary>Buffer capacity: one lineage (people) for each founding realm. Index 4 is the Sky Nomads.</summary>
    public const int LineageCount = 5;
    /// <summary>Buffer capacity: the most eras that one lineage can keep. A lineage near this limit cannot fall again.</summary>
    public const int MaxErasPerLineage = 128;
    private const int YearsPerCentury = 100; // calendar constant
    private const int SkyNomadLineageIndex = 4;
    private const int CapitalSearchSamples = 64; // search effort: candidate points for each founding capital
    private const int SuccessorLandAttempts = 8; // search effort: draws for a successor capital on land
    private const int RoughnessProbeMeters = 8; // half of a 16 m chunk: probe distance that measures broken ground
    private const int WorldBoundMeters = 500; // project rule: spawns and landmarks stay within +/-500 m of the origin
    /// <summary>Ledger capacity that the history leaves free for start-up and runtime events (buffer capacity).</summary>
    public const int LedgerReserveEvents = 256;
    private const int LandmarkEventMax = 5; // 3 spire events + at most 2 sky-tech leaks go to the ledger at any year

    private enum LineagePhase : byte { Unfounded, Reign, Ruins, SchismPending }

    private struct LineageState
    {
        public LineagePhase Phase;
        public float Population;
        public float Stability;
        public int PolityId;
        public ushort FoundingYear;
        public int FoundingX;
        public int FoundingZ;
        public bool EraOpen;
        public ushort EraStartYear;
        public int EraPeak;
        public ushort Rulers;
        public ushort Wars;
        public CivilizationFallCause LastShock;
        public int CenturyPeak;
        public int EraCount;
        public int EraFounding;
        public int SurvivorsAtFall;
        public int CenturyMin;
    }

    private readonly HistoricalCivilizationRecord[] _civilizations = new HistoricalCivilizationRecord[LineageCount];
    private readonly HistoricalArtifactRecord[] _artifacts = new HistoricalArtifactRecord[16];
    private int _artifactCount;

    private readonly NecromancerSpireRecord[] _spires = new NecromancerSpireRecord[4];
    private int _spireCount;

    // Bitmask of outsider civilizations (IDs 1..4) that acquired Sky Nomad Malachor V levitation tech during the 2,000-year sim
    private uint _outsiderSkyTechMask;

    private readonly LineageState[] _lineages = new LineageState[LineageCount];
    private readonly CivilizationEraSummary[] _eras = new CivilizationEraSummary[LineageCount * MaxErasPerLineage];
    private int _eraCount;
    private readonly HistoricalRuinSite[] _ruins = new HistoricalRuinSite[LineageCount * MaxErasPerLineage];
    private int _ruinCount;
    // Detail events wait in this ring until the end, so that a full ring keeps the NEWEST years and the ledger keeps its reserve.
    private HistoricalEvent[] _detailRing = Array.Empty<HistoricalEvent>();
    private int _ringCapacity;
    private int _ringHead;
    private int _ringCount;
    private int _detailDropped;
    private int _oldestDetailYear;
    private CenturyPopulationSample[] _centuries = Array.Empty<CenturyPopulationSample>();
    private int _centuriesPerLineage;

    private HistoricalLedger? _ledger;
    private ChronicleTerrainQuery _terrain;
    private ChronicleHistorySettings _settings;
    private ulong _prng;
    private ulong _dynamicsPrng;
    private int _year;
    private int _detailStartYear;
    private int _necromancerTowerX;
    private int _necromancerTowerY;
    private int _necromancerTowerZ;
    private int _nextPolityId;
    private int _riseCount;
    private int _fallCount;
    private int _capitalFallbacks;

    public const int MaxLiveEntries = 64;
    private readonly LiveChronicleEntry[] _liveRing = new LiveChronicleEntry[MaxLiveEntries];
    private int _liveHead;
    private int _liveCount;
    private uint _nextLiveEntryId = 1;
    private ulong _liveVersion;

    /// <summary>The present-day realm of each lineage. CivilizationId is the lineage id (1..5). IsActive is 0 when the lineage is in ruins.</summary>
    public ReadOnlySpan<HistoricalCivilizationRecord> Civilizations => _civilizations;
    public ReadOnlySpan<HistoricalArtifactRecord> Artifacts => _artifacts.AsSpan(0, _artifactCount);
    public ReadOnlySpan<NecromancerSpireRecord> Spires => _spires.AsSpan(0, _spireCount);
    public int OutsidersWithSkyTechCount => System.Numerics.BitOperations.PopCount(_outsiderSkyTechMask);
    public bool OutsiderHasSkyTech(int civilizationId) =>
        civilizationId >= 1 && civilizationId <= 4 && ((_outsiderSkyTechMask & (1u << (civilizationId - 1))) != 0u);

    /// <summary>All closed eras of all lineages, in the order that they closed. Built at start-up; read-only after.</summary>
    public ReadOnlySpan<CivilizationEraSummary> Eras => _eras.AsSpan(0, _eraCount);
    /// <summary>
    /// Population of each lineage in each century (lineage-major: index = lineageIndex * CenturiesPerLineage + century - 1).
    /// Read-only seam for other modules, for example trait evolution over generations.
    /// </summary>
    public ReadOnlySpan<CenturyPopulationSample> CenturyPopulations => _centuries.AsSpan(0, LineageCount * _centuriesPerLineage);
    public int CenturiesPerLineage => _centuriesPerLineage;
    /// <summary>The simulated span, years.</summary>
    public int SpanYears => _settings.SpanYears;
    /// <summary>The last simulated year.</summary>
    public int CurrentYear => _year;
    /// <summary>The first year that has detailed events in the ledger.</summary>
    public int DetailStartYear => _detailStartYear;
    /// <summary>Successor realms that rose after the founding realms.</summary>
    public int RiseCount => _riseCount;
    /// <summary>Realms that fell.</summary>
    public int FallCount => _fallCount;
    /// <summary>Founding capitals that broke the land or spacing rule because no search sample met both.</summary>
    public int CapitalPlacementFallbacks => _capitalFallbacks;
    /// <summary>The capitals of all fallen realms, in the order of the falls. Built at start-up; read-only after.</summary>
    public ReadOnlySpan<HistoricalRuinSite> RuinSites => _ruins.AsSpan(0, _ruinCount);
    /// <summary>Detail events that did not fit the ledger (the oldest ones are dropped first).</summary>
    public int DetailEventsDropped => _detailDropped;
    /// <summary>The year of the oldest detail event in the ledger. 0 when there is none.</summary>
    public int OldestDetailYear => _oldestDetailYear;
    public int LiveEntryCount => _liveCount;
    public ulong LiveEntryVersion => _liveVersion;

    /// <summary>
    /// Records a live peer observation/gossip note from <see cref="PeerNoteAndMoraleEngine"/> into
    /// the fixed-capacity live colony chronicle ring buffer and optional <see cref="HistoricalLedger"/> (0B GC).
    /// </summary>
    public uint RecordLivePeerNote(
        in PeerObservationNote note,
        ulong microTick,
        HistoricalLedger? ledger = null)
    {
        byte severity = note.Category switch
        {
            PeerNoteCategory.MoraleWarning or PeerNoteCategory.IsolationConcern => 2,
            PeerNoteCategory.TrustBond or PeerNoteCategory.WorkProgress or PeerNoteCategory.TavernInvite => 1,
            _ => 0
        };

        int year = _year > 0 ? _year + (int)(microTick / MicroTicksPerYear) : 1 + (int)(microTick / MicroTicksPerYear);
        uint entryId = _nextLiveEntryId++;
        var entry = new LiveChronicleEntry(
            entryId,
            microTick,
            year,
            note.DayIndex,
            HistoricalEventType.PeerObservation,
            isPeerNote: true,
            severity,
            note.ObserverId,
            note.SubjectId,
            note.Summary);

        _liveRing[_liveHead] = entry;
        _liveHead = (_liveHead + 1) % MaxLiveEntries;
        if (_liveCount < MaxLiveEntries) _liveCount++;
        _liveVersion++;

        var targetLedger = ledger ?? _ledger;
        if (targetLedger != null)
        {
            Span<char> charBuf = stackalloc char[FixedString64.MaxCapacity];
            int charLen = note.Summary.CopyTo(charBuf);
            targetLedger.RecordEvent(
                HistoricalEventType.PeerObservation,
                (long)microTick,
                note.ObserverId,
                note.SubjectId,
                0, 0, 0,
                charBuf[..charLen],
                (uint)note.Category);
        }

        return entryId;
    }

    /// <summary>
    /// Records a live colony milestone or broadsheet headline into the fixed-capacity ring buffer (0B GC).
    /// </summary>
    public uint RecordLiveColonyMilestone(
        HistoricalEventType eventType,
        int primaryId,
        int secondaryId,
        ReadOnlySpan<char> headline,
        ulong microTick,
        byte severity = 0,
        int x = 0,
        int y = 0,
        int z = 0,
        uint metadata = 0,
        HistoricalLedger? ledger = null)
    {
        int year = _year > 0 ? _year + (int)(microTick / MicroTicksPerYear) : 1 + (int)(microTick / MicroTicksPerYear);
        uint dayIndex = PeerNoteAndMoraleEngine.GetDayIndex(microTick);
        uint entryId = _nextLiveEntryId++;
        var fs = new FixedString64(headline);

        _liveRing[_liveHead] = new LiveChronicleEntry(
            entryId,
            microTick,
            year,
            dayIndex,
            eventType,
            isPeerNote: false,
            severity,
            primaryId,
            secondaryId,
            fs);

        _liveHead = (_liveHead + 1) % MaxLiveEntries;
        if (_liveCount < MaxLiveEntries) _liveCount++;
        _liveVersion++;

        (ledger ?? _ledger)?.RecordEvent(
            eventType,
            (long)microTick,
            primaryId,
            secondaryId,
            x, y, z,
            headline,
            metadata);

        return entryId;
    }

    /// <summary>
    /// Copies up to <paramref name="dest"/>.Length live colony chronicle entries newest-first (0B GC).
    /// </summary>
    public int CopyLiveEntries(Span<LiveChronicleEntry> dest)
    {
        int n = Math.Min(_liveCount, dest.Length);
        for (int k = 0; k < n; k++)
        {
            int idx = (_liveHead - 1 - k + MaxLiveEntries) % MaxLiveEntries;
            dest[k] = _liveRing[idx];
        }
        return n;
    }

    /// <summary>Number of lineages that hold a living realm now.</summary>
    public int LivingRealmCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < LineageCount; i++) if (_lineages[i].Phase == LineagePhase.Reign) n++;
            return n;
        }
    }

    /// <summary>
    /// Generates world history from Year 1 to <paramref name="totalYears"/> (default 2,000 years) with the default slider settings
    /// deterministically based on seed, including Sky Nomad isolationism and seed-emergent Malachor V tech leakage.
    /// </summary>
    public void GenerateWorldHistory(
        HistoricalLedger ledger,
        ulong worldSeed,
        int totalYears = 2000,
        int necromancerTowerX = 80,
        int necromancerTowerY = 64,
        int necromancerTowerZ = -120)
    {
        GenerateWorldHistory(ledger, worldSeed, ChronicleHistorySettings.Default.WithSpan(totalYears),
            necromancerTowerX, necromancerTowerY, necromancerTowerZ);
    }

    /// <summary>
    /// Generates the full history with the given settings. <paramref name="terrain"/> puts the founding and successor capitals on land;
    /// without a sampler, the land is flat (see <see cref="ChronicleTerrainQuery"/>).
    /// </summary>
    public void GenerateWorldHistory(
        HistoricalLedger ledger,
        ulong worldSeed,
        in ChronicleHistorySettings settings,
        int necromancerTowerX,
        int necromancerTowerY,
        int necromancerTowerZ,
        in ChronicleTerrainQuery terrain = default)
    {
        BeginHistory(ledger, worldSeed, settings, necromancerTowerX, necromancerTowerY, necromancerTowerZ, terrain);
        while (StepYear())
        {
        }
        FinishHistory();
    }

    /// <summary>Sets up year 1: the founding realms and the pre-sized buffers. Call <see cref="StepYear"/> until it returns false, then <see cref="FinishHistory"/>.</summary>
    public void BeginHistory(
        HistoricalLedger ledger,
        ulong worldSeed,
        in ChronicleHistorySettings settings,
        int necromancerTowerX,
        int necromancerTowerY,
        int necromancerTowerZ,
        in ChronicleTerrainQuery terrain = default)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        _ledger = ledger;
        _settings = settings;
        _terrain = terrain;
        _necromancerTowerX = necromancerTowerX;
        _necromancerTowerY = necromancerTowerY;
        _necromancerTowerZ = necromancerTowerZ;

        ulong prng = worldSeed != 0 ? worldSeed : 1337UL;

        // 1. Establish Canonical Civilizations (Year 1)
        _civilizations[0] = new HistoricalCivilizationRecord(
            1, speciesId: 1, foundedYear: 1,
            new FixedString64("The Iron Bastion of Granite"),
            new FixedString64("King Urist Hammergold"),
            0, 0, 0); // placed from the seed and the terrain by PlaceFoundingCapitals

        _civilizations[1] = new HistoricalCivilizationRecord(
            2, speciesId: 2, foundedYear: 1,
            new FixedString64("The Emerald Canopy Realm"),
            new FixedString64("Queen Caerwen Starlight"),
            0, 0, 0); // placed from the seed and the terrain by PlaceFoundingCapitals

        _civilizations[2] = new HistoricalCivilizationRecord(
            3, speciesId: 3, foundedYear: 5,
            new FixedString64("The Kingdom of the Golden Plains"),
            new FixedString64("High Regent Brandon"),
            0, 0, 0); // placed from the seed and the terrain by PlaceFoundingCapitals

        _civilizations[3] = new HistoricalCivilizationRecord(
            4, speciesId: 4, foundedYear: 12,
            new FixedString64("The Ash Pit Legion"),
            new FixedString64("Warlord Snagtooth"),
            0, 0, 0); // placed from the seed and the terrain by PlaceFoundingCapitals

        int nomadCellX = 1 + (int)(SplitMix64(prng ^ 0x5A70AAADUL) % 4);
        int nomadCellZ = 1 + (int)(SplitMix64(prng ^ 0xA3C5912BUL) % 4);
        int nomadCapX = (nomadCellX * SkyArchipelagoGenerator.CellSpacingMeters) + (SkyArchipelagoGenerator.CellSpacingMeters / 2); // centre of an archipelago cell
        int nomadCapZ = (nomadCellZ * SkyArchipelagoGenerator.CellSpacingMeters) + (SkyArchipelagoGenerator.CellSpacingMeters / 2);
        int nomadCapY = 148 + (int)(SplitMix64(prng ^ 0x19F3E7UL) % 36);

        _civilizations[4] = new HistoricalCivilizationRecord(
            5, speciesId: 5, foundedYear: 1,
            new FixedString64("The High-Altitude Sky Nomads"),
            new FixedString64("Elder Aetheris Windweaver"),
            nomadCapX, nomadCapY, nomadCapZ);

        _outsiderSkyTechMask = 0u;
        PlaceFoundingCapitals(prng);

        for (int c = 0; c < _civilizations.Length; c++)
        {
            ref readonly var civ = ref _civilizations[c];
            string foundingMsg = civ.CivilizationId == 5
                ? $"The {civ.Name} anchored upon high Malachor V spires under {civ.RulerName}, swearing strict isolationism to never share sky-tech with outsiders."
                : $"The {civ.Name} established capital under {civ.RulerName}.";
            ledger.RecordEvent(
                HistoricalEventType.SiteFounded,
                (long)(civ.FoundedYear * MicroTicksPerYear),
                civ.CivilizationId,
                0,
                civ.CapitalX, civ.CapitalY, civ.CapitalZ,
                foundingMsg,
                metadataFlags: (uint)civ.SpeciesId);
        }

        _artifactCount = 0;
        _spireCount = 0;
        _eraCount = 0;
        _ruinCount = 0;
        _riseCount = 0;
        _fallCount = 0;
        _nextPolityId = LineageCount + 1;
        _prng = prng;
        // A second SplitMix64 stream for the realm dynamics, so the older yearly roll sequence stays the same.
        _dynamicsPrng = SplitMix64(prng ^ 0xC4A0_15D7_3E1B_9F25UL);
        _year = 1;
        _detailStartYear = Math.Max(2, _settings.SpanYears - _settings.DetailWindowYears + 1);
        _ringCapacity = Math.Max(0, ledger.Capacity - ledger.Count - LedgerReserveEvents - LandmarkEventMax);
        if (_detailRing.Length < _ringCapacity) _detailRing = new HistoricalEvent[_ringCapacity];
        _ringHead = 0;
        _ringCount = 0;
        _detailDropped = 0;
        _oldestDetailYear = 0;

        _centuriesPerLineage = (_settings.SpanYears + YearsPerCentury - 1) / YearsPerCentury;
        int centurySlots = LineageCount * _centuriesPerLineage;
        if (_centuries.Length < centurySlots) _centuries = new CenturyPopulationSample[centurySlots];
        Array.Clear(_centuries);

        for (int i = 0; i < LineageCount; i++)
        {
            ref readonly var civ = ref _civilizations[i];
            _lineages[i] = new LineageState
            {
                Phase = LineagePhase.Unfounded,
                CenturyMin = int.MaxValue,
                FoundingYear = civ.FoundedYear,
                FoundingX = civ.CapitalX,
                FoundingZ = civ.CapitalZ
            };
        }

        FoundDueRealms(1);
    }

    /// <summary>
    /// Simulates the next year. Returns false when the span is complete. Zero heap allocation in steady state
    /// (the one-time Necromancer spire text at year 180 is the only exception).
    /// </summary>
    public bool StepYear()
    {
        if (_ledger == null || _year >= _settings.SpanYears) return false;

        int year = ++_year;
        ulong tick = (ulong)year * MicroTicksPerYear;
        _prng = SplitMix64(_prng);
        ulong prng = _prng;
        float roll = (prng & 0xFFFF) / 65535.0f;

        FoundDueRealms(year);

        // Artifact Creation (Every ~25 years or high roll). Only a living realm forges a relic.
        if (roll > 0.88f && _artifactCount < _artifacts.Length)
        {
            int civIdx = (int)((prng >> 16) % 4);
            if (_lineages[civIdx].Phase == LineagePhase.Reign)
            {
                RecordArtifact(civIdx, year, tick);
            }
        }

        // Conflicts & Wars: the yearly roll inside the war band picks the attacker; it fights its nearest living rival.
        if (roll < _settings.WarChancePerYear)
        {
            // The attacker is one of the LIVING ground realms, so the slider is the real yearly war chance while two realms stand.
            int living = 0;
            for (int i = 0; i < SkyNomadLineageIndex; i++) if (_lineages[i].Phase == LineagePhase.Reign) living++;
            if (living >= 2)
            {
                int pick = Math.Min(living - 1, (int)(roll / _settings.WarChancePerYear * living));
                int attackerIdx = 0;
                for (int i = 0; i < SkyNomadLineageIndex; i++)
                {
                    if (_lineages[i].Phase != LineagePhase.Reign) continue;
                    if (pick-- == 0) { attackerIdx = i; break; }
                }
                ResolveBattle(attackerIdx, year, tick);
            }
        }

        // Sky Nomads Isolationism vs. Rare Seed-Emergent Malachor V Tech Leakage (Years 500..2000)
        // Most seeds keep outsiders grounded or allow only 1-2 factions to salvage/acquire sky-tech over 2,000 years.
        if (year >= 500 && roll > 0.9988f && OutsidersWithSkyTechCount < 2)
        {
            int targetOutsiderIdx = (int)((prng >> 20) % 4); // Civs 1..4
            uint bit = 1u << targetOutsiderIdx;
            if ((_outsiderSkyTechMask & bit) == 0u)
            {
                _outsiderSkyTechMask |= bit;
                RecordSkyTechLeak(targetOutsiderIdx, year, tick);
            }
        }

        // Necromancer Spire Emergence (Age of Necromancy: Year 180+)
        if (year >= 180 && _spireCount == 0)
        {
            RecordNecromancerSpire(year, tick);
        }

        for (int i = 0; i < LineageCount; i++)
        {
            StepLineage(i, year, tick);
            ref var s = ref _lineages[i];
            if (s.Phase == LineagePhase.Unfounded) continue;
            int population = (int)s.Population;
            if (population > s.CenturyPeak) s.CenturyPeak = population;
            if (population < s.CenturyMin) s.CenturyMin = population;
        }

        if (year % YearsPerCentury == 0 || year == _settings.SpanYears)
        {
            WriteCenturySamples(year);
        }

        return true;
    }

    /// <summary>Closes the open eras at the last year and releases the references to the ledger and the terrain sampler.</summary>
    public void FinishHistory()
    {
        ushort lastYear = (ushort)_settings.SpanYears;
        for (int i = 0; i < LineageCount; i++)
        {
            ref var s = ref _lineages[i];
            if (!s.EraOpen) continue;
            CloseEra(i, lastYear, s.Phase == LineagePhase.Reign ? ChronicleEraKind.Reign : ChronicleEraKind.Ruins, CivilizationFallCause.None);
        }
        int start = _ringCapacity == 0 ? 0 : (_ringHead - _ringCount + _ringCapacity) % _ringCapacity;
        for (int k = 0; k < _ringCount; k++)
        {
            ref readonly HistoricalEvent evt = ref _detailRing[(start + k) % _ringCapacity];
            if (k == 0) _oldestDetailYear = (int)((ulong)evt.WorldTick / MicroTicksPerYear);
            _ledger?.RecordEvent(in evt);
        }
        _ringCount = 0;
        _ledger = null;
        _terrain = default;
    }

    /// <summary>
    /// Places the 4 ground founding capitals from the seed, on land, inside the world radius and apart by the spacing slider.
    /// Each people takes the candidate that fits it best: dwarves high ground, elves near the redwood grove,
    /// humans flat ground, goblins low or broken ground. If no candidate meets the land and spacing rules, the best candidate is used.
    /// </summary>
    private void PlaceFoundingCapitals(ulong seed)
    {
        ulong rng = SplitMix64(seed ^ 0x6A09E667F3BCC909UL);
        _capitalFallbacks = 0;
        int radius = Math.Max(1, WorldBoundMeters - _settings.SuccessorCapitalDrift); // a successor capital also stays inside the bound
        float minSpacingSq = _settings.CapitalMinSpacing * _settings.CapitalMinSpacing;

        for (int i = 0; i < SkyNomadLineageIndex; i++)
        {
            byte species = _civilizations[i].SpeciesId;
            bool haveValid = false, haveLand = false;
            float bestValidScore = float.MinValue, bestLandScore = float.MinValue, bestAnyScore = float.MinValue;
            int vx = 0, vy = 0, vz = 0, lx = 0, ly = 0, lz = 0, ax = 0, ay = 0, az = 0;

            for (int k = 0; k < CapitalSearchSamples; k++)
            {
                rng = SplitMix64(rng);
                int x = (int)((rng & 0xFFFF) % (ulong)((2 * radius) + 1)) - radius;
                int z = (int)(((rng >> 16) & 0xFFFF) % (ulong)((2 * radius) + 1)) - radius;
                int y = _terrain.Elevation(x, z);
                float score = ScoreCapitalSite(species, x, y, z);

                bool valid = _terrain.IsLand(y);
                for (int j = 0; j < i && valid; j++)
                {
                    float dx = x - _civilizations[j].CapitalX;
                    float dz = z - _civilizations[j].CapitalZ;
                    if ((dx * dx) + (dz * dz) < minSpacingSq) valid = false;
                }

                if (score > bestAnyScore) { bestAnyScore = score; ax = x; ay = y; az = z; }
                if (_terrain.IsLand(y) && score > bestLandScore) { bestLandScore = score; lx = x; ly = y; lz = z; haveLand = true; }
                if (valid && score > bestValidScore) { bestValidScore = score; vx = x; vy = y; vz = z; haveValid = true; }
            }

            // Fallback: first the best land point (the spacing rule is broken), then the best point at all (in the sea). Counted.
            if (!haveValid)
            {
                _capitalFallbacks++;
                if (haveLand) { vx = lx; vy = ly; vz = lz; }
                else { vx = ax; vy = ay; vz = az; }
            }
            ref readonly var civ = ref _civilizations[i];
            _civilizations[i] = new HistoricalCivilizationRecord(civ.CivilizationId, civ.SpeciesId, civ.FoundedYear, civ.Name, civ.RulerName, vx, vy, vz);
        }
    }

    private float ScoreCapitalSite(byte species, int x, int y, int z)
    {
        switch (species)
        {
            case 1: // dwarves: high ground
                return y;
            case 2: // elves: near the redwood grove when the terrain query knows one
                if (!_terrain.HasElvenGrove) return 0.0f;
                float gx = x - _terrain.ElvenGroveX;
                float gz = z - _terrain.ElvenGroveZ;
                return -MathF.Sqrt((gx * gx) + (gz * gz));
            case 3: // humans: flat open ground
                return -Roughness(x, y, z);
            default: // goblins: low or broken ground (both in metres)
                return Roughness(x, y, z) - (y - _terrain.SeaLevelY);
        }
    }

    private int Roughness(int x, int y, int z)
    {
        int r = Math.Abs(_terrain.Elevation(x + RoughnessProbeMeters, z) - y);
        r = Math.Max(r, Math.Abs(_terrain.Elevation(x - RoughnessProbeMeters, z) - y));
        r = Math.Max(r, Math.Abs(_terrain.Elevation(x, z + RoughnessProbeMeters) - y));
        return Math.Max(r, Math.Abs(_terrain.Elevation(x, z - RoughnessProbeMeters) - y));
    }

    private void FoundDueRealms(int year)
    {
        for (int i = 0; i < LineageCount; i++)
        {
            ref var s = ref _lineages[i];
            if (s.Phase != LineagePhase.Unfounded || s.FoundingYear > year) continue;
            s.Phase = LineagePhase.Reign;
            s.PolityId = i + 1;
            s.Population = _settings.FoundingPopulationFraction * _settings.CarryingCapacity;
            s.Stability = 1.0f;
            s.LastShock = CivilizationFallCause.None;
            OpenReignEra(ref s, year);
        }
    }

    private void StepLineage(int i, int year, ulong tick)
    {
        ref var s = ref _lineages[i];
        switch (s.Phase)
        {
            case LineagePhase.Unfounded:
                return;
            case LineagePhase.SchismPending:
                RiseSuccessor(i, year, tick, fromSchism: true);
                return;
            case LineagePhase.Ruins:
                // The survivors in the ruins grow back at the same logistic rate; no realm, so no famine, plague or war is recorded for them.
                s.Population += s.Population * _settings.GrowthRatePerYear * (1.0f - (s.Population / _settings.CarryingCapacity));
                if ((int)s.Population > s.CenturyPeak) s.CenturyPeak = (int)s.Population;
                if (!s.EraOpen)
                {
                    s.EraOpen = true;
                    s.EraStartYear = (ushort)year;
                    return;
                }
                // A successor rises only when the survivors have grown back to the collapse floor, so a new realm cannot fall at once.
                if (NextUnit() < 1.0f / _settings.MeanRuinsYears && s.Population >= _settings.CollapsePopulationFraction * _settings.CarryingCapacity)
                {
                    CloseEra(i, (ushort)(year - 1), ChronicleEraKind.Ruins, CivilizationFallCause.None);
                    RiseSuccessor(i, year, tick, fromSchism: false);
                }
                return;
        }

        float capacity = _settings.CarryingCapacity;
        s.Population += s.Population * _settings.GrowthRatePerYear * (1.0f - (s.Population / capacity));

        // The Sky Nomads stay aloft and apart: no famine, plague or war reaches them. Only their rulers change.
        bool grounded = i != SkyNomadLineageIndex;
        if (grounded && NextUnit() < _settings.FamineChancePerYear)
        {
            ApplyLoss(ref s, _settings.FamineLossFraction, CivilizationFallCause.Famine);
            RecordLineageDetail(i, year, tick, HistoricalEventType.GreatFamine, " suffered a great famine.");
        }
        if (grounded && NextUnit() < _settings.PlagueChanceAtCapacity * (s.Population / capacity))
        {
            ApplyLoss(ref s, _settings.PlagueLossFraction, CivilizationFallCause.Plague);
            RecordLineageDetail(i, year, tick, HistoricalEventType.PlagueOutbreak, " was struck by plague.");
        }
        if (NextUnit() < 1.0f / _settings.MeanReignYears)
        {
            CrownNewRuler(i);
            RecordLineageDetail(i, year, tick, HistoricalEventType.RulerCrowned, " crowned a new ruler.");
        }

        s.Stability = MathF.Min(1.0f, s.Stability + _settings.StabilityRecoveryPerYear);
        TrackPeaks(ref s);

        if (!grounded || s.EraCount >= MaxErasPerLineage - 2) return;
        if (s.Population < _settings.CollapsePopulationFraction * capacity)
        {
            Fall(i, year, tick, s.LastShock == CivilizationFallCause.None ? CivilizationFallCause.Famine : s.LastShock);
        }
        else if (s.Stability <= _settings.SchismStabilityFloor)
        {
            Fall(i, year, tick, CivilizationFallCause.Schism);
        }
    }

    private void ResolveBattle(int attackerIdx, int year, ulong tick)
    {
        if (_lineages[attackerIdx].Phase != LineagePhase.Reign) return;
        ref readonly var attackerCiv = ref _civilizations[attackerIdx];
        int defenderIdx = -1;
        long bestDistSq = long.MaxValue;
        for (int i = 0; i < SkyNomadLineageIndex; i++)
        {
            if (i == attackerIdx || _lineages[i].Phase != LineagePhase.Reign) continue;
            long dx = _civilizations[i].CapitalX - attackerCiv.CapitalX;
            long dz = _civilizations[i].CapitalZ - attackerCiv.CapitalZ;
            long distSq = (dx * dx) + (dz * dz);
            if (distSq < bestDistSq) { bestDistSq = distSq; defenderIdx = i; }
        }
        if (defenderIdx < 0) return;

        ref var a = ref _lineages[attackerIdx];
        ref var d = ref _lineages[defenderIdx];
        float strengthA = a.Population * MathF.Max(0.0f, 1.0f + a.Stability);
        float strengthD = d.Population * MathF.Max(0.0f, 1.0f + d.Stability);
        float total = strengthA + strengthD;
        float shareA = total > 0.0f ? strengthA / total : 0.5f;
        // Against an equal enemy (share 0.5) each side loses the slider fraction. A stronger enemy kills more.
        ApplyLoss(ref a, MathF.Min(1.0f, _settings.WarLossFraction * 2.0f * (1.0f - shareA)), CivilizationFallCause.War);
        ApplyLoss(ref d, MathF.Min(1.0f, _settings.WarLossFraction * 2.0f * shareA), CivilizationFallCause.War);
        a.Wars++;
        d.Wars++;

        if (year < _detailStartYear) return;
        // The battlefield is the frontier: the middle point between the two capitals, on the surface.
        int bx = (_civilizations[attackerIdx].CapitalX + _civilizations[defenderIdx].CapitalX) / 2;
        int bz = (_civilizations[attackerIdx].CapitalZ + _civilizations[defenderIdx].CapitalZ) / 2;
        if (!_terrain.IsLand(_terrain.Elevation(bx, bz)))
        {
            bx = _civilizations[defenderIdx].CapitalX; // a sea frontier: the battle is at the defender's capital
            bz = _civilizations[defenderIdx].CapitalZ;
        }
        Span<char> buffer = stackalloc char[128]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.Append("The Battle of Year ");
        w.Append(year);
        w.Append(" erupted over frontier borders.");
        RecordDetail(HistoricalEventType.FieldBattle, tick, attackerIdx + 1, defenderIdx + 1, bx, _terrain.Elevation(bx, bz), bz, w.Text, (uint)year);
    }

    private void ApplyLoss(ref LineageState s, float fraction, CivilizationFallCause cause)
    {
        s.Population *= 1.0f - fraction;
        s.Stability -= fraction * _settings.StabilityShockFactor;
        s.LastShock = cause;
    }

    private static void TrackPeaks(ref LineageState s)
    {
        int population = (int)s.Population;
        if (population > s.EraPeak) s.EraPeak = population;
        if (population > s.CenturyPeak) s.CenturyPeak = population;
    }

    private void Fall(int i, int year, ulong tick, CivilizationFallCause cause)
    {
        ref var s = ref _lineages[i];
        CloseEra(i, (ushort)year, ChronicleEraKind.Reign, cause);
        _fallCount++;
        s.Phase = cause == CivilizationFallCause.Schism ? LineagePhase.SchismPending : LineagePhase.Ruins;
        // After a collapse only a fraction of the people survive. They wait in the ruins and found the successor (a bottleneck).
        if (s.Phase == LineagePhase.Ruins) s.Population *= _settings.SurvivorFraction;
        s.SurvivorsAtFall = (int)s.Population;

        ref readonly var civ = ref _civilizations[i];
        _ruins[_ruinCount++] = new HistoricalRuinSite(
            civ.CivilizationId, s.PolityId, civ.SpeciesId, cause, (ushort)year, s.EraPeak, civ.Name, civ.CapitalX, civ.CapitalY, civ.CapitalZ);
        _civilizations[i] = new HistoricalCivilizationRecord(
            civ.CivilizationId, civ.SpeciesId, civ.FoundedYear, civ.Name, civ.RulerName,
            civ.CapitalX, civ.CapitalY, civ.CapitalZ, isActive: false);

        if (year < _detailStartYear) return;
        Span<char> buffer = stackalloc char[128]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.AppendName(civ.Name);
        w.Append(" fell to ");
        w.Append(CauseWord(cause));
        w.Append(".");
        RecordAt(i, tick, HistoricalEventType.SiteDestroyed, w.Text, (uint)cause);
    }

    private void RiseSuccessor(int i, int year, ulong tick, bool fromSchism)
    {
        ref var s = ref _lineages[i];
        ref readonly var old = ref _civilizations[i];
        byte species = old.SpeciesId;

        int drift = _settings.SuccessorCapitalDrift;
        int x = s.FoundingX, y = old.CapitalY, z = s.FoundingZ;
        for (int attempt = 0; attempt < SuccessorLandAttempts; attempt++)
        {
            x = s.FoundingX + (int)MathF.Round(((NextUnit() * 2.0f) - 1.0f) * drift);
            z = s.FoundingZ + (int)MathF.Round(((NextUnit() * 2.0f) - 1.0f) * drift);
            y = _terrain.Elevation(x, z);
            if (_terrain.IsLand(y)) break;
        }
        if (!_terrain.IsLand(y))
        {
            x = s.FoundingX;
            z = s.FoundingZ;
            y = _terrain.Elevation(x, z);
        }

        Span<char> nameBuffer = stackalloc char[64]; // FixedString64 capacity
        var nameWriter = new ChronicleTextWriter(nameBuffer);
        WritePolityName(ref nameWriter, species);
        var name = new FixedString64(nameWriter.Text);
        Span<char> rulerBuffer = stackalloc char[64]; // FixedString64 capacity
        var rulerWriter = new ChronicleTextWriter(rulerBuffer);
        WriteRulerName(ref rulerWriter, species);
        var ruler = new FixedString64(rulerWriter.Text);

        _civilizations[i] = new HistoricalCivilizationRecord(old.CivilizationId, species, (ushort)year, name, ruler, x, y, z, isActive: true);

        s.Phase = LineagePhase.Reign;
        s.PolityId = _nextPolityId++;
        // A successor from the ruins starts with the survivors; a split-off realm keeps the people. At least one person founds it.
        s.Population = MathF.Max(1.0f, s.Population);
        s.Stability = 1.0f;
        s.LastShock = CivilizationFallCause.None;
        OpenReignEra(ref s, year);
        TrackPeaks(ref s);
        _riseCount++;

        if (year < _detailStartYear) return;
        Span<char> buffer = stackalloc char[128]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.AppendName(name);
        w.Append(fromSchism ? " split off in schism." : " rose from the ruins.");
        RecordAt(i, tick, HistoricalEventType.SiteFounded, w.Text, species);
    }

    private static void OpenReignEra(ref LineageState s, int year)
    {
        s.EraOpen = true;
        s.EraStartYear = (ushort)year;
        s.EraPeak = (int)s.Population;
        s.EraFounding = (int)s.Population;
        s.Rulers = 1;
        s.Wars = 0;
    }

    private void CloseEra(int i, ushort endYear, ChronicleEraKind kind, CivilizationFallCause cause)
    {
        ref var s = ref _lineages[i];
        ref readonly var civ = ref _civilizations[i];
        bool reign = kind == ChronicleEraKind.Reign;
        _eras[_eraCount++] = new CivilizationEraSummary(
            civ.CivilizationId, s.PolityId, civ.SpeciesId, kind, cause,
            s.EraStartYear, endYear,
            reign ? s.Rulers : (ushort)0,
            reign ? s.Wars : (ushort)0,
            reign ? s.EraPeak : (int)s.Population,
            reign ? s.EraFounding : s.SurvivorsAtFall,
            civ.Name, civ.CapitalX, civ.CapitalY, civ.CapitalZ);
        s.EraCount++;
        s.EraOpen = false;
    }

    private void CrownNewRuler(int i)
    {
        ref var s = ref _lineages[i];
        ref readonly var civ = ref _civilizations[i];
        Span<char> rulerBuffer = stackalloc char[64]; // FixedString64 capacity
        var rulerWriter = new ChronicleTextWriter(rulerBuffer);
        WriteRulerName(ref rulerWriter, civ.SpeciesId);
        _civilizations[i] = new HistoricalCivilizationRecord(
            civ.CivilizationId, civ.SpeciesId, civ.FoundedYear, civ.Name, new FixedString64(rulerWriter.Text),
            civ.CapitalX, civ.CapitalY, civ.CapitalZ, isActive: true);
        if (s.Rulers < ushort.MaxValue) s.Rulers++;
    }

    private void WriteCenturySamples(int year)
    {
        int century = ((year - 1) / YearsPerCentury) + 1;
        for (int i = 0; i < LineageCount; i++)
        {
            ref var s = ref _lineages[i];
            bool reign = s.Phase == LineagePhase.Reign;
            int end = s.Phase == LineagePhase.Unfounded ? 0 : (int)s.Population; // realm people, or the survivors in the ruins
            int min = s.Phase == LineagePhase.Unfounded ? 0 : Math.Min(s.CenturyMin, end);
            _centuries[(i * _centuriesPerLineage) + century - 1] = new CenturyPopulationSample(
                i + 1, _civilizations[i].SpeciesId, (ushort)century, Math.Max(s.CenturyPeak, end), min, end, reign ? s.PolityId : 0);
            s.CenturyPeak = end;
            s.CenturyMin = s.Phase == LineagePhase.Unfounded ? int.MaxValue : end;
        }
    }

    private void RecordArtifact(int civIdx, int year, ulong tick)
    {
        ref readonly var civ = ref _civilizations[civIdx];

        (SimItemArchetypeId archetype, MaterialId mat, string name) = (civ.SpeciesId) switch
        {
            1 => (SimItemArchetypeId.DwarvenWarhammer, MaterialId.RockBasalt, "The Mountain Breaker"),
            2 => (SimItemArchetypeId.AdamantineWafer, MaterialId.RockGranite, "The Veil of Moonbeams"),
            4 => (SimItemArchetypeId.SteelBattleaxe, MaterialId.RockObsidian, "The Crimson Hewn"),
            _ => (SimItemArchetypeId.GladiusSword, MaterialId.RockLimestone, "The Scepter of Radiance")
        };

        _artifacts[_artifactCount] = new HistoricalArtifactRecord(
            _artifactCount + 1,
            archetype,
            mat,
            (ushort)year,
            new FixedString64(name),
            civ.RulerName,
            civ.CapitalX, civ.CapitalY, civ.CapitalZ);
        _artifactCount++;

        if (year < _detailStartYear) return;
        Span<char> buffer = stackalloc char[128]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.Append("In year ");
        w.Append(year);
        w.Append(", ");
        w.AppendName(civ.RulerName);
        w.Append(" forged the relic '");
        w.Append(name);
        w.Append("'.");
        RecordDetail(HistoricalEventType.ArtifactCreated, tick, civ.CivilizationId, _artifactCount, civ.CapitalX, civ.CapitalY, civ.CapitalZ, w.Text, (uint)mat);
    }

    private void RecordSkyTechLeak(int outsiderIdx, int year, ulong tick)
    {
        // A rare landmark event: it goes into the ledger at any year.
        ref readonly var outsider = ref _civilizations[outsiderIdx];
        Span<char> buffer = stackalloc char[160]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.Append("In year ");
        w.Append(year);
        w.Append(", ");
        w.AppendName(outsider.Name);
        w.Append(" breached Sky Nomad isolationism and salvaged Malachor V levitation tech!");
        _ledger!.RecordEvent(
            HistoricalEventType.ArtifactCreated,
            (long)tick,
            outsider.CivilizationId,
            5,
            outsider.CapitalX, outsider.CapitalY, outsider.CapitalZ,
            w.Text,
            metadataFlags: (uint)MaterialId.ShatteredSpireStone);
    }

    private void RecordNecromancerSpire(int year, ulong tick)
    {
        // A rare landmark event: it goes into the ledger at any year.
        var spireName = new FixedString64("The Obsidian Spire of Azgaroth");
        var necroName = new FixedString64("Arch-Necromancer Malakor");
        var slabName = new FixedString64("The Black Slab of Undeath");
        int x = _necromancerTowerX, y = _necromancerTowerY, z = _necromancerTowerZ;

        _spires[0] = new NecromancerSpireRecord(1, (ushort)year, spireName, necroName, slabName, x, y, z, undeadMinions: 64);

        _ledger!.RecordEvent(
            HistoricalEventType.SecretOfDeathDiscovered,
            (long)tick,
            101,
            0,
            x, y, z,
            $"{necroName} unlocked the forbidden Secret of Death in year {year}.",
            metadataFlags: 0xDEAD);

        _ledger.RecordEvent(
            HistoricalEventType.SlabEngraved,
            (long)(tick + (MicroTicksPerYear / 4)),
            101,
            0,
            x, y, z,
            $"Inscribed forbidden rites upon '{slabName}'.",
            metadataFlags: 0xDEAD);

        _ledger.RecordEvent(
            HistoricalEventType.NecromancerTowerErected,
            (long)(tick + (MicroTicksPerYear / 2)),
            101,
            0,
            x, y, z,
            $"Erected '{spireName}' in volcanic basalt wastes.",
            metadataFlags: 0xDEAD);

        _spireCount++;
    }

    private void RecordLineageDetail(int i, int year, ulong tick, HistoricalEventType type, ReadOnlySpan<char> tail)
    {
        if (year < _detailStartYear) return;
        Span<char> buffer = stackalloc char[128]; // text buffer capacity
        var w = new ChronicleTextWriter(buffer);
        w.AppendName(_civilizations[i].Name);
        w.Append(tail);
        RecordAt(i, tick, type, w.Text, _civilizations[i].SpeciesId);
    }

    private void RecordAt(int i, ulong tick, HistoricalEventType type, ReadOnlySpan<char> text, uint metadata)
    {
        ref readonly var civ = ref _civilizations[i];
        RecordDetail(type, tick, civ.CivilizationId, _lineages[i].PolityId, civ.CapitalX, civ.CapitalY, civ.CapitalZ, text, metadata);
    }

    /// <summary>Puts a detail event in the ring. A full ring drops its oldest event, so the newest years stay.</summary>
    private void RecordDetail(HistoricalEventType type, ulong tick, int primary, int secondary, int x, int y, int z, ReadOnlySpan<char> text, uint metadata)
    {
        if (_ringCapacity == 0) { _detailDropped++; return; }
        if (_ringCount == _ringCapacity) _detailDropped++;
        else _ringCount++;
        _detailRing[_ringHead] = new HistoricalEvent(0, (long)tick, type, primary, secondary, x, y, z, new FixedString64(text), metadata);
        _ringHead = (_ringHead + 1) % _ringCapacity;
    }

    /// <summary>The lower-case word for a fall cause, for chronicle text.</summary>
    public static string CauseWord(CivilizationFallCause cause) => cause switch
    {
        CivilizationFallCause.Famine => "famine",
        CivilizationFallCause.War => "war",
        CivilizationFallCause.Plague => "plague",
        CivilizationFallCause.Schism => "schism",
        _ => "none"
    };

    // Name parts of successor realms, by species id 1..4 (dwarves, elves, humans, goblins). Allocated one time.
    private static readonly string[][] RealmAdjectives =
    {
        new[] { "Iron", "Deep", "Granite", "Ember", "Silver", "Anvil", "Basalt", "Hollow" },
        new[] { "Emerald", "Silver", "Moonlit", "Verdant", "Starlit", "Mist", "Amber", "Willow" },
        new[] { "Golden", "Sun", "River", "High", "White", "Free", "Amber", "Iron" },
        new[] { "Ash", "Blood", "Rot", "Black", "Fang", "Cinder", "Bone", "Grim" }
    };
    private static readonly string[][] RealmNouns =
    {
        new[] { "Hold", "Bastion", "Halls", "Throne", "Delve", "Forge" },
        new[] { "Canopy", "Glade", "Court", "Realm", "Grove", "Bough" },
        new[] { "Kingdom", "Plains", "March", "Crown", "Realm", "League" },
        new[] { "Legion", "Horde", "Pit", "Warband", "Brood", "Maw" }
    };
    private static readonly string[][] RulerTitles =
    {
        new[] { "King", "Queen", "Thane" },
        new[] { "Queen", "King", "Lady" },
        new[] { "High Regent", "King", "Queen" },
        new[] { "Warlord", "Chieftain", "Overlord" },
        new[] { "Elder", "Windweaver", "Sky-Elder" }
    };
    private static readonly string[] PlaceHeads = { "Kad", "Ul", "Bel", "Mor", "Thal", "Ere", "Zan", "Gor", "Ves", "Ith", "Dun", "Ar" };
    private static readonly string[] PlaceTails = { "rum", "dor", "eth", "ak", "wen", "ion", "grim", "ost", "ara", "uz", "mir", "ond" };

    private void WritePolityName(ref ChronicleTextWriter w, byte species)
    {
        int s = Math.Clamp(species - 1, 0, RealmAdjectives.Length - 1);
        w.Append("The ");
        w.Append(Pick(RealmAdjectives[s]));
        w.Append(" ");
        w.Append(Pick(RealmNouns[s]));
        w.Append(" of ");
        w.Append(Pick(PlaceHeads));
        w.Append(Pick(PlaceTails));
    }

    private void WriteRulerName(ref ChronicleTextWriter w, byte species)
    {
        int s = Math.Clamp(species - 1, 0, RulerTitles.Length - 1);
        w.Append(Pick(RulerTitles[s]));
        w.Append(" ");
        w.Append(Pick(PlaceHeads));
        w.Append(Pick(PlaceTails));
    }

    private string Pick(string[] options) => options[(int)(NextBits() % (ulong)options.Length)];

    private ulong NextBits()
    {
        _dynamicsPrng = SplitMix64(_dynamicsPrng);
        return _dynamicsPrng;
    }

    /// <summary>A deterministic value in [0, 1) from the dynamics stream.</summary>
    private float NextUnit() => (NextBits() >> 40) / 16777216.0f; // 24 bits of the 64-bit value, 2^24

    /// <summary>
    /// Evaluates the current historical era name from world year.
    /// </summary>
    public static HistoricalEraKind GetEraKind(int year)
    {
        if (year <= 250) return HistoricalEraKind.AgeOfMyth;
        if (year <= 800) return HistoricalEraKind.AgeOfLegends;
        if (year <= 1400) return HistoricalEraKind.AgeOfHeroes;
        return HistoricalEraKind.AgeOfNecromancy;
    }

    public static string GetEraName(int year) => GetEraKind(year) switch
    {
        HistoricalEraKind.AgeOfMyth => "The Age of Myth",
        HistoricalEraKind.AgeOfLegends => "The Age of Legends",
        HistoricalEraKind.AgeOfHeroes => "The Age of Heroes",
        _ => "The Age of Necromancy"
    };

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
