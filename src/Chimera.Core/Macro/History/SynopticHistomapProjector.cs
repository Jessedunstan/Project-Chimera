using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.History;

/// <summary>
/// Deterministic historical person candidate extracted from the 2,000+ year chronicle
/// for timeline inspection, possession, or lineage anchoring.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalPersonCandidate
{
    public readonly int CandidateId;
    public readonly byte SpeciesId;
    public readonly int CivilizationId;
    public readonly ushort ActiveYear;
    public readonly int LocationX;
    public readonly int LocationY;
    public readonly int LocationZ;
    public readonly ulong GenomeSeed;
    public readonly byte IsLiving;
    public readonly FixedString64 Name;
    public readonly FixedString64 RoleTitle;

    public HistoricalPersonCandidate(
        int candidateId,
        byte speciesId,
        int civilizationId,
        ushort activeYear,
        int locationX,
        int locationY,
        int locationZ,
        ulong genomeSeed,
        bool isLiving,
        FixedString64 name,
        FixedString64 roleTitle)
    {
        CandidateId = candidateId;
        SpeciesId = speciesId;
        CivilizationId = civilizationId;
        ActiveYear = activeYear;
        LocationX = locationX;
        LocationY = locationY;
        LocationZ = locationZ;
        GenomeSeed = genomeSeed;
        IsLiving = (byte)(isLiving ? 1 : 0);
        Name = name;
        RoleTitle = roleTitle;
    }
}

/// <summary>
/// Deterministic world-state snapshot reconstructed at a historical year for Timeline Travel.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HistoricalEraSnapshot
{
    public readonly ushort TargetYear;
    public readonly ulong EraMicroTick;
    public readonly ulong EraSeed;
    public readonly int ActiveCivilizations;
    public readonly int LivingSpires;
    public readonly int ForgedArtifacts;
    public readonly int DwarvenPop;
    public readonly int ElvenPop;
    public readonly int GoblinPop;
    public readonly int HumanPop;
    public readonly FixedString64 EraAgeLabel;
    public readonly FixedString64 DominantCivName;

    public HistoricalEraSnapshot(
        ushort targetYear,
        ulong eraMicroTick,
        ulong eraSeed,
        int activeCivilizations,
        int livingSpires,
        int forgedArtifacts,
        int dwarvenPop,
        int elvenPop,
        int goblinPop,
        int humanPop,
        FixedString64 eraAgeLabel,
        FixedString64 dominantCivName)
    {
        TargetYear = targetYear;
        EraMicroTick = eraMicroTick;
        EraSeed = eraSeed;
        ActiveCivilizations = activeCivilizations;
        LivingSpires = livingSpires;
        ForgedArtifacts = forgedArtifacts;
        DwarvenPop = dwarvenPop;
        ElvenPop = elvenPop;
        GoblinPop = goblinPop;
        HumanPop = humanPop;
        EraAgeLabel = eraAgeLabel;
        DominantCivName = dominantCivName;
    }
}

/// <summary>
/// Deterministic predictive lookahead forecast exposed to Presentation and chunk streaming
/// so upcoming world/historical shifts can be pre-loaded before they occur.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PredictiveLookaheadForecast
{
    public readonly ulong ForecastMicroTick;
    public readonly int TargetX;
    public readonly int TargetY;
    public readonly int TargetZ;
    public readonly float Confidence;
    public readonly FixedString64 Summary;

    public PredictiveLookaheadForecast(
        ulong forecastMicroTick,
        int targetX,
        int targetY,
        int targetZ,
        float confidence,
        FixedString64 summary)
    {
        ForecastMicroTick = forecastMicroTick;
        TargetX = targetX;
        TargetY = targetY;
        TargetZ = targetZ;
        Confidence = confidence;
        Summary = summary;
    }
}

/// <summary>
/// Pure C# zero-alloc projector bridging ProceduralHistoricalChronicleGenerator
/// to SynopticStreamgraphSampler, timeline person selection, and predictive lookahead.
/// </summary>
public static class SynopticHistomapProjector
{
    public const long TicksPerYear = 60L * 60L * 24L * 365L; // 60Hz * 365d

