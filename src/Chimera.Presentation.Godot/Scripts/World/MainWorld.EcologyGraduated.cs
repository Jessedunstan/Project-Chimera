using System;
using System.Threading;
using Godot;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Perception;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Materials;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Graduated Phase B Cluster 1 Ecology integration (RainWorldEcology + SubterraneanFauna):
/// - <see cref="NaturalDisasterEngine"/> (emergent FlashFlood / SeismicTremor / ViolentEarthquake)
/// - <see cref="CreatureHazardSensor"/> &amp; <see cref="CreatureHazardSensorState"/>
/// - <see cref="AntiDenDisasterBehavior"/> (dynamic elevation-gradient &amp; open-sky evacuation)
/// - <see cref="InvertedUBendBurrow"/> &amp; <see cref="UBendBurrowPhase"/> (Pascal diving-bell burrow)
/// - <see cref="TroglodyteSensoryEvaluator"/> (Tower Cap stem/canopy &amp; subterranean water/bank sensing)
/// </summary>
public partial class MainWorld
{
    private const int GraduatedMaxTrackedCreatures = 10;
    private const int GraduatedTroglodyteStartIndex = 5;
    private const int GraduatedTroglodyteCount = 3;

    private readonly NaturalDisasterEngine _graduatedDisasterEngine = new();
    private readonly CreatureHazardSensorState[] _graduatedCreatureSensors = new CreatureHazardSensorState[GraduatedMaxTrackedCreatures];
    private readonly SVector3[] _graduatedEvacuationVelocities = new SVector3[GraduatedMaxTrackedCreatures];
    private readonly RealizedBehaviorState[] _graduatedEvacuationStates = new RealizedBehaviorState[GraduatedMaxTrackedCreatures];

    private InvertedUBendBurrow _graduatedUBendBurrow = InvertedUBendBurrow.None;
    private StrikerGeometry _graduatedBurrowClaw = StrikerGeometry.CreateNaturalClaw(0.45f, 14.0f, 2.0f, 0.90f);
    private bool _graduatedBurrowAirSafe;
    private bool _graduatedEcologyInitialized;

    // Troglodyte sensory scratch (pre-allocated, 0-byte steady-state GC)
    private SVector3 _graduatedTrogTrunkBase;
    private SVector3 _graduatedTrogBankPos;
    private float _graduatedTrogCanopyTopY;
    private float _graduatedTrogSubmersion;
    private float _graduatedTrogWaterSurfaceY;
    private bool _graduatedTrogStemFound;
    private bool _graduatedTrogAdjacentStem;
    private bool _graduatedTrogInCanopy;
    private bool _graduatedTrogInWater;
    private bool _graduatedTrogBankFound;

    // Thread-safe worker -> main-thread presentation telemetry
    private int _graduatedSnapDisaster;
    private int _graduatedSnapSeverity;
    private float _graduatedSnapWaterY;
    private float _graduatedSnapTremor;
    private float _graduatedSnapMaxUrgency;
    private int _graduatedSnapBurrowPhase;
    private int _graduatedSnapBurrowAirSafe;
    private int _graduatedSnapTrogInWater;
    private int _graduatedSnapTrogNearStem;
    private int _graduatedSnapTrogInCanopy;
    private float _graduatedSnapTrogCanopyY;
    private SVector3 _graduatedSnapBurrowAnchor;

    // Main-thread presentation state
    private EmergentDisasterType _graduatedPresentedDisaster = EmergentDisasterType.None;
    private int _graduatedRenderedDisasterKey = -1;
    private int _graduatedRenderedBurrowKey = -1;
    private int _graduatedRenderedTrogKey = -1;
    private Label3D? _graduatedEcologyLabel3D;
    private string _graduatedEcologyStatusText = string.Empty;

    /// <summary>Latest formatted summary of the graduated emergent ecology systems (for HUD / diagnostics).</summary>
    public string GraduatedEcologyStatusText => _graduatedEcologyStatusText;

