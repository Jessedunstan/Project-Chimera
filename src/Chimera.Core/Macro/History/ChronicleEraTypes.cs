using System;
using System.Runtime.InteropServices;
using System.Text;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.History;

/// <summary>The cause that ended a realm. None means that the realm still stands at the end of the history.</summary>
public enum CivilizationFallCause : byte
{
    None = 0,
    Famine = 1,
    War = 2,
    Plague = 3,
    Schism = 4
}

/// <summary>The kind of an era of a lineage: a realm reigns, or its ruins stay empty until a successor rises.</summary>
public enum ChronicleEraKind : byte
{
    Reign = 0,
    Ruins = 1
}

/// <summary>
/// One compact era of one lineage (a people). Old history stays only in these fixed-size records, not as one event for each year.
/// Years are inclusive. The eras of one lineage cover the years from its founding to the end of the history with no gap.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CivilizationEraSummary
{
    public readonly int LineageId;
    public readonly int PolityId;
    public readonly byte SpeciesId;
    public readonly ChronicleEraKind Kind;
    public readonly CivilizationFallCause FallCause;
    public readonly ushort StartYear;
    public readonly ushort EndYear;
    public readonly ushort RulerCount;
    public readonly ushort WarCount;
    /// <summary>Reign: the highest yearly population, people. Ruins: the people in the ruins in the last ruins year, who found the successor.</summary>
    public readonly int PeakPopulation;
    /// <summary>
    /// Reign: the population in the first year of the realm, people (a successor from ruins starts with the people of the ruins).
    /// Ruins: the survivors just after the fall (the bottleneck), people. They grow back in the ruins at the growth slider rate.
    /// </summary>
    public readonly int FoundingPopulation;
    public readonly FixedString64 Name;
    public readonly int CapitalX;
    public readonly int CapitalY;
    public readonly int CapitalZ;

    public CivilizationEraSummary(
        int lineageId, int polityId, byte speciesId, ChronicleEraKind kind, CivilizationFallCause fallCause,
        ushort startYear, ushort endYear, ushort rulerCount, ushort warCount, int peakPopulation, int foundingPopulation,
        FixedString64 name, int capitalX, int capitalY, int capitalZ)
    {
        LineageId = lineageId;
        PolityId = polityId;
        SpeciesId = speciesId;
        Kind = kind;
        FallCause = fallCause;
        StartYear = startYear;
        EndYear = endYear;
        RulerCount = rulerCount;
        WarCount = warCount;
        PeakPopulation = peakPopulation;
        FoundingPopulation = foundingPopulation;
        Name = name;
        CapitalX = capitalX;
        CapitalY = capitalY;
        CapitalZ = capitalZ;
    }
}

/// <summary>
/// The population of one lineage in one century. Read-only seam for other modules (for example trait evolution over generations).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CenturyPopulationSample
{
    public readonly int LineageId;
    public readonly byte SpeciesId;
    /// <summary>Century number from 1. Century c holds the years (c - 1) * 100 + 1 to c * 100 (the last century ends at the last year of the history).</summary>
    public readonly ushort Century;
    /// <summary>The highest yearly population of the lineage in the century, people (the realm, or the survivors in the ruins).</summary>
    public readonly int PeakPopulation;
    /// <summary>The lowest yearly population of the lineage in the century, people. After a fall it is the survivor count (a genetic bottleneck). 0 only before the founding.</summary>
    public readonly int MinPopulation;
    /// <summary>
    /// The population of the lineage in the last year of the century, people. In a reign it is the realm population.
    /// In ruins it is the survivors and their children who will found the successor (they grow back from the bottleneck), not 0 and not the old peak.
    /// When a fall and a rise both happen in the century, it is the population of the successor in the last year. 0 only before the founding.
    /// </summary>
    public readonly int EndPopulation;
    /// <summary>The polity that holds the lineage at the end of the century. Zero when the lineage is in ruins or not founded.</summary>
    public readonly int LivingPolityId;

    public CenturyPopulationSample(int lineageId, byte speciesId, ushort century, int peakPopulation, int minPopulation, int endPopulation, int livingPolityId)
    {
        LineageId = lineageId;
        SpeciesId = speciesId;
        Century = century;
        PeakPopulation = peakPopulation;
        MinPopulation = minPopulation;
        EndPopulation = endPopulation;
        LivingPolityId = livingPolityId;
    }
}