    /// <summary>
    /// Aggregates CenturyPopulations into normalized SynopticStreamSample entries (0-alloc).
    /// </summary>
    public static int BuildStreamSamples(
        ProceduralHistoricalChronicleGenerator generator,
        Span<SynopticStreamSample> destination)
    {
        if (generator == null || destination.IsEmpty) return 0;

        var pops = generator.CenturyPopulations;
        int centuries = Math.Min(generator.CenturiesPerLineage, destination.Length);
        if (centuries <= 0 || pops.Length == 0)
        {
            destination[0] = new SynopticStreamSample(0, 0.25f, 0.25f, 0.25f, 0.25f);
            return 1;
        }

        for (int c = 0; c < centuries; c++)
        {
            float dw = 1f, el = 1f, gb = 1f, hm = 1f;
            for (int i = 0; i < pops.Length; i++)
            {
                ref readonly var s = ref pops[i];
                if (s.Century != c) continue;
                float val = MathF.Max(1f, s.EndPopulation > 0 ? s.EndPopulation : s.PeakPopulation * 0.25f);
                switch (s.SpeciesId)
                {
                    case 0: dw += val; break; // Dwarven
                    case 1: el += val; break; // Elven
                    case 2: gb += val; break; // Goblin
                    default: hm += val; break; // Human / Sky
                }
            }
            long tick = (long)c * 100L * TicksPerYear;
            destination[c] = new SynopticStreamSample(tick, dw, el, gb, hm);
        }

        return centuries;
    }

    /// <summary>
    /// Extracts selectable historical figures from civilizations and artifact creators (0-alloc).
    /// </summary>
    public static int ExtractPersonCandidates(
        ProceduralHistoricalChronicleGenerator generator,
        ulong worldSeed,
        Span<HistoricalPersonCandidate> destination)
    {
        if (generator == null || destination.IsEmpty) return 0;

        int count = 0;
        var civs = generator.Civilizations;
        for (int i = 0; i < civs.Length && count < destination.Length; i++)
        {
            ref readonly var civ = ref civs[i];
            ulong gSeed = MixSeed(worldSeed, (ulong)(civ.CivilizationId + 1), civ.FoundedYear);
            string title = civ.IsActive != 0 ? "Living Sovereign" : "Historical Founder";
            destination[count] = new HistoricalPersonCandidate(
                candidateId: count + 1,
                speciesId: civ.SpeciesId,
                civilizationId: civ.CivilizationId,
                activeYear: civ.FoundedYear,
                locationX: civ.CapitalX,
                locationY: civ.CapitalY,
                locationZ: civ.CapitalZ,
                genomeSeed: gSeed,
                isLiving: civ.IsActive != 0,
                name: civ.RulerName,
                roleTitle: new FixedString64(title));
            count++;
        }

        var arts = generator.Artifacts;
        for (int i = 0; i < arts.Length && count < destination.Length; i++)
        {
            ref readonly var art = ref arts[i];
            ulong gSeed = MixSeed(worldSeed, (ulong)(art.ArtifactId + 1000), art.CreatedYear);
            destination[count] = new HistoricalPersonCandidate(
                candidateId: count + 1,
                speciesId: (byte)(i % 4),
                civilizationId: 0,
                activeYear: art.CreatedYear,
                locationX: art.LocationX,
                locationY: art.LocationY,
                locationZ: art.LocationZ,
                genomeSeed: gSeed,
                isLiving: false,
                name: art.CreatorName,
                roleTitle: new FixedString64("Master Artificer"));
            count++;
        }

        return count;
    }

