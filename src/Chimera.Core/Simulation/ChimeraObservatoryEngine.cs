using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Psychology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Simulation;

/// <summary>
/// Unmanaged telemetry snapshot for a single embodied SimBot inside the Observatory.
/// </summary>
public struct ObservatoryBotSnapshot
{
    public int BotId;
    public int ArchetypeId; // 0=Scout, 1=Explorer, 2=Daredevil, 3=ChaosFuzzer
    public Vector3 Position;
    public Vector3 Velocity;
    public float TotalDistanceMeters;
    public int WaypointsReached;
    public int JumpCount;
    public int StuckEvents;
    public int SeamViolations;
    public int NormalsSampled;
    public bool IsGrounded;
    public bool InFluid;
    public bool IsActive;
}

/// <summary>
/// Spatial bug/friction heatmap cell aggregated by world coordinates.
/// </summary>
public struct ObservatoryHeatmapCell
{
    public int CellX;
    public int CellZ;
    public int StuckCount;
    public int HazardCount;
    public int SeamCount;
    public int DestructionCount;
    public int TotalHeat => StuckCount * 3 + HazardCount * 2 + SeamCount * 5 + DestructionCount;
}

/// <summary>
/// Timestamped discovery or anomaly event emitted by the headless Observatory.
/// </summary>
public readonly struct ObservatoryEvent
{
    public ulong Tick { get; init; }
    public string Category { get; init; } // "INFO", "ANOMALY", "PHYSICS", "DISCOVERY"
    public string Message { get; init; }
    public float WorldX { get; init; }
    public float WorldZ { get; init; }
}

/// <summary>
/// Counterfactual failure attribution record emitted when a SimBot dies,
/// explaining which sensory/temperament mismatch caused the death and ensuring
/// replacement bots do NOT inherit the deceased bot's failed tendencies.
/// </summary>
public readonly struct BotCounterfactualFailure
{
    public int BotId { get; init; }
    public ulong DeathTick { get; init; }
    public string Cause { get; init; }
    public string FailedDominantWant { get; init; }
    public float LastHeat01 { get; init; }
    public float LastPressure01 { get; init; }
    public float FailedNeuroticism { get; init; }
    public float FailedCuriosity { get; init; }
    public float FailedPainSensitivity { get; init; }
    public string CounterfactualLesson { get; init; }
}

/// <summary>
/// Snapshot of a bot's live vitals, senses, bed state, and social opinion.
/// </summary>
public readonly struct ObservatoryBotVitalsSnapshot
{
    public float Health { get; init; }
    public bool Alive { get; init; }
    public ulong DeathTick { get; init; }
    public float Heat01 { get; init; }
    public float Pressure01 { get; init; }
    public bool SleepingInBed { get; init; }
    public float NightFactor01 { get; init; }
    public float PlayerOpinion { get; init; }
    public float AveragePeerOpinion { get; init; }
}

/// <summary>
/// Phase 1 Chimera Observatory Engine (Pure C# Simulation Layer — Zero Godot Dependencies).
/// Drives an always-on headless VoxelWorld, DetonateStructuralJointEngine, up to 64 embodied SimBots,
/// live spatial bug/friction heatmaps, and real-time perturbation commands at 1x–1000x tick warp.
/// Steady-state StepSingleSimTick() executes with strictly 0-byte GC allocation.
/// </summary>
public sealed partial class ChimeraObservatoryEngine
{
    public const ulong DefaultTestSeed = 0x03249654F4F44954UL;
    public const int MaxBots = 64;
    public const int MaxBeds = 16;
    public const int NeuronTrackCount = 24;
    public const int MapSize = 96; // 96m x 96m live topographic radar window around anchor
    private const int HeatmapBucketSize = 2; // 2m x 2m heatmap buckets (48 x 48 grid)
    private const int HeatmapDim = MapSize / HeatmapBucketSize;
    private const int MaxEvents = 128;

    public static readonly string[] TrackedNeuronIds =
    {
        "sense_sight", "sense_sound", "sense_touch", "sense_taste_smell", "sense_thermo",
        "brain_hunger", "brain_want_eat", "brain_fatigue", "brain_want_sleep",
        "brain_fear", "brain_want_safety", "brain_empathy", "brain_want_bond_help",
        "brain_curiosity", "brain_want_explore", "brain_beauty_comfort", "brain_want_comfort",
        "brain_pain", "brain_want_heal", "brain_want_ritual",
        "brain_dopamine_reward", "brain_mood", "brain_triadic_senate", "ext_social_web"
    };

    public ulong Seed { get; private set; }
    public int AnchorX { get; private set; }
    public int AnchorZ { get; private set; }
    public ulong CurrentTick { get; private set; }
    public float TimeScale { get; set; } = 1.0f;
    public float AmbientWeatherMoisture01 { get; set; } = 0.25f;

    public VoxelWorld World { get; private set; } = null!;
    public GeologicalStratigraphyGenerator Stratigraphy { get; private set; } = null!;
    public DetonateStructuralJointEngine Detonate { get; private set; } = null!;

    public Vector3 BarnOrigin { get; private set; }
    public Vector3 PlankDeckOrigin { get; private set; }

    private readonly SimBotPlaytestHarness?[] _bots = new SimBotPlaytestHarness?[MaxBots];
    private readonly int[] _botArchetypes = new int[MaxBots];
    private readonly Vector3[] _botPrevPos = new Vector3[MaxBots];
    private readonly int[] _botConsecutiveStuckTicks = new int[MaxBots];
    private readonly int[] _botStuckEvents = new int[MaxBots];
    private readonly bool[] _botActive = new bool[MaxBots];
    private readonly BrainBubbleGenomeTraits[] _botBrainTraits = new BrainBubbleGenomeTraits[MaxBots];
    private readonly BrainBubbleState[] _botBrainStates = new BrainBubbleState[MaxBots];
    private readonly UnifiedSomaticState[] _botSomaticStates = new UnifiedSomaticState[MaxBots];
    private readonly float[] _botHealth = new float[MaxBots];
    private readonly bool[] _botAlive = new bool[MaxBots];
    private readonly ulong[] _botDeathTick = new ulong[MaxBots];
    private readonly float[] _botLastHeat01 = new float[MaxBots];
    private readonly float[] _botLastPressure01 = new float[MaxBots];
    private readonly bool[] _botSleepingInBed = new bool[MaxBots];
    private readonly float[] _botPlayerOpinion = new float[MaxBots];
    private readonly float[] _botPeerOpinion = new float[MaxBots * MaxBots];
    private readonly ulong[] _botNodeLastFiredTick = new ulong[MaxBots * NeuronTrackCount];
    private readonly float[] _botNodeActivation = new float[MaxBots * NeuronTrackCount];
    private readonly BotMultiHorizonRingBuffer[] _botHorizons = new BotMultiHorizonRingBuffer[MaxBots];
    private readonly BotReflectionTrigger[] _botReflectionTriggers = new BotReflectionTrigger[MaxBots];
    private readonly SomaticLatentPolicy[] _botSomaticPolicies = new SomaticLatentPolicy[MaxBots];
    private readonly BotGoalId[] _botActiveGoals = new BotGoalId[MaxBots];
    private readonly BotSomaticSliders[] _botLastSliders = new BotSomaticSliders[MaxBots];
    private readonly PawnAlchemicalState[] _botAlchemicalStates = new PawnAlchemicalState[MaxBots];
    private readonly CausalFluxBus _fluxBus = new CausalFluxBus();
    private readonly ThoughtMemoryPool[] _botThoughtMemories = new ThoughtMemoryPool[MaxBots];
    private readonly ThoughtMemoryRecord[] _botMemoryMirror = new ThoughtMemoryRecord[MaxBots * ThoughtMemoryPool.MaxMemories];
    private readonly DistilledPolicyWeights[] _botPolicies = new DistilledPolicyWeights[MaxBots];
    private readonly ConceptScriptRefiner[] _botConceptRefiners = new ConceptScriptRefiner[MaxBots * ObservatoryConceptRegistry.ActiveConceptCount];
    private readonly float[] _botConceptConfidence = new float[MaxBots * ObservatoryConceptRegistry.ActiveConceptCount];
    private readonly byte[] _botConceptInferred = new byte[MaxBots * ObservatoryConceptRegistry.ActiveConceptCount];
    private readonly uint[] _botLockedConceptMask = new uint[MaxBots];
    private readonly ulong[] _botLastSleepMemTick = new ulong[MaxBots];
    private readonly ulong[] _botLastMealMemTick = new ulong[MaxBots];
    private readonly ulong[] _botLastTraumaMemTick = new ulong[MaxBots];
    private readonly ulong[] _botLastSocialMemTick = new ulong[MaxBots];
    private readonly HabitatAffordance[] _botLastAffordance = new HabitatAffordance[MaxBots];
    private readonly float[] _botWorkProgress = new float[MaxBots];

