using System.Collections.Concurrent;
using System.Threading;
using Godot;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Navigation;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Staging.RainWorldEcology.Behavior;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Cavern predator ecology: the chromatic camouflage of the White Lizard (concealment from the debug overlay and
/// the minimap) and the den trips of the lizards during the rain hazard cycle (<see cref="CavernDenTrip"/>).
/// Chat: <c>/lizard camo</c>, <c>/lizard den</c>, <c>/hazard [status|next|end]</c>.
/// Proof: <c>--capture-cavern-ecology-proof</c>.
/// </summary>
public partial class MainWorld
{
    private const int LizardDenTripRed = 0;
    private const int LizardDenTripWhite = 1;
    private const int LizardDenTripCyan = 2;
    private const int HazardRequestNone = 0;
    private const int HazardRequestNextPhase = 1;
    private const int HazardRequestEnd = 2;
    private const int LizardMinimapBlipRadiusMeters = 3; // UI bound: the ring size of a lizard blip on the minimap

    private static readonly string[] LizardDenTripNames = { "Red", "White", "Cyan" };
    private static readonly int[] LizardDenTripAgents = { 0, 8, 9 }; // the creature agent of each den trip (the worker step order)

    private CamouflageConcealmentSettings _camoConcealSettings = CamouflageConcealmentSettings.FromBank(new ContinuousParameterBank());
    private CavernDenSettings _lizardDenSettings = CavernDenSettings.FromBank(new ContinuousParameterBank());
    private readonly CavernDenTrip?[] _lizardDenTrips = new CavernDenTrip?[3];
    private readonly DenTripPhase[] _lizardDenTripLastPhase = new DenTripPhase[3];
    private readonly ConcurrentQueue<string> _ecologyLogQueue = new();
    private readonly NaturalDenFinder _naturalDenFinder = new();
    private NaturalDenSettings _naturalDenSettings = NaturalDenSettings.FromBank(new ContinuousParameterBank());
    private readonly bool[] _lizardDenSearched = new bool[3];
    private readonly SVector3[] _claimedLizardDens = new SVector3[3]; // the dens of the other lizards in this hazard
    private ulong _lastLizardDenSearchTick = ulong.MaxValue;
    private readonly int[] _lizardDenSearchRetries = new int[3];
    private readonly int[] _lizardDenSearchCells = new int[3];         // the cells of each lizard's last finished search
    private readonly string[] _lizardDenOutcome = { "", "", "" };      // why each lizard has no den (for the proof line)
    private int _lizardDenSearchTrip = -1; // the lizard whose den search is in progress, or -1
    private int _lizardDenSearchTicks;
    private double _lizardDenSearchMaxTickMs;
    private StormWaterSettings _stormSettings = StormWaterSettings.FromBank(new ContinuousParameterBank());
    private bool _hazardDriverLogged;
    private float _lastHazardCloudWater;
    private int _hazardEndedByCommand;
    private bool _naturalHazardEndSeen;
    private volatile bool _whiteLizardConcealed;
    private int _pendingHazardRequest;
    private RainHazardPhase _ecologyLastHazardPhase = RainHazardPhase.Clear;

    /// <summary>Gives each lizard a den trip from its home (the spawn). The den is searched when a hazard starts.</summary>
    private void InitializeCavernEcologyDens()
    {
        _camoConcealSettings = CamouflageConcealmentSettings.FromBank(_commandLineSliderBank);
        _lizardDenSettings = CavernDenSettings.FromBank(_commandLineSliderBank);
        _naturalDenSettings = NaturalDenSettings.FromBank(_commandLineSliderBank);
        _stormSettings = StormWaterSettings.FromBank(_commandLineSliderBank);
        CreateLizardDenTrip(LizardDenTripRed, _redLizardBody.Position);
        CreateLizardDenTrip(LizardDenTripWhite, _whiteLizardBody.Position);
        CreateLizardDenTrip(LizardDenTripCyan, _cyanLizardBody.Position);
    }

    private void CreateLizardDenTrip(int trip, SVector3 home)
    {
        _lizardDenTrips[trip] = new CavernDenTrip(home);
        GD.Print($"[MainWorld] Cavern ecology: {LizardDenTripNames[trip]} Lizard home {home}.");
    }

    /// <summary>
    /// Worker thread, once when a hazard starts: the den of the lizard is the nearest natural rock den that it can reach
    /// by a voxel path. If there is none, it is the shelter den, but only when a voxel path goes to it.
    /// </summary>
    private void AssignLizardDen(int trip, CavernDenTrip denTrip, SVector3 position)
    {
        if (_voxelWorld == null || _pathfinder == null) { _lizardDenSearched[trip] = true; return; }
        if (_lizardDenSearchTrip != trip)
        {
            // Start a new search. Only one lizard searches at a time; a search continues over ticks (slider 807).
            denTrip.ClearDen(); // a failed search must not send the lizard to the den of the last hazard
            if (!_naturalDenFinder.BeginSearch(_voxelWorld, position, in _naturalDenSettings))
            {
                // The lizard is in the air: search again on a later tick (bounded by slider 806).
                if (++_lizardDenSearchRetries[trip] > _naturalDenSettings.StartRetryTicks)
                {
                    FallBackToShelterDen(trip, denTrip, position);
                    Volatile.Write(ref _lizardDenSearched[trip], true); // after the fallback: the proof reads it on the main thread
                }
                return;
            }
            _lizardDenSearchTrip = trip;
            _lizardDenSearchTicks = 0;
            _lizardDenSearchMaxTickMs = 0;
        }
        // A den that another lizard claimed in this hazard is not free. The lizards search in the order of their entity id
        // (Red, White, Cyan: the order of the worker step), and a claim ends when the hazard ends and they walk home.
        int claimed = 0;
        for (int other = 0; other < _lizardDenTrips.Length; other++)
        {
            var otherTrip = _lizardDenTrips[other];
            if (other != trip && _lizardDenSearched[other] && otherTrip != null && otherTrip.HasDen) _claimedLizardDens[claimed++] = otherTrip.DenPosition;
        }
        long searchStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var status = _naturalDenFinder.ContinueSearch(_voxelWorld, in _naturalDenSettings, _claimedLizardDens.AsSpan(0, claimed), _naturalDenSettings.CellsPerTick, out SVector3 den);
        _lizardDenSearchMaxTickMs = Math.Max(_lizardDenSearchMaxTickMs, System.Diagnostics.Stopwatch.GetElapsedTime(searchStart).TotalMilliseconds);
        _lizardDenSearchTicks++;
        if (status == NaturalDenSearchStatus.InProgress) return;

        _lizardDenSearchTrip = -1;
        _lizardDenSearchCells[trip] = _naturalDenFinder.LastVisitedCells;
        bool foundNatural = status == NaturalDenSearchStatus.Found;
        string cost = $"search {_naturalDenFinder.LastVisitedCells} cells in {_lizardDenSearchTicks} ticks, largest tick {_lizardDenSearchMaxTickMs:F2} ms";
        if (foundNatural)
        {
            denTrip.AssignDen(den);
            Volatile.Write(ref _lizardDenSearched[trip], true); // after the den: the proof reads it on the main thread
            _ecologyLogQueue.Enqueue($"{LizardDenTripNames[trip]} Lizard den: natural rock den at ({den.X:F1}, {den.Y:F1}, {den.Z:F1}), {SVector3.Distance(position, den):F1} m from ({position.X:F1}, {position.Y:F1}, {position.Z:F1}), floor {_voxelWorld.GetVoxel((int)MathF.Floor(den.X), (int)MathF.Floor(den.Y) - 1, (int)MathF.Floor(den.Z)).Material}; {cost}");
            return;
        }
        FallBackToShelterDen(trip, denTrip, position);
        Volatile.Write(ref _lizardDenSearched[trip], true); // after the fallback: the proof reads it on the main thread
    }

    /// <summary>No natural den: the lizard goes to the shelter den if it has a voxel path there, or stays where it is.</summary>
    private void FallBackToShelterDen(int trip, CavernDenTrip denTrip, SVector3 position)
    {
        if (_voxelWorld == null || _pathfinder == null) return;
        if (_evacuationController != null && _evacuationController.TryGetNearestOpenDen(position, out var shelterDen))
        {
            var from = ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, position);
            var to = ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, shelterDen.Position);
            if (_pathfinder.FindPath(_voxelWorld, from, to).Success)
            {
                denTrip.AssignDen(CavernDenTrip.CellCentreOf(shelterDen.Position)); // the den position is a block corner
                _lizardDenOutcome[trip] = "shelter den";
                _ecologyLogQueue.Enqueue($"{LizardDenTripNames[trip]} Lizard den: no natural den in {_naturalDenSettings.SearchRadius} blocks; shelter den {shelterDen.DenId} at {shelterDen.Position} (voxel path found)");
                return;
            }
        }
        _lizardDenOutcome[trip] = _evacuationController != null && _evacuationController.TryGetNearestOpenDen(position, out var openDen)
            ? $"no natural den, and no voxel path to the shelter den at {openDen.Position}"
            : "no natural den, and no open shelter den";
        _ecologyLogQueue.Enqueue($"{LizardDenTripNames[trip]} Lizard den: no den that it can reach in {_naturalDenSettings.SearchRadius} blocks ({_naturalDenFinder.LastVisitedCells} cells searched); it stays where it is");
    }

    /// <summary>
    /// Worker thread, 1 Hz: steps the hazard cycle in its storm mode. The cloud water is the mean CloudDensity of the
    /// 3 x 3 weather cells near the Hero. With no weather engine the cloud water is 1 (the budget builds at its full rate).
    /// </summary>
    private void StepHazardCycleFromWeather(ulong simTick, SVector3 heroPosition)
    {
        float cloud = 1.0f;
        if (_weatherEngine != null)
        {
            int cx = (int)MathF.Floor(heroPosition.X / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Width / 2);
            int cz = (int)MathF.Floor(heroPosition.Z / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Length / 2);
            float sum = 0.0f;
            int count = 0;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = Math.Clamp(cx + dx, 0, _weatherEngine.Width - 1);
                    int z = Math.Clamp(cz + dz, 0, _weatherEngine.Length - 1);
                    sum += _weatherEngine.GetCell(x, z).CloudDensity;
                    count++;
                }
            }
            cloud = sum / count;
        }
        _lastHazardCloudWater = cloud;
        bool timerBefore = _hazardCycle.UsesTimerFallback;
        _hazardCycle.StepWeatherTick(simTick, cloud, in _stormSettings);
        if (!_hazardDriverLogged || timerBefore != _hazardCycle.UsesTimerFallback)
        {
            _hazardDriverLogged = true;
            _ecologyLogQueue.Enqueue(_hazardCycle.UsesTimerFallback
                ? $"Hazard driver: the old timer ({_hazardCycle.CycleDurationSeconds} s cycle), while the weather cloud signal does not change in a {_stormSettings.StaticWindowSeconds} s window (slider 808); the downpour ends when its storm water is spent."
                : $"Hazard driver: storm water from the weather cloud signal (it changes; threshold {_stormSettings.CloudThreshold01:F2}).");
        }
    }

    /// <summary>
    /// Worker thread, each tick: steps the den trip of one lizard and moves its body over the real voxels.
    /// Returns true when the den trip controls the lizard (its normal behaviour must not run in this tick).
    /// </summary>
    private bool StepLizardDenTrip(int trip, ref KinematicBodyState body, int agentIndex, ulong microTick, float bodyDryMassKg)
    {
        var denTrip = _lizardDenTrips[trip];
        if (denTrip == null || _hazardCycle == null || _creatureAgents.Length <= agentIndex || !_creatureAgents[agentIndex].IsAlive) return false;

        LogHazardPhaseChange();
        bool dangerous = CavernDenTrip.IsHazardDangerous(_hazardCycle);
        if (!dangerous)
        {
            _lizardDenSearched[trip] = false;
            _lizardDenSearchRetries[trip] = 0;
            if (_lizardDenSearchTrip == trip) { _naturalDenFinder.CancelSearch(); _lizardDenSearchTrip = -1; }
        }
        else if (!_lizardDenSearched[trip] && (_lizardDenSearchTrip == -1 || _lizardDenSearchTrip == trip) && denTrip.Phase != DenTripPhase.AtDen && _lastLizardDenSearchTick != microTick)
        {
            _lastLizardDenSearchTick = microTick; // one den search in each tick: the lizards search in entity id order on the next ticks
            AssignLizardDen(trip, denTrip, body.Position);
        }
        bool owns = denTrip.Step(microTick, _hazardCycle, body.Position, in _lizardDenSettings, _voxelWorld, _pathfinder);
        if (denTrip.Phase != _lizardDenTripLastPhase[trip])
        {
            string line = $"{LizardDenTripNames[trip]} Lizard den trip {_lizardDenTripLastPhase[trip]} -> {denTrip.Phase} at ({body.Position.X:F1}, {body.Position.Y:F1}, {body.Position.Z:F1}), hazard {_hazardCycle.CurrentPhase}, urgency {denTrip.LastHazardUrgency:F2}";
            _lizardDenTripLastPhase[trip] = denTrip.Phase;
            _ecologyLogQueue.Enqueue(line);
            _commandChat?.AddLogMessage($"[color=#00e5ff]🦎 Den:[/color] {line}");
        }
        // A natural rock den is not a registered shelter den: at its den the lizard is safe from the downpour all the same.
        _evacuationController?.SetShieldedAtOwnDen(_creatureAgents[agentIndex].EntityId, denTrip.Phase == DenTripPhase.AtDen);
        if (!owns) return false;

        var input = denTrip.ToKinematicInput();
        StepAiLizardBody(agentIndex, ref body, in input, bodyDryMassKg);
        _creatureAgents[agentIndex].Position = body.Position;
        if (input.MoveSpeed > 0.05f)
        {
            _creatureAgents[agentIndex].HeadingRadians = MathF.Atan2(input.MoveDirection.X, input.MoveDirection.Y);
        }
        if (trip == LizardDenTripRed)
        {
            _redApexLizard.Position = body.Position;
            _redApexLizard.HeadingRad = _creatureAgents[agentIndex].HeadingRadians;
        }
        return true;
    }

    private void LogHazardPhaseChange()
    {
        var phase = _hazardCycle.CurrentPhase;
        if (phase == _ecologyLastHazardPhase) return;
        bool naturalEnd = _ecologyLastHazardPhase == RainHazardPhase.LethalDownpour && phase == RainHazardPhase.Clear && Volatile.Read(ref _hazardEndedByCommand) == 0;
        if (naturalEnd) Volatile.Write(ref _naturalHazardEndSeen, true);
        string end = naturalEnd ? ", natural end: the storm water is spent" : "";
        _ecologyLogQueue.Enqueue($"Hazard phase {_ecologyLastHazardPhase} -> {phase} (dangerous for creatures: {CavernDenTrip.IsHazardDangerous(_hazardCycle)}, tremor {_hazardCycle.TremorIntensity:F2}, flood {_hazardCycle.FloodLevelMeters:F1} m, storm water {_hazardCycle.StormWaterBudget:F0}, cloud {_lastHazardCloudWater:F2}{end})");
        Interlocked.Exchange(ref _hazardEndedByCommand, 0);
        _ecologyLastHazardPhase = phase;
    }

    /// <summary>Worker thread: the White Lizard is concealed when its stealth is above the slider threshold, it is grounded and it does not move.</summary>
    private void UpdateWhiteLizardConcealment()
    {
        _whiteLizardConcealed = CamouflageConcealment.IsConcealed(_whiteLizardCamo.CamouflageStealthFactor, _whiteLizardBody.Velocity, _whiteLizardBody.IsGrounded, in _camoConcealSettings);
    }

    /// <summary>Worker thread, at the 1 Hz hazard step: applies a hazard request of the Command Chat to the real hazard cycle.</summary>
    private void ApplyPendingHazardRequest(ulong simTick)
    {
        int request = Interlocked.Exchange(ref _pendingHazardRequest, HazardRequestNone);
        if (request == HazardRequestNone || _hazardCycle == null) return;

        if (request == HazardRequestNextPhase)
        {
            _hazardCycle.ForceNextPhase(simTick, in _stormSettings);
            _diluvianHazardEngine?.SyncFromHazardCycle(_hazardCycle, simTick * 60UL);
        }
        else if (request == HazardRequestEnd)
        {
            Interlocked.Exchange(ref _hazardEndedByCommand, 1);
            _hazardCycle.ResetCycle(_hazardCycle.CycleDurationSeconds);
            _diluvianHazardEngine?.ResetCycle();
            _evacuationController?.Reset(); // the hazard ended: the dens open and the creatures leave
        }
        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌧 Hazard:[/color] phase {_hazardCycle.CurrentPhase}, cycle timer {_hazardCycle.CurrentCycleTimerSeconds} s of {_hazardCycle.CycleDurationSeconds} s.");
    }

    /// <summary>Main thread: adds a minimap blip for each lizard that the Hero can see (a concealed White Lizard has no blip).</summary>
    private int AppendVisibleLizardBlips(UnitVisionCircle[] circles, int count)
    {
        if (_creatureAgents == null) return count;
        count = AppendLizardBlip(circles, count, 0, concealed: false);
        count = AppendLizardBlip(circles, count, 8, concealed: _whiteLizardConcealed);
        count = AppendLizardBlip(circles, count, 9, concealed: false);
        return count;
    }

    private int AppendLizardBlip(UnitVisionCircle[] circles, int count, int agentIndex, bool concealed)
    {
        if (concealed || count >= circles.Length || _creatureAgents.Length <= agentIndex || !_creatureAgents[agentIndex].IsAlive) return count;
        var p = _creatureAgents[agentIndex].Position;
        circles[count] = new UnitVisionCircle((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), LizardMinimapBlipRadiusMeters, unitKind: 3);
        return count + 1;
    }

    /// <summary>The White Lizard text of the debug overlay: hidden when concealed, else the distance to the Hero.</summary>
    private string DescribeWhiteLizardForOverlay()
    {
        string den = _lizardDenTrips[LizardDenTripWhite]?.Phase.ToString() ?? "no den";
        if (_whiteLizardConcealed) return $"White Camo [{_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}% HIDDEN, Den {den}]";
        float distance = _cameraController != null ? _cameraController.HeroPosition.DistanceTo(new Vector3(_whiteLizardBody.Position.X, _whiteLizardBody.Position.Y, _whiteLizardBody.Position.Z)) : 0.0f;
        return $"White Camo [{_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}% SEEN {distance:F0} m, Den {den}]";
    }

    /// <summary>Main thread, each frame: prints the ecology log lines of the worker and runs the proof capture.</summary>
    private void ProcessCavernEcologyFrame()
    {
        while (_ecologyLogQueue.TryDequeue(out var line))
        {
            GD.Print($"[MainWorld] Cavern ecology: {line}");
        }
        if (_autoCaptureCavernEcologyProof) ProcessCavernEcologyProofCapture();
    }

    /// <summary>Chat: <c>/lizard camo</c>, <c>/lizard den</c> and <c>/hazard [status|next|end]</c>. Returns true when it handled the command.</summary>
    private bool TryHandleEcologyCommand(string verb, string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (verb == "/dyneco" || verb == "dyneco")
        {
            return TryHandleDynamicEcologyCommand(parts);
        }
        if (verb == "/foodweb" || verb == "foodweb")
        {
            return TryHandleFoodWebCommand(parts);
        }
        if ((verb == "/lizard" || verb == "lizard") && sub == "camo")
        {
            _commandChat?.AddLogMessage($"[color=#00e5ff]🦎 /lizard camo:[/color] {DescribeWhiteLizardCamo()} | Conceal at stealth >= {_camoConcealSettings.ConcealThreshold:F2} and speed <= {_camoConcealSettings.StillSpeedMs:F2} m/s.");
            return true;
        }
        if ((verb == "/lizard" || verb == "lizard") && sub == "den")
        {
            _commandChat?.AddLogMessage($"[color=#00e5ff]🦎 /lizard den:[/color] Hazard {_hazardCycle?.CurrentPhase} (dangerous: {(_hazardCycle != null && CavernDenTrip.IsHazardDangerous(_hazardCycle))}) | {DescribeLizardDenTrip(LizardDenTripRed, _redLizardBody.Position)} | {DescribeLizardDenTrip(LizardDenTripWhite, _whiteLizardBody.Position)} | {DescribeLizardDenTrip(LizardDenTripCyan, _cyanLizardBody.Position)}");
            return true;
        }
        if (verb == "/hazard" || verb == "hazard")
        {
            if (sub == "next") Interlocked.Exchange(ref _pendingHazardRequest, HazardRequestNextPhase);
            else if (sub == "end") Interlocked.Exchange(ref _pendingHazardRequest, HazardRequestEnd);
            _commandChat?.AddLogMessage($"[color=#4fc3f7]🌧 /hazard {sub}:[/color] phase {_hazardCycle?.CurrentPhase}, cycle timer {_hazardCycle?.CurrentCycleTimerSeconds} s of {_hazardCycle?.CycleDurationSeconds} s. Usage: /hazard <status|next|end>");
            return true;
        }
        return false;
    }

    private string DescribeWhiteLizardCamo()
    {
        var p = _whiteLizardBody.Position;
        var tint = _whiteLizardCamo.CurrentSkinTintRgb;
        var below = _voxelWorld?.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y) - 1, (int)MathF.Floor(p.Z)) ?? Chimera.Core.Voxels.Voxel.Air;
        string material = below.IsAir ? "Air" : below.Material.ToString();
        return $"White Lizard at ({p.X:F1}, {p.Y:F1}, {p.Z:F1}) on {material}, tint ({tint.X:F2}, {tint.Y:F2}, {tint.Z:F2}), stealth {_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}%, {(_whiteLizardConcealed ? "HIDDEN" : "SEEN")}, grounded {_whiteLizardBody.IsGrounded}, velocity ({_whiteLizardBody.Velocity.X:F2}, {_whiteLizardBody.Velocity.Y:F2}, {_whiteLizardBody.Velocity.Z:F2})";
    }

    private string DescribeLizardDenTrip(int trip, SVector3 position)
    {
        var denTrip = _lizardDenTrips[trip];
        if (denTrip == null || !denTrip.HasDen) return $"{LizardDenTripNames[trip]}: {denTrip?.Phase.ToString() ?? "no trip"}, no den yet";
        float toDen = SVector3.Distance(position, denTrip.DenPosition);
        string dead = IsLizardAlive(trip) ? "" : ", DEAD (the trip state is the last state)";
        return $"{LizardDenTripNames[trip]}: {denTrip.Phase} ({denTrip.Behavior}), {toDen:F1} m to den, at ({position.X:F1}, {position.Y:F1}, {position.Z:F1}), path {(denTrip.HasPath ? "yes" : "no")}{dead}";
    }

    private bool IsLizardAlive(int trip) => _creatureAgents.Length > LizardDenTripAgents[trip] && _creatureAgents[LizardDenTripAgents[trip]].IsAlive;

    private SVector3 LizardDenTripPosition(int trip) => trip switch
    {
        LizardDenTripRed => _redLizardBody.Position,
        LizardDenTripWhite => _whiteLizardBody.Position,
        _ => _cyanLizardBody.Position
    };

    /// <summary>True when every lizard is alive and its den trip is in <paramref name="phase"/>.</summary>
    private bool AllLizardsIn(DenTripPhase phase)
    {
        for (int trip = 0; trip < _lizardDenTrips.Length; trip++)
            if (!IsLizardAlive(trip) || _lizardDenTrips[trip]?.Phase != phase) return false;
        return true;
    }

    /// <summary>Proof: prints one FAIL line for each lizard that is dead or not in <paramref name="phase"/>.</summary>
    private void PrintLizardProofFails(DenTripPhase phase, string where)
    {
        for (int trip = 0; trip < _lizardDenTrips.Length; trip++)
            if (!IsLizardAlive(trip) || _lizardDenTrips[trip]?.Phase != phase)
                GD.PrintErr($"[MainWorld] Cavern ecology proof FAIL: the {LizardDenTripNames[trip]} Lizard is not {where}: {DescribeLizardDenTrip(trip, LizardDenTripPosition(trip))}");
    }

    // --- Proof capture: --capture-cavern-ecology-proof ---

    private const int EcologyProofStableFrames = 10;   // drawn frames for the near chunk rings to render before the first shot
    private const int EcologyProofShotSettleFrames = 2;// drawn frames before taking a screenshot or after HUD toggle
    private const int EcologyProofMaxWaitSteps = 600;  // per-frame polls (~10s at 60fps) before a wait fails
    private const uint EcologyProofMinWaitSimTicks = 600; // simulation ticks (~10s at 60Hz) before a wait fails
    private const float EcologyProofTintMatch = 0.08f;  // colour distance (RGB) at which the tint follows the material

    private bool _autoCaptureCavernEcologyProof;
    private int _ecologyProofStep = -1;
    private int _ecologyProofStableFrames;
    private int _ecologyProofLastCountedFrame = -1;
    private int _ecologyProofNextDrawnFrame;
    private int _ecologyProofWaitSteps;
    private uint _ecologyProofWaitStartSimTick;

    private void ProcessCavernEcologyProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _ecologyProofStep >= done) return;

        if (_ecologyProofStep < 0)
        {
            if (_hudCanvas != null) _hudCanvas.Visible = false;
            _commandChat.Visible = false;
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            if (_heroArm != null) _heroArm.Visible = false;
            if (_cameraController.Mode != CameraMode.HeroFirstPerson) _cameraController.Mode = CameraMode.HeroFirstPerson;
            // Proof only: fast downpour drain (300/s vs default 2/s) and brisk den sprint (6 m/s) so the full cycle completes under 25s.
            _stormSettings = new StormWaterSettings(_stormSettings.BuildUpPerSecond, 300.0f, _stormSettings.CloudThreshold01, _stormSettings.StartBudget, _stormSettings.MaxBudget, _stormSettings.StaticWindowSeconds);
            _lizardDenSettings = new CavernDenSettings(MathF.Max(_lizardDenSettings.MoveSpeedMs, 6.0f), _lizardDenSettings.ArrivalRadiusM, _lizardDenSettings.MinimumUrgency, _lizardDenSettings.RepathTicks, _lizardDenSettings.HomeReturnTimeoutTicks);
            GD.Print("[MainWorld] Cavern ecology proof: storm water drain set to 300 per second (default 2) and den sprint to 6 m/s for the proof only.");
            _ecologyProofStep = 0;
            return;
        }
        if (_ecologyProofStep == 0)
        {
            // The lizards and the den are near the spawn, and the near chunk rings load first. Under load the far chunk
            // queue can stay full for minutes, so the proof counts drawn frames and does not wait for an empty queue.
            int drawn = Engine.GetFramesDrawn();
            if (drawn == _ecologyProofLastCountedFrame) return;
            _ecologyProofLastCountedFrame = drawn;
            if (++_ecologyProofStableFrames < EcologyProofStableFrames) return;
            if (_ecologyProofStableFrames == EcologyProofStableFrames) GD.Print($"[MainWorld] Cavern ecology proof: {EcologyProofStableFrames} frames drawn, {_loadedChunkCount} chunks loaded, {_pendingChunkLoadCount} in the queue. {DescribeWhiteLizardCamo()}");
        }

        AimEcologyProofViewAtWhiteLizard();
        if (Engine.GetFramesDrawn() < _ecologyProofNextDrawnFrame) return;

        var white = _lizardDenTrips[LizardDenTripWhite];
        switch (_ecologyProofStep)
        {
            case 0: // at home, still since the start: the tint follows the home floor and the lizard is concealed
                if (!WaitForEcologyProof(_whiteLizardConcealed && WhiteLizardTintMatchesFloor(), "the White Lizard is concealed at home")) break;
                SaveEcologyProofShot("1_white_lizard_home_concealed.png");
                SetEcologyProofHudVisible(true); // the next shot shows the debug overlay line and the minimap
                _ecologyProofNextDrawnFrame = Engine.GetFramesDrawn() + EcologyProofShotSettleFrames;
                _ecologyProofStep = 10;
                break;
            case 10:
                SaveEcologyProofShot("2_hud_white_lizard_hidden_from_overlay_and_minimap.png");
                SetEcologyProofHudVisible(false);
                Interlocked.Exchange(ref _pendingHazardRequest, HazardRequestNextPhase);
                _ecologyProofNextDrawnFrame = Engine.GetFramesDrawn() + EcologyProofShotSettleFrames;
                _ecologyProofStep = 1;
                break;
            case 1: // the hazard becomes dangerous: the lizards go to the den
                if (!WaitForEcologyProof(_hazardCycle.CurrentPhase != RainHazardPhase.Clear, "the hazard phase changes")) break;
                LogEcologyProofState("hazard dangerous");
                _ecologyProofStep = 2;
                break;
            case 2:
                if (white != null && Volatile.Read(ref _lizardDenSearched[LizardDenTripWhite]) && !white.HasDen)
                {
                    // The proof place comes from the lizards' real homes and the den search; with no den in reach it cannot go on.
                    GD.PrintErr($"[MainWorld] Cavern ecology proof failed: no den in reach of the White Lizard home {white.HomePosition}: {_lizardDenOutcome[LizardDenTripWhite]} (search radius {_naturalDenSettings.SearchRadius} blocks, {_lizardDenSearchCells[LizardDenTripWhite]} cells searched by the White Lizard).");
                    _ecologyProofStep = 99;
                    SafeQuitAutomatedCapture("[MainWorld] Automated cavern ecology proof capture failed. Quitting.");
                    break;
                }
                if (_ecologyProofWaitSteps % 60 == 0 && _ecologyProofWaitSteps > 0) LogEcologyProofState("going to the den");
                if (!WaitForEcologyProof(AllLizardsIn(DenTripPhase.AtDen), "every lizard is at its den"))
                {
                    if (_ecologyProofStep == 99) PrintLizardProofFails(DenTripPhase.AtDen, "at its den");
                    break;
                }
                LogEcologyProofState("at the den");
                _ecologyProofNextDrawnFrame = Engine.GetFramesDrawn() + EcologyProofShotSettleFrames;
                _ecologyProofStep = 3;
                break;
            case 3: // the tint follows the den floor (the lizard does not move now)
                if (!WaitForEcologyProof(WhiteLizardTintMatchesFloor(), "the White Lizard tint follows the den floor")) break;
                SaveEcologyProofShot("3_white_lizard_at_den_tint_follows_floor.png");
                _ecologyProofNextDrawnFrame = Engine.GetFramesDrawn() + EcologyProofShotSettleFrames;
                _ecologyProofStep = 4;
                break;
            case 4:
                if (!WaitForEcologyProof(_whiteLizardConcealed, "the White Lizard is concealed at the den")) break;
                SaveEcologyProofShot("4_white_lizard_at_den_concealed.png");
                Interlocked.Exchange(ref _pendingHazardRequest, HazardRequestNextPhase);
                _ecologyProofStep = 5;
                break;
            case 5: // the storm goes on to the downpour, and the downpour ends by itself when the storm water is spent
                if (_hazardCycle.CurrentPhase == RainHazardPhase.PrecycleTremor || _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                    Interlocked.CompareExchange(ref _pendingHazardRequest, HazardRequestNextPhase, HazardRequestNone);
                if (!WaitForEcologyProof(Volatile.Read(ref _naturalHazardEndSeen), "the natural end of the hazard")) break;
                LogEcologyProofState("hazard ended");
                bool allAlive = true;
                for (int trip = 0; trip < _lizardDenTrips.Length; trip++)
                {
                    if (IsLizardAlive(trip)) continue;
                    allAlive = false;
                    GD.PrintErr($"[MainWorld] Cavern ecology proof FAIL: the {LizardDenTripNames[trip]} Lizard died in the downpour: {DescribeLizardDenTrip(trip, LizardDenTripPosition(trip))}");
                }
                if (!allAlive)
                {
                    _ecologyProofStep = 99;
                    SafeQuitAutomatedCapture("[MainWorld] Automated cavern ecology proof capture failed. Quitting.");
                    break;
                }
                _ecologyProofStep = 6;
                break;
            case 6:
                if (_ecologyProofWaitSteps % 60 == 0 && _ecologyProofWaitSteps > 0) LogEcologyProofState("coming back");
                if (!WaitForEcologyProof(AllLizardsIn(DenTripPhase.Roaming), "every lizard is out of its den and back home"))
                {
                    if (_ecologyProofStep == 99) PrintLizardProofFails(DenTripPhase.Roaming, "out of its den and back home");
                    break;
                }
                LogEcologyProofState("back home");
                GD.Print("[MainWorld] Cavern ecology proof PASS: every lizard was at its den in the hazard and is back home after it.");
                _ecologyProofNextDrawnFrame = Engine.GetFramesDrawn() + EcologyProofShotSettleFrames;
                _ecologyProofStep = 7;
                break;
            case 7:
                if (!WaitForEcologyProof(WhiteLizardTintMatchesFloor(), "the White Lizard tint follows the home floor")) break;
                SaveEcologyProofShot("5_white_lizard_back_home.png");
                _ecologyProofStep = 8;
                break;
            case 8:
                _ecologyProofStep = done;
                SafeQuitAutomatedCapture("[MainWorld] Automated cavern ecology proof capture complete. Quitting.");
                break;
        }
    }

    /// <summary>Returns the condition. Counts the failed checks and stops the proof when the wait is too long.</summary>
    private bool WaitForEcologyProof(bool condition, string what)
    {
        if (condition)
        {
            _ecologyProofWaitSteps = 0;
            return true;
        }
        uint simTick = _currentSimMicroTick;
        if (_ecologyProofWaitSteps == 0) _ecologyProofWaitStartSimTick = simTick;
        uint waitedSimTicks = simTick - _ecologyProofWaitStartSimTick;
        if (++_ecologyProofWaitSteps > EcologyProofMaxWaitSteps && waitedSimTicks >= EcologyProofMinWaitSimTicks)
        {
            GD.PrintErr($"[MainWorld] Cavern ecology proof failed: {what} did not happen in {waitedSimTicks} simulation ticks. {DescribeWhiteLizardCamo()}");
            _ecologyProofStep = 99;
            SafeQuitAutomatedCapture("[MainWorld] Automated cavern ecology proof capture failed. Quitting.");
        }
        return false;
    }

    private bool WhiteLizardTintMatchesFloor()
    {
        // The body can rest on the edge of a block with its centre over air: then test the blocks under its footprint corners.
        var p = _whiteLizardBody.Position;
        var h = _whiteLizardBody.HalfExtents;
        int y = (int)MathF.Floor(p.Y) - 1;
        for (int i = 0; i < 10; i++)
        {
            if (i == 5) y--; // the smooth surface can be up to one voxel above the voxel top: look one cell lower
            int c = i % 5;
            float x = c == 0 ? p.X : p.X + ((c & 1) == 0 ? h.X : -h.X);
            float z = c == 0 ? p.Z : p.Z + (c < 3 ? h.Z : -h.Z);
            var below = _voxelWorld.GetVoxel((int)MathF.Floor(x), y, (int)MathF.Floor(z));
            if (below.IsAir) continue;
            var floorColour = VoxelChromaticCamouflageEngine.GetMaterialColorRgb(below.Material);
            return SVector3.Distance(_whiteLizardCamo.CurrentSkinTintRgb, floorColour) <= EcologyProofTintMatch;
        }
        return false;
    }

    private void LogEcologyProofState(string label)
    {
        GD.Print($"[MainWorld] Cavern ecology proof ({label}): hazard {_hazardCycle.CurrentPhase} | {DescribeLizardDenTrip(LizardDenTripRed, _redLizardBody.Position)} | {DescribeLizardDenTrip(LizardDenTripWhite, _whiteLizardBody.Position)} | {DescribeLizardDenTrip(LizardDenTripCyan, _cyanLizardBody.Position)} | Red alive {_creatureAgents[0].IsAlive}");
    }

    /// <summary>Puts the camera near the White Lizard, on the side with the most free air (from the real voxels).</summary>
    private void AimEcologyProofViewAtWhiteLizard()
    {
        var p = _whiteLizardBody.Position;
        var target = new Vector3(p.X, p.Y + 0.3f, p.Z);
        const int compassDirections = 16;
        const float maxDistance = 3.5f; // metres: the lizard fills a part of the picture
        Vector3 bestDir = Vector3.Back;
        float bestFree = -1.0f;
        for (int d = 0; d < compassDirections; d++)
        {
            float angle = d * Mathf.Tau / compassDirections;
            var dir = new Vector3(Mathf.Sin(angle), 0.15f, Mathf.Cos(angle)).Normalized(); // nearly level: at the lizard height
            float free = 0.0f;
            while (free < maxDistance)
            {
                Vector3 q = target + (dir * (free + 0.5f));
                if (!_voxelWorld.GetVoxel(Mathf.FloorToInt(q.X), Mathf.FloorToInt(q.Y), Mathf.FloorToInt(q.Z)).IsAir) break;
                free += 0.5f;
            }
            if (free > bestFree)
            {
                bestFree = free;
                bestDir = dir;
            }
        }
        _cameraController.SetExplicitCameraView(target + (bestDir * Mathf.Max(bestFree - 0.5f, 1.0f)), target); // 0.5 m: keep the camera out of the rock
    }

    private void SetEcologyProofHudVisible(bool visible)
    {
        if (_hudCanvas != null) _hudCanvas.Visible = visible;
        if (_hudLabel != null) _hudLabel.Visible = visible;
        _debugOverlayVisible = visible;
    }

    private void SaveEcologyProofShot(string fileName)
    {
        GD.Print($"[MainWorld] Cavern ecology proof shot {fileName}: {DescribeWhiteLizardCamo()}");
        var img = GetViewport()?.GetTexture()?.GetImage();
        if (img == null || img.IsEmpty())
        {
            GD.PrintErr($"[MainWorld] Cavern ecology proof: no viewport image for {fileName}.");
            return;
        }
        string targetDir = ResolveProofOutputDirectory("53_cavern_ecology");
        System.IO.Directory.CreateDirectory(targetDir);
        string targetFile = System.IO.Path.Combine(targetDir, fileName);
        Error result = img.SavePng(targetFile);
        GD.Print($"[MainWorld] Cavern ecology proof screenshot {targetFile}: {result}");
    }
}
