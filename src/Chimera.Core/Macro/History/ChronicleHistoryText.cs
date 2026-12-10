using System;
using System.Collections.Generic;

namespace Chimera.Core.Macro.History;

/// <summary>
/// Builds the short chronicle text of the /history Command Chat command from the era summaries of the generator.
/// It allocates strings, so call it only on a player command, not in a simulation loop.
/// </summary>
public static class ChronicleHistoryText
{
    /// <summary>Most era lines in the world chronicle (UI bound).</summary>
    public const int MaxEraLines = 8;

    /// <summary>A summary line, then up to <see cref="MaxEraLines"/> realm eras from the oldest to the newest.</summary>
    public static List<string> BuildWorldChronicle(ProceduralHistoricalChronicleGenerator generator)
    {
        ArgumentNullException.ThrowIfNull(generator);
        var reigns = SortedReigns(generator.Eras);
        int founders = 0;
        for (int i = 0; i < reigns.Count; i++) if (reigns[i].PolityId <= ProceduralHistoricalChronicleGenerator.LineageCount) founders++;

        var lines = new List<string>(MaxEraLines + 1)
        {
            $"Chronicle of {generator.SpanYears} years: {founders + generator.RiseCount} realms rose and {generator.FallCount} fell. {generator.LivingRealmCount} stand today."
        };

        int pick = Math.Min(MaxEraLines, reigns.Count);
        for (int k = 0; k < pick; k++)
        {
            // Evenly spaced picks from the oldest to the newest era. The first and the last era are always in the list.
            int index = pick == 1 ? 0 : (int)((long)k * (reigns.Count - 1) / (pick - 1));
            lines.Add(FormatEra(reigns[index]));
        }
        return lines;
    }

    /// <summary>All eras of the lineage of the first realm whose name contains <paramref name="query"/> (case is ignored).</summary>
    public static List<string> BuildCivilizationChronicle(ProceduralHistoricalChronicleGenerator generator, string query)
    {
        ArgumentNullException.ThrowIfNull(generator);
        var lines = new List<string>();
        string needle = (query ?? string.Empty).Trim();
        var reigns = SortedReigns(generator.Eras);
        CivilizationEraSummary? match = null;
        if (needle.Length > 0)
        {
            foreach (var era in reigns)
            {
                if (era.Name.ToString().Contains(needle, StringComparison.OrdinalIgnoreCase)) { match = era; break; }
            }
        }

        if (match == null)
        {
            lines.Add($"No realm named '{needle}' is in the chronicle. Type /history to see the realms.");
            return lines;
        }

        var lineage = new List<CivilizationEraSummary>();
        foreach (var era in generator.Eras) if (era.LineageId == match.Value.LineageId) lineage.Add(era);
        lineage.Sort(static (a, b) => a.StartYear.CompareTo(b.StartYear));

        lines.Add($"{match.Value.Name} and the {SpeciesWord(match.Value.SpeciesId)} line: {lineage.Count} eras.");
        foreach (var era in lineage)
        {
            string marker = era.PolityId == match.Value.PolityId && era.Kind == ChronicleEraKind.Reign ? "> " : "  ";
            lines.Add(marker + FormatEra(era));
        }
        return lines;
    }

    /// <summary>The <paramref name="count"/> ruin sites nearest to (x, z), nearest first, with compass direction and distance.</summary>
    public static List<string> BuildNearestRuins(ProceduralHistoricalChronicleGenerator generator, float x, float z, int count = 3, Func<int, bool>? isStanding = null)
    {
        ArgumentNullException.ThrowIfNull(generator);
        var sites = new List<HistoricalRuinSite>(generator.RuinSites.ToArray());
        sites.Sort((a, b) => DistanceSq(a, x, z).CompareTo(DistanceSq(b, x, z)));
        var lines = new List<string>(count + 1);
        if (sites.Count == 0)
        {
            lines.Add("No realm fell in this history, so there are no ruins.");
            return lines;
        }

        lines.Add($"The {Math.Min(count, sites.Count)} nearest ruins of {sites.Count}:");
        for (int i = 0; i < Math.Min(count, sites.Count); i++)
        {
            var r = sites[i];
            float dx = r.X - x, dz = r.Z - z;
            int meters = (int)MathF.Round(MathF.Sqrt((dx * dx) + (dz * dz)));
            lines.Add($"{meters} m {CompassWord(dx, dz)}: the ruins of {r.RealmName} ({SpeciesWord(r.SpeciesId)}), fell to {ProceduralHistoricalChronicleGenerator.CauseWord(r.FallCause)} in year {r.FallYear}, peak {r.PeakPopulation:N0} people.{StandingNote(isStanding, r.PolityId)}");
        }
        return lines;
    }

    private static string StandingNote(Func<int, bool>? isStanding, int polityId) =>
        isStanding == null ? string.Empty : isStanding(polityId) ? " A ruin stands there." : " Nothing remains.";

    /// <summary>8-point compass word for a world offset. North is -Z and east is +X, as on the minimap radar.</summary>
    public static string CompassWord(float dx, float dz)
    {
        if (dx == 0.0f && dz == 0.0f) return "here";
        float degrees = MathF.Atan2(dx, -dz) * (180.0f / MathF.PI); // 0 = north, 90 = east
        if (degrees < 0.0f) degrees += 360.0f;
        int sector = (int)MathF.Round(degrees / 45.0f) % 8; // 8 compass sectors of 45 degrees
        return sector switch
        {
            0 => "north",
            1 => "northeast",
            2 => "east",
            3 => "southeast",
            4 => "south",
            5 => "southwest",
            6 => "west",
            _ => "northwest"
        };
    }

    private static float DistanceSq(in HistoricalRuinSite r, float x, float z) => ((r.X - x) * (r.X - x)) + ((r.Z - z) * (r.Z - z));

    /// <summary>One era as one line of text.</summary>
    public static string FormatEra(in CivilizationEraSummary era)
    {
        if (era.Kind == ChronicleEraKind.Ruins)
        {
            return $"Years {era.StartYear}-{era.EndYear}: {era.FoundingPopulation:N0} survived the fall of {era.Name} and grew to {era.PeakPopulation:N0} in the ruins.";
        }

        string end = era.FallCause == CivilizationFallCause.None
            ? "still stands"
            : "fell to " + ProceduralHistoricalChronicleGenerator.CauseWord(era.FallCause);
        return $"Years {era.StartYear}-{era.EndYear}: {era.Name} ({SpeciesWord(era.SpeciesId)}), {Count(era.RulerCount, "ruler")}, peak {era.PeakPopulation:N0} people, {Count(era.WarCount, "war")}; {end}.";
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    public static string SpeciesWord(byte speciesId) => speciesId switch
    {
        1 => "dwarves",
        2 => "elves",
        3 => "humans",
        4 => "goblins",
        5 => "sky nomads",
        _ => "unknown people"
    };

    private static List<CivilizationEraSummary> SortedReigns(ReadOnlySpan<CivilizationEraSummary> eras)
    {
        var reigns = new List<CivilizationEraSummary>(eras.Length);
        foreach (var era in eras) if (era.Kind == ChronicleEraKind.Reign) reigns.Add(era);
        reigns.Sort(static (a, b) => a.StartYear != b.StartYear ? a.StartYear.CompareTo(b.StartYear) : a.LineageId.CompareTo(b.LineageId));
        return reigns;
    }
}
