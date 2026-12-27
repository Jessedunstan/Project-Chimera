using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The Elves of the giant redwoods. Core: <see cref="ElvenCanopySettlement"/> (the plan, grown as real voxels) and
/// <see cref="ElvenSettlementEngine"/> (the elves). All traits come from sliders 600-625 in a
/// <see cref="ContinuousParameterBank"/>; the grove comes from the world seed.
/// Simulation worker: engine step, voxel growth, grievance. Main thread: rigs, beacon, HUD line, <c>/elves</c>.
/// </summary>
public partial class MainWorld
{
    private const int ElvenGroveSearchRadiusChunks = 400; // search bound for the nearest grove (buffer capacity of the scan)
    private const int FirstElvenSliderId = 600;
    private const int LastElvenSliderId = 629;
    private const int FirstElvenPart2SliderId = 660;
    private const int LastElvenPart2SliderId = 679;
    private const float ElvenSpeechBubbleSeconds = 4.5f;   // time a speech bubble stays (UI bound)
    private const float ElvenSpeechPauseSeconds = 2.0f;    // quiet time between two lines (UI bound)

    private ContinuousParameterBank _elvenParameterBank => _commandLineSliderBank;
    private readonly ConcurrentQueue<(SliderId Id, float Value)> _pendingElvenSliderChanges = new();
    private readonly ElfRenderState[][] _elfRenderBuffers =
    {
        new ElfRenderState[ElvenSettlementEngine.MaxElves],
        new ElfRenderState[ElvenSettlementEngine.MaxElves]
    };

    private ElvenCanopySettlement? _elvenSettlement;
    private ElvenSettlementEngine? _elvenEngine;        // simulation worker only, after setup
    private ElvenCanopyPresenter? _elvenPresenter;
    private Vector3 _elvenHeartTalanPos;
    private volatile int _elfRenderFrontIndex;
    private volatile int _elfRenderCount;
    private volatile float _elvenDaylight01 = 1.0f;
    private volatile bool _elvenGroveAwake;
    private volatile int _elvenGrowthJobsDone;
    private volatile int _elvenGrowthJobsTotal;
    private volatile string _elvenHudStatus = "Elves: no giant redwood grove in range";
    private volatile string _elvenDetailStatus = string.Empty;
    private string _elvenLastSpeech = string.Empty;     // main thread
    private int _elvenLastSpeechElf = -1;               // main thread
    private int _elvenSpeechShown;                      // main thread
    private bool _elvenRemeshPending;                   // simulation worker only
    private int _elvenSeenBirths;                       // simulation worker only
    private int _elvenSeenDeaths;                       // simulation worker only
    private ulong _elvenNextSpeechTick;                 // simulation worker only
    private Vector3 _elvenListenerPos;                  // main thread writes, simulation worker reads
    private readonly ConcurrentQueue<(int Elf, ElvenSpeechTopic Topic)> _pendingElvenSpeech = new(); // Elf = stable elf id
    private readonly record struct PendingElvenCaravanOutcome(bool Accepted, bool Offended, float TradeValue);
    private readonly ConcurrentQueue<PendingElvenCaravanOutcome> _pendingElvenCaravanOutcomes = new();

    /// <summary>Main thread, at world start: finds the nearest grove and plans the settlement in it.</summary>
    private void SetupElvenSettlement()
    {
        ulong startMs = Time.GetTicksMsec();
        _elvenSettlement = ElvenCanopySettlement.CreateForLargestGroveAmongNearest(
            _config.Seed,
            _stratigraphy,
            _elvenParameterBank,
            (int)MathF.Round(_shelterCenterPos.X),
            (int)MathF.Round(_shelterCenterPos.Z),
            ElvenGroveSearchRadiusChunks);
        if (_elvenSettlement == null)
        {
            GD.Print($"[Chimera.Elves] No giant redwood grove within {ElvenGroveSearchRadiusChunks} chunks of the shelter. No Elven settlement.");
            return;
        }

        _elvenEngine = CreateEvolvedElvenEngine(_elvenSettlement, buildLineagesFirst: true);
        var talan = _elvenSettlement.Nodes[_elvenSettlement.HeartTalanNode].Position;
        _elvenHeartTalanPos = new Vector3(talan.X, talan.Y, talan.Z);

        _elvenPresenter = new ElvenCanopyPresenter
        {
            Name = "ElvenCanopyPresenter",
            LegLengthRatio = _elvenParameterBank.GetSliderValue(SliderId.ElvenLegLengthRatio),
            VisibleRangeM = _config.RenderDistanceChunks * Chimera.Core.Voxels.VoxelChunk.SizeX
        };
        AddChild(_elvenPresenter);

        _beaconManager?.RegisterOrUpdateBeacon("elven_grove", "🌲 Elven Grove", _elvenHeartTalanPos, new Color(0.45f, 0.95f, 0.60f));

        var heart = _elvenSettlement.GetTree(_elvenSettlement.HeartTreeIndex);
        float distance = new Vector2(heart.OriginX - _shelterCenterPos.X, heart.OriginZ - _shelterCenterPos.Z).Length();
        _elvenHudStatus = $"Elves: grove of {_elvenSettlement.TreeCount} giant redwoods, {distance:F0} m away (asleep until you go there: /elves go)";
        GD.Print($"[Chimera.Elves] Settlement planned in {Time.GetTicksMsec() - startMs} ms: {_elvenSettlement.TreeCount} trees, heart tree at ({heart.OriginX}, {heart.SurfaceY}, {heart.OriginZ}), " +
                 $"{_elvenSettlement.JobCount} growth jobs, {_elvenEngine.Population} elves, {distance:F0} m from the shelter.");
    }

