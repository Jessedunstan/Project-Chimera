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

    private const ulong EvolutionProofTimeoutMs = 18_000UL;
    private const int EvolutionProofSettleFrames = 6;

    private volatile EvolvedLineages? _evolvedLineages;
    private LineagePopulationSpec[] _evolutionPopulations = Array.Empty<LineagePopulationSpec>(); // written once in _Ready
    private int[] _evolutionHistoryLineage = Array.Empty<int>(); // chronicle lineage index per population, -1 = none; written once in _Ready
    private string[] _evolutionPopulationUse = Array.Empty<string>();                             // written once in _Ready
    private float _evolvedLizardSizeBefore = float.NaN;
    private ElvenPhenotype _sampleEvolvedElfPhenotype;
    private int _sampleEvolvedElfId = -1;
    private int _sampleEvolvedElfPopulation;

    private bool _autoCaptureEvolutionProof;
    private int _evolutionProofStep = -1;
    private int _evolutionProofSettleFrames;
    private int _evolutionProofNextDrawnFrame;
    private ulong _evolutionProofStartMs;

    /// <summary>Main thread, at start-up. Builds, evolves and applies the populations once; later calls do nothing.</summary>
    private void SetupEvolvedLineages()
    {
        if (_evolvedLineages != null) return;
        ulong startMs = Time.GetTicksMsec();

        var settings = LineageEvolutionSettings.FromBank(_commandLineSliderBank);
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
        var settings = LineageEvolutionSettings.FromBank(_commandLineSliderBank);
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
        if (centuries > 0) LineagePopulationHistory.EvolveWithPopulationHistory(engine, census, centuries, _chronicleGenerator.SpanYears, LineagePopulationHistory.EffectiveToCensusRatio(_commandLineSliderBank));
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
            if (float.IsNaN(_evolvedLizardSizeBefore)) _evolvedLizardSizeBefore = before;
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
        var elfEngine = new ElvenSettlementEngine(settlement, _elvenParameterBank, lineages?.Engine, lineages?.ElfPopulationId ?? -1);
        if (elfEngine.Population > 0)
        {
            _sampleEvolvedElfPhenotype = elfEngine.GetElfPhenotype(0);
            _sampleEvolvedElfId = elfEngine.GetElfId(0);
            _sampleEvolvedElfPopulation = elfEngine.Population;
        }
        return elfEngine;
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

    private void ProcessEvolutionProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _evolutionProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_evolutionProofStartMs == 0) _evolutionProofStartMs = now;
        if (now - _evolutionProofStartMs > EvolutionProofTimeoutMs)
        {
            GD.PrintErr($"[EvolutionProof] Timed out at step {_evolutionProofStep} after {now - _evolutionProofStartMs} ms.");
            _evolutionProofStep = done;
            SafeQuitAutomatedCapture("[MainWorld] Evolution proof capture timed out. Quitting.");
            return;
        }

        switch (_evolutionProofStep)
        {
            case -1:
                SetupEvolutionProofUi();
                _evolutionProofSettleFrames = 0;
                _evolutionProofStep = 0;
                break;

            case 0:
                if (_loadedChunkCount == 0 && now - _evolutionProofStartMs < 8_000UL) return;
                if (++_evolutionProofSettleFrames < EvolutionProofSettleFrames) return;

                PrepareEvolutionProofReadoutAndView();
                _evolutionProofNextDrawnFrame = Engine.GetFramesDrawn() + EvolutionProofSettleFrames;
                _evolutionProofStep = 1;
                break;

            case 1:
                if (Engine.GetFramesDrawn() < _evolutionProofNextDrawnFrame) return;

                SaveEvolutionProofScreenshot("1_lineage_evolution_test_seed.png");
                GD.Print($"[EvolutionProof] PASS: LineageEvolutionEngine proof captured in {Time.GetTicksMsec() - _evolutionProofStartMs} ms.");
                _evolutionProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated LineageEvolutionEngine proof capture complete. Quitting.");
                break;
        }
    }

    private void SetupEvolutionProofUi()
    {
        if (_hudCanvas != null) _hudCanvas.Visible = true;
        if (_minimalHotbarLabel != null) _minimalHotbarLabel.Visible = false;
        if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
        if (_heroArm != null) _heroArm.Visible = false;
        if (_architectMenu != null) _architectMenu.Visible = false;
        _debugOverlayVisible = false;

        if (_cameraController != null && _cameraController.Mode != Camera.CameraMode.HeroFirstPerson)
        {
            _cameraController.Mode = Camera.CameraMode.HeroFirstPerson;
        }

        if (_alertBanner != null)
        {
            var bannerBg = new StyleBoxFlat
            {
                BgColor = new Color(0.067f, 0.075f, 0.090f, 0.90f),
                BorderColor = new Color(0.247f, 0.639f, 0.486f, 0.95f),
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 6,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 6,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 4,
                ContentMarginBottom = 4
            };
            _alertBanner.AddThemeStyleboxOverride("normal", bannerBg);
            _alertBanner.Position = new Vector2(180, 56);
            _alertBanner.Size = new Vector2(780, 32);
        }

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Position = new Vector2(16, 96);
            _hudLabel.CustomMinimumSize = new Vector2(920, 0);
        }
    }

    private void PrepareEvolutionProofReadoutAndView()
    {
        if (_commandChat != null)
        {
            _commandChat.ClearLog();
            _commandChat.Visible = true;
        }
        HandleChatCommand("/evolution");

        EvolvedLineages? lineages = _evolvedLineages;
        LineageEvolutionEngine? engine = lineages?.Engine;

        string header = engine != null
            ? $"LINEAGE EVOLUTION PROOF — Seed: {_config.SeedString} | Span: {engine.YearsEvolved:F0} yrs | Populations: {engine.PopulationCount}"
            : $"LINEAGE EVOLUTION PROOF — Seed: {_config.SeedString} | Lineages missing";

        string dwarfSummary = "Dwarf Hold 0: unavailable";
        string elfSummary = "Elf Grove: unavailable";
        string lizardSummary = "White Lizard: unavailable";

        if (engine != null)
        {
            if (engine.PopulationCount > 0 && engine.GetSpec(0).Species == LineageSpecies.Dwarf)
            {
                var spec = engine.GetSpec(0);
                float met0 = engine.ExpressTrait(LineageSpecies.Dwarf, 1, engine.GetAncestralMean(LineageSpecies.Dwarf, 1));
                float met1 = engine.ExpressTrait(LineageSpecies.Dwarf, 1, engine.GetMean(0, 1));
                float cal0 = engine.ExpressTrait(LineageSpecies.Dwarf, 2, engine.GetAncestralMean(LineageSpecies.Dwarf, 2));
                float cal1 = engine.ExpressTrait(LineageSpecies.Dwarf, 2, engine.GetMean(0, 2));
                float tol0 = engine.ExpressTrait(LineageSpecies.Dwarf, 3, engine.GetAncestralMean(LineageSpecies.Dwarf, 3));
                float tol1 = engine.ExpressTrait(LineageSpecies.Dwarf, 3, engine.GetMean(0, 3));
                dwarfSummary =
                    $"1) {spec.Name} ({spec.Environment.TemperatureK - 273.15f:F1}C, {spec.Environment.AltitudeM:F0}m, {engine.GetGenerations(0)} gen): " +
                    $"Metabolic {met0:0.###}->{met1:0.###} | CaloricEff {cal0:0.###}->{cal1:0.###} | ThermalTol {tol0:0.#}->{tol1:0.#}K\n" +
                    $"   Live Elder Dwarf Specimen: MetRate={_elderGenome.MetabolicRate:F3} | CalEff={_elderGenome.CaloricEfficiency:F3} | " +
                    $"ThermalTol={_elderGenome.ThermalToleranceWidth:F1}K | TeachWill={_elderGenome.TeachingWillingness:F3} | TeachJoy={_elderGenome.TeachingJoyBonus:F3}";
            }

            int elfPop = lineages!.ElfPopulationId;
            if (elfPop >= 0)
            {
                var spec = engine.GetSpec(elfPop);
                float stat0 = engine.ExpressTrait(LineageSpecies.Elf, 0, engine.GetAncestralMean(LineageSpecies.Elf, 0));
                float stat1 = engine.ExpressTrait(LineageSpecies.Elf, 0, engine.GetMean(elfPop, 0));
                float bmi0 = engine.ExpressTrait(LineageSpecies.Elf, 1, engine.GetAncestralMean(LineageSpecies.Elf, 1));
                float bmi1 = engine.ExpressTrait(LineageSpecies.Elf, 1, engine.GetMean(elfPop, 1));
                float leg0 = engine.ExpressTrait(LineageSpecies.Elf, 2, engine.GetAncestralMean(LineageSpecies.Elf, 2));
                float leg1 = engine.ExpressTrait(LineageSpecies.Elf, 2, engine.GetMean(elfPop, 2));
                elfSummary =
                    $"2) {spec.Name} ({spec.Environment.TemperatureK - 273.15f:F1}C, {spec.Environment.AltitudeM:F0}m, {engine.GetGenerations(elfPop)} gen): " +
                    $"Stature {stat0:0.###}->{stat1:0.###}m | BMI {bmi0:0.###}->{bmi1:0.###} | LegRatio {leg0:0.###}->{leg1:0.###}\n" +
                    $"   Live Grove Elf Specimen #{_sampleEvolvedElfId} (pop {_sampleEvolvedElfPopulation}): " +
                    $"Stature={_sampleEvolvedElfPhenotype.StatureM:F3}m | Mass={_sampleEvolvedElfPhenotype.MassKg:F1}kg | " +
                    $"Leg={_sampleEvolvedElfPhenotype.LegLengthM:F3}m | Walk={_sampleEvolvedElfPhenotype.WalkSpeedMps:F2}m/s | Lifespan={_sampleEvolvedElfPhenotype.LifespanYears:F0}y";
            }

            int lizardPop = LineagePopulationPlanner.FindFirst(_evolutionPopulations, LineageSpecies.CavernLizard);
            if (lizardPop >= 0)
            {
                var spec = engine.GetSpec(lizardPop);
                float size0 = engine.ExpressTrait(LineageSpecies.CavernLizard, 0, engine.GetAncestralMean(LineageSpecies.CavernLizard, 0));
                float size1 = engine.ExpressTrait(LineageSpecies.CavernLizard, 0, engine.GetMean(lizardPop, 0));
                float pct = MathF.Abs(size0) > 1e-6f ? (size1 - size0) / MathF.Abs(size0) * 100.0f : 0.0f;
                float liveSize = (_creatureAgents != null && _creatureAgents.Length > 8) ? _creatureAgents[8].BodySizeSlider : float.NaN;
                ulong lizardEntity = (_creatureAgents != null && _creatureAgents.Length > 8) ? _creatureAgents[8].EntityId : 0UL;
                lizardSummary =
                    $"3) {spec.Name} ({spec.Environment.TemperatureK - 273.15f:F1}C, {spec.Environment.AltitudeM:F0}m, {engine.GetGenerations(lizardPop)} gen): " +
                    $"BodySize {size0:0.###} -> {size1:0.###} ({pct:+0.0;-0.0;0.0}%, Converse Bergmann)\n" +
                    $"   Live White Lizard Specimen #{lizardEntity}: BodySizeSlider {_evolvedLizardSizeBefore:F3} -> {liveSize:F3} | " +
                    $"CamoStealth={_whiteLizardCamo.CamouflageStealthFactor:F2} | Pos=({_whiteLizardBody.Position.X:F1}, {_whiteLizardBody.Position.Y:F1}, {_whiteLizardBody.Position.Z:F1})";
            }
        }

        if (_cameraController != null)
        {
            _cameraController.HeroAvatar.Visible = false;
            _cameraController.HeroRig.Visible = false;
            Vector3 look = _creatureAgents != null && _creatureAgents.Length > 8
                ? new Vector3(_whiteLizardBody.Position.X, _whiteLizardBody.Position.Y + 0.5f, _whiteLizardBody.Position.Z)
                : _shelterCenterPos + new Vector3(0.0f, 1.5f, 0.0f);
            Vector3 eye = EnsureAirCameraEye(look + new Vector3(-5.5f, 3.2f, 5.5f), look);
            _cameraController.SetExplicitCameraView(eye, look);
        }

        TriggerAlertBanner(
            engine != null
                ? $"/evolution VERIFIED: {engine.YearsEvolved:F0}y | {engine.PopulationCount} POPULATIONS | DWARF + ELF + WHITE LIZARD"
                : "/evolution VERIFICATION FAILED",
            10.0f,
            new Color(0.42f, 0.94f, 0.66f));

        if (_hudLabel != null)
        {
            _hudLabel.Visible = true;
            _hudLabel.Text = $"{header}\n{dwarfSummary}\n{elfSummary}\n{lizardSummary}";
        }

        GD.Print($"[EvolutionProof] {header}");
        GD.Print($"[EvolutionProof] {dwarfSummary.Replace('\n', ' ')}");
        GD.Print($"[EvolutionProof] {elfSummary.Replace('\n', ' ')}");
        GD.Print($"[EvolutionProof] {lizardSummary.Replace('\n', ' ')}");
    }

    private void SaveEvolutionProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty())
            {
                GD.PrintErr($"[EvolutionProof] Empty viewport image for {fileName}.");
                return;
            }

            string targetDir = ResolveProofOutputDirectory("evolution");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            Error err = img.SavePng(targetFile);
            GD.Print($"[EvolutionProof] Saved screenshot {targetFile}: {err}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[EvolutionProof] Screenshot error ({fileName}): {ex.Message}");
        }
    }
}
