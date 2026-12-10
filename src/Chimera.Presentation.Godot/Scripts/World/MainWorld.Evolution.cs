using System;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Evolution;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Lineage evolution. At start-up the main thread places the dwarf holds and the elf grove population
/// (<see cref="LineagePopulationPlanner"/>), evolves them over slider <c>EvolutionSpanYears</c> (sliders 830-845)
/// and builds the <c>/evolution</c> text. The elves of the settlement then take their genomes from the evolved
/// elf population.
/// Thread rule: the populations are built once, before the simulation worker starts (Thread.Start is a memory
/// barrier), and nothing writes them after that. The worker only samples them (read only) when it makes a new elf
/// population, and the main thread only prints the text that start-up built. So no lock is necessary.
/// </summary>
public partial class MainWorld
{
    private readonly ContinuousParameterBank _evolutionParameterBank = new();
    private LineageEvolutionEngine? _evolvedLineages; // written once on the main thread in _Ready, then read only
    private int _evolvedElfPopulationId = -1;
    private string[] _evolutionReportLines = Array.Empty<string>();

    /// <summary>Main thread, at start-up. Builds and evolves the populations once; later calls do nothing.</summary>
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

        LineagePopulationSpec[] populations = LineagePopulationPlanner.Plan(
            _config.Seed, _stratigraphy, _config.WaterSeaLevelY, in climate, in settings,
            _shelterCenterPos.X, _shelterCenterPos.Z, groveX, groveZ);
        var engine = new LineageEvolutionEngine(_config.Seed, populations, in settings, _elvenParameterBank);
        engine.EvolveYears(settings.SpanYears);

        _evolvedElfPopulationId = LineagePopulationPlanner.FindFirst(populations, LineageSpecies.Elf);
        _evolutionReportLines = LineageEvolutionReport.BuildLines(engine);
        _evolvedLineages = engine;

        GD.Print($"[MainWorld] Evolution: {populations.Length} populations evolved over {settings.SpanYears:F0} years in {Time.GetTicksMsec() - startMs} ms.");
        foreach (string line in _evolutionReportLines) GD.Print($"[MainWorld] Evolution: {line}");
    }

    /// <summary>
    /// Makes the elf settlement engine. The elves take their genomes from the evolved elf population.
    /// Set <paramref name="buildLineagesFirst"/> only on the main thread at start-up.
    /// </summary>
    private ElvenSettlementEngine CreateEvolvedElvenEngine(ElvenCanopySettlement settlement, bool buildLineagesFirst)
    {
        if (buildLineagesFirst) SetupEvolvedLineages();
        return new ElvenSettlementEngine(settlement, _elvenParameterBank, _evolvedLineages, _evolvedElfPopulationId);
    }

    private bool TryHandleEvolutionCommand(string verb, string[] parts)
    {
        if (verb != "/evolution") return false;
        if (_evolutionReportLines.Length == 0)
        {
            _commandChat?.AddLogMessage("[color=#b0bec5]🧬 Evolution: the populations are not built yet. Wait until the world is ready.[/color]");
            return true;
        }

        _commandChat?.AddLogMessage($"[color=#a5d6a7]🧬 {_evolutionReportLines[0]}[/color]");
        for (int i = 1; i < _evolutionReportLines.Length; i++)
        {
            _commandChat?.AddLogMessage($"[color=#e0e0e0]{_evolutionReportLines[i]}[/color]");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]The elves of the grove take their genomes from the evolved elf population.[/color]");
        return true;
    }
}