    /// <summary>Simulation worker, each tick.</summary>
    private void StepElvenSettlement(ulong microTick)
    {
        var settlement = _elvenSettlement;
        var engine = _elvenEngine;
        if (settlement == null || engine == null) return;

        // A slider change makes a new population with the new traits. The grown voxels stay.
        bool slidersChanged = false;
        while (_pendingElvenSliderChanges.TryDequeue(out var change))
        {
            _elvenParameterBank.SetSliderValue(change.Id, change.Value);
            slidersChanged = true;
        }
        if (slidersChanged)
        {
            engine = RebuildEvolvedElvenEngine(settlement);
            _elvenEngine = engine;
            _elvenSeenBirths = 0;
            _elvenSeenDeaths = 0;
        }

        // The elves sleep while the streamer does not hold the grove. A step without the chunks would make the
        // engine write its voxels into chunks that the streamer does not own.
        bool groveLoaded = true;
        for (int t = 0; t < settlement.TreeCount; t++)
        {
            groveLoaded &= settlement.IsTreeLoaded(_voxelWorld, t);
        }
        if (!groveLoaded)
        {
            if (_elvenGroveAwake)
            {
                _elvenGroveAwake = false;
                _elfRenderCount = 0;
                _elvenHudStatus = "Elves: the grove is asleep (too far away: /elves go)";
            }
            return;
        }

        float daylight01 = Chimera.Core.WorldGen.CavernBiomes.CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
        _elvenDaylight01 = daylight01;
        engine.Daylight01 = daylight01;
        engine.StepMicroTick(microTick, _voxelWorld);
        _elvenGroveAwake = engine.IsAwake;

        if (engine.WorldModifiedThisTick) _elvenRemeshPending = true;
        if (_elvenRemeshPending && microTick % ConstructionRemeshIntervalTicks == 0)
        {
            _elvenRemeshPending = false;
            RequestRemesh(RemeshWriter.Elves);
        }

        // Harm to the trees becomes friction with the Elven nation (the same value that trade and war read).
        float grievance = engine.DrainDiplomaticGrievance();
        if (grievance > 0.0f)
        {
            _elvenDiplomaticFriction += grievance;
            _lastMiningFeedback = $"The elves of the grove saw the harm to their trees. Elven friction: {_elvenDiplomaticFriction:F0}";
        }
        DrainElvenCaravanOutcomes(engine);

        ReportElvenBirthsAndDeaths(engine);
        ChooseElvenSpeech(engine, microTick);

        int back = _elfRenderFrontIndex ^ 1;
        _elfRenderCount = engine.ProjectRenderStates(_elfRenderBuffers[back]);
        _elfRenderFrontIndex = back;
        if (_autoCaptureElvenCanopyProof) TrackElvenStairUseForProof(engine);

        if (microTick % HudStatusIntervalTicks == 0)
        {
            var t = engine.GetTelemetry();
            _elvenGrowthJobsDone = t.GrowthJobsDone;
            _elvenGrowthJobsTotal = t.GrowthJobsTotal;
            _elvenHudStatus = $"Elves: {t.Population} in the grove (room for {t.HousingCapacity}, {t.Births} born, {t.Deaths} died) | mood {t.MeanMood01 * 100f:F0}% | grown {t.GrowthJobsDone}/{t.GrowthJobsTotal} works, {t.BridgesComplete}/{t.BridgesTotal} bridges | tree health {t.MeanTreeHealth01 * 100f:F0}%{(settlement.StairJob < 0 ? " | no stair: every side of the heart tree meets a deck" : "")}";
            _elvenDetailStatus = $"{t.Resting} rest, {t.Foraging} forage, {t.SongShaping} sing the wood, {t.Tending} tend, {t.Watching} watch, {t.Mourning} mourn | {engine.GroundTrips} trips down the stair to forage | grief {t.Grief01 * 100f:F0}% | {t.VoxelsGrown} voxels grown | missing {t.KnownMissingVoxels}";
        }
    }