    /// <summary>
    /// Deterministic lookahead query for chunk streaming and presentation pre-warming.
    /// </summary>
    public static PredictiveLookaheadForecast LookaheadQuery(
        ProceduralHistoricalChronicleGenerator generator,
        ulong currentMicroTick)
    {
        if (generator != null && generator.Spires.Length > 0)
        {
            ref readonly var spire = ref generator.Spires[0];
            return new PredictiveLookaheadForecast(
                forecastMicroTick: currentMicroTick + 3600UL,
                targetX: spire.LocationX,
                targetY: spire.LocationY,
                targetZ: spire.LocationZ,
                confidence: 0.92f,
                summary: new FixedString64("Necromancer Spire aura surge forecast"));
        }

        return new PredictiveLookaheadForecast(
            forecastMicroTick: currentMicroTick + 3600UL,
            targetX: 0,
            targetY: 20,
            targetZ: 0,
            confidence: 0.75f,
            summary: new FixedString64("Nominal surface horizon lookahead"));
    }

    /// <summary>
    /// Deterministic zero-alloc reconstruction of world & civilization state at a target historical year.
    /// </summary>
    public static HistoricalEraSnapshot ReconstructEraAtYear(
        ProceduralHistoricalChronicleGenerator generator,
        ulong worldSeed,
        ushort targetYear)
    {
        ulong eraTick = (ulong)targetYear * (ulong)TicksPerYear;
        ulong eraSeed = MixSeed(worldSeed, targetYear, 0x4552415F53494D55UL);
        if (generator == null)
        {
            return new HistoricalEraSnapshot(
                targetYear, eraTick, eraSeed, 0, 0, 0, 0, 0, 0, 0,
                new FixedString64("Age of Myth"),
                new FixedString64("Uncharted Frontier"));
        }

        int activeCivs = 0;
        FixedString64 dominantCiv = new("Uncharted Frontier");
        var civs = generator.Civilizations;
        for (int i = 0; i < civs.Length; i++)
        {
            ref readonly var c = ref civs[i];
            if (c.FoundedYear <= targetYear)
            {
                activeCivs++;
                if (activeCivs == 1 || c.IsActive != 0)
                {
                    dominantCiv = c.Name;
                }
            }
        }

        int spires = 0;
        var spireSpan = generator.Spires;
        for (int i = 0; i < spireSpan.Length; i++)
        {
            if (spireSpan[i].YearErected <= targetYear) spires++;
        }

        int artifacts = 0;
        var artSpan = generator.Artifacts;
        for (int i = 0; i < artSpan.Length; i++)
        {
            if (artSpan[i].CreatedYear <= targetYear) artifacts++;
        }

        int targetCentury = Math.Max(0, targetYear / 100);
        int dw = 0, el = 0, gb = 0, hm = 0;
        var pops = generator.CenturyPopulations;
        int maxCentury = Math.Max(0, generator.CenturiesPerLineage - 1);
        int clampedCentury = Math.Min(targetCentury, maxCentury);
        for (int i = 0; i < pops.Length; i++)
        {
            ref readonly var s = ref pops[i];
            if (s.Century != clampedCentury) continue;
            int val = s.EndPopulation > 0 ? s.EndPopulation : (int)MathF.Round(s.PeakPopulation * 0.25f);
            switch (s.SpeciesId)
            {
                case 0: dw += val; break;
                case 1: el += val; break;
                case 2: gb += val; break;
                default: hm += val; break;
            }
        }

        string ageLabel = (spires, activeCivs, artifacts) switch
        {
            ( >= 2, _, _) => "Age of Twilight & Spires",
            (_, >= 3, >= 4) => "Age of Golden Craft",
            (_, >= 2, _) => "Age of Rising Realms",
            _ => "Age of Myth"
        };

        return new HistoricalEraSnapshot(
            targetYear: targetYear,
            eraMicroTick: eraTick,
            eraSeed: eraSeed,
            activeCivilizations: activeCivs,
            livingSpires: spires,
            forgedArtifacts: artifacts,
            dwarvenPop: dw,
            elvenPop: el,
            goblinPop: gb,
            humanPop: hm,
            eraAgeLabel: new FixedString64(ageLabel),
            dominantCivName: dominantCiv);
    }

    private static ulong MixSeed(ulong seed, ulong a, ulong b)
    {
        ulong z = seed ^ (a * 0x9E3779B97F4A7C15UL) ^ (b * 0xBF58476D1CE4E5B9UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