/// <summary>The capital of a fallen realm: a place that the player can find. Built at start-up; read-only after.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalRuinSite
{
    public readonly int LineageId;
    public readonly int PolityId;
    public readonly byte SpeciesId;
    public readonly CivilizationFallCause FallCause;
    public readonly ushort FallYear;
    /// <summary>The highest population of the realm, people.</summary>
    public readonly int PeakPopulation;
    public readonly FixedString64 RealmName;
    public readonly int X;
    public readonly int Y;
    public readonly int Z;

    public HistoricalRuinSite(int lineageId, int polityId, byte speciesId, CivilizationFallCause fallCause, ushort fallYear, int peakPopulation, FixedString64 realmName, int x, int y, int z)
    {
        LineageId = lineageId;
        PolityId = polityId;
        SpeciesId = speciesId;
        FallCause = fallCause;
        FallYear = fallYear;
        PeakPopulation = peakPopulation;
        RealmName = realmName;
        X = x;
        Y = y;
        Z = z;
    }
}

/// <summary>
/// The terrain that the history may read to place capitals: the surface sampler (x, z -> y), the sea level and the elven redwood grove.
/// Without a sampler, all land is flat at one block above <see cref="Geology.GeologicalStratigraphyGenerator.DefaultSeaLevelY"/>.
/// </summary>
public readonly struct ChronicleTerrainQuery
{
    public Func<int, int, int>? SurfaceElevation { get; }
    public int SeaLevelY { get; }
    public bool HasElvenGrove { get; }
    public int ElvenGroveX { get; }
    public int ElvenGroveZ { get; }

    public ChronicleTerrainQuery(Func<int, int, int>? surfaceElevation, int seaLevelY, bool hasElvenGrove = false, int elvenGroveX = 0, int elvenGroveZ = 0)
    {
        SurfaceElevation = surfaceElevation;
        SeaLevelY = seaLevelY;
        HasElvenGrove = hasElvenGrove;
        ElvenGroveX = elvenGroveX;
        ElvenGroveZ = elvenGroveZ;
    }

    /// <summary>The surface height at (x, z). Without a sampler: one block above the default sea level.</summary>
    public int Elevation(int x, int z) => SurfaceElevation != null
        ? SurfaceElevation(x, z)
        : Geology.GeologicalStratigraphyGenerator.DefaultSeaLevelY + 1;

    /// <summary>True when (x, z) is land above the sea. Always true without a sampler.</summary>
    public bool IsLand(int y) => SurfaceElevation == null || y > SeaLevelY;
}