    private void DrainElvenCaravanOutcomes(ElvenSettlementEngine engine)
    {
        while (_pendingElvenCaravanOutcomes.TryDequeue(out var outcome))
        {
            engine.ApplyCaravanDiplomacyExchange(outcome.Accepted, outcome.Offended, outcome.TradeValue);
        }
        engine.DrainDiplomaticGrievance(); // keep friction synchronized without double-counting caravan spikes
    }

    /// <summary>Simulation worker: tells the player about each birth and death in the grove.</summary>
    private void ReportElvenBirthsAndDeaths(ElvenSettlementEngine engine)
    {
        if (engine.Births == _elvenSeenBirths && engine.Deaths == _elvenSeenDeaths) return;
        string what = engine.LastLifeEvent switch
        {
            ElvenLifeEvent.Birth => "A child is born in the Elven grove.",
            ElvenLifeEvent.DeathOfAge => "An elf of the grove died of old age.",
            _ => "An elf of the grove died of hunger or exhaustion."
        };
        _elvenSeenBirths = engine.Births;
        _elvenSeenDeaths = engine.Deaths;
        _commandChat?.AddLogMessage($"[color=#69f0ae]🌲 {what} Population: {engine.Population}.[/color]");
        GD.Print($"[Chimera.Elves] {what} Population {engine.Population}, {engine.Births} born, {engine.Deaths} died ({engine.DeathsOfAge} of age, {engine.DeathsOfNeglect} of neglect).");
    }

    /// <summary>
    /// Simulation worker: when the Hero is near, the nearest elf says one line about its real state (Core
    /// <see cref="ElvenSpeech"/>). A birth or death is news for one need cycle.
    /// </summary>
    private void ChooseElvenSpeech(ElvenSettlementEngine engine, ulong microTick)
    {
        if (microTick < _elvenNextSpeechTick) return;
        Vector3 listener = _elvenListenerPos;
        float range = _elvenParameterBank.GetSliderValue(SliderId.ElvenSpeechRange);
        int elf = ElvenSpeech.FindNearestElf(engine, new System.Numerics.Vector3(listener.X, listener.Y, listener.Z), range);
        if (elf < 0) return;

        ulong newsTicks = (ulong)(_elvenParameterBank.GetSliderValue(SliderId.ElvenNeedCycleSeconds) * Chimera.Core.Common.SimulationConstants.MicroTicksPerSecond);
        _pendingElvenSpeech.Enqueue((engine.GetElfId(elf), ElvenSpeech.ChooseTopic(engine, elf, microTick, newsTicks)));
        _elvenNextSpeechTick = microTick + (ulong)((ElvenSpeechBubbleSeconds + ElvenSpeechPauseSeconds) * Chimera.Core.Common.SimulationConstants.MicroTicksPerSecond);
    }

    /// <summary>Simulation worker: the Hero broke a voxel. The elves look at that place at once.</summary>
    private void NotifyElvesOfBrokenVoxel(int x, int y, int z)
    {
        if (_elvenGroveAwake) _elvenEngine?.ReportDisturbance(_voxelWorld, x, y, z);
    }

    /// <summary>Main thread, each frame.</summary>
    private void UpdateElvenPresentation(Vector3 sunDirection, Vector3 cameraPosition)
    {
        _elvenPresenter?.UpdateFromStates(_elfRenderBuffers[_elfRenderFrontIndex], _elfRenderCount, cameraPosition);

        // The listener is the Hero, not the camera: in the Commander view the camera is far above the grove.
        _elvenListenerPos = _cameraController?.HeroPosition ?? cameraPosition;
        while (_pendingElvenSpeech.TryDequeue(out var speech))
        {
            string line = ElvenSpeech.GetLine(speech.Topic);
            string tone = speech.Topic switch
            {
                ElvenSpeechTopic.ChildBorn => "Friendly",
                ElvenSpeechTopic.ElderDied or ElvenSpeechTopic.KinStarved or ElvenSpeechTopic.Mourns => "Neutral",
                ElvenSpeechTopic.Hungry or ElvenSpeechTopic.Tired or ElvenSpeechTopic.LongsForSong => "Teaching",
                _ => "Lore"
            };
            if (_elvenPresenter?.ShowSpeech(speech.Elf, $"💬 \"{line}\"", tone, ElvenSpeechBubbleSeconds) == true)
            {
                _elvenLastSpeech = $"Elf {speech.Elf}: \"{line}\" ({speech.Topic})";
                _elvenLastSpeechElf = speech.Elf;
                _elvenSpeechShown++;
                GD.Print($"[Chimera.Elves] {_elvenLastSpeech}");
            }
        }
    }