    /// <summary>
    /// Initializes the graduated emergent disaster engine, creature hazard sensors,
    /// inverted U-bend burrow plan, and troglodyte sensory state.
    /// Safe to call from MainWorld startup (_Ready).
    /// </summary>
    public void InitGraduatedEcology()
    {
        _graduatedDisasterEngine.ClearDisaster();
        Array.Clear(_graduatedCreatureSensors, 0, _graduatedCreatureSensors.Length);
        Array.Clear(_graduatedEvacuationVelocities, 0, _graduatedEvacuationVelocities.Length);
        for (int i = 0; i < _graduatedEvacuationStates.Length; i++)
        {
            _graduatedEvacuationStates[i] = RealizedBehaviorState.Idle;
        }

        _graduatedBurrowClaw = StrikerGeometry.CreateNaturalClaw(0.45f, 14.0f, 2.0f, 0.90f);
        SVector3 burrowAnchor = ResolveGraduatedBurrowAnchor();
        _graduatedUBendBurrow = InvertedUBendBurrow.CreatePlan(burrowAnchor, new SVector3(1.0f, 0.0f, 0.0f));
        _graduatedUBendBurrow.Phase = UBendBurrowPhase.Unexcavated;
        _graduatedBurrowAirSafe = false;
        _graduatedSnapBurrowAnchor = burrowAnchor;

        _graduatedTrogTrunkBase = SVector3.Zero;
        _graduatedTrogBankPos = SVector3.Zero;
        _graduatedTrogCanopyTopY = 0.0f;
        _graduatedTrogSubmersion = 0.0f;
        _graduatedTrogWaterSurfaceY = 0.0f;
        _graduatedTrogStemFound = false;
        _graduatedTrogAdjacentStem = false;
        _graduatedTrogInCanopy = false;
        _graduatedTrogInWater = false;
        _graduatedTrogBankFound = false;

        PublishGraduatedSnapshot(maxUrgency: 0.0f);
        _graduatedEcologyInitialized = true;
    }

    /// <summary>
    /// Advances the graduated ecology simulation across one deterministic 60Hz tick
    /// with zero steady-state heap allocations.
    /// </summary>
    public void StepGraduatedEcology(ulong microTick)
    {
        if (!_graduatedEcologyInitialized)
        {
            InitGraduatedEcology();
        }

        // 1. Emergent disaster evaluation (zero cyclic rain clocks)
        _graduatedDisasterEngine.EvaluateClimaticNoise(microTick, (uint)_config.Seed, hazardProbabilityPerMinute: 0.05f);
        _graduatedDisasterEngine.StepMicroTick(microTick);

        if (_voxelWorld == null)
        {
            PublishGraduatedSnapshot(maxUrgency: 0.0f);
            return;
        }

        float maxUrgency = 0.0f;
        bool isFloodActive = _graduatedDisasterEngine.IsActive &&
                             _graduatedDisasterEngine.ActiveDisaster == EmergentDisasterType.FlashFlood;

        // 2. Creature hazard gradient sensing + Anti-Den dynamic evacuation kinematics + Inverted U-bend burrow excavation
        if (_creatureAgents != null)
        {
            int count = Math.Min(_creatureAgents.Length, GraduatedMaxTrackedCreatures);
            for (int i = 0; i < count; i++)
            {
                ref readonly CreatureAgent agent = ref _creatureAgents[i];
                if (!agent.IsAlive)
                {
                    _graduatedCreatureSensors[i] = CreatureHazardSensorState.Safe;
                    _graduatedEvacuationStates[i] = RealizedBehaviorState.Dead;
                    continue;
                }

                // Skip colonist pawn (#4) and troglodytes (#5..#7, handled by TroglodyteSensoryEvaluator below)
                if (agent.IsPawn || (i >= GraduatedTroglodyteStartIndex && i < GraduatedTroglodyteStartIndex + GraduatedTroglodyteCount))
                {
                    continue;
                }

                bool canClimbWalls = i is 0 or 8 or 9;
                bool canBurrow = i == 3;
                bool inAirPocket = canBurrow && _graduatedBurrowAirSafe;

                var sensor = CreatureHazardSensor.EvaluateHazard(
                    in agent.Position,
                    _graduatedDisasterEngine,
                    _voxelWorld,
                    canClimbWalls: canClimbWalls,
                    canBurrow: canBurrow,
                    isInAirPocket: inAirPocket);

                _graduatedCreatureSensors[i] = sensor;
                if (sensor.HazardUrgency > maxUrgency)
                {
                    maxUrgency = sensor.HazardUrgency;
                }

                if (_graduatedDisasterEngine.IsActive)
                {
                    AntiDenDisasterBehavior.StepEvacuationKinematics(
                        in sensor,
                        ref _graduatedEvacuationVelocities[i],
                        ref _graduatedEvacuationStates[i],
                        baseMoveSpeed: 3.2f);
                }
                else
                {
                    _graduatedEvacuationStates[i] = RealizedBehaviorState.Idle;
                    _graduatedEvacuationVelocities[i] = SVector3.Zero;
                }

                // Burrowing secondary consumer initiates and excavates a DF-compliant inverted U-bend siphon burrow during flash floods
                if (canBurrow)
                {
                    if (isFloodActive && _graduatedUBendBurrow.Phase == UBendBurrowPhase.Unexcavated)
                    {
                        _graduatedUBendBurrow = InvertedUBendBurrow.CreatePlan(agent.Position, new SVector3(1.0f, 0.0f, 0.0f));
                        _graduatedSnapBurrowAnchor = _graduatedUBendBurrow.EntrancePos;
                    }

                    if (_graduatedUBendBurrow.Phase != UBendBurrowPhase.Unexcavated &&
                        _graduatedUBendBurrow.Phase != UBendBurrowPhase.OccupyingAirPocket &&
                        _graduatedUBendBurrow.Phase != UBendBurrowPhase.DeflectedByStone)
                    {
                        if (_graduatedUBendBurrow.StepExcavation(_voxelWorld, new SVector3(1.0f, 0.0f, 0.0f), in _graduatedBurrowClaw, out bool fractured, out _) && fractured)
                        {
                            _needsRemesh = true;
                        }
                    }

                    _graduatedBurrowAirSafe = _graduatedUBendBurrow.EvaluateAirPocketSafety(
                        _voxelWorld,
                        _graduatedDisasterEngine.FloodWaterLevelY);
                }
            }

            // 3. Subterranean Troglodyte sensory evaluation (staggered 1 agent per tick, zero allocation)
            int trogOffset = (int)(microTick % (ulong)GraduatedTroglodyteCount);
            int trogIndex = GraduatedTroglodyteStartIndex + trogOffset;
            if (trogIndex < count && _creatureAgents[trogIndex].IsAlive)
            {
                SVector3 trogPos = _creatureAgents[trogIndex].Position;

                TroglodyteSensoryEvaluator.SampleSubterraneanWater(
                    in trogPos,
                    _voxelWorld,
                    _graduatedDisasterEngine.FloodWaterLevelY,
                    out _graduatedTrogSubmersion,
                    out _graduatedTrogWaterSurfaceY,
                    out _graduatedTrogInWater);

                _graduatedTrogBankFound = _graduatedTrogInWater && TroglodyteSensoryEvaluator.FindNearestSolidBank(
                    in trogPos,
                    _voxelWorld,
                    TroglodyteSensoryEvaluator.DefaultWaterScanRadius,
                    out _graduatedTrogBankPos);

                // Scan Tower Cap arboreal stems and canopy shelves at 10Hz cadence
                if (microTick % 6 == (ulong)trogOffset)
                {
                    _graduatedTrogStemFound = TroglodyteSensoryEvaluator.FindNearestTowerCapStem(
                        in trogPos,
                        _voxelWorld,
                        TroglodyteSensoryEvaluator.DefaultStemScanRadius,
                        out _graduatedTrogTrunkBase,
                        out _graduatedTrogCanopyTopY);
                }

                _graduatedTrogAdjacentStem = TroglodyteSensoryEvaluator.IsAdjacentToTowerCapStem(in trogPos, _voxelWorld, out _);
                _graduatedTrogInCanopy = TroglodyteSensoryEvaluator.IsInFloraSporeCapCanopy(in trogPos, _voxelWorld);
            }
        }

        PublishGraduatedSnapshot(maxUrgency);
    }