    private readonly Vector3[] _bedPositions = new Vector3[MaxBeds];
    private int _bedCount;
    private readonly Vector3[] _treePositions = new Vector3[32];
    private int _treeCount;
    private Vector3 _diningTablePos;
    private Vector3 _hearthPos;
    private Vector3 _hospitalBedPos;
    private Vector3 _workshopPos;
    private Vector3 _outcropPos;

    private ConditionalWorkOrderEngine _workOrders = null!;
    private readonly WorkOrderEvaluationResult[] _workEvalBuffer = new WorkOrderEvaluationResult[16];
    private int _activeWorkOrderCount;
    private HospitalTriageEngine _hospitalTriage = null!;
    private readonly PawnHealthSet[] _botPawnHealth = new PawnHealthSet[MaxBots];
    private readonly WoundTreatmentState[] _botWoundTreatment = new WoundTreatmentState[MaxBots];
    private readonly WoundInfectionState[] _botWoundInfection = new WoundInfectionState[MaxBots];
    private RoomClimateAndSpoilageEngine _roomClimate = null!;
    private UnifiedEcologyRealizationBridge _ecologyBridge = null!;
    private FoodWebEcosystem _foodWeb = null!;
    private AutonomousOffscreenEcosystem _offscreenEco = null!;
    private TrophicBiomassRegister _biomassRegister;
    private ShelterDenRefugeController _shelterRefuge = null!;
    private DynamicCreatureStateMachine[] _ecologyStateMachines = null!;
    private EcologyRealizationSnapshot _lastEcologySnapshot;

    private readonly BotCounterfactualFailure[] _counterfactuals = new BotCounterfactualFailure[32];
    private int _counterfactualCount;
    private float _failedNeuroticismAccum;
    private float _failedCuriosityAccum;
    private float _failedPainSensAccum;
    private int _failedBotDeaths;

    private Vector3 _lastBlastPos;
    private ulong _lastBlastTick;
    private float _lastBlastOverpressurePa;

    private int _botCount;
    private int _nextBotId = 1;

    public float CircadianTime01 => (CurrentTick % 3600UL) / 3600.0f;
    public float NightFactor01
    {
        get
        {
            float t = CircadianTime01;
            return (t < 0.25f || t > 0.75f) ? 1.0f : 0.0f;
        }
    }
    public int BedCount => _bedCount;
    public int DeadBotCount => _failedBotDeaths;

    private readonly ObservatoryHeatmapCell[] _heatmap = new ObservatoryHeatmapCell[HeatmapDim * HeatmapDim];
    private readonly ObservatoryEvent[] _events = new ObservatoryEvent[MaxEvents];
    private int _eventHead;
    private int _eventCount;

    // Zero-allocation unmanaged ring buffer for anomalies detected inside the 0B-GC StepSingleSimTick() loop
    private struct PendingAnomaly
    {
        public ulong Tick;
        public int BotId;
        public byte Kind; // 1 = NaN/Inf position, 2 = Sustained stuck (120 ticks)
        public float WorldX;
        public float WorldZ;
    }
    private const int MaxPendingAnomalies = 32;
    private readonly PendingAnomaly[] _pendingAnomalies = new PendingAnomaly[MaxPendingAnomalies];
    private int _pendingAnomalyCount;

    // Pre-cached 96x96 topographic height & exact 16-bit MaterialId arrays for zero-cost radar rendering
    private readonly int[] _surfaceY = new int[MapSize * MapSize];
    private readonly ushort[] _surfaceMat = new ushort[MapSize * MapSize];

    private int _lastIntactLifted;
    private int _lastFlexSplits;
    private int _lastWorldWoodDetached;
    private int _lastBrokenJoints;

    public int ActiveBotCount => _botCount;
    public int TotalCratersCarved { get; private set; }
    public int TotalFloodsInjected { get; private set; }
    public int TotalAnomaliesLogged { get; private set; }
    public ConditionalWorkOrderEngine WorkOrders => _workOrders;
    public HospitalTriageEngine HospitalTriage => _hospitalTriage;
    public RoomClimateAndSpoilageEngine RoomClimate => _roomClimate;
    public UnifiedEcologyRealizationBridge EcologyBridge => _ecologyBridge;
    public EcologyRealizationSnapshot LastEcologySnapshot => _lastEcologySnapshot;
    public CausalFluxBus FluxBus => _fluxBus;
    public int ActiveWorkOrderCount => _activeWorkOrderCount;
    public int TotalWorkOrdersCompleted { get; private set; }
    public int TotalRunicProstheticSurgeriesSucceeded { get; private set; }
    public int TotalRunicProstheticSurgeriesFailed { get; private set; }
    public int TotalConceptScripts => ConceptRecognizerEngine.ScriptCount;

    public int TotalLockedConceptScripts
    {
        get
        {
            uint lockedConceptUnion = 0;
            for (int i = 0; i < _botCount; i++)
            {
                lockedConceptUnion |= _botLockedConceptMask[i];
            }
            if (lockedConceptUnion == 0) return 0;

            var scripts = ConceptRecognizerEngine.RegisteredScripts;
            int count = 0;
            for (int s = 0; s < scripts.Length; s++)
            {
                int k = (int)scripts[s].Concept;
                if (k > 0 && (lockedConceptUnion & (1U << k)) != 0) count++;
            }
            return count;
        }
    }

    public int PersistentMemoryCount
    {
        get
        {
            long tick = (long)CurrentTick;
            int count = 0;
            for (int i = 0; i < _botCount; i++)
            {
                int mBase = i * ThoughtMemoryPool.MaxMemories;
                for (int m = 0; m < ThoughtMemoryPool.MaxMemories; m++)
                {
                    if (_botMemoryMirror[mBase + m].IsActive && !_botMemoryMirror[mBase + m].CheckIsExpired(tick))
                    {
                        count++;
                    }
                }
            }
            return count;
        }
    }