/// <summary>Tuning of the long pre-play history, from the slider bank (ids 810 - 829).</summary>
public readonly struct ChronicleHistorySettings
{
    /// <summary>Simulated years before play starts.</summary>
    public int SpanYears { get; }
    /// <summary>The ledger keeps detailed events only for this many of the most recent years. Era summaries keep the older history.</summary>
    public int DetailWindowYears { get; }
    /// <summary>Population growth for each year at low density (logistic growth).</summary>
    public float GrowthRatePerYear { get; }
    /// <summary>Population that the land of one realm can feed.</summary>
    public float CarryingCapacity { get; }
    /// <summary>Population of a new realm as a fraction of the carrying capacity.</summary>
    public float FoundingPopulationFraction { get; }
    /// <summary>Chance in each year that the harvest of a realm fails.</summary>
    public float FamineChancePerYear { get; }
    /// <summary>Fraction of the population that a famine kills.</summary>
    public float FamineLossFraction { get; }
    /// <summary>Chance of a plague in one year when the population is at the carrying capacity. The chance is in proportion to the density.</summary>
    public float PlagueChanceAtCapacity { get; }
    /// <summary>Fraction of the population that a plague kills.</summary>
    public float PlagueLossFraction { get; }
    /// <summary>Fraction of the population that a side loses in a battle against an equal enemy.</summary>
    public float WarLossFraction { get; }
    /// <summary>A realm falls when its population goes below this fraction of the carrying capacity.</summary>
    public float CollapsePopulationFraction { get; }
    /// <summary>Stability loss for each unit of population loss fraction.</summary>
    public float StabilityShockFactor { get; }
    /// <summary>Stability that a realm gets back in each year.</summary>
    public float StabilityRecoveryPerYear { get; }
    /// <summary>A realm splits (schism) when its stability goes to this value or below.</summary>
    public float SchismStabilityFloor { get; }
    /// <summary>Mean reign of a ruler, years.</summary>
    public float MeanReignYears { get; }
    /// <summary>Mean time that ruins stay empty before a successor realm rises, years.</summary>
    public float MeanRuinsYears { get; }
    /// <summary>Largest distance of a successor capital from the founding capital of its lineage, m.</summary>
    public int SuccessorCapitalDrift { get; }
    /// <summary>Smallest distance between two founding capitals, m.</summary>
    public float CapitalMinSpacing { get; }
    /// <summary>Chance of a battle in one year. The generator compares its yearly roll with this value.</summary>
    public float WarChancePerYear { get; }
    /// <summary>Fraction of the people at a fall who survive and found the successor realm.</summary>
    public float SurvivorFraction { get; }

    public ChronicleHistorySettings(
        int spanYears, int detailWindowYears, float growthRatePerYear, float carryingCapacity, float foundingPopulationFraction,
        float famineChancePerYear, float famineLossFraction, float plagueChanceAtCapacity, float plagueLossFraction,
        float warLossFraction, float collapsePopulationFraction, float stabilityShockFactor, float stabilityRecoveryPerYear,
        float schismStabilityFloor, float meanReignYears, float meanRuinsYears, int successorCapitalDrift,
        float capitalMinSpacing, float warChancePerYear, float survivorFraction)
    {
        SpanYears = Math.Clamp(spanYears, 1, ushort.MaxValue - 1);
        DetailWindowYears = Math.Max(0, detailWindowYears);
        GrowthRatePerYear = growthRatePerYear;
        CarryingCapacity = carryingCapacity;
        FoundingPopulationFraction = foundingPopulationFraction;
        FamineChancePerYear = famineChancePerYear;
        FamineLossFraction = famineLossFraction;
        PlagueChanceAtCapacity = plagueChanceAtCapacity;
        PlagueLossFraction = plagueLossFraction;
        WarLossFraction = warLossFraction;
        CollapsePopulationFraction = collapsePopulationFraction;
        StabilityShockFactor = stabilityShockFactor;
        StabilityRecoveryPerYear = stabilityRecoveryPerYear;
        SchismStabilityFloor = schismStabilityFloor;
        MeanReignYears = Math.Max(1.0f, meanReignYears);
        MeanRuinsYears = Math.Max(1.0f, meanRuinsYears);
        SuccessorCapitalDrift = Math.Max(0, successorCapitalDrift);
        CapitalMinSpacing = Math.Max(0.0f, capitalMinSpacing);
        WarChancePerYear = Math.Clamp(warChancePerYear, 0.0f, 1.0f);
        SurvivorFraction = Math.Clamp(survivorFraction, 0.0f, 1.0f);
    }

    /// <summary>The settings of the default slider bank.</summary>
    public static ChronicleHistorySettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static ChronicleHistorySettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new ChronicleHistorySettings(
            (int)bank.GetSliderValue(SliderId.HistorySpanYears),
            (int)bank.GetSliderValue(SliderId.HistoryDetailWindowYears),
            bank.GetSliderValue(SliderId.HistoryGrowthRate),
            bank.GetSliderValue(SliderId.HistoryCarryingCapacity),
            bank.GetSliderValue(SliderId.HistoryFoundingPopulationFraction),
            bank.GetSliderValue(SliderId.HistoryFamineChance),
            bank.GetSliderValue(SliderId.HistoryFamineLossFraction),
            bank.GetSliderValue(SliderId.HistoryPlagueChanceAtCapacity),
            bank.GetSliderValue(SliderId.HistoryPlagueLossFraction),
            bank.GetSliderValue(SliderId.HistoryWarLossFraction),
            bank.GetSliderValue(SliderId.HistoryCollapsePopulationFraction),
            bank.GetSliderValue(SliderId.HistoryStabilityShockFactor),
            bank.GetSliderValue(SliderId.HistoryStabilityRecovery),
            bank.GetSliderValue(SliderId.HistorySchismStabilityFloor),
            bank.GetSliderValue(SliderId.HistoryMeanReignYears),
            bank.GetSliderValue(SliderId.HistoryMeanRuinsYears),
            (int)bank.GetSliderValue(SliderId.HistorySuccessorCapitalDrift),
            bank.GetSliderValue(SliderId.HistoryCapitalMinSpacing),
            bank.GetSliderValue(SliderId.HistoryWarChance),
            bank.GetSliderValue(SliderId.HistorySurvivorFraction));
    }

    /// <summary>The same settings with another span. The detail window does not change.</summary>
    public ChronicleHistorySettings WithSpan(int spanYears) => new(
        spanYears, DetailWindowYears, GrowthRatePerYear, CarryingCapacity, FoundingPopulationFraction,
        FamineChancePerYear, FamineLossFraction, PlagueChanceAtCapacity, PlagueLossFraction, WarLossFraction,
        CollapsePopulationFraction, StabilityShockFactor, StabilityRecoveryPerYear, SchismStabilityFloor,
        MeanReignYears, MeanRuinsYears, SuccessorCapitalDrift, CapitalMinSpacing, WarChancePerYear, SurvivorFraction);

    /// <summary>The same settings with another detail window.</summary>
    public ChronicleHistorySettings WithDetailWindow(int detailWindowYears) => new(
        SpanYears, detailWindowYears, GrowthRatePerYear, CarryingCapacity, FoundingPopulationFraction,
        FamineChancePerYear, FamineLossFraction, PlagueChanceAtCapacity, PlagueLossFraction, WarLossFraction,
        CollapsePopulationFraction, StabilityShockFactor, StabilityRecoveryPerYear, SchismStabilityFloor,
        MeanReignYears, MeanRuinsYears, SuccessorCapitalDrift, CapitalMinSpacing, WarChancePerYear, SurvivorFraction);
}

/// <summary>Writes chronicle text into a caller-owned character buffer with zero heap allocation.</summary>
public ref struct ChronicleTextWriter
{
    private readonly Span<char> _buffer;
    private int _length;

    public ChronicleTextWriter(Span<char> buffer)
    {
        _buffer = buffer;
        _length = 0;
    }

    public readonly ReadOnlySpan<char> Text => _buffer[.._length];

    public void Append(ReadOnlySpan<char> text)
    {
        int n = Math.Min(text.Length, _buffer.Length - _length);
        text[..n].CopyTo(_buffer[_length..]);
        _length += n;
    }

    public void Append(int value)
    {
        if (value.TryFormat(_buffer[_length..], out int written)) _length += written;
    }

    public void AppendName(FixedString64 text)
    {
        // The parameter is a copy on this stack frame, so its byte span stays valid in this method.
        ReadOnlySpan<byte> bytes = text.AsSpan();
        int room = _buffer.Length - _length;
        if (bytes.Length > room) bytes = bytes[..room];
        _length += Encoding.UTF8.GetChars(bytes, _buffer[_length..]);
    }
}