    /// <summary>
    /// Updates main-thread presentation state (HUD summary, alert banner on emergent disaster onset,
    /// and world-space 3D diagnostic label) from the latest graduated ecology simulation snapshot.
    /// </summary>
    public void RenderGraduatedEcology()
    {
        var disaster = (EmergentDisasterType)Volatile.Read(ref _graduatedSnapDisaster);
        var severity = (DisasterSeverity)Volatile.Read(ref _graduatedSnapSeverity);
        float waterY = Volatile.Read(ref _graduatedSnapWaterY);
        float tremor = Volatile.Read(ref _graduatedSnapTremor);
        float urgency = Volatile.Read(ref _graduatedSnapMaxUrgency);
        var burrowPhase = (UBendBurrowPhase)Volatile.Read(ref _graduatedSnapBurrowPhase);
        bool airSafe = Volatile.Read(ref _graduatedSnapBurrowAirSafe) != 0;
        bool trogWater = Volatile.Read(ref _graduatedSnapTrogInWater) != 0;
        bool trogStem = Volatile.Read(ref _graduatedSnapTrogNearStem) != 0;
        bool trogCanopy = Volatile.Read(ref _graduatedSnapTrogInCanopy) != 0;
        float trogCanopyY = Volatile.Read(ref _graduatedSnapTrogCanopyY);

        if (disaster != _graduatedPresentedDisaster)
        {
            _graduatedPresentedDisaster = disaster;
            if (disaster != EmergentDisasterType.None)
            {
                string alertText = disaster == EmergentDisasterType.FlashFlood
                    ? $"EMERGENT FLASH FLOOD ({severity}) - Fauna evacuating to high ground!"
                    : $"EMERGENT SEISMIC TREMOR ({severity}) - Fauna clearing overhangs!";
                TriggerAlertBanner(alertText, 4.5f, new Color(1.0f, 0.55f, 0.18f));
            }
        }

        int disasterKey = ((int)disaster << 8) | (int)severity;
        int burrowKey = ((int)burrowPhase << 1) | (airSafe ? 1 : 0);
        int trogKey = (trogWater ? 1 : 0) | (trogStem ? 2 : 0) | (trogCanopy ? 4 : 0);

        if (disasterKey != _graduatedRenderedDisasterKey ||
            burrowKey != _graduatedRenderedBurrowKey ||
            trogKey != _graduatedRenderedTrogKey)
        {
            _graduatedRenderedDisasterKey = disasterKey;
            _graduatedRenderedBurrowKey = burrowKey;
            _graduatedRenderedTrogKey = trogKey;

            _graduatedEcologyStatusText =
                $"Emergent Hazard: {disaster} ({severity}) | WaterY={waterY:F1}m | Tremor={tremor:F2}g | MaxUrgency={urgency:F2} | " +
                $"U-Bend Burrow: {burrowPhase} (AirPocketSafe={airSafe}) | " +
                $"Troglodyte Sense: Water={trogWater}, Stem={trogStem}, Canopy={trogCanopy} (TopY={trogCanopyY:F1}m)";
        }

        bool showLabel = _debugOverlayVisible || disaster != EmergentDisasterType.None || burrowPhase != UBendBurrowPhase.Unexcavated;
        if (!showLabel)
        {
            if (_graduatedEcologyLabel3D != null)
            {
                _graduatedEcologyLabel3D.Visible = false;
            }
            return;
        }

        if (_graduatedEcologyLabel3D == null && IsInsideTree())
        {
            _graduatedEcologyLabel3D = new Label3D
            {
                Name = "GraduatedEcologyStatusLabel",
                PixelSize = 0.008f,
                FontSize = 26,
                OutlineSize = 6,
                Modulate = new Color(0.75f, 0.96f, 0.82f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled
            };
            AddChild(_graduatedEcologyLabel3D);
        }

        if (_graduatedEcologyLabel3D != null)
        {
            SVector3 anchor = _graduatedSnapBurrowAnchor;
            _graduatedEcologyLabel3D.Position = new Vector3(anchor.X, anchor.Y + 2.8f, anchor.Z);
            _graduatedEcologyLabel3D.Text = _graduatedEcologyStatusText;
            _graduatedEcologyLabel3D.Visible = true;
        }
    }

    private SVector3 ResolveGraduatedBurrowAnchor()
    {
        if (_creatureAgents != null && _creatureAgents.Length > 3 && _creatureAgents[3].IsAlive)
        {
            return _creatureAgents[3].Position;
        }

        int bx = (int)MathF.Floor(_shelterCenterPos.X) + 3;
        int bz = (int)MathF.Floor(_shelterCenterPos.Z) + 3;
        float by = (_stratigraphy?.GetSurfaceElevation(bx, bz) ?? (int)MathF.Floor(_shelterCenterPos.Y)) + 1.0f;
        return new SVector3(bx, by, bz);
    }

    private void PublishGraduatedSnapshot(float maxUrgency)
    {
        Volatile.Write(ref _graduatedSnapDisaster, (int)_graduatedDisasterEngine.ActiveDisaster);
        Volatile.Write(ref _graduatedSnapSeverity, (int)_graduatedDisasterEngine.Severity);
        Volatile.Write(ref _graduatedSnapWaterY, _graduatedDisasterEngine.FloodWaterLevelY);
        Volatile.Write(ref _graduatedSnapTremor, _graduatedDisasterEngine.TremorAmplitude);
        Volatile.Write(ref _graduatedSnapMaxUrgency, maxUrgency);
        Volatile.Write(ref _graduatedSnapBurrowPhase, (int)_graduatedUBendBurrow.Phase);
        Volatile.Write(ref _graduatedSnapBurrowAirSafe, _graduatedBurrowAirSafe ? 1 : 0);
        Volatile.Write(ref _graduatedSnapTrogInWater, _graduatedTrogInWater ? 1 : 0);
        Volatile.Write(ref _graduatedSnapTrogNearStem, (_graduatedTrogStemFound || _graduatedTrogAdjacentStem) ? 1 : 0);
        Volatile.Write(ref _graduatedSnapTrogInCanopy, _graduatedTrogInCanopy ? 1 : 0);
        Volatile.Write(ref _graduatedSnapTrogCanopyY, _graduatedTrogCanopyTopY);
    }
}
