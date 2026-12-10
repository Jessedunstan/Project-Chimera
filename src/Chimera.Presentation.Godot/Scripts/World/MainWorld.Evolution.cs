using System;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Evolution;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Races;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Lineage evolution. At start-up the main thread places the populations (<see cref="LineagePopulationPlanner"/>):
/// the dwarf holds, the elf grove and the White Lizards. It evolves them over slider <c>EvolutionSpanYears</c> and
/// applies them to spawning: the grove elves, the elder dwarf (teaching) and the White Lizard body size.
/// Thread rule: one immutable <see cref="EvolvedLineages"/> holder carries the engine and its report text. The main
/// thread writes the first holder in _Ready, before the simulation worker starts. When an elf slider changes, the
/// worker builds and evolves a new engine from the current sliders and publishes a new holder with one volatile
/// reference write. Nothing changes an engine after its holder is published, so a reader never sees a new engine with
/// old report text, and no lock is necessary.
/// </summary>
public partial class MainWorld
{
    private const ulong ElderGenomeSalt = 0x454C444552444E41UL; // "ELDERDNA": the elder's individual seed stream
    private const ulong LizardGenomeSalt = 0x4C495A415244444EUL; // "LIZARDDN": the lizards' individual seed stream

    /// <summary>An evolved engine and the text that describes it. Immutable after construction.</summary>
    private sealed record EvolvedLineages(LineageEvolutionEngine Engine, int ElfPopulationId, string[] ReportLines);

    private readonly ContinuousParameterBank _evolutionParameterBank = new();
    private volatile EvolvedLineages? _evolvedLineages;
    private LineagePopulationSpec[] _evolutionPopulations = Array.Empty<LineagePopulationSpec>(); // written once in _Ready
    private int[] _evolutionHistoryLineage = Array.Empty<int>(); // chronicle lineage index per population, -1 = none; written once in _Ready
    private string[] _evolutionPopulationUse = Array.Empty<string>();                             // written once in _Ready

    /// <summary>Main thread, at start-up. Builds, evolves and applies the populations once; later calls do nothing.</summary>
    private void SetupEvolvedLineages()
    {
        if (_evolvedLineages != null) return;
        ulong startMs = Time.GetTicksMsec();

        var settings = LineageEvolutionSettings.FromBank(_evolutionParameterBank);
        var climate = AlpineClimateSettings.Default;
        float groveX = float.NaN, groveZ = float.NaN;
        if (_elvenSettlement != null)
        {
            var heart = _elvenSettlement.GetTree(_elvenSettlement.HeartTreeIndex);
            groveX = heart.OriginX;
            groveZ = heart.OriginZ;
        }

        float lizardX = float.NaN, lizardZ = float.NaN;
        for (int i = 0; i < (_creatureAgents?.Length ?? 0); i++)
        {
            if (_creatureAgents![i].SpeciesId != (byte)CreatureSpeciesId.WhiteLizard) continue;
            lizardX = _creatureAgents[i].Position.X;
            lizardZ = _creatureAgents[i].Position.Z;
            break;
        }

        _evolutionPopulations = LineagePopulationPlanner.Plan(
            _config.Seed, _stratigraphy, _config.WaterSeaLevelY, in climate, in settings,
            _shelterCenterPos.X, _shelterCenterPos.Z, groveX, groveZ, lizardX, lizardZ);
        // Each dwarf or elf realm of the chronicle is a population at its capital; its census drives the drift.
        var withRealms = new System.Collections.Generic.List<LineagePopulationSpec>(_evolutionPopulations);
        var lineageOf = new System.Collections.Generic.List<int>(new int[_evolutionPopulations.Length]);
        for (int p = 0; p < lineageOf.Count; p++) lineageOf[p] = -1;
        foreach (var civ in _chronicleGenerator.Civilizations)
        {
            if (civ.SpeciesId != 1 && civ.SpeciesId != 2) continue; // only the dwarf and elf realms have a genome
            var env = LineagePopulationPlanner.SampleEnvironment(_config.Seed, civ.CapitalX, civ.CapitalY, civ.CapitalZ, _config.WaterSeaLevelY, in climate);
            withRealms.Add(new LineagePopulationSpec(civ.Name.ToString(), civ.SpeciesId == 1 ? LineageSpecies.Dwarf : LineageSpecies.Elf, env, civ.CapitalX, civ.CapitalZ, (int)settings.EffectivePopulation));
            lineageOf.Add(civ.CivilizationId - 1);
        }
        _evolutionPopulations = withRealms.ToArray();
        _evolutionHistoryLineage = lineageOf.ToArray();
        _evolutionPopulationUse = new string[_evolutionPopulations.Length];
        for (int p = 0; p < _evolutionPopulations.Length; p++)
        {
            _evolutionPopulationUse[p] = p == 0 ? "spawns: the elder dwarf (teaching genome)"
                : _evolutionHistoryLineage[p] >= 0 ? "realm of the chronicle, census by century (shown only)"
                : _evolutionPopulations[p].Species switch
                {
                    LineageSpecies.Elf => "spawns: the grove elves",
                    LineageSpecies.CavernLizard => "spawns: the White Lizard body size",
                    _ => "shown only (no spawn uses this hold)"
                };
        }

        EvolvedLineages lineages = BuildEvolvedLineages();
        ApplyEvolvedDwarfAndLizards(lineages.Engine);
        _evolvedLineages = lineages;

        GD.Print($"[MainWorld] Evolution: {_evolutionPopulations.Length} populations evolved over {lineages.Engine.YearsEvolved:F0} years in {Time.GetTicksMsec() - startMs} ms.");
        foreach (string line in lineages.ReportLines) GD.Print($"[MainWorld] Evolution: {line}");
    }