    /// <summary>Command Chat: <c>/elves</c>, <c>/elves go</c>, <c>/elves sliders</c>, <c>/elves set &lt;slider&gt; &lt;value&gt;</c>.</summary>
    private void HandleElvesCommand(string[] parts)
    {
        if (_elvenSettlement == null)
        {
            _commandChat?.AddLogMessage("[color=#ef5350]This world has no giant redwood grove in range. No elves live here.[/color]");
            return;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "go":
                TeleportHero(_elvenHeartTalanPos + new Vector3(0.0f, CameraController.PlayerEyeHeight, 0.0f));
                _commandChat?.AddLogMessage("[color=#69f0ae]🌲 You stand on the heart talan of the Elven grove. The elves wake when the trees load.[/color]");
                break;

            case "sliders":
                foreach (SliderId id in Enum.GetValues<SliderId>())
                {
                    if (!IsElvenSliderId(id)) continue;
                    if (!ContinuousParameterBank.TryGetDefinition(id, out var def)) continue;
                    _commandChat?.AddLogMessage($"{def.Name} = {_elvenParameterBank.GetSliderValue(id):G4} {def.Unit} ({def.MinValue:G4} to {def.MaxValue:G4})");
                }
                break;

            case "set" when parts.Length >= 4:
                if (!Enum.TryParse(parts[2], ignoreCase: true, out SliderId sliderId)
                    || !IsElvenSliderId(sliderId)
                    || !ContinuousParameterBank.TryGetDefinition(sliderId, out var definition))
                {
                    _commandChat?.AddLogMessage($"[color=#ef5350]Unknown Elven slider '{parts[2]}'. Use /elves sliders.[/color]");
                    break;
                }
                if (!float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float value))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]The value must be a number. Example: /elves set ElvenStature 2.1[/color]");
                    break;
                }
                value = definition.Clamp(value);
                _pendingElvenSliderChanges.Enqueue((sliderId, value));
                if (sliderId == SliderId.ElvenLegLengthRatio && _elvenPresenter != null) _elvenPresenter.LegLengthRatio = value;
                _commandChat?.AddLogMessage($"[color=#69f0ae]{definition.Name} = {value:G4} {definition.Unit}. A new population with this trait takes the grove. Voxels that are grown stay.[/color]");
                break;

            default:
                _commandChat?.AddLogMessage($"[color=#69f0ae]🌲 {_elvenHudStatus}[/color]");
                if (_elvenGroveAwake) _commandChat?.AddLogMessage(_elvenDetailStatus);
                _commandChat?.AddLogMessage("Commands: /elves go | /elves sliders | /elves set <slider> <value>");
                break;
        }
    }

    private static readonly string[] ElvenCompassArrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };

    /// <summary>
    /// Main thread: the compass part for the grove, " | 🌲 Elven grove: 2610 m ↗". The arrow shows the side of the
    /// grove relative to the view direction (up = ahead). Empty when the world has no grove.
    /// </summary>
    private string ElvenGroveCompassText(Vector3 heroPos)
    {
        if (_elvenSettlement == null || _cameraController?.Camera == null) return string.Empty;
        Vector3 to = _elvenHeartTalanPos - heroPos;
        to.Y = 0.0f;
        Vector3 forward = -_cameraController.Camera.GlobalTransform.Basis.Z;
        forward.Y = 0.0f;
        if (to.LengthSquared() < 1.0f || forward.LengthSquared() < 1e-6f) return $" | 🌲 Elven grove: {to.Length():F0}m";

        // Clockwise angle from the view direction to the grove, in eighths of a turn.
        float angle = MathF.Atan2((forward.X * to.Z) - (forward.Z * to.X), forward.Dot(to));
        int sector = ((int)MathF.Round(angle / (MathF.PI / 4.0f)) + ElvenCompassArrows.Length) % ElvenCompassArrows.Length;
        return $" | 🌲 Elven grove: {to.Length():F0}m {ElvenCompassArrows[sector]}";
    }

    private static bool IsElvenSliderId(SliderId id) =>
        ((int)id >= FirstElvenSliderId && (int)id <= LastElvenSliderId) ||
        ((int)id >= FirstElvenPart2SliderId && (int)id <= LastElvenPart2SliderId);
}