    public int DistilledPolicyCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _botCount; i++)
            {
                if (_botPolicies[i].ObservedSamples > 0) count++;
            }
            return count;
        }
    }

    public ChimeraObservatoryEngine(ulong seed = DefaultTestSeed, int anchorX = 16, int anchorZ = 16, int initialBots = 8)
    {
        ResetWorld(seed, anchorX, anchorZ, initialBots);
    }

    public void ResetWorld(ulong seed, int anchorX = 16, int anchorZ = 16, int initialBots = 8)
    {
        Seed = seed;
        AnchorX = anchorX;
        AnchorZ = anchorZ;
        CurrentTick = 0;
        TotalCratersCarved = 0;
        TotalFloodsInjected = 0;
        TotalAnomaliesLogged = 0;
        _botCount = 0;
        _nextBotId = 1;
        _eventHead = 0;
        _eventCount = 0;
        _pendingAnomalyCount = 0;
        _lastIntactLifted = 0;
        _lastFlexSplits = 0;
        _lastWorldWoodDetached = 0;
        _lastBrokenJoints = 0;

        Array.Clear(_bots);
        Array.Clear(_botActive);
        Array.Clear(_botConsecutiveStuckTicks);
        Array.Clear(_botStuckEvents);
        Array.Clear(_botAlive);
        Array.Clear(_botDeathTick);
        Array.Clear(_botLastHeat01);
        Array.Clear(_botLastPressure01);
        Array.Clear(_botSleepingInBed);
        Array.Clear(_botNodeLastFiredTick);
        Array.Clear(_botNodeActivation);
        for (int i = 0; i < MaxBots; i++)
        {
            _botSomaticStates[i] = UnifiedSomaticState.CreateDefault(SubterraneanSpeciesKind.Dwarf);
            _botHorizons[i].Reset();
            _botSomaticPolicies[i] = SomaticLatentPolicy.CreateDefault();
            _botActiveGoals[i] = BotGoalId.ForageOrPatrol;
            _botLastSliders[i] = default;
            _botAlchemicalStates[i] = PawnAlchemicalState.CreateClean();
            _botThoughtMemories[i] ??= new ThoughtMemoryPool();
            _botThoughtMemories[i].Clear();
            _botPolicies[i] = DistilledPolicyWeights.CreateDefault();
            _botPawnHealth[i] = PawnHealthSet.CreateFresh();
            _botWoundTreatment[i] = WoundTreatmentState.CreateDefault((ulong)(i + 1));
            _botWoundInfection[i] = default;
            _botLockedConceptMask[i] = 0;
            _botLastSleepMemTick[i] = 0;
            _botLastMealMemTick[i] = 0;
            _botLastTraumaMemTick[i] = 0;
            _botLastSocialMemTick[i] = 0;
            _botLastAffordance[i] = HabitatAffordance.None;
            _botWorkProgress[i] = 0.0f;

            int cBase = i * ObservatoryConceptRegistry.ActiveConceptCount;
            for (int c = 0; c < ObservatoryConceptRegistry.ActiveConceptCount; c++)
            {
                _botConceptRefiners[cBase + c] = new ConceptScriptRefiner(0.85f);
                _botConceptConfidence[cBase + c] = 0.0f;
                _botConceptInferred[cBase + c] = 0;
            }
        }
        Array.Clear(_botMemoryMirror);
        Array.Clear(_botReflectionTriggers);
        _fluxBus.Clear();
        _bedCount = 0;
        _treeCount = 0;
        _activeWorkOrderCount = 0;
        TotalWorkOrdersCompleted = 0;
        TotalRunicProstheticSurgeriesSucceeded = 0;
        TotalRunicProstheticSurgeriesFailed = 0;
        _counterfactualCount = 0;
        _failedNeuroticismAccum = 0.0f;
        _failedCuriosityAccum = 0.0f;
        _failedPainSensAccum = 0.0f;
        _failedBotDeaths = 0;
        _lastBlastTick = 0;
        for (int z = 0; z < HeatmapDim; z++)
        {
            for (int x = 0; x < HeatmapDim; x++)
            {
                _heatmap[z * HeatmapDim + x] = new ObservatoryHeatmapCell
                {
                    CellX = AnchorX - MapSize / 2 + x * HeatmapBucketSize,
                    CellZ = AnchorZ - MapSize / 2 + z * HeatmapBucketSize
                };
            }
        }

        Stratigraphy = new GeologicalStratigraphyGenerator(seed);
        World = new VoxelWorld();

        int minCx = (int)MathF.Floor((AnchorX - MapSize / 2f) / 16f) - 1;
        int maxCx = (int)MathF.Floor((AnchorX + MapSize / 2f) / 16f) + 1;
        int minCz = (int)MathF.Floor((AnchorZ - MapSize / 2f) / 16f) - 1;
        int maxCz = (int)MathF.Floor((AnchorZ + MapSize / 2f) / 16f) + 1;
        World.GenerateRegion(Stratigraphy, new ChunkCoord(minCx, 1, minCz), new ChunkCoord(maxCx, 7, maxCz));

        // Plant a few authentic 4-species world wood clusters around the clearing so tornado & moisture work universally
        SeedWorldWoodClusters();

        int barnY = Stratigraphy.GetSurfaceElevation(AnchorX - 6, AnchorZ) + 1;
        BarnOrigin = new Vector3(AnchorX - 6, barnY, AnchorZ);
        int deckY = Stratigraphy.GetSurfaceElevation(AnchorX + 6, AnchorZ) + 1;
        PlankDeckOrigin = new Vector3(AnchorX + 6, deckY, AnchorZ);

        Detonate = new DetonateStructuralJointEngine(groundPlaneY: MathF.Min(barnY, deckY));
        Detonate.SpawnShowcaseBarn(BarnOrigin, World, AmbientWeatherMoisture01);
        Detonate.SpawnCommanderPlankDeck(PlankDeckOrigin, World, AmbientWeatherMoisture01);

        // Place 4 physical wood beds, Dining Table, Hearth, and Hospital Bed inside/near the Showcase Barn
        for (int b = 0; b < 4; b++)
        {
            PlaceBed((int)BarnOrigin.X + (b % 2) * 2, (int)BarnOrigin.Z + (b / 2) * 2);
        }
        int tx = (int)BarnOrigin.X + 4;
        int tz = (int)BarnOrigin.Z + 1;
        int ty = Stratigraphy.GetSurfaceElevation(tx, tz) + 1;
        World.SetVoxel(tx, ty, tz, Voxel.CreateSolid(MaterialId.WoodOak));
        _diningTablePos = new Vector3(tx + 0.5f, ty, tz + 0.5f);

        int hx = (int)BarnOrigin.X - 3;
        int hz = (int)BarnOrigin.Z + 2;
        int hy = Stratigraphy.GetSurfaceElevation(hx, hz) + 1;
        World.SetVoxel(hx, hy, hz, Voxel.CreateSolid(MaterialId.RockBasalt));
        _hearthPos = new Vector3(hx + 0.5f, hy, hz + 0.5f);

        int mx = (int)BarnOrigin.X + 2;
        int mz = (int)BarnOrigin.Z - 3;
        int my = Stratigraphy.GetSurfaceElevation(mx, mz) + 1;
        World.SetVoxel(mx, my, mz, Voxel.CreateSolid(MaterialId.WoodPine));
        _hospitalBedPos = new Vector3(mx + 0.5f, my, mz + 0.5f);

        int wx = (int)BarnOrigin.X + 5;
        int wz = (int)BarnOrigin.Z - 2;
        int wy = Stratigraphy.GetSurfaceElevation(wx, wz) + 1;
        World.SetVoxel(wx, wy, wz, Voxel.CreateSolid(MaterialId.WoodOak));
        _workshopPos = new Vector3(wx + 0.5f, wy, wz + 0.5f);

        int ox = AnchorX - 10;
        int oz = AnchorZ + 8;
        int oy = Stratigraphy.GetSurfaceElevation(ox, oz) + 1;
        World.SetVoxel(ox, oy, oz, Voxel.CreateSolid(MaterialId.OreHematite));
        _outcropPos = new Vector3(ox + 0.5f, oy, oz + 0.5f);

        InitializeCoreSubsystems(mx, my, mz, tx, ty, tz, hx, hy, hz, barnY);

        RefreshTerrainCache();

        int count = Math.Clamp(initialBots, 1, MaxBots);
        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * MathF.Tau;
            float r = 10.0f + (i % 3) * 6.0f;
            float bx = AnchorX + MathF.Cos(angle) * r;
            float bz = AnchorZ + MathF.Sin(angle) * r;
            SpawnBot(bx, bz, archetypeId: i % 4, patrolRadius: 18.0f + (i % 4) * 5.0f);
        }

        RecordEvent("INFO", $"Observatory initialized on seed 0x{Seed:X16} with {_botCount} SimBots, Showcase Barn, and 4x1x40 Plank Deck.", AnchorX, AnchorZ);
    }

    private void SeedWorldWoodClusters()
    {
        _treeCount = 0;
        // Procedural seed-driven tree placement & species selection (zero hardcoded ring radius or fixed height)
        MaterialId[] woods = { MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.WoodRedwood, MaterialId.WoodTowerCap };
        ulong rng = Seed ^ 0x517CC1B727220A95UL;
        int treeCount = 10 + (int)(rng % 7);
        for (int i = 0; i < treeCount; i++)
        {
            rng = unchecked(rng * 6364136223846793005UL + 1442695040888963407UL);
            float angle = ((rng & 0xFFFF) / 65535.0f) * MathF.Tau;
            rng = unchecked(rng * 6364136223846793005UL + 1442695040888963407UL);
            float dist = 12.0f + ((rng & 0xFFFF) / 65535.0f) * 24.0f;
            int tx = AnchorX + (int)MathF.Round(MathF.Cos(angle) * dist);
            int tz = AnchorZ + (int)MathF.Round(MathF.Sin(angle) * dist);
            int ty = Stratigraphy.GetSurfaceElevation(tx, tz) + 1;
            if (_treeCount < _treePositions.Length)
            {
                _treePositions[_treeCount++] = new Vector3(tx + 0.5f, ty, tz + 0.5f);
            }

            MaterialId wood = woods[(int)((rng >> 16) % (ulong)woods.Length)];
            int trunkHeight = 3 + (int)((rng >> 24) % 4);
            for (int h = 0; h < trunkHeight; h++)
            {
                World.SetVoxel(tx, ty + h, tz, new Voxel(wood));
            }
            // Procedural canopy crown for Birds/Lizards (CanopyHideAndForage) & Dwarves
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    World.SetVoxel(tx + dx, ty + trunkHeight - 1, tz + dz, new Voxel(MaterialId.FloraLeaves));
                }
            }
        }
    }

    public int SpawnBot(float worldX, float worldZ, int archetypeId = 0, float patrolRadius = -1.0f)
    {
        if (_botCount >= MaxBots) return -1;

        int ix = (int)MathF.Floor(worldX);
        int iz = (int)MathF.Floor(worldZ);
        int groundY = Stratigraphy.GetSurfaceElevation(ix, iz);
        var spawnPos = new Vector3(worldX, groundY + 1.05f, worldZ);

        int clampedArch = Math.Clamp(archetypeId, 0, 3);
        float effectiveRadius = patrolRadius > 0.0f
            ? Math.Clamp(patrolRadius, 8.0f, 38.0f)
            : GetDefaultPatrolRadiusForArchetype(clampedArch);

        int slot = _botCount++;
        var harness = new SimBotPlaytestHarness(spawnPos, Stratigraphy, effectiveRadius);
        _bots[slot] = harness;
        _botArchetypes[slot] = clampedArch;
        _botPrevPos[slot] = spawnPos;
        _botConsecutiveStuckTicks[slot] = 0;
        _botStuckEvents[slot] = 0;
        _botActive[slot] = true;
        _botAlive[slot] = true;
        _botHealth[slot] = 100.0f;
        _botDeathTick[slot] = 0;
        _botLastHeat01[slot] = 0.0f;
        _botLastPressure01[slot] = 0.0f;
        _botSleepingInBed[slot] = false;
        _botPlayerOpinion[slot] = 15.0f;
        for (int p = 0; p < MaxBots; p++)
        {
            _botPeerOpinion[slot * MaxBots + p] = 10.0f;
        }

        var genome = DwarfGenome.CreateDefault(Seed ^ (ulong)(_nextBotId * 0x9E3779B9u));
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Openness = Math.Clamp(0.35f + clampedArch * 0.20f, 0.1f, 0.95f);
        profile.Neuroticism = Math.Clamp(0.25f + (clampedArch == 2 ? 0.35f : 0.10f), 0.1f, 0.9f);
        profile.Agreeableness = Math.Clamp(0.75f - clampedArch * 0.10f, 0.2f, 0.9f);

        // Non-Heritable Mortality Selection: if previous bots died, steer new bots AWAY
        // from the deceased bots' failed temperaments & tendencies instead of passing them on.
        if (_failedBotDeaths > 0)
        {
            float avgFailedNeuro = _failedNeuroticismAccum / _failedBotDeaths;
            float avgFailedCuriosity = _failedCuriosityAccum / _failedBotDeaths;
            float avgFailedPainSens = _failedPainSensAccum / _failedBotDeaths;

            if (avgFailedNeuro > 0.45f) profile.Neuroticism = Math.Clamp(profile.Neuroticism * 0.65f, 0.05f, 0.45f);
            if (avgFailedCuriosity > 0.55f) profile.Openness = Math.Clamp(profile.Openness * 0.70f, 0.10f, 0.55f);
            if (avgFailedPainSens < 0.90f) genome.PainSensitivity = Math.Clamp(1.35f, 0.5f, 2.5f);
        }

        _botBrainTraits[slot] = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, in profile);
        _botBrainStates[slot] = BrainBubbleState.CreateDefault(in _botBrainTraits[slot]);
        _botSomaticStates[slot] = UnifiedSomaticState.CreateDefault(in _botBrainTraits[slot], SubterraneanSpeciesKind.Dwarf);
        BrainBubbleClosedLoopEngine.ProjectToSomatic(in _botBrainStates[slot], ref _botSomaticStates[slot]);
        _botPawnHealth[slot] = PawnHealthSet.CreateFresh();
        _botWoundTreatment[slot] = WoundTreatmentState.CreateDefault((ulong)(slot + 1));
        _botWoundInfection[slot] = default;
        _botPolicies[slot] = DistilledPolicyWeights.CreateDefault();
        _botSomaticPolicies[slot] = SomaticLatentPolicy.CreateDefault();
        _botActiveGoals[slot] = BotGoalId.ForageOrPatrol;
        _botLastSliders[slot] = default;
        _botAlchemicalStates[slot] = PawnAlchemicalState.CreateClean();
        _botThoughtMemories[slot] ??= new ThoughtMemoryPool();
        _botThoughtMemories[slot].Clear();
        _botLockedConceptMask[slot] = 0;
        _botWorkProgress[slot] = 0.0f;
        _botLastAffordance[slot] = HabitatAffordance.None;
        int cBase = slot * ObservatoryConceptRegistry.ActiveConceptCount;
        for (int c = 0; c < ObservatoryConceptRegistry.ActiveConceptCount; c++)
        {
            _botConceptRefiners[cBase + c] = new ConceptScriptRefiner(0.85f);
            _botConceptConfidence[cBase + c] = 0.0f;
            _botConceptInferred[cBase + c] = 0;
        }

        int botId = _nextBotId++;
        string archName = GetArchetypeName(clampedArch);
        RecordEvent("INFO", $"Spawned {archName} SimBot #{botId} (patrol {effectiveRadius:F0}m) at ({worldX:F1}, {groundY + 1}, {worldZ:F1}).", worldX, worldZ);
        return slot;
    }

    public static float GetDefaultPatrolRadiusForArchetype(int archetypeId) => archetypeId switch
    {
        0 => 14.0f, // Scout: tight perimeter check around base
        1 => 28.0f, // Explorer: broad regional survey
        2 => 22.0f, // Daredevil: steep slope & hazard probing
        3 => 36.0f, // ChaosFuzzer: full-window stress sweep
        _ => 20.0f
    };

    public void TriggerTornado(float worldX, float worldZ, float peakWindMs = 78.0f, float durationSec = 14.0f)
    {
        int gy = Stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1;
        var startPos = new Vector3(worldX, gy, worldZ);
        // Sweep toward the center of the clearing so it hits decks, barn, world wood, and bots
        Vector3 toCenter = new Vector3(AnchorX - worldX, 0f, AnchorZ - worldZ);
        Vector3 sweepVel = toCenter.LengthSquared() > 4.0f
            ? Vector3.Normalize(toCenter) * 2.2f
            : new Vector3(-1.8f, 0f, 0.4f);

        Detonate.StartTornado(startPos, sweepVel, coreRadiusM: 4.5f, peakWindSpeedMs: peakWindMs, updraftSpeedMs: 38.0f, durationSeconds: durationSec);
        _fluxBus.Emit(CausalFluxQuantum.Create(
            startPos,
            Math.Clamp(peakWindMs / 40.0f, 0.5f, 3.0f),
            16.0f,
            CurrentTick,
            CausalFluxKind.KineticShockwave,
            sourcePillarId: 2));
        RecordEvent("PHYSICS", $"EF4 Rankine Tornado launched at ({worldX:F1}, {worldZ:F1}) sweeping toward clearing.", worldX, worldZ);
    }

    public int TriggerBlast(float worldX, float worldZ, float peakOverpressurePa = 9000.0f)
    {
        int gy = Stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1;
        var blastPos = new Vector3(worldX, gy + 0.8f, worldZ);
        _lastBlastPos = blastPos;
        _lastBlastTick = CurrentTick;
        _lastBlastOverpressurePa = peakOverpressurePa;

        int broken = Detonate.ApplyBlastShockwave(blastPos, peakOverpressurePa, fireballRadiusMeters: 2.8f);
        _fluxBus.Emit(CausalFluxQuantum.Create(
            blastPos,
            Math.Clamp(peakOverpressurePa / 4500.0f, 0.5f, 4.0f),
            14.0f,
            CurrentTick,
            CausalFluxKind.KineticShockwave,
            sourcePillarId: 1));
        IncrementHeatmap(worldX, worldZ, destruction: 2);
        RecordEvent("PHYSICS", $"Detonate shockwave at ({worldX:F1}, {worldZ:F1}): snapped {broken} joints, {Detonate.TotalMicroVoxelsCarved} 12.5cm voxels carved.", worldX, worldZ);
        return broken;
    }

    public bool PlaceBed(int worldX, int worldZ)
    {
        if (_bedCount >= MaxBeds) return false;
        int by = Stratigraphy.GetSurfaceElevation(worldX, worldZ) + 1;
        World.SetVoxel(worldX, by, worldZ, Voxel.CreateSolid(MaterialId.WoodOak));
        _bedPositions[_bedCount++] = new Vector3(worldX + 0.5f, by, worldZ + 0.5f);
        for (int i = 0; i < _botCount; i++)
        {
            if (_botAlive[i]) _botPlayerOpinion[i] = Math.Clamp(_botPlayerOpinion[i] + 4.0f, -100.0f, 100.0f);
        }
        return true;
    }

    public void ApplyBotHazardDamage(int slot, float heat01, float pressure01, string cause)
    {
        if ((uint)slot >= (uint)_botCount || !_botAlive[slot]) return;
        _botLastHeat01[slot] = Math.Clamp(heat01, 0.0f, 1.0f);
        _botLastPressure01[slot] = Math.Clamp(pressure01, 0.0f, 1.0f);

        float damage = 0.0f;
        if (heat01 > 0.45f) damage += (heat01 - 0.45f) * 28.0f;
        if (pressure01 > 0.45f) damage += (pressure01 - 0.45f) * 34.0f;
        if (damage <= 0.0f) return;

        _botHealth[slot] = MathF.Max(0.0f, _botHealth[slot] - damage);
        _botPawnHealth[slot].InflictDamage(heat01 >= pressure01 ? PawnBodyPartIndex.Torso : PawnBodyPartIndex.LeftLeg, damage * 0.45f);
        if (_botHealth[slot] <= 0.0f)
        {
            KillBotWithCounterfactual(slot, cause);
        }
    }

    private void KillBotWithCounterfactual(int slot, string cause)
    {
        _botAlive[slot] = false;
        _botActive[slot] = false;
        _botDeathTick[slot] = CurrentTick;

        ref readonly var b = ref _botBrainStates[slot];
        ref readonly var t = ref _botBrainTraits[slot];

        _failedBotDeaths++;
        _failedNeuroticismAccum += t.Neuroticism;
        _failedCuriosityAccum += t.Curiosity;
        _failedPainSensAccum += t.PainSensitivity;

        string lesson = t.PainSensitivity < 0.9f
            ? "Low PainSensitivity delayed hazard retreat; new bots require heightened nociception."
            : (t.Neuroticism > 0.5f
                ? "High Neuroticism caused panic-lock; new bots require calmer threat appraisal."
                : "Reckless exploration into hazard; new bots reduce Curiosity exposure.");

        if (_counterfactualCount < _counterfactuals.Length)
        {
            _counterfactuals[_counterfactualCount++] = new BotCounterfactualFailure
            {
                BotId = slot + 1,
                DeathTick = CurrentTick,
                Cause = cause,
                FailedDominantWant = b.DominantWant.ToString(),
                LastHeat01 = _botLastHeat01[slot],
                LastPressure01 = _botLastPressure01[slot],
                FailedNeuroticism = t.Neuroticism,
                FailedCuriosity = t.Curiosity,
                FailedPainSensitivity = t.PainSensitivity,
                CounterfactualLesson = lesson
            };
        }

        Vector3 pos = _bots[slot]?.Position ?? new Vector3(AnchorX, 0, AnchorZ);
        RecordEvent("ANOMALY", $"SimBot #{slot + 1} DIED ({cause}). Counterfactual: {lesson}", pos.X, pos.Z);
    }

    public int SpawnReplacementBot(float worldX, float worldZ, int archetypeId = 0)
    {
        return SpawnBot(worldX, worldZ, archetypeId);
    }

    public int ExcavateCrater(int worldX, int worldZ, int radius = 4)
    {
        int surfaceY = Stratigraphy.GetSurfaceElevation(worldX, worldZ);
        int carved = 0;
        int r2 = radius * radius;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy + dz * dz > r2) continue;
                    int vx = worldX + dx;
                    int vy = surfaceY + dy;
                    int vz = worldZ + dz;
                    if (vy <= 1) continue;
                    if (World.GetVoxel(vx, vy, vz).IsSolid)
                    {
                        World.SetVoxel(vx, vy, vz, Voxel.Air);
                        carved++;
                    }
                }
            }
        }
        TotalCratersCarved++;
        IncrementHeatmap(worldX, worldZ, destruction: 3);
        RefreshTerrainCache();
        RecordEvent("PHYSICS", $"Excavated crater at ({worldX}, {worldZ}) r={radius}m ({carved} voxels removed).", worldX, worldZ);
        return carved;
    }

    public int InjectFlood(int worldX, int worldZ, int radius = 4)
    {
        int flooded = 0;
        int r2 = radius * radius;
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dz * dz > r2) continue;
                int vx = worldX + dx;
                int vz = worldZ + dz;
                int sy = Stratigraphy.GetSurfaceElevation(vx, vz);
                for (int h = 1; h <= 2; h++)
                {
                    if (!World.GetVoxel(vx, sy + h, vz).IsSolid)
                    {
                        World.SetVoxel(vx, sy + h, vz, new Voxel(MaterialId.LiquidWater, flags: VoxelFlags.Fluid));
                        flooded++;
                    }
                }
            }
        }
        TotalFloodsInjected++;
        IncrementHeatmap(worldX, worldZ, hazard: 3);
        RefreshTerrainCache();
        RecordEvent("PHYSICS", $"Injected flood surge at ({worldX}, {worldZ}) r={radius}m ({flooded} fluid voxels).", worldX, worldZ);
        return flooded;
    }

    /// <summary>
    /// Advances the entire Observatory simulation by 1 discrete 60Hz micro-tick.
    /// Guaranteed 0-byte steady-state GC allocation (all event recording is deferred/zero-alloc unless a rare milestone triggers).
    /// </summary>
    public void StepSingleSimTick()
    {
        CurrentTick++;
        Detonate.StepMicroTick(CurrentTick, World, AmbientWeatherMoisture01);
        StepMacroSubsystems();

        for (int i = 0; i < _botCount; i++)
        {
            if (!_botActive[i]) continue;
            var bot = _bots[i];
            if (bot == null) continue;

            bot.StepMicroTick(CurrentTick, World);

            Vector3 pos = bot.Position;
            if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y) || !float.IsFinite(pos.Z))
            {
                TotalAnomaliesLogged++;
                EnqueuePendingAnomaly(i + 1, kind: 1, AnchorX, AnchorZ);
                IncrementHeatmap(AnchorX, AnchorZ, seam: 2);
                continue;
            }

            float movedSq = Vector3.DistanceSquared(pos, _botPrevPos[i]);
            _botPrevPos[i] = pos;

            if (movedSq < 0.000025f)
            {
                _botConsecutiveStuckTicks[i]++;
                if (_botConsecutiveStuckTicks[i] == 120) // Stuck for 2 full seconds
                {
                    _botStuckEvents[i]++;
                    TotalAnomaliesLogged++;
                    EnqueuePendingAnomaly(i + 1, kind: 2, pos.X, pos.Z);
                    IncrementHeatmap(pos.X, pos.Z, stuck: 1);
                }
            }
            else
            {
                _botConsecutiveStuckTicks[i] = 0;
            }

            // Record fluid hazard exposure in heatmap at 1 Hz cadence
            if ((CurrentTick % 60UL == 0UL) && bot.InFluid)
            {
                IncrementHeatmap(pos.X, pos.Z, hazard: 1);
            }

            // Step closed-loop Brain Bubble at 60 Hz with 0-byte GC allocation
            float speed01 = Math.Clamp(bot.Velocity.Length() / 6.0f, 0.0f, 1.0f);
            float tornadoDist = Detonate.IsTornadoActive ? Vector3.Distance(pos, Detonate.TornadoPosition) : 999.0f;

            // Somatic Heat & Pressure senses from real world hazards (blast fireball/overpressure, tornado, magma, fluid, HVAC room)
            float blastDist = (_lastBlastTick > 0 && CurrentTick - _lastBlastTick < 90UL)
                ? Vector3.Distance(pos, _lastBlastPos)
                : 999.0f;
            float heat01 = blastDist < 8.0f ? Math.Clamp((1.0f - blastDist / 8.0f) * 0.95f, 0.0f, 1.0f) : 0.0f;
            Voxel feetVox = World.GetVoxel((int)MathF.Floor(pos.X), (int)MathF.Floor(pos.Y), (int)MathF.Floor(pos.Z));
            if (feetVox.Material == MaterialId.LiquidMagma) heat01 = 1.0f;

            float pressure01 = 0.0f;
            if (blastDist < 10.0f)
            {
                pressure01 = Math.Clamp((1.0f - blastDist / 10.0f) * (_lastBlastOverpressurePa / 9000.0f), 0.0f, 1.0f);
            }
            if (Detonate.IsTornadoActive && tornadoDist < 10.0f)
            {
                pressure01 = MathF.Max(pressure01, Math.Clamp(1.0f - tornadoDist / 10.0f, 0.0f, 1.0f));
            }

            _botLastHeat01[i] = heat01;
            _botLastPressure01[i] = pressure01;

            // Apply real physical damage from painful heat/pressure hazards
            if (heat01 > 0.55f || pressure01 > 0.55f)
            {
                float dmg = (MathF.Max(0.0f, heat01 - 0.55f) * 0.45f + MathF.Max(0.0f, pressure01 - 0.55f) * 0.55f);
                _botHealth[i] = MathF.Max(0.0f, _botHealth[i] - dmg);
                _botPawnHealth[i].InflictDamage(heat01 >= pressure01 ? PawnBodyPartIndex.Torso : PawnBodyPartIndex.LeftLeg, dmg * 0.45f);
                if (_botHealth[i] <= 0.0f)
                {
                    KillBotWithCounterfactual(i, heat01 >= pressure01 ? "ThermalBurn" : "BlastCrushPressure");
                    continue;
                }
            }

            // Circadian night-time sleep & physical bed proximity
            float night01 = NightFactor01;
            bool nearBed = false;
            for (int b = 0; b < _bedCount; b++)
            {
                if (Vector3.DistanceSquared(pos, _bedPositions[b]) <= 7.84f) // 2.8m
                {
                    nearBed = true;
                    break;
                }
            }
            bool wantsRest = _botBrainStates[i].WantSleep01 > 0.55f || night01 > 0.5f;
            _botSleepingInBed[i] = nearBed && wantsRest && speed01 < 0.25f;
            float restGain = _botSleepingInBed[i] ? 0.85f : (wantsRest && speed01 < 0.12f ? 0.25f : 0.0f);

            // Social peer proximity, distress sensing & Hierarchical Concept Glance (max 8 scripts/tick, 0B GC)
            float peerDistress01 = 0.0f;
            float socialBond01 = 0.0f;
            int nearbyPeers = 0;
            int nearestLivePeer = -1;
            float nearestLivePeerDistSq = float.MaxValue;
            bool sawDeadPeer = false;
            float peerSecondsUnmoving = 0.0f;
            for (int j = 0; j < _botCount; j++)
            {
                if (i == j || _bots[j] == null) continue;
                float dSq = Vector3.DistanceSquared(pos, _bots[j]!.Position);
                if (dSq <= 36.0f) // 6m social radius
                {
                    nearbyPeers++;
                    if (!_botAlive[j] || _botHealth[j] < 50.0f)
                    {
                        peerDistress01 = MathF.Max(peerDistress01, 0.75f);
                        if (!_botAlive[j])
                        {
                            sawDeadPeer = true;
                            peerSecondsUnmoving = MathF.Max(peerSecondsUnmoving, (CurrentTick - _botDeathTick[j]) / 60.0f);
                        }
                    }
                    else
                    {
                        socialBond01 = 0.02f;
                        if (dSq < nearestLivePeerDistSq)
                        {
                            nearestLivePeerDistSq = dSq;
                            nearestLivePeer = j;
                        }
                        float memOp = _botThoughtMemories[i].GetAggregateOpinionOffset((ulong)(j + 1), (long)CurrentTick);
                        _botPeerOpinion[i * MaxBots + j] = Math.Clamp(_botPeerOpinion[i * MaxBots + j] + 0.01f + memOp * 0.002f, -100.0f, 100.0f);
                    }
                }
            }

            bool nearHospital = Vector3.DistanceSquared(pos, _hospitalBedPos) <= 9.0f;
            bool nearTable = Vector3.DistanceSquared(pos, _diningTablePos) <= 9.0f;
            bool nearHearth = Vector3.DistanceSquared(pos, _hearthPos) <= 12.25f;

            HabitatAffordance affordance = EvaluateNearestHabitatAffordance(
                i, pos, bot.InFluid, nearBed, nearTable, nearHearth, nearHospital, out bool nearTree);

            var conceptObs = new ConceptObservationInput
            {
                Motion01 = sawDeadPeer ? 0.0f : (nearbyPeers > 0 ? 0.6f : 0.1f),
                BlinkRateHz = sawDeadPeer ? 0.0f : (nearbyPeers > 0 ? 0.35f : 0.0f),
                FaceVisible01 = nearbyPeers > 0 ? 0.85f : 0.0f,
                SkinToneRatio = nearbyPeers > 0 ? 0.35f : 0.0f,
                Verticality01 = 0.7f,
                LeafGreenRatio = nearTree ? 0.75f : 0.45f,
                WindowRect01 = nearBed ? 0.65f : 0.0f,
                HandObjectGlint01 = affordance == HabitatAffordance.CraftGoods || affordance == HabitatAffordance.MineOre ? 0.60f : 0.0f,
                FlameFlicker01 = nearHearth ? MathF.Max(heat01, 0.45f) : heat01,
                WaterSpecular01 = bot.InFluid ? 0.85f : 0.0f,
                CrowdDensity01 = Math.Clamp(nearbyPeers / 4.0f, 0.0f, 1.0f),
                DistanceMeters = nearbyPeers > 0 ? 4.0f : 18.0f,
                SecondsUnmoving = peerSecondsUnmoving
            };
            var conceptScheduler = new ConceptScheduler(8);
            var conceptResult = conceptScheduler.EvaluateGlance(in conceptObs, maxDataPointsBudget: 8);

            float threat01 = MathF.Max(
                MathF.Max(
                    Detonate.IsTornadoActive ? Math.Clamp(1.0f - tornadoDist / 35.0f, 0.0f, 1.0f) : (bot.InFluid ? 0.45f : 0.0f),
                    MathF.Max(heat01, pressure01)),
                conceptResult.ThreatLevel01);

            float healGain = (nearHospital && _botHealth[i] < 95.0f) ? 0.65f : 0.0f;
            if (healGain > 0.0f || affordance == HabitatAffordance.MedicalHeal)
            {
                _botHealth[i] = MathF.Min(100.0f, _botHealth[i] + (nearHospital ? 0.15f : 0.05f));
            }
            float mealGain = (_botBrainStates[i].WantEat01 > 0.68f && bot.IsGrounded) ? (nearTable ? 0.90f : 0.65f) : 0.0f;
            if (affordance == HabitatAffordance.SleepAndRecover) restGain = MathF.Max(restGain, 0.55f);
            if (affordance == HabitatAffordance.EatAtTable && _botBrainStates[i].Hunger01 > 0.45f) mealGain = MathF.Max(mealGain, 0.75f);

            // Step ThoughtMemoryPool, Policy Distillation, ConceptScriptRefiner, WorkOrders, Hospital & Bionics (0B GC)
            if (!StepBotSubsystemLoops(
                i, pos, speed01, heat01, pressure01, threat01, night01,
                nearBed, nearTable, nearHearth, nearHospital,
                sawDeadPeer, nearestLivePeer, mealGain, restGain,
                affordance, in conceptScheduler, in conceptResult,
                out float memoryComfortMod, out float policyNoveltyMod, out float policySocialMod))
            {
                continue;
            }

            float roomThermoComfort = _roomClimate.ZoneCount > 0 && nearHearth
                ? Math.Clamp(1.0f - MathF.Abs(_roomClimate.GetZone(0).CurrentTempK - 294.15f) / 30.0f, 0.2f, 1.0f)
                : 0.65f;

            var sensory = new SensoryMembraneInput
            {
                Exertion01 = speed01 + night01 * 0.15f,
                SightThreat01 = threat01,
                SightPeerDistress01 = peerDistress01,
                SoundAlarm01 = threat01 * 0.8f,
                TouchPain01 = MathF.Max(_botConsecutiveStuckTicks[i] > 60 ? 0.25f : 0.0f, MathF.Max(pressure01, _botPawnHealth[i].Pain * 0.5f)),
                ThermoStress01 = heat01,
                TouchComfort01 = _botSleepingInBed[i] ? 0.95f : (nearHearth ? Math.Clamp(0.82f * roomThermoComfort + memoryComfortMod, 0.1f, 1.0f) : ((bot.IsGrounded && !bot.InFluid) ? Math.Clamp(0.65f + memoryComfortMod, 0.1f, 1.0f) : 0.15f)),
                SightBeauty01 = nearHearth ? 0.78f : 0.55f,
                ExplorationNovelty01 = (speed01 > 0.35f ? 0.015f : 0.0f) + policyNoveltyMod,
                CaloricIntake01 = mealGain,
                RestGain01 = restGain,
                SafetyCleared01 = (threat01 < 0.05f && _botBrainStates[i].WantSafety01 > 0.20f) ? 0.45f : 0.0f,
                SocialBondGain01 = MathF.Max(socialBond01, policySocialMod),
                HealingGain01 = healGain
            };
            BrainBubbleClosedLoopEngine.StepTick(ref _botSomaticStates[i], ref _botBrainStates[i], in _botBrainTraits[i], in sensory, 1.0f / 60.0f);
            UpdateBotNeuronHeatmap(i, in _botBrainStates[i], in sensory, MathF.Max(socialBond01, policySocialMod));

            var sliders = new BotSomaticSliders
            {
                Flow = _botConsecutiveStuckTicks[i] > 30 ? -0.8f : Math.Clamp(speed01 * 2.0f - 1.0f, -1.0f, 1.0f),
                Safety = Math.Clamp(1.0f - threat01 * 2.0f, -1.0f, 1.0f),
                Novelty = Math.Clamp((sensory.ExplorationNovelty01 * 40.0f) - 0.3f, -1.0f, 1.0f),
                Energy = Math.Clamp(1.0f - _botBrainStates[i].Fatigue01 * 2.0f, -1.0f, 1.0f),
                Openness = _botConsecutiveStuckTicks[i] > 15 ? -0.5f : 0.6f
            };
            _botLastSliders[i] = sliders;
            _botSomaticStates[i].Sliders = sliders;
            var hSnap = new BotHorizonSnapshot
            {
                TickIndex = CurrentTick,
                Position = pos,
                Discomfort = sliders.ComputeDiscomfort(),
                Flow = sliders.Flow,
                Safety = sliders.Safety,
                Novelty = sliders.Novelty,
                Energy = sliders.Energy,
                Openness = sliders.Openness,
                MaterialUnderFeet = (ushort)feetVox.Material,
                ActiveGoalId = (byte)_botActiveGoals[i]
            };
            _botHorizons[i].RecordTick(in hSnap, out _botReflectionTriggers[i]);
        }

        // Track destruction milestones cleanly without per-tick allocations
        if (Detonate.WorldWoodBlocksDetachedCount > _lastWorldWoodDetached)
        {
            _lastWorldWoodDetached = Detonate.WorldWoodBlocksDetachedCount;
            IncrementHeatmap(Detonate.TornadoPosition.X, Detonate.TornadoPosition.Z, destruction: 1);
        }
        if (Detonate.CenterFlexSplitCount > _lastFlexSplits)
        {
            _lastFlexSplits = Detonate.CenterFlexSplitCount;
            IncrementHeatmap(PlankDeckOrigin.X, PlankDeckOrigin.Z, destruction: 1);
        }
        if (Detonate.IntactPlanksDetachedCount > _lastIntactLifted)
        {
            _lastIntactLifted = Detonate.IntactPlanksDetachedCount;
        }
        if (Detonate.BrokenJointCount > _lastBrokenJoints)
        {
            _lastBrokenJoints = Detonate.BrokenJointCount;
        }
    }

    /// <summary>
    /// Advances N ticks in a burst (used for 10x–1000x tick warp).
    /// </summary>
    public void StepTicks(int count)
    {
        for (int i = 0; i < count; i++)
        {
            StepSingleSimTick();
        }
    }

    public bool TryGetBotHorizons(
        int slot,
        out BotHorizonSnapshot now,
        out BotHorizonSnapshot sec1Ago,
        out BotHorizonSnapshot min1Ago,
        out BotHorizonSnapshot hour1Ago,
        out BotReflectionTrigger trigger)
    {
        if (slot < 0 || slot >= _botCount || !_botHorizons[slot].HasData)
        {
            now = default;
            sec1Ago = default;
            min1Ago = default;
            hour1Ago = default;
            trigger = default;
            return false;
        }
        _botHorizons[slot].GetHorizons(out now, out sec1Ago, out min1Ago, out hour1Ago);
        trigger = _botReflectionTriggers[slot];
        return true;
    }

    public bool TryGetBotSomaticPolicy(int slot, out SomaticLatentPolicy policy, out BotGoalId activeGoal)
    {
        if ((uint)slot >= (uint)_botCount)
        {
            policy = default;
            activeGoal = BotGoalId.IdleSleep;
            return false;
        }
        policy = _botSomaticPolicies[slot];
        activeGoal = _botActiveGoals[slot];
        return true;
    }

    public int CopyBotSnapshots(Span<ObservatoryBotSnapshot> dest)
    {
        int n = Math.Min(_botCount, dest.Length);
        for (int i = 0; i < n; i++)
        {
            var bot = _bots[i];
            if (bot == null) continue;
            var rep = bot.BuildReport();
            dest[i] = new ObservatoryBotSnapshot
            {
                BotId = i + 1,
                ArchetypeId = _botArchetypes[i],
                Position = rep.FinalPosition,
                Velocity = bot.Velocity,
                TotalDistanceMeters = rep.TotalDistanceMeters,
                WaypointsReached = rep.WaypointsReached,
                JumpCount = rep.JumpCount,
                StuckEvents = _botStuckEvents[i],
                SeamViolations = rep.Telemetry.SeamCrackViolations,
                NormalsSampled = rep.Telemetry.TotalSamples,
                IsGrounded = bot.IsGrounded,
                InFluid = bot.InFluid,
                IsActive = _botActive[i]
            };
        }
        return n;
    }

    public ReadOnlySpan<ObservatoryHeatmapCell> GetHeatmapGrid() => _heatmap;
    public ReadOnlySpan<int> GetSurfaceElevations() => _surfaceY;
    public ReadOnlySpan<ushort> GetSurfaceMaterials() => _surfaceMat;

    public bool TryGetBotBrainSnapshot(int slotIndex, out BrainBubbleState state, out BrainBubbleGenomeTraits traits)
    {
        if (slotIndex < 0 || slotIndex >= _botCount)
        {
            state = default;
            traits = default;
            return false;
        }
        state = _botBrainStates[slotIndex];
        traits = _botBrainTraits[slotIndex];
        return _botActive[slotIndex];
    }

    public bool TryGetBotUnifiedSomatic(int slotIndex, out UnifiedSomaticState somatic)
    {
        if ((uint)slotIndex >= (uint)_botCount)
        {
            somatic = default;
            return false;
        }
        somatic = _botSomaticStates[slotIndex];
        return _botActive[slotIndex];
    }

    public bool TryGetBotVitalsSnapshot(int slotIndex, out ObservatoryBotVitalsSnapshot vitals)
    {
        if ((uint)slotIndex >= (uint)_botCount)
        {
            vitals = default;
            return false;
        }
        float sumPeer = 0.0f;
        int peerCount = 0;
        for (int j = 0; j < _botCount; j++)
        {
            if (j != slotIndex && _botAlive[j])
            {
                sumPeer += _botPeerOpinion[slotIndex * MaxBots + j];
                peerCount++;
            }
        }
        vitals = new ObservatoryBotVitalsSnapshot
        {
            Health = _botHealth[slotIndex],
            Alive = _botAlive[slotIndex],
            DeathTick = _botDeathTick[slotIndex],
            Heat01 = _botLastHeat01[slotIndex],
            Pressure01 = _botLastPressure01[slotIndex],
            SleepingInBed = _botSleepingInBed[slotIndex],
            NightFactor01 = NightFactor01,
            PlayerOpinion = _botPlayerOpinion[slotIndex],
            AveragePeerOpinion = peerCount > 0 ? sumPeer / peerCount : 0.0f
        };
        return true;
    }

    public void CopyBotNeuronHeatmap(int slotIndex, Span<float> outActivations, Span<float> outAgeSeconds)
    {
        int n = Math.Min(NeuronTrackCount, Math.Min(outActivations.Length, outAgeSeconds.Length));
        if ((uint)slotIndex >= (uint)_botCount)
        {
            outActivations.Clear();
            outAgeSeconds.Fill(999.0f);
            return;
        }
        int baseIdx = slotIndex * NeuronTrackCount;
        for (int k = 0; k < n; k++)
        {
            outActivations[k] = _botNodeActivation[baseIdx + k];
            ulong lastTick = _botNodeLastFiredTick[baseIdx + k];
            outAgeSeconds[k] = lastTick == 0 ? 999.0f : (CurrentTick - lastTick) / 60.0f;
        }
    }

    public ReadOnlySpan<BotCounterfactualFailure> GetCounterfactualFailures() =>
        _counterfactuals.AsSpan(0, _counterfactualCount);

    private void UpdateBotNeuronHeatmap(int slot, in BrainBubbleState b, in SensoryMembraneInput s, float socialBond)
    {
        int baseIdx = slot * NeuronTrackCount;
        StampNeuron(baseIdx + 0, MathF.Max(s.SightThreat01, s.SightPeerDistress01));
        StampNeuron(baseIdx + 1, s.SoundAlarm01);
        StampNeuron(baseIdx + 2, s.TouchPain01);
        StampNeuron(baseIdx + 3, s.TastePalatability01);
        StampNeuron(baseIdx + 4, s.ThermoStress01);
        StampNeuron(baseIdx + 5, b.Hunger01);
        StampNeuron(baseIdx + 6, b.WantEat01);
        StampNeuron(baseIdx + 7, b.Fatigue01);
        StampNeuron(baseIdx + 8, b.WantSleep01);
        StampNeuron(baseIdx + 9, b.Fear01);
        StampNeuron(baseIdx + 10, b.WantSafety01);
        StampNeuron(baseIdx + 11, b.EmpathyDistress01);
        StampNeuron(baseIdx + 12, b.WantBondHelp01);
        StampNeuron(baseIdx + 13, b.CuriosityDrive01);
        StampNeuron(baseIdx + 14, b.WantExplore01);
        StampNeuron(baseIdx + 15, b.Discomfort01);
        StampNeuron(baseIdx + 16, b.WantComfort01);
        StampNeuron(baseIdx + 17, b.Pain01);
        StampNeuron(baseIdx + 18, b.WantHeal01);
        StampNeuron(baseIdx + 19, b.RitualNeed01);
        StampNeuron(baseIdx + 20, b.DopamineLevel01);
        StampNeuron(baseIdx + 21, b.Mood01);
        StampNeuron(baseIdx + 22, b.InnerSenate.CognitiveStability);
        StampNeuron(baseIdx + 23, socialBond > 0.0f ? 0.75f : 0.0f);
    }

    private void StampNeuron(int flatIdx, float val)
    {
        float clamped = Math.Clamp(val, 0.0f, 1.0f);
        _botNodeActivation[flatIdx] = clamped;
        if (clamped >= 0.18f)
        {
            _botNodeLastFiredTick[flatIdx] = CurrentTick;
        }
    }

    public void CopyRecentEvents(List<ObservatoryEvent> dest)
    {
        FlushPendingAnomaliesToEventFeed();
        dest.Clear();
        int start = (_eventHead - _eventCount + MaxEvents) % MaxEvents;
        for (int i = 0; i < _eventCount; i++)
        {
            dest.Add(_events[(start + i) % MaxEvents]);
        }
    }

    private void EnqueuePendingAnomaly(int botId, byte kind, float worldX, float worldZ)
    {
        if (_pendingAnomalyCount >= MaxPendingAnomalies) return;
        _pendingAnomalies[_pendingAnomalyCount++] = new PendingAnomaly
        {
            Tick = CurrentTick,
            BotId = botId,
            Kind = kind,
            WorldX = worldX,
            WorldZ = worldZ
        };
    }

    private void FlushPendingAnomaliesToEventFeed()
    {
        for (int i = 0; i < _pendingAnomalyCount; i++)
        {
            ref readonly var a = ref _pendingAnomalies[i];
            string msg = a.Kind == 1
                ? $"SimBot #{a.BotId} emitted non-finite coordinates at tick {a.Tick}."
                : $"SimBot #{a.BotId} sustained stuck stall (120 ticks) near ({a.WorldX:F1}, {a.WorldZ:F1}).";
            _events[_eventHead] = new ObservatoryEvent
            {
                Tick = a.Tick,
                Category = "ANOMALY",
                Message = msg,
                WorldX = a.WorldX,
                WorldZ = a.WorldZ
            };
            _eventHead = (_eventHead + 1) % MaxEvents;
            if (_eventCount < MaxEvents) _eventCount++;
        }
        _pendingAnomalyCount = 0;
    }

    public static string GetArchetypeName(int id) => id switch
    {
        0 => "Scout",
        1 => "Explorer",
        2 => "Daredevil",
        3 => "ChaosFuzzer",
        _ => "SimBot"
    };

    private void IncrementHeatmap(float worldX, float worldZ, int stuck = 0, int hazard = 0, int seam = 0, int destruction = 0)
    {
        int hx = (int)MathF.Floor((worldX - (AnchorX - MapSize / 2f)) / HeatmapBucketSize);
        int hz = (int)MathF.Floor((worldZ - (AnchorZ - MapSize / 2f)) / HeatmapBucketSize);
        if ((uint)hx >= HeatmapDim || (uint)hz >= HeatmapDim) return;
        ref var cell = ref _heatmap[hz * HeatmapDim + hx];
        cell.StuckCount += stuck;
        cell.HazardCount += hazard;
        cell.SeamCount += seam;
        cell.DestructionCount += destruction;
    }

    private void RecordEvent(string category, string message, float worldX, float worldZ)
    {
        _events[_eventHead] = new ObservatoryEvent
        {
            Tick = CurrentTick,
            Category = category,
            Message = message,
            WorldX = worldX,
            WorldZ = worldZ
        };
        _eventHead = (_eventHead + 1) % MaxEvents;
        if (_eventCount < MaxEvents) _eventCount++;
    }

    private void RefreshTerrainCache()
    {
        int half = MapSize / 2;
        for (int lz = 0; lz < MapSize; lz++)
        {
            int wz = AnchorZ - half + lz;
            for (int lx = 0; lx < MapSize; lx++)
            {
                int wx = AnchorX - half + lx;
                int sy = Stratigraphy.GetSurfaceElevation(wx, wz);
                // Scan down/up slightly to reflect real crater carvings and floods
                int actualY = sy;
                MaterialId topMat = MaterialId.None;
                for (int y = sy + 3; y >= Math.Max(1, sy - 8); y--)
                {
                    Voxel v = World.GetVoxel(wx, y, wz);
                    if (v.IsFluid || v.Material == MaterialId.LiquidWater)
                    {
                        actualY = y;
                        topMat = MaterialId.LiquidWater;
                        break;
                    }
                    if (v.IsSolid)
                    {
                        actualY = y;
                        topMat = v.Material;
                        break;
                    }
                }
                int idx = lz * MapSize + lx;
                _surfaceY[idx] = actualY;
                _surfaceMat[idx] = (ushort)topMat;
            }
        }
    }
}