    /// <summary>Builds and evolves a new engine from the current sliders. Any thread; reads only immutable start-up data.</summary>
    private EvolvedLineages BuildEvolvedLineages()
    {
        var settings = LineageEvolutionSettings.FromBank(_evolutionParameterBank);
        var engine = new LineageEvolutionEngine(_config.Seed, _evolutionPopulations, in settings, _elvenParameterBank);
        int centuries = _chronicleGenerator.CenturiesPerLineage;
        ReadOnlySpan<Chimera.Core.Macro.History.CenturyPopulationSample> samples = _chronicleGenerator.CenturyPopulations;
        int[] census = new int[_evolutionPopulations.Length * Math.Max(centuries, 1)];
        for (int p = 0; p < _evolutionPopulations.Length && centuries > 0; p++)
        {
            int lineage = _evolutionHistoryLineage[p];
            if (lineage < 0) continue; // no history: the planned size stays
            for (int c = 0; c < centuries; c++) { var s = samples[(lineage * centuries) + c]; census[(p * centuries) + c] = LineagePopulationHistory.CenturyCensus(s.MinPopulation, s.EndPopulation); }
        }
        if (centuries > 0) LineagePopulationHistory.EvolveWithPopulationHistory(engine, census, centuries, _chronicleGenerator.SpanYears, LineagePopulationHistory.EffectiveToCensusRatio(_evolutionParameterBank));
        else engine.EvolveYears(settings.SpanYears);
        int elfId = LineagePopulationPlanner.FindFirst(_evolutionPopulations, LineageSpecies.Elf);
        return new EvolvedLineages(engine, elfId, LineageEvolutionReport.BuildLines(engine, _evolutionPopulationUse));
    }

    /// <summary>Main thread, at start-up, before the worker starts: the elder genome and the lizard body sizes.</summary>
    private void ApplyEvolvedDwarfAndLizards(LineageEvolutionEngine engine)
    {
        if (_evolutionPopulations.Length > 0 && _evolutionPopulations[0].Species == LineageSpecies.Dwarf)
        {
            _elderGenome = engine.SampleDwarfGenome(0, ElvenGenome.Mix(_config.Seed, ElderGenomeSalt));
        }

        int lizardPop = LineagePopulationPlanner.FindFirst(_evolutionPopulations, LineageSpecies.CavernLizard);
        if (lizardPop < 0 || _creatureAgents == null) return;
        ContinuousParameterBank.TryGetDefinition(SliderId.BioBodySize, out SliderDefinition bodySize);
        for (int i = 0; i < _creatureAgents.Length; i++)
        {
            if (_creatureAgents[i].SpeciesId != (byte)CreatureSpeciesId.WhiteLizard) continue;
            float gene = engine.SampleIndividualGenome(lizardPop, ElvenGenome.Mix(_config.Seed ^ LizardGenomeSalt, _creatureAgents[i].EntityId)).Genes[0];
            float before = _creatureAgents[i].BodySizeSlider;
            _creatureAgents[i].BodySizeSlider = bodySize.Clamp(before * (1.0f + gene));
            GD.Print($"[MainWorld] Evolution: White Lizard {_creatureAgents[i].EntityId} body size {before:F3} -> {_creatureAgents[i].BodySizeSlider:F3}.");
        }
    }

    /// <summary>
    /// Makes the elf settlement engine from the published lineages. Main thread at start-up with
    /// <paramref name="buildLineagesFirst"/>; the worker calls it through <see cref="RebuildEvolvedElvenEngine"/>.
    /// </summary>
    private ElvenSettlementEngine CreateEvolvedElvenEngine(ElvenCanopySettlement settlement, bool buildLineagesFirst)
    {
        if (buildLineagesFirst) SetupEvolvedLineages();
        EvolvedLineages? lineages = _evolvedLineages;
        return new ElvenSettlementEngine(settlement, _elvenParameterBank, lineages?.Engine, lineages?.ElfPopulationId ?? -1);
    }

    /// <summary>
    /// Simulation worker, after an elf slider change: evolves the lineages again from the current sliders (about 1 ms),
    /// publishes them, and makes the new elves from them.
    /// </summary>
    private ElvenSettlementEngine RebuildEvolvedElvenEngine(ElvenCanopySettlement settlement)
    {
        if (_evolutionPopulations.Length > 0) _evolvedLineages = BuildEvolvedLineages();
        return CreateEvolvedElvenEngine(settlement, buildLineagesFirst: false);
    }

    private bool TryHandleEvolutionCommand(string verb, string[] parts)
    {
        if (verb != "/evolution") return false;
        string[] lines = _evolvedLineages?.ReportLines ?? Array.Empty<string>();
        if (lines.Length == 0)
        {
            _commandChat?.AddLogMessage("[color=#b0bec5]🧬 Evolution: the populations are not built yet. Wait until the world is ready.[/color]");
            return true;
        }

        _commandChat?.AddLogMessage($"[color=#a5d6a7]🧬 {lines[0]}[/color]");
        for (int i = 1; i < lines.Length; i++)
        {
            _commandChat?.AddLogMessage($"[color=#e0e0e0]{lines[i]}[/color]");
        }
        _commandChat?.AddLogMessage($"[color=#b0bec5]Elder dwarf genome: MetabolicRate {_elderGenome.MetabolicRate:F3}, CaloricEfficiency {_elderGenome.CaloricEfficiency:F3}, TeachingWillingness {_elderGenome.TeachingWillingness:F3}, TeachingJoyBonus {_elderGenome.TeachingJoyBonus:F3} (see /teach).[/color]");
        return true;
    }
}
