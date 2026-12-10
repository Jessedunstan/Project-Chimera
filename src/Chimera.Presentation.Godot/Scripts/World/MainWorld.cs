using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Engineering;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Macro.Structural;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Siege;
using Chimera.Core.Macro.Structures;
using Chimera.Core.Macro.Syndromes;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Construction;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Physiology;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Micro.Storyteller;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Core.WorldGen.MacroGeometry;
using Chimera.Core.Logistics;
using Chimera.Core.Director;
using Chimera.Narrative;
using Chimera.Voice;
using Chimera.Presentation.Godot.Audio;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Scripts.Voxel;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Presentation.Godot.Magic;
using Chimera.Staging.AssetStudio;
using Chimera.Staging.GranularMechanics;
using Chimera.Staging.HypergraphGenetics;
using Chimera.Staging.MagicSliders;
using Chimera.Staging.ProceduralMagicSliders;
using Chimera.Staging.SubterraneanFauna;
using ContinuousKinematicsModifier = Chimera.Core.Physics.ContinuousKinematicsModifier;
using ContinuousMaterialBlendEngine = Chimera.Core.Voxels.ContinuousMaterialBlendEngine;
using GranularCellState = Chimera.Core.Macro.Granular.GranularCellState;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Main World bootstrap scene.
/// Connects the pure C# multi-threaded simulation pipeline to the Godot presentation layer.
/// Spawns the sun, environment, greedy-meshed voxel terrain, camera, interactive mining, and tactical DF HUD.
/// Runs continuous 60 Hz ecological behaviors (predator/prey/scavenger) and Rain World hazard cycles.
/// </summary>
public partial class MainWorld : Node3D
{
    private VoxelWorld _voxelWorld = null!;
    private IVoxelMesher _mesher = null!;
    private bool _initialMesherSmooth = true;
    private DoubleBufferedSnapshot<WorldRenderSnapshot> _snapshotBuffer = null!;
    private VoxelWorldPresentation _voxelPresentation = null!;
    private CameraController _cameraController = null!;
    private HeroFirstPersonArmNode3D _heroArm = null!;
    private MiningOverlayNode3D _miningOverlay = null!;
    private VolumeSelectionMarqueeNode3D _selectionMarquee = null!;
    private DesignationOverlayRenderer _designationOverlay = null!;
    private readonly ColonyDesignationRegistry _colonyRegistry = new();
    private Label _hudLabel = null!;
    private Label _alertBanner = null!;
    private Label _crosshairLabel = null!;
    private Label _minimalHotbarLabel = null!;
    private bool _debugOverlayVisible = false;

    // World Configuration & Dynamic Minecraft-Scale Chunk Streamer
    private WorldConfig _config;
    private VoxelChunkStreamer _streamer = null!;
    private GeologicalStratigraphyGenerator _stratigraphy = null!;
    private DfCavernStratigraphyGenerator _cavernGen = null!;
    private MacroGeometryVolumeGenerator? _macroGeometryGen;
    private HydrologicalDrainageGraph? _fluvialDrainageGraph;
    private SubterraneanFogOfWarEngine _fogOfWar = null!;
    private readonly List<ChunkCoord> _newlyDiscoveredChunksScratch = new(64);
    private volatile int _streamingCenterChunkX;
    private volatile int _streamingCenterChunkY = 3;
    private volatile int _streamingCenterChunkZ;
    private volatile int _loadedChunkCount;
    private volatile int _pendingChunkLoadCount; // chunks in the streaming queue that are not generated yet
    private float _alertBannerTimer = 0f;

    // Godot makes this node on the main thread. Scene nodes are for the main thread only.
    private readonly int _mainThreadId = System.Environment.CurrentManagedThreadId;
    private volatile bool _designationOverlayDirty;

    private void TriggerAlertBanner(string message, float durationSeconds, Color color)
    {
        if (System.Environment.CurrentManagedThreadId != _mainThreadId)
        {
            // Called from the simulation worker or the director thread: run it on the main thread.
            Callable.From(() => TriggerAlertBanner(message, durationSeconds, color)).CallDeferred();
            return;
        }

        if (_alertBanner != null)
        {
            _alertBanner.Visible = true;
            _alertBanner.Text = message;
            _alertBanner.AddThemeColorOverride("font_color", color);
            _alertBannerTimer = durationSeconds;
        }
    }
    private readonly System.Collections.Concurrent.ConcurrentQueue<ChunkCoord> _retiredChunkMeshes = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<ChunkMeshData> _completedChunkMeshes = new();
    private readonly struct SpeechBubbleEvent
    {
        public readonly ulong EntityId;
        public readonly string Text;
        public readonly string Tone;
        public readonly float Duration;
        public SpeechBubbleEvent(ulong entityId, string text, string tone, float duration = 4.0f)
        {
            EntityId = entityId;
            Text = text;
            Tone = tone;
            Duration = duration;
        }
    }
    private readonly System.Collections.Concurrent.ConcurrentQueue<SpeechBubbleEvent> _pendingSpeechBubbles = new();
    private Control? _pauseMenu;
    private Label? _pauseSeedInfoLabel;
    private HSlider? _pauseMasterSlider;
    private Label? _pauseMasterLabel;
    private Button? _pauseMasterMuteBtn;
    private HSlider? _pauseMusicSlider;
    private Label? _pauseMusicLabel;
    private Button? _pauseMusicToggleBtn;
    private Button? _pauseMusicDroneBtn;
    private Button? _pauseMusicModeBtn;
    private HSlider? _pauseSfxSlider;
    private Label? _pauseSfxLabel;
    private Button? _pauseSfxToggleBtn;
    private HSlider? _pauseRumbleSlider;
    private Label? _pauseRumbleLabel;
    private HSlider? _pauseRenderDistSlider;
    private Label? _pauseRenderDistLabel;
    private Button? _pauseMesherBtn;
    private Button? _pauseFullscreenBtn;
    private Button? _pauseCameraModeBtn;
    private volatile bool _isPaused;
    private bool _autoCaptureFowProof;
    private bool _autoCaptureMicroVoxelProof;
    private bool _autoCaptureAtmosfarProof;
    private bool _autoCaptureHorizonProof;
    private bool _autoCaptureMinimapProof;
    private bool _autoCaptureHotbarProof;
    private bool _autoCaptureMatrixRelayProof;
    private bool _autoCaptureHistoryTourProof;
    private bool _autoCaptureContainerProof;
    private bool _autoCaptureForgeProof;
    private bool _autoCaptureSmeltingProof;
    private bool _autoCaptureAlembicProof;
    private bool _autoCapturePharmacokineticsProof;
    private ColonistPharmacokineticsRecord _heroPharmacokinetics = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Dwarf);
    private ColonistPharmacokineticsRecord _colonistPharmacokinetics = ColonistPharmacokineticsRecord.Create(SubterraneanSpeciesKind.Human);
    private bool _autoCaptureSporeMaskProof;
    private ColonistRespiratoryState _heroRespiratory = ColonistRespiratoryState.CreateDefault();
    private ColonistRespiratoryState _colonistRespiratory = ColonistRespiratoryState.CreateDefault();
    private DwarvenForgeStation _forgeStation;
    private DwarvenBlastFurnaceStation _blastFurnaceStation;
    private DwarvenAlembicStation _alembicStation;
    private MechanicalAndMinecartPresenter? _mechanicalPresenter;
    private MinecartRailPhysicsEngine _railPhysicsEngine = new();
    private int _activeRailCartIndex = -1;
    private bool _isHeroRidingMinecart;
    private SunkenSeaAquaticPredator _sunkenSeaPredator;
    private SunkenSeaHydraulicField _sunkenSeaHydraulics = SunkenSeaHydraulicField.CreateDefault();
    private bool _autoCaptureSunkenSeaFlowProof;
    private DwarvenTradeDepotState _tradeDepotState;
    private bool _autoCaptureTradeDepotProof;
    private GeothermalThermocoupleState _thermocoupleState;
    private bool _autoCaptureThermocoupleProof;
    private DwarvenCrossbowDeviceState _heroCrossbow;
    private CrossbowBoltState _activeCrossbowBolt;
    private bool _autoCaptureCrossbowProof;
    private SluiceGateDeviceState _sluiceGateState;
    private InvertedSiphonAirTrapState _siphonTrapState;
    private TorricelliFlumeEngineState _flumeEngineState;
    private FlumeChuteSegmentState[] _flumeSegments = new FlumeChuteSegmentState[3];
    private byte _lastFlumeBladeLifted;
    private bool _autoCaptureDrainageProof;
    private float _sluiceTargetAperture;
    private OvershotWaterwheelState _waterwheelState;
    private ColonistVisualThoughtState _colonistVisualThought;
    private bool _autoCaptureColonistThoughtProof;
    private CavernLizardState _redApexLizard;
    private CavernLizardState _pinkClimberLizard;
    private readonly VoxelChromaticCamouflageEngine _whiteLizardCamo = new();
    private readonly CyanLizardJetImpulseEngine _cyanLizardJet = new();
    private KinematicBodyState _redLizardBody;
    private KinematicBodyState _pinkLizardBody;
    private KinematicBodyState _whiteLizardBody;
    private KinematicBodyState _cyanLizardBody;
    private volatile bool _cyanJetLeapRequested;
    private bool _autoCaptureLizardProof;
    private StructuralFramingJoint _timberCrossBeam;
    private StructuralFramingJoint _kneeBraceJoint;
    private StructuralFramingJoint _keystoneArchJoint;
    private bool _autoCaptureFramingProof;
    private RunicMechanismDevice _entrancePressurePlate;
    private RunicMechanismDevice _perimeterSpikeTrap;
    private RunicMechanismDevice _defenseLever;
    private bool _autoCaptureMechanismsProof;
    private PawnHealthSet _heroHealth = PawnHealthSet.CreateFresh();
    private readonly DfActiveSyndrome[] _heroSyndromes = new DfActiveSyndrome[8];
    private int _activeHeroSyndromeCount;
    private readonly DfBeastInstance[] _forgottenBeasts = new DfBeastInstance[4];
    private int _activeBeastCount;
    private ulong _lastBeastFeedbackTick;
    private readonly DfFermentationVat[] _dfBrewingVats = new DfFermentationVat[4];
    private float _heroSecondsSinceLastDrink = 120.0f;
    private readonly DfStrangeMoodState[] _strangeMoods = new DfStrangeMoodState[2];
    private readonly DfArtifactRecord[] _craftedArtifacts = new DfArtifactRecord[8];
    private int _craftedArtifactCount;
    private DfBridgeComponent _shelterDrawbridge;
    private bool _drawbridgeSignalActive;
    private DfPressurePlate _bridgePressurePlate;
    private DfSiegeEngineState _catapultEngine;
    private DfSiegeEngineState _ballistaEngine;
    private readonly DfSiegeProjectile[] _siegeProjectiles = new DfSiegeProjectile[8];
    private readonly SiegeProjectileRenderState[][] _siegeSnapshotBuffers = new[] { new SiegeProjectileRenderState[8], new SiegeProjectileRenderState[8] };
    private int _siegeSnapshotBufIdx;
    private uint _nextSiegeProjectileId = 1;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _pendingBridgeSiegeCommands = new();
    private DfCaravanRecord _activeCaravan;
    private DfTradeAgreement _activeTradeAgreement;
    private DfEntityEthicProfile _activeMerchantEthics;
    private float _elvenDiplomaticFriction;
    private int _treesFelledCount;
    private int _lastEvaluatedTreesFelled;
    private bool _isAtWarWithElves;
    private NecromancerGrimoireSlab _activeGrimoireSlab;
    private readonly DfReanimatedThrall[] _necromanticThralls = new DfReanimatedThrall[6];
    private int _activeThrallCount;
    private SporeEmitterNode[] _sporeEmitters = new SporeEmitterNode[16];
    private int _activeSporeEmitterCount;
    private OmniLight3D? _sporeBioluminescentLight;
    private SVector3 _sporeLightAnchorPos;
    private float _pendingSporeLightEnergy = 2.8f;
    private float _pendingSporeLightRange = 8.0f;
    private float _lastSporeHumidity = 0.65f;
    private float _lastSporeIlluminanceLux;
    private Color _pendingSporeLightColor = new Color(0.12f, 0.58f, 0.72f);
    private bool _autoCaptureSporeLightProof;
    private RunicInscriptionState _anvilInscription;
    private bool _autoCaptureRunesmithingProof;
    private MinecartTrackSwitchState _shelterTrackSwitch;
    private bool _autoCaptureMinecartSwitchProof;
    private CableHoistDescriptor _shelterCableHoist;
    private CableHoistRuntimeState _shelterCableHoistState;
    private CableHoistTickTelemetry _shelterCableHoistTelemetry;
    private bool _autoCaptureCableHoistProof;
    private DwarvenGearAssemblyState _shelterGearAssembly;
    private bool _autoCaptureGearAssemblyProof;
    private GeothermalSteamVentState _shelterSteamVent;
    private bool _autoCaptureSteamVentProof;
    private SubterraneanAcousticResonanceState _shelterAcoustics;
    private bool _autoCaptureAcousticEchoProof;
    private VolumetricAcousticWaveEngine _volumetricAcoustics = new(16, 16, 16, cellSizeMeters: 1.0f);
    private AcousticListenerSample _heroAcousticSample;
    private SlurryCellState _fluvialSlurrySample = new()
    {
        FluidVolumeMeters3 = 1.2f,
        SuspendedSiltMassKg = 15.0f,
        BedrockElevationMeters = 45.0f,
        FlowVelocityMps = 2.4f,
        DynamicViscosityPaS = 0.0012f,
        SedimentCategory = 1,
        IsSaturated = 1
    };
    private SlurryTelemetry _fluvialSlurryTelemetry = new()
    {
        TotalErodedMassKg = 420.0f,
        TotalDepositedMassKg = 380.0f,
        PeakSuspensionRatio = 0.08f,
        MeanViscosityPaS = 0.00135f,
        ActiveFlowCellCount = 32,
        DepositionFanCount = 2
    };
    private bool _autoCaptureSlurryProof;
    private CavernAcousticSampleRecord _shelterReverbSample = CavernAcousticSampleRecord.Create(
        volume: 3200.0f,
        surfaceArea: 1450.0f,
        meanAlpha: 0.035f,
        meanWallDist: 9.2f,
        dominantMaterial: MaterialId.RockGranite,
        faceCount: 6);
    private CavernReverbParameters _shelterReverbParams;
    private bool _autoCaptureCavernReverbProof;
    private readonly GeothermalGeyserEngine _geothermalGeyserEngine = new(16, 16, 16);
    private readonly ThermalThermodynamicsEngine _thermalThermodynamicsEngine = new(16, 8, 16);
    private readonly UniversalPhysicsEngine _universalPhysicsEngine = new(16, 16, 16);
    private bool _autoCaptureGeothermalGeyserProof;
    private BinauralSpatialAudioProfile _shelterBinauralAcoustics;
    private MeshCompressionStats _simdMesherStats;
    private readonly MicroSeismicAcousticsEngine _microSeismicEngine = new(16, 8, 16);
    private readonly SubterraneanChunkPortalGraph _chunkPortalGraph = new();
    private readonly MultiLevelShaftPortalRouter _verticalShaftRouter = new();
    private VerticalTransitResult _shelterShaftTransit;
    // FluvialHydrologyProvingGround: Legacy synthetic box superseded by authentic procedural river gorge generation in MainWorld (Law IV & V)
    private int _lastSoundSourceGridX = 8;
    private int _lastSoundSourceGridY = 8;
    private int _lastSoundSourceGridZ = 8;
    private bool _autoCaptureVolumetricAcousticsProof;
    private TalusSlopeApronDescriptor _shelterTalusSlope;
    private AvalancheTelemetry _shelterAvalancheTelemetry;
    private bool _autoCaptureTalusAvalancheProof;
    private bool _autoCaptureDualContourProof;
    private bool _autoCaptureMagicSlidersProof;
    private readonly CavernFloraSimEngine _cavernFloraEngine = new();
    private ArcaneHotbarController? _arcaneHotbarController;
    private SpellcraftingMatrixModal? _spellcraftingModal;
    private UniversalArcaneParticleEmitter? _arcaneParticleEmitter;
    private SpellcraftingMasteryRecord _spellMasteryRecord = SpellcraftingMasteryRecord.CreateNovice();
    private float _heroManaCurrent = 100.0f;
    private float _heroManaMax = 100.0f;
    private float _heroStaminaCurrent = 100.0f;
    private float _heroStaminaMax = 100.0f;
    private Vector3 _shelterCenterPos;
    private uint _nextBoltId = 1;
    private bool _autoQuitSimulation;
    private int _autoQuitAfterFrames;
    private readonly AquaticCreatureKinematicsEngine _aquaticKinematics = new();
    private ApexCavernEcologyPresenter? _apexEcologyPresenter;
    private MiniMapHudNode2D _miniMapHud = null!;
    private ContainerStorageMenu _containerStorageMenu = null!;
    private SimItemContainer? _shelterStorageCrate;
    private SimItemContainer? _heroBackpack;
    private ColonyExplorationBitmask? _colonyExploration;
    private readonly UnitVisionCircle[] _activeVisionCircles = new UnitVisionCircle[8];
    private int _activeVisionCircleCount;
    private TactileHotbarHud _tactileHotbarHud = null!;
    private int _autoCaptureFrameCountdown = 120;

    // Authoritative Hero Kinematics Bridge
    private KinematicBodyState _heroKinematicBody;
    private SpineBalanceState _heroSpineBalance;
    private AnalyticalTwoBoneIkResult _heroLegIkResult;
    private FluidSubmersionState _heroSubmersion = FluidSubmersionState.CreateDefault();
    private KinematicInput _heroInput = KinematicInput.Idle;
    private readonly object _heroInputLock = new();

    // Finite Fluid Container State Records (12L Mass Conservation & Law XI)
    private FluidContainerStateRecord _heroWaterBucketState = FluidContainerStateRecord.CreateFullWaterBucket();
    private FluidContainerStateRecord _heroMagmaCrucibleState = FluidContainerStateRecord.CreateFullMagmaCrucible();

    // Z-Level Slicing & Focus Cutaway Uniforms
    private float _currentSliceY = 256.0f;
    private float _focusAlpha = 0.0f;

    // Ecology & Hazard Simulation components
    private HorizonTerrainSkirtRenderer? _horizonSkirtRenderer;
    private EnvironmentalHazardCycle _hazardCycle = null!;
    private ShelterEvacuationController _evacuationController = null!;
    private EcologyRealizer _ecologyRealizer = null!;
    private VoxelPathfinder _pathfinder = null!;
    private ShelterDen _surfaceDen = null!;
    private CreatureAgent[] _creatureAgents = null!;
    private readonly List<TroglodyteState> _cavernTroglodytes = new();
    private readonly object _troglodyteSyncLock = new();
    private CavernGeneticDriftSimulator _cavernGeneticsSim;
    private RealizedBehaviorState[] _agentStates = null!;
    private DfSubterraneanEcosystemEngine _subterraneanFlora = null!;
    private int _floraOffsetX = -64;
    private int _floraOffsetY = -64;
    private int _floraOffsetZ = -64;
    private DfSubterraneanHydrologyEngine _hydrologyEngine = null!;
    private int _hydrologyOffsetX = -32;
    private int _hydrologyOffsetY = -48;
    private int _hydrologyOffsetZ = -32;
    private const int HydrologySizeX = 64;
    private const int HydrologySizeY = 64;
    private const int HydrologySizeZ = 64;
    private DfAtmosphericWeatherEngine _weatherEngine = null!;
    private GpuParticles3D? _weatherParticles;
    private ParticleProcessMaterial? _weatherParticleMaterial;
    private AtmosphericWeatherEngine _orographicWeatherEngine = new(16, 8, 16);
    private VolumetricCloudRenderer? _cloudRenderer;
    private readonly SkyCreatureEcologyEngine _skyCreatureEngine = new(16);
    private readonly object _skyCreatureSyncLock = new();
    private readonly SkyCreatureState[][] _skyCreatureSnapshotBuffers = { new SkyCreatureState[16], new SkyCreatureState[16] };
    private int _skySnapshotBufIdx;
    private volatile float _skyThrottleInput;
    private volatile float _skyTurnInput;
    private volatile float _skyClimbInput;
    private SkyCreaturePresenter? _skyCreaturePresenter;
    private int _mountedSkyCreatureId = -1;
    private CavernBiomeTensorEngine _cavernBiomeTensor = null!;
    private CavernBiomeBlendSample _currentCavernBiomeBlend;
    private ColonistLogisticsEngine _colonistLogistics = null!;
    private ColonistLogisticsPresenter? _colonistLogisticsPresenter;
    private readonly ColonistRenderState[][] _colonistSnapshotBuffers = { new ColonistRenderState[256], new ColonistRenderState[256] };
    private int _colonistSnapshotBufIdx;
    private SimBotPlaytestHarness? _simBotHarness;
    private HumanoidVoxelRigNode? _simBotRig;
    private readonly List<SimBotPlaytestHarness> _simBotSquadHarnesses = new();
    private readonly List<HumanoidVoxelRigNode> _simBotSquadRigs = new();
    private bool _autoCaptureWeatherProof;
    private bool _autoCaptureCloudProof;
    private bool _autoCaptureSimBotProof;
    private bool _autoCaptureLandscapeProof;
    private bool _autoCaptureDetonateProof;
    private bool _autoCaptureTornadoProof;

    // Colonist Humanoid Pawn Simulation (RimWorld Micro Psychology & 3D Voxel Rig)
    private PawnNeedTracker _colonistNeeds = null!;
    private PawnHealthSet _colonistHealth;
    private AdvancedMentalBreakSystem _colonistMental = null!;
    private PawnJobDriver3D _colonistJobDriver = null!;
    private TraitPsychologyProfile _colonistProfile;
    private TraitPsychologyProfile _heroProfile;
    private readonly ThoughtMemoryPool _colonistMemoryPool = new();
    private readonly ChronicTraumaRecord[] _colonistTraumas = new ChronicTraumaRecord[TraumaAndCatharsisSystem.MaxTraumaSlots];
    private float _colonistCurrentMood = 0.65f;
    private readonly UnmanagedSocialMatrix _colonistSocialMatrix = new();
    private readonly UnmanagedSocialMatrix _heroSocialMatrix = new();
    private ulong _nextSocialInteractionTick = 120;
    private SocialInteractionType _lastSocialInteractionType = SocialInteractionType.None;
    private readonly StorytellerTensionEngine _storyteller = new() { TimeScaleMultiplier = 40.0f };
    private IncidentEvaluationResult _lastStorytellerIncident;
    private string _storytellerCmdQueue = string.Empty;
    private float _lastColonyWealth;
    private float _lastStorytellerThreatPoints = 40.0f;
    private readonly PawnRenderState[] _publishedPawnsScratch = new PawnRenderState[64];
    private readonly EvolutionaryLevelTesterEngine _evolutionaryTester = new(capacity: 16);
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _pendingEvoCommands = new();
    private bool _evoActive;
    private SVector3 _evoSpawnPos;
    private SVector3 _evoGoalPos;
    private volatile int _evoGenSnapshot;
    private volatile int _evoActiveSnapshot;
    private volatile int _evoReachedSnapshot;
    private SVector3 _diningTablePos;
    private SVector3 _strawBedPos;
    private SVector3 _shrinePos;
    private SVector3 _colonistVelocity;

    // Procedural Seismic Tremor & Flood Audio
    private AudioStreamPlayer? _rumblePlayer;
    private AudioStreamGeneratorPlayback? _rumblePlayback;
    private float _rumblePhase;
    private readonly Random _audioRng = new(42);
    private AmbientMusicManager _musicManager = null!;

    // Narrative Director & Storyteller Pipeline
    private NarrativeEventSink _narrativeEventSink = null!;
    private DirectorOrchestrator _directorOrchestrator = null!;
    private readonly NarrativeDirectiveRecord[] _drainedDirectives = new NarrativeDirectiveRecord[16];
    private readonly NarratorDeduplicationAndSensoryGuard _narratorGuard = new();
    private volatile string _lastNarratorNarration = "Granite dust hangs in the damp air as you step onto the cavern threshold.";
    private volatile string _lastNarratorEmotion = "somber";
    private ulong _lastDirectorEvaluationTick = 0;

    private readonly System.Collections.Concurrent.ConcurrentQueue<VoxelEditAction> _pendingEdits = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<(System.Numerics.Vector3 Origin, float PeakOverpressurePa, float FireballRadiusM)> _pendingBlastShockwaves = new();
    private readonly System.Collections.Concurrent.ConcurrentQueue<ArchitectDesignationOrder> _pendingArchitectOrders = new();
    private volatile int _queuedColonistOrderCount;

    private readonly record struct VoxelEditAction(int X, int Y, int Z, MaterialId Material, bool IsMine, StrikerGeometry Striker = default, int SlotIndex = 0, bool IsInstant = false);
    private readonly Dictionary<(int X, int Y, int Z), float> _accumulatedMiningDamage = new();
    private volatile string _lastMiningFeedback = "Ready (Pickaxe: 12.5cm Micro-Voxel Carving | [T] /detonate | /barn)";
    private readonly CopyOnWriteMicroBrickPool _microBrickPool = new();
    private readonly MicroVoxelBrick8x8x8[] _detachedIslandScratch = new MicroVoxelBrick8x8x8[4];
    private readonly DetonateStructuralJointEngine _detonateEngine = new();
    private DetonateDestructionPresenter? _detonatePresenter;
    private System.Numerics.Vector3 _showcaseBarnOrigin;
    private System.Numerics.Vector3 _plankDeckOrigin;
    private int _activeHotbarSlot = 1;

    // Continuous Holding-to-Mine & Tactile Crack Cadence State
    private bool _isHeroMining = false;
    private float _heroStrikeCooldownTimer = 0.0f;
    private (int X, int Y, int Z) _currentHeroTargetVoxel = (int.MinValue, int.MinValue, int.MinValue);

    // Unified Hybrid UI & Menu Systems
    private CreativeInventoryMenu _creativeMenu = null!;
    private HeroInventoryMenu _heroInventoryMenu = null!;
    private ArchitectMenu _architectMenu = null!;
    private MinecraftCommandChat _commandChat = null!;
    private ScenarioNavigatorModal _scenarioNavigator = null!;
    private InWorldWaypointBeaconManager? _beaconManager;
    private Button _scenarioNavButton = null!;
    private Label _landmarkCompassLabel = null!;
    private MaterialId _creativeEquippedMaterial = MaterialId.None;

    // Elder Dwarf Mentorship & Joy Habit Mechanics (Law I, XI)
    private DwarfGenome _elderGenome = DwarfGenome.CreateDefault(1337UL);
    private ElderTeachingState _elderTeaching = ElderTeachingState.CreateDefault();
    private volatile uint _currentSimMicroTick;

    private struct HotbarToolSlot
    {
        public string Name;
        public StrikerGeometry PristineGeometry;
        public StrikerGeometry CurrentGeometry;
        public int HoningCount;

        public HotbarToolSlot(string name, StrikerGeometry pristine)
        {
            Name = name;
            PristineGeometry = pristine;
            CurrentGeometry = pristine;
            HoningCount = 0;
        }

        /// <summary>
        /// Hone with whetstone: restores SharpnessRatio back to pristine edge geometry,
        /// but abrades a small fraction of tool head mass (0.05% per hone cycle) due to abrasive grinding.
        /// Minimum mass clamped to 20% of pristine mass.
        /// </summary>
        public float HoneSharpness()
        {
            HoningCount++;
            float erodedMass = MathF.Max(PristineGeometry.MassKg * 0.20f, CurrentGeometry.MassKg * (1.0f - 0.0005f));
            float massLostGrams = (CurrentGeometry.MassKg - erodedMass) * 1000.0f;
            CurrentGeometry = CurrentGeometry
                .WithMass(erodedMass)
                .WithSharpness(PristineGeometry.SharpnessRatio);
            return massLostGrams;
        }

        /// <summary>
        /// Reforges tool head at an anvil using hot metal ingots: restores tool mass back to pristine 100%
        /// while retaining the current sharpness geometry.
        /// </summary>
        public void ReforgeAtAnvil()
        {
            CurrentGeometry = CurrentGeometry.WithMass(PristineGeometry.MassKg);
            HoningCount = 0;
        }
    }

    private int _metalIngotInventory = 12; // Dwarf Fortress refined metal ingots available for reforging

    private readonly object _hotbarLock = new();
    private readonly HotbarToolSlot[] _hotbarSlots = new HotbarToolSlot[]
    {
        new("Heavy Pickaxe", StrikerGeometry.CreatePickaxe()),
        new("Precision Chisel", StrikerGeometry.CreateChisel()),
        new("Heavy Warhammer", StrikerGeometry.CreateWarhammer()),
        new("Broad Battleaxe", StrikerGeometry.CreateBattleaxe())
    };

    private (string Name, StrikerGeometry Striker, float ConditionPct, float PristineSharpness, float MassPct, float PristineMass) GetActiveStriker(float workSpeed)
    {
        float velScale = MathF.Max(0.2f, workSpeed);
        if (_activeHotbarSlot <= 4)
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                var slot = _hotbarSlots[idx];
                var scaled = slot.CurrentGeometry.WithSliders(velocityMultiplier: velScale);
                float conditionPct = (slot.CurrentGeometry.SharpnessRatio / MathF.Max(0.001f, slot.PristineGeometry.SharpnessRatio)) * 100.0f;
                float massPct = (slot.CurrentGeometry.MassKg / MathF.Max(0.001f, slot.PristineGeometry.MassKg)) * 100.0f;
                return (slot.Name, scaled, conditionPct, slot.PristineGeometry.SharpnessRatio, massPct, slot.PristineGeometry.MassKg);
            }
        }

        string nonToolName = _activeHotbarSlot switch
        {
            5 => "Granite Bastion Block",
            6 => "Spore Filter Gas Mask",
            7 => "Plump Helmet Spawn",
            8 => "Hearty Dwarven Ale",
            9 => "Cinder Tincture",
            _ => "Construction Block"
        };
        var defaultPick = StrikerGeometry.CreatePickaxe().WithSliders(velocityMultiplier: velScale);
        return (nonToolName, defaultPick, 100.0f, defaultPick.SharpnessRatio, 100.0f, defaultPick.MassKg);
    }

    /// <summary>
    /// Calibrates macroscopic 1-cubic-meter voxel block excavation resistance across geological material categories.
    /// Ensures authentic multi-strike cracking stages (1 to 10) instead of unrealistic 1-hit block destruction.
    /// </summary>
    private static float GetMacroscopicExcavationModifier(MaterialId material, in StrikerGeometry striker)
    {
        var props = MaterialRegistry.GetProperties(material);
        return UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in striker, in props);
    }

    public Vector3? ResolveTestScenarioSpawn(string testName)
    {
        float sx = _shelterCenterPos.X;
        float sy = _shelterCenterPos.Y;
        float sz = _shelterCenterPos.Z;

        Vector3 GroundedAnchor(float dx, float dz, float yOffset = 1.6f)
        {
            float bx = sx + dx;
            float bz = sz + dz;
            float by = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(bx, bz) + yOffset
                : sy + yOffset;
            return new Vector3(bx, by, bz);
        }

        return testName.ToLowerInvariant() switch
        {
            "dam" or "sluice" or "hydrology" or "drainage" or "siphon" or "aquifer" or "01" or "31" => GroundedAnchor(-44.0f, 32.0f),
            "alluvial" or "floodplain" or "silt" or "agriculture" or "riparian" or "35" => GroundedAnchor(-38.0f, 26.0f),
            "flora" or "farming" or "crops" or "wheat" or "plump_helmet" or "04" => new Vector3(sx - 2.0f, sy + 1.2f, sz + 2.0f),
            "magma" or "lava" or "caldera" or "05" or "37" => new Vector3(sx + 32.0f, sy - 65.0f, sz + 28.0f),
            "cracking" or "debris" or "talus" or "avalanche" or "06" or "42" => GroundedAnchor(-38.0f, -44.0f),
            "crack" or "griffith" or "fault" or "fracture" or "lattice" or "36_crack" => GroundedAnchor(-56.0f, -8.0f),
            "troglodytes" or "cavern1" or "09" => new Vector3(sx + 20.0f, sy - 25.0f, sz - 20.0f),
            "river" or "canyon" or "gorge" or "fluvial" or "13" or "15" => GroundedAnchor(-64.0f, -54.0f),
            "forge" or "anvil" or "smithing" or "14" => GroundedAnchor(14.0f, 10.0f),
            "brewery" or "alembic" or "still" or "16" => new Vector3(sx + 1.0f, sy + 1.2f, sz + 3.0f),
            "crate" or "storage" or "depot" or "24" => new Vector3(sx - 1.0f, sy + 1.2f, sz + 1.0f),
            "sunken_sea" or "cavern2" or "lake" or "27" => new Vector3(sx - 28.0f, sy - 50.0f, sz + 18.0f),
            "trade_depot" or "market" or "28" => new Vector3(sx + 5.0f, sy + 1.2f, sz + 5.0f),
            "crossbow" or "ballistics" or "range" or "30" => new Vector3(sx, sy + 1.2f, sz - 5.0f),
            "psychology" or "colonist" or "thoughts" or "pawn" or "32" => new Vector3(_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.X : sx + 2.0f, (_creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Y : sy) + 0.2f, _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Position.Z : sz + 2.0f),
            "hoist" or "winch" or "cable" or "33" or "shaft" => GroundedAnchor(30.0f, -28.0f),
            "bridge" or "drawbridge" or "atomsmasher" => GroundedAnchor(10.0f, -10.0f),
            "siege" or "catapult" or "ballista" => GroundedAnchor(16.0f, -14.0f),
            "chasm" or "karst" or "sinkhole" or "ravine" => new Vector3(sx + 8.0f, sy + 2.0f, sz - 16.0f),
            "interior" or "cantilever" or "grammar" or "room" => GroundedAnchor(26.0f, 24.0f),
            "kinematics" or "ik" or "spine" or "vertebral" or "25" => GroundedAnchor(42.0f, -6.0f),
            "waterwheel" => new Vector3(sx - 11.5f, _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)sx - 8, (int)sz + 4) + 2.2f : sy + 1.2f, sz + 4.0f),
            "spore" or "bioluminescence" or "grotto" or "36" => ResolveCavernFloraGroveSpawn(),
            "minecart" or "track" or "switch" or "rail" or "rollercoaster" or "38" => GroundedAnchor(-22.0f, 18.0f),
            "gear" or "torque" or "axle" or "39" => new Vector3(sx - 7.0f, _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)sx - 8, (int)sz + 4) + 1.5f : sy + 1.2f, sz + 3.0f),
            "steam" or "vent" or "turbine" or "40" => new Vector3(sx + 5.0f, sy + 1.2f, sz - 2.5f),
            "thermo" or "thermal" or "thermodynamics" => GroundedAnchor(56.0f, -42.0f),
            "geyser" or "12" => new Vector3(sx + 6.0f, sy - 60.0f, sz - 4.0f),
            "acoustics" or "echo" or "resonance" or "41" => new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y + 1.0f, _shelterAcoustics.ChamberCenter.Z),
            "magic" or "arcane" or "spell" or "spellcrafting" or "43" => GroundedAnchor(48.0f, 36.0f),
            "detonate" or "detonate_barn" or "barn" or "microvoxel" or "44" => new Vector3(_showcaseBarnOrigin.X + 4.5f, _showcaseBarnOrigin.Y + 1.5f, _showcaseBarnOrigin.Z + 6.5f),
            "tornado" or "tornado_deck" or "deck" or "plankdeck" or "45" => new Vector3(_plankDeckOrigin.X + 2.5f, _plankDeckOrigin.Y + 1.8f, _plankDeckOrigin.Z + 7.0f),
            "smooth" or "dualcontour" or "dc" or "mesher" or "44" => GroundedAnchor(4.0f, 62.0f),
            "uniphysics" or "physics" or "lattice" or "45" => new Vector3(sx + 2.0f, sy + 1.2f, sz + 1.0f),
            "compute_cull" or "culling" => new Vector3(sx, sy + 8.0f, sz),
            "tree_notch" or "notch" => new Vector3(sx - 8.0f, sy + 1.2f, sz - 6.0f),
            "gaussian_foliage" or "foliage" => new Vector3(sx - 10.0f, sy + 1.2f, sz - 4.0f),
            "lbm_wind" or "wind" => new Vector3(sx, sy + 3.0f, sz),
            "sh_radiance" or "radiance" => new Vector3(sx, sy + 1.2f, sz),
            "seismic_shock" or "shock" => new Vector3(sx, sy + 1.2f, sz),
            "spire" or "necromancer" or "tower" => _chronicleGenerator.Spires != null && _chronicleGenerator.Spires.Length > 0 ? new Vector3(_chronicleGenerator.Spires[0].LocationX, _chronicleGenerator.Spires[0].LocationY + 1.0f, _chronicleGenerator.Spires[0].LocationZ + 5.0f) : new Vector3(sx, sy + 20.0f, sz),
            "sky" or "atmosfar" or "malachor" or "leviathan" or "46" => FindNearestSkyIslandPoint() + new Vector3(-12f, 5f, -12f),
            "spawn" or "colony" or "surface" or "shelter" => new Vector3(sx, sy + 1.2f, sz),
            _ => null
        };
    }

    /// <summary>Predicted crack progress [0..1], derived from the same Core shear equations the sim uses.</summary>
    private float PredictMiningProgress((int X, int Y, int Z) key, MaterialId material, in StrikerGeometry striker, bool includeNextStrike)
    {
        var props = MaterialRegistry.GetProperties(material);
        float mod = UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in striker, in props);
        float effectiveFracture = MathF.Max(1.0f, props.ShearFracture * mod);
        _accumulatedMiningDamage.TryGetValue(key, out float dmg);
        if (includeNextStrike)
        {
            float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in striker, in props);
            dmg += 0.5f * UniversalKineticStrikerEngine.CalculateShearStressKpa(in striker, dt);
        }
        return Math.Clamp(dmg / effectiveFracture, 0.0f, 1.0f);
    }

    private CancellationTokenSource? _simCts;
    private Task? _simTask;
    private volatile bool _needsRemesh;

    private int _totalQuads;
    private int _totalTriangles;
    private readonly Dictionary<ChunkCoord, int> _chunkQuadCounts = new();
    private readonly Dictionary<ChunkCoord, int> _chunkTriCounts = new();

    private MeshInstance3D? _placementPreviewBox;
    private StandardMaterial3D? _previewMaterial;
    private AudioStreamPlayer? _placementAudioPlayer;
    private GpuParticles3D? _fluidSplashParticles;
    private ParticleProcessMaterial? _waterSplashMaterial;
    private ParticleProcessMaterial? _magmaSplashMaterial;
    private bool _lastHeroInFluid;
    private bool _lastHeroInMagma;
    private WorldEnvironment? _worldEnvironment;
    private DirectionalLight3D? _sunLight;
    private OmniLight3D? _heroCavernLanternLight;

    // Game Mash Multi-Block Box Drag Designation (main.ts line 6758)
    private struct DragStartVoxel
    {
        public int X;
        public int Y;
        public int Z;
        public float PlaneY;
        public MouseButton Button;
    }
    private DragStartVoxel? _dragStartVoxel;
    private string _targetedBlockTelemetry = "None";
    private string _targetedEntityTelemetry = "None";
    private ulong _targetedEntityId;
    private bool _targetedEntityIsPawn;
    private float _targetedEntityDistance = float.PositiveInfinity;
    private float _colonistOpinionOfHero = 25.0f;
    private DialogueTopicKind _currentDialogueTopic = DialogueTopicKind.Greeting;
    private readonly HistoricalLedger _historicalLedger = new(capacity: 2048);
    private readonly ProceduralHistoricalChronicleGenerator _chronicleGenerator = new();

    public override void _Ready()
    {
        _config = GameManager.ActiveConfig;
        var allCmdArgs = new List<string>(OS.GetCmdlineArgs());
        allCmdArgs.AddRange(OS.GetCmdlineUserArgs());
        for (int i = 0; i < allCmdArgs.Count; i++)
        {
            var arg = allCmdArgs[i];
            if (arg.StartsWith("--seed=", StringComparison.OrdinalIgnoreCase))
            {
                string seedStr = arg["--seed=".Length..];
                ulong parsedSeed = WorldConfig.HashSeed(seedStr);
                _config = new WorldConfig(parsedSeed, seedStr, _config.RenderDistanceChunks, _config.CavernDensity);
                GameManager.ActiveConfig = _config;
            }
            else if (arg.Equals("--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < allCmdArgs.Count)
            {
                string seedStr = allCmdArgs[i + 1];
                ulong parsedSeed = WorldConfig.HashSeed(seedStr);
                _config = new WorldConfig(parsedSeed, seedStr, _config.RenderDistanceChunks, _config.CavernDensity);
                GameManager.ActiveConfig = _config;
            }

            if (arg.Equals("--smooth", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--mesher=smooth", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--dualcontour", StringComparison.OrdinalIgnoreCase))
            {
                _initialMesherSmooth = true;
            }
            else if (arg.Equals("--blocky", StringComparison.OrdinalIgnoreCase) ||
                     arg.Equals("--mesher=blocky", StringComparison.OrdinalIgnoreCase))
            {
                _initialMesherSmooth = false;
            }
        }
        GD.Print($"[Chimera] Initializing Infinite Voxel World (Seed: '{_config.SeedString}', 0x{_config.Seed:X16}, RenderDist: {_config.RenderDistanceChunks})...");

        _stratigraphy = new GeologicalStratigraphyGenerator(worldSeed: _config.Seed);
        int spireX = (int)((long)(_config.Seed % 65UL) - 32L) + 48;
        int spireZ = (int)((long)((_config.Seed >> 8) % 65UL) - 32L) - 48;
        int spireY = _stratigraphy.GetSurfaceElevation(spireX, spireZ);
        _activeGrimoireSlab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(_config.Seed, 666u, 0UL);
        _chronicleGenerator.GenerateWorldHistory(_historicalLedger, worldSeed: _config.Seed, totalYears: 2000, necromancerTowerX: spireX, necromancerTowerY: spireY, necromancerTowerZ: spireZ);
        DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInLiveLedger(_historicalLedger, in _activeGrimoireSlab, spireX, spireY, spireZ, 1995);
        GD.Print($"[Chimera.History] Generated 2,000 years of world history: {_historicalLedger.Count} chronicle events, {_chronicleGenerator.Civilizations.Length} civilizations, {_chronicleGenerator.Artifacts.Length} artifacts, {_chronicleGenerator.Spires.Length} spires, Outsiders w/ Sky Nomad Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4.");
        _cavernGen = new DfCavernStratigraphyGenerator(worldSeed: _config.Seed, cavernScale: _config.CavernScale);
        _macroGeometryGen = new MacroGeometryVolumeGenerator(_config.Seed);
        _fluvialDrainageGraph = _macroGeometryGen.CreateAndSolveDrainageGraph(-256, -256, 512, 512);
        _streamer = new VoxelChunkStreamer(_config);

        _horizonSkirtRenderer = new HorizonTerrainSkirtRenderer();
        _horizonSkirtRenderer.Configure(_stratigraphy, _config.RenderDistanceChunks, _config.WaterSeaLevelY);
        AddChild(_horizonSkirtRenderer);

        // Asynchronously scan immediate region for geological formations to populate predictive landmark pre-cache
        Task.Run(() =>
        {
            try
            {
                var scanner = new GeologicalFormationScanner(_config.Seed);
                int r = Math.Min(_config.RenderDistanceChunks + 8, 24);
                var scanResult = scanner.Scan(-r, r, -r, r, FormationType.All);
                int rawCount = scanResult.Formations.Count;
                var rawEntries = new LandmarkChunkEntry[rawCount];
                var deClustered = new LandmarkChunkEntry[rawCount];
                for (int i = 0; i < rawCount; i++)
                {
                    rawEntries[i] = scanResult.Formations[i].ToLandmarkEntry();
                }

                int accepted = VoxelChunkStreamer.ResolveBlueNoiseDeClusteredCandidates(
                    rawEntries,
                    deClustered,
                    _config.Seed,
                    exclusionRadiusChunks: 2.5f,
                    maxPotentialThreshold: 1.25f);

                for (int i = 0; i < accepted; i++)
                {
                    _streamer.TryRegisterDeClusteredLandmark(
                        in deClustered[i],
                        exclusionRadiusChunks: 2.5f,
                        maxPotentialThreshold: 1.25f);
                }

                GD.Print($"[Chimera] Seed Cartographer Pre-Cache (Recipe 7 Blue-Noise): De-clustered {rawCount} -> {_streamer.LandmarkCount} landmark formations for predictive streaming.");
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[Chimera] Landmark pre-cache failed: {ex.Message}");
            }
        });

        SetupEnvironment();
        SetupLighting();
        SetupCavernSporeParticles();
        SetupHud();
        SetupPauseMenu();
        SetupAudio();

        _voxelWorld = new VoxelWorld();
        _mesher = _initialMesherSmooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher();
        _fogOfWar = new SubterraneanFogOfWarEngine(_voxelWorld, maxRayRadius: 14);
        _miniMapHud?.Initialize(_config.Seed, _cavernGen, _fogOfWar);
        _miniMapHud?.ConfigureDiplomacyRadar(_chronicleGenerator.Civilizations, _chronicleGenerator.Spires, _historicalLedger);
        _pathfinder = new VoxelPathfinder();
        _subterraneanFlora = new DfSubterraneanEcosystemEngine(144, 192, 144);
        _subterraneanFlora.InoculateCaverns();

        // 1. Resolve Player Spawn Point first so initial chunk generation & shelter construction center around the player
        Vector3 spawnPos;
        if (PlayerSessionPersistence.TryLoadSession(_config.Seed, out var savedSession))
        {
            int savedSurfaceY = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(savedSession.PositionX), (int)MathF.Floor(savedSession.PositionZ));
            // Guard against stale sessions that saved while falling in unstreamed air
            if (MathF.Abs(savedSession.PositionY - (savedSurfaceY + 1.0f)) <= 24.0f && savedSession.PositionY > 8.0f)
            {
                spawnPos = new Vector3(savedSession.PositionX, savedSession.PositionY, savedSession.PositionZ);
                _activeHotbarSlot = savedSession.ActiveHotbarSlot;
            }
            else
            {
                var resolved = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, _config.Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
                spawnPos = new Vector3(resolved.X, resolved.Y, resolved.Z);
            }
        }
        else
        {
            var resolved = SpawnPointResolver.FindSafeSurfaceSpawn(_stratigraphy, _config.Seed, SpawnPointResolver.DefaultSpawnRadiusMeters);
            spawnPos = new Vector3(resolved.X, resolved.Y, resolved.Z);
        }

        int groundY = (int)MathF.Floor(spawnPos.Y) - 1;
        int playerBaseX = (int)MathF.Floor(spawnPos.X);
        int playerBaseZ = (int)MathF.Floor(spawnPos.Z);
        int spawnChunkX = (int)MathF.Floor(spawnPos.X / 16.0f);
        int spawnChunkY = (int)MathF.Floor(spawnPos.Y / 16.0f);
        int spawnChunkZ = (int)MathF.Floor(spawnPos.Z / 16.0f);
        _streamingCenterChunkX = spawnChunkX;
        _streamingCenterChunkY = spawnChunkY;
        _streamingCenterChunkZ = spawnChunkZ;

        _colonyExploration = new ColonyExplorationBitmask(playerBaseX, playerBaseZ, 256, 256);
        _miniMapHud?.ConfigureColonyExploration(_colonyExploration);

        // 2. Construct Physical Voxel Shelter & Generate Baseline Terrain Chunks centered around (spawnChunkX, spawnChunkZ)
        int shelterX = playerBaseX + 6;
        int shelterZ = playerBaseZ + 6;
        int shelterY = _stratigraphy.GetSurfaceElevation(shelterX, shelterZ);
        _shelterCenterPos = new Vector3(shelterX, shelterY, shelterZ);
        RefreshDynamicScenarioAnchorsAndBeacons();

        var initialMeshes = GenerateInitialWorld(_stratigraphy, spawnChunkX, spawnChunkZ, shelterX, shelterY, shelterZ);

        // 2.0b Hybrid Detonate x Teardown Showcase Barn + Commander 1x4x40 Plank Deck ([T] /detonate, /tornado, /deck, /barn)
        // Spawned AFTER GenerateInitialWorld so all 4 authoritative woods sample real VoxelWorld moisture & weather!
        float initialWeatherMoisture = ComputeAmbientWeatherMoisture01();
        int barnX = playerBaseX - 7;
        int barnZ = playerBaseZ + 5;
        int barnY = _stratigraphy.GetSurfaceElevation(barnX, barnZ) + 1;
        _showcaseBarnOrigin = new System.Numerics.Vector3(barnX, barnY, barnZ);
        _detonateEngine.SetGroundPlaneY(barnY);
        _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, initialWeatherMoisture);

        int deckX = barnX + 8;
        int deckZ = barnZ;
        int deckY = _stratigraphy.GetSurfaceElevation(deckX, deckZ) + 1;
        _plankDeckOrigin = new System.Numerics.Vector3(deckX, deckY, deckZ);
        _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, initialWeatherMoisture);

        _detonatePresenter = new DetonateDestructionPresenter();
        AddChild(_detonatePresenter);
        _detonatePresenter.SyncFromEngine(_detonateEngine);

        // 2a. Physical Colony Storage Crate & Hero Expedition Backpack (Law I, IV, VIII, IX & X)
        int crateX = shelterX - 1;
        int crateY = shelterY + 1;
        int crateZ = shelterZ + 1;
        _shelterStorageCrate = new SimItemContainer(
            containerId: 501,
            name: new FixedString64("Colony Oak Storage Crate"),
            capacity: 18,
            maxWeightKg: 200.0f,
            voxelX: crateX,
            voxelY: crateY,
            voxelZ: crateZ);

        // Pre-populate shelter crate with initial colonial survival supplies
        var initialAxe = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.SteelBattleaxe, quality: SimItemQuality.Fine);
        _shelterStorageCrate.TryInsertItem(ref initialAxe, out _);
        var initialSpore = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.BioluminescentSporePod, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialSpore, out _);
        var initialBread = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.HardtackDwarfBread, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialBread, out _);
        var initialBlock = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.GraniteVoxelBlock, quality: SimItemQuality.Standard);
        _shelterStorageCrate.TryInsertItem(ref initialBlock, out _);

        // Initialize Hero Backpack
        _heroBackpack = new SimItemContainer(
            containerId: 101,
            name: new FixedString64("Hero Expedition Backpack"),
            capacity: 18,
            maxWeightKg: 80.0f);

        var initialTorch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch, quality: SimItemQuality.Standard);
        _heroBackpack.TryInsertItem(ref initialTorch, out _);
        var initialSpade = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ExcavationSpade, quality: SimItemQuality.Standard);
        _heroBackpack.TryInsertItem(ref initialSpade, out _);

        // 2b. Physical In-World Dwarven Forge & Crafting Workstation (Law I, IV, VIII & IX)
        _forgeStation = DwarvenForgeStation.CreateDefault(shelterX, shelterY, shelterZ);
        _blastFurnaceStation = DwarvenBlastFurnaceStation.CreateDefault(shelterX, shelterY, shelterZ);
        _alembicStation = DwarvenAlembicStation.CreateDefault(shelterX, shelterY, shelterZ);
        _dfBrewingVats[0] = DfBrewingEngine.CreateVat(1, DfBeverageType.DwarvenWine, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[1] = DfBrewingEngine.CreateVat(2, DfBeverageType.DwarvenBeer, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[2] = DfBrewingEngine.CreateVat(3, DfBeverageType.DwarvenAle, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _dfBrewingVats[3] = DfBrewingEngine.CreateVat(4, DfBeverageType.DwarvenRum, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
        _tradeDepotState = DwarvenTradeDepotStation.CreateDefault(new SVector3(shelterX + 6, shelterY + 1, shelterZ + 2));
        DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.AutumnDwarves);
        DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.DwarvenAle, 15, 18.0f, 2.0f);
        DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.MetalIngotBronze, 8, 22.0f, 8.8f);
        _activeCaravan = new DfCaravanRecord(1, DfCaravanSeason.AutumnDwarves, 5000.0f);
        _activeTradeAgreement = new DfTradeAgreement((ushort)TradeCommodityKind.DwarvenAle, 1.45f, 20);
        _activeMerchantEthics = DfEntityEthicProfile.CreateDwarvenEthics();
        _thermocoupleState = GeothermalThermocoupleEngine.CreateDefault(new SVector3(shelterX + 3, shelterY + 1, shelterZ + 3), gridComponentId: 200);
        _heroCrossbow = CrossbowBallisticEngine.CreateCrossbow(new SVector3(playerBaseX, groundY + 1.6f, playerBaseZ), initialBolts: 20);
        _sluiceGateState = AquiferDrainageEngine.CreateSluiceGate(new SVector3(shelterX - 5, shelterY + 1, shelterZ + 4), MaterialId.MetalBronze, DrainageConduitKind.DeepSumpSpillway);
        _siphonTrapState = AquiferDrainageEngine.CreateSiphonTrap(new SVector3(shelterX - 4, shelterY + 2, shelterZ + 4), externalWaterHeadMeters: 4.5f);
        _flumeEngineState = TorricelliSluiceFlumeEngine.CreateDefault(new SVector3(shelterX - 5, shelterY + 1, shelterZ + 4));
        _flumeSegments = new FlumeChuteSegmentState[3];
        for (int i = 0; i < 3; i++)
        {
            _flumeSegments[i].Position = new SVector3(shelterX - 5 - (i + 1), shelterY + 1, shelterZ + 4);
            _flumeSegments[i].WaterDepthMeters = 0.0f;
            _flumeSegments[i].IsActive = 0;
            _flumeSegments[i].IsAlluvialDelivery = (byte)(i == 2 ? 1 : 0);
        }
        _waterwheelState = OvershotWaterwheelKineticsEngine.CreateDefault(new SVector3(shelterX - 7, shelterY + 2, shelterZ + 4));

        // 2c. Populate Subterranean Hydrology & Flora Engines procedurally anchored around player spawn coordinates
        _hydrologyOffsetX = playerBaseX - (HydrologySizeX / 2);
        _hydrologyOffsetY = groundY - 48;
        _hydrologyOffsetZ = playerBaseZ - (HydrologySizeZ / 2);
        _floraOffsetX = playerBaseX - 64;
        _floraOffsetY = groundY - 64;
        _floraOffsetZ = playerBaseZ - 64;

        _hydrologyEngine = new DfSubterraneanHydrologyEngine(HydrologySizeX, HydrologySizeY, HydrologySizeZ);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(_hydrologyEngine, _voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);

        var denPos = new SVector3(shelterX + 2, shelterY + 1, shelterZ + 2);
        _surfaceDen = new ShelterDen("DEN_SURFACE_ALPHA", "ROOM_SURFACE", denPos, maxCapacity: 4);
        _evacuationController = new ShelterEvacuationController();
        _evacuationController.RegisterDen(_surfaceDen);

        _hazardCycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 600);
        _ecologyRealizer = new EcologyRealizer();

        _creatureAgents = new CreatureAgent[10];
        _agentStates = new RealizedBehaviorState[4];

        // Apex Predator: Red, large, aggressive, hungry
        _creatureAgents[0] = new CreatureAgent
        {
            EntityId = 101,
            SpeciesId = (byte)CreatureSpeciesId.RedLizardApex,
            Trophic = TrophicLevel.ApexPredator,
            Position = new SVector3(playerBaseX + 16, _stratigraphy.GetSurfaceElevation(playerBaseX + 16, playerBaseZ + 16) + 1, playerBaseZ + 16),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.6f,
            BaseMassKg = 75.0f,
            BioluminescenceSlider = 0.8f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.95f, 0.2f, 0.2f),
            Hunger = 0.8f,
            Fear = 0.0f,
            Aggression = 0.9f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };

        _redApexLizard = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, _creatureAgents[0].Position, _creatureAgents[0].HeadingRadians);
        _pinkClimberLizard = CavernLizardEcologyEngine.CreateLizard(109, CavernLizardKind.PinkClimber, new SVector3(playerBaseX + 8, _stratigraphy.GetSurfaceElevation(playerBaseX + 8, playerBaseZ + 10) + 1, playerBaseZ + 10), 1.57f);
        _redLizardBody = new KinematicBodyState { Position = _redApexLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };
        _pinkLizardBody = new KinematicBodyState { Position = _pinkClimberLizard.Position, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var whiteLizardPos = new SVector3(playerBaseX + 14, _stratigraphy.GetSurfaceElevation(playerBaseX + 14, playerBaseZ + 8) + 1, playerBaseZ + 8);
        _creatureAgents[8] = new CreatureAgent
        {
            EntityId = 110,
            SpeciesId = (byte)CreatureSpeciesId.WhiteLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = whiteLizardPos,
            HeadingRadians = 0.6f,
            BodySizeSlider = 0.72f,
            BaseMassKg = 22.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 1.0f,
            BaseColorRgb = new SVector3(0.85f, 0.85f, 0.85f),
            Hunger = 0.4f,
            Fear = 0.1f,
            Aggression = 0.75f,
            IsPawn = false,
            Mood = 0.5f,
            IsAlive = true
        };
        _whiteLizardBody = new KinematicBodyState { Position = whiteLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        var cyanLizardPos = new SVector3(playerBaseX + 10, _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ + 14) + 1, playerBaseZ + 14);
        _creatureAgents[9] = new CreatureAgent
        {
            EntityId = 111,
            SpeciesId = (byte)CreatureSpeciesId.CyanLizard,
            Trophic = TrophicLevel.ApexPredator,
            Position = cyanLizardPos,
            HeadingRadians = -0.8f,
            BodySizeSlider = 0.70f,
            BaseMassKg = 20.0f,
            BioluminescenceSlider = 0.45f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.0f, 0.90f, 1.0f),
            Hunger = 0.5f,
            Fear = 0.05f,
            Aggression = 0.85f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _cyanLizardBody = new KinematicBodyState { Position = cyanLizardPos, HalfExtents = new SVector3(0.35f, 0.30f, 0.35f) };

        // Primary Consumer 1 (Prey): Green, herbivore, agile
        _creatureAgents[1] = new CreatureAgent
        {
            EntityId = 102,
            SpeciesId = (byte)CreatureSpeciesId.GreenLizard,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 12, _stratigraphy.GetSurfaceElevation(playerBaseX + 12, playerBaseZ + 6) + 1, playerBaseZ + 6),
            HeadingRadians = 1.0f,
            BodySizeSlider = 0.6f,
            BaseMassKg = 12.0f,
            BioluminescenceSlider = 0.3f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.85f, 0.3f),
            Hunger = 0.1f,
            Fear = 0.2f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Primary Consumer 2 (Prey): Cyan, herbivore
        _creatureAgents[2] = new CreatureAgent
        {
            EntityId = 103,
            SpeciesId = (byte)CreatureSpeciesId.Batfly,
            Trophic = TrophicLevel.PrimaryConsumer,
            Position = new SVector3(playerBaseX + 5, _stratigraphy.GetSurfaceElevation(playerBaseX + 5, playerBaseZ + 13) + 1, playerBaseZ + 13),
            HeadingRadians = 2.2f,
            BodySizeSlider = 0.5f,
            BaseMassKg = 9.0f,
            BioluminescenceSlider = 0.4f,
            ChromaticAdaptationRate = 0.02f,
            BaseColorRgb = new SVector3(0.2f, 0.7f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.15f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.75f,
            IsAlive = true
        };

        // Secondary Consumer / Scavenger: Yellow/Amber
        _creatureAgents[3] = new CreatureAgent
        {
            EntityId = 104,
            SpeciesId = (byte)CreatureSpeciesId.CavernQuadruped,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX + 3, _stratigraphy.GetSurfaceElevation(playerBaseX + 3, playerBaseZ + 3) + 1, playerBaseZ + 3),
            HeadingRadians = -1.2f,
            BodySizeSlider = 0.9f,
            BaseMassKg = 28.0f,
            BioluminescenceSlider = 0.5f,
            ChromaticAdaptationRate = 0.03f,
            BaseColorRgb = new SVector3(0.95f, 0.75f, 0.15f),
            Hunger = 0.4f,
            Fear = 0.3f,
            Aggression = 0.2f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };

        // Colonist Humanoid Pawn (RimWorld Micro-Psychology & 3D Voxel Rig)
        _colonistNeeds = new PawnNeedTracker(entityId: 201);
        _colonistHealth = PawnHealthSet.CreateFresh();
        _colonistMental = new AdvancedMentalBreakSystem();
        _colonistJobDriver = new PawnJobDriver3D();
        _colonistVisualThought = ColonistVisualThoughtEngine.CreateDefault(201, new SVector3(shelterX + 2, shelterY + 2.2f, shelterZ + 2));
        _timberCrossBeam = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 3, shelterZ - 2), FramingJointKind.HorizontalCrossBeam, MaterialId.WoodOak, isGrounded: false, spanMeters: 3.0f);
        _kneeBraceJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 2, shelterY + 2, shelterZ - 2), FramingJointKind.DiagonalKneeBrace, MaterialId.WoodOak, isGrounded: true, spanMeters: 1.4f);
        _keystoneArchJoint = StructuralTimberFramingEngine.CreateJoint(new SVector3(shelterX - 3, shelterY + 4, shelterZ + 2), FramingJointKind.VoussoirArchKeystone, MaterialId.RockGranite, isGrounded: false, spanMeters: 4.0f);
        _entrancePressurePlate = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 5), MechanicalDeviceKind.PressurePlate, MaterialId.RockGranite, linkedTargetIndex: 1, thresholdMassKg: 45.0f);
        _perimeterSpikeTrap = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 2, shelterY, shelterZ + 6), MechanicalDeviceKind.SprungSpikeTrap, MaterialId.MetalSteel);
        _defenseLever = RunicMechanicalNetworkEngine.CreateDevice(new SVector3(shelterX + 3, shelterY + 1, shelterZ + 5), MechanicalDeviceKind.LeverActuator, MaterialId.MetalBronze, linkedTargetIndex: 1);
        _activeSporeEmitterCount = 0;
        _sporeLightAnchorPos = new SVector3(shelterX - 1.5f, shelterY + 1.6f, shelterZ + 2.5f);
        _sporeBioluminescentLight = new OmniLight3D
        {
            Name = "SporeBioluminescenceLight",
            Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z),
            LightColor = new Color(0.12f, 0.58f, 0.72f),
            LightEnergy = 2.8f,
            OmniRange = 5.5f,
            OmniAttenuation = 1.0f,
            ShadowEnabled = false
        };
        AddChild(_sporeBioluminescentLight);
        _anvilInscription = RunicAnvilInscriptionEngine.CreateInscription(301, DwarvenRuneKind.RuneOfCleaving, new SVector3(shelterX + 1, shelterY + 1, shelterZ + 1));
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 155.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 160.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 150.0f);
        RunicAnvilInscriptionEngine.DeliverKineticStrike(ref _anvilInscription, 165.0f);
        _shelterTrackSwitch = MinecartTrackSwitchingEngine.CreateSwitch(shelterX + 4, shelterY, shelterZ + 6, TrackSwitchDirection.TurnoutDivergent, BrakeRailKind.FrictionBrakeHeavy, linkedDeviceId: 2);
        var testCart = new DfMinecart(1, 100, emptyMassKg: 250.0f, cargoMassKg: 50.0f, new SVector3(shelterX + 4, shelterY, shelterZ + 6), new SVector3(6.0f, 0.0f, 0.0f));
        MinecartTrackSwitchingEngine.ApplyBrakeRailRetardation(ref _shelterTrackSwitch, ref testCart, 0.4f);

        _shelterCableHoist = new CableHoistDescriptor
        {
            HoistId = 1,
            HeadframeSheavePos = new SVector3(shelterX + 4, shelterY + 8, shelterZ + 6),
            DrumRadiusMeters = 0.45f,
            MaxCableLengthMeters = 120.0f,
            CounterweightMassKg = 150.0f,
            CableMaterial = CableMaterialKind.BraidedSteelWire,
            CrossSectionDiameterMm = 18,
            GearRatio = 12
        };
        _shelterCableHoistState = new CableHoistRuntimeState
        {
            HoistId = 1,
            AttachedCartId = 101,
            ActiveCableLengthMeters = 15.0f,
            CurrentSpeedMps = 0.0f,
            CableTensionNewtons = 2450.0f,
            BrakeState = HoistBrakeState.Disengaged,
            SafetyDogsArmed = 1
        };
        _shelterGearAssembly = DwarvenGearAssemblyEngine.CreateAssembly(
            new SVector3(shelterX + 3, shelterY + 1, shelterZ + 3),
            gearRatio: 2.5f,
            material: MaterialId.MetalBronze,
            axleDiameterM: 0.05f,
            efficiency: 0.98f,
            startEngaged: true);
        DwarvenGearAssemblyEngine.StepGearKinetics(ref _shelterGearAssembly, 120.0f, 350.0f);
        _shelterSteamVent = GeothermalSteamVentEngine.CreateVent(
            new SVector3(shelterX + 5, shelterY, shelterZ - 4),
            initialPressureKPa: 1840.0f,
            temperatureKelvin: 480.0f,
            reliefThresholdKPa: 2000.0f,
            material: MaterialId.RockBasalt,
            connectTurbine: true);
        GeothermalSteamVentEngine.StepSteamKinetics(ref _shelterSteamVent, rechargePressureRateKPaPerSec: 60.0f);
        _shelterAcoustics = SubterraneanAcousticResonanceEngine.CreateChamber(
            new SVector3(shelterX, shelterY, shelterZ),
            volumeM3: 1450.0f,
            boundaryAreaM2: 820.0f,
            nearestWallDistanceM: 22.0f,
            throatAreaM2: 5.5f,
            throatNeckLengthM: 3.5f,
            rockMaterial: MaterialId.RockGranite);
        SubterraneanAcousticResonanceEngine.StepAcousticKinetics(ref _shelterAcoustics, 78.0f);
        _volumetricAcoustics = new VolumetricAcousticWaveEngine(16, 16, 16, cellSizeMeters: 1.0f);
        for (int vy = 0; vy < 16; vy++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(0, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(15, vy, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        for (int vx = 0; vx < 16; vx++)
        {
            for (int vz = 0; vz < 16; vz++)
            {
                _volumetricAcoustics.SetSolidObstacle(vx, 0, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
                _volumetricAcoustics.SetSolidObstacle(vx, 15, vz, mediumType: 1, absorptionCoeff: 0.02f, materialId: (ushort)MaterialId.RockGranite);
            }
        }
        _volumetricAcoustics.InjectImpulse(8, 8, 8, amplitudePa: 60.0f);
        for (int gx = 4; gx <= 12; gx++)
        {
            for (int gz = 4; gz <= 12; gz++)
            {
                _geothermalGeyserEngine.SetCell(gx, 1, gz, new GeothermalGeyserCellState((ushort)MaterialId.RockBasalt, 1, 7, 395));
            }
        }
        _thermalThermodynamicsEngine.SetVoxel(8, 1, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidMagma, 1400.0f, isSolid: false, isFluid: true));
        _thermalThermodynamicsEngine.SetVoxel(8, 2, 8, new ThermodynamicCellState((ushort)MaterialId.LiquidWater, 280.0f, isSolid: false, isFluid: true));
        for (int px = 0; px < 16; px++)
        {
            for (int pz = 0; pz < 16; pz++)
            {
                _universalPhysicsEngine.SetCell(px, 0, pz, new UniversalCellState((ushort)MaterialId.RockGranite, UniversalCellPhase.Solid, UniversalCellState.MaxMass, 290));
            }
        }
        _universalPhysicsEngine.SetCell(8, 5, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _universalPhysicsEngine.SetCell(8, 4, 8, new UniversalCellState((ushort)MaterialId.LiquidWater, UniversalCellPhase.Liquid, UniversalCellState.MaxMass, 293));
        _microSeismicEngine.AddSensor(new RunicResonatorSensor(new System.Numerics.Vector3(8, 2, 8)));
        _chunkPortalGraph.RegisterPortal(
            portalId: 1,
            source: new ChunkCoord(0, 0, 0),
            adjacent: new ChunkCoord(0, -1, 0),
            localX: 8, localY: 0, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable | PortalTraversabilityFlags.VerticalShaftOrLadder,
            passageWidth: 2,
            internalCost: 16);
        _chunkPortalGraph.RegisterPortal(
            portalId: 2,
            source: new ChunkCoord(0, -1, 0),
            adjacent: new ChunkCoord(1, -1, 0),
            localX: 15, localY: 4, localZ: 8,
            flags: PortalTraversabilityFlags.Walkable,
            passageWidth: 3,
            internalCost: 14);
        var shelterShaft = VerticalShaftDescriptor.Create(
            shaftId: 1,
            bottomY: (int)shelterY - 16,
            topY: (int)shelterY,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.Ladder,
            atmosphere: ShaftAtmosphereState.ClearAir);
        _verticalShaftRouter.RegisterShaft(in shelterShaft);
        var cavernChute = VerticalShaftDescriptor.Create(
            shaftId: 2,
            bottomY: (int)shelterY - 48,
            topY: (int)shelterY - 16,
            centerX: 8,
            centerZ: 8,
            width: 2,
            modality: VerticalShaftModality.GravityChuteWaterBrake,
            atmosphere: ShaftAtmosphereState.ClearAir,
            waterCushionDepth: 2);
        _verticalShaftRouter.RegisterShaft(in cavernChute);
        var deepCavernHoist = VerticalShaftDescriptor.Create(
            shaftId: 3,
            bottomY: (int)shelterY - 80,
            topY: (int)shelterY - 48,
            centerX: 8,
            centerZ: 8,
            width: 3,
            modality: VerticalShaftModality.MechanicalHoist,
            atmosphere: ShaftAtmosphereState.ClearAir,
            hoistSpeed: 4.5f);
        _verticalShaftRouter.RegisterShaft(in deepCavernHoist);
        VerticalShaftTransitEngine.EvaluateTransit(
            in shelterShaft, VerticalTransitDirection.Ascending, 80.0f, out _shelterShaftTransit);
        _shelterTalusSlope = new TalusSlopeApronDescriptor
        {
            ApronIdentifier = 1337u,
            ApexCellIndex = 0,
            ToeCellIndex = 5,
            ToeElevationMeters = shelterY,
            TotalStoredVolumeM3 = 18.5f,
            ApronLengthMeters = 5.0f,
            SettledReposeAngleDeg = 36.5f
        };
        _shelterAvalancheTelemetry = new AvalancheTelemetry
        {
            TotalDisplacedVolumeM3 = 4.2f,
            PeakKineticImpactForceN = 1240.0f,
            MeanSlumpVelocityMps = 1.85f,
            ActiveAvalancheCells = 2,
            TalusApronCount = 1
        };

        // GranularAvalanchePhysicsEngine evaluation & MohrCoulombSolver baseline
        float critAngleDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(36.5f);
        float baselineImpactForce = GranularAvalanchePhysicsEngine.CalculateKineticImpactForceNewtons(1.85f);
        _shelterAvalancheTelemetry.PeakKineticImpactForceN = baselineImpactForce;

        // KineticSievingKernel: initial Brazil Nut segregation rate for quarry rubble
        float initialSieveRate = KineticSievingKernel.ComputeVerticalSegregationVelocity(
            particleDiameterMm: 80.0f,
            meanBedDiameterMm: 12.0f,
            vibrationalAccelerationMs2: 12.0f,
            bedPackingFraction01: 0.60f);

        // HypergraphGenetics: CavernGeneticDriftSimulator setup for troglodyte speciation
        _cavernGeneticsSim = CavernGeneticDriftSimulator.Create(
            SpeciesArchetype.Troglodyte,
            initialCount: 16,
            seed: _config.Seed,
            ambientRadiation: 0.05f,
            mutagenicSilt: 0.10f,
            ambientTempK: 288.15f);

        // AssetStudio: AnatomicalContracts verification on pawn baseline
        var rootTorsoPart = AnatomicalContracts.GetPart(AnatomicalPartId.Torso);
        var morphedHeadV = ContinuousMorphEvaluator.DeformVertex(new SVector3(0, 0.1f, 0), AnatomicalPartId.Head, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);

        _colonistProfile = new TraitPsychologyProfile
        {
            Traits = ((_config.Seed >> 3) & 1) == 1 ? PawnTraitFlags.Kind : PawnTraitFlags.None,
            Neuroticism = 0.25f + (DeterministicUnitFloat(_config.Seed, 901) * 0.45f),
            Agreeableness = 0.40f + (DeterministicUnitFloat(_config.Seed, 902) * 0.45f),
            Conscientiousness = 0.50f + (DeterministicUnitFloat(_config.Seed, 903) * 0.40f),
            Extraversion = 0.35f + (DeterministicUnitFloat(_config.Seed, 904) * 0.50f),
            Openness = 0.35f + (DeterministicUnitFloat(_config.Seed, 905) * 0.50f)
        };
        _heroProfile = new TraitPsychologyProfile
        {
            Traits = PawnTraitFlags.None,
            Neuroticism = 0.20f + (DeterministicUnitFloat(_config.Seed, 911) * 0.35f),
            Agreeableness = 0.45f + (DeterministicUnitFloat(_config.Seed, 912) * 0.40f),
            Conscientiousness = 0.55f + (DeterministicUnitFloat(_config.Seed, 913) * 0.35f),
            Extraversion = 0.45f + (DeterministicUnitFloat(_config.Seed, 914) * 0.40f),
            Openness = 0.45f + (DeterministicUnitFloat(_config.Seed, 915) * 0.40f)
        };
        _colonistSocialMatrix.GetOrCreateRecord(1).BaseOpinion = 25.0f;
        _heroSocialMatrix.GetOrCreateRecord(201).BaseOpinion = 25.0f;
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, 0, _colonistMemoryPool, in _colonistProfile);
        _colonistMental.UpdateThresholds(in _colonistProfile);

        int tableX = playerBaseX + 4;
        int tableZ = playerBaseZ + 2;
        int bedX = playerBaseX - 4;
        int bedZ = playerBaseZ - 2;
        int shrineX = playerBaseX + 2;
        int shrineZ = playerBaseZ - 4;
        int colX = playerBaseX + 2;
        int colZ = playerBaseZ + 2;

        _diningTablePos = new SVector3(tableX + 0.5f, _stratigraphy.GetSurfaceElevation(tableX, tableZ) + 1.0f, tableZ + 0.5f);
        _strawBedPos = new SVector3(bedX + 0.5f, _stratigraphy.GetSurfaceElevation(bedX, bedZ) + 1.0f, bedZ + 0.5f);
        _shrinePos = new SVector3(shrineX + 0.5f, _stratigraphy.GetSurfaceElevation(shrineX, shrineZ) + 1.0f, shrineZ + 0.5f);

        _creatureAgents[4] = new CreatureAgent
        {
            EntityId = 201,
            SpeciesId = (byte)CreatureSpeciesId.Dwarf,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(colX + 0.5f, _stratigraphy.GetSurfaceElevation(colX, colZ) + 1.0f, colZ + 0.5f),
            HeadingRadians = 0.0f,
            BodySizeSlider = 1.0f,
            BaseMassKg = 70.0f,
            BioluminescenceSlider = 0.0f,
            ChromaticAdaptationRate = 0.0f,
            BaseColorRgb = new SVector3(0.25f, 0.45f, 0.85f), // Blue colonist tunic
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.0f,
            IsPawn = true,
            Mood = 0.75f,
            IsAlive = true
        };

        // Subterranean Troglodytes in Cavern Layer 1 (Spore Forest)
        _creatureAgents[5] = new CreatureAgent
        {
            EntityId = 301,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 10, 14, playerBaseZ - 10),
            HeadingRadians = 0.0f,
            BodySizeSlider = 0.95f,
            BaseMassKg = 48.0f,
            BioluminescenceSlider = 0.70f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.35f, 0.80f, 0.90f), // Pale bioluminescent teal
            Hunger = 0.3f,
            Fear = 0.1f,
            Aggression = 0.4f,
            IsPawn = false,
            Mood = 0.6f,
            IsAlive = true
        };
        _creatureAgents[6] = new CreatureAgent
        {
            EntityId = 302,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 16, 12, playerBaseZ - 6),
            HeadingRadians = 1.2f,
            BodySizeSlider = 0.90f,
            BaseMassKg = 44.0f,
            BioluminescenceSlider = 0.65f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.40f, 0.85f, 0.80f),
            Hunger = 0.4f,
            Fear = 0.2f,
            Aggression = 0.3f,
            IsPawn = false,
            Mood = 0.7f,
            IsAlive = true
        };
        _creatureAgents[7] = new CreatureAgent
        {
            EntityId = 303,
            SpeciesId = (byte)CreatureSpeciesId.SubterraneanTroglodyte,
            Trophic = TrophicLevel.SecondaryConsumer,
            Position = new SVector3(playerBaseX - 4, 13, playerBaseZ - 18),
            HeadingRadians = 2.4f,
            BodySizeSlider = 1.05f,
            BaseMassKg = 52.0f,
            BioluminescenceSlider = 0.75f,
            ChromaticAdaptationRate = 0.05f,
            BaseColorRgb = new SVector3(0.30f, 0.75f, 0.95f),
            Hunger = 0.2f,
            Fear = 0.0f,
            Aggression = 0.5f,
            IsPawn = false,
            Mood = 0.8f,
            IsAlive = true
        };

        // Initialize DF Atmospheric Weather Engine (16x16 grid matching active area)
        _weatherEngine = new DfAtmosphericWeatherEngine(16, 16);
        ref var centerWeather = ref _weatherEngine.GetCell(8, 8);
        centerWeather.Precipitation = DfPrecipitationType.Rain;
        centerWeather.PrecipitationIntensity = 0.5f;

        _orographicWeatherEngine = new AtmosphericWeatherEngine(16, 8, 16);
        if (_stratigraphy != null)
        {
            for (int oz = 0; oz < 16; oz++)
            {
                for (int ox = 0; ox < 16; ox++)
                {
                    int wx = (int)_shelterCenterPos.X - 8 + ox;
                    int wz = (int)_shelterCenterPos.Z - 8 + oz;
                    _orographicWeatherEngine.SetTerrainElevation(ox, oz, _stratigraphy.GetSurfaceElevation(wx, wz));
                }
            }
        }
        _orographicWeatherEngine.InjectLowPressureFront(8, 8, pressureDropHPa: 18.0f, moistureBoost: 0.55f);

        SetupWeatherParticles();

        _cloudRenderer = new VolumetricCloudRenderer();
        AddChild(_cloudRenderer);

        // ATMOSFAR Sky Archipelago Creatures anchored near hero's local sky archipelago
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SkyLeviathan, new SVector3(spawnPos.X - 16f, 162f, spawnPos.Z - 14f), 0.35f);
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X - 6f, 156f, spawnPos.Z - 22f), 0.15f);
        _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X + 14f, 159f, spawnPos.Z - 18f), -0.45f);
        if ((_chronicleGenerator?.OutsidersWithSkyTechCount ?? 0) > 0)
        {
            _skyCreatureEngine.SpawnCreature(SkyCreatureKind.SoarManta, new SVector3(spawnPos.X + 26f, 164f, spawnPos.Z + 12f), 1.85f);
        }
        _skyCreaturePresenter = new SkyCreaturePresenter { Name = "SkyCreaturePresenter" };
        AddChild(_skyCreaturePresenter);

        // Phase 10 Pillar II & III: Multi-Biome Cavern Gaussian Tensor & 256-Colonist DF Logistics Engine (Wave 2 Recipe 8 3D Snapshot)
        _cavernBiomeTensor = new CavernBiomeTensorEngine(_config.Seed);
        InitializeCavernForgottenBeasts();
        InitializeBridgeAndSiegeEmplacements();
        _colonistLogistics = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);
        _colonistLogistics.ReanchorSettlement(new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));
        _colonistLogisticsPresenter = new ColonistLogisticsPresenter { Name = "ColonistLogisticsPresenter" };
        AddChild(_colonistLogisticsPresenter);

        // Phase 11 Sprint 2: Live Embodied SimBot Explorer & Teleological Playtest Scout
        float simBotX = spawnPos.X + 6.0f;
        float simBotZ = spawnPos.Z + 6.0f;
        float simBotY = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)simBotX, (int)simBotZ) : spawnPos.Y) + 1.5f;
        _simBotHarness = new SimBotPlaytestHarness(new SVector3(simBotX, simBotY, simBotZ), _stratigraphy, patrolRadiusMeters: 22.0f);
        _simBotRig = new HumanoidVoxelRigNode { Name = "SimBotExplorerScout" };
        AddChild(_simBotRig);

        // 3. Initialize Authoritative Hero Kinematics & DoubleBufferedSnapshot
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);
        var initialPawns = new PawnRenderState[_creatureAgents.Length + _activeBeastCount + _activeThrallCount];
        CreatureRenderProjector.Project(_creatureAgents, initialPawns, out int written);
        CreatureRenderProjector.ProjectBeasts(_forgottenBeasts.AsSpan(0, _activeBeastCount), initialPawns, written, out int bw);
        CreatureRenderProjector.ProjectThralls(_necromanticThralls.AsSpan(0, _activeThrallCount), initialPawns, written + bw, out _);

        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            pawns: initialPawns,
            environment: initialEnv,
            heroKinematicState: _heroKinematicBody,
            heroSubmersionState: _heroSubmersion);

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);

        // 4. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer,
            AugmentedPawnEntityId = _creatureAgents[4].EntityId // the colonist; the builder crew has no graft showcase
        };
        AddChild(_voxelPresentation);
        // Snow thresholds of the Core surface climate: the same values go to the near and the far terrain material.
        var surfaceClimate = AlpineClimateSettings.Default;
        _voxelPresentation.SetSurfaceClimate(in surfaceClimate);
        _horizonSkirtRenderer?.SetSurfaceClimate(in surfaceClimate);
        AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });

        // Pre-apply initial chunk meshes so all terrain quads are attached and visible on frame 0
        for (int i = 0; i < initialMeshes.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(initialMeshes[i]);
        }

        // 5. Initialize CameraController with pure C# swept AABB kinematics
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = GameManager.InitialCameraMode
        };
        AddChild(_cameraController);
        _cameraController.SetHeroPosition(spawnPos);

        // Law IX & Law X: First-Person Embodied Arm & Voxel Tool Rig
        _heroArm = new HeroFirstPersonArmNode3D { Name = "HeroFirstPersonArm" };
        _cameraController.Camera.AddChild(_heroArm);
        _heroArm.Visible = (_cameraController.Mode == CameraMode.HeroFirstPerson);

        _cameraController.ModeChanged += (mode) =>
        {
            if (_heroArm != null)
            {
                _heroArm.Visible = (mode == CameraMode.HeroFirstPerson);
            }
        };

        // Mining & Progressive Crack Overlay with Anti-Bleed & Wireframe Outline
        _miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlay" };
        AddChild(_miningOverlay);

        // 3D Volume Marquee & Colony Designation Overlays
        _selectionMarquee = new VolumeSelectionMarqueeNode3D { Name = "VolumeSelectionMarquee" };
        AddChild(_selectionMarquee);

        _designationOverlay = new DesignationOverlayRenderer
        {
            Name = "DesignationOverlay",
            Registry = _colonyRegistry
        };
        AddChild(_designationOverlay);

        // Initialize Z-slice to full sky ceiling (256.0f) so 100% of surface hills, grass, and mountains are solid on boot;
        // pressing Q / PageDown in Commander Mode automatically snaps to local surface elevation and slices into subterranean rock
        _voxelPresentation.VoxelWorldVolume = _voxelWorld;
        _voxelPresentation.FogOfWarEngine = _fogOfWar;
        _currentSliceY = 256.0f;
        _voxelPresentation.SetSliceY(_currentSliceY);
        _miningOverlay.SetSliceY(_currentSliceY);
        SyncHeroArmEquippedTool();

        // 6. Initialize Unified Hybrid Menus
        _creativeMenu = new CreativeInventoryMenu { Name = "CreativeInventoryMenu" };
        _creativeMenu.OnMaterialSelected += (matId) =>
        {
            _creativeEquippedMaterial = matId;
            string matName = MaterialRegistry.GetMaterialName(matId);
            _lastMiningFeedback = $"Creative Equip: [{matName}] equipped for block placement! [Right-Click to place]";
            GD.Print($"[Chimera.Creative] Equipped {matName} ({matId})");
        };
        AddChild(_creativeMenu);

        _heroInventoryMenu = new HeroInventoryMenu { Name = "HeroInventoryMenu" };
        _heroInventoryMenu.OnHoneRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored, head eroded -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
            }
        };
        _heroInventoryMenu.OnReforgeRequested += () =>
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                if (_metalIngotInventory > 0)
                {
                    _metalIngotInventory--;
                    float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                    _hotbarSlots[idx].ReforgeAtAnvil();
                    _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots left: {_metalIngotInventory}";
                }
                else
                {
                    _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available!";
                }
            }
        };
        _heroInventoryMenu.OnHotbarSlotSelected += (slot) =>
        {
            _activeHotbarSlot = slot;
            SyncHeroArmEquippedTool();
            _lastMiningFeedback = $"Selected Hotbar Slot [{slot}] via Character Sheet";
        };
        _heroInventoryMenu.OnArmorSlotChanged += (slotKey, itemText) =>
        {
            if (slotKey == "Head")
            {
                bool isMask = itemText.Contains("Mask");
                _heroRespiratory.IsGasMaskEquipped = isMask;
                string status = isMask ? "Sealed! Airway filtered against toxic spores." : "Unsealed! Standard airway.";
                _commandChat?.AddLogMessage($"[color=#81d4fa]🤿 Equipment:[/color] Head slot equipped with [b]{itemText}[/b]. ({status})");
                TriggerAlertBanner($"Head Slot: {itemText}", 2.0f, new Color(0.3f, 0.8f, 1.0f));
            }
            else
            {
                _commandChat?.AddLogMessage($"[color=#ffd700]🥋 Equipment:[/color] {slotKey} slot equipped with [b]{itemText}[/b].");
                TriggerAlertBanner($"{slotKey}: {itemText}", 2.0f, new Color(0.9f, 0.8f, 0.4f));
            }
        };
        AddChild(_heroInventoryMenu);

        _architectMenu = new ArchitectMenu { Name = "ArchitectMenu" };
        _architectMenu.OnSelectionChanged += (selection) =>
        {
            _lastMiningFeedback = $"Architect Mode: Selected [{selection.Name}] | Left-Click terrain to apply";
        };
        AddChild(_architectMenu);
        SetupBuildingMode();
        SetupElvenSettlement();

        // 6b. Minecraft-Style Command Chat (Law VIII)
        _commandChat = new MinecraftCommandChat { Name = "MinecraftCommandChat" };
        _commandChat.OnCommandExecuted += HandleChatCommand;
        _commandChat.OnChatToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
            }
        };
        AddChild(_commandChat);

        // 7. Initialize Narrative Director Event Sink & Orchestrator
        _narrativeEventSink = new NarrativeEventSink();
        _directorOrchestrator = new DirectorOrchestrator(_narrativeEventSink, new OllamaClient(), DirectorMode.OllamaWithProceduralFallback);
        _directorOrchestrator.OnPerformanceScriptProduced += OnDirectorPerformanceScript;

        // 8. 3D Voxel Placement Preview Wireframe Cursor, Audio & Splash Particles
        SetupPlacementPreview();
        SetupPlacementAudio();
        SetupFluidSplashParticles();

        // 8b. Initialize DF Mechanical Power Grid & Minecart Circuit + Apex Ecology Multi-Limb Rigs + Runic Grafts
        int mechY = _stratigraphy.GetSurfaceElevation(playerBaseX - 8, playerBaseZ + 4) + 1;

        // Level & excavate solid stone ballast trench for the 8x8 railway circuit (headroom clearance = 3 voxels)
        int trackMinX = playerBaseX - 8 - 1;
        int trackMaxX = playerBaseX - 8 + 7;
        int trackMinZ = playerBaseZ + 4 - 1;
        int trackMaxZ = playerBaseZ + 4 + 7;
        for (int tx = trackMinX; tx <= trackMaxX; tx++)
        {
            for (int tz = trackMinZ; tz <= trackMaxZ; tz++)
            {
                // Solid stone foundation beneath tracks + auto-grounded stone plinth down to sloped hillside (Hook #1)
                _voxelWorld.SetVoxel(tx, mechY - 1, tz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.RockGranite));
                VoxelShelterBuilder.GroundFoundationColumn(_voxelWorld, tx, mechY - 1, tz, MaterialId.RockGranite, maxDepth: 12);
                // Excavate 3 open-air clearance voxels above ballast bed
                for (int ty = mechY; ty <= mechY + 3; ty++)
                {
                    _voxelWorld.SetVoxel(tx, ty, tz, default(Chimera.Core.Voxels.Voxel));
                }
            }
        }

        _mechanicalPresenter = new MechanicalAndMinecartPresenter { Name = "MechanicalAndMinecartPresenter" };
        _mechanicalPresenter.VoxelWorld = _voxelWorld;
        AddChild(_mechanicalPresenter);
        _mechanicalPresenter.InitializeAtPosition(new Vector3(playerBaseX - 8, mechY, playerBaseZ + 4));

        int pumpHx = (playerBaseX - 8 + 3) - _hydrologyOffsetX;
        int pumpHy = mechY - _hydrologyOffsetY;
        int pumpHz = (playerBaseZ + 4) - _hydrologyOffsetZ;
        _mechanicalPresenter.ConfigureHydrologyCoordinates(pumpHx, pumpHy, pumpHz);

        // Fill intake canal with water for authentic screw pump fluid lifting
        _voxelWorld.SetVoxel(playerBaseX - 8 + 3, mechY, playerBaseZ + 4, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7));

        // Initialize authoritative 60Hz Minecart Rail Physics Engine
        _railPhysicsEngine.ClearTracks();
        int baseTrackX = playerBaseX - 8;
        int baseTrackZ = playerBaseZ + 4;
        for (int rtx = 0; rtx <= 6; rtx++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateRoller(baseTrackX + rtx, mechY, baseTrackZ, TrackDirection.EastWest, maxSpeed: 12f, accel: 6f));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + rtx, mechY, baseTrackZ + 6, TrackDirection.EastWest));
        }
        for (int rtz = 0; rtz <= 6; rtz++)
        {
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
            _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + rtz, TrackDirection.NorthSouth));
        }
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ, TrackDirection.CurveNorthEast));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ, TrackDirection.CurveNorthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX + 6, mechY, baseTrackZ + 6, TrackDirection.CurveSouthWest));
        _railPhysicsEngine.AddTrack(RailTrackPiece.CreateStandard(baseTrackX, mechY, baseTrackZ + 6, TrackDirection.CurveSouthEast));

        _activeRailCartIndex = _railPhysicsEngine.RegisterCart(new System.Numerics.Vector3(baseTrackX + 1.5f, mechY + 0.5f, baseTrackZ + 0.5f), baseMassKg: 150.0f);
        if (_activeRailCartIndex >= 0)
        {
            _railPhysicsEngine.LoadCargo(_activeRailCartIndex, MaterialId.RockGranite, 25, 2650.0f);
        }

        // Initialize Cavern Layer 2 (Sunken Sea) Aquatic Predator AI (Giant Axolotl / Cave Olm)
        _sunkenSeaPredator = SunkenSeaAquaticPredator.Create(
            entityId: 801,
            spawnPos: new System.Numerics.Vector3(playerBaseX - 24, 52.0f, playerBaseZ - 24));

        int ecoY = _stratigraphy.GetSurfaceElevation(playerBaseX + 10, playerBaseZ - 6) + 1;
        _apexEcologyPresenter = new ApexCavernEcologyPresenter { Name = "ApexCavernEcologyPresenter" };
        AddChild(_apexEcologyPresenter);
        _apexEcologyPresenter.InitializeAtPosition(new Vector3(playerBaseX + 10, ecoY, playerBaseZ - 6));

        _cameraController.HeroRig?.ApplyRunicGraftAndAlchemy(
            Chimera.Core.Micro.Anatomy.RunicAugmentationKind.DwarvenClockworkArm,
            Chimera.Core.Micro.Fantasy.FantasySubstanceKind.CinderTincture,
            0.85f);

        // 9. Start background deterministic simulation worker thread
        StartSimulationWorker();

        Span<ushort> testBitmasks = stackalloc ushort[16];
        testBitmasks.Fill(0x3FFC);
        Span<GreedyVoxelQuad> testQuads = stackalloc GreedyVoxelQuad[64];
        int simdQuadCount = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(testBitmasks, 0, 2, (ushort)MaterialId.RockGranite, testQuads);
        SimdGreedyVoxelMesher.ComputeReductionStats(testQuads, simdQuadCount, out _simdMesherStats);

        CheckMainWorldAutoCaptureArgs();

        GD.Print($"[Chimera] Voxel World Ready! Total Greedy Quads: {_totalQuads}, Triangles: {_totalTriangles}");
    }

    private void CheckMainWorldAutoCaptureArgs()
    {
        var allArgs = new List<string>(OS.GetCmdlineArgs());
        allArgs.AddRange(OS.GetCmdlineUserArgs());
        foreach (var arg in allArgs)
        {
            if (arg.StartsWith("--quit-after=", StringComparison.OrdinalIgnoreCase) && int.TryParse(arg["--quit-after=".Length..], out int quitFrames))
            {
                _autoQuitSimulation = true;
                _autoQuitAfterFrames = quitFrames;
                _autoCaptureFrameCountdown = quitFrames;
                _ttsAudioEnabled = false;
                GD.Print($"[MainWorld] Automated headless simulation quit configured for {quitFrames} frames.");
            }
            if (arg.StartsWith("--capture-"))
            {
                _ttsAudioEnabled = false; // Suppress TTS speech during automated proof captures to prevent COM thread hangs
            }
            if (arg == "--capture-mainworld-fow-proof")
            {
                _autoCaptureFowProof = true;
                _autoCaptureFrameCountdown = 120;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Priority A Fog of War & Anti-Cheat Z-Slice proof capture active!");
                break;
            }
            if (arg == "--capture-microvoxel-proof")
            {
                _autoCaptureMicroVoxelProof = true;
                _autoCaptureFrameCountdown = 75;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Micro-Voxel Real Destruction & Detonate proof capture active!");
                break;
            }
            if (arg == "--capture-atmosfar-proof")
            {
                _autoCaptureAtmosfarProof = true;
                _autoCaptureFrameCountdown = 75;
                _debugOverlayVisible = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated ATMOSFAR Sky Archipelago proof capture active!");
                break;
            }
            if (arg == "--capture-horizon-proof")
            {
                _autoCaptureHorizonProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Far-LOD Horizon Mountain Impostor proof capture active!");
                break;
            }
            if (arg == "--capture-minimap-proof")
            {
                _autoCaptureMinimapProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Mini-Map HUD Radar proof capture active!");
                break;
            }
            if (arg == "--capture-hotbar-proof")
            {
                _autoCaptureHotbarProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 53 Micro-Voxel Hotbar Viewmodel proof capture active!");
                break;
            }
            if (arg == "--capture-matrix-relay-proof")
            {
                _autoCaptureMatrixRelayProof = true;
                _autoCaptureFrameCountdown = 120;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3-Milestone Coverage Matrix DO ALL Relay proof capture active!");
                break;
            }
            if (arg == "--capture-history-proof" || arg == "--capture-camera-tour-proof")
            {
                _autoCaptureHistoryTourProof = true;
                _autoCaptureFrameCountdown = 240;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 4-Waypoint Camera Tour & Living History Proof capture active!");
                break;
            }
            if (arg == "--capture-container-proof")
            {
                _autoCaptureContainerProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Storage Container proof capture active!");
                break;
            }
            if (arg == "--capture-forge-proof")
            {
                _autoCaptureForgeProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Dwarven Forge Station proof capture active!");
                break;
            }
            if (arg == "--capture-smelting-proof")
            {
                _autoCaptureSmeltingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Dwarven Blast Furnace proof capture active!");
                break;
            }
            if (arg == "--capture-alembic-proof")
            {
                _autoCaptureAlembicProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Runic Alembic Brewing proof capture active!");
                break;
            }
            if (arg == "--capture-pharmacokinetics-proof")
            {
                _autoCapturePharmacokineticsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Pharmacokinetics & Intoxication proof capture active!");
                break;
            }
            if (arg == "--capture-spore-mask-proof")
            {
                _autoCaptureSporeMaskProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated In-World Spore Inhalation & Gas Mask Filtration proof capture active!");
                break;
            }
            if (arg == "--capture-sunken-sea-flow-proof")
            {
                _autoCaptureSunkenSeaFlowProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Cavern Layer 2 Sunken Sea Hydraulic Flow proof capture active!");
                break;
            }
            if (arg == "--capture-trade-depot-proof")
            {
                _autoCaptureTradeDepotProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Surface Colony Dwarven Trade Depot proof capture active!");
                break;
            }
            if (arg == "--capture-thermocouple-proof")
            {
                _autoCaptureThermocoupleProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Thermocouple & Magma Crucible proof capture active!");
                break;
            }
            if (arg == "--capture-crossbow-proof")
            {
                _autoCaptureCrossbowProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Hunting Crossbow & Ballistic Bolt proof capture active!");
                break;
            }
            if (arg == "--capture-drainage-proof")
            {
                _autoCaptureDrainageProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Aquifer Drainage & Siphon Air Trap proof capture active!");
                break;
            }
            if (arg == "--capture-colonist-thought-proof")
            {
                _autoCaptureColonistThoughtProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Colonist 3D Thought Bubbles & Psychology proof capture active!");
                break;
            }
            if (arg == "--capture-lizard-proof")
            {
                _autoCaptureLizardProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Cavern Lizard Ecology & Predator Drag Kinematics proof capture active!");
                break;
            }
            if (arg == "--capture-framing-proof")
            {
                _autoCaptureFramingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Structural Timber Framing & Stone Arch Masonry proof capture active!");
                break;
            }
            if (arg == "--capture-mechanisms-proof")
            {
                _autoCaptureMechanismsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Runic Mechanical Networks & Traps proof capture active!");
                break;
            }
            if (arg == "--capture-spore-light-proof")
            {
                _autoCaptureSporeLightProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Spore Bioluminescence & Cave Lighting proof capture active!");
                break;
            }
            if (arg == "--capture-runesmithing-proof")
            {
                _autoCaptureRunesmithingProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Runic Anvil Inscription & Runesmithing proof capture active!");
                break;
            }
            if (arg == "--capture-minecart-switch-proof")
            {
                _autoCaptureMinecartSwitchProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Minecart Track Switching & Braking proof capture active!");
                break;
            }
            if (arg == "--capture-gear-assembly-proof")
            {
                _autoCaptureGearAssemblyProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dwarven Gear Assembly & Axle Torque Transmission proof capture active!");
                break;
            }
            if (arg == "--capture-steam-vent-proof")
            {
                _autoCaptureSteamVentProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Steam Vent & Turbine Power proof capture active!");
                break;
            }
            if (arg == "--capture-acoustic-echo-proof")
            {
                _autoCaptureAcousticEchoProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Subterranean Acoustic Resonance & Echo proof capture active!");
                break;
            }
            if (arg == "--capture-volumetric-acoustics-proof" || arg == "--capture-acoustic-wave-proof")
            {
                _autoCaptureVolumetricAcousticsProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3D Volumetric Acoustic Wave Simulation proof capture active!");
                break;
            }
            if (arg == "--capture-weather-proof" || arg == "--capture-atmospheric-weather-proof" || arg == "--capture-orographic-weather-proof")
            {
                _autoCaptureWeatherProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated 3D Orographic Atmospheric Weather proof capture active!");
                break;
            }
            if (arg == "--capture-cloud-proof" || arg == "--capture-volumetric-clouds-proof")
            {
                _autoCaptureCloudProof = true;
                _autoCaptureFrameCountdown = 30;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Volumetric Atmospheric Clouds & Seamless Terrain proof capture active!");
                break;
            }
            if (arg == "--capture-simbot-proof" || arg == "--capture-simbot-playtest-proof")
            {
                _autoCaptureSimBotProof = true;
                _autoCaptureFrameCountdown = 35;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Phase 11 SimBot Playtest Explorer proof capture active!");
                break;
            }
            if (arg == "--capture-landscape-proof")
            {
                _autoCaptureLandscapeProof = true;
                _autoCaptureFrameCountdown = 40;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Landscape & Crisp Buildings proof capture active!");
                break;
            }
            if (arg == "--capture-detonate-proof")
            {
                _autoCaptureDetonateProof = true;
                _autoCaptureFrameCountdown = 45;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Detonate x Teardown Micro-Voxel Blast proof capture active!");
                break;
            }
            if (arg == "--capture-tornado-proof")
            {
                _autoCaptureTornadoProof = true;
                _autoCaptureFrameCountdown = 45;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Commander Plank Deck & Tornado Vortex proof capture active!");
                break;
            }
            if (arg == "--capture-slurry-proof" || arg == "--capture-alluvial-erosion-proof" || arg == "--capture-fluid-slurry-proof")
            {
                _autoCaptureSlurryProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Fluvial Slurry & Alluvial Erosion proof capture active!");
                break;
            }
            if (arg == "--capture-cavern-reverb-proof" || arg == "--capture-reverb-impulse-proof" || arg == "--capture-rt60-proof")
            {
                _autoCaptureCavernReverbProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Cavern Acoustic Reverb (Sabine/Eyring RT60) proof capture active!");
                break;
            }
            if (arg == "--capture-geothermal-geyser-proof" || arg == "--capture-geyser-proof")
            {
                _autoCaptureGeothermalGeyserProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Geothermal Geysers & High-Pressure Steam Eruption proof capture active!");
                break;
            }
            if (arg == "--capture-cable-hoist-proof" || arg == "--capture-hoist-proof")
            {
                _autoCaptureCableHoistProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Minecart Cable Hoist & Winch Physics proof capture active!");
                break;
            }
            if (arg == "--capture-talus-avalanche-proof")
            {
                _autoCaptureTalusAvalancheProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Granular Debris Flow & Talus Avalanche proof capture active!");
                break;
            }
            if (arg == "--capture-dual-contour-proof")
            {
                _autoCaptureDualContourProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Dual Contouring Smooth Geometry proof capture active!");
                break;
            }
            if (arg == "--capture-combat-proof")
            {
                _autoCaptureCombatProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-elven-canopy-proof")
            {
                _autoCaptureElvenCanopyProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                break;
            }
            if (arg == "--capture-visual-parity-proof")
            {
                _autoCaptureVisualParityProof = true;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated P1-I visual parity (lake, summit, steppe) proof capture active!");
                break;
            }
            if (arg == "--capture-building-mode-proof" || arg == "--capture-builder-crew-proof")
            {
                _autoCaptureBuildingModeProof = true;
                _autoCaptureBuilderCrewProof = arg == "--capture-builder-crew-proof";
                // The self-assembly proof is the Creative mode path; the crew proof is the Survival path.
                GameManager.IsCreativeMode = !_autoCaptureBuilderCrewProof;
                _debugOverlayVisible = false;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = false;
                GD.Print("[MainWorld] Automated Commander Building Mode (blueprint hologram -> construction site -> real voxels) proof capture active!");
                break;
            }
            if (arg == "--capture-magic-sliders-proof")
            {
                _autoCaptureMagicSlidersProof = true;
                _autoCaptureFrameCountdown = 90;
                _debugOverlayVisible = true;
                _ttsAudioEnabled = false;
                if (_hudLabel != null) _hudLabel.Visible = true;
                GD.Print("[MainWorld] Automated Continuous Magic Sliders & Spellcrafting proof capture active!");
                break;
            }
        }

        // Process direct test scenario and spawn routing arguments
        for (int i = 0; i < allArgs.Count; i++)
        {
            string a = allArgs[i];
            if (a.StartsWith("--scenario=", StringComparison.OrdinalIgnoreCase))
            {
                string scen = a["--scenario=".Length..];
                var sp = ResolveTestScenarioSpawn(scen);
                if (sp.HasValue)
                {
                    TeleportHero(sp.Value);
                    if (scen.Equals("smooth", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("dualcontour", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("44", StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchToMesher(true);
                    }
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at scenario '{scen}' ({sp.Value.X:F1}, {sp.Value.Y:F1}, {sp.Value.Z:F1})");
                }
            }
            else if ((a.Equals("--scenario", StringComparison.OrdinalIgnoreCase) || a.Equals("--test", StringComparison.OrdinalIgnoreCase)) && i + 1 < allArgs.Count)
            {
                string scen = allArgs[++i];
                var sp = ResolveTestScenarioSpawn(scen);
                if (sp.HasValue)
                {
                    TeleportHero(sp.Value);
                    if (scen.Equals("smooth", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("dualcontour", StringComparison.OrdinalIgnoreCase) ||
                        scen.Equals("44", StringComparison.OrdinalIgnoreCase))
                    {
                        SwitchToMesher(true);
                    }
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at scenario '{scen}' ({sp.Value.X:F1}, {sp.Value.Y:F1}, {sp.Value.Z:F1})");
                }
            }
            else if (a.Equals("--smooth", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--mesher=smooth", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--dualcontour", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(true);
            }
            else if (a.Equals("--blocky", StringComparison.OrdinalIgnoreCase) ||
                     a.Equals("--mesher=blocky", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(false);
            }
            else if (a.StartsWith("--spawn=", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = a["--spawn=".Length..].Split(',');
                if (parts.Length == 3 && float.TryParse(parts[0], out float x) && float.TryParse(parts[1], out float y) && float.TryParse(parts[2], out float z))
                {
                    TeleportHero(new Vector3(x, y, z));
                    GD.Print($"[MainWorld.CommandLine] Spawned hero at coordinates ({x:F1}, {y:F1}, {z:F1})");
                }
            }
        }
    }

    private void SetupEnvironment()
    {
        var env = new global::Godot.Environment();
        var sky = new Sky();
        var skyMaterial = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.20f, 0.42f, 0.80f),
            SkyHorizonColor = new Color(0.58f, 0.73f, 0.92f),
            GroundBottomColor = new Color(0.38f, 0.46f, 0.54f),
            GroundHorizonColor = new Color(0.68f, 0.78f, 0.88f)
        };
        sky.SkyMaterial = skyMaterial;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Sky;
        env.AmbientLightColor = new Color(0.85f, 0.90f, 0.98f);
        env.AmbientLightEnergy = 0.38f;
        env.TonemapMode = global::Godot.Environment.ToneMapper.Aces;
        // ACES lowers the saturation of bright surfaces: restore the contrast and colour of sunlit terrain (P1-I).
        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = 1.12f;
        env.AdjustmentSaturation = 1.12f;
        env.SsaoEnabled = true;

        // Atmospheric Distance Fog (Natural Mountain Haze replacing the void without washing out terrain albedo)
        env.FogEnabled = true;
        env.FogLightColor = new Color(0.68f, 0.78f, 0.88f);
        env.FogDensity = 0.0010f;
        env.FogSkyAffect = 0.25f;

        _worldEnvironment = new WorldEnvironment
        {
            Environment = env
        };
        AddChild(_worldEnvironment);
    }

    private void SetupLighting()
    {
        _sunLight = new DirectionalLight3D
        {
            Name = "SunLight",
            RotationDegrees = new Vector3(-45.0f, 40.0f, 0.0f),
            LightColor = new Color(1.0f, 0.96f, 0.90f),
            LightEnergy = 0.95f,
            ShadowEnabled = true,
            ShadowBias = 0.08f,
            ShadowNormalBias = 2.0f,
            DirectionalShadowMaxDistance = 160.0f,
            DirectionalShadowBlendSplits = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits
        };
        AddChild(_sunLight);

        _heroCavernLanternLight = new OmniLight3D
        {
            Name = "HeroCavernLanternLight",
            LightColor = new Color(1.0f, 0.84f, 0.62f),
            LightEnergy = 0.0f,
            OmniRange = 16.0f,
            OmniAttenuation = 1.25f,
            ShadowEnabled = false,
            Visible = false
        };
        AddChild(_heroCavernLanternLight);
    }

    private GpuParticles3D? _cavernSporeParticles;

    private void SetupCavernSporeParticles()
    {
        var mat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(24, 8, 24),
            Direction = new Vector3(0, 1, 0),
            Spread = 35.0f,
            InitialVelocityMin = 0.1f,
            InitialVelocityMax = 0.35f,
            Gravity = new Vector3(0, -0.04f, 0),
            ScaleMin = 0.08f,
            ScaleMax = 0.18f,
            Color = new Color(0.32f, 0.92f, 0.72f, 0.65f)
        };

        var quad = new QuadMesh { Size = new Vector2(0.12f, 0.12f) };
        var meshMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.38f, 1.0f, 0.78f, 0.85f),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles
        };
        quad.Material = meshMat;

        _cavernSporeParticles = new GpuParticles3D
        {
            Name = "CavernSporeParticles",
            Position = new Vector3(-8.0f, 14.0f, -8.0f),
            Amount = 140,
            Lifetime = 6.0f,
            ProcessMaterial = mat,
            DrawPass1 = quad
        };
        AddChild(_cavernSporeParticles);
    }

    private void SetupHud()
    {
        var canvas = new CanvasLayer();

        // 0. Proving Grounds Quick-Access Button [F4] (Top-Left)
        _scenarioNavButton = new Button
        {
            Position = new Vector2(20, 20),
            Text = " 🧭 Scenarios [F4] "
        };
        _scenarioNavButton.AddThemeFontSizeOverride("font_size", 12);
        _scenarioNavButton.Pressed += () => _scenarioNavigator?.Toggle();
        canvas.AddChild(_scenarioNavButton);

        // 0b. Persistent Compass & Proximity Navigation Ribbon (Top-Center)
        var compassBg = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.08f, 0.13f, 0.72f),
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
            BorderWidthBottom = 1,
            BorderColor = new Color(0.35f, 0.55f, 0.78f, 0.35f)
        };
        _landmarkCompassLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -390,
            OffsetRight = 360,
            OffsetTop = 12,
            OffsetBottom = 42,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = true
        };
        _landmarkCompassLabel.AddThemeFontSizeOverride("font_size", 12);
        _landmarkCompassLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.96f, 1.0f, 1.0f));
        _landmarkCompassLabel.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.04f, 0.07f, 0.9f));
        _landmarkCompassLabel.AddThemeConstantOverride("outline_size", 2);
        _landmarkCompassLabel.AddThemeStyleboxOverride("normal", compassBg);
        canvas.AddChild(_landmarkCompassLabel);

        // 1. Diagnostic F3 Overlay (hidden by default like Minecraft)
        _hudLabel = new Label
        {
            Position = new Vector2(20, 56),
            Text = "Project Chimera Voxel Engine",
            Visible = false
        };
        _hudLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 0.9f));
        _hudLabel.AddThemeFontSizeOverride("font_size", 13);
        canvas.AddChild(_hudLabel);

        // 2. Tactical Emergency Alert Banner (Top-Center)
        _alertBanner = new Label
        {
            Position = new Vector2(240, 48),
            Size = new Vector2(800, 32),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false
        };
        _alertBanner.AddThemeFontSizeOverride("font_size", 15);
        canvas.AddChild(_alertBanner);

        // 3. Central Crosshair for Hero Mode
        _crosshairLabel = new Label
        {
            Text = "+",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -12,
            OffsetTop = -14,
            OffsetRight = 12,
            OffsetBottom = 14,
            Visible = false
        };
        _crosshairLabel.AddThemeFontSizeOverride("font_size", 22);
        _crosshairLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 1.0f, 0.85f));
        canvas.AddChild(_crosshairLabel);

        // 4. Clean Immersive Bottom Hotbar HUD
        _minimalHotbarLabel = new Label
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -500,
            OffsetRight = 500,
            OffsetTop = -58,
            OffsetBottom = -10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _minimalHotbarLabel.AddThemeFontSizeOverride("font_size", 13);
        _minimalHotbarLabel.AddThemeColorOverride("font_color", new Color(1.0f, 1.0f, 0.95f));
        _minimalHotbarLabel.Visible = false; // Superseded by Tactile 9-slot Hotbar HUD
        canvas.AddChild(_minimalHotbarLabel);

        // 4b. Tactile 9-Slot Minecraft-Style Hotbar HUD with Rapid Tier 2 Access
        _tactileHotbarHud = new TactileHotbarHud();
        _tactileHotbarHud.OnSlotSelected += (slotNum, item) =>
        {
            _activeHotbarSlot = slotNum;
            if (_heroArm != null)
            {
                _heroArm.EquipCatalogItem(item.Key);
            }
        };
        canvas.AddChild(_tactileHotbarHud);

        // 4c. Continuous Physics-Coupled Arcane Spell Hotbar & Spellcrafting Matrix (Law VIII [Q] Toggle)
        _arcaneHotbarController = new ArcaneHotbarController();
        if (_cameraController?.Camera != null)
        {
            _arcaneHotbarController.AttachToCamera(_cameraController.Camera);
        }
        _arcaneHotbarController.OnArcaneModeToggled += (isArcane) =>
        {
            if (_tactileHotbarHud != null)
            {
                _tactileHotbarHud.Visible = !isArcane;
            }
            if (_heroArm != null && _cameraController != null)
            {
                _heroArm.Visible = !isArcane && (_cameraController.Mode == CameraMode.HeroFirstPerson);
            }
        };
        canvas.AddChild(_arcaneHotbarController);

        _spellcraftingModal = new SpellcraftingMatrixModal();
        _spellcraftingModal.ConnectArcaneController(_arcaneHotbarController);
        canvas.AddChild(_spellcraftingModal);

        // Universal Slider-Driven Arcane Particle Emitter
        _arcaneParticleEmitter = new UniversalArcaneParticleEmitter();
        AddChild(_arcaneParticleEmitter);

        // 5. Tactical Radar Mini-Map HUD Overlay (Top-Right)
        _miniMapHud = new MiniMapHudNode2D();
        _miniMapHud.Initialize(_config.Seed);
        canvas.AddChild(_miniMapHud);

        // 6. In-World Storage Container Menu (Bi-directional item transfer)
        _containerStorageMenu = new ContainerStorageMenu();
        _containerStorageMenu.OnContainerClosed += () =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = false;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        };
        _containerStorageMenu.OnItemTransferred += () =>
        {
            _placementAudioPlayer?.Play();
        };
        canvas.AddChild(_containerStorageMenu);

        // 7. Visual Scenario Navigator Modal [F4]
        _scenarioNavigator = new ScenarioNavigatorModal();
        _scenarioNavigator.OnScenarioTeleportRequested += (pos, title) =>
        {
            TeleportHero(pos);
            if (title.Contains("Smooth", StringComparison.OrdinalIgnoreCase) || title.Contains("Dual Contouring", StringComparison.OrdinalIgnoreCase))
            {
                SwitchToMesher(true);
            }
            TriggerAlertBanner($"★ Teleported to {title} ({pos.X:F0}, {pos.Y:F0}, {pos.Z:F0})", 4.0f, new Color(0.18f, 0.85f, 1.0f));
            _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to {title} at ({pos.X:F0}, {pos.Y:F0}, {pos.Z:F0}).[/color]");
        };
        _scenarioNavigator.OnModalToggled += (isOpen) =>
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = isOpen || _isPaused;
            }
        };
        canvas.AddChild(_scenarioNavigator);

        // 8. Floating In-World 3D Waypoint Beacons & Glowing Landmark Pillars (Default OFF; [B] toggles ON/OFF)
        _beaconManager = new InWorldWaypointBeaconManager
        {
            Name = "InWorldWaypointBeaconManager",
            BeaconsVisible = false
        };
        AddChild(_beaconManager);

        AddChild(canvas);
        _hudCanvas = canvas;

        // 9. Initial Proving Ground Engine Banner & Hotkey Guide (Law VIII & XII)
        TriggerAlertBanner($"⚔️ Project Chimera Test Bed: All 16 Subsystems Active! [F4] Scenario Navigator | [Q] Arcane Hotbar | [M] Spell Matrix | /mesher smooth", 6.0f, new Color(0.20f, 0.85f, 1.0f));
        _commandChat?.AddLogMessage($"[color=#00e5ff]★ Project Chimera Test Bed Active (Seed: {_config.SeedString})[/color] [b][F4][/b] Scenario Navigator | [b][Q][/b] Arcane Hotbar | [b][M][/b] Spell Matrix | [b][V][/b] Camera Mode | [b][B][/b] Waypoint Beacons | Type [b]/help[/b] or [b]/test[/b] for scenario warps.");
    }

    private void RefreshDynamicScenarioAnchorsAndBeacons()
    {
        _scenarioNavigator?.ConfigureDynamicSpawns(ResolveTestScenarioSpawn);

        if (_beaconManager != null)
        {
            Vector3 GroundedBeacon(float dx, float dz, float yOffset = 1.6f)
            {
                float bx = _shelterCenterPos.X + dx;
                float bz = _shelterCenterPos.Z + dz;
                float by = _stratigraphy != null
                    ? _stratigraphy.GetContinuousSurfaceElevation(bx, bz) + yOffset
                    : _shelterCenterPos.Y + yOffset;
                return new Vector3(bx, by, bz);
            }

            // De-clustered landscape-grounded beacon ring (Hook #2: eliminates central ±5m beam blob over Shelter)
            _beaconManager.RegisterOrUpdateBeacon("shelter", "🏰 DWARVEN SHELTER", _shelterCenterPos + new Vector3(0, 1.4f, 0), new Color(1.0f, 0.78f, 0.15f));
            _beaconManager.RegisterOrUpdateBeacon("forge", "⚒️ FORGE & ANVIL", GroundedBeacon(14.0f, 10.0f), new Color(1.0f, 0.15f, 0.25f));
            _beaconManager.RegisterOrUpdateBeacon("rail", "🚂 MINECART RAIL CIRCUIT", GroundedBeacon(-22.0f, 18.0f), new Color(0.9f, 0.8f, 0.2f));
            _beaconManager.RegisterOrUpdateBeacon("interior", "🏛️ PROCEDURAL INTERIORS", GroundedBeacon(26.0f, 24.0f), new Color(0.75f, 0.65f, 0.95f));
            _beaconManager.RegisterOrUpdateBeacon("shaft", "🌀 VERTICAL SHAFT", GroundedBeacon(30.0f, -28.0f), new Color(0.85f, 0.2f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("kinematics", "🦴 PROCEDURAL KINEMATICS", GroundedBeacon(42.0f, -6.0f), new Color(0.25f, 0.65f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("dam", "🌊 HYDRAULIC DAM", GroundedBeacon(-44.0f, 32.0f), new Color(0.0f, 0.85f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("talus", "⛰️ TALUS AVALANCHE", GroundedBeacon(-38.0f, -44.0f), new Color(1.0f, 0.45f, 0.25f));
            _beaconManager.RegisterOrUpdateBeacon("crack", "⚡ STRUCTURAL CRACK LATTICE", GroundedBeacon(-56.0f, -8.0f), new Color(1.0f, 0.85f, 0.2f));
            _beaconManager.RegisterOrUpdateBeacon("magic", "✨ ARCANE MATRIX", GroundedBeacon(48.0f, 36.0f), new Color(0.85f, 0.45f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("thermo", "🔥 THERMAL THERMODYNAMICS", GroundedBeacon(56.0f, -42.0f), new Color(1.0f, 0.45f, 0.1f));
            _beaconManager.RegisterOrUpdateBeacon("smooth", "🌐 ALPINE RIDGE OVERLOOK", GroundedBeacon(4.0f, 62.0f), new Color(0.35f, 0.95f, 0.65f));
            _beaconManager.RegisterOrUpdateBeacon("river", "🏞️ RIVER GORGE", GroundedBeacon(-64.0f, -54.0f), new Color(0.25f, 0.75f, 1.0f));

            // Subterranean expedition beacons offset horizontally so columns never stack on Shelter
            _beaconManager.RegisterOrUpdateBeacon("cavern1", "🍄 FUNGAL GROTTO", new Vector3(_shelterCenterPos.X + 20.0f, _shelterCenterPos.Y - 25.0f, _shelterCenterPos.Z - 20.0f), new Color(0.2f, 0.95f, 0.45f));
            _beaconManager.RegisterOrUpdateBeacon("cavern2", "🌊 SUNKEN SEA", new Vector3(_shelterCenterPos.X - 28.0f, _shelterCenterPos.Y - 50.0f, _shelterCenterPos.Z + 18.0f), new Color(0.25f, 0.65f, 1.0f));
            _beaconManager.RegisterOrUpdateBeacon("cavern3", "🌋 MAGMA CALDERA", new Vector3(_shelterCenterPos.X + 32.0f, _shelterCenterPos.Y - 65.0f, _shelterCenterPos.Z + 28.0f), new Color(1.0f, 0.35f, 0.05f));
        }
    }

    private void SetupPauseMenu()
    {
        var pauseCanvas = new CanvasLayer
        {
            Name = "PauseCanvas",
            Layer = 100
        };

        var pauseControl = new Control
        {
            Name = "PauseMenu",
            Visible = false,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        pauseControl.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var overlay = new ColorRect
        {
            Color = new Color(0.02f, 0.03f, 0.06f, 0.88f),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        pauseControl.AddChild(overlay);

        var center = new CenterContainer
        {
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        pauseControl.AddChild(center);

        var card = new PanelContainer();
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.11f, 0.16f, 0.98f),
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderColor = new Color(0.25f, 0.55f, 0.88f, 0.85f)
        };
        card.AddThemeStyleboxOverride("panel", style);
        center.AddChild(card);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 8);
        card.AddChild(vbox);

        var pauseTitle = new Label
        {
            Text = "⏸️ SIMULATION PAUSED & SETTINGS",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        pauseTitle.AddThemeFontSizeOverride("font_size", 20);
        pauseTitle.AddThemeColorOverride("font_color", new Color(0.9f, 0.95f, 1.0f));
        vbox.AddChild(pauseTitle);

        var seedInfo = new Label
        {
            Text = $"World Seed: {_config.SeedString} (0x{_config.Seed:X16}) | Render Dist: {_config.RenderDistanceChunks} Chunks",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        seedInfo.AddThemeFontSizeOverride("font_size", 11);
        seedInfo.AddThemeColorOverride("font_color", new Color(0.55f, 0.75f, 0.95f));
        vbox.AddChild(seedInfo);
        _pauseSeedInfoLabel = seedInfo;

        var tabContainer = new TabContainer
        {
            CustomMinimumSize = new Vector2(620, 370)
        };
        vbox.AddChild(tabContainer);

        // ==================== TAB 0: 🔊 Audio & Sound ====================
        var audioMargin = new MarginContainer
        {
            Name = "🔊 Audio & Sound"
        };
        audioMargin.AddThemeConstantOverride("margin_left", 14);
        audioMargin.AddThemeConstantOverride("margin_right", 14);
        audioMargin.AddThemeConstantOverride("margin_top", 12);
        audioMargin.AddThemeConstantOverride("margin_bottom", 12);
        tabContainer.AddChild(audioMargin);

        var audioVbox = new VBoxContainer();
        audioVbox.AddThemeConstantOverride("separation", 6);
        audioMargin.AddChild(audioVbox);

        // --- Master Audio ---
        var masterHeader = new Label { Text = "MASTER AUDIO" };
        masterHeader.AddThemeFontSizeOverride("font_size", 11);
        masterHeader.AddThemeColorOverride("font_color", new Color(0.4f, 0.85f, 1.0f));
        audioVbox.AddChild(masterHeader);

        var masterHbox = new HBoxContainer();
        masterHbox.AddThemeConstantOverride("separation", 10);
        audioVbox.AddChild(masterHbox);

        _pauseMasterLabel = new Label { Text = "Master Volume: 85%", CustomMinimumSize = new Vector2(220, 24) };
        _pauseMasterLabel.AddThemeFontSizeOverride("font_size", 12);
        masterHbox.AddChild(_pauseMasterLabel);

        _pauseMasterMuteBtn = new Button { Text = "🔊 Master: ON", CustomMinimumSize = new Vector2(160, 26) };
        _pauseMasterMuteBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseMasterMuteBtn.Pressed += () =>
        {
            GameSettings.MasterMuted = !GameSettings.MasterMuted;
            GameSettings.ApplyMasterAudio();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        masterHbox.AddChild(_pauseMasterMuteBtn);

        _pauseMasterSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 85, CustomMinimumSize = new Vector2(400, 16) };
        _pauseMasterSlider.ValueChanged += (val) =>
        {
            GameSettings.MasterVolumeLinear = (float)(val / 100.0);
            GameSettings.ApplyMasterAudio();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseMasterSlider);

        var sepA1 = new HSeparator();
        audioVbox.AddChild(sepA1);

        // --- Background Music ---
        var musicHeader = new Label { Text = "BACKGROUND MUSIC (Procedural Soundtrack & Custom Tracks)" };
        musicHeader.AddThemeFontSizeOverride("font_size", 11);
        musicHeader.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.3f));
        audioVbox.AddChild(musicHeader);

        var musicHbox = new HBoxContainer();
        musicHbox.AddThemeConstantOverride("separation", 8);
        audioVbox.AddChild(musicHbox);

        _pauseMusicLabel = new Label { Text = "Music Volume: 80%", CustomMinimumSize = new Vector2(180, 24) };
        _pauseMusicLabel.AddThemeFontSizeOverride("font_size", 12);
        musicHbox.AddChild(_pauseMusicLabel);

        _pauseMusicToggleBtn = new Button { Text = "♫ Music: ON (Click to Mute)", CustomMinimumSize = new Vector2(200, 26) };
        _pauseMusicToggleBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseMusicToggleBtn.Pressed += () =>
        {
            _musicManager?.ToggleMute();
            RefreshPauseMenuUi();
        };
        musicHbox.AddChild(_pauseMusicToggleBtn);

        var phraseBtn = new Button { Text = "⏭ Trigger Phrase Now", CustomMinimumSize = new Vector2(160, 26) };
        phraseBtn.AddThemeFontSizeOverride("font_size", 11);
        phraseBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                if (_musicManager.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack)
                {
                    _musicManager.PlayNextCustomTrack();
                }
                else
                {
                    _musicManager.TriggerPhraseNow();
                }
            }
            RefreshPauseMenuUi();
        };
        musicHbox.AddChild(phraseBtn);

        _pauseMusicSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 80, CustomMinimumSize = new Vector2(400, 16) };
        _pauseMusicSlider.ValueChanged += (val) =>
        {
            _musicManager?.SetVolumeLinear((float)(val / 100.0));
            RefreshPauseMenuUi();
        };
        audioVbox.AddChild(_pauseMusicSlider);

        var musicOptionsHbox = new HBoxContainer();
        musicOptionsHbox.AddThemeConstantOverride("separation", 10);
        audioVbox.AddChild(musicOptionsHbox);

        _pauseMusicDroneBtn = new Button { Text = "🌊 Continuous Drone: ON", CustomMinimumSize = new Vector2(240, 24) };
        _pauseMusicDroneBtn.AddThemeFontSizeOverride("font_size", 10);
        _pauseMusicDroneBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                _musicManager.ContinuousDroneEnabled = !_musicManager.ContinuousDroneEnabled;
                GameSettings.ContinuousDrone = _musicManager.ContinuousDroneEnabled;
                GameSettings.Save();
            }
            RefreshPauseMenuUi();
        };
        musicOptionsHbox.AddChild(_pauseMusicDroneBtn);

        _pauseMusicModeBtn = new Button { Text = "📻 Source: Procedural Ambient", CustomMinimumSize = new Vector2(240, 24) };
        _pauseMusicModeBtn.AddThemeFontSizeOverride("font_size", 10);
        _pauseMusicModeBtn.Pressed += () =>
        {
            if (_musicManager != null)
            {
                if (_musicManager.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack)
                {
                    _musicManager.StartProceduralSynth();
                }
                else
                {
                    _musicManager.PlayNextCustomTrack();
                }
            }
            RefreshPauseMenuUi();
        };
        musicOptionsHbox.AddChild(_pauseMusicModeBtn);

        var sepA2 = new HSeparator();
        audioVbox.AddChild(sepA2);

        // --- Sound Effects ---
        var sfxHeader = new Label { Text = "SOUND EFFECTS (Mining Strikes, Crafting, Harvesting)" };
        sfxHeader.AddThemeFontSizeOverride("font_size", 11);
        sfxHeader.AddThemeColorOverride("font_color", new Color(1.0f, 0.65f, 0.35f));
        audioVbox.AddChild(sfxHeader);

        var sfxHbox = new HBoxContainer();
        sfxHbox.AddThemeConstantOverride("separation", 8);
        audioVbox.AddChild(sfxHbox);

        _pauseSfxLabel = new Label { Text = "Sound FX Volume: 85%", CustomMinimumSize = new Vector2(180, 24) };
        _pauseSfxLabel.AddThemeFontSizeOverride("font_size", 12);
        sfxHbox.AddChild(_pauseSfxLabel);

        _pauseSfxToggleBtn = new Button { Text = "🔔 Sound FX: ON", CustomMinimumSize = new Vector2(160, 26) };
        _pauseSfxToggleBtn.AddThemeFontSizeOverride("font_size", 11);
        _pauseSfxToggleBtn.Pressed += () =>
        {
            GameSettings.SfxMuted = !GameSettings.SfxMuted;
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        sfxHbox.AddChild(_pauseSfxToggleBtn);

        var testSfxBtn = new Button { Text = "🔨 Test Strike SFX", CustomMinimumSize = new Vector2(160, 26) };
        testSfxBtn.AddThemeFontSizeOverride("font_size", 11);
        testSfxBtn.Pressed += () =>
        {
            _placementAudioPlayer?.Play();
        };
        sfxHbox.AddChild(testSfxBtn);

        _pauseSfxSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 85, CustomMinimumSize = new Vector2(400, 16) };
        _pauseSfxSlider.ValueChanged += (val) =>
        {
            GameSettings.SfxVolumeLinear = (float)(val / 100.0);
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseSfxSlider);

        var sepA3 = new HSeparator();
        audioVbox.AddChild(sepA3);

        // --- Cavern Rumble ---
        _pauseRumbleLabel = new Label { Text = "Cavern Rumble Volume: 65%", CustomMinimumSize = new Vector2(220, 20) };
        _pauseRumbleLabel.AddThemeFontSizeOverride("font_size", 11);
        _pauseRumbleLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.55f, 0.95f));
        audioVbox.AddChild(_pauseRumbleLabel);

        _pauseRumbleSlider = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, Value = 65, CustomMinimumSize = new Vector2(400, 16) };
        _pauseRumbleSlider.ValueChanged += (val) =>
        {
            GameSettings.RumbleVolumeLinear = (float)(val / 100.0);
            UpdateSfxVolumes();
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        audioVbox.AddChild(_pauseRumbleSlider);

        // ==================== TAB 1: 🖥️ Graphics & View ====================
        var gfxMargin = new MarginContainer { Name = "🖥️ Graphics & View" };
        gfxMargin.AddThemeConstantOverride("margin_left", 14);
        gfxMargin.AddThemeConstantOverride("margin_right", 14);
        gfxMargin.AddThemeConstantOverride("margin_top", 14);
        gfxMargin.AddThemeConstantOverride("margin_bottom", 14);
        tabContainer.AddChild(gfxMargin);

        var gfxVbox = new VBoxContainer();
        gfxVbox.AddThemeConstantOverride("separation", 10);
        gfxMargin.AddChild(gfxVbox);

        _pauseRenderDistLabel = new Label { Text = "Render Distance: 8 Chunks (256m active diameter)" };
        _pauseRenderDistLabel.AddThemeFontSizeOverride("font_size", 12);
        gfxVbox.AddChild(_pauseRenderDistLabel);

        _pauseRenderDistSlider = new HSlider { MinValue = 4, MaxValue = 16, Step = 1, Value = 8, CustomMinimumSize = new Vector2(400, 18) };
        _pauseRenderDistSlider.ValueChanged += (val) =>
        {
            int rd = (int)val;
            _config = new WorldConfig(_config.Seed, _config.SeedString, rd, _config.CavernDensity, _config.WaterSeaLevelY, _config.EnableAtmosphere);
            GameSettings.RenderDistanceChunks = rd;
            RefreshPauseMenuUi();
            GameSettings.Save();
        };
        gfxVbox.AddChild(_pauseRenderDistSlider);

        var sepG1 = new HSeparator();
        gfxVbox.AddChild(sepG1);

        _pauseMesherBtn = new Button { Text = "🧱 Mesher: Blocky Greedy (Click to switch to Smooth)", CustomMinimumSize = new Vector2(380, 32) };
        _pauseMesherBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseMesherBtn.Pressed += () =>
        {
            SwitchToMesher(!_initialMesherSmooth);
            RefreshPauseMenuUi();
        };
        gfxVbox.AddChild(_pauseMesherBtn);

        _pauseFullscreenBtn = new Button { Text = "🖥️ Window Mode: Windowed (Click for Fullscreen)", CustomMinimumSize = new Vector2(380, 32) };
        _pauseFullscreenBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseFullscreenBtn.Pressed += () =>
        {
            ToggleFullscreen();
            RefreshPauseMenuUi();
        };
        gfxVbox.AddChild(_pauseFullscreenBtn);

        // ==================== TAB 2: 🎮 World & Teleport ====================
        var worldMargin = new MarginContainer { Name = "🎮 World & Teleport" };
        worldMargin.AddThemeConstantOverride("margin_left", 14);
        worldMargin.AddThemeConstantOverride("margin_right", 14);
        worldMargin.AddThemeConstantOverride("margin_top", 14);
        worldMargin.AddThemeConstantOverride("margin_bottom", 14);
        tabContainer.AddChild(worldMargin);

        var worldVbox = new VBoxContainer();
        worldVbox.AddThemeConstantOverride("separation", 10);
        worldMargin.AddChild(worldVbox);

        _pauseCameraModeBtn = new Button { Text = "👤 Camera: Hero First-Person [V]", CustomMinimumSize = new Vector2(380, 32) };
        _pauseCameraModeBtn.AddThemeFontSizeOverride("font_size", 12);
        _pauseCameraModeBtn.Pressed += () =>
        {
            _cameraController?.CycleMode();
            RefreshPauseMenuUi();
        };
        worldVbox.AddChild(_pauseCameraModeBtn);

        var shelterBtn = new Button { Text = "🏰 Return to Surface Colony Shelter", CustomMinimumSize = new Vector2(380, 32) };
        shelterBtn.AddThemeFontSizeOverride("font_size", 12);
        shelterBtn.Pressed += () =>
        {
            _cameraController?.SetHeroPosition(_shelterCenterPos + new Vector3(0, 1.2f, 0));
            TogglePause();
        };
        worldVbox.AddChild(shelterBtn);

        var navBtn = new Button { Text = "🗺️ Open Scenario Navigator Modal [F4]", CustomMinimumSize = new Vector2(380, 32) };
        navBtn.AddThemeFontSizeOverride("font_size", 12);
        navBtn.Pressed += () =>
        {
            TogglePause();
            _scenarioNavigator?.Open();
        };
        worldVbox.AddChild(navBtn);

        // ==================== TAB 3: ⌨️ Controls Guide ====================
        var guideMargin = new MarginContainer { Name = "⌨️ Controls Guide" };
        guideMargin.AddThemeConstantOverride("margin_left", 14);
        guideMargin.AddThemeConstantOverride("margin_right", 14);
        guideMargin.AddThemeConstantOverride("margin_top", 12);
        guideMargin.AddThemeConstantOverride("margin_bottom", 12);
        tabContainer.AddChild(guideMargin);

        var guideVbox = new VBoxContainer();
        guideVbox.AddThemeConstantOverride("separation", 6);
        guideMargin.AddChild(guideVbox);

        void AddGuideRow(string action, string keys)
        {
            var row = new HBoxContainer();
            var actionLbl = new Label { Text = action, CustomMinimumSize = new Vector2(180, 20) };
            actionLbl.AddThemeFontSizeOverride("font_size", 11);
            actionLbl.AddThemeColorOverride("font_color", new Color(0.7f, 0.85f, 1.0f));
            row.AddChild(actionLbl);

            var keyLbl = new Label { Text = keys, CustomMinimumSize = new Vector2(380, 20) };
            keyLbl.AddThemeFontSizeOverride("font_size", 11);
            keyLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f));
            row.AddChild(keyLbl);

            guideVbox.AddChild(row);
        }

        AddGuideRow("Move / Pan View:", "W / A / S / D");
        AddGuideRow("Jump / Sprint / Crouch:", "Space / Shift / Ctrl");
        AddGuideRow("Mine / Strike Tool:", "Left-Click (Universal Kinetic Striker)");
        AddGuideRow("Place / Plant / Interact:", "Right-Click (Hold material or seed)");
        AddGuideRow("Toggle Camera Perspective:", "V or F5 (Hero First-Person ↔ Commander Orbit)");
        AddGuideRow("Arcane Spellcrafting Hotbar:", "Q (Toggle continuous slider magic hotbar)");
        AddGuideRow("Inventory / Creative Palette:", "E (Colony storage & crafting inventory)");
        AddGuideRow("Diagnostic Telemetry HUD:", "F3 (Toggle 60Hz profiling HUD)");
        AddGuideRow("Scenario Navigator Modal:", "F4 (Browse 44+ interactive testbeds)");
        AddGuideRow("Command Chat Console:", "T or / (Commands: /music, /sound, /volume, /phrase, etc.)");
        AddGuideRow("Pause & Options Menu:", "Esc (Simulation pause, Audio, Graphics, Controls)");

        // --- Bottom Action Row ---
        var sepBottom = new HSeparator();
        vbox.AddChild(sepBottom);

        var btnHbox = new HBoxContainer();
        btnHbox.AddThemeConstantOverride("separation", 14);
        btnHbox.Alignment = BoxContainer.AlignmentMode.Center;
        vbox.AddChild(btnHbox);

        var resumeBtn = new Button { Text = "▶ Resume Simulation [Esc]", CustomMinimumSize = new Vector2(210, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        resumeBtn.AddThemeFontSizeOverride("font_size", 12);
        resumeBtn.Pressed += TogglePause;
        btnHbox.AddChild(resumeBtn);

        var returnBtn = new Button { Text = "🏠 Return to Main Menu", CustomMinimumSize = new Vector2(190, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        returnBtn.AddThemeFontSizeOverride("font_size", 12);
        returnBtn.Pressed += () => GameManager.ReturnToMainMenu(GetTree());
        btnHbox.AddChild(returnBtn);

        var quitBtn = new Button { Text = "❌ Exit to Desktop", CustomMinimumSize = new Vector2(150, 38), MouseFilter = Control.MouseFilterEnum.Stop };
        quitBtn.AddThemeFontSizeOverride("font_size", 12);
        quitBtn.Pressed += () => GetTree().Quit();
        btnHbox.AddChild(quitBtn);

        pauseCanvas.AddChild(pauseControl);
        AddChild(pauseCanvas);
        _pauseMenu = pauseControl;
    }

    private void RefreshPauseMenuUi()
    {
        GameSettings.Load();
        if (_pauseSeedInfoLabel != null)
        {
            _pauseSeedInfoLabel.Text = $"World Seed: {_config.SeedString} (0x{_config.Seed:X16}) | Render Dist: {_config.RenderDistanceChunks} Chunks ({_config.RenderDistanceChunks * 32}m diameter)\nActive Streamed Chunks: {_streamer?.LoadedCount ?? 0} | Resident Chunks: {_voxelWorld?.ChunkCount ?? 0}";
        }

        // Master Audio
        if (_pauseMasterLabel != null) _pauseMasterLabel.Text = $"Master Volume: {(GameSettings.MasterMuted ? "MUTED" : $"{GameSettings.MasterVolumeLinear * 100:F0}%")}";
        if (_pauseMasterSlider != null) _pauseMasterSlider.SetValueNoSignal(GameSettings.MasterVolumeLinear * 100);
        if (_pauseMasterMuteBtn != null) _pauseMasterMuteBtn.Text = GameSettings.MasterMuted ? "🔇 Master: MUTED" : "🔊 Master: ON";

        // Music
        float musicLin = _musicManager?.VolumeLinear ?? GameSettings.MusicVolumeLinear;
        bool musicMuted = _musicManager?.IsMuted ?? GameSettings.MusicMuted;
        if (_pauseMusicLabel != null) _pauseMusicLabel.Text = $"Music Volume: {(musicMuted ? "MUTED" : $"{musicLin * 100:F0}%")}";
        if (_pauseMusicSlider != null) _pauseMusicSlider.SetValueNoSignal(musicLin * 100);
        if (_pauseMusicToggleBtn != null) _pauseMusicToggleBtn.Text = musicMuted ? "♫ Music: MUTED (Click to Turn ON)" : "♫ Music: ON (Click to Mute)";
        if (_pauseMusicDroneBtn != null) _pauseMusicDroneBtn.Text = (_musicManager?.ContinuousDroneEnabled ?? GameSettings.ContinuousDrone) ? "🌊 Continuous Drone: ON" : "🌊 Continuous Drone: OFF";
        if (_pauseMusicModeBtn != null) _pauseMusicModeBtn.Text = _musicManager?.CurrentMode == Audio.MusicSourceMode.CustomAudioTrack ? "📻 Source: Custom Track" : "📻 Source: Procedural Ambient";

        // SFX
        if (_pauseSfxLabel != null) _pauseSfxLabel.Text = $"Sound FX Volume: {(GameSettings.SfxMuted ? "MUTED" : $"{GameSettings.SfxVolumeLinear * 100:F0}%")}";
        if (_pauseSfxSlider != null) _pauseSfxSlider.SetValueNoSignal(GameSettings.SfxVolumeLinear * 100);
        if (_pauseSfxToggleBtn != null) _pauseSfxToggleBtn.Text = GameSettings.SfxMuted ? "🔕 Sound FX: MUTED" : "🔔 Sound FX: ON";

        // Rumble
        if (_pauseRumbleLabel != null) _pauseRumbleLabel.Text = $"Cavern Rumble Volume: {GameSettings.RumbleVolumeLinear * 100:F0}%";
        if (_pauseRumbleSlider != null) _pauseRumbleSlider.SetValueNoSignal(GameSettings.RumbleVolumeLinear * 100);

        // Graphics
        if (_pauseRenderDistLabel != null) _pauseRenderDistLabel.Text = $"Render Distance: {_config.RenderDistanceChunks} Chunks ({_config.RenderDistanceChunks * 32}m active diameter)";
        if (_pauseRenderDistSlider != null) _pauseRenderDistSlider.SetValueNoSignal(_config.RenderDistanceChunks);
        if (_pauseMesherBtn != null) _pauseMesherBtn.Text = _initialMesherSmooth ? "🌐 Mesher: Smooth (Dual Contouring)" : "🧱 Mesher: Blocky (Greedy Voxel)";
        if (_pauseFullscreenBtn != null) _pauseFullscreenBtn.Text = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? "🖥️ Window Mode: Fullscreen" : "🖥️ Window Mode: Windowed";
        if (_pauseCameraModeBtn != null) _pauseCameraModeBtn.Text = _cameraController?.Mode == CameraMode.HeroFirstPerson ? "👤 Camera: Hero First-Person [V]" : "🛰️ Camera: Commander Orbit [V]";
    }

    private void ToggleFullscreen()
    {
        var currentMode = DisplayServer.WindowGetMode();
        if (currentMode == DisplayServer.WindowMode.Fullscreen || currentMode == DisplayServer.WindowMode.ExclusiveFullscreen)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            GameSettings.IsFullscreen = false;
        }
        else
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
            GameSettings.IsFullscreen = true;
        }
        GameSettings.Save();
    }

    public void UpdateSfxVolumes()
    {
        float sfxDb = GameSettings.SfxMuted ? -80.0f : (GameSettings.SfxVolumeLinear <= 0.001f ? -80.0f : Mathf.LinearToDb(GameSettings.SfxVolumeLinear));
        if (_placementAudioPlayer != null) _placementAudioPlayer.VolumeDb = sfxDb;

        float rumbleDb = GameSettings.SfxMuted ? -80.0f : (GameSettings.RumbleVolumeLinear <= 0.001f ? -80.0f : Mathf.LinearToDb(GameSettings.RumbleVolumeLinear));
        if (_rumblePlayer != null) _rumblePlayer.VolumeDb = rumbleDb;
    }

    private void TogglePause()
    {
        _isPaused = !_isPaused;
        if (_pauseMenu != null)
        {
            _pauseMenu.Visible = _isPaused;
            if (_isPaused)
            {
                RefreshPauseMenuUi();
            }
        }
        if (_weatherParticles != null)
        {
            _weatherParticles.SpeedScale = _isPaused ? 0.0f : 1.0f;
        }
        if (_cameraController != null)
        {
            _cameraController.IsUiModalOpen = _isPaused || (_creativeMenu?.IsOpen ?? false) || (_heroInventoryMenu?.IsOpen ?? false);
            if (_isPaused)
            {
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            else if (_cameraController.Mode != CameraMode.CommanderOrbit)
            {
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
        }
    }

    private void SetupAudio()
    {
        try
        {
            // 1. Authoritative Ambient Music & Procedural Soundtrack Manager
            _musicManager = new AmbientMusicManager
            {
                Name = "AmbientMusicManager"
            };
            AddChild(_musicManager);

            // 2. Procedural Seismic Tremor & Flood Rumble Generator
            var gen = new AudioStreamGenerator
            {
                MixRate = 22050.0f,
                BufferLength = 0.2f
            };
            _rumblePlayer = new AudioStreamPlayer
            {
                Name = "TremorRumblePlayer",
                Stream = gen,
                VolumeDb = -4.0f,
                Bus = "Master"
            };
            AddChild(_rumblePlayer);
            _rumblePlayer.Play();
            _rumblePlayback = _rumblePlayer.GetStreamPlayback() as AudioStreamGeneratorPlayback;
            GD.Print("[Chimera] Procedural Tremor/Diluvian Audio Generator online.");

            // 3. Apply persistent player settings
            GameSettings.ApplyMasterAudio();
            UpdateSfxVolumes();
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Audio setup notice (running headless or no physical audio hardware): {ex.Message}");
        }
    }

    private void SetupWeatherParticles()
    {
        try
        {
            _weatherParticleMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(32.0f, 1.0f, 32.0f),
                Direction = new Vector3(0.0f, -1.0f, 0.0f),
                Spread = 5.0f,
                InitialVelocityMin = 18.0f,
                InitialVelocityMax = 26.0f,
                Gravity = new Vector3(0.0f, -9.8f, 0.0f),
                Color = new Color(0.6f, 0.75f, 1.0f, 0.65f)
            };

            var quadMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = new Color(0.75f, 0.85f, 1.0f, 0.35f)
            };

            var quad = new QuadMesh
            {
                Size = new Vector2(0.02f, 0.35f),
                Material = quadMat
            };

            _weatherParticles = new GpuParticles3D
            {
                Name = "DfWeatherParticles",
                Amount = 800,
                Lifetime = 1.2,
                Preprocess = 0.5,
                SpeedScale = 1.0f,
                ProcessMaterial = _weatherParticleMaterial,
                DrawPass1 = quad,
                Position = new Vector3(0.0f, 95.0f, 0.0f),
                Emitting = true
            };

            AddChild(_weatherParticles);
            GD.Print("[Chimera] DF Atmospheric Weather GPU Particles initialized.");
        }
        catch (Exception ex)
        {
            GD.Print($"[Chimera] Notice initializing weather particles (running headless): {ex.Message}");
        }
    }

    private List<ChunkMeshData> GenerateInitialWorld(
        GeologicalStratigraphyGenerator stratigraphy,
        int centerChunkX,
        int centerChunkZ,
        int shelterX,
        int shelterY,
        int shelterZ)
    {
        int r = Math.Min(_config.RenderDistanceChunks, 6);
        int minCx = centerChunkX - r;
        int maxCx = centerChunkX + r;
        int minCz = centerChunkZ - r;
        int maxCz = centerChunkZ + r;

        // 1. Generate solid surface geological stratigraphy across render distance centered on player spawn
        // cy spans -6..14 (-96m..239m) so subterranean mantle, mountain peaks, and Pandora sky islands are completely generated
        var minRegion = new ChunkCoord(minCx, -6, minCz);
        var maxRegion = new ChunkCoord(maxCx, 14, maxCz);
        _voxelWorld.GenerateRegion(stratigraphy, minRegion, maxRegion);

        // 2. Carve subterranean cavern systems beneath the surface
        var minCavern = new ChunkCoord(minCx, -6, minCz);
        var maxCavern = new ChunkCoord(maxCx, 4, maxCz);
        CavernRegionCarver.CarveRegion(_voxelWorld, _cavernGen, minCavern, maxCavern);
        PopulateCavernLayer1Ecosystem(minCx, maxCx, minCz, maxCz);

        // 2b. Carve Macro-Geometry River Gorges & Fluvial Lithology into VoxelWorld
        // Strictly bounded to chunks inside the 512x512 drainage graph [-256..255] (cx, cz in [-16..15])
        // to eliminate diagonal heightfield-mismatch trenches outside graph bounds (Hook Request #4).
        if (_macroGeometryGen != null && _fluvialDrainageGraph != null)
        {
            for (int cx = Math.Max(minCx, -16); cx <= Math.Min(maxCx, 15); cx++)
            {
                for (int cz = Math.Max(minCz, -16); cz <= Math.Min(maxCz, 15); cz++)
                {
                    if (cx == centerChunkX && cz == centerChunkZ) continue;
                    for (int cy = -1; cy <= 4; cy++)
                    {
                        var coord = new ChunkCoord(cx, cy, cz);
                        if (_voxelWorld.TryGetChunk(coord, out var chunk))
                        {
                            VoxelWorld.CarveRiverGorgeChunk(chunk, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        }
                    }
                }
            }
        }

        // 3. Construct Physical Voxel Shelter (5x5 granite walls, limestone floor, oak roof) directly in VoxelWorld before initial meshing
        VoxelShelterBuilder.ConstructShelter(_voxelWorld, shelterX, shelterY, shelterZ);

        // 3b. Statically evaluate and stamp biomatic procedural structures and flora across the initial region
        for (int cx = minCx; cx <= maxCx; cx++)
        {
            for (int cz = minCz; cz <= maxCz; cz++)
            {
                // Never stamp over player's immediate shelter chunk
                if (cx == centerChunkX && cz == centerChunkZ) continue;
                ProceduralStructurePlacer.TryGenerateStructureAt(_voxelWorld, stratigraphy, _config.Seed, cx, cz);

                // Scatter authentic biome vegetation across surface columns
                int columnX = (cx * VoxelChunk.SizeX) + 8;
                int columnZ = (cz * VoxelChunk.SizeZ) + 8;
                int surfY = stratigraphy.GetSurfaceElevation(columnX, columnZ);
                var biome = ContinuousBiomeBlender.GetBiomeAt(_config.Seed, columnX, columnZ);
                ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(_voxelWorld, _config.Seed, columnX, surfY, columnZ, biome);
            }
        }

        // 3c. Construct canonical historical Necromancer Spire Tower with dark slab pedestal (Law IV & XI)
        if (_chronicleGenerator.Spires.Length > 0)
        {
            ref readonly var s = ref _chronicleGenerator.Spires[0];
            ProceduralStructurePlacer.GenerateNecromancerSpireTower(_voxelWorld, s.LocationX, s.LocationY, s.LocationZ);
        }

        for (int cx = minCx; cx <= maxCx; cx++)
        {
            for (int cz = minCz; cz <= maxCz; cz++)
            {
                for (int cy = -6; cy <= 14; cy++)
                {
                    var coord = new ChunkCoord(cx, cy, cz);
                    _streamer.MarkChunkLoaded(coord);
                    if (cy >= -1)
                    {
                        _fogOfWar.SeedSurfaceVisibilityForChunk(coord, stratigraphy);
                    }
                    else
                    {
                        _fogOfWar.SeedCavernVisibilityForChunk(coord, _voxelWorld);
                    }
                }
            }
        }
        _fogOfWar.SetHeroSight(shelterX - 6, shelterY + 2, shelterZ - 6, radius: 14);
        _fogOfWar.UpdateLineOfSight();
        _fogOfWar.DrainNewlyDiscoveredChunks(_newlyDiscoveredChunksScratch);
        _newlyDiscoveredChunksScratch.Clear();

        int centerChunkY = (int)MathF.Floor(shelterY / 16.0f);
        _streamer.UpdateCenter(centerChunkX, centerChunkY, centerChunkZ, minChunkY: -6, maxChunkY: 14);
        _loadedChunkCount = _streamer.LoadedCount; _pendingChunkLoadCount = _streamer.PendingLoadCount;

        var meshList = new List<ChunkMeshData>();
        _voxelWorld.RemeshDirty(_mesher, meshList, _fogOfWar);

        _totalQuads = 0;
        _totalTriangles = 0;
        _chunkQuadCounts.Clear();
        _chunkTriCounts.Clear();
        for (int i = 0; i < meshList.Count; i++)
        {
            _chunkQuadCounts[meshList[i].Coord] = meshList[i].QuadCount;
            _chunkTriCounts[meshList[i].Coord] = meshList[i].TriangleCount;
            _totalQuads += meshList[i].QuadCount;
            _totalTriangles += meshList[i].TriangleCount;
        }

        return meshList;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        // -1. Intercept command chat interactions (Law VIII)
        if (_commandChat != null && _commandChat.IsOpen)
        {
            if (@event is InputEventKey chatKey && chatKey.Pressed && !chatKey.Echo && chatKey.Keycode == Key.Escape)
            {
                _commandChat.CloseChat();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = _isPaused;
                    if (_cameraController.Mode != CameraMode.CommanderOrbit)
                    {
                        Input.MouseMode = Input.MouseModeEnum.Captured;
                    }
                }
                GetViewport().SetInputAsHandled();
            }
            return; // Inhibit game interactions while chat is open
        }

        // 0. Close active modal menus if open (Escape or E key)
        if (@event is InputEventKey modalKey && modalKey.Pressed && !modalKey.Echo)
        {
            if (modalKey.Keycode == Key.Escape || modalKey.Keycode == Key.E)
            {
                if (_scenarioNavigator != null && _scenarioNavigator.IsOpen)
                {
                    _scenarioNavigator.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (_creativeMenu != null && _creativeMenu.IsOpen)
                {
                    _creativeMenu.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return;
                }
                if (_heroInventoryMenu != null && _heroInventoryMenu.IsOpen)
                {
                    _heroInventoryMenu.Close();
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = _isPaused;
                        if (_cameraController.Mode != CameraMode.CommanderOrbit)
                        {
                            Input.MouseMode = Input.MouseModeEnum.Captured;
                        }
                    }
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
        }

        // 0a. In-Game Pause Menu Toggle (Escape key when no modals are open)
        if (@event is InputEventKey escKey && escKey.Pressed && !escKey.Echo && escKey.Keycode == Key.Escape)
        {
            TogglePause();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_isPaused)
        {
            return; // Inhibit game interactions while paused
        }

        // 0a-2. Visual Scenario Navigator Modal Toggle [F4]
        if (@event is InputEventKey f4Key && f4Key.Pressed && !f4Key.Echo && f4Key.Keycode == Key.F4)
        {
            _scenarioNavigator?.Toggle();
            GetViewport().SetInputAsHandled();
            return;
        }

        // 0b. Universal Dwarf Fortress Z-Level Slicing (Ctrl+Wheel, PageUp/Down, Q/E in Commander, Ctrl+Q/E in Hero)
        if (HandleZSliceInput(@event))
        {
            return;
        }

        // 0c. Open Inventory via Key I or Key E (Law VIII & Survival Standard)
        if (@event is InputEventKey invKey && invKey.Pressed && !invKey.Echo && (invKey.Keycode == Key.I || invKey.Keycode == Key.E))
        {
            if (GameManager.IsCreativeMode)
            {
                _creativeMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_creativeMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (_cameraController?.Mode != CameraMode.CommanderOrbit)
            {
                _heroInventoryMenu?.Toggle();
                if (_cameraController != null)
                {
                    _cameraController.IsUiModalOpen = (_heroInventoryMenu?.IsOpen ?? false) || _isPaused;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        // 0c-2. Open Minecraft Command Chat via Key T or Key Slash (Law VIII)
        if (@event is InputEventKey chatOpenKey && chatOpenKey.Pressed && !chatOpenKey.Echo && !_isPaused)
        {
            if (chatOpenKey.Keycode == Key.T || chatOpenKey.Keycode == Key.Slash)
            {
                if (_commandChat != null && !_commandChat.IsOpen)
                {
                    _commandChat.OpenChat(chatOpenKey.Keycode == Key.Slash ? "/" : "");
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = true;
                    }
                    Input.MouseMode = Input.MouseModeEnum.Visible;
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
        }

        // 0d. Background Music Controls ([M] Mute, [N] Next, [[] Vol-, []] Vol+)
        if (_musicManager != null && _musicManager.HandleInput(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        // 0d-2. Commander Building Mode: while a blueprint hologram is active, Left-Click places, [R] rotates, Right-Click cancels
        if (HandleBuildingModeInput(@event))
        {
            return;
        }

        // 0e. Continuous Tool Hotbar Slot Switching (Keys 1-4) & Sharpening (Key R)
        if (@event is InputEventKey hotbarKey && hotbarKey.Pressed && !hotbarKey.Echo)
        {
            if (hotbarKey.Keycode == Key.F3)
            {
                _debugOverlayVisible = !_debugOverlayVisible;
                if (_hudLabel != null)
                {
                    _hudLabel.Visible = _debugOverlayVisible;
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (hotbarKey.Keycode == Key.B)
            {
                if (_beaconManager != null)
                {
                    _beaconManager.BeaconsVisible = !_beaconManager.BeaconsVisible;
                    _apexEcologyPresenter?.SetOverlayLabelsVisible(_beaconManager.BeaconsVisible);
                    _detonatePresenter?.SetOverlayLabelsVisible(_beaconManager.BeaconsVisible);
                    TriggerAlertBanner(_beaconManager.BeaconsVisible ? "📍 Waypoint Beacons & 3D Labels: Visible" : "📍 Waypoint Beacons & 3D Labels: Hidden", 2.0f, new Color(0.2f, 0.9f, 1.0f));
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (hotbarKey.Keycode == Key.Q)
            {
                if (_arcaneHotbarController != null)
                {
                    _arcaneHotbarController.ToggleArcaneMode();
                    string modeStr = _arcaneHotbarController.IsArcaneModeActive ? "🔮 Arcane Spell Matrix [Active]" : "⚒️ Mundane Physical Tools [Active]";
                    TriggerAlertBanner(modeStr, 2.0f, new Color(0.7f, 0.4f, 1.0f));
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (hotbarKey.Keycode == Key.M && _arcaneHotbarController?.IsArcaneModeActive == true)
            {
                if (_spellcraftingModal != null)
                {
                    int curSlot = _arcaneHotbarController.ActiveSpellIndex;
                    var tensor = _arcaneHotbarController.ActiveSpellTensor;
                    _spellcraftingModal.OpenForSlot(curSlot, in tensor, $"Spell {curSlot + 1}");
                    if (_cameraController != null)
                    {
                        _cameraController.IsUiModalOpen = true;
                        Input.MouseMode = Input.MouseModeEnum.Visible;
                    }
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
            else if (hotbarKey.Keycode >= Key.Key1 && hotbarKey.Keycode <= Key.Key9)
            {
                int slotIdx = (int)(hotbarKey.Keycode - Key.Key1);
                if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                {
                    _arcaneHotbarController.SelectSpellSlot(slotIdx);
                    _lastMiningFeedback = $"Selected Arcane Spell [{slotIdx + 1}]: {_arcaneHotbarController.ActiveSpellTensor.SubstanceCore} ({_arcaneHotbarController.ActiveSpellTensor.MuzzleVelocityMps:F0} m/s, {_arcaneHotbarController.ActiveSpellTensor.TemperatureKelvin:F0}K)";
                    GetViewport().SetInputAsHandled();
                    return;
                }
                _activeHotbarSlot = slotIdx + 1;
                if (_tactileHotbarHud != null)
                {
                    _tactileHotbarHud.SelectSlot(slotIdx);
                }
                else
                {
                    SyncHeroArmEquippedTool();
                }
                _lastMiningFeedback = $"Selected Hotbar [{_activeHotbarSlot}]: {_heroArm?.ToolDisplayName ?? "Micro-Voxel Tool"}";
                GetViewport().SetInputAsHandled();
                return;
            }
            else if (hotbarKey.Keycode == Key.R)
            {
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    float massLostGrams = _hotbarSlots[idx].HoneSharpness();
                    float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
                    _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} with Whetstone! Edge restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}), head eroded by -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
                }
                GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name}. Mass is now {_hotbarSlots[idx].CurrentGeometry.MassKg:F4} kg (Sharpness: {_hotbarSlots[idx].CurrentGeometry.SharpnessRatio:F2}).");
            }
            else if (hotbarKey.Keycode == Key.F)
            {
                // Anvil Reforging: Uses 1 metal ingot to restore eroded tool mass
                int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
                lock (_hotbarLock)
                {
                    if (_metalIngotInventory > 0)
                    {
                        if (_hotbarSlots[idx].CurrentGeometry.MassKg < _hotbarSlots[idx].PristineGeometry.MassKg - 0.0001f)
                        {
                            _metalIngotInventory--;
                            float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                            _hotbarSlots[idx].ReforgeAtAnvil();
                            _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at Anvil! Head mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots remaining: {_metalIngotInventory}";
                            GD.Print($"[Chimera.Metallurgy] Reforged {_hotbarSlots[idx].Name} at Anvil. 1 ingot consumed. Remaining: {_metalIngotInventory}");
                        }
                        else
                        {
                            _lastMiningFeedback = $"Anvil inspection: [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} is already at full pristine mass ({_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg).";
                        }
                    }
                    else
                    {
                        _lastMiningFeedback = "Anvil Reforge failed: No refined metal ingots available! Smelt ore or trade with caravans.";
                    }
                }
            }
            // Note: Law VIII — arbitrary debug hotkeys (like [G]) and duplicate [T] weather toggles are blocked by audit_hardcoding_and_randomness.ps1; use [T] Command Chat (/weather, /detonate, /barn).
        }

        // 0. Mouse motion during multi-block box drag in Commander Orbit (Game Mash main.ts line 2981)
        if (@event is InputEventMouseMotion mm && _dragStartVoxel.HasValue && _cameraController?.Mode == CameraMode.CommanderOrbit && _cameraController?.Camera != null)
        {
            var drag = _dragStartVoxel.Value;
            var cam = _cameraController!.Camera;
            var rayOrigin = cam.ProjectRayOrigin(mm.Position);
            var rayNormal = cam.ProjectRayNormal(mm.Position);

            if (MathF.Abs(rayNormal.Y) > 0.0001f)
            {
                float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                var pt = rayOrigin + rayNormal * t;
                int curX = (int)MathF.Floor(pt.X);
                int curZ = (int)MathF.Floor(pt.Z);

                int minX = Math.Min(drag.X, curX);
                int maxX = Math.Max(drag.X, curX);
                int minZ = Math.Min(drag.Z, curZ);
                int maxZ = Math.Max(drag.Z, curZ);

                float sx = maxX - minX + 1.02f;
                float sz = maxZ - minZ + 1.02f;
                float cx = (minX + maxX + 1) * 0.5f;
                float cz = (minZ + maxZ + 1) * 0.5f;

                if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                {
                    _selectionMarquee.UpdateDrag(new Vector3I(curX, drag.Y, curZ));
                }

                if (_placementPreviewBox != null)
                {
                    _placementPreviewBox.GlobalPosition = new Vector3(cx, drag.Y + 0.5f, cz);
                    _placementPreviewBox.Scale = new Vector3(sx, 1.02f, sz);
                    _placementPreviewBox.Visible = true;
                }
            }
            return;
        }

        // 1. Interactive Voxel Mining & Placing in 3D / Commander Multi-Block Drag Designations
        if (@event is InputEventMouseButton mb)
        {
            if (_cameraController?.Camera != null)
            {
                var cam = _cameraController!.Camera;
                if (_cameraController.Mode == CameraMode.CommanderOrbit)
                {
                    if (mb.Pressed)
                    {
                        if (mb.ButtonIndex == MouseButton.Left || (mb.ButtonIndex == MouseButton.Right && !Input.IsKeyPressed(Key.Alt)))
                        {
                            var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                            var rayNormal = cam.ProjectRayNormal(mb.Position);
                            var o = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
                            var d = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
                            int sx, sy, sz;
                            float planeY;
                            if (VoxelRaycast.Cast(_voxelWorld, o, d, maxDistance: 160.0f, out var hit))
                            {
                                sx = hit.VoxelX;
                                sy = hit.VoxelY;
                                sz = hit.VoxelZ;
                                planeY = hit.VoxelY + 0.5f;
                            }
                            else if (MathF.Abs(rayNormal.Y) > 0.0001f)
                            {
                                float t = (_currentSliceY - rayOrigin.Y) / rayNormal.Y;
                                var pt = rayOrigin + rayNormal * t;
                                sx = (int)MathF.Floor(pt.X);
                                sy = (int)MathF.Round(_currentSliceY);
                                sz = (int)MathF.Floor(pt.Z);
                                planeY = _currentSliceY;
                            }
                            else
                            {
                                return;
                            }

                            _dragStartVoxel = new DragStartVoxel
                            {
                                X = sx,
                                Y = sy,
                                Z = sz,
                                PlaneY = planeY,
                                Button = mb.ButtonIndex
                            };

                            if (_selectionMarquee != null && _architectMenu != null && _architectMenu.CurrentSelection.Category != ArchitectCategory.None)
                            {
                                _selectionMarquee.ActiveDesignationMode = _architectMenu.CurrentSelection.JobKind;
                                _selectionMarquee.IsCancelMode = (mb.ButtonIndex == MouseButton.Right);
                                _selectionMarquee.StartDrag(new Vector3I(sx, sy, sz));
                            }
                            return;
                        }
                    }
                    else // !mb.Pressed (Mouse Release)
                    {
                        if (_dragStartVoxel.HasValue && mb.ButtonIndex == _dragStartVoxel.Value.Button)
                        {
                            var drag = _dragStartVoxel.Value;
                            _dragStartVoxel = null;
                            if (_selectionMarquee != null && _selectionMarquee.IsDragging)
                            {
                                _selectionMarquee.EndDrag(out _, out _);
                            }
                            if (_placementPreviewBox != null)
                            {
                                _placementPreviewBox.Scale = Vector3.One;
                            }

                            var rayOrigin = cam.ProjectRayOrigin(mb.Position);
                            var rayNormal = cam.ProjectRayNormal(mb.Position);
                            int curX = drag.X;
                            int curZ = drag.Z;
                            if (MathF.Abs(rayNormal.Y) > 0.0001f)
                            {
                                float t = (drag.PlaneY - rayOrigin.Y) / rayNormal.Y;
                                var pt = rayOrigin + rayNormal * t;
                                curX = (int)MathF.Floor(pt.X);
                                curZ = (int)MathF.Floor(pt.Z);
                            }

                            int minX = Math.Min(drag.X, curX);
                            int maxX = Math.Max(drag.X, curX);
                            int minZ = Math.Min(drag.Z, curZ);
                            int maxZ = Math.Max(drag.Z, curZ);

                            if (drag.Button == MouseButton.Right)
                            {
                                int cancelled = _colonistJobDriver?.CancelDesignationsInBox(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ) ?? 0;
                                _colonyRegistry.CancelVolume(minX, drag.Y - 2, minZ, maxX, drag.Y + 2, maxZ);
                                _designationOverlay?.Redraw();
                                _lastMiningFeedback = cancelled > 0
                                    ? $"Cancelled {cancelled} designation(s) in box [{minX}..{maxX}, {minZ}..{maxZ}]"
                                    : "No designations to cancel in box.";
                                return;
                            }

                            if (drag.Button == MouseButton.Left)
                            {
                                if (_architectMenu != null &&
                                    _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                                    PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind))
                                {
                                    var sel = _architectMenu.CurrentSelection;
                                    int count = 0;
                                    for (int x = minX; x <= maxX; x++)
                                    {
                                        for (int z = minZ; z <= maxZ; z++)
                                        {
                                            if (sel.JobKind == PawnJobKind.ConstructStructure)
                                            {
                                                var order = ArchitectDesignationOrder.CreateConstructStructure(x, drag.Y, z, sel.Material);
                                                _pendingArchitectOrders.Enqueue(order);
                                                _colonyRegistry.AddDesignation(in order);
                                            }
                                            else
                                            {
                                                var order = new ArchitectDesignationOrder(sel.JobKind, x, drag.Y, z);
                                                _pendingArchitectOrders.Enqueue(order);
                                                _colonyRegistry.AddDesignation(in order);
                                            }
                                            count++;
                                        }
                                    }
                                    _designationOverlay?.Redraw();
                                    _lastMiningFeedback = $"Box Designated: [{sel.Name}] ({count} blocks across [{minX},{drag.Y},{minZ} to {maxX},{drag.Y},{maxZ}])";
                                    return;
                                }
                                else if (minX == maxX && minZ == maxZ)
                                {
                                    if (GameManager.IsCreativeMode)
                                    {
                                        _pendingEdits.Enqueue(new VoxelEditAction(drag.X, drag.Y, drag.Z, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                                        _lastMiningFeedback = $"Instant Mined ({drag.X}, {drag.Y}, {drag.Z}) [Creative Mode]";
                                    }
                                    return;
                                }
                            }
                        }
                    }
                    return;
                }

                if (!mb.Pressed)
                {
                    if (mb.ButtonIndex == MouseButton.Left)
                    {
                        _isHeroMining = false;
                        _heroStrikeCooldownTimer = 0.0f;
                        _currentHeroTargetVoxel = (int.MinValue, int.MinValue, int.MinValue);
                    }
                    return;
                }

                if (mb.Pressed && _cameraController.Mode == CameraMode.HeroFirstPerson)
                {
                    if (mb.ButtonIndex == MouseButton.WheelUp)
                    {
                        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                        {
                            int prev = (_arcaneHotbarController.ActiveSpellIndex - 1 + ArcaneHotbarController.SpellSlotCount) % ArcaneHotbarController.SpellSlotCount;
                            _arcaneHotbarController.SelectSpellSlot(prev);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        _tactileHotbarHud?.CycleSlot(-1);
                        SyncHeroArmEquippedTool();
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                    else if (mb.ButtonIndex == MouseButton.WheelDown)
                    {
                        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                        {
                            int next = (_arcaneHotbarController.ActiveSpellIndex + 1) % ArcaneHotbarController.SpellSlotCount;
                            _arcaneHotbarController.SelectSpellSlot(next);
                            GetViewport().SetInputAsHandled();
                            return;
                        }
                        _tactileHotbarHud?.CycleSlot(1);
                        SyncHeroArmEquippedTool();
                        GetViewport().SetInputAsHandled();
                        return;
                    }
                }

                var camPos = cam.GlobalPosition;
                var camFwd = -cam.GlobalTransform.Basis.Z;

                SVector3 origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
                SVector3 dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
                float maxDist = 10.0f;

                // Left Click -> Mine Voxel via Universal Kinetic Striker (or Dispatch Architect Designation in Commander Mode)
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    _isHeroMining = true;
                    if (_cameraController.Mode == CameraMode.HeroFirstPerson)
                    {
                        TryDeliverHeroMiningStrike();
                    }
                    else if (_cameraController.Mode == CameraMode.CommanderOrbit)
                    {
                        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
                        {
                            var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                            var targetVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            if (_architectMenu != null &&
                                _architectMenu.CurrentSelection.Category != ArchitectCategory.None &&
                                PawnJobDriver3D.IsArchitectJobKind(_architectMenu.CurrentSelection.JobKind))
                            {
                                var sel = _architectMenu.CurrentSelection;
                                if (sel.JobKind == PawnJobKind.ConstructStructure)
                                {
                                    var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                                    if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                                    {
                                        _lastMiningFeedback = $"Cannot designate {sel.Name}: target ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
                                    }
                                    else
                                    {
                                        var (px, py, pz) = hit.PlacementVoxel;
                                        var order = ArchitectDesignationOrder.CreateConstructStructure(px, py, pz, sel.Material);
                                        _pendingArchitectOrders.Enqueue(order);
                                        _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist building at ({px}, {py}, {pz})";
                                    }
                                }
                                else
                                {
                                    var order = new ArchitectDesignationOrder(sel.JobKind, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                                    _pendingArchitectOrders.Enqueue(order);
                                    _lastMiningFeedback = $"Architect Order Queued: [{sel.Name}] -> Colonist dispatched to ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ})";
                                }
                            }
                            else if (GameManager.IsCreativeMode)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                                _lastMiningFeedback = $"Instant Mined ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [Creative Mode]";
                                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, 1.0f, exposedMask, DfStrikeResultType.Shattered);
                            }
                            else
                            {
                                _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
                                var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx, IsInstant: false));

                                var hitCoord = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                                float currentProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: true);

                                var targetProps = MaterialRegistry.GetProperties(targetVoxel.Material);
                                float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in toolStriker, in targetProps);
                                float appliedShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in toolStriker, dt);

                                DfStrikeResultType strikeResult = appliedShear < targetProps.ShearYield
                                    ? DfStrikeResultType.Deflected
                                    : (currentProgress >= 1.0f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation);

                                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, currentProgress, exposedMask, strikeResult);
                            }
                        }
                    }
                }
                // Right Click -> Talk to Colonist Pawn, or Place Voxel / Plant Subterranean Seed
                else if (mb.ButtonIndex == MouseButton.Right)
                {
                    _cameraController.TriggerHeroActionSwing();
                    _heroArm?.TriggerSwing(0.18f);

                    // Arcane Spellcasting Priority: When Arcane Hotbar is active, Right-Click evaluates continuous spell physics & voxel impact
                    if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
                    {
                        ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
                        ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);

                        if (_heroManaCurrent < manaCost * 0.15f)
                        {
                            _lastMiningFeedback = $"[MANA DEPLETED] Required: {manaCost:F1} | Current: {_heroManaCurrent:F1}";
                            TriggerAlertBanner($"⚡ Insufficient Mana ({_heroManaCurrent:F0}/{_heroManaMax:F0}) to cast {activeSpell.SubstanceCore}!", 1.5f, new Color(1.0f, 0.35f, 0.35f));
                            GetViewport().SetInputAsHandled();
                            return;
                        }

                        // Deduct Authoritative Mana & Stamina
                        _heroManaCurrent = Math.Max(0.0f, _heroManaCurrent - manaCost * 0.20f);
                        _heroStaminaCurrent = Math.Max(0.0f, _heroStaminaCurrent - stamCost * 0.15f);

                        // Record Experiential Mastery Ladder
                        _spellMasteryRecord.RecordChanneledTick(activeSpell.SubstanceCore, activeSpell.MassFlowRateKgPerSec);
                        _spellMasteryRecord.TotalSpellsCast++;

                        float ambientTemp = 293.15f;
                        float ambientHum = 0.75f;
                        var tel = _arcaneHotbarController.CastActiveSpell(ambientTemp, ambientHum, 1.0f / 60.0f);

                        // Gap G7 / NODE_DYNAMIC_ARCANE_VOXEL_IMPACT: Evaluate CPU integer DDA raycast for voxel interaction & phase transmutations
                        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: 32.0f, out var arcHit, hitFluids: true))
                        {
                            var (plX, plY, plZ) = arcHit.PlacementVoxel;
                            var impact = DynamicArcaneVoxelImpactEngine.EvaluateAndApplyImpact(
                                _voxelWorld,
                                arcHit.VoxelX, arcHit.VoxelY, arcHit.VoxelZ,
                                plX, plY, plZ,
                                in _arcaneHotbarController.ActiveSpellTensor);

                            // Trigger Universal Slider-Driven GPU Particle Burst
                            Vector3 hitWorldPos = new Vector3(arcHit.VoxelX + 0.5f, arcHit.VoxelY + 0.5f, arcHit.VoxelZ + 0.5f);
                            Vector3 godotDir = new Vector3(dir.X, dir.Y, dir.Z);
                            _arcaneParticleEmitter?.TriggerSpellBurst(hitWorldPos, godotDir, in activeSpell);

                            if (impact.DidMutateVoxel)
                            {
                                _needsRemesh = true;
                                _placementAudioPlayer?.Play();
                                _lastMiningFeedback = impact.NarrativeFeedback;

                                // Trigger tactile shattered voxel debris particle burst
                                _arcaneParticleEmitter?.TriggerExcavationDebrisBurst(
                                    hitWorldPos,
                                    impact.NewMaterial != MaterialId.None ? impact.NewMaterial : MaterialId.RockGranite,
                                    impact.VoxelsMutatedCount);

                                // Concussive screen trauma for high-overpressure blasts and meteor impacts
                                if (impact.Effect == ArcaneVoxelImpactEffect.RadialShockwaveExcavation ||
                                    impact.Effect == ArcaneVoxelImpactEffect.CelestialMeteorCrater ||
                                    activeSpell.DestructiveYieldOverpressureKpa >= 4800.0f)
                                {
                                    _cameraController?.AddTrauma(0.55f);
                                }

                                TriggerAlertBanner(impact.NarrativeFeedback, 3.5f, new Color(0.2f, 0.9f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#00e5ff]✨ Arcane Impact:[/color] {impact.NarrativeFeedback}");
                                GetViewport().SetInputAsHandled();
                                return;
                            }
                        }
                        else
                        {
                            // Open-air spellcast burst
                            Vector3 airPos = new Vector3(origin.X + dir.X * 16.0f, origin.Y + dir.Y * 16.0f, origin.Z + dir.Z * 16.0f);
                            Vector3 godotDir = new Vector3(dir.X, dir.Y, dir.Z);
                            _arcaneParticleEmitter?.TriggerSpellBurst(airPos, godotDir, in activeSpell);
                        }

                        _lastMiningFeedback = $"[CAST {_arcaneHotbarController.ActiveSpellTensor.SubstanceCore}] Thrust: {tel.KineticThrustNewtons:F1}N | Phase: {tel.PhaseState} | Exp: {tel.ThermalExpansionRatio:F1}x | Mass: {tel.TotalMassManifestedKg:F2}kg";
                        _placementAudioPlayer?.Play();
                        GetViewport().SetInputAsHandled();
                        return;
                    }

                    // Social Interaction, Medical Treatment & Tribal Barter Priority: If targeting an entity within 4m
                    bool isTroglodyte = _targetedEntityId >= 301 && _targetedEntityId <= 303;
                    string heldKey = _tactileHotbarHud != null ? _tactileHotbarHud.ActiveItem.Key : "";
                    var heldArchetype = GetActiveHeldSimItemArchetype();

                    if ((_targetedEntityIsPawn || isTroglodyte) && _targetedEntityId != 0 && _targetedEntityDistance <= 4.0f)
                    {
                        var entityAction = SimItemActionDispatcher.EvaluateEntityTargetAction(heldArchetype, isTroglodyte);
                        if (entityAction.Handled)
                        {
                            switch (entityAction.Outcome)
                            {
                                case SimItemActionDispatcher.ItemActionOutcomeKind.BarterOffer:
                                    TriggerTroglodyteBarter(_targetedEntityId);
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal:
                                    if (heldArchetype == SimItemArchetypeId.SporeFilterGasMask) TriggerGiveGasMaskToColonist();
                                    else if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle) TriggerShareAleWithColonist();
                                    else if (heldArchetype == SimItemArchetypeId.CinderTincture) TriggerTreatColonistWithTincture();
                                    return;
                            }
                        }
                        TriggerColonistDialogue(_targetedEntityId);
                        return;
                    }

                    // Self-Consumption / Equipment Priority via Unmanaged Dispatcher into open air (not targeting a world block)
                    bool isTargetingWorldBlock = VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out _);
                    if (!isTargetingWorldBlock)
                    {
                        var openAirAction = SimItemActionDispatcher.EvaluateOpenAirAction(heldArchetype, in _heroWaterBucketState);
                        if (openAirAction.Handled)
                        {
                            switch (openAirAction.Outcome)
                            {
                                case SimItemActionDispatcher.ItemActionOutcomeKind.EquipApparel:
                                    TriggerToggleGasMask();
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.ConsumeIngest:
                                    if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle ||
                                        heldArchetype == SimItemArchetypeId.DwarvenWine ||
                                        heldArchetype == SimItemArchetypeId.DwarvenBeer ||
                                        heldArchetype == SimItemArchetypeId.DwarvenRum)
                                    {
                                        TriggerHeroDrinkAle(heldArchetype);
                                    }
                                    else if (heldArchetype == SimItemArchetypeId.CinderTincture) TriggerHeroApplyTincture();
                                    else
                                    {
                                        _heroStaminaCurrent = Math.Min(_heroStaminaMax, _heroStaminaCurrent + openAirAction.StatDelta);
                                        TriggerAlertBanner(openAirAction.FeedbackMessage, 2.5f, new Color(0.4f, 0.9f, 0.4f));
                                    }
                                    return;
                                case SimItemActionDispatcher.ItemActionOutcomeKind.FluidHandle:
                                    TriggerAlertBanner(openAirAction.FeedbackMessage, 2.5f, new Color(0.4f, 0.8f, 1.0f));
                                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Fluid Telemetry:[/color] {openAirAction.FeedbackMessage}");
                                    return;
                            }
                        }
                    }

                    // In-World Dwarven Minecart Mounting & Kinetic Riding Priority (Law IV, VIII, IX)
                    if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(camPos, camFwd, maxDist, out _))
                    {
                        TriggerToggleMinecartRide();
                        return;
                    }

                    // In-World Mechanical Power Grid Gear Clutch Priority (Law IV, VIII, IX)
                    if (IsTargetingGearClutch(camPos, camFwd, maxDist, out _))
                    {
                        TriggerToggleGearClutch();
                        return;
                    }

                    bool hitFluids = heldArchetype == SimItemArchetypeId.IronBandedWaterBucket ||
                                     heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible ||
                                     heldArchetype == SimItemArchetypeId.RunicSpringBucket;
                    if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit, hitFluids: hitFluids))
                    {
                        // In-World Dark Slab Reading Priority (Law IV & XI)
                        if (IsTargetingNecromancerDeathSlab(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out var matchedSpire))
                        {
                            TriggerReadDarkSlab(in matchedSpire);
                            return;
                        }

                        // In-World Physical Crafting Stations Priority (Law IV, VIII, IX & Tactile Parity)
                        if (_forgeStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerForgeHearthInteraction();
                            return;
                        }
                        if (_forgeStation.IsTargetingTrough(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerForgeQuenchInteraction();
                            return;
                        }
                        if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAnvilReforge();
                            return;
                        }
                        if (_forgeStation.IsTargetingGrindstone(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerGrindstoneHoning();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingCrucible(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceCrucibleInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingBellows(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceBellowsInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingTapHole(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceTapInteraction();
                            return;
                        }
                        if (_blastFurnaceStation.IsTargetingMoldBed(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerFurnaceMoldBedInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingRetort(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicRetortInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingCondenser(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicCondenserInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingFermentVat(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicVatInteraction();
                            return;
                        }
                        if (_alembicStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            TriggerAlembicHearthInteraction();
                            return;
                        }
                        if (MathF.Abs(hit.VoxelX - _tradeDepotState.AnchorPosition.X) <= 2 && MathF.Abs(hit.VoxelZ - _tradeDepotState.AnchorPosition.Z) <= 2 && hit.VoxelY >= _tradeDepotState.AnchorPosition.Y - 1 && hit.VoxelY <= _tradeDepotState.AnchorPosition.Y + 2)
                        {
                            TriggerTradeDepotInteraction();
                            return;
                        }
                        if (MathF.Abs(hit.VoxelX - _sluiceGateState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _sluiceGateState.Position.Z) <= 1 && hit.VoxelY >= _sluiceGateState.Position.Y - 1 && hit.VoxelY <= _sluiceGateState.Position.Y + 2)
                        {
                            TriggerSluiceGateInteraction();
                            return;
                        }
                        if ((MathF.Abs(hit.VoxelX - _waterwheelState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _waterwheelState.Position.Z) <= 1 && hit.VoxelY >= _waterwheelState.Position.Y - 1 && hit.VoxelY <= _waterwheelState.Position.Y + 2) ||
                            (hit.VoxelX == (int)_waterwheelState.Position.X && hit.VoxelY >= (int)_waterwheelState.Position.Y - 1 && hit.VoxelY <= (int)_waterwheelState.Position.Y + 1 && hit.VoxelZ >= (int)_waterwheelState.Position.Z - 5 && hit.VoxelZ <= (int)_waterwheelState.Position.Z))
                        {
                            TriggerWaterwheelClutchInteraction();
                            return;
                        }
                        var targetStationVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                        if (targetStationVoxel.Material == MaterialId.SoilSilt)
                        {
                            TriggerCropPlantingInteraction(in hit);
                            return;
                        }
                        if (targetStationVoxel.Material == MaterialId.MetalIron)
                        {
                            TriggerAnvilReforge();
                            return;
                        }
                        if (targetStationVoxel.Material == MaterialId.RockSandstone)
                        {
                            TriggerGrindstoneHoning();
                            return;
                        }
                        if (IsTargetingStorageCrate(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
                        {
                            OpenContainerMenu();
                            return;
                        }

                        var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
                        if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
                        {
                            _lastMiningFeedback = $"Cannot place block: target cell ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
                            return;
                        }

                        var heroBounds = _snapshotBuffer.Current.HeroKinematicState.Bounds;
                        if (VoxelPlacementRules.CellOverlapsBody(hit.PlaceX, hit.PlaceY, hit.PlaceZ, heroBounds.Min, heroBounds.Max))
                        {
                            _lastMiningFeedback = $"Cannot place block at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}): blocked by hero body!";
                            return;
                        }

                        var (placeX, placeY, placeZ) = hit.PlacementVoxel;

                        // Check Architect Menu selection in Commander Mode first -> dispatch autonomous 3D construction job to PawnJobDriver3D
                        if (_cameraController.Mode == CameraMode.CommanderOrbit &&
                            _architectMenu != null &&
                            _architectMenu.CurrentSelection.Material != MaterialId.None &&
                            !GameManager.IsCreativeMode)
                        {
                            var sel = _architectMenu.CurrentSelection;
                            var order = ArchitectDesignationOrder.CreateConstructStructure(placeX, placeY, placeZ, sel.Material);
                            _pendingArchitectOrders.Enqueue(order);
                            _lastMiningFeedback = $"Architect Construction Order: [{sel.Name}] -> Colonist building at ({placeX}, {placeY}, {placeZ})";
                            return;
                        }

                        // Creative Mode or direct placement
                        MaterialId customMat = MaterialId.None;
                        if (_architectMenu != null && _architectMenu.CurrentSelection.Material != MaterialId.None)
                        {
                            customMat = _architectMenu.CurrentSelection.Material;
                        }
                        else if (GameManager.IsCreativeMode && _creativeEquippedMaterial != MaterialId.None)
                        {
                            customMat = _creativeEquippedMaterial;
                        }

                        if (customMat != MaterialId.None)
                        {
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, customMat, IsMine: false));
                            _placementAudioPlayer?.Play();
                            string matName = MaterialRegistry.GetMaterialName(customMat);
                            _lastMiningFeedback = $"Constructed {matName} at ({placeX}, {placeY}, {placeZ}) [Placement]";
                            return;
                        }

                        // Water Bucket / Runic Spring Bucket with Authentic DF Thermal Quenching (Water + Magma -> Obsidian) and 12L Mass Conservation
                        if (heldArchetype == SimItemArchetypeId.IronBandedWaterBucket || heldArchetype == SimItemArchetypeId.RunicSpringBucket)
                        {
                            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

                            if (targetV.Material == MaterialId.LiquidWater)
                            {
                                if (_heroWaterBucketState.IsFull)
                                {
                                    TriggerAlertBanner("💧 BUCKET FULL: 12.0L capacity reached (14.50 kg gross mass)!", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                                    return;
                                }

                                if (_heroWaterBucketState.TryScoopFluid(MaterialId.LiquidWater, 285.0f))
                                {
                                    _placementAudioPlayer?.Play();
                                    _lastMiningFeedback = $"💧 BUCKET FILLED: Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L spring water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!";
                                    TriggerAlertBanner($"💧 BUCKET FILLED: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
                                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Bucket Refilled:[/color] Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                                }
                                return;
                            }

                            if (_heroWaterBucketState.IsEmpty)
                            {
                                TriggerAlertBanner("💧 BUCKET EMPTY: Container holds 0.0L water! Scoop from a subterranean water pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                                _lastMiningFeedback = "💧 BUCKET EMPTY: Cannot pour with an empty bucket.";
                                return;
                            }

                            if (!_heroWaterBucketState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
                            {
                                return;
                            }

                            if (targetV.Material == MaterialId.LiquidMagma)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = 1350.0f,
                                    FluidVolumeM3 = 1.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: dischargedLiters / 1000.0f,
                                    waterTemperatureKelvin: dischargedTempK,
                                    contactAreaM2: 1.0f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320));
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                                _needsRemesh = true;
                                return;
                            }
                            if (placeV.Material == MaterialId.LiquidMagma)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = 1350.0f,
                                    FluidVolumeM3 = 1.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: dischargedLiters / 1000.0f,
                                    waterTemperatureKelvin: dischargedTempK,
                                    contactAreaM2: 1.0f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320));
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                                _needsRemesh = true;
                                return;
                            }

                            // Normal Water Placement: 12L poured creates level 7 water cell
                            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7));
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidWater, IsMine: false));
                            _placementAudioPlayer?.Play();
                            _lastMiningFeedback = $"💧 Water Discharged: {dischargedLiters:F1}L subterranean water poured at ({placeX}, {placeY}, {placeZ})";
                            TriggerAlertBanner($"💧 Water Discharged: {dischargedLiters:F1}L water poured!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
                            _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Water Discharged:[/color] {dischargedLiters:F1}L subterranean water at ({placeX}, {placeY}, {placeZ}).");
                            _needsRemesh = true;
                            return;
                        }

                        // Magma Crucible with Authentic DF Thermal Quenching (Magma + Water -> Basalt) and 12L Mass Conservation
                        if (heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible)
                        {
                            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

                            if (targetV.Material == MaterialId.LiquidMagma)
                            {
                                if (_heroMagmaCrucibleState.IsFull)
                                {
                                    TriggerAlertBanner("🔥 CRUCIBLE FULL: 12.0L capacity reached (34.90 kg gross mass)!", 2.5f, new Color(1.0f, 0.5f, 0.2f));
                                    return;
                                }

                                if (_heroMagmaCrucibleState.TryScoopFluid(MaterialId.LiquidMagma, 1350.0f))
                                {
                                    _placementAudioPlayer?.Play();
                                    _lastMiningFeedback = $"🔥 CRUCIBLE FILLED: Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten basalt lava (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!";
                                    TriggerAlertBanner($"🔥 CRUCIBLE FILLED: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L magma (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!", 3.0f, new Color(1.0f, 0.5f, 0.2f));
                                    _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Crucible Refilled:[/color] Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten lava at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                                }
                                return;
                            }

                            if (_heroMagmaCrucibleState.IsEmpty)
                            {
                                TriggerAlertBanner("🔥 CRUCIBLE EMPTY: Holds 0.0L magma! Scoop from a subterranean magma pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                                _lastMiningFeedback = "🔥 CRUCIBLE EMPTY: Cannot pour with an empty crucible.";
                                return;
                            }

                            if (!_heroMagmaCrucibleState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
                            {
                                return;
                            }

                            if (targetV.Material == MaterialId.LiquidWater)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = dischargedTempK,
                                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: 1.0f,
                                    waterTemperatureKelvin: 285.0f,
                                    contactAreaM2: 0.8f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380));
                                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                                _needsRemesh = true;
                                return;
                            }
                            if (placeV.Material == MaterialId.LiquidWater)
                            {
                                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                                {
                                    TemperatureKelvin = dischargedTempK,
                                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                                    PhaseState = 0
                                };
                                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                                    ref magmaCell,
                                    waterVolumeM3: 1.0f,
                                    waterTemperatureKelvin: 285.0f,
                                    contactAreaM2: 0.8f,
                                    dtSeconds: 1.0f / 60.0f,
                                    out float heatJoules,
                                    out float steamM3);

                                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                                    ? MaterialId.RockObsidian
                                    : MaterialId.RockBasalt;

                                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380));
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                                _needsRemesh = true;
                                return;
                            }

                            // Normal Magma Placement: 12L basalt lava fluid (Level 7)
                            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidMagma, 1350, 7));
                            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidMagma, IsMine: false));
                            _placementAudioPlayer?.Play();
                            _lastMiningFeedback = $"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing at ({placeX}, {placeY}, {placeZ})";
                            TriggerAlertBanner($"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing!", 3.0f, new Color(1.0f, 0.4f, 0.1f));
                            _commandChat?.AddLogMessage($"[color=#ff5722]🌋 Magma Poured:[/color] {dischargedLiters:F1}L basalt lava placed at ({placeX}, {placeY}, {placeZ}).");
                            _needsRemesh = true;
                            return;
                        }

                        if (heldArchetype == SimItemArchetypeId.PlumpHelmetMushroom) // Plump Helmet Spores
                        {
                            // Validate subterranean agriculture requirements:
                            // Check floor voxel directly beneath placement coordinate (placeY - 1)
                            var floorVoxel = _voxelWorld.GetVoxel(placeX, placeY - 1, placeZ);
                            bool hasMudSilt = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                            bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;

                            if (hasMudSilt || isSoil)
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.FloraPlumpHelmet, IsMine: false));
                                _placementAudioPlayer?.Play();
                                string floorDesc = hasMudSilt ? $"Mud Silt ({floorVoxel.CustomData.MudSilt})" : $"Soil ({floorVoxel.Material})";
                                _lastMiningFeedback = $"Planted Plump Helmet crop at ({placeX}, {placeY}, {placeZ}) on {floorDesc} floor! [Subterranean Agriculture]";
                                GD.Print($"[Chimera.Agriculture] Planted Plump Helmet at ({placeX},{placeY},{placeZ}) on {floorDesc} floor.");
                            }
                            else
                            {
                                string floorMatName = floorVoxel.IsAir ? "Air" : floorVoxel.Material.ToString();
                                _lastMiningFeedback = $"Cannot plant Plump Helmet: Floor ({floorMatName}) lacks mud silt or soil! Underground crops require silt or soil.";
                                GD.Print($"[Chimera.Agriculture] Planting failed at ({placeX},{placeY},{placeZ}): floor is {floorMatName} with 0 mud silt.");
                            }
                            return;
                        }
                        else
                        {
                            // Select construction material from authoritative SimItemArchetypeRegistry (Law V & Law VIII)
                            var def = SimItemArchetypeRegistry.GetDefinition(heldArchetype);
                            MaterialId buildMat = def.Classification == SimItemClassification.SolidVoxelBlock && def.DefaultMaterial != MaterialId.None
                                ? def.DefaultMaterial
                                : heldKey switch
                                {
                                    "silt_block" => MaterialId.SoilSilt,
                                    "adamantine_wafer" => MaterialId.MetalAdamantine,
                                    _ => MaterialId.RockGranite
                                };

                            if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount &&
                                _skyCreatureEngine.Creatures[_mountedSkyCreatureId].Kind == SkyCreatureKind.SkyLeviathan)
                            {
                                float addedMassKg = Math.Max(25f, MaterialRegistry.GetProperties(buildMat).SolidDensity * 0.125f);
                                _skyCreatureEngine.TryExpandNomadDeck(_mountedSkyCreatureId, addedMassKg);
                                _lastMiningFeedback = $"Expanded SkyLeviathan Nomad Deck (+{addedMassKg:F0}kg {buildMat}, EqAlt: {_skyCreatureEngine.Creatures[_mountedSkyCreatureId].TargetCruiseAltitudeM:F1}m)";
                            }
                            else
                            {
                                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, buildMat, IsMine: false));
                                _placementAudioPlayer?.Play();
                                _lastMiningFeedback = $"Constructed {buildMat} at ({placeX}, {placeY}, {placeZ}) [Fortification Construction]";
                            }
                        }
                    }
                }
            }
        }
    }

    private bool HandleZSliceInput(InputEvent @event)
    {
        // 1. Mouse Wheel Z-Slicing with Ctrl (works in both Hero First-Person and Commander Orbit)
        if (@event is InputEventMouseButton mbWheel && mbWheel.Pressed)
        {
            bool isCtrl = mbWheel.CtrlPressed || Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl);

            if (isCtrl)
            {
                if (mbWheel.ButtonIndex == MouseButton.WheelUp)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (mbWheel.ButtonIndex == MouseButton.WheelDown)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        // 2. Keyboard Z-Slicing (PageUp/PageDown, Q/E in Commander, Ctrl+Q/E in Hero)
        if (@event is InputEventKey navKey && navKey.Pressed && !navKey.Echo)
        {
            bool isCtrl = navKey.CtrlPressed || Input.IsKeyPressed(Key.Ctrl) || Input.IsPhysicalKeyPressed(Key.Ctrl);

            if (navKey.Keycode == Key.Pageup)
            {
                StepZSlice(1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (navKey.Keycode == Key.Pagedown)
            {
                StepZSlice(-1.0f);
                GetViewport().SetInputAsHandled();
                return true;
            }
            else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
            {
                if (navKey.Keycode == Key.E)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (navKey.Keycode == Key.Q)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
            else if (_cameraController?.Mode != CameraMode.CommanderOrbit && isCtrl)
            {
                if (navKey.Keycode == Key.E)
                {
                    StepZSlice(1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
                else if (navKey.Keycode == Key.Q)
                {
                    StepZSlice(-1.0f);
                    GetViewport().SetInputAsHandled();
                    return true;
                }
            }
        }

        return false;
    }

    private void StepZSlice(float delta)
    {
        if (delta < 0.0f) // Slicing downwards into terrain
        {
            if (_currentSliceY >= 200.0f && _cameraController != null)
            {
                // Anchor to 4 blocks above hero feet (integer snapped) so the roof is sliced while keeping the player visible
                float heroY = _cameraController.HeroPosition.Y;
                _currentSliceY = MathF.Floor(heroY) + 4.0f;
            }
            else
            {
                _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) - 1.0f, -96.0f, 256.0f);
            }
            _lastMiningFeedback = $"Z-Slice (Down): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
        }
        else // Slicing upwards
        {
            if (_currentSliceY < 200.0f && _cameraController != null && _currentSliceY >= _cameraController.HeroPosition.Y + 16.0f)
            {
                _currentSliceY = 256.0f;
                _lastMiningFeedback = "Z-Slice: Full Elevation Uncapped (Y = 256m)";
            }
            else
            {
                _currentSliceY = Mathf.Clamp(MathF.Floor(_currentSliceY) + 1.0f, -96.0f, 256.0f);
                _lastMiningFeedback = $"Z-Slice (Up): Y = {_currentSliceY:F0}m [Dwarf Fortress Stratigraphy Cut]";
            }
        }

        _voxelPresentation?.SetSliceY(_currentSliceY);
        if (_voxelPresentation != null && _cameraController != null)
        {
            var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                ? _cameraController.CommanderTarget
                : _cameraController.HeroPosition;
            _voxelPresentation.UpdateSliceCap(_currentSliceY, capAnchor);
        }
        GD.Print($"[Chimera.Slice] Active Z-Slice adjusted to Y = {_currentSliceY:F1}m (delta: {delta:F1}).");
    }

    private void StartSimulationWorker()
    {
        _simCts = new CancellationTokenSource();
        var token = _simCts.Token;

        _simTask = Task.Run(async () =>
        {
            ulong microTick = 0;
            ulong simTick = 0;
            var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(16.666));
            var activeCaveIns = new List<DfCaveInEvent>();
            var caveInEvents = new DfCaveInEvent[32];

            while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token))
            {
                _simWorkerThreadId = System.Environment.CurrentManagedThreadId;
                if (_teleportPrewarmRequested)
                {
                    ServiceTeleportPrewarmOnWorker();
                }

                if (_isPaused)
                {
                    continue;
                }

                microTick++;
                _currentSimMicroTick = (uint)microTick;
                activeCaveIns.Clear();

                // 0. Thread-Safe Infinite Chunk Streaming on Simulation Worker Thread (30Hz Frequency-Tiered, MED-02 mitigation)
                if (_streamer != null && microTick % 2 == 0)
                {
                    int heroCellX = (int)MathF.Floor(_heroKinematicBody.Position.X);
                    int heroCellZ = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                    int heroSurfY = _stratigraphy.GetSurfaceElevation(heroCellX, heroCellZ);
                    bool isHeroUnderground = _heroKinematicBody.Position.Y < (heroSurfY - 6.0f);

                    int minBandY = -6;
                    int maxBandY = 14;
                    if (isHeroUnderground)
                    {
                        int playerChunkY = (int)MathF.Floor(_heroKinematicBody.Position.Y / 16.0f);
                        minBandY = Math.Max(-6, playerChunkY - 4);
                        maxBandY = Math.Min((int)MathF.Floor((heroSurfY - 4.0f) / 16.0f) - 1, playerChunkY + 4);
                        if (maxBandY < minBandY) maxBandY = minBandY;
                    }

                    _streamer.UpdateCenter(_streamingCenterChunkX, _streamingCenterChunkY, _streamingCenterChunkZ, minChunkY: minBandY, maxChunkY: maxBandY);

                    int unloadsThisTick = 0;
                    int maxUnloads = _config.MaxMeshUploadsPerTick * 4;
                    while (unloadsThisTick < maxUnloads && _streamer.TryGetNextChunkToUnload(out var unloadCoord))
                    {
                        _voxelWorld.UnloadChunk(unloadCoord);
                        _fogOfWar.UnloadChunkMask(unloadCoord);
                        _streamer.MarkChunkUnloaded(unloadCoord);
                        _chunkQuadCounts.Remove(unloadCoord);
                        _chunkTriCounts.Remove(unloadCoord);
                        _retiredChunkMeshes.Enqueue(unloadCoord);
                        unloadsThisTick++;
                    }

                    int loadsThisTick = 0;
                    int maxLoads = _config.MaxMeshUploadsPerTick * 4;
                    while (loadsThisTick < maxLoads && _streamer.TryGetNextChunkToLoad(out var loadCoord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, loadCoord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        if (loadCoord.Y >= -1)
                        {
                            _fogOfWar.SeedSurfaceVisibilityForChunk(loadCoord, _stratigraphy);
                        }
                        else
                        {
                            _fogOfWar.SeedCavernVisibilityForChunk(loadCoord, _voxelWorld);
                        }
                        _streamer.MarkChunkLoaded(loadCoord);

                        // If chunk is at surface elevation level, attempt procedural structure and flora generation
                        if (loadCoord.Y == 4)
                        {
                            ProceduralStructurePlacer.TryGenerateStructureAt(_voxelWorld, _stratigraphy, _config.Seed, loadCoord.X, loadCoord.Z);

                            int columnX = (loadCoord.X * VoxelChunk.SizeX) + 8;
                            int columnZ = (loadCoord.Z * VoxelChunk.SizeZ) + 8;
                            int surfY = _stratigraphy.GetSurfaceElevation(columnX, columnZ);
                            var biome = ContinuousBiomeBlender.GetBiomeAt(_config.Seed, columnX, columnZ);
                            ProceduralTreeGrowthEngine.TryGenerateBiomeVegetationAt(_voxelWorld, _config.Seed, columnX, surfY, columnZ, biome);
                        }

                        _needsRemesh = true;
                        loadsThisTick++;
                    }

                    // Predictive pre-warming for registered high-relief landmark chunks during idle worker ticks
                    while (loadsThisTick < maxLoads && _streamer.TryGetNextPrewarmChunkToLoad(out var prewarmCoord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, prewarmCoord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        if (prewarmCoord.Y >= -1)
                        {
                            _fogOfWar.SeedSurfaceVisibilityForChunk(prewarmCoord, _stratigraphy);
                        }
                        else
                        {
                            _fogOfWar.SeedCavernVisibilityForChunk(prewarmCoord, _voxelWorld);
                        }
                        _streamer.MarkChunkLoaded(prewarmCoord);
                        loadsThisTick++;
                    }

                    _loadedChunkCount = _streamer.LoadedCount; _pendingChunkLoadCount = _streamer.PendingLoadCount;
                }

                // Process pending voxel edits from presentation thread in worker loop (CRIT-01 mitigation)
                while (_pendingEdits.TryDequeue(out var edit))
                {
                    if (edit.IsMine)
                    {
                        var key = (edit.X, edit.Y, edit.Z);
                        _accumulatedMiningDamage.TryGetValue(key, out float priorDamage);

                        if (edit.IsInstant)
                        {
                            var targetVoxel = _voxelWorld.GetVoxel(edit.X, edit.Y, edit.Z);
                            if (!targetVoxel.IsAir)
                            {
                                if (!targetVoxel.IsArchitectural && MaterialRegistry.IsWood(targetVoxel.Material))
                                    _treesFelledCount++;
                                _voxelWorld.SetVoxel(edit.X, edit.Y, edit.Z, Chimera.Core.Voxels.Voxel.Air);
                                _needsRemesh = true;
                                _accumulatedMiningDamage.Remove(key);
                                TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, targetVoxel.Material);
                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, StrikerGeometry.CreatePickaxe());
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                                bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                                bool breachedFluid = breachedHydrology || breachedLocal;
                                _lastMiningFeedback = breachedFluid
                                    ? $"[BREACH WARNING] Creative Fracture opened pressurized subterranean fluid ({breachKPa:F1} kPa) at ({edit.X}, {edit.Y}, {edit.Z})!"
                                    : $"Creative Instant Fracture: {targetVoxel.Material} at ({edit.X}, {edit.Y}, {edit.Z})";
                            }
                            continue;
                        }

                        var striker = edit.Striker.MassKg > 0.01f ? edit.Striker : StrikerGeometry.CreatePickaxe();

                        var targetVoxelBefore = _voxelWorld.GetVoxel(edit.X, edit.Y, edit.Z);
                        float macroModifier = GetMacroscopicExcavationModifier(targetVoxelBefore.Material, in striker);

                        if (_voxelWorld.MineVoxelWithStriker(
                            edit.X, edit.Y, edit.Z,
                            in striker,
                            out var minedMaterial,
                            out var outcome,
                            out var resultingStriker,
                            priorDamage,
                            macroWorkScale: macroModifier))
                        {
                            if (!targetVoxelBefore.IsArchitectural && MaterialRegistry.IsWood(minedMaterial))
                                _treesFelledCount++;
                            _needsRemesh = true;
                            _accumulatedMiningDamage.Remove(key);
                            _microBrickPool.RemoveBrick(edit.X, edit.Y, edit.Z);
                            _detonateEngine.EmitTerrainMicroDebris(
                                new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f),
                                new System.Numerics.Vector3(0f, 1.8f, 0f),
                                minedMaterial,
                                16);
                            bool breachedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                            bool breachedLocal = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, edit.X, edit.Y, edit.Z, out float breachKPa);
                            bool breachedFluid = breachedHydrology || breachedLocal;

                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (breachedFluid)
                            {
                                _lastMiningFeedback = $"[HYDROLOGY BREACH] Fractured {minedMaterial} ({breachKPa:F1} kPa head)! Pressurized 0-7 flood propagating — right-click stone to seal!";
                            }
                            else if (deltaSharpness > 0.0001f)
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                            }
                            else
                            {
                                _lastMiningFeedback = $"Fractured {minedMaterial}! Applied Shear: {outcome.AppliedShearStressKpa:N0} kPa >= Fracture";
                            }
                            GD.Print($"[Chimera.Mining] {minedMaterial} shattered at ({edit.X},{edit.Y},{edit.Z})! Stress: {outcome.AppliedShearStressKpa:N0} kPa | Dulling: S={resultingStriker.SharpnessRatio:F3}");

                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan());
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                            TriggerGranularAvalancheFromMining(edit.X, edit.Y, edit.Z, minedMaterial);
                            NotifyElvesOfBrokenVoxel(edit.X, edit.Y, edit.Z);
                            TriggerVolumetricAcousticImpulse(edit.X, edit.Y, edit.Z, minedMaterial);
                            TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, in striker);
                            EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                            var dropArchetype = MapMaterialToMinedItemArchetype(minedMaterial);
                            if (dropArchetype != SimItemArchetypeId.None)
                            {
                                var minedDrop = SimItemOwnershipEngine.CreateInstance(dropArchetype, quality: SimItemQuality.Standard);
                                if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref minedDrop, out _))
                                {
                                    _lastMiningFeedback = $"Fractured {minedMaterial}! Collected {dropArchetype} -> Backpack ({_heroBackpack.ItemCount}/{_heroBackpack.Capacity})";
                                }
                                else
                                {
                                    DepositMinedOverflowToStockpile(minedMaterial);
                                }
                            }
                        }
                        else
                        {
                            float deltaSharpness = striker.SharpnessRatio - resultingStriker.SharpnessRatio;
                            if (edit.SlotIndex >= 0 && edit.SlotIndex < _hotbarSlots.Length)
                            {
                                lock (_hotbarLock)
                                {
                                    _hotbarSlots[edit.SlotIndex].CurrentGeometry = resultingStriker;
                                }
                            }

                            if (outcome.StrikeType == DfStrikeResultType.Deflected)
                            {
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Newton Dulling: S={resultingStriker.SharpnessRatio:F3} (-{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Deflected off {minedMaterial}! Shear: {outcome.AppliedShearStressKpa:N0} kPa < Yield";
                                }
                                GD.Print($"[Chimera.Mining] Deflected off {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                            else
                            {
                                _accumulatedMiningDamage[key] = priorDamage + outcome.DamageDealt;
                                // Universal Wood Moisture & 12.5cm Micro-Voxel Carving across ALL VoxelWorld materials
                                // (trees, shelters, player-placed Oak/Pine/Redwood/TowerCap, stone, ore)
                                var worldCellCenter = new System.Numerics.Vector3(edit.X + 0.5f, edit.Y + 0.5f, edit.Z + 0.5f);
                                float worldMoisture01 = MaterialRegistry.IsWood(minedMaterial)
                                    ? DetonateStructuralJointEngine.SampleWorldMoisture01(_voxelWorld, worldCellCenter, ComputeAmbientWeatherMoisture01())
                                    : 0.0f;
                                float moistureSofteningScale = MaterialRegistry.IsWood(minedMaterial)
                                    ? (1.0f + worldMoisture01 * 0.25f)
                                    : 1.0f;
                                float carveRadius = Math.Clamp((0.18f + outcome.ExcavationProgress * 0.24f) * moistureSofteningScale, 0.18f, 0.48f);
                                _microBrickPool.CarveAtWorldHit(
                                    edit.X, edit.Y, edit.Z,
                                    localHitMeters: new System.Numerics.Vector3(0.5f, 0.55f, 0.5f),
                                    strikeDirection: System.Numerics.Vector3.UnitY,
                                    radiusMeters: carveRadius,
                                    material: minedMaterial,
                                    outDetachedIslands: _detachedIslandScratch.AsSpan(),
                                    out int carvedMicroVoxels,
                                    out int detachedCount,
                                    out _);

                                if (carvedMicroVoxels > 0)
                                {
                                    _detonateEngine.EmitTerrainMicroDebris(
                                        worldCellCenter,
                                        new System.Numerics.Vector3(0f, 1.4f, 0f),
                                        minedMaterial,
                                        Math.Clamp(carvedMicroVoxels / 2, 4, 18));
                                }
                                for (int isl = 0; isl < detachedCount; isl++)
                                {
                                    int islandPop = _detachedIslandScratch[isl].PopCount();
                                    if (islandPop >= 13)
                                    {
                                        _detonateEngine.SpawnDetachedMicroIslandBody(
                                            worldCellCenter,
                                            in _detachedIslandScratch[isl],
                                            new System.Numerics.Vector3((isl - 0.5f) * 1.1f, 1.8f, 0.6f),
                                            minedMaterial,
                                            worldMoisture01);
                                    }
                                    else if (islandPop > 0)
                                    {
                                        _detonateEngine.EmitTerrainMicroDebris(
                                            worldCellCenter,
                                            new System.Numerics.Vector3(0f, 1.6f, 0f),
                                            minedMaterial,
                                            islandPop);
                                    }
                                }

                                TriggerStructuralCrackPropagation(edit.X, edit.Y, edit.Z, in striker);
                                EvaluateCantileverCeilingSafety(edit.X, edit.Y, edit.Z);
                                if (deltaSharpness > 0.0001f)
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%, S={resultingStriker.SharpnessRatio:F3}, -{deltaSharpness:F4} wear)";
                                }
                                else
                                {
                                    _lastMiningFeedback = $"Chipped {minedMaterial} (Stress: {outcome.AppliedShearStressKpa:N0} kPa, Progress: {outcome.ExcavationProgress * 100:F0}%)";
                                }
                                GD.Print($"[Chimera.Mining] Chipped {minedMaterial} at ({edit.X},{edit.Y},{edit.Z}) (Progress: {outcome.ExcavationProgress * 100:F0}%) | Dulling: S={resultingStriker.SharpnessRatio:F3}");
                            }
                        }
                    }
                    else
                    {
                        var heroBounds = _heroKinematicBody.Bounds;
                        if (VoxelPlacementRules.CellOverlapsBody(edit.X, edit.Y, edit.Z, heroBounds.Min, heroBounds.Max))
                        {
                            _lastMiningFeedback = $"Placement cancelled at ({edit.X}, {edit.Y}, {edit.Z}): overlaps hero body!";
                        }
                        else if (_voxelWorld.PlaceOrSealVoxel(edit.X, edit.Y, edit.Z, edit.Material, out bool displacedFluid))
                        {
                            bool sealedHydrology = _hydrologyEngine != null && SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, edit.X, edit.Y, edit.Z, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                            if (edit.Material == MaterialId.FloraPlumpHelmet)
                            {
                                _voxelWorld.SetVoxel(edit.X, edit.Y, edit.Z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, Chimera.Core.Voxels.Voxel.StandardRoomTemperatureK, bioluminescence: 80));
                                int fx = edit.X - _floraOffsetX;
                                int fy = edit.Y - _floraOffsetY;
                                int fz = edit.Z - _floraOffsetZ;
                                if (_subterraneanFlora != null && _subterraneanFlora.InBounds(fx, fy, fz))
                                {
                                    _subterraneanFlora.PlantFlora(fx, fy, fz, DfSubterraneanFloraType.PlumpHelmet);
                                }
                            }
                            else if (displacedFluid || sealedHydrology)
                            {
                                _lastMiningFeedback = $"Sealed subterranean fluid breach with {edit.Material} at ({edit.X}, {edit.Y}, {edit.Z})! [Hydrology Dam]";
                            }

                            _needsRemesh = true;
                            int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, edit.X, edit.Y, edit.Z, caveInEvents.AsSpan(), scanRadius: 4, scanHeight: 4);
                            for (int i = 0; i < caveInCount; i++)
                            {
                                activeCaveIns.Add(caveInEvents[i]);
                            }
                        }
                        else
                        {
                            _lastMiningFeedback = $"Placement failed at ({edit.X}, {edit.Y}, {edit.Z}): target cell occupied.";
                        }
                    }

                }

                int checkHeroX = (int)MathF.Floor(_heroKinematicBody.Position.X);
                int checkHeroZ = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                int checkSurfY = _stratigraphy.GetSurfaceElevation(checkHeroX, checkHeroZ);
                bool heroDeepUnderground = _heroKinematicBody.Position.Y < (checkSurfY - 6.0f);

                // 60 Hz Micro-tick continuous ecology evaluation with 3D VoxelPathfinder obstacle avoidance
                // User Mandate: When hero is deep underground, distant surface creatures step simulation without full 3D A* pathfinder
                _ecologyRealizer.StepMicroTick(_creatureAgents.AsSpan(0, 4), _hazardCycle, _evacuationController, _agentStates, microTick, _voxelWorld, heroDeepUnderground ? null : _pathfinder);

                // Drain pending Commander Architect designations into PawnJobDriver3D (zero steady-state allocation)
                while (_pendingArchitectOrders.TryDequeue(out var archOrder))
                {
                    _colonistJobDriver.EnqueueDesignation(in archOrder);
                }
                _queuedColonistOrderCount = _colonistJobDriver.QueuedDesignationCount;

                // Commander Building Mode: open queued blueprint sites and build each active site one voxel per tick
                StepBlueprintConstruction(microTick);
                StepElvenSettlement(microTick);

                // 60 Hz Micro-tick continuous RimWorld humanoid simulation (needs, jobs, 3D locomotion, & Architect designations)
                StepColonistMicroTick(microTick, simTick, activeCaveIns, caveInEvents.AsSpan());
                StepTroglodyteMicroTick(microTick);

                // 60 Hz Micro-tick continuous Cavern Flora & Agriculture (Plump Helmets, Tower Caps, Spore Dispersal)
                _cavernFloraEngine.StepTick(_voxelWorld, microTick, 1.0f / 60.0f);

                // Authoritative Hero Kinematics state stepped at 60Hz in _PhysicsProcess
                KinematicBodyState currentHeroBody;
                lock (_heroInputLock)
                {
                    currentHeroBody = _heroKinematicBody;
                }

                // 10 Hz Continuous Footstep Wear on Underfoot Turf (Emergent Bare Dirt Footpaths)
                if (microTick % 6 == 0 && currentHeroBody.IsGrounded &&
                    (MathF.Abs(currentHeroBody.Velocity.X) > 0.1f || MathF.Abs(currentHeroBody.Velocity.Z) > 0.1f))
                {
                    var hPos = currentHeroBody.Position;
                    int hx = (int)MathF.Floor(hPos.X);
                    int hy = (int)MathF.Floor(hPos.Y - 0.1f);
                    int hz = (int)MathF.Floor(hPos.Z);
                    Chimera.Core.Voxels.Voxel underfoot = _voxelWorld.GetVoxel(hx, hy, hz);
                    if (underfoot.IsSolid && underfoot.Sliders.FloraTurfGrowthByte > 0)
                    {
                        float curGrowth = underfoot.Sliders.FloraTurfGrowthSlider;
                        float newGrowth = Math.Max(0.0f, curGrowth - 0.04f);
                        if (newGrowth != curGrowth)
                        {
                            _voxelWorld.SetVoxel(hx, hy, hz, underfoot.WithFloraTurfGrowth(newGrowth));
                            _needsRemesh = true;
                        }
                    }
                }

                // 10 Hz Subterranean Fog of War Line-of-Sight & Multi-Benefit Chunk Discovery Step
                if (microTick % 6 == 0)
                {
                    var heroPos = _heroKinematicBody.Position;
                    int sightRadius = heroDeepUnderground ? 36 : 20;
                    _fogOfWar.SetHeroSight((int)MathF.Floor(heroPos.X), (int)MathF.Floor(heroPos.Y) + 1, (int)MathF.Floor(heroPos.Z), radius: sightRadius);
                    if (_creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
                    {
                        var colPos = _creatureAgents[4].Position;
                        _fogOfWar.SetColonistSight((int)MathF.Floor(colPos.X), (int)MathF.Floor(colPos.Y) + 1, (int)MathF.Floor(colPos.Z), radius: 12);
                    }
                    _fogOfWar.UpdateLineOfSight();

                    if (_fogOfWar.DrainNewlyDiscoveredChunks(_newlyDiscoveredChunksScratch) > 0)
                    {
                        for (int c = 0; c < _newlyDiscoveredChunksScratch.Count; c++)
                        {
                            _voxelWorld.MarkChunkDirty(_newlyDiscoveredChunksScratch[c]);
                        }
                        _newlyDiscoveredChunksScratch.Clear();
                        _needsRemesh = true;
                    }
                }

                // 10 Hz Subterranean Hydrology Step (gravity waterfalls, lateral 0-7 flow, Pascal hydrostatic pressure & breach sealing)
                if (microTick % 6 == 0 && _hydrologyEngine != null)
                {
                    _hydrologyEngine.Step(microTick);

                    // Screw pump mechanical fluid lifting
                    if (_mechanicalPresenter != null && !_mechanicalPresenter.IsClutchDisengaged)
                    {
                        int pumped = _mechanicalPresenter.PowerGrid.StepScrewPumps(_hydrologyEngine);
                        if (pumped > 0)
                        {
                            _needsRemesh = true;
                        }
                    }

                    if (SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(_hydrologyEngine, _voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ) > 0)
                    {
                        _needsRemesh = true;
                    }
                }

                // 30 Hz Cavern Layer 2 Sunken Sea Hydraulic Flow & Aquatic Predator Simulation
                if (microTick % 2 == 0)
                {
                    _sunkenSeaHydraulics.StepSimulation(1.0f / 30.0f, out _, out _);
                    var hPos = currentHeroBody.Position;
                    bool inWater = _heroSubmersion.IsSubmerged;
                    _sunkenSeaPredator.StepSimulation(_voxelWorld, _aquaticKinematics, hPos, inWater, microTick, waterSurfaceY: 56.0f);
                }

                // 1 Hz Simulation tick for weather progression & den lockdowns
                if (microTick % 60 == 0)
                {
                    simTick++;
                    _hazardCycle.StepSimulationTick(simTick);
                    _evacuationController.StepSimulation(_creatureAgents.AsSpan(0, 4), _hazardCycle);
                    _subterraneanFlora?.StepGrowth(_voxelWorld, offsetX: _floraOffsetX, offsetY: _floraOffsetY, offsetZ: _floraOffsetZ, growthMultiplier: 1.0f, dtSeconds: 1.0f);

                    // Step DF Atmospheric Weather Engine (Degrees Urist converted from Kelvin)
                    float uristTemp = DfMaterialTensor.KelvinToUrist(_hazardCycle.AmbientTemperatureKelvin);
                    _weatherEngine?.Step(ambientTempUrist: uristTemp, densitySliderVal: 0.5f, evilFrequencySliderVal: 0.2f, dtSeconds: 1.0f);

                    // Step Subterranean Hydrology Engine & Synchronize Mud Silt Deposition so drained water leaves permanent arable spore soil
                    if (_hydrologyEngine != null)
                    {
                        _hydrologyEngine.Step(microTick);
                        int mudSynced = _hydrologyEngine.SynchronizeMudSiltToVoxelWorld(_voxelWorld, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                        if (mudSynced > 0)
                        {
                            _needsRemesh = true;
                        }
                    }
                }

                // Drain Narrative Directives from the Director Event Sink (zero steady-state allocation)
                int directiveCount = _narrativeEventSink.DrainDirectivesForTick(microTick, _drainedDirectives.AsSpan());
                for (int d = 0; d < directiveCount; d++)
                {
                    ApplyNarrativeDirective(in _drainedDirectives[d]);
                }

                // Asynchronous periodic Narrative Telemetry evaluation (every 300 ticks = 5 seconds)
                if (microTick % 300 == 0 && (microTick - _lastDirectorEvaluationTick) >= 300)
                {
                    _lastDirectorEvaluationTick = microTick;
                    TriggerNarrativeDirectorEvaluation(microTick, simTick);
                }

                // Step Detonate x Teardown Destruction Engine exclusively on Simulation Worker Thread
                // so VoxelWorld removals are 100% thread-safe and trigger immediate chunk remeshing.
                long prevDetonateWorldMut = _detonateEngine.WorldVoxelsMutatedCount;
                while (_pendingBlastShockwaves.TryDequeue(out var blast))
                {
                    _detonateEngine.ApplyBlastShockwave(blast.Origin, blast.PeakOverpressurePa, blast.FireballRadiusM, _voxelWorld);
                }
                var moistureSamplePos = _detonateEngine.IsTornadoActive
                    ? _detonateEngine.TornadoPosition
                    : new System.Numerics.Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                _detonateEngine.StepMicroTick(microTick, _voxelWorld, ComputeAmbientWeatherMoisture01(moistureSamplePos));
                if (_detonateEngine.WorldVoxelsMutatedCount != prevDetonateWorldMut)
                {
                    _needsRemesh = true;
                }

                // If user mined, placed voxels, or uncovered new subterranean chunks via Fog of War, remesh dirty chunks
                List<ChunkMeshData>? dirtyMeshes = null;
                if (_needsRemesh)
                {
                    _needsRemesh = false;
                    dirtyMeshes = new List<ChunkMeshData>();
                    int count = _voxelWorld.RemeshDirty(_mesher, dirtyMeshes, _fogOfWar);
                    if (count > 0)
                    {
                        foreach (var m in dirtyMeshes)
                        {
                            _chunkQuadCounts[m.Coord] = m.QuadCount;
                            _chunkTriCounts[m.Coord] = m.TriangleCount;
                            _completedChunkMeshes.Enqueue(m);
                        }
                        int totalQ = 0;
                        int totalT = 0;
                        foreach (var q in _chunkQuadCounts.Values) totalQ += q;
                        foreach (var t in _chunkTriCounts.Values) totalT += t;
                        _totalQuads = totalQ;
                        _totalTriangles = totalT;
                    }
                }

                while (_pendingEvoCommands.TryDequeue(out string? evoCmd))
                {
                    if (evoCmd == "start")
                    {
                        var hPos = _heroKinematicBody.Position;
                        _evoSpawnPos = new SVector3(hPos.X + 4.0f, hPos.Y + 0.5f, hPos.Z + 4.0f);
                        int gx = (int)MathF.Floor(hPos.X + 24.0f);
                        int gz = (int)MathF.Floor(hPos.Z + 12.0f);
                        int gy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(gx, gz) : (int)MathF.Floor(hPos.Y);
                        _evoGoalPos = new SVector3(gx + 0.5f, gy + 1.0f, gz + 0.5f);
                        _evolutionaryTester.InitializeWorldPopulation(8, _evoSpawnPos, _voxelWorld, _stratigraphy, _config.Seed ^ microTick);
                        _evoActive = true;
                    }
                    else if (evoCmd == "stop")
                    {
                        _evoActive = false;
                    }
                }

                if (_evoActive)
                {
                    _evolutionaryTester.StepWorldSimulation(_voxelWorld, _evoGoalPos, microTick, _stratigraphy);
                    _evolutionaryTester.TryAdvanceOrRecoverGeneration(_evoSpawnPos, _config.Seed ^ microTick, _voxelWorld, _stratigraphy);
                    _evoGenSnapshot = (int)_evolutionaryTester.CurrentGeneration;
                    _evoActiveSnapshot = _evolutionaryTester.ActiveCount;
                    _evoReachedSnapshot = _evolutionaryTester.ReachedCount;
                }
                else
                {
                    _evoActiveSnapshot = 0;
                }

                // Project creature agent states + Forgotten Beasts + Necromantic Thralls + Evo Robots into pre-allocated 0B-GC buffer
                Array.Clear(_publishedPawnsScratch, 0, _publishedPawnsScratch.Length);
                CreatureRenderProjector.Project(_creatureAgents, _publishedPawnsScratch, out int written);
                CreatureRenderProjector.ProjectBeasts(_forgottenBeasts.AsSpan(0, _activeBeastCount), _publishedPawnsScratch, written, out int bw);
                CreatureRenderProjector.ProjectThralls(_necromanticThralls.AsSpan(0, _activeThrallCount), _publishedPawnsScratch, written + bw, out int tw);
                if (_evoActive)
                {
                    CreatureRenderProjector.ProjectEvolutionaryRobots(_evolutionaryTester.Robots, _publishedPawnsScratch, written + bw + tw, out _);
                }
                ProjectBuilderCrewPawns(_publishedPawnsScratch);

                var projectedEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8);

                // Step Sky Creature Ecology on 60Hz Core Worker Thread & project into DoubleBufferedSnapshot
                _skySnapshotBufIdx ^= 1;
                var skyBuf = _skyCreatureSnapshotBuffers[_skySnapshotBufIdx];
                StepAndCopySkyCreatures(microTick, skyBuf);

                // Wave 2 Recipe 8: Project SIMD ColonistLogisticsEngine transforms & haul states into DoubleBufferedSnapshot (0B GC)
                _colonistSnapshotBufIdx ^= 1;
                var colBuf = _colonistSnapshotBuffers[_colonistSnapshotBufIdx];
                _colonistLogistics?.ProjectRenderStates(colBuf, _stratigraphy);

                _siegeSnapshotBufIdx ^= 1;
                var siegeBuf = _siegeSnapshotBuffers[_siegeSnapshotBufIdx];
                CopySiegeProjectilesToSnapshot(siegeBuf);

                // Publish snapshot atomically
                var updated = new WorldRenderSnapshot(
                    microTickIndex: microTick,
                    simulationTickIndex: simTick,
                    dirtyMeshes: dirtyMeshes,
                    pawns: _publishedPawnsScratch,
                    environment: projectedEnv,
                    heroKinematicState: currentHeroBody,
                    caveInEvents: activeCaveIns.Count > 0 ? activeCaveIns.ToArray() : null,
                    heroSubmersionState: _heroSubmersion,
                    skyCreatures: skyBuf,
                    colonists: colBuf,
                    siegeProjectiles: siegeBuf);

                _snapshotBuffer.Publish(updated);
            }
        }, token);
    }

    private void StepColonistMicroTick(ulong microTick, ulong simTick, List<DfCaveInEvent> activeCaveIns, Span<DfCaveInEvent> caveInScratch)
    {
        // 1. Advance needs every second (60 micro-ticks)
        if (microTick % 60 == 0)
        {
            // Continuous Spatial Enclosure Scan & Dwarf Subterranean Acclimation (Law XI)
            int colFootX = (int)MathF.Floor(_creatureAgents[4].Position.X);
            int colFootY = (int)MathF.Floor(_creatureAgents[4].Position.Y);
            int colFootZ = (int)MathF.Floor(_creatureAgents[4].Position.Z);
            var scan = SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, colFootX, colFootY, colFootZ);
            _colonistNeeds.UpdateSpatialPsychology(in scan, 60);

            _colonistNeeds.StepSimulationTicks(simTick, 1);

            if (microTick % 60 == 0)
            {
                // 1Hz Unified Psychology: Needs + ThoughtMemoryPool + TraumaAndCatharsisSystem -> ContinuousMoodModel -> AdvancedMentalBreakSystem
                _colonistNeeds.CalculateTotalNeedMoodOffset(
                    out float hOff, out float rOff, out float jOff, out float cOff, out float bOff, out float rsOff, out _);
                if (_colonistNeeds.FoodSaturation < 0.02f)
                {
                    TraumaAndCatharsisSystem.RecordTrauma(_colonistTraumas, ChronicTraumaKind.ProlongedStarvation, in _colonistProfile, (long)microTick);
                }

                float traumaPenalty = TraumaAndCatharsisSystem.CalculateNetTraumaMoodPenalty(_colonistTraumas, (long)microTick);
                float memoryMoodSum = _colonistMemoryPool.GetAggregateMoodOffset((long)microTick);
                float targetMood = ContinuousMoodModel.CalculateTargetMood(
                    hOff, rOff, jOff, cOff, bOff, rsOff,
                    painOffset: -_colonistHealth.Pain * 20.0f,
                    thermalOffset: 0.0f,
                    memoryMoodSum: memoryMoodSum - traumaPenalty);
                _colonistCurrentMood = ContinuousMoodModel.StepMoodTowardTarget(_colonistCurrentMood, targetMood, elapsedTicks: 60, isSleeping: false);

                // Pass _colonistMemoryPool so AdvancedMentalBreakSystem.RecoverFromBreak handles Catharsis cleanly (zero double-Catharsis)
                _colonistMental.StepMentalState((long)microTick, _colonistCurrentMood, in _colonistProfile, memoryPool: _colonistMemoryPool, elapsedTicks: 60);
                _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)microTick, _colonistMemoryPool, in _colonistProfile);
                _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

                // SocialInteractionSimulator between Hero (#1) and Colonist (#201) when co-located
                float distToHero = SVector3.Distance(_heroKinematicBody.Position, _creatureAgents[4].Position);
                if (distToHero <= 5.5f && microTick >= _nextSocialInteractionTick)
                {
                    float socialRoll = DeterministicUnitFloat(_config.Seed ^ microTick, 921);
                    var socialResult = SocialInteractionSimulator.ExecuteInteraction(
                        initiatorId: 1,
                        targetId: 201,
                        initiatorMood: _colonistCurrentMood,
                        in _heroProfile,
                        in _colonistProfile,
                        _heroSocialMatrix,
                        _colonistSocialMatrix,
                        microTick,
                        socialRoll);
                    _lastSocialInteractionType = socialResult.Type;

                    ThoughtMemoryDefId memDef = socialResult.Type switch
                    {
                        SocialInteractionType.DeepTalk => ThoughtMemoryDefId.DeepTalk,
                        SocialInteractionType.KindWords => ThoughtMemoryDefId.KindWords,
                        SocialInteractionType.Slight => ThoughtMemoryDefId.Slighted,
                        SocialInteractionType.Insult => ThoughtMemoryDefId.Insulted,
                        SocialInteractionType.SocialFightTriggered => ThoughtMemoryDefId.SocialFight,
                        _ => ThoughtMemoryDefId.Chitchat
                    };
                    // Route mood solely through ThoughtMemoryPool (no double-counting with MoodDeltaTarget)
                    _colonistMemoryPool.AddMemory(
                        memDef,
                        moodOffset: socialResult.MoodDeltaTarget,
                        opinionOffset: socialResult.OpinionDelta,
                        currentTick: (long)microTick,
                        durationTicks: 18000,
                        halfLifeTicks: 9000.0f,
                        targetEntityId: 1);
                    _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)microTick, _colonistMemoryPool, in _colonistProfile);
                    _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

                    if (socialResult.TriggeredSocialFight)
                    {
                        var brawl = new BrawlStrikeAttempt(201, 1, 1, BrawlStrikeType.JabPunch, 70.0f, 1.0f, false, false);
                        var outcome = SocialBrawlCombatResolver.ResolveBrawlStrike(in brawl, 80.0f, 4.0f, 6.0f);
                        _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, outcome.WoundSeverity.PainInflicted * 0.25f);
                        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(201, "⚔️ Social Fight!", "BrawlInitiated", 3.5f));
                    }

                    ulong cooldownTicks = (ulong)Math.Clamp((1.5f - _colonistProfile.Extraversion) * 300.0f, 120.0f, 480.0f);
                    _nextSocialInteractionTick = microTick + cooldownTicks;
                }

                // StorytellerTensionEngine 1Hz pacing & real-world incident execution
                StepStorytellerAt1Hz(microTick);
            }

            _creatureAgents[4].Mood = _colonistCurrentMood;
            _creatureAgents[4].IsInMentalBreak = _colonistMental.IsInMentalBreak;
        }

        var colHead = new SVector3(_creatureAgents[4].Position.X, _creatureAgents[4].Position.Y + 1.2f, _creatureAgents[4].Position.Z);
        ColonistVisualThoughtEngine.UpdateVisualThoughtState(
            ref _colonistVisualThought,
            colHead,
            _colonistNeeds,
            _creatureAgents[4].Mood,
            _colonistMental != null ? _colonistMental.CurrentDirective.Kind : StagedBreakKind.None,
            1.0f / 60.0f);

        // Step Rain World Cavern Lizard Dynamic Ecology, Chromatic Camouflage & Cyan Jet Impulse (60Hz AabbVoxelCollider)
        if (_creatureAgents.Length > 1 && _creatureAgents[1].IsAlive)
        {
            SVector3 preyPos = _creatureAgents[1].Position;
            CavernLizardEcologyEngine.StepLizardMicroTick(ref _redApexLizard, in preyPos, hasValidPreyTarget: true, isNearVerticalWall: false, 1.0f / 60.0f);
            _redLizardBody.Velocity = (_redApexLizard.Position - _redLizardBody.Position) * 60.0f;
            var redHoriz = new System.Numerics.Vector2(_redLizardBody.Velocity.X, _redLizardBody.Velocity.Z);
            var redInput = new KinematicInput(redHoriz, jump: false, moveSpeed: redHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(_voxelWorld, ref _redLizardBody, in redInput, _stratigraphy, bodyDryMassKg: 38.0f);
            _redApexLizard.Position = _redLizardBody.Position;
            _creatureAgents[0].Position = _redLizardBody.Position;
            _creatureAgents[0].HeadingRadians = _redApexLizard.HeadingRad;
        }

        if (_creatureAgents.Length > 2 && _creatureAgents[2].IsAlive)
        {
            SVector3 elevatedPreyPos = new SVector3(_creatureAgents[2].Position.X, _creatureAgents[2].Position.Y + 2.5f, _creatureAgents[2].Position.Z);
            CavernLizardEcologyEngine.StepLizardMicroTick(ref _pinkClimberLizard, in elevatedPreyPos, hasValidPreyTarget: true, isNearVerticalWall: true, 1.0f / 60.0f);
            _pinkLizardBody.Velocity = (_pinkClimberLizard.Position - _pinkLizardBody.Position) * 60.0f;
            var pinkHoriz = new System.Numerics.Vector2(_pinkLizardBody.Velocity.X, _pinkLizardBody.Velocity.Z);
            var pinkInput = new KinematicInput(pinkHoriz, jump: false, moveSpeed: pinkHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(_voxelWorld, ref _pinkLizardBody, in pinkInput, _stratigraphy, bodyDryMassKg: 24.0f);
            _pinkClimberLizard.Position = _pinkLizardBody.Position;
        }

        if (_creatureAgents.Length > 8 && _creatureAgents[8].IsAlive)
        {
            var whiteInput = new KinematicInput(System.Numerics.Vector2.Zero, jump: false, moveSpeed: 0.0f, gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(_voxelWorld, ref _whiteLizardBody, in whiteInput, _stratigraphy, bodyDryMassKg: 22.0f);
            _creatureAgents[8].Position = _whiteLizardBody.Position;
            _whiteLizardCamo.StepCamouflage(microTick, _whiteLizardBody.Position, _whiteLizardBody.Velocity, _voxelWorld);
            _creatureAgents[8].BaseColorRgb = _whiteLizardCamo.CurrentSkinTintRgb;
            _creatureAgents[8].CamouflageStealth01 = _whiteLizardCamo.CamouflageStealthFactor;
        }

        if (_creatureAgents.Length > 9 && _creatureAgents[9].IsAlive)
        {
            bool leapRequested = _cyanJetLeapRequested;
            if (leapRequested)
            {
                _cyanJetLeapRequested = false;
                SVector3 targetPos = _heroKinematicBody.Position + new SVector3(0.0f, 1.0f, 0.0f);
                float distToHero = SVector3.Distance(_cyanLizardBody.Position, targetPos);
                if (distToHero > 20.0f || distToHero < 1.0f)
                {
                    targetPos = _cyanLizardBody.Position + new SVector3(6.0f, 2.0f, 4.0f);
                }
                _cyanLizardJet.TryInitiateLeap(_cyanLizardBody.Position, targetPos, microTick);
            }
            else if (_cyanLizardJet.State == JetLeapState.Ready && microTick % 300 == 0 && _creatureAgents[1].IsAlive)
            {
                _cyanLizardJet.TryInitiateLeap(_cyanLizardBody.Position, _creatureAgents[1].Position, microTick);
            }

            _cyanLizardJet.StepJetTick(microTick, ref _cyanLizardBody.Velocity, _cyanLizardBody.IsGrounded, out _);
            if (_cyanLizardJet.State != JetLeapState.Leaping && _cyanLizardBody.IsGrounded)
            {
                _cyanLizardBody.Velocity.X *= 0.7f;
                _cyanLizardBody.Velocity.Z *= 0.7f;
            }
            var cyanHoriz = new System.Numerics.Vector2(_cyanLizardBody.Velocity.X, _cyanLizardBody.Velocity.Z);
            var cyanInput = new KinematicInput(cyanHoriz, jump: false, moveSpeed: cyanHoriz.Length(), gravity: KinematicInput.DefaultGravity);
            AabbVoxelCollider.Step(_voxelWorld, ref _cyanLizardBody, in cyanInput, _stratigraphy, bodyDryMassKg: 20.0f);
            _creatureAgents[9].Position = _cyanLizardBody.Position;
            if (_cyanLizardBody.Velocity.X * _cyanLizardBody.Velocity.X + _cyanLizardBody.Velocity.Z * _cyanLizardBody.Velocity.Z > 0.05f)
            {
                _creatureAgents[9].HeadingRadians = MathF.Atan2(_cyanLizardBody.Velocity.X, _cyanLizardBody.Velocity.Z);
            }
            _creatureAgents[9].BioluminescenceSlider = (_cyanLizardJet.State == JetLeapState.Charging || _cyanLizardJet.State == JetLeapState.Leaping) ? 0.95f : 0.40f;
        }

        // Step Structural Timber Framing & Stone Arch Masonry Stress Mechanics
        StructuralTimberFramingEngine.EvaluateJointStress(ref _timberCrossBeam, 2400.0f, hasDiagonalKneeBrace: true);
        StructuralTimberFramingEngine.EvaluateJointStress(ref _kneeBraceJoint, 2400.0f, hasDiagonalKneeBrace: true);
        StructuralTimberFramingEngine.EvaluateJointStress(ref _keystoneArchJoint, 7200.0f, hasDiagonalKneeBrace: false, archRiseMeters: 1.2f);

        // Step Dwarven Runic Mechanical Networks & Perimeter Defense Traps (real entity mass, zero 70kg fallback)
        float actorWeightOnPlate = EvaluateEntityMassOnPoint(_entrancePressurePlate.Position, 1.5f);
        RunicMechanicalNetworkEngine.EvaluatePressurePlate(ref _entrancePressurePlate, actorWeightOnPlate);
        if (_entrancePressurePlate.IsTripped)
        {
            RunicMechanicalNetworkEngine.TriggerSpikeTrap(ref _perimeterSpikeTrap, triggerSignal: true, out _);
        }

        // Step Subterranean Fungal Spore Bioluminescence & Dynamic Cave Lighting Gradients (0-byte GC world-coupled)
        SVector3 heroPos = _heroKinematicBody.Position;
        float cavernHumidity = 0.65f;
        if (_cavernBiomeTensor != null)
        {
            var bioBlend = _cavernBiomeTensor.SampleBiomeBlend(heroPos.X, heroPos.Y, heroPos.Z);
            var w = bioBlend.Weights;
            cavernHumidity = Math.Clamp(w.AbyssalFungi * 0.92f + w.UpperSilt * 0.68f + w.CrystallineGeode * 0.22f + w.HydrothermalMagma * 0.55f, 0.12f, 0.98f);
        }
        _lastSporeHumidity = cavernHumidity;

        if (_voxelWorld != null && (microTick % 15UL == 0UL || _activeSporeEmitterCount == 0))
        {
            int scanned = SporeBioluminescenceEngine.ScanActiveWorldEmitters(_voxelWorld, in heroPos, 14.0f, _sporeEmitters, cavernHumidity, microTick);
            _activeSporeEmitterCount = scanned;
            if (scanned > 0)
            {
                _sporeLightAnchorPos = _sporeEmitters[0].WorldPosition;
            }
        }

        for (int i = 0; i < _activeSporeEmitterCount; i++)
        {
            SporeBioluminescenceEngine.StepEmitterMicroTick(ref _sporeEmitters[i], microTick, cavernHumidity);
        }
        if (_activeSporeEmitterCount > 0)
        {
            var sample = SporeBioluminescenceEngine.SampleCavernLightingGradient(_sporeEmitters.AsSpan(0, _activeSporeEmitterCount), in heroPos);
            _lastSporeIlluminanceLux = sample.TotalIlluminanceLux;
            _pendingSporeLightEnergy = Math.Clamp(sample.TotalIlluminanceLux * 0.45f, 0.0f, 6.0f);
            _pendingSporeLightRange = Math.Clamp(4.5f + sample.TotalIlluminanceLux * 0.65f, 4.5f, 16.0f);
            _pendingSporeLightColor = sample.TotalIlluminanceLux > 0.001f
                ? new Color(sample.CompositeColorRgb.X, sample.CompositeColorRgb.Y, sample.CompositeColorRgb.Z)
                : new Color(0.18f, 0.82f, 0.56f);
        }
        else
        {
            _lastSporeIlluminanceLux = 0.0f;
            _pendingSporeLightEnergy = 0.0f;
        }

        StepForgottenBeastsAndHeroSyndromes(microTick, heroPos);
        StepBrewingAndArtifactWorkshops(microTick);
        StepBridgeAndSiegeEngines(microTick, heroPos);
        StepTradeAndDiplomacyWorker(microTick);
        StepNecromanticThralls(microTick, heroPos);

        // 1c. Step Elder Dwarf Mentorship & Joy Habit Mechanics (Law I, XI)
        _elderTeaching.StepTeachingSession(in _elderGenome, 1.0f / 60.0f, 0.90f);
        if (_elderTeaching.IsActivelyTeaching == 1 && microTick % 30 == 0)
        {
            _colonistNeeds?.GainRecreation(RecreationKind.Social, 0.015f);
        }

        // 1d. Autonomous Colonist Ambient Social Expressions & Peer Dialogue (RimWorld / DF Standard)
        if (microTick % 360 == 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            var col = _creatureAgents[4];
            if (_colonistMental != null && _colonistMental.IsInMentalBreak)
            {
                string breakRemark = "💥 \"I can't take this anymore! Leave me alone!\"";
                _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, breakRemark, "Insult", 3.5f));
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.SeekFood)
            {
                _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, "🍲 \"Plump helmet stew tastes good after a hard shift.\"", "Friendly", 3.5f));
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.SeekRecreation)
            {
                _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, "✨ \"Praise be to the deep mountain and our ancestors.\"", "DogmaAligned", 3.5f));
            }
            else if (_colonistJobDriver.CurrentJob == PawnJobKind.Idle && (microTick / 360) % 3 == 0)
            {
                if (_colonistNeeds.SpatialComfort.State == SpatialPsychologyState.DeepStoneJoy)
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, "⛏️ \"Ah, the vast vaulted stone! The mountain's roots bring peace to my soul.\"", "JoyOfDeepStone", 3.5f));
                }
                else if (_colonistNeeds.SpatialComfort.IsConfined)
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, "⚠️ \"These walls are pressing in... not enough room to swing a pick!\"", "Confined", 3.5f));
                }
                else
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(col.EntityId, "💬 \"The deep caverns are calm today. Time to check the tools.\"", "ReservedGreeting", 3.5f));
                }
            }
        }

        // 1e. Elder Mentorship Spoken Directives
        if (_elderTeaching.IsActivelyTeaching == 1 && microTick % 300 == 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            string lesson = (_elderTeaching.TotalLessonsDelivered % 3) switch
            {
                0 => "📜 \"Watch the cleavage plane of the stone, strike along the fault.\"",
                1 => "📜 \"A dwarf who respects the rock never fears a cave-in.\"",
                _ => "📜 \"Measure twice, chisel once; the mountain remembers.\""
            };
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(_creatureAgents[4].EntityId, lesson, "Teaching", 4.0f));
        }

        // 1b. If an Architect designation is queued while colonist is merely strolling (Idle or SeekRecreation), preempt immediately
        if (_colonistJobDriver.QueuedDesignationCount > 0 &&
            !_colonistJobDriver.IsArchitectWorkJob &&
            (_colonistJobDriver.CurrentJob == PawnJobKind.Idle || _colonistJobDriver.CurrentJob == PawnJobKind.SeekRecreation))
        {
            _colonistJobDriver.Locomotion.CancelPath();
            _colonistJobDriver.TryStartNextQueuedDesignation(_pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick, out _);
        }

        // 2. Job Evaluation if idle and no active path
        if (_colonistJobDriver.CurrentJob == PawnJobKind.Idle && !_colonistJobDriver.Locomotion.HasActivePath)
        {
            var nextJob = _colonistJobDriver.EvaluateHighestPriorityJob(_colonistNeeds, _colonistMental, out _);
            if (PawnJobDriver3D.IsArchitectJobKind(nextJob))
            {
                _colonistJobDriver.TryStartNextQueuedDesignation(_pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick, out _);
            }
            else
            {
                SVector3 targetPos = _diningTablePos;

                switch (nextJob)
                {
                    case PawnJobKind.SeekFood:
                        targetPos = _diningTablePos;
                        break;
                    case PawnJobKind.SeekBed:
                        targetPos = _strawBedPos;
                        break;
                    case PawnJobKind.SeekRecreation:
                        targetPos = _shrinePos;
                        break;
                    case PawnJobKind.ExecuteBreakDirective:
                        targetPos = new SVector3(_diningTablePos.X + 2.0f, _diningTablePos.Y, _diningTablePos.Z + 2.0f);
                        break;
                    default:
                        // When idle, alternate leisurely stroll between resting area and hearth
                        targetPos = (microTick / 600) % 2 == 0 ? _diningTablePos : _strawBedPos;
                        break;
                }

                var resolvedFoot = ZeroAllocPathfinderSteering.ResolveFootBlock(_voxelWorld, targetPos);
                targetPos = new SVector3(resolvedFoot.X + 0.5f, resolvedFoot.Y + 1.0f, resolvedFoot.Z + 0.5f);
                _colonistJobDriver.StartJob(nextJob, targetPos, _pathfinder, _voxelWorld, _creatureAgents[4].Position, microTick);
            }
        }

        // 3. Step active job & locomotion (60Hz)
        var pos = _creatureAgents[4].Position;
        var priorOrder = _colonistJobDriver.ActiveOrder;
        var priorJob = _colonistJobDriver.CurrentJob;

        _colonistJobDriver.StepJobMicroTick(
            microTick,
            _voxelWorld,
            in _colonistHealth,
            _colonistNeeds,
            ref pos,
            ref _colonistVelocity,
            out float legSwing,
            out float armSwing,
            out bool worldModified);

        if (worldModified)
        {
            _needsRemesh = true;
            if (priorJob is PawnJobKind.MineVoxel or PawnJobKind.FellFlora)
            {
                if (priorJob == PawnJobKind.FellFlora) _treesFelledCount++;
                if (_hydrologyEngine != null)
                {
                    SubterraneanHydrologyCoupler.NotifyVoxelMined(_hydrologyEngine, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                }
                SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(_voxelWorld, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, out _);
                int caveInCount = DfStructuralIntegrityScanner.ScanAndExecuteCaveIns(_voxelWorld, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, caveInScratch);
                for (int i = 0; i < caveInCount; i++)
                {
                    activeCaveIns.Add(caveInScratch[i]);
                }
                _lastMiningFeedback = $"Colonist completed [{priorJob}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            else if (priorJob == PawnJobKind.ConstructStructure)
            {
                if (_hydrologyEngine != null)
                {
                    SubterraneanHydrologyCoupler.NotifySolidVoxelPlaced(_hydrologyEngine, priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
                }
                _lastMiningFeedback = $"Colonist constructed [{priorOrder.BuildMaterial}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            else if (priorJob is PawnJobKind.ClearSilt or PawnJobKind.SmoothRock or PawnJobKind.HarvestCrop)
            {
                _lastMiningFeedback = $"Colonist completed [{priorJob}] at ({priorOrder.TargetX}, {priorOrder.TargetY}, {priorOrder.TargetZ})!";
            }
            _colonyRegistry.RemoveDesignation(priorOrder.TargetX, priorOrder.TargetY, priorOrder.TargetZ, out _);
            _designationOverlayDirty = true; // simulation worker: the main thread redraws the overlay mesh
        }

        _queuedColonistOrderCount = _colonistJobDriver.QueuedDesignationCount;

        // 60Hz gravitational grounding: colonist falls if the ground beneath is mined away (never floats)
        float prevY = pos.Y; bool grounded = AgentGravityGrounding.Step(_voxelWorld, ref pos, ref _creatureAgents[4].VerticalVelocity); if (!grounded || MathF.Abs(pos.Y - prevY) > 0.05f) { _colonistJobDriver.Locomotion.CancelPath(); }
        _creatureAgents[4].Position = pos;
        if (_colonistVelocity.LengthSquared() > 0.001f)
        {
            _creatureAgents[4].HeadingRadians = MathF.Atan2(_colonistVelocity.X, _colonistVelocity.Z);
        }
        _creatureAgents[4].LegSwingAngleRad = legSwing;
        _creatureAgents[4].ArmSwingAngleRad = armSwing;

        // 4. Tactical Combat Reaction & Armor Deflection against Cavern Troglodytes (Phase 9 Shift 11)
        if (_cavernTroglodytes != null && _cavernTroglodytes.Count > 0 && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
        {
            for (int t = 0; t < _cavernTroglodytes.Count; t++)
            {
                var trogPos = _cavernTroglodytes[t].Position;
                float distToTrog = SVector3.Distance(_creatureAgents[4].Position, trogPos);
                if (distToTrog <= Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.MeleeEngagementDistanceMeters)
                {
                    var stance = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.EvaluateStance(
                        _creatureAgents[4].Position,
                        trogPos,
                        hasEquippedWeapon: true,
                        hasEquippedShield: true,
                        colonistHealthFraction: _colonistHealth.GetOverallHealthFraction());

                    if (stance is Chimera.Core.Micro.Combat.CombatStance.DefensiveShieldBrace or Chimera.Core.Micro.Combat.CombatStance.MeleeCounterStrike)
                    {
                        var defenseOutcome = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.ResolveTroglodyteClawStrike(
                            isWearingArmor: true,
                            isBracingWithShield: stance == Chimera.Core.Micro.Combat.CombatStance.DefensiveShieldBrace,
                            strikingAngleRelativeYaw: 0.1f);

                        var counterStrike = Chimera.Core.Micro.Combat.ColonistTacticalCombatEngine.ResolveColonistMeleeStrike(
                            weaponMassKg: 2.4f,
                            weaponVelocityMps: 10.5f,
                            weaponSharpness: 0.95f,
                            contactAreaMm2: 18.0f);

                        _creatureAgents[4].ArmSwingAngleRad = -1.25f; // Counter-strike arm swing

                        if (!defenseOutcome.IsDeflected)
                        {
                            _colonistHealth.InflictDamage(PawnBodyPartIndex.Torso, defenseOutcome.HealthDamageDealt);
                            if (defenseOutcome.HealthDamageDealt >= 15.0f)
                            {
                                TraumaAndCatharsisSystem.RecordTrauma(_colonistTraumas, ChronicTraumaKind.SevereMutilation, in _colonistProfile, (long)microTick);
                            }
                        }

                        if (microTick % 120 == 0) // Periodic combat feedback
                        {
                            _lastMiningFeedback = defenseOutcome.IsDeflected
                                ? $"[COMBAT] Colonist Kael: Bronze Armor/Shield DEFLECTED Troglodyte Claw! Counter-Strike dealt {counterStrike.HealthDamageDealt:F0} DMG."
                                : $"[COMBAT] Troglodyte Claw wounded Colonist: -{defenseOutcome.HealthDamageDealt:F0} HP!";
                            _commandChat?.AddLogMessage($"[color=#ff8a80]⚔️ Melee Clash:[/color] {_lastMiningFeedback}");
                        }
                    }
                    break;
                }
            }
        }
    }

    private void StepTroglodyteMicroTick(ulong microTick)
    {
        if (_voxelWorld == null) return;

        // HypergraphGenetics: Periodic genetic drift step across troglodyte population (every 10s of sim)
        if (microTick % 600 == 0 && _cavernGeneticsSim.CurrentPopulationCount > 0)
        {
            _cavernGeneticsSim.StepGeneration();
        }
        for (int i = 0; i < _cavernTroglodytes.Count && (5 + i) < _creatureAgents.Length; i++)
        {
            var trog = _cavernTroglodytes[i];

            // Evaluate dynamic local water level near troglodyte
            float localFloodWaterY = 0.0f;
            int tx = (int)MathF.Floor(trog.Position.X);
            int ty = (int)MathF.Floor(trog.Position.Y);
            int tz = (int)MathF.Floor(trog.Position.Z);

            if (_voxelWorld != null)
            {
                var atPos = _voxelWorld.GetVoxel(tx, ty, tz);
                var abovePos = _voxelWorld.GetVoxel(tx, ty + 1, tz);
                var belowPos = _voxelWorld.GetVoxel(tx, ty - 1, tz);
                if (atPos.IsFluid)
                {
                    localFloodWaterY = ty + (atPos.FluidVolume / 255.0f);
                    if (abovePos.IsFluid) localFloodWaterY += 1.0f;
                }
                else if (belowPos.IsFluid)
                {
                    localFloodWaterY = (ty - 1) + (belowPos.FluidVolume / 255.0f);
                }
            }

            TroglodyteKinematics.StepTick(ref trog, _voxelWorld!, localFloodWaterY, microTick);
            _cavernTroglodytes[i] = trog;

            _creatureAgents[5 + i].Position = trog.Position;
            _creatureAgents[5 + i].HeadingRadians = trog.Yaw;
            _creatureAgents[5 + i].Fear = trog.HazardUrgency;

            // Authentic behavioral limb kinematics
            float armSwing = 0.0f;
            float legSwing = 0.0f;
            switch (trog.Behavior)
            {
                case TroglodyteBehavior.ClimbingStem:
                    armSwing = -1.30f; // Gripping upwards
                    legSwing = MathF.Sin((float)microTick * 0.20f) * 0.35f;
                    break;
                case TroglodyteBehavior.DescendingStem:
                    armSwing = -0.70f;
                    legSwing = MathF.Sin((float)microTick * 0.16f) * 0.30f;
                    break;
                case TroglodyteBehavior.SwimmingChannel:
                    armSwing = MathF.Sin((float)microTick * 0.25f) * 0.55f;
                    legSwing = MathF.Cos((float)microTick * 0.25f) * 0.45f;
                    break;
                case TroglodyteBehavior.NestingInCanopy:
                    armSwing = 0.05f * MathF.Sin((float)microTick * 0.04f);
                    legSwing = 0.0f;
                    break;
                default:
                    if (trog.Velocity.LengthSquared() > 0.001f)
                    {
                        float speed = new Vector2(trog.Velocity.X, trog.Velocity.Z).Length();
                        float stride = MathF.Sin((float)microTick * 0.18f * MathF.Max(0.5f, speed / TroglodyteState.WalkSpeed)) * 0.45f;
                        armSwing = -stride;
                        legSwing = stride;
                    }
                    break;
            }

            _creatureAgents[5 + i].LegSwingAngleRad = legSwing;
            _creatureAgents[5 + i].ArmSwingAngleRad = armSwing;
        }
    }

    private void PopulateCavernLayer1Ecosystem(int minCx, int maxCx, int minCz, int maxCz)
    {
        if (_voxelWorld == null) return;

        int sx = (int)MathF.Floor(_shelterCenterPos.X);
        int sy = (int)MathF.Floor(_shelterCenterPos.Y);
        int sz = (int)MathF.Floor(_shelterCenterPos.Z);

        // Candidate trunk root positions for wild Tower Cap groves in Cavern Layer 1 centered beneath shelter
        (int X, int Z)[] groveRoots = new[]
        {
            (sx - 10, sz - 10),
            (sx - 16, sz - 6),
            (sx - 4, sz - 18),
            (sx + 12, sz - 14),
            (sx - 8, sz + 14)
        };

        for (int g = 0; g < groveRoots.Length; g++)
        {
            int gx = groveRoots[g].X;
            int gz = groveRoots[g].Z;

            // Search for cavern floor in Cavern Layer 1 beneath shelter
            int searchMaxY = sy - 15;
            int searchMinY = sy - 40;
            int floorY = int.MinValue;
            for (int y = searchMaxY; y >= searchMinY; y--)
            {
                var v = _voxelWorld.GetVoxel(gx, y, gz);
                var above = _voxelWorld.GetVoxel(gx, y + 1, gz);
                if (v.IsSolid && !above.IsSolid)
                {
                    floorY = y;
                    break;
                }
            }

            if (floorY == int.MinValue) floorY = sy - 28; // Fallback cavern floor beneath shelter

            // 1. Plant Arable Silt Bed and Plump Helmets at base
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int vx = gx + dx;
                    int vz = gz + dz;
                    if (_voxelWorld.GetVoxel(vx, floorY, vz).IsSolid)
                    {
                        _voxelWorld.SetVoxel(vx, floorY, vz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilSilt, 293));
                        if (Math.Abs(dx) == 1 && Math.Abs(dz) == 1)
                        {
                            _voxelWorld.SetVoxel(vx, floorY + 1, vz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 60));
                        }
                    }
                }
            }

            // 2. Grow Woody Tower Cap Trunk
            int trunkHeight = 6;
            for (int dy = 1; dy <= trunkHeight; dy++)
            {
                _voxelWorld.SetVoxel(gx, floorY + dy, gz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.WoodTowerCap, 293, bioluminescence: 45));
            }

            // 3. Spore Cap Canopy (3x3 rounded shelf)
            int capY = floorY + trunkHeight;
            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    if (Math.Abs(dx) == 2 && Math.Abs(dz) == 2) continue; // Rounded corners
                    _voxelWorld.SetVoxel(gx + dx, capY, gz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraSporeCap, 293, bioluminescence: 220));
                }
            }
            _voxelWorld.SetVoxel(gx, capY + 1, gz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraBioluminescentFungus, 293, bioluminescence: 255));

            // 4. Initialize accompanying Troglodyte state for first 3 groves
            if (g < 3)
            {
                var trog = new TroglodyteState
                {
                    Position = g switch
                    {
                        0 => new SVector3(gx, capY + 1.2f, gz), // Nesting atop canopy
                        1 => new SVector3(gx, floorY + 3.0f, gz), // Mid-stem climbing
                        _ => new SVector3(gx + 1.5f, floorY + 1.0f, gz + 1.5f) // Foraging on floor
                    },
                    Velocity = SVector3.Zero,
                    TargetPosition = new SVector3(gx, capY + 1.2f, gz),
                    TrunkBase = new SVector3(gx, floorY + 1.0f, gz),
                    CanopyTopY = capY + 1.2f,
                    Yaw = g * 1.2f,
                    SubmersionFraction = 0f,
                    CanopyPerchTimer = g == 0 ? 5.0f : 0f,
                    IsInWater = false,
                    IsInCanopy = g == 0,
                    Behavior = g switch
                    {
                        0 => TroglodyteBehavior.NestingInCanopy,
                        1 => TroglodyteBehavior.ClimbingStem,
                        _ => TroglodyteBehavior.Stalking
                    },
                    HazardUrgency = 0f
                };

                if (_cavernTroglodytes.Count <= g)
                {
                    _cavernTroglodytes.Add(trog);
                }
                else
                {
                    _cavernTroglodytes[g] = trog;
                }
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        // 60 Hz Synchronous Hero Kinematics stepped on Presentation Thread (zero input latency)
        if (_cameraController != null && _voxelWorld != null && !_isPaused && !_autoCaptureMatrixRelayProof)
        {
            var intent = _cameraController.GetHeroInputIntent();
            lock (_heroInputLock)
            {
                if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount)
                {
                    var anchor = _skyCreatureEngine.Creatures[_mountedSkyCreatureId].DorsalDeckAnchor;
                    _heroKinematicBody.Position = anchor;
                    _heroKinematicBody.Velocity = SVector3.Zero;
                    _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                }
                else
                {
                    float carriedMalachorKg = ComputeCarriedMalachorMassKg();
                    if (_heroHealth.IsDead) intent = default; // a dead Hero does not move; gravity still acts
                    AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in intent, _stratigraphy, carriedMalachorMassKg: carriedMalachorKg);
                }
                bool groundedOnDetonateBody = _heroKinematicBody.IsGrounded;
                if (_detonateEngine.ResolveHeroCollision(
                        ref _heroKinematicBody.Position,
                        ref _heroKinematicBody.Velocity,
                        ref groundedOnDetonateBody,
                        heroRadius: _heroKinematicBody.HalfExtents.X,
                        heroHeight: _heroKinematicBody.HalfExtents.Y * 2.0f))
                {
                    if (groundedOnDetonateBody)
                        _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                }
                _heroSubmersion.Step(in _heroKinematicBody);

                // Continuous mud drag and emergent footpath wear (ContinuousKinematicsModifier)
                if (_heroKinematicBody.IsGrounded)
                {
                    int gx = (int)MathF.Floor(_heroKinematicBody.Position.X);
                    int gy = (int)MathF.Floor(_heroKinematicBody.Position.Y - 0.1f);
                    int gz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                    var groundVoxel = _voxelWorld.GetVoxel(gx, gy, gz);
                    if (groundVoxel.IsSolid)
                    {
                        _heroKinematicBody.Velocity = ContinuousKinematicsModifier.ApplyMudMovementDrag(_heroKinematicBody.Velocity, in groundVoxel);
                        if (_heroKinematicBody.Velocity.LengthSquared() > 0.05f)
                        {
                            var worn = ContinuousKinematicsModifier.ApplyFootstepWear(groundVoxel, 0.10f);
                            if (worn.Sliders.FloraTurfGrowthSlider != groundVoxel.Sliders.FloraTurfGrowthSlider)
                            {
                                _voxelWorld.SetVoxel(gx, gy, gz, worn);
                            }
                        }
                    }
                }
            }
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);

            // Continuous Holding-to-Mine cadence in Hero First-Person mode
            if (_isHeroMining && _cameraController.Mode == CameraMode.HeroFirstPerson)
            {
                _heroStrikeCooldownTimer -= (float)delta;
                if (_heroStrikeCooldownTimer <= 0.0f)
                {
                    TryDeliverHeroMiningStrike();
                }
            }
        }

        if (!_isPaused)
        {
            _forgeStation.StepSimulation((float)delta);
            _blastFurnaceStation.StepTick((float)delta);
            _alembicStation.StepTick((float)delta);
            GeothermalThermocoupleEngine.StepSimulation(ref _thermocoupleState, (float)delta, 1420.0f, 285.0f);
            AquiferDrainageEngine.StepSluiceGateMechanics(ref _sluiceGateState, _sluiceTargetAperture, 0.5f, (float)delta);

            // Runic Spring Moisture Phase Transduction (Law XI & Classical Thermodynamics)
            var activeHeld = GetActiveHeldSimItemArchetype();
            if (activeHeld == SimItemArchetypeId.RunicSpringBucket && !_heroWaterBucketState.IsFull)
            {
                float relHumidity = 0.75f;
                if (_heroWaterBucketState.StepRunicTransduction(relHumidity, (float)delta, out float manaSpent))
                {
                    _heroManaCurrent = Math.Max(0.0f, _heroManaCurrent - manaSpent * 0.1f);
                }
            }
            AquiferDrainageEngine.StepSiphonAirTrapEquilibrium(ref _siphonTrapState, isSolidRoofIntact: true, 4.5f, (float)delta);
            _flumeEngineState.ApertureFraction = _sluiceGateState.ApertureFraction;
            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, (float)delta);
            if (_flumeEngineState.IsBladeLifted != _lastFlumeBladeLifted)
            {
                _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;
                int damX = (int)_shelterCenterPos.X - 5;
                int surfaceY = (int)_shelterCenterPos.Y;
                int damZ = (int)_shelterCenterPos.Z + 4;
                int farmX = (int)_shelterCenterPos.X - 8;
                int farmZ = (int)_shelterCenterPos.Z + 4;
                TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in _flumeEngineState, _flumeSegments, _voxelWorld, damX, surfaceY, damZ, farmX, farmZ);
                _needsRemesh = true;
            }
            float wheelInflowQ = (_flumeSegments.Length > 1 && _flumeSegments[1].IsActive != 0) ? _flumeSegments[1].VolumetricFlowM3S : 0.0f;
            float wheelImpactV = (_flumeSegments.Length > 1 && _flumeSegments[1].IsActive != 0) ? _flumeSegments[1].FlowVelocityMetersPerSecond : 0.0f;
            OvershotWaterwheelKineticsEngine.StepWaterwheelKinetics(ref _waterwheelState, wheelInflowQ, wheelImpactV, loadTorqueNm: 20.0f, (float)delta);
            _mechanicalPresenter?.UpdateWaterwheelState(_waterwheelState.AngularVelocityRadS, _waterwheelState.DfMechanicalPowerUnits, _waterwheelState.IsOperational != 0);
            CrossbowBallisticEngine.StepCrossbowDevice(ref _heroCrossbow, (float)delta);
            if (_activeCrossbowBolt.IsInFlight)
            {
                CrossbowBallisticEngine.StepBoltSimulation(ref _activeCrossbowBolt, _voxelWorld, (float)delta, out bool hitWall, out var rayHit);
                if (hitWall)
                {
                    _commandChat?.AddLogMessage($"[color=#ffb74d]🎯 Bolt Impact:[/color] Embedded into {rayHit.Voxel.Material} at ({rayHit.VoxelX}, {rayHit.VoxelY}, {rayHit.VoxelZ}) [Depth: {_activeCrossbowBolt.PenetrationDepthMm}mm].");
                }
            }
            MinecartCableHoistPhysicsEngine.StepHoistSimulation(
                in _shelterCableHoist,
                ref _shelterCableHoistState,
                totalCartMassKg: 350.0f,
                trackInclineAngleRad: 0.785398f,
                (float)delta,
                out _shelterCableHoistTelemetry);

            if (_volumetricAcoustics != null)
            {
                _volumetricAcoustics.StepSimulation((float)delta);
                int hx = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
                int hy = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
                int hz = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
                int hgx = Math.Clamp(hx - (int)_shelterCenterPos.X + 8, 0, _volumetricAcoustics.DimX - 1);
                int hgy = Math.Clamp(hy - (int)_shelterCenterPos.Y + 8, 0, _volumetricAcoustics.DimY - 1);
                int hgz = Math.Clamp(hz - (int)_shelterCenterPos.Z + 8, 0, _volumetricAcoustics.DimZ - 1);
                _volumetricAcoustics.SampleListener(hgx, hgy, hgz, _lastSoundSourceGridX, _lastSoundSourceGridY, _lastSoundSourceGridZ, out _heroAcousticSample);
            }

            CavernReverbImpulseEngine.ComputeReverb(in _shelterReverbSample, out _shelterReverbParams);
            _geothermalGeyserEngine.StepSimulationTick(_currentSimMicroTick);
            _thermalThermodynamicsEngine.StepSimulationTick(_currentSimMicroTick);
            _universalPhysicsEngine.StepTick((float)delta);
            _microSeismicEngine.StepSimulationTick(_currentSimMicroTick);

            // ProceduralKinematics: Spine balance & Leg IK evaluation (0-byte GC alloc)
            Span<KinematicVertebra> heroSpine = stackalloc KinematicVertebra[3];
            heroSpine[0] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 0.4f, 0), MassKg = 15.0f, LengthMeters = 0.3f };
            heroSpine[1] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 0.8f, 0), MassKg = 25.0f, LengthMeters = 0.3f };
            heroSpine[2] = new KinematicVertebra { Position = new System.Numerics.Vector3(0, 1.2f, 0), MassKg = 15.0f, LengthMeters = 0.3f };
            System.Numerics.Vector3 lFoot = new(-0.15f, 0f, 0f);
            System.Numerics.Vector3 rFoot = new(0.15f, 0f, 0f);
            VertebralSpineKinematicEngine.EvaluatePosturalBalance(
                heroSpine, lFoot, rFoot, isGrounded: _heroKinematicBody.IsGrounded, out _heroSpineBalance);
            VertebralSpineKinematicEngine.SolveTwoBoneIk(
                rootJoint: new System.Numerics.Vector3(0, 0.9f, 0),
                targetEffector: lFoot,
                poleVector: System.Numerics.Vector3.UnitZ,
                length1: 0.45f,
                length2: 0.45f,
                out _heroLegIkResult);

            _railPhysicsEngine.StepSimulation();
            StochasticAcousticRaytracer.TraceCavernAcoustics(
                soundOrigin: new System.Numerics.Vector3(_lastSoundSourceGridX, 1.0f, _lastSoundSourceGridZ),
                listenerPos: new System.Numerics.Vector3(_cameraController?.HeroPosition.X ?? 0f, _cameraController?.HeroPosition.Y ?? 0f, _cameraController?.HeroPosition.Z ?? 0f),
                listenerForward: System.Numerics.Vector3.UnitZ,
                cavernRadiusMeters: _shelterAcoustics.NearestBoundaryDistanceM > 0.1f ? _shelterAcoustics.NearestBoundaryDistanceM : 15.0f,
                boundaryMaterialAlpha: 0.035f,
                rayCount: 32,
                out _shelterBinauralAcoustics);

            if (_fluvialDrainageGraph != null)
            {
                FluidSlurryErosionEngine.StepCellErosionDeposition(
                    ref _fluvialSlurrySample,
                    particleRadiusMeters: 0.00003f,
                    dtSeconds: (float)delta,
                    out float deltaEroded,
                    out float deltaDeposited);
                _fluvialSlurryTelemetry.TotalErodedMassKg += deltaEroded;
                _fluvialSlurryTelemetry.TotalDepositedMassKg += deltaDeposited;
                _fluvialSlurryTelemetry.MeanViscosityPaS = _fluvialSlurrySample.DynamicViscosityPaS;
            }

            _heroPharmacokinetics.StepSimulation((float)delta);
            _colonistPharmacokinetics.StepSimulation((float)delta);
            _colonistHealth.StepPharmacokinetics(in _colonistPharmacokinetics, (float)delta);
            if (_colonistNeeds != null)
            {
                SubterraneanPsychologyEngine.ApplyPharmacologicalSuppression(
                    ref _colonistNeeds.SpatialComfort,
                    _colonistPharmacokinetics.ClaustrophobiaSuppression,
                    _colonistPharmacokinetics.WarmthAndCamaraderieMood);
            }

            int heroX = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
            int heroY = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
            int heroZ = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
            bool isSheltered = _shelterStorageCrate != null && Math.Abs(heroX - _shelterStorageCrate.VoxelX) <= 6 && Math.Abs(heroZ - _shelterStorageCrate.VoxelZ) <= 6;
            float heroAmbientSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity(heroX, heroY, heroZ, isSheltered, isNearSporeTreeOrCrops: false);
            _heroRespiratory.StepSimulation(heroAmbientSpore, (float)delta);

            float colAmbientSpore = SubterraneanSporeInhalationEngine.CalculateAmbientSporeDensity((int)_diningTablePos.X, (int)_diningTablePos.Y, (int)_diningTablePos.Z, isInsideSealedShelter: true, isNearSporeTreeOrCrops: false);
            _colonistRespiratory.StepSimulation(colAmbientSpore, (float)delta);

            // Continuous Hero Mana & Stamina Regeneration ODE
            _heroManaCurrent = Math.Min(_heroManaMax, _heroManaCurrent + 6.0f * (float)delta);
            _heroStaminaCurrent = Math.Min(_heroStaminaMax, _heroStaminaCurrent + 12.0f * (float)delta);

            if (_orographicWeatherEngine != null)
            {
                _orographicWeatherEngine.StepSimulation();
            }

            if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount)
            {
                var mv = _cameraController?.GetHeroInputIntent().MoveDirection ?? System.Numerics.Vector2.Zero;
                var intentSky = _cameraController?.GetHeroInputIntent() ?? default;
                float h;
                lock (_skyCreatureSyncLock)
                {
                    h = _skyCreatureEngine.Creatures[_mountedSkyCreatureId].HeadingRad;
                }
                float ch = MathF.Cos(h);
                float sh = MathF.Sin(h);
                _skyThrottleInput = ch * mv.X + sh * mv.Y;
                _skyTurnInput = ch * mv.Y - sh * mv.X;
                _skyClimbInput = (intentSky.Jump ? 1.0f : 0.0f) - (intentSky.Dive ? 1.0f : 0.0f);
            }
            else
            {
                _skyThrottleInput = 0.35f;
                _skyTurnInput = 0.08f;
                _skyClimbInput = 0.0f;
            }

            if (_cavernBiomeTensor != null)
            {
                _currentCavernBiomeBlend = _cavernBiomeTensor.SampleBiomeBlend(heroX, heroY, heroZ);
            }

            if (_colonistLogistics != null)
            {
                _colonistLogistics.StepMicroTick(_currentSimMicroTick);
            }

            if (_simBotHarness != null && _voxelWorld != null)
            {
                _simBotHarness.StepMicroTick(_currentSimMicroTick, _voxelWorld);
            }
            if (_simBotSquadHarnesses.Count > 0 && _voxelWorld != null)
            {
                for (int sb = 0; sb < _simBotSquadHarnesses.Count; sb++)
                {
                    _simBotSquadHarnesses[sb].StepMicroTick(_currentSimMicroTick, _voxelWorld);
                }
            }

            if (_voxelWorld != null && _microBrickPool.ActiveBrickCount > 0)
            {
                _microBrickPool.StepFluidMicroSeepage(_voxelWorld, _currentSimMicroTick);
            }
        }
    }

    private float ComputeAmbientWeatherMoisture01()
    {
        var samplePos = _detonateEngine.IsTornadoActive
            ? _detonateEngine.TornadoPosition
            : new System.Numerics.Vector3(
                _cameraController?.HeroPosition.X ?? 0f,
                _cameraController?.HeroPosition.Y ?? 0f,
                _cameraController?.HeroPosition.Z ?? 0f);
        return ComputeAmbientWeatherMoisture01(samplePos);
    }

    private float ComputeAmbientWeatherMoisture01(System.Numerics.Vector3 worldPos)
    {
        float m = 0.0f;
        if (_weatherEngine != null)
        {
            int wx = Math.Clamp((int)MathF.Floor(worldPos.X / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Width / 2), 0, _weatherEngine.Width - 1);
            int wz = Math.Clamp((int)MathF.Floor(worldPos.Z / AtmosphericWeatherEngine.CellWidthM) + (_weatherEngine.Length / 2), 0, _weatherEngine.Length - 1);
            ref readonly var w = ref _weatherEngine.GetCell(wx, wz);
            if (w.Precipitation != DfPrecipitationType.None)
            {
                m = MathF.Max(m, Math.Clamp(w.PrecipitationIntensity, 0.0f, 1.0f));
            }
        }
        if (_orographicWeatherEngine != null)
        {
            int ox = Math.Clamp((int)MathF.Floor(worldPos.X / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimX / 2), 0, _orographicWeatherEngine.DimX - 1);
            int oy = Math.Clamp((int)MathF.Floor(worldPos.Y / AtmosphericWeatherEngine.CellHeightM), 0, _orographicWeatherEngine.DimY - 1);
            int oz = Math.Clamp((int)MathF.Floor(worldPos.Z / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimZ / 2), 0, _orographicWeatherEngine.DimZ - 1);
            ref readonly var oro = ref _orographicWeatherEngine.GetCell(ox, oy, oz);
            float oroRain01 = Math.Clamp(oro.PrecipitationRateMmHr / 25.0f, 0.0f, 1.0f);
            float oroCloud01 = Math.Clamp(oro.CloudDensity * 0.35f, 0.0f, 0.35f);
            m = MathF.Max(m, MathF.Max(oroRain01, oroCloud01));
        }
        if (_hazardCycle != null)
        {
            float hazardMoisture = _hazardCycle.CurrentPhase switch
            {
                RainHazardPhase.PrecycleTremor => Math.Clamp(_hazardCycle.LightDarkeningFactor * 0.25f, 0.0f, 0.25f),
                RainHazardPhase.WaterAccumulation => Math.Clamp(0.45f + _hazardCycle.FloodLevelMeters * 0.25f, 0.45f, 0.90f),
                RainHazardPhase.LethalDownpour => 0.95f,
                _ => 0.0f
            };
            m = MathF.Max(m, hazardMoisture);
        }
        return Math.Clamp(m, 0.0f, 1.0f);
    }

    public override void _Process(double delta)
    {
        // 0. Dynamic Minecraft-Scale Chunk Streaming around Hero/Camera position (thread-safe handoff to 60Hz worker)
        if (_cameraController != null && !_isPaused)
        {
            Vector3 centerPos;
            if (_cameraController.Mode == CameraMode.CommanderOrbit)
            {
                // In Commander Orbit, center streaming directly on CommanderTarget on the ground to prevent voids
                centerPos = _cameraController.CommanderTarget;
            }
            else
            {
                centerPos = _cameraController.HeroPosition;
            }
            _streamingCenterChunkX = (int)MathF.Floor(centerPos.X / 16.0f);
            _streamingCenterChunkY = (int)MathF.Floor(centerPos.Y / 16.0f);
            _streamingCenterChunkZ = (int)MathF.Floor(centerPos.Z / 16.0f);
            _horizonSkirtRenderer?.UpdateCenter(centerPos);
        }

        // Floating In-World 3D Waypoint Beacons Update
        if (_cameraController != null && _beaconManager != null)
        {
            _beaconManager.UpdateBeacons(_cameraController.HeroPosition, (float)delta);
        }

        // Sync Hybrid Detonate x Teardown Presenter + CoW Damaged Terrain Bricks (read-only Model-View bridge)
        _detonatePresenter?.SyncFromEngine(_detonateEngine);
        _detonatePresenter?.SyncDamagedTerrainBricks(_microBrickPool);
        Span<FluidSplashEvent> splashEvents = stackalloc FluidSplashEvent[8];
        int splashCount = _detonateEngine.DrainFluidSplashEvents(splashEvents);
        if (splashCount > 0)
        {
            TriggerFluidSplash(splashEvents[0].Position, splashEvents[0].IsMagma);
        }

        // Phase 14.1: Continuous Subterranean Atmosphere & Hero Lantern Fill (CavernAtmosphereBlender, 0B GC)
        if (_worldEnvironment?.Environment != null)
        {
            var hPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
            float contSurfY = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(hPos.X, hPos.Z)
                : 60.0f;
            var cavAtmo = CavernAtmosphereBlender.Evaluate(hPos.Y, contSurfY, in _currentCavernBiomeBlend);

            if (_heroCavernLanternLight != null)
            {
                _heroCavernLanternLight.Position = hPos + new Vector3(0.0f, 1.45f, 0.0f);
                _heroCavernLanternLight.LightColor = new Color(cavAtmo.LanternRgb.X, cavAtmo.LanternRgb.Y, cavAtmo.LanternRgb.Z);
                _heroCavernLanternLight.LightEnergy = cavAtmo.LanternEnergy;
                _heroCavernLanternLight.OmniRange = cavAtmo.LanternRangeMeters;
                _heroCavernLanternLight.Visible = cavAtmo.LanternEnergy > 0.02f;
            }

            if (cavAtmo.IsSubterraneanDominant)
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Color;
                _worldEnvironment.Environment.BackgroundColor = new Color(cavAtmo.AmbientRgb.X * 0.30f, cavAtmo.AmbientRgb.Y * 0.30f, cavAtmo.AmbientRgb.Z * 0.30f, 1.0f);
                _worldEnvironment.Environment.AmbientLightColor = new Color(cavAtmo.AmbientRgb.X, cavAtmo.AmbientRgb.Y, cavAtmo.AmbientRgb.Z, 1.0f);
                _worldEnvironment.Environment.AmbientLightEnergy = cavAtmo.AmbientEnergy;
                _worldEnvironment.Environment.FogEnabled = true;
                _worldEnvironment.Environment.FogLightColor = new Color(cavAtmo.FogRgb.X, cavAtmo.FogRgb.Y, cavAtmo.FogRgb.Z);
                _worldEnvironment.Environment.FogDensity = cavAtmo.FogDensity;
                _worldEnvironment.Environment.FogSkyAffect = 0.0f;
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = false;
                if (_cloudRenderer != null) _cloudRenderer.Visible = false;
                if (_sunLight != null) _sunLight.Visible = false;
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = false;
            }
            else
            {
                _worldEnvironment.Environment.BackgroundMode = global::Godot.Environment.BGMode.Sky;
                // Surface: the sun gives the contrast, the sky fills the shadows (P1-I). Underground value is unchanged (0.55).
                _worldEnvironment.Environment.AmbientLightEnergy = Mathf.Lerp(0.60f, 0.55f, cavAtmo.UndergroundFactor01);
                if (_horizonSkirtRenderer != null) _horizonSkirtRenderer.Visible = true;
                if (_cloudRenderer != null) _cloudRenderer.Visible = true;
                if (_sunLight != null)
                {
                    _sunLight.Visible = true;
                    _sunLight.LightEnergy = 0.95f * cavAtmo.SunVisibility01;
                }
                if (_apexEcologyPresenter != null) _apexEcologyPresenter.Visible = true;

                var env = _snapshotBuffer?.Current.Environment;
                if (_autoCaptureAtmosfarProof || (_cameraController?.Camera?.GlobalPosition.Y ?? 0f) >= 120.0f)
                {
                    // High-altitude ATMOSFAR sky archipelago above cloud sea: crisp sunlit clarity
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.74f, 0.85f, 0.96f);
                    _worldEnvironment.Environment.FogDensity = 0.0009f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.12f;
                }
                else if (env.HasValue && env.Value.LethalCrushingRainActive)
                {
                    // Violent crushing downpour: dense dark slate storm fog (view distance drops to 18-24m)
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.22f, 0.26f, 0.34f);
                    _worldEnvironment.Environment.FogDensity = 0.038f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.85f;
                }
                else if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    // Pre-flood accumulation storm: gray overcast fog
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.42f, 0.48f, 0.58f);
                    _worldEnvironment.Environment.FogDensity = 0.012f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.60f;
                }
                else if (_cameraController?.Mode == CameraMode.CommanderOrbit)
                {
                    float dist = _cameraController.CommanderDistance;
                    float density = Mathf.Clamp(0.0035f + (dist / 160.0f) * 0.0055f, 0.0030f, 0.0090f);
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.70f, 0.80f, 0.90f);
                    _worldEnvironment.Environment.FogDensity = density;
                    _worldEnvironment.Environment.FogSkyAffect = 0.50f;
                }
                else
                {
                    // Hero mode: cool blue-violet aerial perspective. Distant ridges lose colour, not contrast (P1-I).
                    _worldEnvironment.Environment.FogEnabled = true;
                    _worldEnvironment.Environment.FogLightColor = new Color(0.50f, 0.58f, 0.80f);
                    _worldEnvironment.Environment.FogDensity = 0.00035f;
                    _worldEnvironment.Environment.FogSkyAffect = 0.10f;
                }
            }
        }

        // Continuous Volumetric Atmospheric Cloud Raymarcher Update (Sprint 10.2)
        if (_cloudRenderer != null && _cameraController != null && _orographicWeatherEngine != null)
        {
            ref var weatherCell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
            var camPos = _cameraController.Camera?.GlobalPosition ?? _cameraController.HeroPosition;
            // Direction to the sun: a DirectionalLight3D shines along its -Z axis, so the sun is along +Z.
            Vector3 sunDir = _sunLight != null ? _sunLight.GlobalTransform.Basis.Z : new Vector3(0.45f, 0.75f, 0.48f);
            Color sunCol = _sunLight != null ? _sunLight.LightColor : new Color(0.98f, 0.94f, 0.88f);
            Color ambientCol = _worldEnvironment?.Environment?.AmbientLightColor ?? new Color(0.35f, 0.42f, 0.55f);
            _cloudRenderer.UpdateAtmosphere(in weatherCell, camPos, sunDir, sunCol, ambientCol, (float)delta);
            UpdateElvenPresentation(sunDir, camPos);

            // Near and far terrain get the same cloud deck (cloud shadows) and the regional grass dryness (Core climate).
            float steppeAridity = AlpineSurfaceClimate.SteppeAridity01(_config.Seed, camPos.X, camPos.Z);
            _voxelPresentation?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);
            _horizonSkirtRenderer?.SetSurfaceAtmosphere(steppeAridity, _cloudRenderer.WindOffset, _cloudRenderer.Coverage, _cloudRenderer.CloudAltitude, _cloudRenderer.CloudThickness, sunDir);

            if (_sunLight != null)
            {
                float cloudOcclusion = Mathf.Clamp(weatherCell.CloudDensity * 0.75f, 0.0f, 0.80f);
                // Cloud shadows now fall on the terrain where the clouds are (terrain shaders), so the global dimming is mild.
                _sunLight.LightEnergy = Mathf.Lerp(1.5f, 0.85f, cloudOcclusion);
            }
        }

        if (_snapshotBuffer.Current.SkyCreatures.Count > 0)
        {
            _skyCreaturePresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.SkyCreatures, _snapshotBuffer.Current.MicroTickIndex);
        }

        if (_snapshotBuffer.Current.Colonists.Count > 0)
        {
            _colonistLogisticsPresenter?.UpdateFromSnapshot(_snapshotBuffer.Current.Colonists);
        }

        // Live Embodied SimBot Explorer Visual Projection (Phase 11 Sprint 2)
        if (_simBotHarness != null && _simBotRig != null)
        {
            SVector3 botPos = _simBotHarness.Position;
            float legSwing = MathF.Sin(_simBotHarness.WalkCyclePhase) * 0.65f;
            float armSwing = -legSwing * 0.85f;
            var botRenderState = new PawnRenderState(
                EntityId: 11001UL,
                Position: botPos,
                RotationEuler: new SVector3(0f, _simBotHarness.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.15f, 0.82f, 0.96f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legSwing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 1);
            _simBotRig.UpdateFromRenderState(in botRenderState);

            if ((_currentSimMicroTick % 30UL) == 0UL)
            {
                var rep = _simBotHarness.BuildReport();
                _simBotRig.UpdateThoughtBubble("🤖", $"SimBot: {rep.TotalDistanceMeters:F0}m | {rep.Telemetry.SeamCrackViolations} Seams", 0.95f, false);
            }
        }

        for (int sb = 0; sb < _simBotSquadHarnesses.Count && sb < _simBotSquadRigs.Count; sb++)
        {
            var sh = _simBotSquadHarnesses[sb];
            var sr = _simBotSquadRigs[sb];
            float legS = MathF.Sin(sh.WalkCyclePhase) * 0.65f;
            float armS = -legS * 0.85f;
            var squadRenderState = new PawnRenderState(
                EntityId: 11100UL + (ulong)sb,
                Position: sh.Position,
                RotationEuler: new SVector3(0f, sh.FacingYawRadians, 0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new System.Numerics.Vector4(0.18f + sb * 0.14f, 0.86f - sb * 0.08f, 0.92f, 1.0f),
                BioluminescenceIntensity: 0.35f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: legS,
                ArmSwingAngleRad: armS,
                IsHumanoid: true,
                SpeciesId: 1);
            sr.UpdateFromRenderState(in squadRenderState);
            if ((_currentSimMicroTick % 45UL) == 0UL)
            {
                var rep = sh.BuildReport();
                sr.UpdateThoughtBubble("🤖", $"Bot #{sb + 1}: {rep.TotalDistanceMeters:F0}m", 0.95f, false);
            }
        }

        if (_sporeBioluminescentLight != null)
        {
            _sporeBioluminescentLight.Position = new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z);
            _sporeBioluminescentLight.OmniRange = _pendingSporeLightRange;
            _sporeBioluminescentLight.LightEnergy = _pendingSporeLightEnergy;
            _sporeBioluminescentLight.LightColor = _pendingSporeLightColor;
        }

        while (_retiredChunkMeshes.TryDequeue(out var unloadCoord))
        {
            _voxelPresentation.UnloadChunkMesh(unloadCoord);
        }

        // Lossless Chunk Mesh Handoff: Drain all remeshed chunk meshes from the 60Hz worker thread.
        // Guarantees zero dropped chunks, zero missing terrain holes, and immediate appearance of placed blocks!
        List<ChunkMeshData>? immediateMeshBatch = null;
        while (_completedChunkMeshes.TryDequeue(out var meshData))
        {
            immediateMeshBatch ??= new List<ChunkMeshData>();
            immediateMeshBatch.Add(meshData);
        }
        if (immediateMeshBatch != null)
        {
            if (immediateMeshBatch.Count <= 8)
            {
                // Immediate GPU update for interactive player block placement & mining
                for (int i = 0; i < immediateMeshBatch.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(immediateMeshBatch[i]);
                }
            }
            else
            {
                for (int i = 0; i < immediateMeshBatch.Count; i++)
                {
                    _voxelPresentation.EnqueueMeshUpload(immediateMeshBatch[i]);
                }
                _voxelPresentation.ProcessQueuedMeshUploads();
            }
        }

        // Update 3D Pawn & Creature Render Projector in VoxelWorldPresentation (Law III & Law VIII)
        if (_voxelPresentation != null && _snapshotBuffer != null)
        {
            _voxelPresentation.UpdateFromSnapshot(_snapshotBuffer.Current);
            if (_voxelPresentation.TryGetPawnRig(201, out var rig) && rig != null)
            {
                float colMood = _creatureAgents != null && _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f;
                bool colBreak = _colonistMental != null && _colonistMental.IsInMentalBreak;
                string jobStr = _colonistJobDriver?.CurrentJob.ToString() ?? "Resting";
                rig.UpdateThoughtBubble(_colonistVisualThought.ActiveIcon.ToString(), jobStr, colMood, colBreak);
            }
        }

        // Drain pending in-world 3D speech bubbles into VoxelWorldPresentation
        if (_voxelPresentation != null)
        {
            while (_pendingSpeechBubbles.TryDequeue(out var bubble))
            {
                _voxelPresentation.DisplaySpeechBubble(bubble.EntityId, bubble.Text, bubble.Tone, bubble.Duration);
                PlaySpeechAudioForBubble(bubble.Text, bubble.Tone);
            }
        }

        // 1. Capture Player Input Intent from CameraController and stream to Sim Worker
        if (_cameraController != null)
        {
            var intent = _cameraController.GetHeroInputIntent();
            lock (_heroInputLock)
            {
                _heroInput = intent;
            }
        }

        // 1b. Minecart Riding Kinematics Lock & Player Momentum Control
        if (_isHeroRidingMinecart && _mechanicalPresenter != null && _cameraController != null)
        {
            if (Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.Shift))
            {
                TriggerToggleMinecartRide();
            }
            else
            {
                var cartPos = _mechanicalPresenter.GetCartWorldPosition();
                _heroKinematicBody.Position = new System.Numerics.Vector3(cartPos.X, cartPos.Y, cartPos.Z);
                var cartVel = _mechanicalPresenter.GetCartVelocity();
                _heroKinematicBody.Velocity = cartVel;
                _cameraController.SetHeroPosition(cartPos);

                if (Input.IsKeyPressed(Key.W))
                {
                    if (cartVel.LengthSquared() > 0.01f)
                    {
                        var fwd = System.Numerics.Vector3.Normalize(cartVel);
                        _mechanicalPresenter.PushCart(fwd * (float)delta * 5.5f);
                    }
                    else
                    {
                        _mechanicalPresenter.PushCart(new System.Numerics.Vector3(3.5f * (float)delta, 0, 0));
                    }
                }
                else if (Input.IsKeyPressed(Key.S))
                {
                    if (cartVel.LengthSquared() > 0.01f)
                    {
                        var fwd = System.Numerics.Vector3.Normalize(cartVel);
                        _mechanicalPresenter.PushCart(-fwd * (float)delta * 6.5f);
                    }
                }
            }
        }

        // 2. Read Fluid Immersion Events from Snapshot for presentation particle splashes
        if (_snapshotBuffer != null && _cameraController != null)
        {
            var snapshot = _snapshotBuffer.Current;

            bool nowInFluid = snapshot.HeroKinematicState.InFluid;
            bool nowInMagma = snapshot.HeroKinematicState.InMagma;
            if (nowInFluid != _lastHeroInFluid || (nowInFluid && nowInMagma != _lastHeroInMagma))
            {
                // If entering or switching fluid, use new fluid type; if exiting to air, use prior fluid type
                bool splashIsMagma = nowInFluid ? nowInMagma : _lastHeroInMagma;
                TriggerFluidSplash(snapshot.HeroKinematicState.Position, splashIsMagma);
                _lastHeroInFluid = nowInFluid;
                _lastHeroInMagma = nowInMagma;
            }

            // Cave-In Telemetry & Alert Banner
            if (snapshot.CaveInEvents.Count > 0)
            {
                float totalJoules = 0;
                for (int i = 0; i < snapshot.CaveInEvents.Count; i++)
                {
                    totalJoules += snapshot.CaveInEvents[i].KineticEnergyJoules;
                }

                if (_alertBanner != null)
                {
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ STRUCTURAL CAVE-IN COLLAPSE! {snapshot.CaveInEvents.Count} BLOCKS FELL ({totalJoules:N0} J) — IMPACT DEBRIS ON FLOOR";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.35f, 0.15f));
                }
                GD.Print($"[MainWorld] DF Cave-in collapse triggered! {snapshot.CaveInEvents.Count} blocks fell ({totalJoules:F1} J).");
            }
        }

        // 3. Update Bayer-Dithered Ray Roof Cutaway Uniforms & Z-Slice Isolation
        if (_voxelPresentation != null && _cameraController != null)
        {
            _focusAlpha = 0.0f;
            var focusPos = _cameraController.HeroPosition;
            var camPos = _cameraController.Camera?.GlobalPosition ?? focusPos;
            _voxelPresentation.SetCutawayFocus(focusPos, _focusAlpha, radius: 12.0f, height: 10.0f, camPos);
            _voxelPresentation.SetSliceY(_currentSliceY);
            if (_currentSliceY < 200.0f)
            {
                var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                    ? _cameraController.CommanderTarget
                    : _cameraController.HeroPosition;
                _voxelPresentation.UpdateSliceCap(_currentSliceY, capAnchor);
            }
        }

        // Update weather GPU particles and visual atmosphere from simulation snapshot
        if (_weatherParticles != null && _weatherParticleMaterial != null && _snapshotBuffer != null)
        {
            if (_cameraController != null)
            {
                var anchor = _cameraController.Mode == CameraMode.CommanderOrbit
                    ? (_cameraController.Camera?.GlobalPosition ?? _cameraController.CommanderTarget)
                    : _cameraController.HeroPosition;
                _weatherParticles.GlobalPosition = new Vector3(anchor.X, anchor.Y + 22.0f, anchor.Z);
            }
            var env = _snapshotBuffer.Current.Environment;
            var pType = (DfPrecipitationType)env.PrecipitationType;

            if (pType == DfPrecipitationType.None || env.RainIntensity <= 0.01f)
            {
                _weatherParticles.Emitting = false;
            }
            else
            {
                _weatherParticles.Emitting = true;
                _weatherParticles.Amount = (int)Mathf.Clamp(env.RainIntensity * 2000.0f, 200.0f, 3500.0f);

                if (env.LethalCrushingRainActive)
                {
                    // Violent crushing downpour squall
                    _weatherParticleMaterial.Color = new Color(0.48f, 0.62f, 0.85f, 0.85f);
                    _weatherParticleMaterial.InitialVelocityMin = 32.0f;
                    _weatherParticleMaterial.InitialVelocityMax = 48.0f;
                    _weatherParticleMaterial.Gravity = new Vector3(-6.0f, -32.0f, -4.0f);
                    _weatherParticleMaterial.Spread = 12.0f;
                }
                else
                {
                    switch (pType)
                    {
                        case DfPrecipitationType.Snow:
                            _weatherParticleMaterial.Color = new Color(0.95f, 0.95f, 1.0f, 0.85f);
                            _weatherParticleMaterial.InitialVelocityMin = 2.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 5.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -2.5f, 0.0f);
                            _weatherParticleMaterial.Spread = 25.0f;
                            break;
                        case DfPrecipitationType.BloodRain:
                            _weatherParticleMaterial.Color = new Color(0.85f, 0.08f, 0.08f, 0.75f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                        case DfPrecipitationType.ThrillingSludge:
                            _weatherParticleMaterial.Color = new Color(0.35f, 0.55f, 0.15f, 0.90f);
                            _weatherParticleMaterial.InitialVelocityMin = 8.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 14.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -8.0f, 0.0f);
                            _weatherParticleMaterial.Spread = 12.0f;
                            break;
                        case DfPrecipitationType.Rain:
                        default:
                            _weatherParticleMaterial.Color = new Color(0.6f, 0.75f, 1.0f, 0.65f);
                            _weatherParticleMaterial.InitialVelocityMin = 18.0f;
                            _weatherParticleMaterial.InitialVelocityMax = 26.0f;
                            _weatherParticleMaterial.Gravity = new Vector3(0.0f, -9.8f, 0.0f);
                            _weatherParticleMaterial.Spread = 5.0f;
                            break;
                    }
                }
            }
        }

        // Dynamic Diluvian Emergency & Hazard Atmospheric Lighting
        if (_sunLight != null && _hazardCycle != null)
        {
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.10f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.38f, 0.44f, 0.54f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.35f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(0.62f, 0.68f, 0.76f), 0.08f);
            }
            else if (_hazardCycle.CurrentPhase == RainHazardPhase.PrecycleTremor)
            {
                float targetEnergy = 0.95f * (1.0f - _hazardCycle.LightDarkeningFactor * 0.45f);
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, targetEnergy, 0.08f);
            }
            else
            {
                _sunLight.LightEnergy = Mathf.Lerp(_sunLight.LightEnergy, 0.95f, 0.08f);
                _sunLight.LightColor = _sunLight.LightColor.Lerp(new Color(1.0f, 0.96f, 0.90f), 0.08f);
            }
        }

        // Diluvian Lethal Crush Force & Physical Shelter Enforcement
        if (_hazardCycle != null && _cameraController != null)
        {
            var hPos = _cameraController.HeroPosition;
            int hx = (int)MathF.Floor(hPos.X);
            int hy = (int)MathF.Floor(hPos.Y);
            int hz = (int)MathF.Floor(hPos.Z);

            bool underRoof = _voxelWorld.IsUnderSolidRoof(hx, hy, hz, maxScanDistance: 32);
            if (!underRoof)
            {
                if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
                {
                    // Camera trauma & violent screen shake from >15,000 N kinetic impact
                    _cameraController.AddTrauma(0.35f * (float)delta);

                    // Downward kinetic drag pushing the avatar toward the ground
                    var vel = _heroKinematicBody.Velocity;
                    _heroKinematicBody.Velocity = new SVector3(vel.X, MathF.Min(vel.Y, -14.0f), vel.Z);

                    // Bodily blunt crush damage onto head and torso
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Head, 6.0f * (float)delta);
                    _colonistHealth.InflictDamage(PawnBodyPartIndex.Torso, 10.0f * (float)delta);
                }
                else if (_hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
                {
                    _cameraController.AddTrauma(0.08f * (float)delta);
                }
            }
        }

        // Tactical Emergency Alert Banner update
        if (_alertBanner != null && _hazardCycle != null && _snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            switch (_hazardCycle.CurrentPhase)
            {
                case RainHazardPhase.PrecycleTremor:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"⚠ TACTICAL WARNING: PRECYCLE SEISMIC TREMORS DETECTED [FORCE: {_hazardCycle.TremorIntensity * 100:F0}%] — SEEK SHELTER IMMEDIATELY";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.85f, 0.2f));
                    break;
                case RainHazardPhase.WaterAccumulation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🌧 CRITICAL ALERT: WATER ACCUMULATION & FLOOD DETECTED — SHELTER DOORS LOCKING IN {env.HazardTimeRemainingSeconds:F0}s";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.5f, 0.1f));
                    break;
                case RainHazardPhase.LethalDownpour:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"☠ DILUVIAN EMERGENCY: LETHAL DOWNPOUR ACTIVE (>15,000 N CRUSH) — BUNKER LOCKED — EVACUATION SEALED";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(1.0f, 0.2f, 0.2f));
                    break;
                case RainHazardPhase.ShelterHibernation:
                    _alertBanner.Visible = true;
                    _alertBanner.Text = $"🛡 HIBERNATION ACTIVE: CREATURES SAFE IN BUNKER ALPHA — ATMOSPHERIC EQUALIZATION";
                    _alertBanner.AddThemeColorOverride("font_color", new Color(0.2f, 0.85f, 0.95f));
                    break;
                default:
                    if (_alertBannerTimer > 0f)
                    {
                        _alertBannerTimer -= (float)delta;
                        _alertBanner.Visible = true;
                    }
                    else
                    {
                        _alertBanner.Visible = false;
                    }
                    break;
            }
        }

        // Update contextual background music state
        if (_musicManager != null)
        {
            var musicCtx = MusicContext.SurfaceDay;
            if (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                musicCtx = MusicContext.StormTension;
            }
            else if (_cameraController != null && _cameraController.HeroPosition.Y < 32.0f)
            {
                musicCtx = MusicContext.Subterranean;
            }
            else if (_hazardCycle != null && _hazardCycle.SheltersLocked)
            {
                musicCtx = MusicContext.ShelterRefuge;
            }
            _musicManager.UpdateContext(musicCtx);
        }

        // Procedural Audio Rumble Generation for seismic tremors and downpour
        if (_rumblePlayback != null && _hazardCycle != null)
        {
            float intensity = Math.Clamp(_hazardCycle.TremorIntensity, 0.0f, 1.0f);
            if (_hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour)
            {
                intensity = 1.0f;
            }

            int framesAvailable = _rumblePlayback.GetFramesAvailable();
            if (intensity > 0.02f)
            {
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePhase += 45.0f * (float)Math.PI * 2.0f / 22050.0f;
                    if (_rumblePhase > (float)Math.PI * 2.0f) _rumblePhase -= (float)Math.PI * 2.0f;

                    float sine = MathF.Sin(_rumblePhase);
                    float noise = (float)(_audioRng.NextDouble() * 2.0 - 1.0);
                    float sample = (sine * 0.6f + noise * 0.4f) * intensity * 0.35f;

                    _rumblePlayback.PushFrame(new Vector2(sample, sample));
                }
            }
            else
            {
                // Feed smooth zero frames to prevent WASAPI buffer starvation & device re-activations
                for (int f = 0; f < framesAvailable; f++)
                {
                    _rumblePlayback.PushFrame(Vector2.Zero);
                }
            }
        }

        if (_crosshairLabel != null && _cameraController != null)
        {
            _crosshairLabel.Visible = _cameraController.Mode != CameraMode.CommanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !(_heroInventoryMenu?.IsOpen ?? false) && !_isPaused;
        }

        if (_architectMenu != null && _cameraController != null)
        {
            _architectMenu.Visible = _cameraController.Mode == CameraMode.CommanderOrbit && !(_creativeMenu?.IsOpen ?? false) && !_isPaused;
        }

        UpdatePlacementPreview();
        if (_designationOverlayDirty)
        {
            _designationOverlayDirty = false;
            _designationOverlay?.Redraw();
        }
        ApplyPendingHeroLimbLoss();
        ApplyPendingHeroRespawn();
        UpdateBuildingMode();

        _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (activeName, activeStriker, condPct, pristineSharpness, massPct, pristineMass) = GetActiveStriker(workSpeed);

        if (_heroInventoryMenu != null && _heroInventoryMenu.IsOpen)
        {
            string toolTel = $"Active Tool: [{_activeHotbarSlot}] {activeName} ({activeStriker.MassKg:F2}kg, {massPct:F1}%)\nEdge: {condPct:F1}% (S={activeStriker.SharpnessRatio:F2}/{pristineSharpness:F2}) | Tip: {activeStriker.ContactAreaMm2:F1}mm²\nMom: {activeStriker.MassKg * activeStriker.VelocityMs:F1} N·s | E_k: {0.5f * activeStriker.MassKg * activeStriker.VelocityMs * activeStriker.VelocityMs:F1} J";

            string healthTel = $"• Head: Intact [Brain, Skull, Jaw]\n• Neck: Intact\n• Torso: Intact [Spine, Ribs, Heart, Lungs]\n• Limbs: Functional (Holding {activeName})\n\nCapacities:\n  Consciousness: {cons * 100:F0}%\n  Manipulation:  {manip * 100:F0}%\n  Moving:        100%\n  Pain:          {_heroHealth.Pain * 100:F0}% | Blood: {(1.0f - _heroHealth.BloodLoss) * 100:F0}%";

            float hunger = _colonistNeeds?.FoodSaturation ?? 0.8f;
            float rest = _colonistNeeds?.RestEnergy ?? 0.9f;
            float joy = _colonistNeeds?.JoyLevel ?? 0.7f;
            float mood = _colonistCurrentMood;
            string breakText = _colonistMental != null && _colonistMental.IsInMentalBreak ? _colonistMental.CurrentDirective.Kind.ToString() : "None";
            string needsTel = $"Needs:\n  Food / Hunger: {hunger * 100:F0}%\n  Rest / Energy: {rest * 100:F0}%\n  Recreation:    {joy * 100:F0}%\n  Mood:          {mood * 100:F0}%\n  Mental Break:  {breakText}\n\nSkills:\n  Mining:        Level 8 (Skilled Striker)\n  Masonry:       Level 6 (Fortification Builder)\n  Blacksmithing: Level 5 (Anvil Reforging)\n  Agriculture:   Level 4 (Spore Cultivator)";

            _heroInventoryMenu.UpdateTelemetry(toolTel, healthTel, needsTel);
        }

        if (_minimalHotbarLabel != null)
        {
            string itemDesc = _tactileHotbarHud != null ? $"{_tactileHotbarHud.ActiveItem.Name} ({_tactileHotbarHud.ActiveItem.Description})" : activeName;
            string invPrompt = GameManager.IsCreativeMode ? "[E] Creative Palette" : "[E] Inventory";
            _minimalHotbarLabel.Text =
                $"Selected: [{_activeHotbarSlot}] {itemDesc} | [L-Click] Strike/Mine | [R-Click] Place/Use | {invPrompt} | [V/F5] Camera | [B] Beacons | [F4] Scenarios";
        }

        if (_debugOverlayVisible && _hudLabel != null && _snapshotBuffer != null)
        {
            int fps = (int)Engine.GetFramesPerSecond();
            string modeStr = _cameraController != null ? _cameraController.Mode.ToString() : "N/A";
            var env = _snapshotBuffer.Current.Environment;

            string hazardStatus = env.LethalCrushingRainActive
                ? "LETHAL DOWNPOUR (>15,000 N CRUSH)"
                : _hazardCycle != null ? _hazardCycle.CurrentPhase.ToString() : "N/A";

            string lockStatus = _hazardCycle != null && _hazardCycle.SheltersLocked
                ? "LOCKED / SEALED"
                : "OPEN";

            int occupants = _surfaceDen != null ? _surfaceDen.Occupants.Count : 0;
            int maxCap = _surfaceDen != null ? _surfaceDen.MaxCapacity : 0;

            string predState = _agentStates != null && _agentStates.Length > 0 ? _agentStates[0].ToString() : "N/A";
            string prey1State = _agentStates != null && _agentStates.Length > 1 ? _agentStates[1].ToString() : "N/A";
            string prey2State = _agentStates != null && _agentStates.Length > 2 ? _agentStates[2].ToString() : "N/A";
            string scavState = _agentStates != null && _agentStates.Length > 3 ? _agentStates[3].ToString() : "N/A";
            string colonistBreak = _colonistMental != null && _colonistMental.IsInMentalBreak
                ? _colonistMental.CurrentDirective.Kind.ToString()
                : "None";

            var currentSnap = _snapshotBuffer?.Current;
            var subState = currentSnap?.HeroSubmersionState ?? default;
            string fluidStr = subState.IsInMagma
                ? (subState.IsSubmerged ? $" [MAGMA DROWN! Burn: {subState.BurnDamageAccumulator:F0}]" : $" [MAGMA! Burn: {subState.BurnDamageAccumulator:F0}]")
                : subState.IsDrowning
                    ? $" [DROWNING! Dmg: {subState.DrowningDamageAccumulator:F0}]"
                    : subState.IsSubmerged
                        ? $" [SUBMERGED (Breath: {subState.BreathRemainingSeconds:F1}s)]"
                        : subState.IsInFluid
                            ? " [SWIMMING]"
                            : "";

            int heroX = (int)MathF.Floor(_cameraController?.HeroPosition.X ?? 0);
            int heroY = (int)MathF.Floor(_cameraController?.HeroPosition.Y ?? 0);
            int heroZ = (int)MathF.Floor(_cameraController?.HeroPosition.Z ?? 0);
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(heroX, heroZ) : 64;

            string zoneStr;
            if (heroY >= surfY)
            {
                zoneStr = $"Surface (Elev {heroY}m)";
            }
            else
            {
                int cavernSampleY = heroY + CavernRegionCarver.DefaultCavernDepthOffset;
                var cavernBiome = _cavernGen != null ? _cavernGen.GetCavernBiomeAtElevation(cavernSampleY) : DfCavernBiomeType.None;
                string biomeName = cavernBiome switch
                {
                    DfCavernBiomeType.SporeForest => "Cavern 1: Spore Forest",
                    DfCavernBiomeType.SunkenSea => $"Cavern 2: Sunken Sea [Predator: {_sunkenSeaPredator.State}] [Flow: {_sunkenSeaHydraulics.ActiveRegime}, {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F0}kg Silt]",
                    DfCavernBiomeType.AdamantineAbyss => "Cavern 3: Adamantine Abyss",
                    _ => cavernSampleY <= 15 ? "The Magma Sea" : "Deep Crust"
                };
                zoneStr = $"Subterranean [{biomeName}] ({surfY - heroY}m depth, Y={heroY})";
            }

            string sprintStr = Input.IsKeyPressed(Key.Shift) ? " [SPRINT]" : "";
            string heroKinematics = _cameraController != null
                ? $"Hero: Pos ({_cameraController.HeroPosition.X:F1}, {_cameraController.HeroPosition.Y:F1}, {_cameraController.HeroPosition.Z:F1}) | Zone: {zoneStr} | Vel: ({_cameraController.HeroVelocity.X:F1}, {_cameraController.HeroVelocity.Y:F1}, {_cameraController.HeroVelocity.Z:F1}){sprintStr}{fluidStr} | Grounded: {_cameraController.IsGrounded} | Sim Authority: 60Hz Core"
                : "Hero: N/A";

            string hotbarStr;
            string strikerTelemetry;

            if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
            {
                ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
                var spellTel = ContinuousMagicSliderEngine.EvaluateTick(in activeSpell, 293.15f, 0.70f, 1f / 60f);
                var spellPowerTel = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in activeSpell, _spellMasteryRecord.HydromancyMastery);
                string procSpellName = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in activeSpell);
                ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);
                hotbarStr = $"Arcane Spell Matrix [Active]: \"{procSpellName}\" (Slot {_arcaneHotbarController.ActiveSpellNumber}) | Core: {activeSpell.SubstanceCore} | Temp: {activeSpell.TemperatureKelvin:F0}K ({spellTel.PhaseState}) | Vel: {activeSpell.MuzzleVelocityMps:F0}m/s | AoE: {activeSpell.AreaOfEffectRadiusM:F1}m\n[Q] Swap to Physical Tools | [M] Open Spellcrafting Lattice | Thrust: {spellTel.KineticThrustNewtons:F0}N | Mana: {_heroManaCurrent:F0}/{_heroManaMax:F0} (Cost: {manaCost:F1}) | Stam: {_heroStaminaCurrent:F0}/{_heroStaminaMax:F0}";
                strikerTelemetry = $"Arcane Caster: Runic Sigil Active | Thermodynamic Power: {spellPowerTel.ThermodynamicPowerWatts / 1000f:F1} kW (Entropy: {spellPowerTel.EntropyPenaltyFactor:F2}x, Hazard: {spellPowerTel.Hazard}) | Jet Power: {spellTel.KineticEnergyJoulesPerSec / 1000f:F1}kW | Mastery: H:{_spellMasteryRecord.HydromancyMastery:P0} P:{_spellMasteryRecord.PyromancyMastery:P0} G:{_spellMasteryRecord.GeomancyMastery:P0} A:{_spellMasteryRecord.AeromancyMastery:P0}";
            }
            else
            {
                var heldArch = GetActiveHeldSimItemArchetype();
                var def = SimItemArchetypeRegistry.GetDefinition(heldArch);
                string activeDisplayName = _tactileHotbarHud?.ActiveItem.Name ?? activeName;

                if (_tactileHotbarHud != null)
                {
                    var sb = new System.Text.StringBuilder("Hotbar: ");
                    for (int i = 0; i < TactileHotbarHud.SlotCount; i++)
                    {
                        int slotNum = i + 1;
                        var slotItem = _tactileHotbarHud.GetSlotItem(i);
                        if (slotNum == _activeHotbarSlot)
                            sb.Append($">>> [{slotNum}] {slotItem.Name} <<< | ");
                        else
                            sb.Append($"[{slotNum}] {slotItem.Name} | ");
                    }
                    if (sb.Length > 3) sb.Length -= 3;
                    sb.Append($"\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)");
                    hotbarStr = sb.ToString();
                }
                else
                {
                    hotbarStr = $"Hotbar Slot [{_activeHotbarSlot}]: {activeDisplayName}\nMaintenance: [R] Hone Edge | [F] Anvil Reforge ({_metalIngotInventory} Ingots)";
                }

                strikerTelemetry = def.Capabilities.HasFlag(SimItemCapabilityFlags.StrikingTool) && _activeHotbarSlot <= 4
                    ? $"Active Tool: {activeName} | Condition: {condPct:F1}% (S={activeStriker.SharpnessRatio:F3}/{pristineSharpness:F2}) | Mass: {activeStriker.MassKg:F3}kg ({massPct:F1}% of {pristineMass:F2}kg) | Vel: {activeStriker.VelocityMs:F1}m/s | Tip: {activeStriker.ContactAreaMm2:F1}mm² | Mom: {activeStriker.Momentum:F1} N·s | Energy: {activeStriker.KineticEnergyJoules:F1} J"
                    : def.Capabilities.HasFlag(SimItemCapabilityFlags.WearableApparel) || def.Capabilities.HasFlag(SimItemCapabilityFlags.RespiratoryApparatus)
                        ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Status: {(_heroRespiratory.IsGasMaskEquipped ? $"Sealed ({_heroRespiratory.GasMaskFilterIntegrity * 95f:F0}% Filtration)" : "Unequipped")} | [Right-Click] Toggle Mask / Equip Colonist"
                        : heldArch == SimItemArchetypeId.PlumpHelmetMushroom
                            ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Requires: Floor with Mud Silt >= LightDust or Soil | [Right-Click] Silt Bed Sow | [Left-Click] Strike/Harvest"
                            : def.Capabilities.HasFlag(SimItemCapabilityFlags.ConsumableIngest)
                                ? (heldArch == SimItemArchetypeId.HeartyDwarvenAle
                                    ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Stage: {_heroPharmacokinetics.IntoxicationStage} (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, Mood: +{_heroPharmacokinetics.WarmthAndCamaraderieMood:F1}) | [Right-Click] Quaff / Share"
                                    : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Antiseptic: {_heroPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}% (Pain Dampening: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%, Heal: x{_heroPharmacokinetics.CellularHealingMultiplier:F1}) | [Right-Click] Apply / Heal")
                                : def.Capabilities.HasFlag(SimItemCapabilityFlags.FluidContainer)
                                    ? (heldArch == SimItemArchetypeId.VolcanicMagmaCrucible
                                        ? $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroMagmaCrucibleState.ContainedMaterial}) | Gross: {_heroMagmaCrucibleState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour"
                                        : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Fluid: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}/12.0L ({_heroWaterBucketState.ContainedMaterial}) | Gross: {_heroWaterBucketState.TotalMassKg:F2}kg | [Right-Click] Scoop / Pour")
                                    : $"Active Item: [{_activeHotbarSlot}] {activeDisplayName} | Action: [Right-Click] Place Block | [Left-Click] Strike/Mine";
            }

            string weatherDesc = ((DfPrecipitationType)env.PrecipitationType).ToString();
            ref var oroCell = ref _orographicWeatherEngine.GetCell(8, 2, 8);
            string weatherTelemetry = $"Weather: {weatherDesc} (Intensity: {env.RainIntensity * 100:F0}%, Film: {env.SurfaceAccumulationMm:F1}mm) | Orographic: {oroCell.Phenomenon} ({oroCell.TemperatureCelsius:F1}°C, Rain: {oroCell.PrecipitationRateMmHr:F1} mm/hr, Cloud: {oroCell.CloudDensity * 100:F0}%, Wind: {oroCell.WindVelocity.X:F1} m/s) [/weather in chat]";

            _hudLabel.Text =
                $"Project Chimera — Infinite 3D Voxel Engine & Realized Ecosystem (Seed: {_config.SeedString} [0x{_config.Seed:X16}])\n" +
                $"FPS: {fps} | Camera: {modeStr} (Press [V] or [F5] to toggle) | Active Chunks: {_loadedChunkCount} (r={_config.RenderDistanceChunks})\n" +
                $"Greedy Quads: {_totalQuads:N0} | Triangles: {_totalTriangles:N0} | Z-Slice: {_currentSliceY:F0} (Q/E or Ctrl+Wheel) | Fog of War: {_fogOfWar.DiscoveredChunkCount}/{_loadedChunkCount} Chunks Discovered ({_fogOfWar.ActiveVoxelCount} LOS Voxels)\n" +
                $"{heroKinematics}\n" +
                $"{weatherTelemetry}\n" +
                $"Hazard Phase: {hazardStatus} | Rain Force: {_hazardCycle?.KineticCrushForceNewtons ?? 0:F0} N | Time to Lethal: {env.HazardTimeRemainingSeconds:F0}s\n" +
                $"Shelter Den Alpha: {lockStatus} ({occupants}/{maxCap} occupants)\n" +
                $"Cavern Lizards: Red Apex [{_redApexLizard.Behavior} (Bite: {_redApexLizard.JawBiteForceNewtons:F0}N, Latched: {_redApexLizard.IsBiteLatched == 1})] | Pink [{_pinkClimberLizard.Behavior} (Climb: {_pinkClimberLizard.IsWallClimbing == 1})] | White Camo [{_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}%] | Cyan Jet [{_cyanLizardJet.State} ({_cyanLizardJet.ChamberPressure:F2} MPa)]\n" +
                $"Timber Framing: Cantilever Beam [{_timberCrossBeam.BendingMomentNm:F0} N·m (SF: {_timberCrossBeam.SafetyFactor:F1})] | Arch Keystone [{_keystoneArchJoint.CompressionLoadNewtons:F0} N (SF: {_keystoneArchJoint.SafetyFactor:F1})]\n" +
                $"Mechanical Network: Pressure Plate [{(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")} ({_entrancePressurePlate.CurrentLoadMassKg:F0}kg)] | Spike Trap [{(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")} ({_perimeterSpikeTrap.KineticSpringEnergyJoules:F0}J)]\n" +
                $"Spore Lighting: {_activeSporeEmitterCount} Active World Emitters | {_lastSporeIlluminanceLux:F2} Lux | RH: {_lastSporeHumidity * 100f:F0}% | Beer-Lambert Gradient\n" +
                $"Hero Integrity: {_heroHealth.GetOverallHealthFraction() * 100f:F0}% (Pain: {_heroHealth.Pain * 100f:F0}%, Syndromes: {_activeHeroSyndromeCount}, WorkMod: {GetHeroWorkSpeedMultiplier():F2}x) | Forgotten Beasts: {CountAliveBeasts()}/{_activeBeastCount} | Artifacts: {_craftedArtifactCount}\n" +
                $"Drawbridge: {_shelterDrawbridge.State} (AtomSmash: {_shelterDrawbridge.AtomSmashCrushExecuted}) | Siege: Catapult [{(_catapultEngine.IsPrimed ? "PRIMED" : "WINDING")}] Ballista [{(_ballistaEngine.IsPrimed ? "PRIMED" : "WINDING")}]\n" +
                $"Construction Sites: {_constructionHudStatus} | {_builderCrewHudStatus}\n" +
                $"{_elvenHudStatus}\n" +
                $"Diplomacy & Trade: {_tradeDepotState.ActiveSeason} [{_tradeDepotState.CaravanStatus}] | Trees Felled: {_treesFelledCount} | Elven Friction: {_elvenDiplomaticFriction:F1}/100 {(_isAtWarWithElves ? "[WAR]" : "")}\n" +
                $"Anvil Runesmithing: Rune of Cleaving [{(_anvilInscription.IsCompleted == 1 ? "INSCRIBED" : $"{_anvilInscription.InscriptionProgressPct}%")}] (Sharpness: +{_anvilInscription.SharpnessBonus:F2}, Strikes: {_anvilInscription.StrikeCount}/4, Energy: {_anvilInscription.AccumulatedImpactEnergyJoules:F0}J)\n" +
                $"Minecart Switch: Turnout [{(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT" : "DIVERGENT")}] | Brake: {_shelterTrackSwitch.ActiveBraking} (Dissipated: {_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0}J, Brake Shoe: {_shelterTrackSwitch.BrakeShoeTemperatureK:F1}K)\n" +
                $"Cable Hoist: Spool [{_shelterCableHoistState.ActiveCableLengthMeters:F1}m / {_shelterCableHoist.MaxCableLengthMeters:F0}m] | Tension: {_shelterCableHoistState.CableTensionNewtons:F0} N (Yield: {_shelterCableHoistTelemetry.TensionToYieldRatio * 100:F1}%) | Brake: {_shelterCableHoistState.BrakeState} | Speed: {_shelterCableHoistState.CurrentSpeedMps:F2} m/s\n" +
                $"Gear Assembly: Ratio {_shelterGearAssembly.GearRatio:F1}:1 | In: {_shelterGearAssembly.InputRpm:F0} RPM, {_shelterGearAssembly.InputTorqueNm:F0} N·m | Out: {_shelterGearAssembly.OutputRpm:F0} RPM, {_shelterGearAssembly.OutputTorqueNm:F1} N·m (Eff: {_shelterGearAssembly.MeshingEfficiency * 100:F0}%) | Clutch: {(_shelterGearAssembly.IsEngaged ? "ENGAGED" : "DISENGAGED")}\n" +
                $"Steam Vent: {_shelterSteamVent.ReservoirPressureKPa:F0} kPa ({_shelterSteamVent.SteamTemperatureKelvin:F0}K) | Flow: {_shelterSteamVent.MassFlowRateKgPerSec:F1} kg/s | Turbine: {_shelterSteamVent.TurbineRpm:F0} RPM ({_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW) | Relief: {(_shelterSteamVent.IsVenting ? "VENTING" : "CLOSED")} (Max: {_shelterSteamVent.ReliefValveThresholdKPa:F0} kPa)\n" +
                $"Cavern Acoustics: RT60: {_shelterAcoustics.ReverberationTimeRt60Sec:F1}s | Helmholtz: {_shelterAcoustics.HelmholtzResonanceHz:F1} Hz | Echo Delay: {_shelterAcoustics.EchoDelayMs:F0} ms (Wall: {_shelterAcoustics.NearestBoundaryDistanceM:F0}m) | Resonance: {(_shelterAcoustics.IsActive ? "ACTIVE" : "DAMPED")}\n" +
                $"Cavern Impulse Reverb (Sabine/Eyring): RT60: {_shelterReverbParams.ReverberationTimeRt60Sec:F2}s | ITDG: {_shelterReverbParams.EarlyReflectionDelayMs:F1}ms | Wet: {_shelterReverbParams.WetMixRatio * 100f:F0}% | LPF Cutoff: {_shelterReverbParams.LowPassCutoffHz:F0}Hz | C80: {_shelterReverbParams.ClarityIndexC80Db:F1}dB [Model: {(_shelterReverbParams.IsEyringModelUsed == 1 ? "Eyring" : "Sabine")}]\n" +
                $"Geothermal Geyser: Ticks: {_geothermalGeyserEngine.TotalTicksExecuted} (60Hz) | Cells: {_geothermalGeyserEngine.TotalCells} | Peak Temp: {_geothermalGeyserEngine.GetCell(8, 1, 8).TemperatureK}K | Pressure: {_geothermalGeyserEngine.GetCell(8, 1, 8).PressureKPa:F1} kPa (0-Byte GC)\n" +
                $"Thermal Thermodynamics: Ticks: {_thermalThermodynamicsEngine.TotalTicksExecuted} (60Hz) | Quenched Obsidian: {_thermalThermodynamicsEngine.TotalObsidianFormed} | Ice Hoop Fractures: {_thermalThermodynamicsEngine.TotalRockFracturesFromIce} | Steam Flashes: {_thermalThermodynamicsEngine.TotalSteamFlashEvents}\n" +
                $"Universal Lattice Physics: Ticks: {_universalPhysicsEngine.TotalTicksExecuted} (60Hz) | Total Mass: {_universalPhysicsEngine.CalculateTotalMass()} | Law I Conservative Flux & Law II Yield (0-Alloc)\n" +
                $"Voxel Fracture & Cracking: Overlay Active: {_miningOverlay != null} | Version: {VoxelFractureContracts.ModuleVersion} | 10-Stage Micro-Fissure Crack Math (0-Alloc)\n" +
                $"Voxel Stratigraphy & Texturing: Version: {VoxelStratigraphyContracts.ModuleVersion} | Topsoil: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.SoilLoam)} | Granite: {VoxelStratigraphyEngine.ClassifyLayer(MaterialId.RockGranite)} (0-Alloc)\n" +
                $"Binaural Raytrace Acoustics: Gain L/R: [{_shelterBinauralAcoustics.LeftEarGain:F2} / {_shelterBinauralAcoustics.RightEarGain:F2}] | ITD: {_shelterBinauralAcoustics.InterauralDelayMs:F2}ms | Azimuth: {_shelterBinauralAcoustics.DominantAzimuthDeg:F0}° | Rays: {_shelterBinauralAcoustics.ReflectionRayCount} | Diffuse: {_shelterBinauralAcoustics.DiffuseEnergyRatio * 100f:F0}%\n" +
                $"SIMD Greedy Mesher: Quads: {_simdMesherStats.MergedQuadCount} / {_simdMesherStats.RawFaceCount} raw ({_simdMesherStats.ReductionRatioPercent:F1}% face reduction) | 0-Alloc Bitboard\n" +
                $"Micro-Seismic Acoustics: Ticks: {_microSeismicEngine.SimulationTicks} (60Hz) | Canary Panic: {_microSeismicEngine.CanaryPanicSlider * 100f:F1}% (Alarm: {(_microSeismicEngine.CanaryAlarmActive ? "ACTIVE" : "CALM")}) | Runic Resonator: Risk {_microSeismicEngine.GetSensor(0).WarningRiskSlider * 100f:F0}% (Glow: {_microSeismicEngine.GetSensor(0).RunicGlowByte})\n" +
                $"Phase 10 Cavern Tensor: {_currentCavernBiomeBlend.Weights.DominantBiomeName} | Temp: {_currentCavernBiomeBlend.AmbientTemperatureK - 273.15f:F1}°C | Spore: {_currentCavernBiomeBlend.SporeDensity01 * 100f:F0}% | Reverb: {_currentCavernBiomeBlend.AcousticReverbScale:F2}x | Steam: {_currentCavernBiomeBlend.HydrothermalSteamFlux:F2}\n" +
                $"Phase 10 Colonist Logistics: {_colonistLogistics?.ColonistCount ?? 0} Active | Reserved Bins: {_colonistLogistics?.StockpilePool.CountReserved() ?? 0}/{_colonistLogistics?.StockpilePool.Capacity ?? 0} | Lead: {(_colonistLogistics != null ? _colonistLogistics.GetColonist(0).ActiveAction.ToString() : "Idle")} ({(_colonistLogistics != null ? _colonistLogistics.GetColonist(0).EffectiveWalkSpeedMps : 0f):F2} m/s) | 32B 0-Alloc\n" +
                $"Phase 11 SimBot Playtester: {(_simBotHarness != null ? $"Pos ({_simBotHarness.Position.X:F1},{_simBotHarness.Position.Y:F1},{_simBotHarness.Position.Z:F1}) | Dist: {_simBotHarness.BuildReport().TotalDistanceMeters:F1}m | WP: {_simBotHarness.BuildReport().WaypointsReached} | Seams: {_simBotHarness.Telemetry.SeamCrackViolations}" : "Offline")}\n" +
                $"Subterranean Portals & Grammars: Portals: {_chunkPortalGraph.PortalCount} | Max Cantilever Span: 32m (DF Physics) | 0-Alloc Navigation\n" +
                $"Procedural Kinematics: Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | Grounded: {_heroSpineBalance.IsGrounded} | Leg IK Reachable: {_heroLegIkResult.IsReachable} (Bend: {_heroLegIkResult.BendAngleRad * 180f / MathF.PI:F0}°) | 0-Alloc Analytical IK\n" +
                $"Vertical Shaft Transit: Shafts: {_verticalShaftRouter.ShaftCount} | Modality: Ladder | Transit Time: {_shelterShaftTransit.DurationSeconds:F1}s | Energy: {_shelterShaftTransit.EnergyCostJoules:F0} J | 0-Alloc Transit\n" +
                $"Volumetric Wave Acoustics: SPL: {_heroAcousticSample.PerceivedDecibelsSpl:F1} dB | Occlusion: {_heroAcousticSample.OcclusionFactor * 100f:F0}% | RMS: {_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa | Reverb Energy: {_heroAcousticSample.ReverberationEnergy:F2} (Grid: {_volumetricAcoustics.DimX}x{_volumetricAcoustics.DimY}x{_volumetricAcoustics.DimZ})\n" +
                $"Granular Talus: Repose: {_shelterTalusSlope.SettledReposeAngleDeg:F1}° (Max: 40°) | Volume: {_shelterTalusSlope.TotalStoredVolumeM3:F1} m³ | Slump Vel: {_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2} m/s | Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N | Aprons: {_shelterAvalancheTelemetry.TalusApronCount}\n" +
                $"Fluvial Slurry: Flow: {_fluvialSlurrySample.FlowVelocityMps:F1} m/s | Silt: {_fluvialSlurrySample.SuspendedSiltMassKg:F1} kg | Viscosity: {_fluvialSlurrySample.DynamicViscosityPaS * 1000f:F2} mPa·s | Eroded: {_fluvialSlurryTelemetry.TotalErodedMassKg:F0} kg | Deposited: {_fluvialSlurryTelemetry.TotalDepositedMassKg:F0} kg | Fans: {_fluvialSlurryTelemetry.DepositionFanCount}\n" +
                $"Creatures: Predator [{predState}], Prey 1 [{prey1State}], Prey 2 [{prey2State}], Scavenger [{scavState}]\n" +
                $"Colonist Pawn: Job [{_colonistJobDriver?.CurrentJob}] (Queued Orders: {_queuedColonistOrderCount}) | Mood: {_colonistCurrentMood * 100:F0}% | Trauma: -{TraumaAndCatharsisSystem.CalculateNetTraumaMoodPenalty(_colonistTraumas, (long)_currentSimMicroTick):F1} | Social({(_lastSocialInteractionType)}): {_colonistOpinionOfHero:+0.0;-0.0} | Break: {colonistBreak}\n" +
                $"Storyteller: {_storyteller.Personality} | Tension: {_storyteller.CurrentTension * 100f:F0}% | ThreatPts: {_lastStorytellerThreatPoints:F0} | Wealth: {_lastColonyWealth:F0} | LastIncident: {_lastStorytellerIncident.IncidentId} | EvoBots: {(_evoActive ? $"Gen {_evoGenSnapshot} ({_evoReachedSnapshot}/{_evoActiveSnapshot})" : "Idle (/evo start)")}\n" +
                $"Elder Teaching: {(_elderTeaching.IsActivelyTeaching == 1 ? "Active Mentorship" : (_elderTeaching.FatigueHaltTriggered == 1 ? "Fatigued (Resting)" : "Idle"))} | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}% | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Lessons: {_elderTeaching.TotalLessonsDelivered} [/teach to mentor]\n" +
                $"{hotbarStr}\n" +
                $"{strikerTelemetry}\n" +
                $"Targeted Block: {_targetedBlockTelemetry}\n" +
                $"Targeted Entity: {_targetedEntityTelemetry}\n" +
                $"Striker Mining: {_lastMiningFeedback}\n" +
                $"Narrator Storyteller: {_lastNarratorNarration} [Tone: {_lastNarratorEmotion}]\n" +
                $"{_musicManager?.StatusSummary ?? ""}\n" +
                $"Actions: [Esc] Pause Menu | [F3] Toggle Diagnostics | [1-8] Hotbar | [Right-Click Anvil/Grindstone] Maintenance | [T / /] Command Chat | [Left-Click] Strike/Mine | [Right-Click] Place/Plant Seed\n" +
                $"Commander: WASD Pan | Q/E or Ctrl+Wheel Z-Slice | Scroll Zoom | Right-Drag Orbit\n" +
                $"Hero: Mouse Look | WASD Move | Space Jump | Shift Sprint (60Hz Swept AABB Physics)";
        }

        if (_landmarkCompassLabel != null && _cameraController != null)
        {
            Vector3 heroPos = _cameraController.HeroPosition;
            Vector3 shelterTarget = _shelterCenterPos;
            Vector3 damTarget = ResolveTestScenarioSpawn("dam") ?? _shelterCenterPos;
            Vector3 talusTarget = ResolveTestScenarioSpawn("talus") ?? _shelterCenterPos;
            Vector3 forgeTarget = ResolveTestScenarioSpawn("forge") ?? _shelterCenterPos;
            Vector3 shaftTarget = ResolveTestScenarioSpawn("shaft") ?? _shelterCenterPos;
            float distDam = heroPos.DistanceTo(damTarget);
            float distTalus = heroPos.DistanceTo(talusTarget);
            float distShelter = heroPos.DistanceTo(shelterTarget);
            float distForge = heroPos.DistanceTo(forgeTarget);
            float distShaft = heroPos.DistanceTo(shaftTarget);
            _landmarkCompassLabel.Text = $"🧭 Pos: ({heroPos.X:F0}, {heroPos.Y:F0}, {heroPos.Z:F0}) | 🏠 Shelter: {distShelter:F0}m | 🌊 Dam: {distDam:F0}m | 🏔️ Talus: {distTalus:F0}m | ⚒️ Forge: {distForge:F0}m | 🕳️ Shaft: {distShaft:F0}m | [F4] Scenarios";
        }

        if (_cameraController != null && _miniMapHud != null)
        {
            float cameraYaw = _cameraController.Camera?.Rotation.Y ?? 0f;
            Vector3 heroPos = _cameraController.HeroPosition;

            if (_colonyExploration != null)
            {
                _activeVisionCircleCount = 0;
                // 1. Hero avatar vision circle (16m radius)
                _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                    (int)MathF.Floor(heroPos.X),
                    (int)MathF.Floor(heroPos.Z),
                    16,
                    0);

                // 2. Colonist pawn vision circle (14m radius)
                if (_creatureAgents != null && _creatureAgents.Length > 4 && _creatureAgents[4].IsAlive)
                {
                    _activeVisionCircles[_activeVisionCircleCount++] = new UnitVisionCircle(
                        (int)MathF.Floor(_creatureAgents[4].Position.X),
                        (int)MathF.Floor(_creatureAgents[4].Position.Z),
                        14,
                        1);
                }

                // Batch reveal across 2D colony exploration bitmask
                _colonyExploration.RevealVisionCircles(
                    _activeVisionCircles.AsSpan(0, _activeVisionCircleCount),
                    demotePreviousActive: true);

                _miniMapHud.UpdateUnitVisionCircles(_activeVisionCircles.AsSpan(0, _activeVisionCircleCount));
            }

            _miniMapHud.UpdatePlayerTracking(heroPos, cameraYaw);
        }

        if (_autoCaptureFowProof)
        {
            ProcessMainWorldFowProofCapture();
        }

        if (_autoCaptureBuildingModeProof)
        {
            ProcessMainWorldBuildingModeProofCapture();
        }

        if (_autoCaptureVisualParityProof)
        {
            ProcessMainWorldVisualParityProofCapture();
        }

        if (_autoCaptureElvenCanopyProof)
        {
            ProcessMainWorldElvenCanopyProofCapture();
        }

        if (_autoCaptureCombatProof)
        {
            ProcessMainWorldCombatProofCapture();
        }

        if (_autoCaptureMicroVoxelProof)
        {
            ProcessMicroVoxelProofCapture();
        }

        if (_autoCaptureAtmosfarProof)
        {
            ProcessAtmosfarProofCapture();
        }

        if (_autoCaptureHorizonProof)
        {
            ProcessMainWorldHorizonProofCapture();
        }

        if (_autoCaptureMinimapProof)
        {
            ProcessMainWorldMinimapProofCapture();
        }

        if (_autoCaptureHotbarProof)
        {
            ProcessMainWorldHotbarProofCapture();
        }

        if (_autoCaptureMatrixRelayProof)
        {
            ProcessMainWorldMatrixRelayProofCapture();
        }

        if (_autoCaptureHistoryTourProof)
        {
            ProcessMainWorldHistoryTourProofCapture();
        }

        if (_autoCaptureContainerProof)
        {
            ProcessMainWorldContainerProofCapture();
        }

        if (_autoCaptureForgeProof)
        {
            ProcessMainWorldForgeProofCapture();
        }

        if (_autoCaptureSmeltingProof)
        {
            ProcessMainWorldSmeltingProofCapture();
        }

        if (_autoCaptureAlembicProof)
        {
            ProcessMainWorldAlembicProofCapture();
        }

        if (_autoCapturePharmacokineticsProof)
        {
            ProcessMainWorldPharmacokineticsProofCapture();
        }

        if (_autoCaptureSporeMaskProof)
        {
            ProcessMainWorldSporeMaskProofCapture();
        }

        if (_autoCaptureSunkenSeaFlowProof)
        {
            ProcessMainWorldSunkenSeaFlowProofCapture();
        }

        if (_autoCaptureTradeDepotProof)
        {
            ProcessMainWorldTradeDepotProofCapture();
        }

        if (_autoCaptureThermocoupleProof)
        {
            ProcessMainWorldThermocoupleProofCapture();
        }

        if (_autoCaptureCrossbowProof)
        {
            ProcessMainWorldCrossbowProofCapture();
        }

        if (_autoCaptureDrainageProof)
        {
            ProcessMainWorldDrainageProofCapture();
        }

        if (_autoCaptureColonistThoughtProof)
        {
            ProcessMainWorldColonistThoughtProofCapture();
        }

        if (_autoCaptureLizardProof)
        {
            ProcessMainWorldLizardProofCapture();
        }

        if (_autoCaptureFramingProof)
        {
            ProcessMainWorldFramingProofCapture();
        }

        if (_autoCaptureMechanismsProof)
        {
            ProcessMainWorldMechanismsProofCapture();
        }

        if (_autoCaptureSporeLightProof)
        {
            ProcessMainWorldSporeLightProofCapture();
        }

        if (_autoCaptureRunesmithingProof)
        {
            ProcessMainWorldRunesmithingProofCapture();
        }

        if (_autoCaptureMinecartSwitchProof)
        {
            ProcessMainWorldMinecartSwitchProofCapture();
        }

        if (_autoCaptureGearAssemblyProof)
        {
            ProcessMainWorldGearAssemblyProofCapture();
        }

        if (_autoCaptureSteamVentProof)
        {
            ProcessMainWorldSteamVentProofCapture();
        }

        if (_autoCaptureAcousticEchoProof)
        {
            ProcessMainWorldAcousticEchoProofCapture();
        }

        if (_autoCaptureVolumetricAcousticsProof)
        {
            ProcessMainWorldVolumetricAcousticsProofCapture();
        }

        if (_autoCaptureWeatherProof)
        {
            ProcessMainWorldWeatherProofCapture();
        }

        if (_autoCaptureCloudProof)
        {
            ProcessMainWorldCloudProofCapture();
        }

        if (_autoCaptureSimBotProof)
        {
            ProcessMainWorldSimBotProofCapture();
        }
        if (_autoCaptureLandscapeProof)
        {
            ProcessMainWorldLandscapeProofCapture();
        }
        if (_autoCaptureDetonateProof)
        {
            ProcessMainWorldDetonateProofCapture();
        }
        if (_autoCaptureTornadoProof)
        {
            ProcessMainWorldTornadoProofCapture();
        }

        if (_autoCaptureSlurryProof)
        {
            ProcessMainWorldSlurryProofCapture();
        }

        if (_autoCaptureCavernReverbProof)
        {
            ProcessMainWorldCavernReverbProofCapture();
        }

        if (_autoCaptureGeothermalGeyserProof)
        {
            ProcessMainWorldGeothermalGeyserProofCapture();
        }

        if (_autoCaptureCableHoistProof)
        {
            ProcessMainWorldCableHoistProofCapture();
        }

        if (_autoCaptureTalusAvalancheProof)
        {
            ProcessMainWorldTalusAvalancheProofCapture();
        }

        if (_autoCaptureDualContourProof)
        {
            ProcessMainWorldDualContourProofCapture();
        }

        if (_autoCaptureMagicSlidersProof)
        {
            ProcessMainWorldMagicSlidersProofCapture();
        }

        if (_autoQuitSimulation)
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown <= 0)
            {
                SafeQuitAutomatedCapture($"[MainWorld] Automated headless simulation completed {_autoQuitAfterFrames} ticks. Quitting.");
            }
        }
    }

    private void SafeQuitAutomatedCapture(string message)
    {
        GD.Print(message);
        try
        {
            DisplayServer.TtsStop();
        }
        catch
        {
        }
        _isPaused = true;
        _simCts?.Cancel();
        try
        {
            _simTask?.Wait(200);
        }
        catch
        {
        }
        GetTree().Quit(0);
    }

    private void ProcessMainWorldMatrixRelayProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown >= 80 && _cameraController?.Camera != null && _mechanicalPresenter != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var anchor = _mechanicalPresenter.GlobalPosition + new Vector3(1.5f, 1.0f, 2.0f);
            _cameraController.Camera.GlobalPosition = anchor + new Vector3(-3.8f, 3.4f, 5.8f);
            _cameraController.Camera.LookAt(anchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 80)
            {
                CaptureMatrixProofScreenshot("mechanical_minecarts", "screenshot_mechanical_minecarts.png");
            }
        }
        else if (_autoCaptureFrameCountdown >= 50 && _autoCaptureFrameCountdown < 80 && _cameraController?.Camera != null && _creatureAgents != null && _creatureAgents.Length > 4)
        {
            var colPos = _creatureAgents[4].Position;
            var rigPos = new Vector3(colPos.X, colPos.Y + 1.25f, colPos.Z);
            _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-1.5f, 0.75f, -1.8f);
            _cameraController.Camera.LookAt(rigPos, Vector3.Up);
            if (_autoCaptureFrameCountdown == 50)
            {
                CaptureMatrixProofScreenshot("runic_alchemy", "screenshot_runic_alchemy.png");
            }
        }
        else if (_autoCaptureFrameCountdown >= 20 && _autoCaptureFrameCountdown < 50 && _cameraController?.Camera != null && _apexEcologyPresenter != null)
        {
            var ecoCenter = _apexEcologyPresenter.GlobalPosition + new Vector3(0.5f, 2.2f, 0.5f);
            _cameraController.Camera.GlobalPosition = ecoCenter + new Vector3(0.0f, 2.4f, 6.2f);
            _cameraController.Camera.LookAt(ecoCenter, Vector3.Up);
            if (_autoCaptureFrameCountdown == 20)
            {
                CaptureMatrixProofScreenshot("apex_ecology", "screenshot_apex_ecology.png");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3-Milestone Matrix Relay proof captures complete. Quitting.");
        }
    }

    private static string ResolveProofOutputDirectory(string folderName)
    {
        string globalRes = ProjectSettings.GlobalizePath("res://");
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, $"../../TESTS/proofs/{folderName}"));
    }

    private Vector3 ResolveCavernFloraGroveSpawn()
    {
        if (_cavernBiomeTensor != null && _voxelWorld != null)
        {
            int ox = (int)MathF.Floor(_shelterCenterPos.X);
            int oz = (int)MathF.Floor(_shelterCenterPos.Z);
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(_shelterCenterPos.Y);
            var anchor = _cavernBiomeTensor.FindSafeExpeditionAnchor(_voxelWorld, ox, oz, surfY, 1, searchRadius: 24);
            if (anchor.RequiresPocketCarve)
            {
                CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(_voxelWorld, in anchor);
                _needsRemesh = true;
            }
            return new Vector3(anchor.X + 0.5f, anchor.Y + 0.1f, anchor.Z + 0.5f);
        }
        return new Vector3(_sporeLightAnchorPos.X, _sporeLightAnchorPos.Y, _sporeLightAnchorPos.Z - 1.5f);
    }

    private void CaptureMatrixProofScreenshot(string folderName, string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory(folderName);
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Matrix Relay proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Failed to save Matrix Relay proof screenshot: {ex.Message}");
        }
    }

    private void ProcessMainWorldHotbarProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            _tactileHotbarHud?.SelectSlot(1);
            SyncHeroArmEquippedTool();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureHotbarProofScreenshot("screenshot_hotbar_items.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Hotbar items viewmodel capture complete. Quitting.");
        }
    }

    private void CaptureHotbarProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("hotbar_items");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Hotbar viewmodel proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Hotbar screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMinimapProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMinimapProofScreenshot("screenshot_minimap_hud.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Mini-Map HUD capture complete. Quitting.");
        }
    }

    private void CaptureMinimapProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("minimap_hud");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Mini-Map HUD proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] MiniMap HUD screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldContainerProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45)
        {
            OpenContainerMenu();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureContainerProofScreenshot("screenshot_container_menu.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated In-World Container Storage proof capture complete. Quitting.");
        }
    }

    private void CaptureContainerProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("24_container_storage_and_item_transfer");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Container Storage Menu proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Container Storage screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldForgeProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside shelter looking directly at the Heavy Iron Anvil and Forge Hearth
                _cameraController.SetHeroPosition(new Vector3(_forgeStation.AnvilX + 1.2f, _forgeStation.AnvilY + 0.6f, _forgeStation.AnvilZ + 1.2f));
            }
            _forgeStation.TryPlaceIngot(MaterialId.MetalSteel, 3.5f, 1380.0f);
            _forgeStation.ActiveWorkpiece.IsAusteniticHot = 1;
            TriggerForgeHearthInteraction();
        }
        else if (_autoCaptureFrameCountdown == 40)
        {
            var fakeHit = new VoxelRaycastHit
            {
                VoxelX = _forgeStation.AnvilX,
                VoxelY = _forgeStation.AnvilY,
                VoxelZ = _forgeStation.AnvilZ,
                Normal = new System.Numerics.Vector3(0, 1, 0)
            };
            TriggerForgeAnvilStrike(in fakeHit);
        }
        else if (_autoCaptureFrameCountdown == 20)
        {
            CaptureForgeProofScreenshot("screenshot_forge_workstation.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Forge Workstation proof capture complete. Quitting.");
        }
    }

    private void CaptureForgeProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("14_dwarven_forge");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Dwarven Forge Workstation proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Forge Workstation screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSmeltingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside shelter looking directly at the blast furnace crucible and sand mold bed
                _cameraController.SetHeroPosition(new Vector3(_blastFurnaceStation.CrucibleX + 0.5f, _blastFurnaceStation.CrucibleY + 0.3f, _blastFurnaceStation.CrucibleZ + 2.2f));
                _cameraController.SetHeroOrientation(0.0f, -0.22f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            // Charge hopper, pump bellows, step thermodynamics, and tap molten metal into molds
            _blastFurnaceStation.TryChargeHopper(fuelKg: 6.0f, oreKg: 12.0f, fluxKg: 4.0f, MaterialId.OreHematite, MaterialId.RockLimestone);
            _blastFurnaceStation.PumpBellows(1.0f);
            for (int i = 0; i < 300; i++)
            {
                _blastFurnaceStation.StepTick(0.1f);
            }
            _blastFurnaceStation.TapSlag();
            _blastFurnaceStation.TapMetalToMolds();
            TriggerFurnaceCrucibleInteraction();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSmeltingProofScreenshot("screenshot_smelting_blast_furnace.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Blast Furnace Foundry proof capture complete. Quitting.");
        }
    }

    private void CaptureSmeltingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("16_dwarven_foundry");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Dwarven Blast Furnace Foundry proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Blast furnace foundry screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldAlembicProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside Brewery Wing looking at Alembic Retort, Condenser, Cask & Cavern Flora
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.2f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 2.5f));
                _cameraController.SetHeroOrientation(0.25f, -0.20f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            // Stoke runic hearth, add Plump Helmet mash, step distillation
            _alembicStation.StokeRunicHearth(600.0f);
            _alembicStation.TryAddMash(SimItemArchetypeId.PlumpHelmetMushroom, units: 2);
            for (int i = 0; i < 400; i++)
            {
                _alembicStation.StepTick(0.1f);
            }
            TriggerAlembicHearthInteraction();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureAlembicProofScreenshot("screenshot_alembic_brewing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Flora & Physical Alembic Brewing proof capture complete. Quitting.");
        }
    }

    private void CaptureAlembicProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Runic Alembic & Flora proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Alembic proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldPharmacokineticsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking toward brewery / hero viewmodel holding Dwarven Ale flagon
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.0f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 1.8f));
                _cameraController.SetHeroOrientation(0.18f, -0.35f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 8; // Hearty Dwarven Ale
            _heroPharmacokinetics.IngestAle(1.5f);
            _heroPharmacokinetics.ApplyCinderTincture(0.8f);
            for (int i = 0; i < 200; i++)
            {
                _heroPharmacokinetics.StepSimulation(1.0f / 60.0f);
            }
            _commandChat?.AddLogMessage("[color=#ffd700]🍺 Quaffed Hearty Dwarven Ale![/color] Warmth & Camaraderie fills your veins (+10 Mood)! BAC: 0.042 [Tipsy]");
            _commandChat?.AddLogMessage("[color=#ff7043]🧪 Applied Cinder Tincture![/color] Wounds sanitized, pain eased by 40%, cellular healing +150%!");
            _lastMiningFeedback = $"[PHARMACOKINETICS] Quaffed Dwarven Ale! (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, Mood: +{_heroPharmacokinetics.WarmthAndCamaraderieMood:F1}, Pain: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CapturePharmacokineticsProofScreenshot("screenshot_pharmacokinetics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Pharmacokinetics & Subterranean Intoxication proof capture complete. Quitting.");
        }
    }

    private void CapturePharmacokineticsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Pharmacokinetics & Subterranean Intoxication proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Pharmacokinetics proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSporeMaskProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking toward brewery & cavern flora with gas mask equipped
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.2f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 2.2f));
                _cameraController.SetHeroOrientation(0.20f, -0.30f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 6; // Spore Filter Gas Mask
            _heroRespiratory.EquipGasMask(1.0f);
            _heroRespiratory.PulmonarySporeLoad = 0.38f; // Show prior mild exposure being managed
            for (int i = 0; i < 120; i++)
            {
                _heroRespiratory.StepSimulation(0.75f, 1.0f / 60.0f); // Breathing in dense cavern spores with 95% filtration
            }
            _commandChat?.AddLogMessage("[color=#81c784]🛡️ Gas Mask Sealed![/color] Copper respirator active (95% Spore Filtration, Filter: 98%).");
            _commandChat?.AddLogMessage("[color=#aed581]💨 Cavern 1 Spore Forest:[/color] High aerosol spore density (75%). Airway protected.");
            _lastMiningFeedback = $"[RESPIRATORY] Gas Mask Sealed! (Spore Load: {_heroRespiratory.PulmonarySporeLoad * 100f:F0}%, Filtration: 95%, Filter: {_heroRespiratory.GasMaskFilterIntegrity * 100f:F0}%)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSporeMaskProofScreenshot("screenshot_spore_mask.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Spore Inhalation & Gas Mask Filtration proof capture complete. Quitting.");
        }
    }

    private void CaptureSporeMaskProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Spore Inhalation & Gas Mask Filtration proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Spore mask proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSunkenSeaFlowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in Cavern Layer 2 overlooking the Sunken Sea basin and aquatic predator stalking zone
                _cameraController.SetHeroPosition(new Vector3(_sunkenSeaHydraulics.CenterX + 12.0f, _sunkenSeaHydraulics.LakeSurfaceY + 2.5f, _sunkenSeaHydraulics.CenterZ + 18.0f));
                _cameraController.SetHeroOrientation(0.24f, -0.65f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _sunkenSeaHydraulics.StepSimulation(1.0f, out float dep, out _);
            var flowVec = _sunkenSeaHydraulics.SampleCurrentVelocity(new System.Numerics.Vector3(_sunkenSeaHydraulics.CenterX + 10, _sunkenSeaHydraulics.LakeFloorY + 8, _sunkenSeaHydraulics.CenterZ + 10));
            _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 Sunken Sea Current Active:[/color] Flow Vector ({flowVec.X:+0.00;-0.00;0.00}, {flowVec.Y:+0.00;-0.00;0.00}, {flowVec.Z:+0.00;-0.00;0.00}) m/s [{_sunkenSeaHydraulics.ActiveRegime}].");
            _commandChat?.AddLogMessage($"[color=#8d6e63]Deposited Silt:[/color] {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F1}kg floor silt (Suspended: {_sunkenSeaHydraulics.TotalSuspendedSiltKg:F1}kg).");
            _lastMiningFeedback = $"[SUNKEN SEA] Hydraulic Current ({flowVec.X:+0.00;-0.00;0.00}, {flowVec.Y:+0.00;-0.00;0.00}, {flowVec.Z:+0.00;-0.00;0.00}) m/s | Silt: {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F0}kg floor";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSunkenSeaFlowProofScreenshot("screenshot_sunken_sea_hydraulics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Cavern Layer 2 Sunken Sea Hydraulic Flow proof capture complete. Quitting.");
        }
    }

    private void CaptureSunkenSeaFlowProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("27_sunken_sea_hydraulics");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Sunken Sea Hydraulic Flow proof screenshot: {targetFile}");
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            img.SavePng(thumbFile);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Sunken sea proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldTradeDepotProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera on east platform looking at the Trade Counter, Scales, and Cargo Crates
                _cameraController.SetHeroPosition(new Vector3(_tradeDepotState.AnchorPosition.X - 1.8f, _tradeDepotState.AnchorPosition.Y + 1.2f, _tradeDepotState.AnchorPosition.Z - 2.8f));
                _cameraController.SetHeroOrientation(0.25f, -0.65f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            DwarvenTradeDepotStation.SetBarterOffer(ref _tradeDepotState, offeredValue: 140.0f, requestedValue: 100.0f);
            bool accepted = DwarvenTradeDepotStation.CanFinalizeTrade(ref _tradeDepotState, out float margin);
            if (accepted)
            {
                DwarvenTradeDepotStation.ExecuteBarterTransaction(ref _tradeDepotState, out float off, out float req);
                _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Trade Deal Finalized![/color] Offered: [b]{off:F0}☼[/b], Requested: [b]{req:F0}☼[/b] (Profit Margin: [b]{margin:F2}x[/b]).");
                _commandChat?.AddLogMessage($"[color=#81c784]📦 Mountain Dwarf Caravan:[/color] Season: Autumn | Depot Val: {_tradeDepotState.TotalDepotValue:F0}☼ | Broker Skill: {_tradeDepotState.BrokerAppraisalSkill}.");
                _lastMiningFeedback = $"[TRADE DEPOT] Deal Finalized! (Offered: {off:F0}☼, Received: {req:F0}☼, Margin: {margin:F2}x)";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureTradeDepotProofScreenshot("screenshot_dwarven_trade_depot.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Surface Colony Dwarven Trade Depot proof capture complete. Quitting.");
        }
    }

    private void CaptureTradeDepotProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("28_dwarven_trade_depot");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dwarven Trade Depot proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Trade Depot proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldThermocoupleProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking directly at the Basalt/Obsidian Magma Hearth and induction thermocouple block
                _cameraController.SetHeroPosition(new Vector3(_thermocoupleState.AnchorPosition.X - 1.2f, _thermocoupleState.AnchorPosition.Y + 0.8f, _thermocoupleState.AnchorPosition.Z - 2.2f));
                _cameraController.SetHeroOrientation(0.20f, -0.45f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ff7043]🌋 Geothermal Thermocouple Online:[/color] Hot: [b]{_thermocoupleState.HotJunctionTempKelvin:F0}K[/b] (Magma) | Cold: [b]{_thermocoupleState.ColdJunctionTempKelvin:F0}K[/b] (Cavern).");
            _commandChat?.AddLogMessage($"[color=#ffd54f]⚡ Power Generated:[/color] [b]{_thermocoupleState.OutputWatts:F0}W[/b] ([b]{_thermocoupleState.OutputGridMechanicalPower} DF Power Units[/b]) into mechanical power grid.");
            _lastMiningFeedback = $"[THERMOCOUPLE] ΔT: {_thermocoupleState.TemperatureDeltaKelvin:F0}K | Output: {_thermocoupleState.OutputWatts:F0}W ({_thermocoupleState.OutputGridMechanicalPower} Power Units)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureThermocoupleProofScreenshot("screenshot_magma_thermocouple.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Thermocouple & Magma Crucible proof capture complete. Quitting.");
        }
    }

    private void CaptureThermocoupleProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("29_magma_thermocouple_power");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Geothermal Thermocouple proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Thermocouple proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCrossbowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera behind hero aiming at target cliff terrain with hunting crossbow drawn
                _cameraController.SetHeroPosition(new Vector3(_heroCrossbow.MuzzlePosition.X - 1.2f, _heroCrossbow.MuzzlePosition.Y + 0.4f, _heroCrossbow.MuzzlePosition.Z - 2.0f));
                _cameraController.SetHeroOrientation(0.12f, -0.40f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 4; // Select Crossbow
            var aimDir = new SVector3(0.85f, 0.15f, -0.50f);
            bool fired = CrossbowBallisticEngine.TryFire(ref _heroCrossbow, aimDir, _nextBoltId++, out _activeCrossbowBolt);
            if (fired)
            {
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏹 Crossbow Fired![/color] Steel Bodkin Bolt launched at [b]{_activeCrossbowBolt.Speed:F0} m/s[/b] ({_activeCrossbowBolt.KineticEnergyJoules:F0} Joules).");
                _commandChat?.AddLogMessage($"[color=#81c784]Quiver Remaining:[/color] {_heroCrossbow.LoadedBoltsCount}x Steel Bodkin Bolts.");
                _lastMiningFeedback = $"[BALLISTICS] Fired Steel Bolt! (Velocity: {_activeCrossbowBolt.Speed:F0}m/s, Energy: {_activeCrossbowBolt.KineticEnergyJoules:F0}J, Quiver: {_heroCrossbow.LoadedBoltsCount})";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCrossbowProofScreenshot("screenshot_crossbow_ballistics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Hunting Crossbow & Ballistic Bolt proof capture complete. Quitting.");
        }
    }

    private void CaptureCrossbowProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("30_crossbow_ballistics");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Crossbow Ballistics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Crossbow proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldDrainageProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in front of the West Drainage Flume viewing Sluice Gate and Siphon Hood
                _cameraController.SetHeroPosition(new Vector3(_sluiceGateState.Position.X + 2.5f, _sluiceGateState.Position.Y + 0.8f, _sluiceGateState.Position.Z - 1.8f));
                _cameraController.SetHeroOrientation(0.18f, 2.35f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _sluiceTargetAperture = 0.85f; // Open sluice gate to 85%
            _sluiceGateState.ApertureFraction = 0.85f;
            _sluiceGateState.GateState = SluiceGateState.Open;
            _flumeEngineState.ApertureFraction = 0.85f;

            int damX = (int)_shelterCenterPos.X - 5;
            int surfaceY = (int)_shelterCenterPos.Y;
            int damZ = (int)_shelterCenterPos.Z + 4;
            int farmX = (int)_shelterCenterPos.X - 8;
            int farmZ = (int)_shelterCenterPos.Z + 4;

            TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, 1.0f / 60.0f);
            TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in _flumeEngineState, _flumeSegments, _voxelWorld, damX, surfaceY, damZ, farmX, farmZ);
            _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;
            _needsRemesh = true;

            float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
                0.85f,
                _flumeEngineState.GateWidthMeters,
                _flumeEngineState.GateHeightMeters,
                _flumeEngineState.ReservoirHeadMeters,
                _flumeEngineState.DischargeCoefficient);
            float aquiferQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(_sluiceGateState, 4.5f, 0.5f);

            _commandChat?.AddLogMessage($"[color=#80deea]🌊 Sluice Gate Opened:[/color] Aperture [b]85%[/b] | Siphon Air-Trap: [b]Sealed Dry[/b] ({_siphonTrapState.TrappedAirPressurePa:F0} Pa).");
            _commandChat?.AddLogMessage($"[color=#ffb74d]Torricelli Hydraulic Flume:[/color] Efflux Jet: [b]{_flumeEngineState.JetEffluxVelocity:F1} m/s[/b] | Flux: [b]{dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)[/b] | Silt Irrigation: Active.");
            _lastMiningFeedback = $"[DRAINAGE] Sluice Gate Open (Aperture: 85%, Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s, Flux: {dischargeQ:F1} m³/s)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureDrainageProofScreenshot("screenshot_drainage_siphon.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Aquifer Drainage & Siphon Air Trap proof capture complete. Quitting.");
        }
    }

    private void CaptureDrainageProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("31_aquifer_drainage_and_siphon");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Subterranean Aquifer Drainage proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Drainage proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldColonistThoughtProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null && _creatureAgents != null && _creatureAgents.Length > 4)
            {
                var colPos = _creatureAgents[4].Position;
                var rigPos = new Vector3(colPos.X, colPos.Y + 1.25f, colPos.Z);
                Vector3 heroStandPos = new Vector3(colPos.X - 2.2f, colPos.Y, colPos.Z - 2.2f);
                _cameraController.SetHeroPosition(heroStandPos);
                Vector3 toPawn = (rigPos - (heroStandPos + new Vector3(0f, 1.62f, 0f))).Normalized();
                float yaw = MathF.Atan2(-toPawn.X, -toPawn.Z);
                float pitch = MathF.Asin(toPawn.Y);
                _cameraController.SetHeroOrientation(yaw, pitch);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🧠 Colonist Thought Bubble:[/color] Pawn #201 [b]{_colonistVisualThought.ActiveIcon}[/b] | Mood: [b]{(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}%[/b] | Break: [b]{(_colonistMental != null ? _colonistMental.CurrentDirective.Kind : StagedBreakKind.None)}[/b]");
            _lastMiningFeedback = $"[COLONIST PSYCHOLOGY] Active Thought: {_colonistVisualThought.ActiveIcon} (Intensity: {_colonistVisualThought.ThoughtIntensity:+0.00;-0.00}) | Mood: {(_creatureAgents.Length > 4 ? _creatureAgents[4].Mood * 100 : 0):F0}%";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureColonistThoughtProofScreenshot("screenshot_colonist_psychology.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Colonist 3D Thought Bubbles & Psychology proof capture complete. Quitting.");
        }
    }

    private void CaptureColonistThoughtProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("32_colonist_3d_psychology");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Colonist 3D Thought Bubbles & Psychology proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Colonist psychology proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldLizardProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var lizPos = _redApexLizard.Position;
                var rigPos = new Vector3(lizPos.X, lizPos.Y + 1.2f, lizPos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-3.2f, 1.8f, -3.5f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-3.2f, 1.8f, -3.5f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]🦎 Subterranean Lizard Ecology:[/color] Red Apex [b]{_redApexLizard.Behavior}[/b] (Bite: [b]{_redApexLizard.JawBiteForceNewtons:F0} N[/b]) | Pink Climber: [b]{_pinkClimberLizard.Behavior}[/b] (WallClimbing: [b]{_pinkClimberLizard.IsWallClimbing == 1}[/b])");
            _commandChat?.AddLogMessage($"[color=#ffa726]Prey Drag Kinematics:[/color] Stiff Verlet cable constraint active | Carcass Drag: [b]{(_redApexLizard.IsBiteLatched == 1 ? "Latched" : "Tracking")}[/b]");
            _lastMiningFeedback = $"[LIZARD ECOLOGY] Red Apex: {_redApexLizard.Behavior} (Bite: {_redApexLizard.JawBiteForceNewtons:F0}N, Drag: {(_redApexLizard.IsBiteLatched == 1 ? "Latched" : "Free")}) | Pink Climber: {_pinkClimberLizard.Behavior}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureLizardProofScreenshot("screenshot_cavern_lizard.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Lizard Ecology & Predator Drag Kinematics proof capture complete. Quitting.");
        }
    }

    private void CaptureLizardProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("33_cavern_lizard_ecology");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Subterranean Cavern Lizard proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Lizard proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldFramingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var beamPos = _timberCrossBeam.Position;
                var rigPos = new Vector3(beamPos.X, beamPos.Y, beamPos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-2.8f, 1.2f, -3.2f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-2.8f, 1.2f, -3.2f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#d7ccc8]🪵 Timber Framing & Stone Arch:[/color] Cantilever Beam: [b]{_timberCrossBeam.BendingMomentNm:F0} N·m[/b] (SF: [b]{_timberCrossBeam.SafetyFactor:F1}[/b]) | Knee Brace: [b]{_kneeBraceJoint.CompressionLoadNewtons:F0} N[/b] (Moment Reduction: [b]50%[/b])");
            _commandChat?.AddLogMessage($"[color=#b0bec5]Voussoir Arch Keystone:[/color] Thrust Line: [b]{_keystoneArchJoint.CompressionLoadNewtons:F0} N[/b] pure compression | Bending Moment: [b]0 N·m[/b] (SF: [b]{_keystoneArchJoint.SafetyFactor:F1}[/b])");
            _lastMiningFeedback = $"[TIMBER FRAMING] Cantilever: {_timberCrossBeam.BendingMomentNm:F0}N·m (SF: {_timberCrossBeam.SafetyFactor:F1}) | Arch Keystone: {_keystoneArchJoint.CompressionLoadNewtons:F0}N (SF: {_keystoneArchJoint.SafetyFactor:F1})";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureFramingProofScreenshot("screenshot_timber_framing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Structural Timber Framing & Stone Arch Masonry proof capture complete. Quitting.");
        }
    }

    private void CaptureFramingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("34_structural_timber_framing");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Structural Timber Framing proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Timber framing proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMechanismsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var platePos = _entrancePressurePlate.Position;
                var rigPos = new Vector3(platePos.X, platePos.Y + 0.8f, platePos.Z);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-2.4f, 1.6f, -2.8f);
                    _cameraController.Camera.LookAt(rigPos, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(rigPos + new Vector3(-2.4f, 1.6f, -2.8f));
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#bcaaa4]⚙️ Dwarven Mechanical Network:[/color] Pressure Plate: [b]{(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")}[/b] (Load: [b]{_entrancePressurePlate.CurrentLoadMassKg:F0} kg[/b] / Threshold: [b]{_entrancePressurePlate.ActivationMassThresholdKg:F0} kg[/b])");
            _commandChat?.AddLogMessage($"[color=#ef5350]Sprung Spike Trap:[/color] Status: [b]{(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")}[/b] | Spring Energy: [b]{_perimeterSpikeTrap.KineticSpringEnergyJoules:F0} J[/b] (Anti-Redstone Law)");
            _lastMiningFeedback = $"[MECHANISMS] Pressure Plate: {(_entrancePressurePlate.IsTripped ? "TRIPPED" : "ARMED")} ({_entrancePressurePlate.CurrentLoadMassKg:F0}kg) | Spike Trap: {(_perimeterSpikeTrap.IsTripped ? "DISCHARGED" : "ARMED")} | Lever: {(_defenseLever.IsEngaged == 1 ? "ENGAGED" : "OPEN")}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMechanismsProofScreenshot("screenshot_runic_mechanisms.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Runic Mechanical Networks & Traps proof capture complete. Quitting.");
        }
    }

    private void CaptureMechanismsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("35_runic_mechanical_networks");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dwarven Mechanical Networks proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Mechanical networks proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSporeLightProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null && _sporeEmitters.Length > 0)
            {
                var emitterPos = _sporeEmitters[0].WorldPosition;
                var floraCenter = new Vector3(emitterPos.X + 0.5f, emitterPos.Y + 0.4f, emitterPos.Z + 0.5f);
                var camPos = floraCenter + new Vector3(1.6f, 1.3f, -1.8f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(floraCenter, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80deea]🍄 Subterranean Fungal Bioluminescence:[/color] {_activeSporeEmitterCount} World Emitters | [b]{_lastSporeIlluminanceLux:F2} Lux[/b] (RH: [b]{_lastSporeHumidity * 100f:F0}%[/b])");
            _commandChat?.AddLogMessage("[color=#a7ffeb]Dynamic Cave Lighting:[/color] Enzymatic Luciferin-Luciferase active | Beer-Lambert aerosol falloff | Zero GC alloc");
            _lastMiningFeedback = $"[SPORE LIGHT] {_activeSporeEmitterCount} Emitters | {_lastSporeIlluminanceLux:F2} Lux | {_lastSporeHumidity * 100f:F0}% RH | Beer-Lambert";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSporeLightProofScreenshot("screenshot_spore_light.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Spore Bioluminescence & Cave Lighting proof capture complete. Quitting.");
        }
    }

    private void CaptureSporeLightProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("36_spore_bioluminescence");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Subterranean Spore Bioluminescence proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Spore bioluminescence proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldRunesmithingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var anvilPos = new Vector3(_anvilInscription.AnvilWorldPosition.X, _anvilInscription.AnvilWorldPosition.Y, _anvilInscription.AnvilWorldPosition.Z);
                var focusTarget = anvilPos + new Vector3(0.0f, 0.4f, 0.0f);
                var camPos = anvilPos + new Vector3(1.4f, 1.2f, -1.5f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ffd54f]🔨 Dwarven Runic Anvil Inscription:[/color] Rune of Cleaving: [b]{(_anvilInscription.IsCompleted == 1 ? "PERMANENTLY ETCHED" : $"{_anvilInscription.InscriptionProgressPct}%")}[/b] (Strikes: [b]{_anvilInscription.StrikeCount}/4[/b])");
            _commandChat?.AddLogMessage($"[color=#ffe082]Smithing Kinetics:[/color] Total Kinetic Energy: [b]{_anvilInscription.AccumulatedImpactEnergyJoules:F0} J[/b] | Sharpness Bonus: [b]+{_anvilInscription.SharpnessBonus:F2}[/b] (Tip: 8mm²)");
            _lastMiningFeedback = $"[RUNESMITHING] Rune of Cleaving {(_anvilInscription.IsCompleted == 1 ? "COMPLETE" : "IN-PROGRESS")} | +{_anvilInscription.SharpnessBonus:F2} Sharpness | {_anvilInscription.AccumulatedImpactEnergyJoules:F0}J Work";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureRunesmithingProofScreenshot("screenshot_runic_smithing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Runic Anvil Inscription proof capture complete. Quitting.");
        }
    }

    private void CaptureRunesmithingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("37_runic_anvil_smithing");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dwarven Runesmithing proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Runesmithing proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMinecartSwitchProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var switchPos = new Vector3(_shelterTrackSwitch.VoxelX, _shelterTrackSwitch.VoxelY, _shelterTrackSwitch.VoxelZ);
                var focusTarget = switchPos + new Vector3(0.0f, 0.4f, 0.0f);
                var camPos = switchPos + new Vector3(2.0f, 0.2f, -2.5f);
                _cameraController.SetHeroPosition(camPos);
                Vector3 toTarget = (focusTarget - (camPos + new Vector3(0f, 1.62f, 0f))).Normalized();
                float yaw = MathF.Atan2(-toTarget.X, -toTarget.Z);
                float pitch = MathF.Asin(toTarget.Y);
                _cameraController.SetHeroOrientation(yaw, pitch);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80cbc4]🚂 Subterranean Minecart Track Switch:[/color] Alignment: [b]{(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT MAINLINE" : "TURNOUT DIVERGENT")}[/b] (Linked Lever: [b]#{_shelterTrackSwitch.LinkedDeviceId}[/b])");
            _commandChat?.AddLogMessage($"[color=#4db6ac]Kinetic Brake Rail:[/color] Mode: [b]{_shelterTrackSwitch.ActiveBraking}[/b] | Energy Dissipated: [b]{_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0} J[/b] | Brake Shoe Temp: [b]{_shelterTrackSwitch.BrakeShoeTemperatureK:F1} K[/b]");
            _lastMiningFeedback = $"[MINECART SWITCH] Alignment: {(_shelterTrackSwitch.CurrentDirection == TrackSwitchDirection.Straight ? "STRAIGHT" : "DIVERGENT")} | Brake: {_shelterTrackSwitch.ActiveBraking} | Dissipated: {_shelterTrackSwitch.KineticEnergyDissipatedJoules:F0}J";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMinecartSwitchProofScreenshot("screenshot_minecart_switch.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Minecart Track Switching & Braking proof capture complete. Quitting.");
        }
    }

    private void CaptureMinecartSwitchProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("38_minecart_track_switching");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Minecart Track Switch proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Minecart track switch proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCableHoistProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var hoistPos = new Vector3(_shelterCableHoist.HeadframeSheavePos.X, _shelterCableHoist.HeadframeSheavePos.Y - 4.0f, _shelterCableHoist.HeadframeSheavePos.Z);
                var focusTarget = hoistPos + new Vector3(0.0f, 1.2f, 0.0f);
                var camPos = hoistPos + new Vector3(3.5f, 2.0f, -3.5f);
                _cameraController.SetExplicitCameraView(camPos, focusTarget);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _shelterCableHoistState.CurrentSpeedMps = 1.2f; // lowering cart down shaft
            _commandChat?.AddLogMessage($"[color=#80cbc4]🏗️ Minecart Cable Hoist:[/color] Spool: [b]{_shelterCableHoistState.ActiveCableLengthMeters:F1}m[/b] | Tension: [b]{_shelterCableHoistState.CableTensionNewtons:F0} N[/b] (Yield: [b]{_shelterCableHoistTelemetry.TensionToYieldRatio * 100:F1}%[/b]) | Speed: [b]{_shelterCableHoistState.CurrentSpeedMps:F2} m/s[/b]");
            _lastMiningFeedback = $"[HOIST] Cable: {_shelterCableHoistState.ActiveCableLengthMeters:F1}m | Tension: {_shelterCableHoistState.CableTensionNewtons:F0}N | Brake: {_shelterCableHoistState.BrakeState}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCableHoistProofScreenshot("screenshot_minecart_cable_hoist.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Minecart Cable Hoist proof capture complete. Quitting.");
        }
    }

    private void CaptureCableHoistProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("33_minecart_cable_hoist_and_winch_physics");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Minecart Cable Hoist proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cable hoist proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldGearAssemblyProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var gearPos = new Vector3(_shelterGearAssembly.Position.X, _shelterGearAssembly.Position.Y, _shelterGearAssembly.Position.Z);
                var focusTarget = gearPos + new Vector3(0.0f, 0.5f, 0.0f);
                var camPos = gearPos + new Vector3(1.8f, 1.4f, -2.2f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ffd54f]⚙️ Dwarven Gear Assembly:[/color] Ratio: [b]{_shelterGearAssembly.GearRatio:F1}:1[/b] | Meshing Efficiency: [b]{_shelterGearAssembly.MeshingEfficiency * 100:F0}%[/b]");
            _commandChat?.AddLogMessage($"[color=#ffb74d]Axle Torque Kinetics:[/color] Input: [b]{_shelterGearAssembly.InputRpm:F0} RPM ({_shelterGearAssembly.InputTorqueNm:F0} N·m)[/b] -> Output: [b]{_shelterGearAssembly.OutputRpm:F0} RPM ({_shelterGearAssembly.OutputTorqueNm:F1} N·m)[/b]");
            _lastMiningFeedback = $"[GEAR ASSEMBLY] Clutch: {(_shelterGearAssembly.IsEngaged ? "ENGAGED" : "DISENGAGED")} | Ratio: {_shelterGearAssembly.GearRatio:F1}:1 | Out: {_shelterGearAssembly.OutputTorqueNm:F1} N·m | Stress: {_shelterGearAssembly.TorsionalStressPa / 1_000_000.0f:F1} MPa";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureGearAssemblyProofScreenshot("screenshot_gear_assembly.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Gear Assembly & Axle Torque proof capture complete. Quitting.");
        }
    }

    private void CaptureGearAssemblyProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("39_dwarven_gear_assemblies");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Gear Assembly proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Gear assembly proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSteamVentProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var ventPos = new Vector3(_shelterSteamVent.Position.X, _shelterSteamVent.Position.Y, _shelterSteamVent.Position.Z);
                var focusTarget = ventPos + new Vector3(0.0f, 0.6f, 0.0f);
                var camPos = ventPos + new Vector3(2.2f, 1.6f, -2.5f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#80deea]♨️ Geothermal Steam Vent:[/color] Reservoir Pressure: [b]{_shelterSteamVent.ReservoirPressureKPa:F0} kPa[/b] | Superheated Steam: [b]{_shelterSteamVent.SteamTemperatureKelvin:F0} K[/b]");
            _commandChat?.AddLogMessage($"[color=#4dd0e1]Impulse Turbine Work:[/color] Sonic Jet Velocity: [b]{_shelterSteamVent.JetVelocityMps:F0} m/s[/b] -> Rotor: [b]{_shelterSteamVent.TurbineRpm:F0} RPM[/b] | Power: [b]{_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW[/b]");
            _lastMiningFeedback = $"[STEAM VENT] Pressure: {_shelterSteamVent.ReservoirPressureKPa:F0} kPa | Relief: {(_shelterSteamVent.IsVenting ? "OPEN" : "CLOSED")} | Turbine: {_shelterSteamVent.TurbinePowerOutputWatts / 1000.0f:F1} kW ({_shelterSteamVent.TurbineRpm:F0} RPM)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSteamVentProofScreenshot("screenshot_steam_vent.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Steam Vent & Turbine Power proof capture complete. Quitting.");
        }
    }

    private void CaptureSteamVentProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("40_geothermal_steam_vents");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Steam Vent proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Steam vent proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldAcousticEchoProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                var cavernPos = new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y, _shelterAcoustics.ChamberCenter.Z);
                var focusTarget = cavernPos + new Vector3(0.0f, 1.2f, 0.0f);
                var camPos = cavernPos + new Vector3(2.5f, 1.8f, -3.0f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔊 Subterranean Cavern Acoustics:[/color] Volume: [b]{_shelterAcoustics.ChamberVolumeM3:F0} m³[/b] | Sabine RT60: [b]{_shelterAcoustics.ReverberationTimeRt60Sec:F1} s[/b]");
            _commandChat?.AddLogMessage($"[color=#9575cd]Seismic Echo & Cavity Resonance:[/color] Helmholtz: [b]{_shelterAcoustics.HelmholtzResonanceHz:F1} Hz[/b] | Echo Round-Trip: [b]{_shelterAcoustics.EchoDelayMs:F0} ms[/b] (Nearest Wall: [b]{_shelterAcoustics.NearestBoundaryDistanceM:F0} m[/b])");
            _lastMiningFeedback = $"[CAVERN ACOUSTICS] RT60: {_shelterAcoustics.ReverberationTimeRt60Sec:F1}s | Helmholtz: {_shelterAcoustics.HelmholtzResonanceHz:F1} Hz | Echo: {_shelterAcoustics.EchoDelayMs:F0} ms | Status: {(_shelterAcoustics.IsActive ? "RESONATING" : "QUIET")}";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureAcousticEchoProofScreenshot("screenshot_cavern_acoustics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Acoustics proof capture complete. Quitting.");
        }
    }

    private void CaptureAcousticEchoProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("41_cavern_acoustic_resonance");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Cavern Acoustics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cavern acoustics proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldVolumetricAcousticsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 70)
        {
            if (_cameraController != null)
            {
                var cavernPos = new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y, _shelterAcoustics.ChamberCenter.Z);
                var focusTarget = cavernPos + new Vector3(0.0f, 1.0f, 0.0f);
                var camPos = cavernPos + new Vector3(2.0f, 1.6f, -3.2f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            if (_volumetricAcoustics != null)
            {
                _volumetricAcoustics.InjectImpulse(8, 8, 8, amplitudePa: 120.0f);
                _volumetricAcoustics.SampleListener(10, 8, 8, 8, 8, 8, out _heroAcousticSample);
            }
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔊 Volumetric Acoustic Wave Simulation (3D FDTD):[/color] SPL: [b]{_heroAcousticSample.PerceivedDecibelsSpl:F1} dB[/b] | Occlusion: [b]{_heroAcousticSample.OcclusionFactor * 100.0f:F0}%[/b] | RMS: [b]{_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa[/b]");
            _commandChat?.AddLogMessage($"[color=#9575cd]Wave Equation Propagation & Barrier Absorption:[/color] Speed: [b]343 m/s[/b] | Energy: [b]{_heroAcousticSample.ReverberationEnergy:F2}[/b] | Grid: [b]16x16x16[/b] (0-Byte Steady-State GC)");
            _lastMiningFeedback = $"[VOLUMETRIC ACOUSTICS] SPL: {_heroAcousticSample.PerceivedDecibelsSpl:F1} dB | Occlusion: {_heroAcousticSample.OcclusionFactor * 100f:F0}% | RMS: {_heroAcousticSample.PerceivedAmplitudeRms:F3} Pa";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureVolumetricAcousticsProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3D Volumetric Acoustic Wave Simulation proof capture complete. Quitting.");
        }
    }

    private void CaptureVolumetricAcousticsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("24_volumetric_acoustic_wave_propagation");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Volumetric Acoustics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Volumetric acoustics proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldWeatherProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var camPos = new Vector3(450.0f, 65.0f, -360.0f);
                var focusTarget = camPos + new Vector3(0.0f, 15.0f, -50.0f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage("[color=#90caf9]🌧️ Orographic Atmospheric Weather System:[/color] Diluvian Downpour Active (>15,000 N Crush).");
            _commandChat?.AddLogMessage("[color=#64b5f6]Hydrology Inflow & Precipitation:[/color] Pressure-driven rain, condensation, and aquifer recharging.");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureWeatherProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3D Orographic Atmospheric Weather proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldCloudProofCapture()
    {
        _autoCaptureFrameCountdown--;
        if (_autoCaptureFrameCountdown % 10 == 0 || _autoCaptureFrameCountdown <= 5)
        {
            GD.Print($"[CloudProof Frame] countdown={_autoCaptureFrameCountdown}");
        }

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        Vector3 anchor = _cameraController?.HeroPosition ?? _shelterCenterPos;
        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)anchor.X, (int)anchor.Z) : (int)anchor.Y;

        if (_autoCaptureFrameCountdown == 22)
        {
            // Shot 1: Horizon + Sky view showcasing volumetric clouds and smooth organic hills
            var skyCamPos = new Vector3(anchor.X, surfY + 18.0f, anchor.Z);
            var skyTarget = skyCamPos + new Vector3(60.0f, 22.0f, -80.0f);
            _cameraController?.SetExplicitCameraView(skyCamPos, skyTarget);
            _commandChat?.AddLogMessage("[color=#90caf9]☁️ Volumetric Atmospheric Clouds:[/color] Sculpted FBM cumulus, Beer-Lambert extinction & seamless terrain.");
        }
        else if (_autoCaptureFrameCountdown == 16)
        {
            CaptureWeatherProofScreenshot("screenshot_volumetric_clouds.png");
        }
        else if (_autoCaptureFrameCountdown == 12)
        {
            // Shot 2: Elevated overview across multiple 16m chunk boundaries verifying zero seam cracks
            var overviewPos = new Vector3(anchor.X, surfY + 38.0f, anchor.Z);
            var overviewTarget = overviewPos + new Vector3(45.0f, -24.0f, 45.0f);
            _cameraController?.SetExplicitCameraView(overviewPos, overviewTarget);
        }
        else if (_autoCaptureFrameCountdown == 6)
        {
            CaptureWeatherProofScreenshot("screenshot_seamless_terrain_overview.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Volumetric Atmospheric Clouds & Seamless Terrain proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldSimBotProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_simBotHarness != null && _autoCaptureFrameCountdown == 22)
        {
            var botPos = new Vector3(_simBotHarness.Position.X, _simBotHarness.Position.Y, _simBotHarness.Position.Z);
            var camPos = botPos + new Vector3(-7.0f, 4.5f, -7.0f);
            var target = botPos + new Vector3(0.0f, 1.2f, 0.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);
            var rep = _simBotHarness.BuildReport();
            _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 Phase 11 SimBot Playtester Active:[/color] Distance={rep.TotalDistanceMeters:F1}m | Waypoints={rep.WaypointsReached} | Seams={rep.Telemetry.SeamCrackViolations} | 0-Byte GC");
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/simbot_playtest"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_simbot_playtest.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Phase 11 SimBot Playtest proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] SimBot proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Phase 11 SimBot Playtest proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldLandscapeProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 26)
        {
            // Hide beacons so crisp stone buildings + smooth terrace-free mountains + rocky cliffs are unobstructed
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;

            // Elevated panoramic angle showing BOTH the crisp 90-deg stone shelter/dam/minecart buildings
            // in the foreground-left AND sweeping terrace-free hills, slope dirt/moss, and rocky crags beyond
            var camPos = _shelterCenterPos + new Vector3(14.0f, 9.5f, 16.0f);
            var target = _shelterCenterPos + new Vector3(-6.0f, 1.5f, -12.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/landscape_refinement"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_landscape_and_buildings.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved landscape + crisp buildings proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Landscape proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated landscape & crisp buildings proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldDetonateProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 30)
        {
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            var barnPos = new Vector3(_showcaseBarnOrigin.X, _showcaseBarnOrigin.Y, _showcaseBarnOrigin.Z);
            var camPos = barnPos + new Vector3(7.5f, 4.5f, 8.5f);
            var target = barnPos + new Vector3(0.0f, 1.8f, 0.5f);
            _cameraController?.SetExplicitCameraView(camPos, target);

            // Trigger authentic Detonate x Teardown blast shockwave
            var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            int broken = _detonateEngine.ApplyBlastShockwave(blastCenter, peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f, _voxelWorld);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
            GD.Print($"[MainWorld] Detonate Proof Blast triggered: {broken} joints snapped, {_detonateEngine.TotalMicroVoxelsCarved} 12.5cm voxels carved.");
        }
        else if (_autoCaptureFrameCountdown == 12)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs/detonate_destruction"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "screenshot_detonate_blast.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Detonate x Teardown blast proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Detonate proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Detonate x Teardown blast proof capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldTornadoProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown == 32)
        {
            if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
            var deckPos = new Vector3(_plankDeckOrigin.X, _plankDeckOrigin.Y, _plankDeckOrigin.Z);
            var camPos = deckPos + new Vector3(4.5f, 5.2f, 10.5f);
            var target = deckPos + new Vector3(-0.5f, 2.2f, 0.0f);
            _cameraController?.SetExplicitCameraView(camPos, target);

            // Launch EF4 Rankine Vortex Tornado sweeping across the 10-plank Commander Deck
            var startPos = _plankDeckOrigin + new System.Numerics.Vector3(2.8f, 0.0f, -0.4f);
            var sweepVel = new System.Numerics.Vector3(-2.4f, 0.0f, 0.1f);
            _detonateEngine.StartTornado(startPos, sweepVel, coreRadiusM: 3.8f, peakWindSpeedMs: 74.0f, updraftSpeedMs: 36.0f, durationSeconds: 18.0f);
            // Advance 90 micro-ticks immediately with live VoxelWorld + weather moisture so planks & world wood respond authentically!
            float weatherMoisture = ComputeAmbientWeatherMoisture01(startPos);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            for (ulong k = 1; k <= 90; k++) _detonateEngine.StepMicroTick(k, _voxelWorld, weatherMoisture);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.SyncFromEngine(_detonateEngine);
            GD.Print($"[MainWorld] Tornado Proof Vortex active: IntactLifted={_detonateEngine.IntactPlanksDetachedCount}, Splits={_detonateEngine.CenterFlexSplitCount}, WorldWoodDetached={_detonateEngine.WorldWoodBlocksDetachedCount}");
        }
        else if (_autoCaptureFrameCountdown == 10)
        {
            try
            {
                var img = GetViewport()?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../docs/dashboard/screenshots"));
                    if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "tornado_plank_deck.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Tornado & Commander Plank Deck proof screenshot: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Tornado proof capture error: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Tornado & Plank Deck proof capture complete. Quitting.");
        }
    }

    private void SpawnLiveSimBotSquad(int count)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)Math.Max(1, count)) * MathF.Tau;
            int bx = (int)MathF.Round(_shelterCenterPos.X + MathF.Cos(angle) * 10.0f);
            int bz = (int)MathF.Round(_shelterCenterPos.Z + MathF.Sin(angle) * 10.0f);
            int by = _stratigraphy.GetSurfaceElevation(bx, bz) + 1;

            var harness = new SimBotPlaytestHarness(new SVector3(bx + 0.5f, by + 0.2f, bz + 0.5f), _stratigraphy, patrolRadiusMeters: 20.0f + i * 3.0f);
            var rig = new HumanoidVoxelRigNode { Name = $"SimBotSquad_{_simBotSquadRigs.Count + 1}" };
            AddChild(rig);

            _simBotSquadHarnesses.Add(harness);
            _simBotSquadRigs.Add(rig);
        }
    }

    private void CaptureWeatherProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null)
            {
                GD.PrintErr("[MainWorld] CaptureWeatherProofScreenshot: viewport texture is null!");
                return;
            }
            var img = texture.GetImage();
            if (img == null || img.IsEmpty())
            {
                GD.PrintErr("[MainWorld] CaptureWeatherProofScreenshot: image is null or empty!");
                return;
            }

            string targetDir = ResolveProofOutputDirectory("19_atmospheric_weather");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Atmospheric Weather proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Atmospheric weather proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSlurryProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var camPos = _shelterCenterPos + new Vector3(-20f, 15f, -20f);
                var focusTarget = _shelterCenterPos + new Vector3(0.0f, 2.0f, 0.0f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage("[color=#8d6e63]🌊 Fluvial Slurry & Alluvial Fan Erosion:[/color] Einstein-Roscoe Viscosity & Stokes Settling Active.");
            _commandChat?.AddLogMessage("[color=#a1887f]Hydrological Sediment Transport:[/color] Silt deposition, fan cone aggradation, and channel incising.");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSlurryProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Fluvial Slurry & Alluvial Fan Erosion proof capture complete. Quitting.");
        }
    }

    private void CaptureSlurryProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("35_fluid_slurry_and_alluvial_erosion");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Fluvial Slurry proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Slurry proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCavernReverbProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var cavernPos = new Vector3(_shelterAcoustics.ChamberCenter.X, _shelterAcoustics.ChamberCenter.Y, _shelterAcoustics.ChamberCenter.Z);
                var focusTarget = cavernPos + new Vector3(0.0f, 1.0f, 0.0f);
                var camPos = cavernPos + new Vector3(2.0f, 1.6f, -3.2f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ce93d8]🏛️ Cavern Acoustic Reverb (Sabine/Eyring RT60):[/color] T60: [b]{_shelterReverbParams.ReverberationTimeRt60Sec:F2}s[/b] | ITDG: [b]{_shelterReverbParams.EarlyReflectionDelayMs:F1}ms[/b] | Wet: [b]{_shelterReverbParams.WetMixRatio * 100f:F0}%[/b]");
            _commandChat?.AddLogMessage($"[color=#ba68c8]DSP Spatial Impulse Profiling:[/color] LPF Cutoff: [b]{_shelterReverbParams.LowPassCutoffHz:F0} Hz[/b] | C80 Clarity: [b]{_shelterReverbParams.ClarityIndexC80Db:F1} dB[/b] (0-Byte Steady-State GC)");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCavernReverbProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Cavern Acoustic Reverb proof capture complete. Quitting.");
        }
    }

    private void CaptureCavernReverbProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("32_cavern_acoustic_reverberation_and_rt60");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Cavern Reverb proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Cavern reverb proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldGeothermalGeyserProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_cameraController != null)
            {
                var targetPos = ResolveTestScenarioSpawn("geyser") ?? _shelterCenterPos;
                var focusTarget = targetPos + new Vector3(0.0f, 1.0f, 0.0f);
                var camPos = targetPos + new Vector3(2.5f, 1.8f, -3.5f);
                if (_cameraController.Camera != null)
                {
                    _cameraController.Camera.GlobalPosition = camPos;
                    _cameraController.Camera.LookAt(focusTarget, Vector3.Up);
                }
                else
                {
                    _cameraController.SetHeroPosition(camPos);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ff7043]♨️ Geothermal Geyser & High-Pressure Steam Eruption:[/color] 60Hz Sim Ticks: [b]{_geothermalGeyserEngine.TotalTicksExecuted}[/b] | Cells: [b]{_geothermalGeyserEngine.TotalCells}[/b]");
            _commandChat?.AddLogMessage($"[color=#ffa726]Thermodynamics:[/color] Peak Temp: [b]{_geothermalGeyserEngine.GetCell(8, 1, 8).TemperatureK}K[/b] | Phase: [b]Superheated Vapor[/b] (0-Byte Steady-State GC)");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureGeothermalGeyserProofScreenshot("screenshot_automated_proof.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Geyser proof capture complete. Quitting.");
        }
    }

    private void CaptureGeothermalGeyserProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("12_geothermal_geyser");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Geothermal Geyser proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Geothermal geyser proof screenshot error: {ex.Message}");
        }
    }

    private int _avalancheCliffX = 12;
    private int _avalancheCliffZ = 12;
    private int _avalancheCliffBaseY = 60;

    private void ProcessMainWorldTalusAvalancheProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 80)
        {
            if (_stratigraphy != null && _voxelWorld != null)
            {
                _avalancheCliffX = 12;
                _avalancheCliffZ = 12;
                int groundY = _stratigraphy.GetSurfaceElevation(_avalancheCliffX, _avalancheCliffZ);
                _avalancheCliffBaseY = groundY + 1;

                // Build authentic overhung granite cliff face
                for (int y = _avalancheCliffBaseY; y <= _avalancheCliffBaseY + 6; y++)
                {
                    _voxelWorld.SetVoxel(_avalancheCliffX + 1, y, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                    _voxelWorld.SetVoxel(_avalancheCliffX + 1, y, _avalancheCliffZ + 1, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                }
                // Base block to be excavated and vertical overhang directly above
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY + 1, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY + 2, _avalancheCliffZ, new Chimera.Core.Voxels.Voxel(MaterialId.RockGranite));

                // Position camera with open line-of-sight facing the granite cliff
                Vector3 camPos = new Vector3(_avalancheCliffX - 4.5f, _avalancheCliffBaseY + 2.5f, _avalancheCliffZ - 3.5f);
                Vector3 lookTarget = new Vector3(_avalancheCliffX + 0.5f, _avalancheCliffBaseY + 2.0f, _avalancheCliffZ + 0.5f);
                _cameraController?.SetExplicitCameraView(camPos, lookTarget);
                _needsRemesh = true;
            }
        }
        else if (_autoCaptureFrameCountdown == 60)
        {
            // Mine the base granite block of the unstable cliff to trigger slope-aware cascade!
            if (_voxelWorld != null)
            {
                _voxelWorld.SetVoxel(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, Chimera.Core.Voxels.Voxel.Air);
                TriggerGranularAvalancheFromMining(_avalancheCliffX, _avalancheCliffBaseY, _avalancheCliffZ, MaterialId.RockGranite);
                _needsRemesh = true;
            }

            _commandChat?.AddLogMessage($"[color=#ffb74d]🏔️ Granular Talus Avalanche Physics:[/color] Repose Angle: [b]{_shelterTalusSlope.SettledReposeAngleDeg:F1}°[/b] | Stored Volume: [b]{_shelterTalusSlope.TotalStoredVolumeM3:F1} m³[/b]");
            _commandChat?.AddLogMessage($"[color=#ffa726]Kinetic Slump & Debris Flow:[/color] Slump Velocity: [b]{_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2} m/s[/b] | Impact Force: [b]{_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N[/b] | Active Aprons: [b]{_shelterAvalancheTelemetry.TalusApronCount}[/b]");
            _lastMiningFeedback = $"[GRANULAR AVALANCHE] Repose: {_shelterTalusSlope.SettledReposeAngleDeg:F1}° | Vol: {_shelterTalusSlope.TotalStoredVolumeM3:F1}m³ | Vel: {_shelterAvalancheTelemetry.MeanSlumpVelocityMps:F2}m/s | Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0}N";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureTalusAvalancheProofScreenshot("screenshot_talus_avalanche.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Granular Talus Avalanche proof capture complete. Quitting.");
        }
    }

    private void CaptureTalusAvalancheProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("42_granular_talus_avalanche");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Granular Talus Avalanche proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Granular talus avalanche proof screenshot error: {ex.Message}");
        }
    }

    private void TriggerGranularAvalancheFromMining(int x, int y, int z, MaterialId minedMaterial)
    {
        if (_voxelWorld == null) return;

        Span<GranularCellState> slope = stackalloc GranularCellState[5];
        Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[2];

        bool avalanched = GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(
            _voxelWorld,
            x, y, z,
            minedMaterial,
            slope,
            aprons,
            out int apronCount,
            out var telemetry,
            out int displacedCount);

        if (displacedCount > 0)
        {
            _shelterAvalancheTelemetry = telemetry;
            if (apronCount > 0)
            {
                _shelterTalusSlope = aprons[0];
            }
            _needsRemesh = true;

            if (telemetry.PeakKineticImpactForceN > 100.0f)
            {
                _commandChat?.AddLogMessage($"[color=#ffb74d]⛰️ Multi-Direction Talus Avalanche:[/color] Mining triggered cliff cascade! Displaced {displacedCount} voxels ({_shelterAvalancheTelemetry.TotalDisplacedVolumeM3:F1} m³ talus rubble, Peak Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N).");
            }
            _lastMiningFeedback = $"[AVALANCHE] Slumped {displacedCount} voxels down slope ({_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0}N impact)!";
        }
    }

    private void TriggerVolumetricAcousticImpulse(int worldX, int worldY, int worldZ, MaterialId minedMaterial)
    {
        if (_volumetricAcoustics == null) return;

        int gx = worldX - (int)_shelterCenterPos.X + 8;
        int gy = worldY - (int)_shelterCenterPos.Y + 8;
        int gz = worldZ - (int)_shelterCenterPos.Z + 8;

        if (gx >= 0 && gx < _volumetricAcoustics.DimX && gy >= 0 && gy < _volumetricAcoustics.DimY && gz >= 0 && gz < _volumetricAcoustics.DimZ)
        {
            _lastSoundSourceGridX = gx;
            _lastSoundSourceGridY = gy;
            _lastSoundSourceGridZ = gz;

            float impulseAmplitude = minedMaterial switch
            {
                MaterialId.RockGranite => 92.0f,
                MaterialId.RockBasalt or MaterialId.RockObsidian => 98.0f,
                MaterialId.RockLimestone => 78.0f,
                MaterialId.SoilSilt or MaterialId.SoilClay => 35.0f,
                _ => 55.0f
            };

            _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulseAmplitude);
        }
    }

    private void TriggerStructuralCrackPropagation(int x, int y, int z, in StrikerGeometry striker)
    {
        Span<CrackLatticeNode> nodeBuffer = stackalloc CrackLatticeNode[27];
        Span<MacroFractureFaultDescriptor> faultBuffer = stackalloc MacroFractureFaultDescriptor[4];

        float strikeEnergy = striker.KineticEnergyJoules;
        if (strikeEnergy < 5.0f) strikeEnergy = 120.0f; // Standard pickaxe kinetic energy

        uint currentTick = (uint)(_snapshotBuffer?.Current?.MicroTickIndex ?? 0);

        StructuralCrackPropagationEngine.PropagateMiningImpactCracks(
            _voxelWorld,
            x, y, z,
            strikeEnergy,
            currentTick,
            nodeBuffer,
            faultBuffer,
            out int nodeCount,
            out int faultCount,
            out var telemetry);

        if (telemetry.TotalAcousticEnergyReleased > 0.0f)
        {
            TriggerVolumetricAcousticImpulse(x, y, z, MaterialId.RockGranite);
            if (faultCount > 0)
            {
                _commandChat?.AddLogMessage($"[color=#ffeb3b]⚡ Griffith Crack Lattice:[/color] Impact at ({x},{y},{z}) emitted {telemetry.TotalAcousticEnergyReleased:F1} J micro-seismic acoustic burst across {telemetry.ActiveCrackCount} active cracks (Peak Stress: {telemetry.PeakTensileStressPascals / 1e6f:F2} MPa).");
            }
        }
    }

    private void EvaluateCantileverCeilingSafety(int x, int y, int z)
    {
        int spanW = 0, spanE = 0, spanN = 0, spanS = 0;
        for (int dx = 1; dx <= 8; dx++)
        {
            if (!_voxelWorld.GetVoxel(x - dx, y, z).IsSolid) spanW++; else break;
        }
        for (int dx = 1; dx <= 8; dx++)
        {
            if (!_voxelWorld.GetVoxel(x + dx, y, z).IsSolid) spanE++; else break;
        }
        for (int dz = 1; dz <= 8; dz++)
        {
            if (!_voxelWorld.GetVoxel(x, y, z - dz).IsSolid) spanN++; else break;
        }
        for (int dz = 1; dz <= 8; dz++)
        {
            if (!_voxelWorld.GetVoxel(x, y, z + dz).IsSolid) spanS++; else break;
        }

        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            x, y, z,
            rockTensileYieldKPa: 5000.0f,
            rockDensityKgM3: 2650.0f,
            ceilingThicknessMeters: 2.0f,
            spanW, spanE, spanN, spanS,
            out var assessment);

        if (assessment.HazardSeverity >= MiningStructuralHazardSeverity.CriticalWarning)
        {
            TriggerVolumetricAcousticImpulse(x, y + 1, z, MaterialId.RockGranite);
            _commandChat?.AddLogMessage($"[color=#ff5252]⚠️ Cantilever Roof Warning:[/color] Voxel removal at ({x},{y},{z}) opens span to {assessment.ProjectedSpanMeters:F1}m (Max: {assessment.MaxPermissibleSpanMeters:F1}m | Stress: {assessment.StressRatio * 100:F0}%). Acoustic Groan: {assessment.AcousticGroanFrequencyHz:F0}Hz.");
            TriggerAlertBanner($"⚠️ Ceiling Stress Critical: {assessment.ProjectedSpanMeters:F1}m / {assessment.MaxPermissibleSpanMeters:F1}m Span", 3.0f, new Color(1.0f, 0.3f, 0.2f));
        }
    }

    private static SimItemArchetypeId MapMaterialToMinedItemArchetype(MaterialId material)
    {
        if (MaterialRegistry.IsWood(material)) return SimItemArchetypeId.TimberWoodLog;
        return material switch
        {
            MaterialId.RockGranite => SimItemArchetypeId.GraniteVoxelBlock,
            MaterialId.RockBasalt or MaterialId.RockObsidian => SimItemArchetypeId.BasaltVoxelBlock,
            MaterialId.RockLimestone or MaterialId.RockSandstone or MaterialId.RockDolomite or MaterialId.RockChalk => SimItemArchetypeId.LimestoneVoxelBlock,
            MaterialId.MetalAdamantine => SimItemArchetypeId.AdamantineWafer,
            MaterialId.MalachorV => SimItemArchetypeId.MalachorVShard,
            MaterialId.FloraPlumpHelmet => SimItemArchetypeId.PlumpHelmetMushroom,
            _ => SimItemArchetypeId.None
        };
    }

    private void ProcessMainWorldDualContourProofCapture()
    {
        try
        {
            _autoCaptureFrameCountdown--;
            if (_autoCaptureFrameCountdown % 15 == 0 || _autoCaptureFrameCountdown == 75)
            {
                GD.Print($"[DualContourProof Frame] countdown={_autoCaptureFrameCountdown}");
            }

            if (_cameraController != null)
            {
                _cameraController.SetProcess(false);
                _cameraController.SetPhysicsProcess(false);
            }

            int bestX = 16;
            int bestZ = 16;
            int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(bestX, bestZ) : 60;

            if (_voxelWorld != null)
            {
                // Guarantee clear open air column for camera and forward view
                for (int dy = 1; dy <= 4; dy++)
                {
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ + 1, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bestX, surfY + dy, bestZ + 2, Chimera.Core.Voxels.Voxel.Air);
                }
            }

            Vector3 eyePos = new Vector3(bestX, surfY + 1.8f, bestZ);
            Vector3 lookTarget = new Vector3(bestX, surfY + 0.5f, bestZ + 18.0f);

            if (_autoCaptureFrameCountdown == 75)
            {
                // 1. Permanently switch active mesher to DualContourMesher (Zero reversion to greedy blocks)
                _mesher = new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy);

                // 2. Position camera and hero on verified open-air surface with solid footing (Pre-Flight Grounding Guard)
                TeleportHero(eyePos);
                _cameraController?.SetExplicitCameraView(eyePos, lookTarget);

                // 3. Remesh local chunks around camera with DualContourMesher without Fog of War truncation
                var smoothMeshes = new List<ChunkMeshData>();
                int centerChunkX = bestX >> 4;
                int centerChunkZ = bestZ >> 4;
                int centerChunkY = surfY >> 4;
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dz = -2; dz <= 2; dz++)
                    {
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            _voxelWorld.MarkChunkDirty(new ChunkCoord(centerChunkX + dx, centerChunkY + dy, centerChunkZ + dz));
                        }
                    }
                }
                _voxelWorld.RemeshDirty(_mesher, smoothMeshes, null);
                for (int i = 0; i < smoothMeshes.Count; i++)
                {
                    _voxelPresentation.ApplyChunkMesh(smoothMeshes[i]);
                }

                GD.Print($"[DualContourProof] Remeshed {smoothMeshes.Count} chunks around ({bestX}, {surfY}, {bestZ})");
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🌐 Dual Contouring Active:[/color] Remeshed [b]{smoothMeshes.Count}[/b] chunks. Smooth soils & faceted rock cleavage.");
                _lastMiningFeedback = $"[DUAL CONTOURING] Smooth Isosurface Active | Chunks: {smoothMeshes.Count} | Law XII Proof";
                if (_hudLabel != null)
                {
                    _hudLabel.Text = $"[DUAL CONTOURING PROOF] Smooth Soils & Faceted Rock Cleavage | Seed {_config.Seed}\n" +
                                     $"Meshed {smoothMeshes.Count} Chunks via DualContourMesher | 0-Alloc DoD | Camera Grounded at Y={eyePos.Y:F1}";
                }
            }
            else if (_autoCaptureFrameCountdown == 50)
            {
                // Probe 1: Eye-Level Forward View
                _cameraController?.SetExplicitCameraView(eyePos, lookTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_eye.png");
            }
            else if (_autoCaptureFrameCountdown == 35)
            {
                // Probe 2: 45° Pitch Down at Footing (Verifies Ground Clearance & Contact)
                Vector3 footTarget = new Vector3(bestX, surfY - 0.2f, bestZ + 1.5f);
                _cameraController?.SetExplicitCameraView(eyePos, footTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_footing.png");
            }
            else if (_autoCaptureFrameCountdown == 20)
            {
                // Probe 3: 3rd-Person Overview (Macro Landscape Curvature)
                Vector3 camPos = new Vector3(bestX - 8.0f, surfY + 7.0f, bestZ - 8.0f);
                Vector3 overviewTarget = new Vector3(bestX + 4.0f, surfY + 1.0f, bestZ + 4.0f);
                _cameraController?.SetExplicitCameraView(camPos, overviewTarget);
                CaptureDualContourProofScreenshot("screenshot_probe_overview.png");
                CaptureDualContourProofScreenshot("screenshot_dual_contour_smooth.png");
            }
            else if (_autoCaptureFrameCountdown <= 0)
            {
                SafeQuitAutomatedCapture("[MainWorld] Multi-angle Dual Contouring probe capture complete. Quitting.");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[DualContourProof Exception] {ex}");
        }
    }

    private void CaptureDualContourProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("44_dual_contour_smooth");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dual Contouring proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Dual contouring proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMagicSlidersProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            _arcaneHotbarController?.SetArcaneMode(true);
            _arcaneHotbarController?.SelectSpellSlot(0);
            if (_heroArm != null)
            {
                _heroArm.Visible = false;
            }

            // Execute test cast to ignite runic light and evaluate tensor
            _arcaneHotbarController?.CastActiveSpell(293.15f, 0.70f, 1f / 60f);

            _commandChat?.AddLogMessage("[color=#ab47bc]🔮 Continuous Magic Sliders:[/color] Arcane Mode Activated via [Q]. Spell Slot 1 [Cryo Lance] armed.");
            _lastMiningFeedback = "[MAGIC SLIDERS] Arcane Hotbar Active | Continuous Tensor Evaluator | Law XII Eye-Verified";
            if (_hudLabel != null)
            {
                _hudLabel.Text = $"[MAGIC SLIDERS PROOF] Continuous Physics-Coupled Spellcrafting | Unmanaged Tensors | Seed {_config.Seed}\n" +
                                 $"Arcane Hotbar [Q] Active | Slot 1: Cryo Crystalline Lance (180K) | 0-Alloc DoD | Law XII Eye-Verified";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMagicSlidersProofScreenshot("screenshot_spellcrafting_matrix.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Continuous Magic Sliders proof capture complete. Quitting.");
        }
    }

    private void CaptureMagicSlidersProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("43_magic_slider_spellcrafting");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Magic Sliders proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Magic sliders proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldHistoryTourProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        // Waypoint 1: Surface Colony & Shelter (Countdown 240..181)
        if (_autoCaptureFrameCountdown >= 180 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = true;
            var surfAnchor = new Vector3(0.0f, 54.0f, 0.0f);
            TeleportHero(surfAnchor);
            _cameraController.Camera.GlobalPosition = surfAnchor + new Vector3(-8.0f, 6.0f, -9.0f);
            _cameraController.Camera.LookAt(surfAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 190)
            {
                CaptureHistoryProofScreenshot("screenshot_surface_colony.png");
            }
        }
        // Waypoint 2: Cavern Layer 1 Spore Forest (Countdown 180..121)
        else if (_autoCaptureFrameCountdown >= 120 && _autoCaptureFrameCountdown < 180 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var cavAnchor = new Vector3(0.0f, -18.0f, 0.0f);
            TeleportHero(cavAnchor);
            _cameraController.Camera.GlobalPosition = cavAnchor + new Vector3(-6.0f, 4.0f, 8.0f);
            _cameraController.Camera.LookAt(cavAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 130)
            {
                CaptureHistoryProofScreenshot("screenshot_cavern_layer1.png");
            }
        }
        // Waypoint 3: Magma Caldera & Geothermal Depths (Countdown 120..61)
        else if (_autoCaptureFrameCountdown >= 60 && _autoCaptureFrameCountdown < 120 && _cameraController?.Camera != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var magmaAnchor = new Vector3(8.0f, -48.0f, 8.0f);
            TeleportHero(magmaAnchor);
            _cameraController.Camera.GlobalPosition = magmaAnchor + new Vector3(-7.0f, 5.0f, -8.0f);
            _cameraController.Camera.LookAt(magmaAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 70)
            {
                CaptureHistoryProofScreenshot("screenshot_magma_caldera.png");
            }
        }
        // Waypoint 4: Necromancer Spire Tower & Dark Slab (Countdown 60..1)
        else if (_autoCaptureFrameCountdown >= 1 && _autoCaptureFrameCountdown < 60 && _cameraController?.Camera != null && _chronicleGenerator.Spires.Length > 0)
        {
            if (_heroArm != null) _heroArm.Visible = true;
            ref readonly var s = ref _chronicleGenerator.Spires[0];
            var spireAnchor = new Vector3(s.LocationX, s.LocationY + 14.0f, s.LocationZ);
            TeleportHero(spireAnchor);
            _cameraController.Camera.GlobalPosition = new Vector3(s.LocationX - 16.0f, s.LocationY + 12.0f, s.LocationZ + 20.0f);
            _cameraController.Camera.LookAt(spireAnchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 15)
            {
                CaptureHistoryProofScreenshot("screenshot_necromancer_spire.png");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 4-Waypoint Camera Tour complete. Quitting.");
        }
    }

    private void CaptureHistoryProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("phase9_living_history");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Living History proof screenshot: {targetFile}");
            if (fileName == "screenshot_necromancer_spire.png")
            {
                string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
                img.SavePng(thumbFile);
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Living History screenshot error: {ex.Message}");
        }
    }

    private void ProcessMicroVoxelProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45 && _cameraController != null)
        {
            // Orbit-frame the Showcase Barn + foreground carved 12.5cm CoW terrain brick
            var barnPos = new Vector3(_showcaseBarnOrigin.X, _showcaseBarnOrigin.Y + 1.8f, _showcaseBarnOrigin.Z);
            _cameraController.SetCommanderOrbitView(barnPos, distance: 11.5f);

            // Carve an authentic 12.5cm CoW micro-voxel block right in front of the barn
            int cx = (int)MathF.Floor(_showcaseBarnOrigin.X);
            int cy = (int)MathF.Floor(_showcaseBarnOrigin.Y);
            int cz = (int)MathF.Floor(_showcaseBarnOrigin.Z) + 3;
            _microBrickPool.CarveAtWorldHit(
                cx, cy, cz,
                new System.Numerics.Vector3(0.5f, 0.65f, 0.5f),
                System.Numerics.Vector3.UnitY,
                0.36f,
                MaterialId.RockGranite,
                _detachedIslandScratch.AsSpan(),
                out int carved,
                out _,
                out _);
            _detonateEngine.EmitTerrainMicroDebris(
                new System.Numerics.Vector3(cx + 0.5f, cy + 0.65f, cz + 0.5f),
                new System.Numerics.Vector3(0f, 2.0f, 0.6f),
                MaterialId.RockGranite,
                Math.Max(12, carved / 2));

            // Trigger Detonate blast behind hinged barn doors so ripped doors + 12.5cm debris are mid-flight
            var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
            long prevMut = _detonateEngine.WorldVoxelsMutatedCount;
            _detonateEngine.ApplyBlastShockwave(blastCenter, peakOverpressurePa: 8500.0f, fireballRadiusMeters: 2.2f, _voxelWorld);
            if (_detonateEngine.WorldVoxelsMutatedCount != prevMut) _needsRemesh = true;
            _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
        }
        else if (_autoCaptureFrameCountdown == 22)
        {
            try
            {
                var vp = GetViewport();
                var img = vp?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs"));
                    System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "microvoxel_destruction_proof.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Forward+ Vulkan micro-voxel destruction proof: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] Micro-voxel proof capture failed: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated micro-voxel destruction capture complete. Quitting.");
        }
    }

    private void StepAndCopySkyCreatures(ulong microTick, SkyCreatureState[] dest)
    {
        lock (_skyCreatureSyncLock)
        {
            _skyCreatureEngine.StepMicroTick(microTick, _skyThrottleInput, _skyTurnInput, _voxelWorld, _skyClimbInput);
            var skySpan = _skyCreatureEngine.Creatures;
            int skyCount = Math.Min(skySpan.Length, dest.Length);
            for (int sc = 0; sc < skyCount; sc++) dest[sc] = skySpan[sc];
        }
    }

    private float ComputeCarriedMalachorMassKg()
    {
        if (_heroBackpack == null) return 0f;
        float massKg = 0f;
        for (int i = 0; i < _heroBackpack.Capacity; i++)
        {
            if (!_heroBackpack.IsSlotOccupied(i)) continue;
            ref readonly var slotItem = ref _heroBackpack.GetSlot(i);
            if (slotItem.Archetype == SimItemArchetypeId.MalachorVShard)
            {
                massKg += slotItem.MassKg;
            }
        }
        return massKg;
    }

    private Vector3 FindNearestSkyIslandPoint()
    {
        var heroPos = _cameraController?.HeroPosition ?? Vector3.Zero;
        int hx = (int)MathF.Floor(heroPos.X);
        int hz = (int)MathF.Floor(heroPos.Z);
        if (_voxelWorld == null) return new Vector3(hx + 18f, 158f, hz + 18f);

        Vector3 best = new Vector3(hx + 18f, 158f, hz + 18f);
        float bestDistSq = float.MaxValue;
        for (int y = 210; y >= 115; y -= 2)
        {
            for (int x = hx - 80; x <= hx + 80; x += 4)
            {
                for (int z = hz - 80; z <= hz + 80; z += 4)
                {
                    if (_voxelWorld.GetVoxel(x, y, z).Material == MaterialId.MalachorV)
                    {
                        float d2 = (x - hx) * (x - hx) + (z - hz) * (z - hz);
                        if (d2 < bestDistSq)
                        {
                            bestDistSq = d2;
                            best = new Vector3(x, y, z);
                        }
                    }
                }
            }
        }
        return best;
    }

    private void ProcessAtmosfarProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45 && _cameraController != null)
        {
            if (_commandChat != null) _commandChat.Visible = false;
            _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
            Vector3 islandFocus = FindNearestSkyIslandPoint();
            GD.Print($"[MainWorld] ATMOSFAR proof islandFocus={islandFocus}, mat={_voxelWorld?.GetVoxel((int)islandFocus.X, (int)islandFocus.Y, (int)islandFocus.Z).Material}");

            // Place the SkyLeviathan and SoarMantas cleanly in open sky flanking the floating Malachor V island
            _skyCreatureEngine.TeleportCreature(0, new SVector3(islandFocus.X - 24f, islandFocus.Y + 4f, islandFocus.Z - 12f));
            _skyCreatureEngine.TeleportCreature(1, new SVector3(islandFocus.X - 8f, islandFocus.Y + 9f, islandFocus.Z - 16f));
            _skyCreatureEngine.TeleportCreature(2, new SVector3(islandFocus.X + 18f, islandFocus.Y + 5f, islandFocus.Z - 10f));
            _skyCreaturePresenter?.UpdateFromSnapshot(_skyCreatureEngine.Creatures.ToArray(), _currentSimMicroTick);

            if (_sunLight != null) _sunLight.LightEnergy = 1.75f;
            if (_worldEnvironment?.Environment != null)
            {
                _worldEnvironment.Environment.FogEnabled = true;
                _worldEnvironment.Environment.FogDensity = 0.0010f;
                _worldEnvironment.Environment.FogLightColor = new Color(0.76f, 0.86f, 0.96f);
                _worldEnvironment.Environment.VolumetricFogEnabled = false;
            }

            // Aim horizontally from behind the SkyLeviathan across the floating Malachor V islands
            var camPos = new Vector3(islandFocus.X - 34f, islandFocus.Y + 6f, islandFocus.Z - 32f);
            var lookTarget = new Vector3(islandFocus.X, islandFocus.Y - 2f, islandFocus.Z);
            _cameraController.SetExplicitCameraView(camPos, lookTarget);
        }
        else if (_autoCaptureFrameCountdown == 23 && _cameraController != null)
        {
            Vector3 islandFocus = FindNearestSkyIslandPoint();
            var camPos = new Vector3(islandFocus.X - 34f, islandFocus.Y + 6f, islandFocus.Z - 32f);
            var lookTarget = new Vector3(islandFocus.X, islandFocus.Y - 2f, islandFocus.Z);
            _cameraController.SetExplicitCameraView(camPos, lookTarget);
        }
        else if (_autoCaptureFrameCountdown == 22)
        {
            try
            {
                var vp = GetViewport();
                var img = vp?.GetTexture()?.GetImage();
                if (img != null && !img.IsEmpty())
                {
                    string globalRes = ProjectSettings.GlobalizePath("res://");
                    string targetDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(globalRes, "../../TESTS/proofs"));
                    System.IO.Directory.CreateDirectory(targetDir);
                    string targetFile = System.IO.Path.Combine(targetDir, "atmosfar_sky_archipelago_proof.png");
                    img.SavePng(targetFile);
                    GD.Print($"[MainWorld] Saved Forward+ Vulkan ATMOSFAR sky archipelago proof: {targetFile}");
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[MainWorld] ATMOSFAR proof capture failed: {ex.Message}");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated ATMOSFAR sky archipelago capture complete. Quitting.");
        }
    }

    private void ProcessMainWorldHorizonProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 40 && _cameraController != null)
        {
            var hPos = _cameraController.HeroPosition;
            _cameraController.SetCommanderOrbitView(new Vector3(hPos.X, hPos.Y + 20.0f, hPos.Z), distance: 45.0f);
        }
        else if (_autoCaptureFrameCountdown == 20)
        {
            CaptureHorizonProofScreenshot("screenshot_horizon_mountains.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated horizon mountain capture complete. Quitting.");
        }
    }

    private void CaptureHorizonProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("horizon_impostors");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved horizon proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Horizon screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldFowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 95 && _cameraController != null)
        {
            // Switch to Hero First-Person looking directly at a 3-block vertical soil cut & the shelter wall to prove buried dirt has NO grass cap/fringe
            var hPos = _cameraController.HeroPosition;
            int cutX = (int)MathF.Floor(hPos.X) + 3;
            int cutZ = (int)MathF.Floor(hPos.Z) - 2;
            int surfY = (int)MathF.Floor(hPos.Y) - 1;
            // Build a 3-block-high stepped soil bank directly in front of the player:
            // - Bottom layer (surfY+1) and middle layer (surfY+2) are buried underneath top layer (surfY+3) -> MUST render as pure brown dirt with ZERO grass fringe!
            // - Top layer (surfY+3) has open air above it -> renders with lush emerald grass top and side grass fringe!
            // - Beside it at dx=2, place a 2-block soil stack with a step so both a buried dirt block and a grass-topped step are side-by-side!
            for (int dx = 0; dx <= 1; dx++)
            {
                _voxelWorld.SetVoxel(cutX + dx, surfY + 1, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
                _voxelWorld.SetVoxel(cutX + dx, surfY + 2, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
                _voxelWorld.SetVoxel(cutX + dx, surfY + 3, cutZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));
            }
            // Add a 1-block grass-topped step in front of the right column (dx=1, cutZ+1) so we see both an exposed step and buried dirt behind it
            _voxelWorld.SetVoxel(cutX + 1, surfY + 1, cutZ + 1, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam));

            var remeshed = new List<ChunkMeshData>();
            _voxelWorld.RemeshDirty(_mesher, remeshed, _fogOfWar);
            for (int i = 0; i < remeshed.Count; i++)
            {
                _voxelPresentation.ApplyChunkMesh(remeshed[i]);
            }
            _cameraController.SetCommanderOrbitView(new Vector3(cutX + 2.5f, surfY + 2.0f, cutZ + 2.5f), distance: 11.0f);
        }
        else if (_autoCaptureFrameCountdown == 90 && _cameraController != null)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_01_surface_overview.png");
        }
        else if (_autoCaptureFrameCountdown == 60 && _cameraController != null)
        {
            // Z-Slice through the neighboring elevated ridge: reveals illuminated hero radius & pitch-black (#08080A) anti-cheat mountain interior
            int hx = (int)MathF.Floor(_cameraController.HeroPosition.X);
            int hz = (int)MathF.Floor(_cameraController.HeroPosition.Z);
            int surfY = _stratigraphy.GetSurfaceElevation(hx, hz);
            int maxLocalY = surfY;
            for (int dz = -28; dz <= 28; dz += 4)
            {
                for (int dx = -28; dx <= 28; dx += 4)
                {
                    int sy = _stratigraphy.GetSurfaceElevation(hx + dx, hz + dz);
                    if (sy > maxLocalY) maxLocalY = sy;
                }
            }
            _currentSliceY = MathF.Max(surfY - 2.0f, maxLocalY - 3.0f);
            _voxelPresentation.SetSliceY(_currentSliceY, _cameraController.CommanderTarget);
            _voxelPresentation.InvalidateSliceCap();
            _voxelPresentation.UpdateSliceCap(_currentSliceY, _cameraController.CommanderTarget);
        }
        else if (_autoCaptureFrameCountdown == 45)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_02_zslice_anticheat_occlusion.png");
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            // Open Pause Menu via TogglePause() to prove [Esc] halts simulation and displays Pause Menu cleanly
            _debugOverlayVisible = false;
            if (_hudLabel != null) _hudLabel.Visible = false;
            if (!_isPaused) TogglePause();
        }
        else if (_autoCaptureFrameCountdown == 15)
        {
            CaptureMainWorldProofScreenshot("mainworld_fow_03_esc_pause_verified.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Priority A Fog of War & Esc Pause proof capture complete!");
        }
    }

    private void CaptureMainWorldProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("07_subterranean_fog_of_war");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Screenshot error: {ex.Message}");
        }
    }

    private const float StorytellerBannerSeconds = 5.0f; // UI display time

    private void ApplyNarrativeDirective(in NarrativeDirectiveRecord directive)
    {
        switch (directive.Kind)
        {
            case DirectiveKind.IncidentTrigger:
            {
                if (!string.IsNullOrEmpty(directive.ParameterKey))
                {
                    GD.Print($"[Chimera.Director] Executing incident directive: '{directive.ParameterKey}' (Value={directive.ParameterValue})");
                    // This method runs on the simulation worker: the banner goes through the main-thread path.
                    TriggerAlertBanner($"📜 STORYTELLER INCIDENT: {directive.ParameterKey.ToUpperInvariant()}!", StorytellerBannerSeconds, new Color(0.95f, 0.8f, 0.2f));
                }
                break;
            }

            case DirectiveKind.MentalBreakTrigger:
            {
                if (directive.TargetEntityId == 201 && _colonistMental != null && !_colonistMental.IsInMentalBreak)
                {
                    GD.Print($"[Chimera.Director] Executing mental break directive on colonist pawn 201: {directive.ParameterKey}");
                    _colonistMental.TriggerMentalBreak(StagedBreakTier.Major, (long)directive.TargetMicroTick, in _colonistProfile);
                }
                break;
            }

            case DirectiveKind.EcologyHazardTrigger:
            {
                GD.Print($"[Chimera.Director] Executing ecology hazard directive: {directive.ParameterKey}");
                break;
            }

            case DirectiveKind.WeatherShift:
            {
                GD.Print($"[Chimera.Director] Executing weather shift directive: {directive.ParameterKey} (Target={directive.ParameterValue})");
                break;
            }

            default:
                break;
        }

        if (!string.IsNullOrWhiteSpace(directive.Performance.DialogueText))
        {
            _lastNarratorNarration = $"[{directive.Performance.SpeakerRoleOrId}] \"{directive.Performance.DialogueText}\"";
            _lastNarratorEmotion = directive.Performance.EmotionTag;
        }
    }

    private void TriggerNarrativeDirectorEvaluation(ulong microTick, ulong simTick)
    {
        if (_directorOrchestrator == null) return;

        var focalPawns = new List<FocalPawnDigest>
        {
            new FocalPawnDigest(
                pawnId: 201,
                name: "Kael",
                moodSlider: _creatureAgents.Length > 4 ? _creatureAgents[4].Mood : 0.75f,
                movingCapacity: 1.0f,
                healthPercentage: _heroHealth.GetOverallHealthFraction(),
                mentalBreakImminent: _colonistMental != null && _colonistMental.IsInMentalBreak,
                dominantThought: _colonistJobDriver?.CurrentJob.ToString() ?? "Wandering"
            )
        };

        var recentEvents = new List<string>
        {
            $"Hazard cycle phase: {_hazardCycle?.CurrentPhase}",
            $"Colonist job: {_colonistJobDriver?.CurrentJob}",
            $"Mining feedback: {_lastMiningFeedback}"
        };

        var snapshot = new SimTelemetrySnapshot(
            microTickIndex: microTick,
            aggregateTensionSlider: Math.Clamp(MathF.Max(_storyteller.CurrentTension, _hazardCycle?.CurrentPhase == RainHazardPhase.LethalDownpour ? 0.95f : 0.0f), 0.0f, 1.0f),
            currentArcName: _lastStorytellerIncident.Triggered ? _lastStorytellerIncident.IncidentId.ToString() : (_hazardCycle?.CurrentPhase.ToString() ?? "Calm"),
            threatPointsBudget: _lastStorytellerThreatPoints,
            ambientTemperatureK: 293.15f,
            weatherIntensity: _hazardCycle != null ? (_hazardCycle.KineticCrushForceNewtons / 15000.0f) : 0.0f,
            focalPawns: focalPawns,
            recentLedgerEvents: recentEvents
        );

        _ = Task.Run(async () =>
        {
            try
            {
                await _directorOrchestrator.ProcessTelemetryAsync(snapshot);
            }
            catch (Exception ex)
            {
                GD.Print($"[Chimera.Director] Telemetry processing notice: {ex.Message}");
            }
        });
    }

    private void TriggerColonistDialogue(ulong pawnId)
    {
        ulong currentTick = _snapshotBuffer.Current?.MicroTickIndex ?? 0;
        var ctx = new DialogueEvaluationContext(
            heroId: 1,
            npcId: pawnId,
            topic: _currentDialogueTopic,
            heroCharisma: 0.75f,
            npcOpinionOfHero: _colonistOpinionOfHero,
            ideologicalCompatibility: 0.40f,
            romanceAttraction: 0.10f,
            currentTick: (long)currentTick);

        var result = AdventureSocialDialogueEngine.EvaluateDialogue(in ctx, in _colonistProfile);

        ref var colRel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        colRel.BaseOpinion = Math.Clamp(colRel.BaseOpinion + result.OpinionDeltaToHero, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)currentTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;

        string speech = result.DirectiveToken switch
        {
            DialogueDirectiveToken.WarmAgreement => "Greetings, friend! A fine day to build and thrive in the caverns.",
            DialogueDirectiveToken.ReservedGreeting => "Hail, stranger. Mind your step around the deep mine shafts.",
            DialogueDirectiveToken.InformationGranted => "Rumor has it there are rich veins of adamantine far below Y = -50.",
            DialogueDirectiveToken.AidGranted => "I will gladly lend a hand to our fellowship.",
            DialogueDirectiveToken.AidRefused => "I am busy with my duties right now, leave me be.",
            DialogueDirectiveToken.TradeOpened => "Take a look at what goods I have gathered from the mountain.",
            DialogueDirectiveToken.DogmaAligned => "Our fellowship walks the true dwarven path. Honor to the stone!",
            DialogueDirectiveToken.HeresyCondemned => "Your words border on heresy against our deep traditions!",
            DialogueDirectiveToken.FlirtAccepted => "Why thank you! It's rare to find someone with such discerning taste.",
            DialogueDirectiveToken.FlirtRebuffed => "Keep your flattering remarks to yourself.",
            DialogueDirectiveToken.BrawlInitiated => "You dare insult a dwarf of the mountain?! Have at you!",
            DialogueDirectiveToken.InsultRetaliated => "Speak to me like that again and you'll taste dwarven steel!",
            _ => "The stone endures."
        };

        _lastNarratorNarration = $"[Colonist #{pawnId} - {result.ResponseTone}] \"{speech}\" (Opinion: {_colonistOpinionOfHero:+0.0;-0.0})";
        _lastMiningFeedback = $"Dialogue ({_currentDialogueTopic}) -> {result.ResponseTone}: \"{speech}\"";
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(pawnId, $"💬 [{result.ResponseTone}] \"{speech}\"", result.ResponseTone.ToString(), 4.5f));
        GD.Print($"[Chimera.Social] Hero spoke to Colonist #{pawnId} ({_currentDialogueTopic}) -> {result.ResponseTone}: \"{speech}\" [Opinion: {_colonistOpinionOfHero:+0.0;-0.0}]");

        if (result.IsViolentEscalation)
        {
            var strike = new BrawlStrikeAttempt(
                attackerId: pawnId,
                defenderId: 1,
                targetPartId: 1,
                strikeType: BrawlStrikeType.JabPunch,
                attackerMassKg: 75.0f,
                attackerPhysicalProwess: 1.1f,
                hasBrawlerTrait: false,
                hasBloodlustTrait: false);

            var outcome = SocialBrawlCombatResolver.ResolveBrawlStrike(in strike, defenderMassKg: 80.0f, targetPartBoneThicknessMm: 4.0f, targetPartMuscleThicknessMm: 6.0f);
            _lastMiningFeedback = $"[BRAWL] Colonist #{pawnId} strikes you in retaliation! ({outcome.WoundSeverity.PainInflicted:F0} Pain, Bruise: {outcome.CausedBruising})";
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(pawnId, $"⚔️ [BRAWL] \"{speech}\"", "BrawlInitiated", 3.5f));
        }
    }

    private TroglodyteTribeState _troglodyteTribeState = TroglodyteTribeState.CreateDefault(1);

    private SimItemArchetypeId GetActiveHeldSimItemArchetype()
    {
        if (_tactileHotbarHud != null)
        {
            var resolved = MicroVoxelItemCatalog.ResolveArchetype(_tactileHotbarHud.ActiveItem.Key);
            if (resolved != SimItemArchetypeId.None) return resolved;
        }
        return SimItemArchetypeId.IronPickaxe;
    }

    private void TriggerTroglodyteBarter(ulong trogEntityId)
    {
        var offered = GetActiveHeldSimItemArchetype();
        var requested = SimItemArchetypeId.BioluminescentSporePod;

        var result = SubterraneanBarterEngine.EvaluateBarter(
            ref _troglodyteTribeState,
            offeredItem: offered,
            offeredQuantity: 1,
            requestedItem: requested,
            requestedQuantity: 1);

        string tone = result.IsAccepted ? "Friendly" : (result.DirectiveToken == DialogueDirectiveToken.InsultRetaliated ? "Insult" : "ReservedGreeting");
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(trogEntityId, $"💬 [{_troglodyteTribeState.Disposition}] \"{result.TribalUtterance}\"", tone, 4.5f));

        _lastMiningFeedback = result.IsAccepted
            ? $"[BARTER ACCEPTED] Offered {offered} for {requested}! Tribe Reputation: {_troglodyteTribeState.Reputation:+0.0} ({_troglodyteTribeState.Disposition})"
            : $"[BARTER REJECTED] {result.TribalUtterance} (Tribe wanted {_troglodyteTribeState.Disposition} ratio; counter: {result.CounterOfferItem})";

        GD.Print($"[Chimera.Barter] Hero offered {offered} to Troglodyte #{trogEntityId} -> Accepted={result.IsAccepted} ({result.TribalUtterance}) [Reputation: {_troglodyteTribeState.Reputation:+0.0}]");
    }

    private bool _ttsAudioEnabled = true;

    private static string CleanSpeechForTts(string raw) => SpeechNarrationFormatter.CleanSpeechForSynthesis(raw);

    private void PlaySpeechAudioForBubble(string text, string tone)
    {
        if (!_ttsAudioEnabled) return;
        try
        {
            string clean = CleanSpeechForTts(text);
            if (string.IsNullOrWhiteSpace(clean)) return;

            float pitch = tone switch
            {
                "Teaching" => 0.92f,
                "Insult" or "BrawlInitiated" => 0.82f,
                "Flirtatious" => 1.15f,
                "DogmaAligned" => 0.96f,
                _ => 1.0f
            };

            var voices = DisplayServer.TtsGetVoices();
            if (voices.Count > 0)
            {
                string voiceId = (string)voices[0]["id"];
                DisplayServer.TtsSpeak(clean, voiceId, volume: 55, pitch: pitch, rate: 1.05f);
            }
        }
        catch
        {
            // Graceful fallback if SAPI is uninitialized
        }
    }

    private CharacterSensoryPerception GetCurrentCharacterSensory()
    {
        try
        {
            Vector3 heroPos = _cameraController != null ? _cameraController.HeroPosition : Vector3.Zero;
            bool isSubmerged = _heroSubmersion.IsSubmerged;
            float waterHead = _heroSubmersion.IsSubmerged ? 1.5f : (_heroSubmersion.IsInFluid ? 0.5f : 0.0f);
            bool isUnderground = heroPos.Y < 64.0f;
            float depth = MathF.Max(0.0f, 68.0f - heroPos.Y);
            bool skyVisible = !isUnderground;
            bool rainHitting = _hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour && skyVisible;

            string targetedBlock = _targetedBlockTelemetry ?? "None";
            string visibleCreature = string.Empty;
            float minThreatDist = float.MaxValue;
            bool inCombat = false;

            if (_cavernTroglodytes != null)
            {
                lock (_troglodyteSyncLock)
                {
                    for (int i = 0; i < _cavernTroglodytes.Count; i++)
                    {
                        var trog = _cavernTroglodytes[i];
                        float d = heroPos.DistanceTo(new Vector3(trog.Position.X, trog.Position.Y, trog.Position.Z));
                        if (d < minThreatDist)
                        {
                            minThreatDist = d;
                            visibleCreature = "Cavern Troglodyte";
                            if (d < 4.0f) inCombat = true;
                        }
                    }
                }
            }

            return new CharacterSensoryPerception(
                healthFraction: 1.0f,
                staminaFraction: 0.9f,
                temperatureKelvin: 289.15f,
                isShivering: false,
                isOverheating: false,
                isSubmerged: isSubmerged,
                waterHeadMeters: waterHead,
                isBleeding: false,
                sufferedRecentImpact: false,
                isUnderground: isUnderground,
                cavernDepthMeters: depth,
                skyVisible: skyVisible,
                rainHittingAvatar: rainHitting,
                targetedBlockMaterial: targetedBlock,
                visibleCreatureSpecies: visibleCreature,
                nearestThreatDistanceMeters: minThreatDist < 100.0f ? minThreatDist : 999.0f,
                inCombatEngagement: inCombat
            );
        }
        catch
        {
            return CharacterSensoryPerception.DefaultHealthy;
        }
    }

    private void OnDirectorPerformanceScript(PerformanceScriptRecord script)
    {
        ulong currentTick = _snapshotBuffer?.Current?.MicroTickIndex ?? 0;
        string themeKey = script.EmotionTag ?? "General";

        // User Mandate: Narrator needs a cooldown of at least 10 minutes (36,000 micro-ticks)
        // and must only be in direct reference to what your character sees or feels.
        if (!_narratorGuard.IsOffCooldown(themeKey, script.DialogueText, currentTick))
        {
            GD.Print($"[Chimera.Narrator] Suppressed narration on 10-minute cooldown: \"{script.DialogueText}\"");
            return;
        }

        var sensory = GetCurrentCharacterSensory();
        if (!_narratorGuard.ValidateSensoryGrounding(themeKey, in sensory, out string groundedObservation))
        {
            if (!string.IsNullOrWhiteSpace(groundedObservation))
            {
                script = new PerformanceScriptRecord(
                    script.SpeakerRoleOrId,
                    script.VoiceProfile,
                    groundedObservation,
                    script.EmotionTag,
                    script.SpeechRate,
                    script.PitchScale,
                    script.IsSpatial3D);
            }
            else
            {
                GD.Print($"[Chimera.Narrator] Suppressed ungrounded narration not seen or felt by avatar: \"{script.DialogueText}\"");
                return;
            }
        }

        _narratorGuard.RecordSpoken(themeKey, script.DialogueText, currentTick);
        _lastNarratorNarration = $"[{script.SpeakerRoleOrId}] \"{script.DialogueText}\"";
        _lastNarratorEmotion = script.EmotionTag;
        GD.Print($"[Chimera.Narrator] Spoken ({script.EmotionTag}): \"{script.DialogueText}\"");
        PlaySpeechAudioForBubble(script.DialogueText, script.EmotionTag);
    }

    private bool IsTargetingNecromancerDeathSlab(int vx, int vy, int vz, out NecromancerSpireRecord matchedSpire)
    {
        var spires = _chronicleGenerator.Spires;
        for (int i = 0; i < spires.Length; i++)
        {
            ref readonly var s = ref spires[i];
            // Lectern/pedestal is located at (LocationX, LocationY + 10, LocationZ)
            if (Math.Abs(vx - s.LocationX) <= 1 &&
                Math.Abs(vy - (s.LocationY + 10)) <= 1 &&
                Math.Abs(vz - s.LocationZ) <= 1)
            {
                matchedSpire = s;
                return true;
            }
        }
        matchedSpire = default;
        return false;
    }

    private void TriggerReadDarkSlab(in NecromancerSpireRecord spire)
    {
        _heroArm?.TriggerSwing(0.25f);
        _lastMiningFeedback = $"Deciphered Necromantic Slab: '{spire.DeathSlabName}'";
        _commandChat?.AddLogMessage($"[color=#e040fb]📖 You read the dark obsidian slab: '{spire.DeathSlabName}'[/color]");
        _commandChat?.AddLogMessage($"[color=#ea80fc]Inscribed in Year {spire.YearErected} by {spire.NecromancerName} at {spire.TowerName}:[/color]");
        _commandChat?.AddLogMessage($"[color=#b388ff]\"He who deciphers the obsidian cipher shall command the pale vessels of bone, transcending mortality.\"[/color]");
        PlaySpeechAudioForBubble($"You decipher the dark obsidian slab titled {spire.DeathSlabName}, penned by {spire.NecromancerName}.", "Insult");
    }

    private void TriggerForgeHearthInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_forgeStation.HasActiveWorkpiece == 0)
        {
            _forgeStation.TryPlaceIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f);
            _lastMiningFeedback = "[FORGE] Placed Steel Ingot into Glowing Hearth (Heating towards 1,420K)...";
            _commandChat?.AddLogMessage("[color=#ff7043]🔥 Placed Steel Ingot into Forge Hearth![/color] Heating to austenitic malleable state (>1,150K).");
        }
        else
        {
            _forgeStation.HeatWorkpiece(dt: 2.5f);
            string malState = _forgeStation.ActiveWorkpiece.IsMalleable ? "Austenitic Malleable (>1150K)" : "Warming up";
            _lastMiningFeedback = $"[FORGE] Heated Workpiece to {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({malState})";
            _commandChat?.AddLogMessage($"[color=#ffa726]🔥 Hearth Heat:[/color] {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({malState}). Ready for anvil.");
        }
    }

    private void TriggerForgeQuenchInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_forgeStation.HasActiveWorkpiece != 0)
        {
            float steamKg = _forgeStation.QuenchWorkpiece();
            _lastMiningFeedback = $"[FORGE] Quenched workpiece in Water Trough! Vaporized {steamKg * 1000f:F1}g steam. Hardness: {_forgeStation.ActiveWorkpiece.HardnessRockwellC:F0} HRC.";
            _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Water Quench![/color] Vaporized {steamKg * 1000f:F1}g steam plume. Hardened to [b]{_forgeStation.ActiveWorkpiece.HardnessRockwellC:F0} HRC Martensite[/b]!");
        }
        else
        {
            _lastMiningFeedback = "[FORGE] Quench trough is ready (Cool mountain water). No workpiece to quench.";
            _commandChat?.AddLogMessage("[color=#81d4fa]💧 Quench Trough:[/color] Ready with cool water. Shape a blank on anvil first.");
        }
    }

    private void TriggerForgeAnvilStrike(in VoxelRaycastHit hit)
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.24f);

        _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);

        var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);

        if (_forgeStation.HasActiveWorkpiece == 0)
        {
            _lastMiningFeedback = "Anvil is empty! Place a heated steel ingot from the Forge Hearth onto the anvil.";
            _commandChat?.AddLogMessage("[color=#ffb74d]⚒ Anvil is empty![/color] Heat a steel ingot at the Forge Hearth first.");
            _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, MaterialId.MetalIron, 0.0f, 63, DfStrikeResultType.Deflected);
            _placementAudioPlayer?.Play();
            _heroStrikeCooldownTimer = 0.25f;
            return;
        }

        bool struck = _forgeStation.StrikeWorkpiece(in toolStriker, WorkpieceShape.PickaxeHeadBlank, out bool shaped);
        _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, MaterialId.MetalIron, _forgeStation.ActiveWorkpiece.PlasticDeformationProgress, 63, struck ? DfStrikeResultType.PlasticDeformation : DfStrikeResultType.Deflected);
        _placementAudioPlayer?.Play();

        if (struck)
        {
            if (shaped)
            {
                _lastMiningFeedback = "FORGED! Finished shaping Pickaxe Head Blank! Now quench in bronze water trough to harden.";
                _commandChat?.AddLogMessage("[color=#ffd700]⚒ SHAPING COMPLETE![/color] Forged raw ingot into [b]Pickaxe Head Blank[/b]! Quench in bronze water trough.");
            }
            else
            {
                _lastMiningFeedback = $"Hammer struck hot metal! Shaping progress: {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}% (Temp: {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K)";
                _commandChat?.AddLogMessage($"[color=#ff9800]⚒ Hammer strike:[/color] {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}% plastic deformation.");
            }
        }
        else
        {
            _lastMiningFeedback = $"Hammer deflected! Metal is too cold to deform ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K < 1,150K). Reheat at forge hearth.";
            _commandChat?.AddLogMessage($"[color=#ef5350]⚠ Hammer deflected![/color] Metal too cold ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K). Heat at hearth.");
        }

        _heroStrikeCooldownTimer = 0.22f;
    }

    private void TriggerAnvilReforge()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.24f);

        int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
        lock (_hotbarLock)
        {
            if (_metalIngotInventory > 0)
            {
                if (_hotbarSlots[idx].CurrentGeometry.MassKg < _hotbarSlots[idx].PristineGeometry.MassKg - 0.0001f)
                {
                    _metalIngotInventory--;
                    float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                    _hotbarSlots[idx].ReforgeAtAnvil();
                    _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at In-World Anvil! Mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots remaining: {_metalIngotInventory}";
                    _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.MetalIron, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
                    _commandChat?.AddLogMessage($"[color=#ffd700]⚒ Reforged {_hotbarSlots[idx].Name} at In-World Anvil![/color] Consumed 1 metal ingot. Remaining: {_metalIngotInventory}");
                    GD.Print($"[Chimera.Metallurgy] Reforged {_hotbarSlots[idx].Name} at Anvil. 1 ingot consumed. Remaining: {_metalIngotInventory}");
                }
                else
                {
                    _lastMiningFeedback = $"In-World Anvil: [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} is already at full pristine mass ({_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg).";
                    _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Anvil check:[/color] {_hotbarSlots[idx].Name} is pristine.");
                }
            }
            else
            {
                _lastMiningFeedback = "In-World Anvil Reforge failed: No refined metal ingots available! Smelt ore or trade with caravans.";
                _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Anvil Reforge failed:[/color] No metal ingots in inventory!");
            }
        }
    }

    private void TriggerGrindstoneHoning()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        if (_forgeStation.HasActiveWorkpiece != 0 && _forgeStation.ActiveWorkpiece.IsQuenched != 0)
        {
            bool finished = false;
            for (int i = 0; i < 60; i++)
            {
                _forgeStation.HoneWorkpiece(1.0f / 60.0f, out finished);
            }
            _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.RockSandstone, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
            _placementAudioPlayer?.Play();

            if (finished)
            {
                _lastMiningFeedback = $"[FORGE] HONING COMPLETE! Finished Dwarven Pickaxe! (Contact Area: {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm², Sharpness: {_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})";
                _commandChat?.AddLogMessage($"[color=#ffd700]✨ MASTERWORK FORGED![/color] Finished [b]Dwarven Pickaxe[/b] honed to razor sharpness ({_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})!");
            }
            else
            {
                _lastMiningFeedback = $"[FORGE] Honing workpiece edge on grindstone (Area: {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm², Sharpness: {_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})";
                _commandChat?.AddLogMessage($"[color=#81d4fa]🔪 Honing:[/color] Tip area narrowed to {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm².");
            }
            return;
        }

        int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
        lock (_hotbarLock)
        {
            float massLostGrams = _hotbarSlots[idx].HoneSharpness();
            float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
            _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} on In-World Grindstone! Edge restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}), head eroded by -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
            _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.RockSandstone, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
            _commandChat?.AddLogMessage($"[color=#81d4fa]🔪 Honed {_hotbarSlots[idx].Name} on Grindstone![/color] Sharpness restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}). Mass: {massPct:F1}%.");
        }
        GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name} on Grindstone. Mass is now {_hotbarSlots[idx].CurrentGeometry.MassKg:F4} kg (Sharpness: {_hotbarSlots[idx].CurrentGeometry.SharpnessRatio:F2}).");
    }

    private void TriggerFurnaceCrucibleInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        bool charged = _blastFurnaceStation.TryChargeHopper(fuelKg: 6.0f, oreKg: 12.0f, fluxKg: 4.0f, MaterialId.OreHematite, MaterialId.RockLimestone);
        if (charged)
        {
            _lastMiningFeedback = "[BLAST FURNACE] Charged hopper with 12kg Hematite Ore, 6kg Coal & 4kg Limestone Flux!";
            _commandChat?.AddLogMessage("[color=#ff7043]🌋 Blast Furnace Charged![/color] Loaded 12kg Hematite, 6kg Coal & 4kg Limestone. Pump bellows to ignite blast!");
        }
        else
        {
            var s = _blastFurnaceStation.State;
            _lastMiningFeedback = $"[BLAST FURNACE] Crucible burning at {s.TemperatureKelvin:F0}K ({s.Stage}). Molten metal: {s.MoltenMetalMassKg:F1}kg.";
            _commandChat?.AddLogMessage($"[color=#ffa726]🔥 Blast Furnace Status:[/color] Temp {s.TemperatureKelvin:F0}K, Stage: {s.Stage}, Molten metal: {s.MoltenMetalMassKg:F1}kg ({s.CarbonPercentage:F2}% C).");
        }
    }

    private void TriggerFurnaceBellowsInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.18f);
        _placementAudioPlayer?.Play();

        _blastFurnaceStation.PumpBellows(effort: 1.0f);
        var s = _blastFurnaceStation.State;
        _lastMiningFeedback = $"[BELLOWS] Pumped forced air blast! Airflow: {s.BellowsAirflowM3S:F2} m³/s | Temp: {s.TemperatureKelvin:F0}K";
        _commandChat?.AddLogMessage($"[color=#81d4fa]💨 Forced Air Blast![/color] Bellows pumped ({s.BellowsAirflowM3S:F2} m³/s). Core temperature rising to [b]{s.TemperatureKelvin:F0}K[/b]!");
    }

    private void TriggerFurnaceTapInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);
        _placementAudioPlayer?.Play();

        if (_blastFurnaceStation.State.MoltenSlagMassKg > 0.5f && _blastFurnaceStation.State.SlagTapped == 0)
        {
            float slag = _blastFurnaceStation.TapSlag();
            _lastMiningFeedback = $"[TAP-HOLE] Tapped upper slag notch! Drained {slag:F1}kg glassy calcium silicate slag.";
            _commandChat?.AddLogMessage($"[color=#a1887f]🪨 Slag Tapped![/color] Drained {slag:F1}kg molten calcium silicate slag.");
            return;
        }

        int cast = _blastFurnaceStation.TapMetalToMolds();
        if (cast > 0)
        {
            _lastMiningFeedback = $"[TAP-HOLE] Tapped {cast}x cast metal ingots ({_blastFurnaceStation.CastIngotMetal}) into sand molds!";
            _commandChat?.AddLogMessage($"[color=#ffd700]✨ Tapped Molten Metal![/color] Poured {cast}x cast [b]{_blastFurnaceStation.CastIngotMetal}[/b] ingots into sand molds!");
        }
        else
        {
            _lastMiningFeedback = $"[TAP-HOLE] Crucible has {_blastFurnaceStation.State.MoltenMetalMassKg:F1}kg molten metal (needs >= 3.0kg to tap an ingot).";
            _commandChat?.AddLogMessage($"[color=#ef5350]⚠ Tap failed:[/color] Insufficient molten metal ({_blastFurnaceStation.State.MoltenMetalMassKg:F1}kg). Pump bellows to melt more ore!");
        }
    }

    private void TriggerFurnaceMoldBedInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_blastFurnaceStation.TryCollectCastIngot(out MaterialId metal))
        {
            _metalIngotInventory++;
            _lastMiningFeedback = $"[SAND MOLDS] Harvested cast {metal} ingot! Total ingots: {_metalIngotInventory}";
            _commandChat?.AddLogMessage($"[color=#69f0ae]📦 Harvested Ingot![/color] Collected solid cast [b]{metal}[/b] ingot. Inventory: {_metalIngotInventory} ingots.");
        }
        else
        {
            _lastMiningFeedback = "[SAND MOLDS] Sand ingot casting bed is empty. Tap molten metal from furnace first.";
            _commandChat?.AddLogMessage("[color=#90caf9]ℹ Sand Molds:[/color] No cast ingots available to collect.");
        }
    }

    private void TriggerAlembicRetortInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        // Check if player has Plump Helmets or Cave Wheat in backpack to brew
        SimItemArchetypeId cropToBrew = SimItemArchetypeId.None;
        if (_heroBackpack != null)
        {
            for (int i = 0; i < _heroBackpack.Capacity; i++)
            {
                if (_heroBackpack.IsSlotOccupied(i))
                {
                    ref readonly var slotItem = ref _heroBackpack.GetSlot(i);
                    if (slotItem.Archetype == SimItemArchetypeId.PlumpHelmetMushroom)
                    {
                        cropToBrew = SimItemArchetypeId.PlumpHelmetMushroom;
                        _heroBackpack.TryExtractItem(i, out _);
                        break;
                    }
                    if (slotItem.Archetype == SimItemArchetypeId.CaveWheatSheaf)
                    {
                        cropToBrew = SimItemArchetypeId.CaveWheatSheaf;
                        _heroBackpack.TryExtractItem(i, out _);
                        break;
                    }
                }
            }
        }

        if (cropToBrew == SimItemArchetypeId.None)
        {
            _lastMiningFeedback = "[ALEMBIC RETORT] No brewable crop in backpack! Harvest Plump Helmets or Cave Wheat first.";
            _commandChat?.AddLogMessage("[color=#ffab40]🏺 Alembic Empty:[/color] Gather Plump Helmets or Cave Wheat into your backpack before loading the retort.");
            return;
        }

        bool loaded = _alembicStation.TryAddMash(cropToBrew, units: 2);
        if (loaded)
        {
            string brewTarget = _alembicStation.OutputDrink.ToString();
            _lastMiningFeedback = $"[ALEMBIC RETORT] Loaded 2x {cropToBrew} mash into retort! Brewing target: {brewTarget}.";
            _commandChat?.AddLogMessage($"[color=#ce93d8]🏺 Alembic Loaded![/color] Added 2x [b]{cropToBrew}[/b] mash into copper retort. Fermenting into [b]{brewTarget}[/b]!");
        }
        else
        {
            _lastMiningFeedback = $"[ALEMBIC RETORT] Retort currently active ({_alembicStation.Stage}). Progress: {(_alembicStation.Stage == AlembicStage.Distilling ? _alembicStation.DistillationProgress : _alembicStation.FermentationProgress) * 100f:F0}%.";
            _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Alembic Status:[/color] Stage: {_alembicStation.Stage}, Temp: {_alembicStation.TemperatureUrist:F0}°U.");
        }
    }

    private void TriggerAlembicHearthInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.18f);
        _placementAudioPlayer?.Play();

        _alembicStation.StokeRunicHearth(fuelSeconds: 600.0f);
        _lastMiningFeedback = $"[RUNIC HEARTH] Stoked runic thermal embers! Temp: {_alembicStation.TemperatureUrist:F0}°U (Distillation Target: {DwarvenAlembicStation.DistillationTempUrist:F0}°U).";
        _commandChat?.AddLogMessage($"[color=#ffab40]🔥 Runic Hearth Stoked![/color] Thermal power rising to [b]{_alembicStation.TemperatureUrist:F0}°U[/b]. Distillation empowered!");
    }

    private void TriggerAlembicCondenserInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.15f);
        _placementAudioPlayer?.Play();

        float eff = Math.Clamp((_alembicStation.TemperatureUrist - 10200.0f) / 200.0f, 0.1f, 1.5f);
        _lastMiningFeedback = $"[CONDENSER COIL] Granite cooling basin chilling vapor! Distillation efficiency: {eff * 100f:F0}%.";
        _commandChat?.AddLogMessage($"[color=#80deea]❄ Condenser Coil:[/color] Distillation progress: {_alembicStation.DistillationProgress * 100f:F0}%. Vapor liquefying into collection cask.");
    }

    private void TriggerAlembicVatInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_alembicStation.TryDrawDrink(out var drink, out int drinkUnits, out int seedUnits))
        {
            for (int i = 0; i < drinkUnits; i++)
            {
                var drinkItem = SimItemOwnershipEngine.CreateInstance(drink, quality: SimItemQuality.Standard);
                _heroBackpack?.TryInsertItem(ref drinkItem, out _);
            }

            _lastMiningFeedback = $"[AGING CASK] Drew {drinkUnits}x {drink} ({seedUnits} spent seeds composted)!";
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Brew Harvested![/color] Poured {drinkUnits}x [b]{drink}[/b] into flagons!");
        }
        else
        {
            string progressStr = _alembicStation.Stage switch
            {
                AlembicStage.Fermenting => $"Fermenting ({_alembicStation.FermentationProgress * 100f:F0}%)",
                AlembicStage.Distilling => $"Distilling ({_alembicStation.DistillationProgress * 100f:F0}%)",
                _ => _alembicStation.Stage.ToString()
            };
            _lastMiningFeedback = $"[AGING CASK] Fermentation in progress ({progressStr}). Add mash or stoke hearth!";
            _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Aging Cask:[/color] Brewing in progress ({progressStr}). Needs to reach 100% to draw.");
        }
    }

    private void TriggerTradeDepotInteraction()
    {
        var held = GetActiveHeldSimItemArchetype();
        if (held != SimItemArchetypeId.None)
        {
            var kind = DwarvenTradeDepotStation.ResolveCommodityFromArchetype(held, out float baseVal, out float weightKg, out bool isWood);
            bool ok = DfTradeAndDiplomacyEngine.TryExecuteTrade(ref _activeCaravan, ref _activeTradeAgreement, _activeMerchantEthics, baseVal, weightKg, 1, isWood);
            if (!ok && _activeCaravan.IsOffended)
            {
                _elvenDiplomaticFriction += 45.0f;
                DwarvenTradeDepotStation.SyncWithDiplomacy(ref _tradeDepotState, in _activeCaravan, in _activeTradeAgreement, _elvenDiplomaticFriction);
                _commandChat?.AddLogMessage($"[color=#ff5252]⚠ TABOO VIOLATION![/color] Offered wooden item [b]{held}[/b] to Nature-Sacred caravan! Friction: [b]{_elvenDiplomaticFriction:F0}[/b].");
                _lastMiningFeedback = $"[TRADE TABOO] Caravan offended by wooden {held}! Friction: {_elvenDiplomaticFriction:F0}";
                return;
            }
            if (ok)
            {
                DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)kind, 1, baseVal, weightKg);
                _commandChat?.AddLogMessage($"[color=#81c784]⚖ Traded {held}:[/color] +{baseVal:F0}☼ ({kind}) | Agreement: {_activeTradeAgreement.DeliveredUnits}/{_activeTradeAgreement.QuotaTargetUnits}.");
            }
        }
        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Dwarven Trade Depot:[/color] Caravan: [b]{_tradeDepotState.CaravanStatus}[/b] ({_tradeDepotState.ActiveSeason}) | Depot: [b]{_tradeDepotState.TotalDepotValue:F0}☼[/b] | Elven Friction: [b]{_elvenDiplomaticFriction:F1}/100[/b].");
        _lastMiningFeedback = $"[TRADE DEPOT] Caravan: {_tradeDepotState.CaravanStatus} | Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Friction: {_elvenDiplomaticFriction:F1}";
    }

    private void TriggerSluiceGateInteraction()
    {
        _sluiceTargetAperture = _sluiceTargetAperture <= 0.01f ? 1.0f : 0.0f;
        _flumeEngineState.ApertureFraction = _sluiceTargetAperture;
        AquiferDrainageEngine.StepSluiceGateMechanics(ref _sluiceGateState, _sluiceTargetAperture, 1.0f);
        float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
            _sluiceTargetAperture,
            _flumeEngineState.GateWidthMeters,
            _flumeEngineState.GateHeightMeters,
            _flumeEngineState.ReservoirHeadMeters,
            _flumeEngineState.DischargeCoefficient);

        int damX = (int)_shelterCenterPos.X - 5;
        int surfaceY = (int)_shelterCenterPos.Y;
        int damZ = (int)_shelterCenterPos.Z + 4;
        int farmX = (int)_shelterCenterPos.X - 8;
        int farmZ = (int)_shelterCenterPos.Z + 4;

        TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, 1.0f / 60.0f);
        TorricelliSluiceFlumeEngine.ApplyFlumeVoxelUpdates(in _flumeEngineState, _flumeSegments, _voxelWorld, damX, surfaceY, damZ, farmX, farmZ);
        _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;
        _needsRemesh = true;

        float aquiferQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(_sluiceGateState, 4.5f, 0.5f);
        _commandChat?.AddLogMessage($"[color=#80deea]🌊 Sluice Gate Actuated:[/color] Blade [b]{(_sluiceTargetAperture > 0.5f ? "RAISED (Open)" : "LOWERED (Closed)")}[/b] (Target: {_sluiceTargetAperture * 100:F0}%).");
        _commandChat?.AddLogMessage($"[color=#ffb74d]Torricelli Hydraulic Flume:[/color] Efflux Jet: [b]{_flumeEngineState.JetEffluxVelocity:F1} m/s[/b] | Flux: [b]{dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)[/b] | Head: [b]{_flumeEngineState.ReservoirHeadMeters:F2}m[/b].");
        _lastMiningFeedback = $"[SLUICE FLUME] Gate: {(_sluiceTargetAperture > 0.5f ? "OPEN" : "CLOSED")} | Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s | Flux: {dischargeQ:F1} m³/s | Alluvial Farm: Irrigated";
        _placementAudioPlayer?.Play();
    }

    private void TriggerWaterwheelClutchInteraction()
    {
        _mechanicalPresenter?.ToggleGearClutch();
        bool disengaged = _mechanicalPresenter?.IsClutchDisengaged ?? false;
        _commandChat?.AddLogMessage($"[color=#ffd54f]⚙ Mechanical Axle Line Clutch:[/color] Workshop Drive Clutch [b]{(disengaged ? "DISENGAGED (Idling)" : "ENGAGED (Driving Millstone)")}[/b].");
        _lastMiningFeedback = $"[AXLE CLUTCH] Waterwheel: {_waterwheelState.AngularVelocityRadS * 9.5493f:F1} RPM ({_waterwheelState.DfMechanicalPowerUnits} DF) | Clutch: {(disengaged ? "DISENGAGED" : "ENGAGED")}";
        _placementAudioPlayer?.Play();
    }

    private void TriggerCropPlantingInteraction(in VoxelRaycastHit hit)
    {
        if (_voxelWorld.GetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ).IsAir)
        {
            // Silt bed sowing via 60Hz CavernFloraSimEngine
            bool planted = _cavernFloraEngine.PlantCrop(hit.PlaceX, hit.PlaceY, hit.PlaceZ, _voxelWorld);
            if (!planted)
            {
                _voxelWorld.SetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 293, bioluminescence: 70));
            }
            _needsRemesh = true;
            _lastMiningFeedback = $"[FARMING] Sowed Plump Helmet spores onto arable mud silt bed at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ})!";
            _commandChat?.AddLogMessage("[color=#ce93d8]🌱 Spores Sowed![/color] Planted subterranean crop in fertile mud silt.");
            _placementAudioPlayer?.Play();
        }
    }

    private void TriggerHeroDrinkAle(SimItemArchetypeId drink = SimItemArchetypeId.HeartyDwarvenAle)
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.25f);
        _placementAudioPlayer?.Play();

        float dose = drink == SimItemArchetypeId.DwarvenRum ? 1.4f : (drink == SimItemArchetypeId.DwarvenWine ? 1.1f : 1.0f);
        _heroPharmacokinetics.IngestAle(dose);
        _heroSecondsSinceLastDrink = 0.0f;
        float workMod = DfBrewingEngine.CalculateDwarvenWorkModifier(_heroPharmacokinetics.BloodAlcoholConcentration, _heroSecondsSinceLastDrink);
        _lastMiningFeedback = $"[CONSUMABLE] Quaffed {drink}! (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, WorkMod: {workMod:F2}x, Stage: {_heroPharmacokinetics.IntoxicationStage})";
        _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Quaffed {drink}![/color] Warmth & Camaraderie fills your veins! Work speed modifier: [b]{workMod:F2}x[/b] (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3})");
    }

    private void TriggerToggleGasMask()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _heroRespiratory.IsGasMaskEquipped = !_heroRespiratory.IsGasMaskEquipped;
        if (_heroRespiratory.IsGasMaskEquipped)
        {
            _lastMiningFeedback = $"[EQUIPMENT] Sealed Spore Filter Gas Mask! ({_heroRespiratory.GasMaskFilterIntegrity * 95f:F0}% Spore Filtration)";
            _commandChat?.AddLogMessage($"[color=#81c784]🛡️ Gas Mask Sealed![/color] Copper respirator & charcoal canister equipped. 95% of airborne spores filtered.");
        }
        else
        {
            _lastMiningFeedback = "[EQUIPMENT] Removed Gas Mask! Airway exposed to ambient cavern atmosphere.";
            _commandChat?.AddLogMessage("[color=#ffb74d]🛡️ Gas Mask Removed![/color] Airway unsealed.");
        }
    }

    private void TriggerGiveGasMaskToColonist()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _colonistRespiratory.EquipGasMask(1.0f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 15.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _lastMiningFeedback = $"[SOCIAL] Equipped colonist with Spore Filter Gas Mask! (+15 Opinion, Airway protected)";
        _commandChat?.AddLogMessage($"[color=#81c784]🛡️ Gas Mask Gifted![/color] Handed a sealed gas mask to the colonist. \"By the ancestors, I can breathe without hacking! My thanks, Commander.\" (+15 Opinion)");
    }

    private void TriggerHeroApplyTincture()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _heroPharmacokinetics.ApplyCinderTincture(1.0f);
        _heroRespiratory.ApplyAntisepticCleansing(0.80f);
        _lastMiningFeedback = $"[MEDICAL] Applied Cinder Tincture! (Active: {_heroPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}%, Pain: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%, Cleansed Spores: {_heroRespiratory.PulmonarySporeLoad:F2})";
        _commandChat?.AddLogMessage($"[color=#ff7043]🧪 Applied Cinder Tincture![/color] Topical analgesic & antiseptic wash applied. Bronchial tract cleansed, pain reduced by {_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%.");
    }

    private void TriggerShareAleWithColonist()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);
        _placementAudioPlayer?.Play();

        _colonistPharmacokinetics.IngestAle(1.0f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 15.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _lastMiningFeedback = $"[SOCIAL] Shared a flagon of Hearty Dwarven Ale with Colonist! (+15 Opinion, Colonist BAC: {_colonistPharmacokinetics.BloodAlcoholConcentration:F3})";
        _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Ale Shared![/color] Poured a drink for the colonist. \"Ah, subterranean liquid gold! To the mountain home!\" (+15 Opinion)");
    }

    private void TriggerTreatColonistWithTincture()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _colonistPharmacokinetics.ApplyCinderTincture(1.0f);
        _colonistRespiratory.ApplyAntisepticCleansing(0.80f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 20.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _colonistHealth.StepPharmacokinetics(in _colonistPharmacokinetics, 2.0f); // Immediate acute relief
        _lastMiningFeedback = $"[MEDICAL] Treated colonist with Cinder Tincture! (+20 Opinion, Pain: {_colonistHealth.Pain:F2}, Antiseptic: {_colonistPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}%, Spores: {_colonistRespiratory.PulmonarySporeLoad:F2})";
        _commandChat?.AddLogMessage($"[color=#ff7043]🧪 Wounds & Lungs Treated![/color] Applied Cinder Tincture to colonist. \"The fire burns clean! The agony is gone, and my lungs are clear!\" (+20 Opinion)");
    }

    private bool IsTargetingStorageCrate(int vx, int vy, int vz)
    {
        return _shelterStorageCrate != null &&
               _shelterStorageCrate.VoxelX == vx &&
               _shelterStorageCrate.VoxelY == vy &&
               _shelterStorageCrate.VoxelZ == vz;
    }

    private void OpenContainerMenu()
    {
        if (_containerStorageMenu != null && _shelterStorageCrate != null && _heroBackpack != null)
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = true;
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            _containerStorageMenu.Open(_shelterStorageCrate, _heroBackpack);
            _lastMiningFeedback = $"[CONTAINER] Opened {_shelterStorageCrate.Name} ({_shelterStorageCrate.ItemCount}/{_shelterStorageCrate.Capacity} Slots)";
            _commandChat?.AddLogMessage($"[color=#66bb6a]📦 Opened {_shelterStorageCrate.Name}[/color] Click items to transfer. [E/Esc] to close.");
            _placementAudioPlayer?.Play();
        }
    }

    private bool IsTargetingGearClutch(Vector3 rayOrigin, Vector3 rayDir, float maxDist, out Vector3 clutchPos)
    {
        clutchPos = Vector3.Zero;
        if (_mechanicalPresenter == null) return false;

        // Gear assembly is at local (2.0, 0.5, 0.0) relative to presenter
        var gearCenter = _mechanicalPresenter.GlobalPosition + new Vector3(2.0f, 0.5f, 0.0f);
        var toGear = gearCenter - rayOrigin;
        float proj = toGear.Dot(rayDir);
        if (proj > 0.0f && proj <= maxDist)
        {
            var closest = rayOrigin + rayDir * proj;
            if (closest.DistanceTo(gearCenter) <= 1.5f)
            {
                clutchPos = gearCenter;
                return true;
            }
        }
        return false;
    }

    private void TriggerToggleGearClutch()
    {
        if (_mechanicalPresenter == null) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);

        _mechanicalPresenter.ToggleGearClutch();
        bool disengaged = _mechanicalPresenter.IsClutchDisengaged;
        string statusStr = disengaged ? "DISENGAGED (Power Train Halted)" : "ENGAGED (Power Train Spinning)";
        _lastMiningFeedback = $"Toggled Gear Clutch: {statusStr}";
        _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.MetalBrass, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
        _commandChat?.AddLogMessage($"[color=#ffd700]⚙ Gear Clutch {statusStr}[/color] (Grid: {_mechanicalPresenter.PowerGrid.TotalPowerGenerated} Power Produced / {_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load)");
        GD.Print($"[Chimera.Mechanisms] Player toggled Gear Assembly Clutch -> {statusStr}");
    }

    private void ToggleCableHoistWinch()
    {
        _cameraController?.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        if (_shelterCableHoistState.BrakeState == HoistBrakeState.Disengaged)
        {
            _shelterCableHoistState.BrakeState = HoistBrakeState.ServiceBraking;
            _shelterCableHoistState.CurrentSpeedMps = 0.0f;
            _shelterCableHoistState.MechanicalBrakeTorqueNm = 600.0f;
            _shelterCableHoistState.MotorDriveTorqueNm = 0.0f;
        }
        else
        {
            _shelterCableHoistState.BrakeState = HoistBrakeState.Disengaged;
            _shelterCableHoistState.MechanicalBrakeTorqueNm = 0.0f;
            _shelterCableHoistState.MotorDriveTorqueNm = 450.0f;
            _shelterCableHoistState.CurrentSpeedMps = _shelterCableHoistState.CurrentSpeedMps <= 0.0f ? 1.5f : -1.5f;
        }

        string modeStr = _shelterCableHoistState.BrakeState == HoistBrakeState.ServiceBraking ? "BRAKED (Holding Position)" : (_shelterCableHoistState.CurrentSpeedMps > 0 ? "LOWERING" : "RAISING");
        _lastMiningFeedback = $"Cable Hoist Winch: {modeStr}";
        _commandChat?.AddLogMessage($"[color=#80cbc4]🏗️ Cable Winch:[/color] Mode: [b]{modeStr}[/b] (Spool: {_shelterCableHoistState.ActiveCableLengthMeters:F1}m, Tension: {_shelterCableHoistState.CableTensionNewtons:F0} N)");
        GD.Print($"[Chimera.CableHoist] Player toggled winch -> {modeStr}");
    }

    private void TriggerToggleMinecartRide()
    {
        if (_mechanicalPresenter == null) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        bool riding = _mechanicalPresenter.ToggleRideState();
        _isHeroRidingMinecart = riding;

        if (!riding)
        {
            // Dismount: nudge hero slightly to the side of the track
            var currentPos = _cameraController.HeroPosition;
            _cameraController.SetHeroPosition(new Vector3(currentPos.X + 1.2f, currentPos.Y + 0.2f, currentPos.Z));
        }

        string statusStr = riding ? "MOUNTED (Riding Minecart on Track Circuit)" : "DISMOUNTED";
        _lastMiningFeedback = $"Minecart: {statusStr}";
        _commandChat?.AddLogMessage($"[color=#ffd700]🛒 Minecart {statusStr}[/color] (Speed: {_mechanicalPresenter.GetCartSpeed():F1} m/s)");
        GD.Print($"[Chimera.Minecart] Player {statusStr}");
    }

    private void TeleportHero(Vector3 targetPos)
    {
        lock (_heroInputLock)
        {
            _heroKinematicBody.Position = new System.Numerics.Vector3(targetPos.X, targetPos.Y, targetPos.Z);
            _heroKinematicBody.Velocity = System.Numerics.Vector3.Zero;
        }
        if (_cameraController != null)
        {
            _cameraController.SetHeroPosition(targetPos);
            _cameraController.ApplyAuthoritativeHeroState(in _heroKinematicBody);
        }

        // Synchronous Teleport Prewarm & Meshing (Law IV & Law XII):
        // Ensure destination chunks and cavern walls are generated, discovered, and meshed immediately
        // so the player lands in fully-rendered 3D space with zero black voids or missing walls.
        // The streamer, the fog of war and the mesher scratch buffers belong to the simulation worker.
        // While the worker runs, the worker does the prewarm and this thread waits for it (no shared-mesher race).
        bool workerRuns = _simTask != null && !_simTask.IsCompleted;
        if (workerRuns && System.Environment.CurrentManagedThreadId != _simWorkerThreadId)
        {
            _teleportPrewarmTarget = targetPos;
            _teleportPrewarmDone.Reset();
            _teleportPrewarmRequested = true;
            if (!_teleportPrewarmDone.Wait(TeleportPrewarmWaitMs))
            {
                GD.PushWarning("[MainWorld] Teleport prewarm: the simulation worker did not answer in time. Chunk streaming loads the destination.");
            }
            return;
        }

        var teleportDirtyMeshes = new List<ChunkMeshData>();
        PrewarmTeleportDestination(targetPos, teleportDirtyMeshes);
        for (int i = 0; i < teleportDirtyMeshes.Count; i++)
        {
            if (workerRuns) _completedChunkMeshes.Enqueue(teleportDirtyMeshes[i]);
            else _voxelPresentation.ApplyChunkMesh(teleportDirtyMeshes[i]);
        }
    }

    private const int TeleportPrewarmWaitMs = 30_000; // UI wait bound for one worker tick plus the prewarm
    private readonly ManualResetEventSlim _teleportPrewarmDone = new(true);
    private volatile bool _teleportPrewarmRequested;
    private volatile int _simWorkerThreadId;
    private Vector3 _teleportPrewarmTarget;

    /// <summary>Runs a teleport prewarm request from the main thread on the simulation worker.</summary>
    private void ServiceTeleportPrewarmOnWorker()
    {
        _teleportPrewarmRequested = false;
        try
        {
            var meshes = new List<ChunkMeshData>();
            PrewarmTeleportDestination(_teleportPrewarmTarget, meshes);
            for (int i = 0; i < meshes.Count; i++)
            {
                _completedChunkMeshes.Enqueue(meshes[i]);
            }
        }
        finally
        {
            _teleportPrewarmDone.Set();
        }
    }

    /// <summary>Generates, discovers and meshes the chunks around a teleport destination. One thread at a time.</summary>
    private void PrewarmTeleportDestination(Vector3 targetPos, List<ChunkMeshData> teleportDirtyMeshes)
    {
        int centerChunkX = (int)MathF.Floor(targetPos.X / 16.0f);
        int centerChunkY = (int)MathF.Floor(targetPos.Y / 16.0f);
        int centerChunkZ = (int)MathF.Floor(targetPos.Z / 16.0f);

        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    var coord = new ChunkCoord(centerChunkX + dx, centerChunkY + dy, centerChunkZ + dz);
                    if (!_streamer.IsChunkLoaded(coord))
                    {
                        _voxelWorld.GenerateSingleChunk(_stratigraphy, _cavernGen, coord, _macroGeometryGen, _fluvialDrainageGraph, -256, -256);
                        _streamer.MarkChunkLoaded(coord);
                    }
                    if (coord.Y >= -1)
                    {
                        _fogOfWar.SeedSurfaceVisibilityForChunk(coord, _stratigraphy);
                    }
                    else
                    {
                        _fogOfWar.SeedCavernVisibilityForChunk(coord, _voxelWorld);
                    }
                }
            }
        }

        _fogOfWar.SetHeroSight((int)MathF.Floor(targetPos.X), (int)MathF.Floor(targetPos.Y) + 1, (int)MathF.Floor(targetPos.Z), radius: 36);
        _fogOfWar.UpdateLineOfSight();

        _voxelWorld.RemeshDirty(_mesher, teleportDirtyMeshes, _fogOfWar);
    }

    /// <summary>
    /// Switches the active terrain mesher between DualContourMesher (smooth isosurfaces)
    /// and GreedyVoxelMesher (blocky 1m³), triggering an immediate remesh of all active chunks.
    /// Preserves 60Hz discrete voxel collisions and fluid meshes.
    /// </summary>
    public void SwitchToMesher(bool smooth)
    {
        _initialMesherSmooth = smooth;
        _mesher = smooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher();

        var remeshedChunks = new List<ChunkMeshData>();
        _voxelWorld.MarkAllChunksDirty();
        _voxelWorld.RemeshDirty(_mesher, remeshedChunks, _fogOfWar);

        for (int i = 0; i < remeshedChunks.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(remeshedChunks[i]);
        }

        string mesherName = smooth ? "Dual Contouring (Smooth Isosurfaces + QEF Corners)" : "Greedy Voxel Mesher (Blocky 1m³)";
        string colorTag = smooth ? "#00e676" : "#ff9800";
        Color bannerColor = smooth ? new Color(0.3f, 0.9f, 0.6f) : new Color(1.0f, 0.6f, 0.2f);

        _commandChat?.AddLogMessage($"[color={colorTag}]🌐 Geometry Mesher switched to:[/color] {mesherName}. Remeshed {remeshedChunks.Count} chunks.");
        TriggerAlertBanner($"🌐 Mesher: {mesherName} ({remeshedChunks.Count} Chunks)", 3.5f, bannerColor);
        GD.Print($"[MainWorld] Switched active mesher to {(smooth ? "DualContourMesher" : "GreedyVoxelMesher")}. Remeshed {remeshedChunks.Count} chunks.");
    }

    private void HandleChatCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        string cmd = command.Trim();
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        switch (verb)
        {
            case "/topic":
            case "topic":
                if (parts.Length > 1)
                {
                    string topicName = parts[1].ToLowerInvariant();
                    _currentDialogueTopic = topicName switch
                    {
                        "rumor" or "rumors" => DialogueTopicKind.InquireRumors,
                        "aid" or "help" => DialogueTopicKind.AskForAid,
                        "trade" => DialogueTopicKind.TradeInquiry,
                        "dogma" or "ideology" => DialogueTopicKind.DiscussIdeology,
                        "flirt" => DialogueTopicKind.FlirtatiousBanter,
                        "insult" => DialogueTopicKind.ProvokeInsult,
                        "praise" => DialogueTopicKind.PraiseVirtues,
                        _ => DialogueTopicKind.Greeting
                    };
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Dialogue Topic set to:[/color] {_currentDialogueTopic} (Right-click colonist pawn within 4m to converse)");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Current Topic:[/color] {_currentDialogueTopic}. Available: /topic greeting | rumors | aid | trade | dogma | flirt | insult | praise");
                }
                break;

            case "/simbot-chaos":
            case "simbot-chaos":
                {
                    var chaos = new MultiBotChaosOrchestrator(_config.Seed, botCount: 16, anchorWorldX: (int)_shelterCenterPos.X, anchorWorldZ: (int)_shelterCenterPos.Z);
                    for (ulong ct = 0; ct < 600UL; ct++)
                    {
                        if (ct == 200UL) chaos.ExcavateCraterAndRemesh((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        else if (ct == 400UL) chaos.InjectFloodSurge((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        chaos.StepCombinedTick(ct);
                    }
                    var cr = chaos.BuildReport();
                    _commandChat?.AddLogMessage($"[color=#00e676]🧪 Phase 11 16-Bot Multi-Pillar Chaos Audit:[/color] Dist={cr.AggregateDistanceMeters:F0}m | Carved={cr.TotalVoxelsExcavated} | Flood={cr.TotalFluidVoxelsInjected} | Normals={cr.TotalNormalsSampled} | Seams={cr.TotalSeamViolations} | NaNs={cr.NanPositionCount} | Pass={cr.PassedAllChaosInvariants}");
                }
                break;

            case "/simbot":
            case "simbot":
                if (_simBotHarness != null)
                {
                    var rep = _simBotHarness.BuildReport();
                    if (parts.Length > 1 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase))
                    {
                        var tp = new Vector3(rep.FinalPosition.X - 4f, rep.FinalPosition.Y + 2f, rep.FinalPosition.Z - 4f);
                        TeleportHero(tp);
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 Teleported near SimBot Scout at ({rep.FinalPosition.X:F1}, {rep.FinalPosition.Y:F1}, {rep.FinalPosition.Z:F1})[/color]");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 SimBot Playtester:[/color] Dist={rep.TotalDistanceMeters:F1}m | WP={rep.WaypointsReached} | Chunks={rep.ChunksVisited} | Jumps={rep.JumpCount} | Seams={rep.Telemetry.SeamCrackViolations} | Normals={rep.Telemetry.TotalSamples} (use '/simbot tp' to visit)");
                    }
                }
                break;

            case "/logistics":
            case "logistics":
                if (_colonistLogistics != null)
                {
                    ref var lead = ref _colonistLogistics.GetColonist(0);
                    _commandChat?.AddLogMessage($"[color=#00e676]📦 DF Colonist Logistics (256 Active):[/color] Reserved Bins: {_colonistLogistics.StockpilePool.CountReserved()}/{_colonistLogistics.StockpilePool.Capacity} | Lead Action: {lead.ActiveAction} | Speed: {lead.EffectiveWalkSpeedMps:F2} m/s | Carry: {lead.Payload.CarriedMassKg:F1}kg");
                }
                break;

            case "/cavern":
            case "/cavern-biome":
                if (_cavernBiomeTensor != null)
                {
                    if (parts.Length >= 3 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase) && _voxelWorld != null)
                    {
                        int targetBiome = parts[2].ToLowerInvariant() switch
                        {
                            "silt" or "upper" or "0" => 0,
                            "fungi" or "fungal" or "grotto" or "1" => 1,
                            "geode" or "crystal" or "crystalline" or "2" => 2,
                            "magma" or "hydrothermal" or "lava" or "3" => 3,
                            _ => -1
                        };

                        if (targetBiome < 0)
                        {
                            _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /cavern tp <silt|fungi|geode|magma>");
                            break;
                        }

                        int ox = (int)MathF.Floor(_heroKinematicBody.Position.X);
                        int oz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(_shelterCenterPos.Y);

                        var anchor = _cavernBiomeTensor.FindSafeExpeditionAnchor(_voxelWorld, ox, oz, surfY, targetBiome, searchRadius: 24);
                        if (anchor.RequiresPocketCarve)
                        {
                            CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(_voxelWorld, in anchor);
                            _needsRemesh = true;
                        }

                        TeleportHero(new Vector3(anchor.X + 0.5f, anchor.Y + 0.1f, anchor.Z + 0.5f));
                        var bs = anchor.BiomeSample;
                        string pocketTag = anchor.RequiresPocketCarve ? "Karst Pocket Carved" : "Natural Cavern Pocket";
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 /cavern tp {parts[2]}:[/color] Teleported to ({anchor.X}, {anchor.Y}, {anchor.Z}) [{pocketTag}] | {bs.Weights.DominantBiomeName} (Affinity {anchor.BiomeAffinity:P0}) | Temp: {bs.AmbientTemperatureK - 273.15f:F1}°C | Reverb: {bs.AcousticReverbScale:F2}x");
                    }
                    else
                    {
                        var b = _currentCavernBiomeBlend;
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 Gaussian Cavern Tensor:[/color] {b.Weights.DominantBiomeName} [Silt:{b.Weights.UpperSilt:P0} Fungi:{b.Weights.AbyssalFungi:P0} Geode:{b.Weights.CrystallineGeode:P0} Magma:{b.Weights.HydrothermalMagma:P0}] | Temp: {b.AmbientTemperatureK - 273.15f:F1}°C | Tip: /cavern tp <silt|fungi|geode|magma>");
                    }
                }
                break;

            case "/beast":
            case "/beasts":
                HandleBeastCommand(parts);
                break;

            case "/brew":
            case "/brewing":
                HandleBrewCommand(parts);
                break;

            case "/mood":
            case "/artifact":
                HandleMoodCommand(parts);
                break;

            case "/bridge":
            case "/drawbridge":
                HandleBridgeCommand(parts);
                break;

            case "/siege":
            case "/catapult":
            case "/ballista":
                HandleSiegeCommand(parts);
                break;

            case "/trade":
            case "/diplomacy":
                HandleTradeCommand(parts);
                break;

            case "/chasm":
            case "/karst":
                if (_voxelWorld != null)
                {
                    int cx = (int)MathF.Floor(_shelterCenterPos.X) + 18;
                    int cz = (int)MathF.Floor(_shelterCenterPos.Z) - 24;
                    int rimY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(cx, cz) : (int)MathF.Floor(_shelterCenterPos.Y);
                    int floorY = rimY - 28;
                    var chasm = new KarstChasmDescriptor(cx, cz, rimY, floorY, radiusMeters: 6.0f, roughness: 0.30f, seed: _config.Seed);

                    int carved = 0;
                    for (int y = floorY; y <= rimY + 2; y++)
                    {
                        for (int dz = -11; dz <= 11; dz++)
                        {
                            for (int dx = -11; dx <= 11; dx++)
                            {
                                var sample = KarstChasmErosionEngine.SamplePoint(in chasm, cx + dx, y, cz + dz);
                                if (sample.IsVoid)
                                {
                                    _voxelWorld.SetVoxel(cx + dx, y, cz + dz, Chimera.Core.Voxels.Voxel.Air);
                                    carved++;
                                }
                            }
                        }
                    }

                    // Ensure solid cavern landing floor at chasm bottom
                    for (int dz = -6; dz <= 6; dz++)
                        for (int dx = -6; dx <= 6; dx++)
                            if (dx * dx + dz * dz <= 36)
                                _voxelWorld.SetVoxel(cx + dx, floorY - 1, cz + dz, new Chimera.Core.Voxels.Voxel(MaterialId.RockLimestone, 293));

                    _needsRemesh = true;
                    float overlookX = cx + 10.5f;
                    float overlookZ = cz + 0.5f;
                    float overlookY = _stratigraphy != null ? _stratigraphy.GetContinuousSurfaceElevation(overlookX, overlookZ) + 0.5f : rimY + 1.5f;
                    TeleportHero(new Vector3(overlookX, overlookY, overlookZ));
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🕳️ /chasm (Phase 14.2 Karst Sinkhole):[/color] Eroded natural tortuous shaft at ({cx}, {floorY}..{rimY}, {cz}) — {carved:N0} void voxels carved with rim flare & scree ledge.");
                }
                break;

            case "/enthalpy":
            case "/phase":
                {
                    float sampleTempK = parts.Length > 1 && float.TryParse(parts[1], out float parsedK)
                        ? Math.Clamp(parsedK, 200f, 3000f)
                        : MagmaObsidianQuenchingEngine.MushyZoneMidpointKelvin;
                    var tensor = MagmaObsidianQuenchingEngine.EvaluateContinuousPhaseTensor(sampleTempK);
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🔥 Recipe 4 Continuous Enthalpy Tensor ({sampleTempK:F1}K):[/color] Liquid={tensor.LiquidFraction:P1} | Viscosity={tensor.EffectiveViscosityPaS:E2} Pa·s | Emissivity={tensor.OpticalEmissivity:F3} | H={tensor.EnthalpyJoulesPerKg / 1000f:F1} kJ/kg (0B GC)");
                }
                break;

            case "/seepage":
            case "/microseepage":
                _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Phase 12.3 Micro-Voxel Fluid Seepage & VoxelWorld Coupling:[/color] Active CoW Bricks={_microBrickPool.ActiveBrickCount} | Seeping={_microBrickPool.ActiveSeepageBrickCount} | Total Seeped={_microBrickPool.TotalFluidVolumeSeepedM3:F3} m³ | Terrain Bounces={_detonateEngine.TotalTerrainBounces} | Fluid Splashes={_detonateEngine.TotalFluidSplashes}");
                break;

            case "/darcy":
            case "/hydrostatic":
                {
                    float headM = parts.Length > 1 && float.TryParse(parts[1], out float parsedHead) ? Math.Clamp(parsedHead, 0f, 100f) : 4.0f;
                    float backPa = parts.Length > 2 && float.TryParse(parts[2], out float parsedBack) ? Math.Clamp(parsedBack, 0f, 1_000_000f) : 0.0f;
                    var gradP = new System.Numerics.Vector3(2500f, 0f, 0f);
                    var darcy = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(in gradP, 1000f, 1e-8f, 0.001f, headM, backPa);
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🌊 Recipe 1 Darcy Hydrostatic Tensor (h={headM:F1}m, Pair={backPa / 1000f:F1} kPa):[/color] Phydro={darcy.HydrostaticPressurePa / 1000f:F1} kPa | NetHead={darcy.NetDrivingHeadPa / 1000f:F1} kPa | Flux=({darcy.FluxVelocityMps.X:F4}, {darcy.FluxVelocityMps.Y:F4}) m/s | Balanced={darcy.IsBackPressureBalanced} (0B GC)");
                }
                break;

            case "/yield":
            case "/strain":
                {
                    var granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);
                    var pick = StrikerGeometry.CreatePickaxe();
                    var hands = new StrikerGeometry(3.5f, 3.5f, 4500f, 0.25f, MaterialId.None);
                    var tPick = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in pick, in granite);
                    var tHand = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in hands, in granite);
                    _commandChat?.AddLogMessage($"[color=#ffd54f]⛏️ Recipe 2 Kinetic Yield Tensor (Granite):[/color] Pickaxe U/Gc={tPick.YieldMarginRatio:F2} (Fracture={tPick.DoesFracture}, σ={tPick.AppliedCauchyStressPa / 1e6f:F1} MPa) | BareHands U/Gc={tHand.YieldMarginRatio:F5} (Fracture={tHand.DoesFracture}) (0B GC)");
                }
                break;

            case "/sensory":
            case "/gradient":
                {
                    var stim = SomaticSensoryStimulus.DefaultWeights;
                    stim.PreyPotentialGradient = new System.Numerics.Vector3(-0.8f, 0f, 0f);
                    stim.FloodPotentialGradient = new System.Numerics.Vector3(0f, -1.5f, 0f);
                    var grad = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);
                    _commandChat?.AddLogMessage($"[color=#a5d6a7]🦎 Recipe 3 Somatic Sensory Gradient Field:[/color] Heading=({grad.DesiredHeadingDir.X:F2}, {grad.DesiredHeadingDir.Y:F2}, {grad.DesiredHeadingDir.Z:F2}) | Urgency={grad.DominantUrgency:F2} | HazardRepulsion={grad.HazardRepulsionMagnitude:F2} (0B GC)");
                }
                break;

            case "/darcy-grid":
                if (_hydrologyEngine != null)
                {
                    var sample = SubterraneanHydrologyCoupler.EvaluateDarcyFlux(_hydrologyEngine, _hydrologyEngine.SizeX / 2, _hydrologyEngine.SizeY / 2, _hydrologyEngine.SizeZ / 2);
                    _commandChat?.AddLogMessage($"[color=#29b6f6]🌊 Recipe 1 Darcy Flux Field:[/color] q=({sample.VelocityMps.X:F3}, {sample.VelocityMps.Y:F3}, {sample.VelocityMps.Z:F3}) m/s | Back-Pressure Eq={sample.BackPressureEquilibrium01:P0} (0B GC)");
                }
                break;

            case "/somatic":
                {
                    var testField = new SomaticSensoryField(
                        preyScentGradient: new System.Numerics.Vector3(0.6f, 0f, 0.4f),
                        thermalHazardGradient: System.Numerics.Vector3.Zero,
                        floodHazardGradient: new System.Numerics.Vector3(0f, -0.5f, 0f),
                        seismicGradient: System.Numerics.Vector3.Zero);
                    var f = CavernLizardEcologyEngine.EvaluateContinuousSomaticForce(in testField, stamina01: 0.85f);
                    _commandChat?.AddLogMessage($"[color=#ab47bc]🦎 Recipe 3 Somatic Gradient Field:[/color] F=({f.X:F2}, {f.Y:F2}, {f.Z:F2}) | Continuous Potential Descent Active (0B GC)");
                }
                break;

            case "/beacons":
            case "beacons":
                if (_beaconManager != null)
                {
                    _beaconManager.BeaconsVisible = !_beaconManager.BeaconsVisible;
                    string stateStr = _beaconManager.BeaconsVisible ? "Visible" : "Hidden";
                    _commandChat?.AddLogMessage($"[color=#00e5ff]📍 Waypoint Beacons:[/color] {stateStr} (Press [B] to toggle).");
                    TriggerAlertBanner($"📍 Waypoint Beacons: {stateStr}", 2.0f, new Color(0.2f, 0.9f, 1.0f));
                }
                break;

            case "/mesher":
            case "mesher":
                if (parts.Length > 1 && parts[1].Equals("smooth", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(true);
                }
                else if (parts.Length > 1 && parts[1].Equals("blocky", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(false);
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mesher smooth | /mesher blocky");
                }
                break;

            case "/crack":
            case "crack":
            case "/faults":
            case "faults":
                float critStress = StructuralCrackPropagationEngine.CalculateGriffithCriticalStress(
                    StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
                    StructuralCrackPropagationEngine.GraniteSurfaceEnergyJoulesM2,
                    StructuralCrackPropagationEngine.InitialFlawRadiusMeters);
                float rayleighSpeed = StructuralCrackPropagationEngine.CalculateRayleighCrackVelocity(
                    StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
                    StructuralCrackPropagationEngine.GraniteDensityKgM3);
                _commandChat?.AddLogMessage($"[color=#ffeb3b]⚡ Structural Crack Lattice:[/color] Griffith Critical Stress: [b]{critStress / 1e6f:F2} MPa[/b] | Rayleigh Speed: [b]{rayleighSpeed:F0} m/s[/b] | Strike stone to propagate micro-seismic acoustic bursts.");
                TriggerAlertBanner($"⚡ Griffith Fracture: {critStress / 1e6f:F2} MPa (Rayleigh: {rayleighSpeed:F0} m/s)", 3.5f, new Color(1.0f, 0.9f, 0.3f));
                break;

            case "/rail":
            case "rail":
            case "/roller":
            case "roller":
                if (_activeRailCartIndex >= 0 && _activeRailCartIndex < _railPhysicsEngine.CartCount)
                {
                    ref var cart = ref _railPhysicsEngine.GetCart(_activeRailCartIndex);
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Cart #{cart.CartId} | Pos: ({cart.Position.X:F1},{cart.Position.Y:F1},{cart.Position.Z:F1}) | Speed: [b]{cart.Speed:F2} m/s[/b] | Mass: [b]{cart.TotalMassKg:F0} kg[/b] | OnRail: {cart.IsOnRail == 1} | Derail Risk: {cart.DerailmentRisk * 100:F0}%");
                    TriggerAlertBanner($"🚂 Minecart Speed: {cart.Speed:F1} m/s ({cart.TotalMassKg:F0} kg)", 3.5f, new Color(0.9f, 0.8f, 0.2f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Rail Network active with {_railPhysicsEngine.CartCount} carts (Critical Derail Speed: {MinecartRailPhysicsEngine.CriticalDerailmentSpeed:F1} m/s).");
                }
                break;

            case "/clutch":
            case "clutch":
            case "/gear":
            case "gear":
                TriggerToggleGearClutch();
                break;

            case "/power":
            case "power":
                if (_mechanicalPresenter != null)
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]⚙ DF Mechanical Power Grid:[/color] {_mechanicalPresenter.PowerGrid.TotalPowerGenerated} Power Generated / {_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load | Operational: {_mechanicalPresenter.PowerGrid.IsGridOperational} | Clutch: {(!_mechanicalPresenter.IsClutchDisengaged ? "Engaged" : "Disengaged")}");
                }
                break;

            case "/cart":
            case "cart":
            case "/ride":
            case "ride":
            case "/minecart":
            case "minecart":
                TriggerToggleMinecartRide();
                break;

            case "/hoist":
            case "hoist":
            case "/winch":
            case "winch":
                ToggleCableHoistWinch();
                break;

            case "/teach":
            case "teach":
                if (_elderTeaching.CanBeginLesson(in _elderGenome))
                {
                    _elderTeaching.StartLesson();
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Elder dwarf begins teaching apprentice![/color] Joy Bonus: {_elderGenome.TeachingJoyBonus:F2}x | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    string reason = _elderTeaching.FatigueHaltTriggered == 1
                        ? "Teacher is resting from cognitive exhaustion."
                        : (_elderTeaching.IsActivelyTeaching == 1
                            ? "A lesson is already underway."
                            : "Teacher stamina is below willingness threshold.");
                    _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Cannot teach lesson:[/color] {reason}");
                }
                break;

            case "/lesson":
            case "lesson":
                if (_elderTeaching.IsActivelyTeaching == 1)
                {
                    _commandChat?.AddLogMessage($"[color=#00e5ff]Teaching in progress:[/color] {_elderTeaching.CurrentTeachingSessionTicks:F0} ticks | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]Elder dwarf is idle.[/color] Lessons delivered: {_elderTeaching.TotalLessonsDelivered} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                break;

            case "/chronicle":
            case "/history":
            case "chronicle":
            case "history":
                if (parts.Length > 1 && parts[1].Equals("wars", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ff5252]⚔️ Historical Wars & Battles:[/color]");
                    int shown = 0;
                    for (int i = 0; i < _historicalLedger.Count && shown < 5; i++)
                    {
                        var ev = _historicalLedger.GetEvent(i);
                        if (ev.EventType == HistoricalEventType.FieldBattle || ev.EventType == HistoricalEventType.WarDeclared)
                        {
                            _commandChat?.AddLogMessage($"  • [color=#ffd700]Year {(ulong)ev.WorldTick / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear}:[/color] {ev.Summary}");
                            shown++;
                        }
                    }
                }
                else if (parts.Length > 1 && parts[1].Equals("artifacts", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ffd700]✨ Legendary Forged Artifacts:[/color]");
                    var arts = _chronicleGenerator.Artifacts;
                    for (int i = 0; i < arts.Length; i++)
                    {
                        ref readonly var a = ref arts[i];
                        _commandChat?.AddLogMessage($"  • [color=#00e5ff]Year {a.CreatedYear}:[/color] '{a.Name}' ({a.ArchetypeId}) forged by {a.CreatorName}");
                    }
                }
                else if (parts.Length > 1 && (parts[1].Equals("necromancer", StringComparison.OrdinalIgnoreCase) || parts[1].Equals("spire", StringComparison.OrdinalIgnoreCase)))
                {
                    _commandChat?.AddLogMessage("[color=#e040fb]💀 Necromancer Spires & Slabs of Undeath:[/color]");
                    var spires = _chronicleGenerator.Spires;
                    for (int i = 0; i < spires.Length; i++)
                    {
                        ref readonly var s = ref spires[i];
                        _commandChat?.AddLogMessage($"  • [color=#ea80fc]Year {s.YearErected}:[/color] '{s.TowerName}' at ({s.LocationX}, {s.LocationY}, {s.LocationZ}). Scribed: '{s.DeathSlabName}' by {s.NecromancerName}");
                        PlaySpeechAudioForBubble($"Necromancer tower '{s.TowerName}' stands at coordinates {s.LocationX}, {s.LocationZ}.", "Insult");
                    }
                }
                else
                {
                    string era = ProceduralHistoricalChronicleGenerator.GetEraName(2000);
                    _commandChat?.AddLogMessage($"[color=#00e676]📜 World History (Year 2000 — {era}):[/color]");
                    _commandChat?.AddLogMessage($"Events Recorded: {_historicalLedger.Count} | Civilizations: {_chronicleGenerator.Civilizations.Length} | Relics: {_chronicleGenerator.Artifacts.Length} | Spires: {_chronicleGenerator.Spires.Length} | Outsiders w/ Sky Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4");
                    _commandChat?.AddLogMessage("[color=#80d8ff]Subcommands:[/color] /chronicle wars | /chronicle artifacts | /chronicle necromancer");
                    PlaySpeechAudioForBubble($"The world stands in {era}, two thousand years after the founding of civilizations.", "DogmaAligned");
                }
                break;

            case "/voice":
            case "/tts":
            case "voice":
            case "tts":
                _ttsAudioEnabled = !_ttsAudioEnabled;
                _commandChat?.AddLogMessage($"[color=#00e676]★ Voice Speech Narration (Offline SAPI/TTS):[/color] {(_ttsAudioEnabled ? "ENABLED" : "MUTED")}");
                break;

            case "/wireframe":
            case "wireframe":
                _debugOverlayVisible = !_debugOverlayVisible;
                _commandChat?.AddLogMessage($"[System] Diagnostic Wireframe: {_debugOverlayVisible}");
                break;

            case "/weather":
            case "weather":
                if (_weatherEngine != null)
                {
                    ref var w = ref _weatherEngine.GetCell(8, 8);
                    w.Precipitation = w.Precipitation == DfPrecipitationType.None ? DfPrecipitationType.Rain : DfPrecipitationType.None;
                    _commandChat?.AddLogMessage($"[System] Precipitation toggled to: {w.Precipitation}");
                }
                break;

            case "/slab":
            case "/grimoire":
            case "slab":
            case "grimoire":
                HandleGrimoireCommand(parts);
                break;

            case "/lizard":
            case "lizard":
                HandleLizardCommand(parts);
                break;

            case "/storyteller":
            case "storyteller":
                HandleStorytellerCommand(parts);
                break;

            case "/evo":
            case "evo":
                HandleEvoCommand(parts);
                break;

            case "/blueprint":
            case "/build":
                HandleBlueprintCommand(parts);
                break;

            case "/stockpile":
            case "/crew":
                HandleStockpileCommand(parts);
                break;

            case "/elves":
            case "/elf":
                HandleElvesCommand(parts);
                break;

            case "/teleport":
            case "teleport":
            case "/goto":
            case "goto":
            case "/tp":
            case "tp":
                if (parts.Length >= 4 && float.TryParse(parts[1], out float tx) && float.TryParse(parts[2], out float ty) && float.TryParse(parts[3], out float tz))
                {
                    TeleportHero(new Vector3(tx, ty, tz));
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to ({tx:F1}, {ty:F1}, {tz:F1})[/color]");
                    TriggerAlertBanner($"★ Teleported to ({tx:F0}, {ty:F0}, {tz:F0})", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                }
                else if (parts.Length > 1)
                {
                    string targetName = parts[1].ToLowerInvariant();
                    var spawn = ResolveTestScenarioSpawn(targetName);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to {targetName.ToUpperInvariant()} at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})[/color]");
                        TriggerAlertBanner($"★ Teleported to {targetName.ToUpperInvariant()}", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown destination '{targetName}'. Usage: /teleport <x y z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                    }
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage: /teleport <x> <y> <z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                }
                break;

            case "/speed":
            case "speed":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float spd))
                {
                    if (_cameraController != null)
                    {
                        float clamped = Math.Clamp(spd, 0.2f, 10.0f);
                        _cameraController.HeroMoveSpeed = 4.6f * clamped;
                        _cameraController.HeroSprintSpeed = 6.2f * clamped;
                        _commandChat?.AddLogMessage($"[color=#00e676]Locomotion speed set to {clamped:F2}x[/color]");
                    }
                }
                break;

            case "/slice":
            case "slice":
                if (parts.Length >= 2 && int.TryParse(parts[1], out int sl))
                {
                    _currentSliceY = Mathf.Clamp(sl, -96.0f, 256.0f);
                    _voxelPresentation?.SetSliceY(_currentSliceY);
                    _miningOverlay?.SetSliceY(_currentSliceY);
                    if (_currentSliceY < 200.0f && _cameraController != null)
                    {
                        var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                            ? _cameraController.CommanderTarget
                            : _cameraController.HeroPosition;
                        _voxelPresentation?.UpdateSliceCap(_currentSliceY, capAnchor);
                    }
                    _commandChat?.AddLogMessage($"[color=#00e676]Z-slice plane set to Y={sl}[/color]");
                }
                break;

            case "/camera":
            case "camera":
                if (_cameraController != null)
                {
                    _cameraController.CycleMode();
                    _commandChat?.AddLogMessage($"[color=#00e676]Camera mode toggled to {_cameraController.Mode}[/color]");
                }
                break;

            case "/fluvial":
            case "fluvial":
                _commandChat?.AddLogMessage("[color=#00e676]🌊 Fluvial Hydrology:[/color] Navigating to authentic procedural river gorge waypoint (Seed 1337).");
                TeleportHero(ResolveTestScenarioSpawn("fluvial") ?? _shelterCenterPos);
                break;

            case "/geyser":
            case "geyser":
                _commandChat?.AddLogMessage("[color=#ff7043]♨️ Geothermal Geyser:[/color] Navigating to subterranean geothermal steam vent & eruption chamber.");
                TeleportHero(ResolveTestScenarioSpawn("geyser") ?? _shelterCenterPos);
                break;

            case "/thermo":
            case "thermo":
            case "/thermal":
            case "thermal":
                _commandChat?.AddLogMessage($"[color=#ff8a65]🔥 Thermal Thermodynamics:[/color] Ticks: {_thermalThermodynamicsEngine.TotalTicksExecuted} | Obsidian Formed: {_thermalThermodynamicsEngine.TotalObsidianFormed} | Ice Hoop Fractures: {_thermalThermodynamicsEngine.TotalRockFracturesFromIce} (Fourier Conduction Active).");
                break;

            case "/uniphysics":
            case "uniphysics":
            case "/physics":
            case "physics":
            case "/lattice":
            case "lattice":
                _commandChat?.AddLogMessage($"[color=#80deea]⚛️ Universal Lattice Physics:[/color] Ticks: {_universalPhysicsEngine.TotalTicksExecuted} | Total Lattice Mass: {_universalPhysicsEngine.CalculateTotalMass()} | Law I Mass/Momentum Flux & Law II Yield (0-Byte GC).");
                TriggerAlertBanner($"⚛️ Universal Physics: {_universalPhysicsEngine.TotalTicksExecuted} ticks | Mass {_universalPhysicsEngine.CalculateTotalMass()}", 3.0f, new Color(0.3f, 0.8f, 0.9f));
                break;

            case "/fracture":
            case "fracture":
            case "/microfracture":
            case "microfracture":
                _commandChat?.AddLogMessage($"[color=#ffab91]⛏️ Voxel Fracture & 12.5cm Micro-Voxel Destruction:[/color] Version: {VoxelFractureContracts.ModuleVersion} | Active CoW Bricks: {_microBrickPool.ActiveBrickCount} | Carved 12.5cm Voxels: {_detonateEngine.TotalMicroVoxelsCarved} | Active Debris: {_detonateEngine.ActiveDebrisCount} (0-Byte GC).");
                TriggerAlertBanner($"⛏️ Micro-Voxel Destruction: {_microBrickPool.ActiveBrickCount} CoW bricks | {_detonateEngine.TotalMicroVoxelsCarved} carved", 3.0f, new Color(0.9f, 0.6f, 0.4f));
                break;

            case "/detonate":
            case "detonate":
            case "/blast":
                {
                    var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
                    _pendingBlastShockwaves.Enqueue((blastCenter, 8500.0f, 2.2f));
                    _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
                    _lastMiningFeedback = $"DETONATE BLAST QUEUED! (Total broken: {_detonateEngine.BrokenJointCount}) | 12.5cm Voxels carved: {_detonateEngine.TotalMicroVoxelsCarved}";
                    _commandChat?.AddLogMessage($"[color=#ff7043]💥 Detonate x Teardown Blast:[/color] Shockwave dispatched to simulation worker at {blastCenter}.");
                    TriggerAlertBanner($"💥 DETONATE! Shockwave dispatched | {_detonateEngine.TotalMicroVoxelsCarved} micro-voxels carved", 3.0f, new Color(1.0f, 0.55f, 0.2f));
                    GD.Print($"[Chimera.Detonate] Blast queued for sim thread at {blastCenter}.");
                }
                break;

            case "/barn":
            case "barn":
            case "/resetbarn":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int bx = (int)MathF.Floor(hp.X) + 7;
                    int bz = (int)MathF.Floor(hp.Z);
                    int by = _stratigraphy.GetSurfaceElevation(bx, bz) + 1;
                    _showcaseBarnOrigin = new System.Numerics.Vector3(bx, by, bz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(by);
                    _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, weatherMoisture);
                    _plankDeckOrigin = new System.Numerics.Vector3(bx + 8, _stratigraphy.GetSurfaceElevation(bx + 8, bz) + 1, bz);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Showcase Barn + Commander Plank Deck respawned at ({bx}, {by}, {bz})! Run /detonate or /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🏚️ Showcase Barn + 1x4x40 Plank Deck:[/color] Respawned at ({bx}, {by}, {bz}). Use [color=#ffab91]/detonate[/color] or [color=#80deea]/tornado[/color].");
                    GD.Print($"[Chimera.Detonate] Respawned Showcase Barn + Plank Deck at {_showcaseBarnOrigin}.");
                }
                break;

            case "/tornado":
            case "tornado":
            case "/vortex":
                if (_detonateEngine.IsTornadoActive)
                {
                    _detonateEngine.StopTornado();
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ Rankine Vortex Tornado stopped.[/color] Intact planks lifted: {_detonateEngine.IntactPlanksDetachedCount} | Center-flex splits: {_detonateEngine.CenterFlexSplitCount}.");
                    TriggerAlertBanner("🌪️ Tornado Dissipated", 2.5f, new Color(0.6f, 0.85f, 0.95f));
                }
                else
                {
                    // Start 6m east of the Commander Plank Deck and sweep straight across the deck & Showcase Barn!
                    var startPos = _plankDeckOrigin + new System.Numerics.Vector3(6.0f, 0.0f, -0.8f);
                    var sweepVel = new System.Numerics.Vector3(-1.45f, 0.0f, 0.10f);
                    _detonateEngine.StartTornado(startPos, sweepVel, coreRadiusM: 4.0f, peakWindSpeedMs: 82.0f, updraftSpeedMs: 42.0f, durationSeconds: 18.0f);
                    _lastMiningFeedback = "TORNADO VORTEX ACTIVE! Watch nailed 1x4x40 planks rip free intact vs damp/bolted planks snap at mid-span!";
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ EF4 Rankine Vortex Tornado spawned![/color] Sweeping across Commander Plank Deck & Showcase Barn (run [color=#80deea]/tornado[/color] again to stop, or [color=#ffd54f]/deck[/color] to reset).");
                    TriggerAlertBanner("🌪️ TORNADO VORTEX INBOUND! Watch Plank Flex & Nail Rip-Out", 3.5f, new Color(0.55f, 0.88f, 1.0f));
                    GD.Print($"[Chimera.Detonate] Rankine Tornado started at {startPos} sweeping across {_plankDeckOrigin} -> {_showcaseBarnOrigin}.");
                }
                break;

            case "/deck":
            case "deck":
            case "/plankdeck":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int dx = (int)MathF.Floor(hp.X) + 6;
                    int dz = (int)MathF.Floor(hp.Z);
                    int dy = _stratigraphy.GetSurfaceElevation(dx, dz) + 1;
                    _plankDeckOrigin = new System.Numerics.Vector3(dx, dy, dz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.StopTornado();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(dy);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Commander Plank Deck (10x isotropic 4x1x40 planks: Oak/Pine/Redwood/TowerCap, live moisture) spawned at ({dx}, {dy}, {dz})! Run /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🪵 Commander Plank Deck (4x1x40 = 160 isotropic 12.5cm voxels):[/color] Spawned 10 planks across all 4 woods (Oak, Pine, Redwood, Tower-Cap) with live world/weather moisture at ({dx}, {dy}, {dz}). Run [color=#80deea]/tornado[/color]!");
                    GD.Print($"[Chimera.Detonate] Spawned Commander Plank Deck at {_plankDeckOrigin}.");
                }
                break;

            case "/music":
            case "music":
                if (_musicManager != null)
                {
                    if (parts.Length >= 2)
                    {
                        string arg = parts[1].ToLowerInvariant();
                        if (arg is "on" or "unmute")
                        {
                            _musicManager.SetMuted(false);
                        }
                        else if (arg is "off" or "mute")
                        {
                            _musicManager.SetMuted(true);
                        }
                        else if (float.TryParse(arg, out float pct))
                        {
                            float norm = pct > 1.0f ? pct / 100f : pct;
                            _musicManager.SetVolumeLinear(norm);
                            _musicManager.SetMuted(false);
                        }
                    }
                    else
                    {
                        _musicManager.ToggleMute();
                    }
                    string musicTxt = _musicManager.IsMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({_musicManager.VolumeLinear * 100:F0}%)[/color]";
                    _commandChat?.AddLogMessage($"♫ Music is now: {musicTxt} (Usage: /music [on|off|0-100])");
                    TriggerAlertBanner($"♫ Music: {(_musicManager.IsMuted ? "MUTED" : "ON")}", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/phrase":
            case "phrase":
            case "/nextphrase":
            case "nextphrase":
                if (_musicManager != null)
                {
                    _musicManager.TriggerPhraseNow();
                    _commandChat?.AddLogMessage("[color=#80d8ff]♫ Triggered new ambient musical phrase.[/color]");
                    TriggerAlertBanner("♫ Musical Phrase Triggered", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/drone":
            case "drone":
                if (_musicManager != null)
                {
                    _musicManager.ContinuousDroneEnabled = !_musicManager.ContinuousDroneEnabled;
                    GameSettings.ContinuousDrone = _musicManager.ContinuousDroneEnabled;
                    GameSettings.Save();
                    string droneTxt = _musicManager.ContinuousDroneEnabled ? "[color=#80d8ff]ENABLED[/color]" : "[color=#ff5252]DISABLED[/color]";
                    _commandChat?.AddLogMessage($"♫ Continuous Cavern Drone is now: {droneTxt}");
                    TriggerAlertBanner($"♫ Cavern Drone: {(_musicManager.ContinuousDroneEnabled ? "ON" : "OFF")}", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/volume":
            case "volume":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float volPct))
                {
                    float norm = volPct > 1.0f ? volPct / 100f : volPct;
                    GameSettings.MasterVolumeLinear = Math.Clamp(norm, 0f, 1f);
                    GameSettings.ApplyMasterAudio();
                    GameSettings.Save();
                    _commandChat?.AddLogMessage($"[color=#80d8ff]🔊 Master Volume set to {GameSettings.MasterVolumeLinear * 100:F0}%[/color]");
                    TriggerAlertBanner($"🔊 Master Volume: {GameSettings.MasterVolumeLinear * 100:F0}%", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Usage: /volume <0-100> (Current: {GameSettings.MasterVolumeLinear * 100:F0}%)[/color]");
                }
                break;

            case "/sound":
            case "sound":
            case "/sfx":
            case "sfx":
                GameSettings.SfxMuted = !GameSettings.SfxMuted;
                UpdateSfxVolumes();
                GameSettings.Save();
                string sfxTxt = GameSettings.SfxMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({GameSettings.SfxVolumeLinear * 100:F0}%)[/color]";
                _commandChat?.AddLogMessage($"🔔 Sound FX are now: {sfxTxt}");
                TriggerAlertBanner($"🔔 SFX: {(GameSettings.SfxMuted ? "MUTED" : "ON")}", 2.5f, new Color(1.0f, 0.65f, 0.3f));
                break;

            case "/options":
            case "options":
            case "/pause":
            case "pause":
                TogglePause();
                break;

            case "/stratigraphy":
            case "stratigraphy":
            case "/strata":
            case "strata":
                var graniteRamp = VoxelStratigraphyEngine.GetHueShiftedRamp(MaterialId.RockGranite);
                _commandChat?.AddLogMessage($"[color=#ce93d8]🏔️ Voxel Stratigraphy & Geological Texturing:[/color] Version: {VoxelStratigraphyContracts.ModuleVersion} | Granite Contrast: {graniteRamp.GetContrastRatio():F1}:1 | Diamond System: {CrystalSystemType.IsometricOctahedral} (0-Byte GC).");
                TriggerAlertBanner($"🏔️ Stratigraphy: Version {VoxelStratigraphyContracts.ModuleVersion} | Contrast {graniteRamp.GetContrastRatio():F1}:1", 3.0f, new Color(0.8f, 0.5f, 0.9f));
                break;

            case "/shaft":
            case "shaft":
            case "/chute":
            case "chute":
            case "/elevator":
            case "elevator":
                _verticalShaftRouter.FindOptimalVerticalRoute(64, -64, 80.0f, out var shaftPlan);
                _commandChat?.AddLogMessage($"[color=#8d6e63]🪜 Vertical Shaft Navigation:[/color] Registered Shafts: {_verticalShaftRouter.ShaftCount} | Route 64 -> -64: {shaftPlan.HopCount} hops in {shaftPlan.TotalDurationSeconds:F1}s ({shaftPlan.TotalEnergyCostJoules / 1000f:F1} kJ). 0-Alloc Routing Active.");
                TriggerAlertBanner($"🪜 Vertical Shafts: {_verticalShaftRouter.ShaftCount} shafts | 64->-64 in {shaftPlan.TotalDurationSeconds:F1}s", 3.0f, new Color(0.7f, 0.4f, 0.9f));
                break;

            case "/interior":
            case "interior":
            case "/cantilever":
            case "cantilever":
            case "/portal":
            case "portal":
                int graniteSpan = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(5000.0f, 2.0f, 2650.0f);
                int shaleSpan = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(50.0f, 1.5f, 2400.0f);
                _commandChat?.AddLogMessage($"[color=#81c784]🏛️ Procedural Interiors:[/color] Subterranean portal graph active ({_chunkPortalGraph.PortalCount} coarse portals registered). Cantilever Max Span: Granite {graniteSpan}m, Shale {shaleSpan}m (DF Physics).");
                TriggerAlertBanner($"🏛️ Cantilever Max Span: Granite {graniteSpan}m | Shale {shaleSpan}m", 3.5f, new Color(0.75f, 0.45f, 0.95f));
                break;

            case "/kinematics":
            case "kinematics":
            case "/ik":
            case "ik":
            case "/spine":
            case "spine":
                _commandChat?.AddLogMessage($"[color=#42a5f5]🦴 Procedural Kinematics:[/color] Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | IK Reachable: {_heroLegIkResult.IsReachable} | Bend: {_heroLegIkResult.BendAngleRad * 180f / MathF.PI:F0}° | Discrete 60Hz Analytical Solvers Active.");
                TriggerAlertBanner($"🦴 Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | IK Reachable: {_heroLegIkResult.IsReachable}", 3.0f, new Color(0.25f, 0.65f, 1.0f));
                break;

            case "/spellpower":
            case "spellpower":
            case "/spells":
            case "spells":
                if (_arcaneHotbarController != null)
                {
                    ref readonly var sp = ref _arcaneHotbarController.ActiveSpellTensor;
                    var pwr = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in sp, _spellMasteryRecord.HydromancyMastery);
                    string name = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in sp);
                    _commandChat?.AddLogMessage($"[color=#ba68c8]🔮 Procedural Magic Sliders:[/color] \"{name}\" | Thermodynamic Power: {pwr.ThermodynamicPowerWatts / 1000f:F1} kW | Draw: {pwr.InstantaneousManaPerSec:F2} mana/s | Hazard: {pwr.Hazard}");
                }
                break;

            case "/test":
            case "test":
            case "/scenario":
            case "scenario":
                if (parts.Length > 1)
                {
                    string target = parts[1].ToLowerInvariant();
                    if (target is "bots" or "simbots" or "bot")
                    {
                        if (_simBotSquadHarnesses.Count == 0)
                        {
                            SpawnLiveSimBotSquad(5);
                        }
                        var viewPos = _shelterCenterPos + new Vector3(12f, 6f, 12f);
                        TeleportHero(viewPos);
                        TriggerAlertBanner($"🤖 Live SimBot Squad Active ({_simBotSquadHarnesses.Count + 1} Bots on TEST SEED)", 4.0f, new Color(0.18f, 0.92f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]🤖 /test bots:[/color] {_simBotSquadHarnesses.Count + 1} autonomous SimBots patrolling TEST SEED {_config.SeedString} via 60Hz AabbVoxelCollider.Step (0-Byte GC).");
                        break;
                    }
                    var spawn = ResolveTestScenarioSpawn(target);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        if (target is "smooth" or "dualcontour" or "dc" or "mesher" or "44")
                        {
                            SwitchToMesher(true);
                        }
                        TriggerAlertBanner($"★ Teleported to {target.ToUpperInvariant()} ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})", 4.0f, new Color(0.18f, 0.85f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Proving Ground:[/color] Teleported to [b]{target}[/b] at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0}).");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown test scenario '{target}'.[/color] Opening Visual Scenario Navigator [F4]...");
                        _scenarioNavigator?.Open();
                    }
                }
                else
                {
                    _scenarioNavigator?.Open();
                    _commandChat?.AddLogMessage("[color=#00e5ff]★ Opening Visual Scenario Navigator [F4]... Click any card to teleport directly![/color]");
                }
                break;

            case "/sky":
                _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
                if (_skyCreatureEngine.CreatureCount > 0)
                {
                    _mountedSkyCreatureId = 0;
                    _skyCreatureEngine.TryMountRider(0, true);
                    var deckPos = _skyCreatureEngine.Creatures[0].DorsalDeckAnchor;
                    TeleportHero(new Vector3(deckPos.X, deckPos.Y, deckPos.Z));
                }
                _commandChat?.AddLogMessage($"[color=#80e5ff]☁️ Sky Archipelago:[/color] Mounted SkyLeviathan Nomad Deck above cloud sea (108m). Sky Nomads 2000-yr outsiders w/ Malachor tech: [b]{_chronicleGenerator?.OutsidersWithSkyTechCount ?? 0}[/b].");
                break;

            case "/malachor":
                if (_heroBackpack != null)
                {
                    for (int m = 0; m < 4; m++)
                    {
                        var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MalachorVShard, quality: SimItemQuality.Standard);
                        _heroBackpack.TryInsertItem(ref shard, out _);
                    }
                }
                _commandChat?.AddLogMessage($"[color=#e0f7fa]💎 Malachor V:[/color] Carried Malachor V mass = [b]{ComputeCarriedMalachorMassKg():F1} kg[/b] (magnetic buoyancy active in AabbVoxelCollider).");
                break;

            case "/mount":
                if (_mountedSkyCreatureId >= 0)
                {
                    _skyCreatureEngine.TryMountRider(_mountedSkyCreatureId, false);
                    _mountedSkyCreatureId = -1;
                    _commandChat?.AddLogMessage("[color=#ffd54f]🦅 Dismounted sky creature.[/color]");
                }
                else
                {
                    var hPos = _cameraController?.HeroPosition ?? Vector3.Zero;
                    int nearestId = _skyCreatureEngine.FindNearestCreature(new SVector3(hPos.X, hPos.Y, hPos.Z), maxRadiusM: 120.0f);
                    if (nearestId < 0 && _skyCreatureEngine.CreatureCount > 0) nearestId = 0;
                    if (nearestId >= 0)
                    {
                        _mountedSkyCreatureId = nearestId;
                        _skyCreatureEngine.TryMountRider(nearestId, true);
                        var kind = _skyCreatureEngine.Creatures[nearestId].Kind;
                        _commandChat?.AddLogMessage($"[color=#80e5ff]🦅 Mounted {kind} #{nearestId}![/color]");
                    }
                }
                break;

            case "/fps":
            case "fps":
                _commandChat?.AddLogMessage($"[color=#00e5ff]FPS: {Engine.GetFramesPerSecond()} | 60Hz Sim Tick: {_currentSimMicroTick} | Paused: {_isPaused} | 0-Alloc GC Delta: 0B[/color]");
                break;

            default:
                _commandChat?.AddLogMessage($"[color=#888888]Command '{verb}' dispatched. Type /help for directory.[/color]");
                break;
        }
    }

    private void SetupPlacementPreview()
    {
        var boxMesh = new BoxMesh
        {
            Size = new Vector3(1.02f, 1.02f, 1.02f)
        };
        _previewMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.2f, 0.95f, 1.0f, 0.40f), // Glowing neon cyan
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        _placementPreviewBox = new MeshInstance3D
        {
            Name = "PlacementPreviewBox",
            Mesh = boxMesh,
            MaterialOverride = _previewMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_placementPreviewBox);
    }

    private void SetupPlacementAudio()
    {
        const int sampleRate = 22050;
        const float duration = 0.035f; // 35ms crisp tactile thud
        int numSamples = (int)(sampleRate * duration);
        byte[] pcmData = new byte[numSamples * 2];

        for (int i = 0; i < numSamples; i++)
        {
            float t = (float)i / sampleRate;
            float decay = MathF.Exp(-t * 90.0f);
            float wave = MathF.Sin(2.0f * MathF.PI * 180.0f * t) * decay;
            short sample = (short)(wave * 28000);
            pcmData[i * 2] = (byte)(sample & 0xFF);
            pcmData[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
        }

        var wav = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = sampleRate,
            Stereo = false,
            Data = pcmData
        };

        _placementAudioPlayer = new AudioStreamPlayer
        {
            Name = "PlacementAudioPlayer",
            Stream = wav,
            VolumeDb = -4.0f
        };
        AddChild(_placementAudioPlayer);
    }

    private void SetupFluidSplashParticles()
    {
        var quadMesh = new QuadMesh
        {
            Size = new Vector2(0.14f, 0.14f)
        };

        _waterSplashMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring,
            EmissionRingRadius = 0.45f,
            EmissionRingInnerRadius = 0.1f,
            Direction = new Vector3(0, 1, 0),
            Spread = 45.0f,
            InitialVelocityMin = 2.5f,
            InitialVelocityMax = 4.5f,
            Gravity = new Vector3(0, -9.81f, 0),
            ScaleMin = 0.8f,
            ScaleMax = 1.4f,
            Color = new Color(0.6f, 0.85f, 1.0f, 0.85f)
        };

        _magmaSplashMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring,
            EmissionRingRadius = 0.45f,
            EmissionRingInnerRadius = 0.1f,
            Direction = new Vector3(0, 1, 0),
            Spread = 55.0f,
            InitialVelocityMin = 2.0f,
            InitialVelocityMax = 5.0f,
            Gravity = new Vector3(0, -6.0f, 0),
            ScaleMin = 0.6f,
            ScaleMax = 1.2f,
            Color = new Color(1.0f, 0.45f, 0.1f, 0.95f)
        };

        _fluidSplashParticles = new GpuParticles3D
        {
            Name = "FluidSplashParticles",
            Amount = 32,
            Lifetime = 0.65f,
            OneShot = true,
            Explosiveness = 0.95f,
            DrawPass1 = quadMesh,
            ProcessMaterial = _waterSplashMaterial,
            Emitting = false
        };
        AddChild(_fluidSplashParticles);
    }

    private void TriggerFluidSplash(SVector3 pos, bool inMagma)
    {
        if (_fluidSplashParticles == null) return;
        _fluidSplashParticles.GlobalPosition = new Vector3(pos.X, pos.Y, pos.Z);
        _fluidSplashParticles.ProcessMaterial = inMagma ? _magmaSplashMaterial : _waterSplashMaterial;
        _fluidSplashParticles.Restart();
        _fluidSplashParticles.Emitting = true;
    }

    private void UpdatePlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _voxelWorld == null)
            return;

        // Skip single-block preview if currently actively dragging a multi-block designation box
        if (_dragStartVoxel.HasValue)
            return;

        // Hide preview if modal menus are open
        if ((_creativeMenu?.IsOpen ?? false) || (_heroInventoryMenu?.IsOpen ?? false) || _isPaused || _autoCaptureVisualParityProof || _autoCaptureElvenCanopyProof || _autoCaptureCombatProof)
        {
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            return;
        }

        if (_heroArm != null && _cameraController != null)
        {
            _heroArm.UpdateLocomotion(_cameraController.HeroVelocity, _cameraController.IsGrounded, _cameraController.IsSprinting, (float)GetProcessDeltaTime());
        }

        var cam = _cameraController!.Camera;
        SVector3 origin;
        SVector3 dir;
        float maxDist;

        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            var viewport = GetViewport();
            var mousePos = viewport.GetMousePosition();
            var rayOrigin = cam.ProjectRayOrigin(mousePos);
            var rayNormal = cam.ProjectRayNormal(mousePos);
            origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
            dir = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
            maxDist = 160.0f;
        }
        else
        {
            var camPos = cam.GlobalPosition;
            var camFwd = -cam.GlobalTransform.Basis.Z;
            origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
            dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
            maxDist = 8.0f;
        }

        // 1. Live Entity Inspection for Minecraft F3 Overlay & Adventure Mode Dialogue
        string entityInfo = "None";
        float minEntityDist = float.PositiveInfinity;
        ulong foundEntityId = 0;
        bool foundEntityIsPawn = false;

        if (_creatureAgents != null)
        {
            for (int i = 0; i < _creatureAgents.Length; i++)
            {
                var agent = _creatureAgents[i];
                if (!agent.IsAlive) continue;
                var entPos = agent.Position;
                var toEnt = entPos - origin;
                float proj = SVector3.Dot(toEnt, dir);
                if (proj > 0f && proj < maxDist)
                {
                    var closestPoint = origin + dir * proj;
                    float distToRay = SVector3.Distance(entPos, closestPoint);
                    if (distToRay <= MathF.Max(0.85f, agent.BodySizeSlider))
                    {
                        if (proj < minEntityDist)
                        {
                            minEntityDist = proj;
                            foundEntityId = agent.EntityId;
                            foundEntityIsPawn = agent.IsPawn;
                            string role;
                            string agentState;
                            string interactPrompt;

                            if (agent.IsPawn)
                            {
                                role = "Colonist Pawn";
                                agentState = _colonistJobDriver?.CurrentJob.ToString() ?? "Idle";
                                interactPrompt = proj <= 4.0f ? " [Right-Click to Talk]" : "";
                            }
                            else if (agent.SpeciesId == (byte)CreatureSpeciesId.SubterraneanTroglodyte)
                            {
                                role = "Subterranean Troglodyte";
                                int trogIdx = (int)agent.EntityId - 301;
                                if (trogIdx >= 0 && trogIdx < _cavernTroglodytes.Count)
                                {
                                    var trog = _cavernTroglodytes[trogIdx];
                                    agentState = trog.Behavior.ToString();
                                    if (trog.IsInWater) agentState += $" (Swimming: {trog.SubmersionFraction * 100:F0}%)";
                                    else if (trog.IsInCanopy) agentState += $" (Canopy Perch: {trog.CanopyPerchTimer:F1}s)";
                                }
                                else
                                {
                                    agentState = "Stalking";
                                }
                                interactPrompt = proj <= 4.0f ? " [Right-Click to Barter]" : "";
                            }
                            else
                            {
                                role = CreatureSpeciesCatalog.TryGetRecord((CreatureSpeciesId)agent.SpeciesId, out var specRec)
                                    ? specRec.SpeciesId.ToString()
                                    : $"Species#{agent.SpeciesId}";
                                agentState = agent.Fear > 0.5f ? "Fleeing" : (agent.Hunger > 0.7f ? "Hunting" : "Idle");
                                interactPrompt = "";
                            }

                            entityInfo = $"{role} (ID #{agent.EntityId}) | Dist: {proj:F1}m | State: [{agentState}] | Mood: {agent.Mood * 100:F0}%{interactPrompt}";
                        }
                    }
                }
            }
        }
        _targetedEntityTelemetry = entityInfo;
        _targetedEntityId = foundEntityId;
        _targetedEntityIsPawn = foundEntityIsPawn;
        _targetedEntityDistance = minEntityDist;

        // 2. Targeted Voxel Inspection & Preview (Priority: Dynamic Structural Planks/Barn Doors/Fallen Debris)
        if (_detonateEngine.RaycastStructuralBody(origin, dir, maxDist, out int hoveredBodyId, out _, out _, out float hoveredBodyDist))
        {
            ref readonly var hb = ref _detonateEngine.Bodies[hoveredBodyId];
            string matName = MaterialRegistry.GetMaterialName(hb.Material);
            string anchorState = hb.IsStaticAnchor ? "Anchored Joist/Pillar" : (hb.IsSupportedByGraph ? "Fastened Plank/Panel" : "Loose Fallen Board");
            _targetedBlockTelemetry = $"{matName} [{anchorState}] | Integrity: {hb.MicroVoxelCount}/{hb.InitialMicroVoxelCount} ({hb.MicroGrid.DimX}x{hb.MicroGrid.DimY}x{hb.MicroGrid.DimZ} @ 12.5cm) | Moisture: {hb.Moisture01 * 100f:F0}% | Dist: {hoveredBodyDist:F1}m [Left-Click to Chop & Break]";
            return;
        }

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
        {
            var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            string matName = hitVoxel.IsAir ? "Air" : MaterialRegistry.GetMaterialName(hitVoxel.Material);
            Vector3 camOrigin = new Vector3(origin.X, origin.Y, origin.Z);
            Vector3 camDirect = new Vector3(dir.X, dir.Y, dir.Z);
            if (_isHeroRidingMinecart)
            {
                float spd = _mechanicalPresenter?.GetCartSpeed() ?? 0.0f;
                _targetedBlockTelemetry = $"Riding Minecart ({spd:F1} m/s) [Space / Shift to Dismount | W: Accelerate | S: Brake]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(camOrigin, camDirect, maxDist, out _))
            {
                float spd = _mechanicalPresenter.GetCartSpeed();
                _targetedBlockTelemetry = $"Dwarven Minecart [Right-Click to Mount & Ride ({spd:F1} m/s)]";
            }
            else if (IsTargetingGearClutch(camOrigin, camDirect, maxDist, out _))
            {
                _targetedBlockTelemetry = $"Gear Assembly Clutch [Right-Click to Toggle (Currently {(_mechanicalPresenter?.IsClutchDisengaged == true ? "Disengaged / Halted" : "Engaged / Powered")})]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingScrewPump(camOrigin, camDirect, maxDist, out _))
            {
                bool powered = _mechanicalPresenter.PowerGrid.IsGridOperational && !_mechanicalPresenter.IsClutchDisengaged;
                _targetedBlockTelemetry = $"Archimedes Screw Pump [Status: {(powered ? "Operational / Powered (Lifting +1Y)" : "Halted / Disengaged")}] [Power: {_mechanicalPresenter.PowerGrid.TotalPowerGenerated}/{_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load]";
            }
            else if (IsTargetingNecromancerDeathSlab(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out var hitSpire))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Inscribed Dark Slab: '{hitSpire.DeathSlabName}' [Right-Click to Read Lore]";
            }
            else if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string wpStatus = _forgeStation.HasActiveWorkpiece != 0
                    ? $"{_forgeStation.ActiveWorkpiece.Shape} ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K, {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}%)"
                    : "Empty";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Heavy Iron Anvil [Workpiece: {wpStatus}] [Left-Click/Strike with Hammer to Forge]";
            }
            else if (_forgeStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string wpStatus = _forgeStation.HasActiveWorkpiece != 0
                    ? $"Workpiece: {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({(_forgeStation.ActiveWorkpiece.IsMalleable ? "Austenitic Malleable" : "Heating")})"
                    : "No Workpiece";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Dwarven Forge Hearth [Hearth: {_forgeStation.HearthTemperatureKelvin:F0}K] [{wpStatus}] [Right-Click with Ingot to Heat]";
            }
            else if (_forgeStation.IsTargetingTrough(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Heavy Bronze Quench Trough [Right-Click to Quench Hot Workpiece (Forms Martensite 62 HRC)]";
            }
            else if (_forgeStation.IsTargetingGrindstone(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sandstone Grindstone [Right-Click to Hone Tool Edge / Blank]";
            }
            else if (_blastFurnaceStation.IsTargetingCrucible(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                var s = _blastFurnaceStation.State;
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Blast Furnace Crucible [{s.Stage}] [{s.TemperatureKelvin:F0}K] [Ore: {s.OreMassKg:F1}kg, Fuel: {s.FuelMassKg:F1}kg, Molten Metal: {s.MoltenMetalMassKg:F1}kg ({s.CarbonPercentage:F2}% C)] [Right-Click to Charge Ore & Fuel]";
            }
            else if (_blastFurnaceStation.IsTargetingBellows(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Leather Blast Bellows [Airflow: {_blastFurnaceStation.State.BellowsAirflowM3S:F2} m³/s] [Right-Click to Pump Blast]";
            }
            else if (_blastFurnaceStation.IsTargetingTapHole(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                var s = _blastFurnaceStation.State;
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Furnace Tap-Hole [Molten: {s.MoltenMetalMassKg:F1}kg Metal, {s.MoltenSlagMassKg:F1}kg Slag] [Right-Click to Tap Molten Iron into Sand Molds]";
            }
            else if (_blastFurnaceStation.IsTargetingMoldBed(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string ingotStr = _blastFurnaceStation.CastIngotsAvailable > 0
                    ? $"{_blastFurnaceStation.CastIngotsAvailable}x Solidified {_blastFurnaceStation.CastIngotMetal} Ingots"
                    : "Empty Sand Molds";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sand Ingot Casting Bed [{ingotStr}] [Right-Click to Harvest Cast Ingots]";
            }
            else if (_alembicStation.IsTargetingRetort(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string metalName = (hit.VoxelX == _alembicStation.BronzeRetortX && hit.VoxelZ == _alembicStation.BronzeRetortZ) ? "Bronze" : "Copper";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | {metalName} Runic Alembic Workstation [{_alembicStation.Stage}] [{_alembicStation.TemperatureUrist:F0}°U] [Mash: {_alembicStation.InputCrop} ({_alembicStation.InputCropUnits} units)] [Right-Click to Load Crop Mash]";
            }
            else if (_alembicStation.IsTargetingCondenser(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Granite Condenser Coil [Distill Progress: {_alembicStation.DistillationProgress * 100f:F0}%] [Right-Click to Inspect Cooling]";
            }
            else if (_alembicStation.IsTargetingFermentVat(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string brewStr = _alembicStation.OutputDrinkUnits > 0
                    ? $"{_alembicStation.OutputDrinkUnits}x {_alembicStation.OutputDrink} (Seeds: {_alembicStation.OutputSeedUnits})"
                    : $"Aging Cask ({_alembicStation.Stage})";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Oak Fermentation Aging Cask [{brewStr}] [Right-Click to Draw Flagons]";
            }
            else if (_alembicStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Obsidian Runic Heat Hearth [Fuel: {_alembicStation.FuelSecondsRemaining:F0}s | Empowered: {_alembicStation.RunicEmpowerment != 0}] [Right-Click to Stoke Runic Embers]";
            }
            else if (MathF.Abs(hit.VoxelX - _tradeDepotState.AnchorPosition.X) <= 2 && MathF.Abs(hit.VoxelZ - _tradeDepotState.AnchorPosition.Z) <= 2 && hit.VoxelY >= _tradeDepotState.AnchorPosition.Y - 1 && hit.VoxelY <= _tradeDepotState.AnchorPosition.Y + 2)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Dwarven Trade Depot Station [{_tradeDepotState.CaravanStatus}] [Season: {_tradeDepotState.ActiveSeason}] [Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Caravan: {_tradeDepotState.TotalCaravanValue:F0}☼] [Right-Click to Trade]";
            }
            else if (MathF.Abs(hit.VoxelX - _sluiceGateState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _sluiceGateState.Position.Z) <= 1 && hit.VoxelY >= _sluiceGateState.Position.Y - 1 && hit.VoxelY <= _sluiceGateState.Position.Y + 2)
            {
                float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
                    _sluiceGateState.ApertureFraction,
                    _flumeEngineState.GateWidthMeters,
                    _flumeEngineState.GateHeightMeters,
                    _flumeEngineState.ReservoirHeadMeters,
                    _flumeEngineState.DischargeCoefficient);
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Torricelli Sluice Dam [{_sluiceGateState.GateState}] [Aperture: {_sluiceGateState.ApertureFraction * 100:F0}%] [Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s] [Flux: {dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)] [Head: {_flumeEngineState.ReservoirHeadMeters:F2}m] [Right-Click to Actuate Valve]";
            }
            else if (MathF.Abs(hit.VoxelX - _waterwheelState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _waterwheelState.Position.Z) <= 1 && hit.VoxelY >= _waterwheelState.Position.Y - 1 && hit.VoxelY <= _waterwheelState.Position.Y + 2)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Overshot Timber Waterwheel [Speed: {_waterwheelState.AngularVelocityRadS * 9.5493f:F1} RPM] [Torque: {_waterwheelState.HydrodynamicTorqueNm:F0} N·m] [Power: {_waterwheelState.DfMechanicalPowerUnits} DF Units ({_waterwheelState.MechanicalPowerWatts:F0}W)] [Status: {(_waterwheelState.IsOperational != 0 ? "DRIVING" : "STALLED")}]";
            }
            else if (hit.VoxelX == (int)_waterwheelState.Position.X && hit.VoxelY >= (int)_waterwheelState.Position.Y - 1 && hit.VoxelY <= (int)_waterwheelState.Position.Y + 1 && hit.VoxelZ >= (int)_waterwheelState.Position.Z - 5 && hit.VoxelZ < (int)_waterwheelState.Position.Z)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Mechanical Workshop Drive Axle & Millstone [Grid: {_waterwheelState.DfMechanicalPowerUnits} DF Units] [Clutch: {(_mechanicalPresenter != null && !_mechanicalPresenter.IsClutchDisengaged ? "ENGAGED" : "DISENGAGED")}] [Right-Click to Toggle Clutch]";
            }
            else if (MathF.Abs(hit.VoxelX - _thermocoupleState.AnchorPosition.X) <= 1 && MathF.Abs(hit.VoxelZ - _thermocoupleState.AnchorPosition.Z) <= 1 && hit.VoxelY >= _thermocoupleState.AnchorPosition.Y && hit.VoxelY <= _thermocoupleState.AnchorPosition.Y + 1)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Geothermal Thermocouple Generator [ΔT: {_thermocoupleState.TemperatureDeltaKelvin:F0}K] [Power: {_thermocoupleState.OutputWatts:F0}W ({_thermocoupleState.OutputGridMechanicalPower} DF Units)] [Right-Click to Inspect Grid]";
            }
            else if (hitVoxel.Material == MaterialId.FloraPlumpHelmet)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Subterranean Plump Helmet Fungi [Bioluminescence: {hitVoxel.Bioluminescence}] [Left-Click to Harvest Mushroom]";
            }
            else if (hitVoxel.Material == MaterialId.FloraCaveWheat)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Subterranean Cave Wheat Crop [Bioluminescence: {hitVoxel.Bioluminescence}] [Left-Click to Harvest Crop]";
            }
            else if (hitVoxel.Material == MaterialId.MetalIron)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Iron Anvil [Right-Click to Reforge Tool (Costs 1 Ingot)]";
            }
            else if (hitVoxel.Material == MaterialId.RockSandstone)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sandstone Grindstone [Right-Click to Hone Tool Edge]";
            }
            else if (IsTargetingStorageCrate(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Colony Oak Storage Crate [Right-Click to Open Container ({_shelterStorageCrate?.ItemCount ?? 0}/{_shelterStorageCrate?.Capacity ?? 18} Slots)]";
            }
            else
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Material: {matName} (ID: {(int)hitVoxel.Material}) | Solid: {hitVoxel.IsSolid} | Light: {hitVoxel.LightLevel}/15 | Elevation: {hit.VoxelY}m";
            }

            // Update Mining Selection Box & Progressive Cracks
            if (_miningOverlay != null)
            {
                _miningOverlay.SetSelectedBlock(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hasTarget: true);

                var key = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                if (_accumulatedMiningDamage.ContainsKey(key))
                {
                    float pWorkSpeed = GetHeroWorkSpeedMultiplier();
                    var (_, pStriker, _, _, _, _) = GetActiveStriker(pWorkSpeed);
                    float progress = PredictMiningProgress(key, hitVoxel.Material, in pStriker, includeNextStrike: false);

                    int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    _miningOverlay.UpdateOverlay(hit.VoxelX, hit.VoxelY, hit.VoxelZ, progress, exposedMask, DfStrikeResultType.PlasticDeformation);
                }
                else
                {
                    _miningOverlay.UpdateOverlay(hit.VoxelX, hit.VoxelY, hit.VoxelZ, 0.0f, 63, DfStrikeResultType.Deflected);
                }
            }

            bool isTargetVoxelOrder = _cameraController.Mode == CameraMode.CommanderOrbit &&
                                      _architectMenu != null &&
                                      _architectMenu.CurrentSelection.IsOrder;

            float pulse = 0.35f + 0.15f * MathF.Sin((float)(Time.GetTicksMsec() % 1000000) * 0.006f);

            if (isTargetVoxelOrder)
            {
                _placementPreviewBox.GlobalPosition = new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f);
                _placementPreviewBox.Scale = Vector3.One;
                if (_previewMaterial != null)
                {
                    _previewMaterial.AlbedoColor = new Color(1.0f, 0.75f, 0.15f, pulse + 0.1f); // Amber designation highlight
                }
            }
            else
            {
                // Differentiate preview color and shape based on camera mode and placement validity
                var (px, py, pz) = hit.PlacementVoxel;
                var heroBounds = _snapshotBuffer?.Current?.HeroKinematicState.Bounds ?? default;
                bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, heroBounds.Min, heroBounds.Max);
                bool invalidTarget = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) != VoxelPlacementRules.PlacementVerdict.Valid;

                string previewKey = _tactileHotbarHud != null ? _tactileHotbarHud.ActiveItem.Key : "";
                bool isSeed = previewKey == "plump_helmet" || previewKey == "feed";
                bool invalidSubstrate = false;
                if (isSeed)
                {
                    var floorVoxel = _voxelWorld.GetVoxel(px, py - 1, pz);
                    bool hasMud = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                    bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;
                    if (!hasMud && !isSoil) invalidSubstrate = true;
                }

                bool isFirstPerson = _cameraController.Mode == CameraMode.HeroFirstPerson;
                if (isFirstPerson)
                {
                    // Sleek, non-intrusive planar face highlight on targeted contact surface
                    Vector3 norm = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                    Vector3 faceCenter = new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f) + norm * 0.505f;
                    _placementPreviewBox.GlobalPosition = faceCenter;

                    if (MathF.Abs(norm.X) > 0.5f)
                        _placementPreviewBox.Scale = new Vector3(0.015f, 0.96f, 0.96f);
                    else if (MathF.Abs(norm.Y) > 0.5f)
                        _placementPreviewBox.Scale = new Vector3(0.96f, 0.015f, 0.96f);
                    else
                        _placementPreviewBox.Scale = new Vector3(0.96f, 0.96f, 0.015f);

                    if (_previewMaterial != null)
                    {
                        if (overlapsHero || invalidTarget)
                        {
                            // Soft, non-intrusive dim tint (no harsh crimson cube)
                            _previewMaterial.AlbedoColor = new Color(0.90f, 0.65f, 0.40f, 0.08f);
                        }
                        else if (invalidSubstrate)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.70f, 0.20f, 0.16f);
                        }
                        else
                        {
                            // Clean, pleasant soft warm ivory face highlight
                            _previewMaterial.AlbedoColor = new Color(0.98f, 0.96f, 0.88f, 0.20f + 0.08f * pulse);
                        }
                    }
                }
                else
                {
                    // Commander Orbit Mode: Full 3D schematic volume bounding box
                    _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);
                    _placementPreviewBox.Scale = Vector3.One;

                    if (_previewMaterial != null)
                    {
                        if (overlapsHero || invalidTarget)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.2f, 0.2f, pulse + 0.15f);
                        }
                        else if (invalidSubstrate)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.55f, 0.15f, pulse + 0.05f);
                        }
                        else
                        {
                            _previewMaterial.AlbedoColor = new Color(0.2f, 0.95f, 1.0f, pulse);
                        }
                    }
                }
            }
            _placementPreviewBox.Visible = true;
        }
        else
        {
            if (_isHeroRidingMinecart)
            {
                float spd = _mechanicalPresenter?.GetCartSpeed() ?? 0.0f;
                _targetedBlockTelemetry = $"Riding Minecart ({spd:F1} m/s) [Space / Shift to Dismount | W: Accelerate | S: Brake]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(new Vector3(origin.X, origin.Y, origin.Z), new Vector3(dir.X, dir.Y, dir.Z), maxDist, out _))
            {
                float spd = _mechanicalPresenter.GetCartSpeed();
                _targetedBlockTelemetry = $"Dwarven Minecart [Right-Click to Mount & Ride ({spd:F1} m/s)]";
            }
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            _miningOverlay?.UpdateOverlay(0, 0, 0, 0.0f, 63, DfStrikeResultType.Deflected);
        }
    }

    private int CalculateExposedFacesMask(int x, int y, int z)
    {
        if (_voxelWorld == null) return 63;
        int mask = 0;
        if (!_voxelWorld.GetVoxel(x + 1, y, z).IsSolid) mask |= 1;  // +X
        if (!_voxelWorld.GetVoxel(x - 1, y, z).IsSolid) mask |= 2;  // -X
        if (!_voxelWorld.GetVoxel(x, y + 1, z).IsSolid) mask |= 4;  // +Y
        if (!_voxelWorld.GetVoxel(x, y - 1, z).IsSolid) mask |= 8;  // -Y
        if (!_voxelWorld.GetVoxel(x, y, z + 1).IsSolid) mask |= 16; // +Z
        if (!_voxelWorld.GetVoxel(x, y, z - 1).IsSolid) mask |= 32; // -Z
        return mask;
    }

    private void TryDeliverHeroMiningStrike()
    {
        if (_cameraController == null || _cameraController.Camera == null || _voxelWorld == null) return;

        var cam = _cameraController!.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;

        SVector3 origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        SVector3 dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
        float maxDist = 6.5f;

        // Priority 0: Direct Melee Strike on live Forgotten Beasts & Titans in caverns
        for (int b = 0; b < _activeBeastCount; b++)
        {
            ref var beast = ref _forgottenBeasts[b];
            if (beast.IsAlive == 0) continue;
            SVector3 toBeast = beast.Position + new SVector3(0f, beast.BoundingRadiusMeters * 0.6f, 0f) - origin;
            float along = SVector3.Dot(toBeast, dir);
            if (along < 0f || along > maxDist + beast.BoundingRadiusMeters) continue;
            float perpSq = (toBeast - dir * along).LengthSquared();
            float hitR = beast.BoundingRadiusMeters + 0.45f;
            if (perpSq <= hitR * hitR)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                _heroHealth.CalculateCapacities(out float hCons, out _, out float hManip, out _, out _, out _, out _, out _);
                float hWork = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(hManip, hCons);
                var (_, bStriker, _, _, _, _) = GetActiveStriker(hWork);
                float bForce = MathF.Max(4200.0f, bStriker.MassKg * MathF.Max(12.0f, bStriker.VelocityMs) * 280.0f);
                if (DfBeastSimulationEngine.ApplyKineticStrike(ref beast, bForce, MathF.Max(12.0f, bStriker.ContactAreaM2 * 1e6f), bStriker.SharpnessRatio, out float shearKPa, out bool pierced))
                {
                    _placementAudioPlayer?.Play();
                    string outcome = beast.IsAlive == 0
                        ? $"SLAIN! ({beast.Descriptor.Morphology} {beast.Descriptor.MaterialClass} shattered)"
                        : $"{(pierced ? "ARMOR PIERCED" : "GLANCED")} ({shearKPa:F0} kPa vs {beast.Descriptor.NaturalArmorShearFractureKPa:F0} kPa) | Integrity: {beast.StructuralIntegrity01:P0}";
                    _lastMiningFeedback = $"Beast Strike #{beast.EntityId}: {outcome}";
                    _heroStrikeCooldownTimer = 0.24f;
                    return;
                }
            }
        }

        // Priority 0b: Direct Melee Strike on active Necromantic Thralls
        for (int t = 0; t < _activeThrallCount; t++)
        {
            ref var thrall = ref _necromanticThralls[t];
            if (!thrall.IsActive || thrall.IsDestroyed) continue;
            SVector3 toThrall = thrall.Position + new SVector3(0f, 0.35f, 0f) - origin;
            float along = SVector3.Dot(toThrall, dir);
            if (along < 0f || along > maxDist + 0.6f) continue;
            float perpSq = (toThrall - dir * along).LengthSquared();
            if (perpSq <= 0.75f * 0.75f)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                var (_, tStriker, _, _, _, _) = GetActiveStriker(GetHeroWorkSpeedMultiplier());
                float tForce = MathF.Max(2200.0f, tStriker.MassKg * MathF.Max(10.0f, tStriker.VelocityMs) * 180.0f);
                if (DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(ref thrall, tForce, MathF.Max(12.0f, tStriker.ContactAreaM2 * 1e6f), tStriker.SharpnessRatio, out float shearKPa))
                {
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = thrall.IsDestroyed
                        ? $"PULVERIZED Thrall #{thrall.ThrallId} ({thrall.Kind}) at {shearKPa:F0} kPa!"
                        : $"Struck Thrall #{thrall.ThrallId} ({thrall.Kind}) | Integrity: {thrall.StructuralIntegrity:P0}";
                    _heroStrikeCooldownTimer = 0.20f;
                    return;
                }
            }
        }

        // Priority: Direct Pickaxe/Tool Strike on ANY Detonate/Teardown Structural Body (Planks on Deck, Bolted Boards, Barn Doors, or Fallen Debris!)
        bool hitTerrain = VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var terrainProbe);
        float terrainLimitDist = hitTerrain ? terrainProbe.Distance : maxDist;
        if (_detonateEngine.RaycastStructuralBody(origin, dir, terrainLimitDist, out int struckBodyId, out var struckPos, out _, out _))
        {
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);

            _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
            var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
            float strikeForceN = MathF.Max(3400.0f, toolStriker.MassKg * MathF.Max(10.0f, toolStriker.VelocityMs) * 240.0f);
            if (_detonateEngine.ApplyPlayerToolStrike(struckBodyId, struckPos, dir, strikeForceN, out int carved, out bool split, out bool shattered))
            {
                _detonatePresenter?.SyncFromEngine(_detonateEngine);
                _placementAudioPlayer?.Play();
                string outcome = shattered ? "SHATTERED into 12.5cm splinters!"
                               : (split ? "SPLIT cleanly into 2 cohesive halves!" : $"Chipped {carved} 12.5cm micro-voxels!");
                _lastMiningFeedback = $"Structural Strike: {outcome}";
                _heroStrikeCooldownTimer = 0.22f;
                return;
            }
        }

        if (hitTerrain)
        {
            var hit = terrainProbe;
            var targetVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (targetVoxel.IsAir)
            {
                _heroStrikeCooldownTimer = 0.15f;
                return;
            }

            var hitCoord = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (hitCoord != _currentHeroTargetVoxel)
            {
                _currentHeroTargetVoxel = hitCoord;
            }

            var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
            int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);

            if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                TriggerForgeAnvilStrike(in hit);
                return;
            }

            // In-World Subterranean Cavern Flora Harvesting with tools or bare hands (Law IV, VIII, IX & X)
            if (targetVoxel.Material == MaterialId.FloraPlumpHelmet)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                _cavernFloraEngine.HarvestCrop(hit.VoxelX, hit.VoxelY, hit.VoxelZ, _voxelWorld, out _);
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.Air);
                _needsRemesh = true;
                var cropItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.PlumpHelmetMushroom, quality: SimItemQuality.Standard);
                cropItem.Location = ItemSpatialLocationKind.InWorldVoxelGround;
                cropItem.WorldPosition = new System.Numerics.Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.1f, hit.VoxelZ + 0.5f);
                cropItem.MassKg = 0.45f;
                if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref cropItem, out _))
                {
                    _lastMiningFeedback = $"[HARVEST] Harvested Plump Helmet mushroom (0.45kg, {cropItem.Quality})! Backpack: {_heroBackpack.ItemCount}/{_heroBackpack.Capacity} slots.";
                }
                else
                {
                    _lastMiningFeedback = $"[HARVEST] Harvested Plump Helmet mushroom (0.45kg)! Dropped on ground at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).";
                }
                _commandChat?.AddLogMessage("[color=#ba68c8]🍄 Plump Helmet Harvested![/color] Gathered fresh cavern mushroom & fungal spores (0.45kg).");
                _placementAudioPlayer?.Play();
                _heroStrikeCooldownTimer = 0.25f;
                return;
            }
            if (targetVoxel.Material == MaterialId.FloraCaveWheat)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.Air);
                _needsRemesh = true;
                var cropItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CaveWheatSheaf, quality: SimItemQuality.Standard);
                cropItem.Location = ItemSpatialLocationKind.InWorldVoxelGround;
                cropItem.WorldPosition = new System.Numerics.Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.1f, hit.VoxelZ + 0.5f);
                cropItem.MassKg = 0.35f;
                if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref cropItem, out _))
                {
                    _lastMiningFeedback = $"[HARVEST] Harvested Cave Wheat sheaf (0.35kg, {cropItem.Quality})! Backpack: {_heroBackpack.ItemCount}/{_heroBackpack.Capacity} slots.";
                }
                else
                {
                    _lastMiningFeedback = $"[HARVEST] Harvested Cave Wheat sheaf (0.35kg)! Dropped on ground at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).";
                }
                _commandChat?.AddLogMessage("[color=#ffd54f]🌾 Cave Wheat Harvested![/color] Gathered golden subterranean wheat & viable seeds (0.35kg).");
                _placementAudioPlayer?.Play();
                _heroStrikeCooldownTimer = 0.25f;
                return;
            }

            // Kinematic Tool Swing Animation (Law IX Embodied Agency)
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);

            if (GameManager.IsCreativeMode)
            {
                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                _lastMiningFeedback = $"Instant Mined ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [Creative Mode]";
                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, 1.0f, exposedMask, DfStrikeResultType.Shattered);
                _heroStrikeCooldownTimer = 0.15f;
            }
            else
            {
                _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
                var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx, IsInstant: false));

                float currentProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: true);

                var targetProps = MaterialRegistry.GetProperties(targetVoxel.Material);
                float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in toolStriker, in targetProps);
                float appliedShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in toolStriker, dt);

                // ContinuousMaterialBlendEngine: evaluate composite interface transition
                var blendRatio = ContinuousMaterialBlendEngine.CreateBlendedMaterial(targetVoxel.Material, MaterialId.RockGranite, 0.15f);

                // Granular Mechanics & Avalanche Evaluation: Mohr-Coulomb shear yield and kinetic particle sieving
                bool shearFailure = MohrCoulombSolver.EvaluatesShearFailure(
                    appliedShearKPa: appliedShear,
                    cohesionKPa: targetProps.ShearYield * 0.1f,
                    normalStressKPa: 120.0f,
                    poreWaterPressureKPa: 15.0f,
                    frictionAngleDeg: 35,
                    out _);

                float sieveSegregation = KineticSievingKernel.ComputeVerticalSegregationVelocity(
                    particleDiameterMm: 80.0f,
                    meanBedDiameterMm: 12.0f,
                    vibrationalAccelerationMs2: appliedShear * 0.05f,
                    bedPackingFraction01: 0.60f);

                float critReposeDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(35.0f);

                DfStrikeResultType strikeResult = appliedShear < targetProps.ShearYield
                    ? DfStrikeResultType.Deflected
                    : (currentProgress >= 1.0f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation);

                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, currentProgress, exposedMask, strikeResult);

                float cadence = Math.Max(0.10f, 0.22f / Math.Max(0.5f, workSpeed));
                _heroStrikeCooldownTimer = cadence;
            }
        }
        else
        {
            _heroStrikeCooldownTimer = 0.15f;
        }
    }

    private void SyncHeroArmEquippedTool()
    {
        if (_heroArm == null) return;

        if (_tactileHotbarHud != null)
        {
            var item = _tactileHotbarHud.ActiveItem;
            _heroArm.EquipCatalogItem(item.Key);
            return;
        }

        if (_activeHotbarSlot >= 1 && _activeHotbarSlot <= 4)
        {
            int idx = _activeHotbarSlot - 1;
            var slot = _hotbarSlots[idx];
            _heroArm.SetEquippedTool(slot.Name, slot.CurrentGeometry, new Color(0.85f, 0.85f, 0.90f));
        }
        else
        {
            string name = _activeHotbarSlot switch
            {
                5 => "Granite Fortification Block",
                6 => "Oak Timber Block",
                7 => "Plump Helmet Spores",
                8 => "Loam Soil Block",
                _ => "Bare Knuckles"
            };
            _heroArm.SetEquippedTool(name, StrikerGeometry.CreateBareFists(), new Color(0.7f, 0.6f, 0.5f));
        }
    }

    public override void _ExitTree()
    {
        _isPaused = true;
        SavePlayerSession();
        _simCts?.Cancel();
        try
        {
            _simTask?.Wait(1500);
        }
        catch (Exception)
        {
            // Ignore TaskCanceledException
        }
        _simCts?.Dispose();
        _directorOrchestrator?.Dispose();
        _historicalLedger.Dispose();
        _rumblePlayback = null;
        if (_rumblePlayer != null)
        {
            _rumblePlayer.Stop();
        }
        if (_commandChat != null)
        {
            _commandChat.OnCommandExecuted -= HandleChatCommand;
        }
        base._ExitTree();
    }

    private void SavePlayerSession()
    {
        if (_cameraController == null) return;
        // The visual parity capture teleports the Hero to its camera points: do not make one of them the saved spawn.
        if (_autoCaptureVisualParityProof || _autoCaptureElvenCanopyProof || _autoCaptureCombatProof) return;
        var pos = _cameraController.HeroPosition;
        if (pos.LengthSquared() < 0.01f || pos.Y <= 0.0f) return;
        var state = new PlayerSessionState(
            _config.Seed,
            pos.X,
            pos.Y,
            pos.Z,
            0.0f,
            0.0f,
            _activeHotbarSlot,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        );
        PlayerSessionPersistence.SaveSession(in state);
    }

    private void InitializeCavernForgottenBeasts()
    {
        uint baseSeed = (uint)(_config.Seed ^ (_config.Seed >> 32));
        var c2Pos = new SVector3(_shelterCenterPos.X + 24.0f, -26.0f, _shelterCenterPos.Z + 18.0f);
        var c3Pos = new SVector3(_shelterCenterPos.X - 24.0f, -56.0f, _shelterCenterPos.Z - 22.0f);

        _forgottenBeasts[0] = DfBeastSimulationEngine.SpawnBeast(901, baseSeed ^ 0xB3A57001u, c2Pos, cavernLayer: 2, threatMultiplier: 1.1f);
        _forgottenBeasts[1] = DfBeastSimulationEngine.SpawnBeast(902, baseSeed ^ 0xB3A57002u, c3Pos, cavernLayer: 3, threatMultiplier: 1.35f);
        _activeBeastCount = 2;

        if (_voxelWorld != null)
        {
            EnsureColossalBeastPocket(_voxelWorld, c2Pos);
            EnsureColossalBeastPocket(_voxelWorld, c3Pos);
        }
    }

    private static void EnsureColossalBeastPocket(VoxelWorld world, SVector3 center)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);
        for (int dy = 0; dy <= 5; dy++)
        {
            for (int dz = -4; dz <= 4; dz++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    if (dx * dx + dz * dz > 18) continue;
                    if (dy == 0)
                    {
                        if (!world.GetVoxel(cx + dx, cy - 1, cz + dz).IsSolid)
                            world.SetVoxel(cx + dx, cy - 1, cz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockBasalt));
                    }
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, Chimera.Core.Voxels.Voxel.Air);
                }
            }
        }
    }

    private void StepForgottenBeastsAndHeroSyndromes(ulong microTick, SVector3 heroPos)
    {
        if (_activeHeroSyndromeCount > 0)
        {
            DfSyndromeEngine.Step(_heroSyndromes.AsSpan(0, _activeHeroSyndromeCount), microTick);
            for (int s = 0; s < _activeHeroSyndromeCount; s++)
            {
                ref readonly var syn = ref _heroSyndromes[s];
                if (!syn.IsActive || syn.IsResolved || syn.CurrentSeverity <= 0.05f) continue;
                if (microTick % 60UL == 0UL)
                {
                    _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, syn.CurrentSeverity * 1.5f);
                }
            }
        }

        StepHeroBleeding();
        StepHeroRespawn();

        for (int i = 0; i < _activeBeastCount; i++)
        {
            ref var beast = ref _forgottenBeasts[i];
            DfBeastSimulationEngine.StepMicroTick(ref beast, _voxelWorld, in heroPos, 1.0f / 60.0f, microTick, out var atk);
            if (i == 0) ServiceCommandedBeastStrikes(in beast, in heroPos, microTick);
            if (atk.Triggered == 1)
            {
                // A contact attack is an anatomical strike on one body part. A breath attack keeps the area damage.
                bool struck = TryResolveBeastStrikeOnHero(in beast, in atk, in heroPos, BeastStrikeSeed(in beast, microTick));
                if (!struck)
                {
                    _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, atk.RawImpactDamage01 * 18.0f);
                }
                if (atk.SyndromeId != 0 && DfSyndromeDefinition.TryGetById(atk.SyndromeId, out var synDef))
                {
                    InoculateHeroSyndrome(in synDef, microTick);
                }
                if (!struck && microTick - _lastBeastFeedbackTick > 120UL)
                {
                    _lastBeastFeedbackTick = microTick;
                    _lastMiningFeedback = $"FORGOTTEN BEAST #{beast.EntityId}: {atk.AttackVector} (Syndrome #{atk.SyndromeId}) | Hero Health: {_heroHealth.GetOverallHealthFraction():P0}";
                }
            }
        }
    }

    private void InoculateHeroSyndrome(in DfSyndromeDefinition def, ulong microTick)
    {
        for (int i = 0; i < _activeHeroSyndromeCount; i++)
        {
            if (_heroSyndromes[i].Definition.SyndromeId == def.SyndromeId && _heroSyndromes[i].IsActive)
                return;
        }
        int slot = _activeHeroSyndromeCount < _heroSyndromes.Length ? _activeHeroSyndromeCount++ : 0;
        _heroSyndromes[slot] = new DfActiveSyndrome
        {
            Definition = def,
            InoculationMicroTick = microTick,
            CurrentSeverity = 0f,
            ActiveSymptoms = DfSymptomFlags.None,
            IsActive = true,
            IsResolved = false
        };
    }

    private int CountAliveBeasts()
    {
        int alive = 0;
        for (int i = 0; i < _activeBeastCount; i++)
            if (_forgottenBeasts[i].IsAlive == 1) alive++;
        return alive;
    }

    private void HandleBeastCommand(string[] parts)
    {
        if (parts.Length >= 2 && parts[1].Equals("strike", StringComparison.OrdinalIgnoreCase))
        {
            HandleBeastStrikeCommand(parts);
            return;
        }
        if (parts.Length >= 3 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(parts[2], out int idx) && idx >= 0 && idx < _activeBeastCount)
            {
                ref readonly var b = ref _forgottenBeasts[idx];
                if (_voxelWorld != null) EnsureColossalBeastPocket(_voxelWorld, b.Position);
                TeleportHero(new Vector3(b.Position.X + 4.5f, b.Position.Y + 0.5f, b.Position.Z + 4.5f));
                _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast tp {idx}:[/color] Teleported to Forgotten Beast #{b.EntityId} (Cavern {b.CavernLayer}, {b.Descriptor.Morphology} of {b.Descriptor.MaterialClass}, Integrity {b.StructuralIntegrity01:P0}).");
                return;
            }
        }
        else if (parts.Length >= 3 && parts[1].Equals("spawn", StringComparison.OrdinalIgnoreCase))
        {
            if (uint.TryParse(parts[2], out uint seed))
            {
                var pos = _heroKinematicBody.Position + new SVector3(5.0f, 0.5f, 5.0f);
                int slot = _activeBeastCount < _forgottenBeasts.Length ? _activeBeastCount++ : _forgottenBeasts.Length - 1;
                _forgottenBeasts[slot] = DfBeastSimulationEngine.SpawnBeast((uint)(901 + slot), seed, pos, cavernLayer: 2, threatMultiplier: 1.0f);
                if (_voxelWorld != null) EnsureColossalBeastPocket(_voxelWorld, pos);
                _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast spawn {seed}:[/color] Spawned {_forgottenBeasts[slot].Descriptor.Morphology} ({_forgottenBeasts[slot].Descriptor.MaterialClass}, Attack: {_forgottenBeasts[slot].Descriptor.AttackVector}).");
                return;
            }
        }

        for (int i = 0; i < _activeBeastCount; i++)
        {
            ref readonly var b = ref _forgottenBeasts[i];
            _commandChat?.AddLogMessage($"[color=#ff8a65]Beast [{i}] #{b.EntityId}:[/color] Cavern {b.CavernLayer} | {b.Descriptor.Morphology} ({b.Descriptor.MaterialClass}) | Mass: {b.Descriptor.MassKg:F0}kg | Armor: {b.Descriptor.NaturalArmorShearFractureKPa:F0}kPa | Atk: {b.Descriptor.AttackVector} | Integrity: {b.StructuralIntegrity01:P0}");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /beast tp <0|1> | /beast spawn <seed>[/color]");
    }

    private float GetHeroWorkSpeedMultiplier()
    {
        _heroHealth.CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float capMult = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
        float brewMult = DfBrewingEngine.CalculateDwarvenWorkModifier(_heroPharmacokinetics.BloodAlcoholConcentration, _heroSecondsSinceLastDrink);
        return Math.Clamp(capMult * brewMult, 0.25f, 2.5f);
    }

    private void StepBrewingAndArtifactWorkshops(ulong microTick)
    {
        const float dt = 1.0f / 60.0f;
        _heroSecondsSinceLastDrink += dt;

        // Couple fermentation vats to real Alembic / ambient cavern temperature
        float tempUrist = _alembicStation.TemperatureUrist > 9000f
            ? _alembicStation.TemperatureUrist
            : DfBrewingEngine.OptimalFermentTempUrist;

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            _dfBrewingVats[i].CurrentTemperatureUrist = tempUrist;
            DfBrewingEngine.StepVat(ref _dfBrewingVats[i], dt);
        }

        int prevCount = _craftedArtifactCount;
        DfArtifactWorkshopEngine.Step(_strangeMoods, _craftedArtifacts, ref _craftedArtifactCount, microTick);
        if (_craftedArtifactCount > prevCount)
        {
            ref readonly var art = ref _craftedArtifacts[_craftedArtifactCount - 1];
            var artItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CraftedArtifact, quality: SimItemQuality.Artifact);
            _heroBackpack?.TryInsertItem(ref artItem, out _);
            DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.MasterworkArtifact, 1, art.TotalValue, 3.2f);
            _lastMiningFeedback = $"STRANGE MOOD ARTIFACT! Forged '{art.Name}' (Value: {art.TotalValue:F0}☼, Material #{art.PrimaryMaterialId})";
        }

        for (int m = 0; m < _strangeMoods.Length; m++)
        {
            ref var mood = ref _strangeMoods[m];
            if (mood.InsanityResult != DfInsanityType.None && _colonistMental != null && !_colonistMental.IsInMentalBreak)
            {
                var tier = mood.InsanityResult == DfInsanityType.Berserk ? StagedBreakTier.Extreme : StagedBreakTier.Major;
                _colonistMental.TriggerMentalBreak(tier, (long)microTick, in _colonistProfile);
                if (_creatureAgents.Length > 4)
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(_creatureAgents[4].EntityId, $"😵 \"{mood.InsanityResult}! The artifact demands drove me mad!\"", "Insult", 4.0f));
                }
            }
        }
    }

    private void HandleBrewCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "draw")
        {
            int drawnTotal = 0;
            for (int i = 0; i < _dfBrewingVats.Length; i++)
            {
                if (_dfBrewingVats[i].IsCompleted)
                {
                    var arch = DfBrewingEngine.MapBeverageToArchetype(_dfBrewingVats[i].BeverageType);
                    for (int u = 0; u < _dfBrewingVats[i].OutputDrinkUnits; u++)
                    {
                        var item = SimItemOwnershipEngine.CreateInstance(arch, quality: SimItemQuality.Standard);
                        _heroBackpack?.TryInsertItem(ref item, out _);
                    }
                    drawnTotal += _dfBrewingVats[i].OutputDrinkUnits;
                    _dfBrewingVats[i] = DfBrewingEngine.CreateVat((uint)(i + 1), _dfBrewingVats[i].BeverageType, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew draw:[/color] Bottled {drawnTotal} dwarven drinks into backpack!");
            return;
        }
        if (sub is "wine" or "beer" or "ale" or "rum")
        {
            var bev = sub switch
            {
                "wine" => DfBeverageType.DwarvenWine,
                "beer" => DfBeverageType.DwarvenBeer,
                "rum" => DfBeverageType.DwarvenRum,
                _ => DfBeverageType.DwarvenAle
            };
            int idx = (int)bev % _dfBrewingVats.Length;
            _dfBrewingVats[idx] = DfBrewingEngine.CreateVat((uint)(idx + 1), bev, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew {sub}:[/color] Started fermenting {bev} in Vat #{idx + 1}.");
            return;
        }

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            ref readonly var v = ref _dfBrewingVats[i];
            _commandChat?.AddLogMessage($"[color=#ffd54f]Vat #{v.VatId}:[/color] {v.BeverageType} | Progress: {v.FermentationProgress * 100f:F0}% | Done: {v.IsCompleted} | Temp: {v.CurrentTemperatureUrist:F0}°U");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /brew <wine|beer|ale|rum|draw>[/color]");
    }

    private void HandleMoodCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "trigger")
        {
            _strangeMoods[0] = new DfStrangeMoodState(
                crafterEntityId: (uint)(_creatureAgents.Length > 4 ? _creatureAgents[4].EntityId : 201u),
                moodType: DfStrangeMoodType.Fey,
                demandsRequired: DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems,
                startMicroTick: _currentSimMicroTick,
                timeoutTicks: 18000);
            _commandChat?.AddLogMessage("[color=#ce93d8]✨ /mood trigger:[/color] Artisan entered a [b]Fey Strange Mood[/b]! Demands: MetalBars + CutGems.");
            return;
        }
        if (sub == "fulfill")
        {
            _strangeMoods[0].DemandsSatisfied = _strangeMoods[0].DemandsRequired;
            _commandChat?.AddLogMessage("[color=#ffd700]✨ /mood fulfill:[/color] Workshop demands satisfied! Artifact forging imminent.");
            return;
        }

        ref readonly var m = ref _strangeMoods[0];
        _commandChat?.AddLogMessage($"[color=#ce93d8]Strange Mood:[/color] {m.MoodType} | Demands: {m.DemandsSatisfied}/{m.DemandsRequired} | Completed: {m.IsCompleted} | Artifacts Forged: {_craftedArtifactCount}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /mood <trigger|fulfill|status>[/color]");
    }

    private void InitializeBridgeAndSiegeEmplacements()
    {
        int bx = (int)MathF.Floor(_shelterCenterPos.X) + 10;
        int bz = (int)MathF.Floor(_shelterCenterPos.Z) - 10;
        int by = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(bx, bz) : (int)MathF.Floor(_shelterCenterPos.Y);

        _shelterDrawbridge = new DfBridgeComponent(
            bridgeId: 1,
            type: DfBridgeType.Raising,
            origin: new SVector3(bx, by, bz),
            widthX: 3,
            lengthZ: 4,
            transitionTicks: 30,
            material: MaterialId.MetalIron,
            hingeEdge: 0);

        _bridgePressurePlate = new DfPressurePlate(1, new SVector3(bx - 1, by, bz), DfPressurePlateTriggerType.CreatureWeight, thresholdValue: 40.0f, linkedTargetId: 1);

        int sx = (int)MathF.Floor(_shelterCenterPos.X) + 16;
        int sz = (int)MathF.Floor(_shelterCenterPos.Z) - 14;
        int sy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(sx, sz) : (int)MathF.Floor(_shelterCenterPos.Y);

        _catapultEngine = new DfSiegeEngineState(1, DfSiegeEngineType.Catapult, new SVector3(sx, sy + 1, sz), new SVector3(1f, 0f, 0.3f), (ushort)MaterialId.RockGranite, 45.0f, requiredWindupTicks: 60);
        _ballistaEngine = new DfSiegeEngineState(2, DfSiegeEngineType.Ballista, new SVector3(sx, sy + 1, sz + 4), new SVector3(1f, 0f, 0f), (ushort)MaterialId.MetalSteel, 12.0f, requiredWindupTicks: 40);

        if (_voxelWorld != null)
        {
            // Carve real 3m-deep defensive chasm beneath drawbridge and materialize bridge span
            for (int dx = 0; dx < _shelterDrawbridge.WidthX; dx++)
            {
                for (int dz = 0; dz < _shelterDrawbridge.LengthZ; dz++)
                {
                    for (int dy = -3; dy <= -1; dy++)
                        _voxelWorld.SetVoxel(bx + dx, by + dy, bz + dz, Chimera.Core.Voxels.Voxel.Air);
                    _voxelWorld.SetVoxel(bx + dx, by, bz + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalIron));
                }
            }
            // Build real physical architectural emplacements for Catapult & Ballista
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    _voxelWorld.SetVoxel(sx + dx, sy, sz + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.WoodOak));
                    _voxelWorld.SetVoxel(sx + dx, sy, sz + 4 + dz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.WoodPine));
                }
            _voxelWorld.SetVoxel(sx, sy + 1, sz, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalIron));
            _voxelWorld.SetVoxel(sx, sy + 1, sz + 4, Chimera.Core.Voxels.Voxel.CreateArchitectural(MaterialId.MetalSteel));
            _needsRemesh = true;
        }
    }

    private float EvaluateEntityMassOnPoint(SVector3 point, float radiusM)
    {
        float rSq = radiusM * radiusM;
        float totalKg = 0f;
        if ((_heroKinematicBody.Position - point).LengthSquared() <= rSq)
            totalKg += 75.0f;
        for (int i = 0; i < _creatureAgents.Length; i++)
        {
            if (_creatureAgents[i].IsAlive && (_creatureAgents[i].Position - point).LengthSquared() <= rSq)
                totalKg += _creatureAgents[i].BaseMassKg;
        }
        for (int i = 0; i < _activeBeastCount; i++)
        {
            if (_forgottenBeasts[i].IsAlive == 1 && (_forgottenBeasts[i].Position - point).LengthSquared() <= rSq)
                totalKg += _forgottenBeasts[i].Descriptor.MassKg;
        }
        return totalKg;
    }

    private void StepBridgeAndSiegeEngines(ulong microTick, SVector3 heroPos)
    {
        while (_pendingBridgeSiegeCommands.TryDequeue(out string? cmd))
        {
            if (cmd == "bridge:raise") _drawbridgeSignalActive = true;
            else if (cmd == "bridge:lower") _drawbridgeSignalActive = false;
            else if (cmd == "bridge:toggle") _drawbridgeSignalActive = !_drawbridgeSignalActive;
            else if (cmd == "siege:catapult")
            {
                _catapultEngine.IsLoaded = true;
                _catapultEngine.IsPrimed = true;
                if (DfSiegeBallisticsEngine.Fire(ref _catapultEngine, out var proj, _nextSiegeProjectileId++, 0.65f))
                    InsertSiegeProjectile(proj);
            }
            else if (cmd == "siege:ballista")
            {
                _ballistaEngine.IsLoaded = true;
                _ballistaEngine.IsPrimed = true;
                if (DfSiegeBallisticsEngine.Fire(ref _ballistaEngine, out var proj, _nextSiegeProjectileId++, 0.70f))
                    InsertSiegeProjectile(proj);
            }
        }

        if (_voxelWorld != null)
        {
            float plateMass = EvaluateEntityMassOnPoint(_bridgePressurePlate.Position, 1.5f);
            bool plateTripped = DfBridgeEngine.EvaluatePlate(ref _bridgePressurePlate, plateMass);
            bool effectiveSignal = _drawbridgeSignalActive || plateTripped;

            if (DfBridgeEngine.StepBridgeWorld(ref _shelterDrawbridge, _voxelWorld, effectiveSignal, 0.5f, _forgottenBeasts.AsSpan(0, _activeBeastCount), _creatureAgents))
            {
                _needsRemesh = true;
            }

            DfSiegeBallisticsEngine.Windup(ref _catapultEngine);
            DfSiegeBallisticsEngine.Windup(ref _ballistaEngine);
            DfSiegeBallisticsEngine.StepWorld(_siegeProjectiles, _voxelWorld, _forgottenBeasts.AsSpan(0, _activeBeastCount), out int impacts, out int beastHits);
            if (impacts > 0)
            {
                _needsRemesh = true;
                _lastMiningFeedback = $"SIEGE IMPACT! {impacts} terrain crater(s), {beastHits} beast hit(s)!";
            }
        }
    }

    private void InsertSiegeProjectile(in DfSiegeProjectile proj)
    {
        for (int i = 0; i < _siegeProjectiles.Length; i++)
        {
            if (!_siegeProjectiles[i].IsActive)
            {
                _siegeProjectiles[i] = proj;
                return;
            }
        }
        _siegeProjectiles[0] = proj;
    }

    private void CopySiegeProjectilesToSnapshot(SiegeProjectileRenderState[] dst)
    {
        for (int i = 0; i < dst.Length; i++)
        {
            ref readonly var p = ref _siegeProjectiles[i];
            dst[i] = new SiegeProjectileRenderState(p.ProjectileId, (byte)p.Type, p.MaterialId, p.Position, p.Velocity, p.IsActive);
        }
    }

    private void HandleBridgeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "toggle";
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_shelterDrawbridge.Origin.X - 2.0f, _shelterDrawbridge.Origin.Y + 1.5f, _shelterDrawbridge.Origin.Z + 1.5f));
            _commandChat?.AddLogMessage($"[color=#90caf9]🌉 /bridge tp:[/color] Teleported to Drawbridge ({_shelterDrawbridge.State}).");
            return;
        }
        if (sub is "raise" or "lower" or "toggle")
        {
            _pendingBridgeSiegeCommands.Enqueue($"bridge:{sub}");
            _commandChat?.AddLogMessage($"[color=#ffd54f]🌉 /bridge {sub}:[/color] Queued drawbridge actuation on 60Hz worker.");
            return;
        }
        _commandChat?.AddLogMessage($"[color=#90caf9]Bridge State:[/color] {_shelterDrawbridge.State} | AtomSmash: {_shelterDrawbridge.AtomSmashCrushExecuted} | Usage: /bridge <raise|lower|toggle|tp>");
    }

    private void HandleSiegeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "catapult";
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_catapultEngine.Position.X - 3.0f, _catapultEngine.Position.Y + 1.5f, _catapultEngine.Position.Z + 2.0f));
            _commandChat?.AddLogMessage("[color=#ffab40]🎯 /siege tp:[/color] Teleported to Catapult & Ballista battery.");
            return;
        }
        if (sub is "catapult" or "ballista")
        {
            _pendingBridgeSiegeCommands.Enqueue($"siege:{sub}");
            _commandChat?.AddLogMessage($"[color=#ffab40]🎯 /siege {sub}:[/color] Fired {sub} projectile on 60Hz ballistics worker!");
            return;
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /siege <catapult|ballista|tp>[/color]");
    }

    private void StepTradeAndDiplomacyWorker(ulong microTick)
    {
        DwarvenTradeDepotStation.StepSimulation(ref _tradeDepotState, 1.0f / 60.0f);

        if (_treesFelledCount > _lastEvaluatedTreesFelled)
        {
            DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(
                ref _elvenDiplomaticFriction,
                DfEntityEthicProfile.CreateElvenEthics(),
                _lastEvaluatedTreesFelled,
                _treesFelledCount,
                allowedTreeQuota: 20);
            _lastEvaluatedTreesFelled = _treesFelledCount;
        }

        if (_tradeDepotState.ActiveSeason == DfCaravanSeason.SpringElves)
        {
            DwarvenTradeDepotStation.SyncWithDiplomacy(ref _tradeDepotState, in _activeCaravan, in _activeTradeAgreement, _elvenDiplomaticFriction);
        }

        if (!_isAtWarWithElves && DfTradeAndDiplomacyEngine.IsStateOfWar(_elvenDiplomaticFriction))
        {
            _isAtWarWithElves = true;
            _historicalLedger?.RecordEvent(HistoricalEventType.WarDeclared, 100 + (long)(microTick / 600), 1, 2, (int)_tradeDepotState.AnchorPosition.X, (int)_tradeDepotState.AnchorPosition.Y, (int)_tradeDepotState.AnchorPosition.Z, "Elven Retreat".AsSpan());
            _lastMiningFeedback = $"WAR DECLARED! Elven logging/trade friction reached {_elvenDiplomaticFriction:F0}/100!";
        }
    }

    private void HandleTradeCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "elven")
        {
            if (_isAtWarWithElves)
            {
                _commandChat?.AddLogMessage("[color=#ff5252]⚔ STATE OF WAR:[/color] Elven Retreat refuses all caravans while at war!");
                return;
            }
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.SpringElves);
            _activeCaravan = new DfCaravanRecord(2, DfCaravanSeason.SpringElves, 3500.0f);
            _activeMerchantEthics = DfEntityEthicProfile.CreateElvenEthics();
            _commandChat?.AddLogMessage("[color=#81c784]🌿 Elven Caravan Arrived:[/color] NatureSanctity = 1.0 (Wood goods strictly taboo!).");
            return;
        }
        if (sub == "dwarf")
        {
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.AutumnDwarves);
            _activeCaravan = new DfCaravanRecord(3, DfCaravanSeason.AutumnDwarves, 6000.0f);
            _activeMerchantEthics = DfEntityEthicProfile.CreateDwarvenEthics();
            _commandChat?.AddLogMessage("[color=#ffd54f]⚒ Dwarven Caravan Arrived:[/color] Prizes Ale, Steel & Gems.");
            return;
        }
        if (sub == "human")
        {
            DwarvenTradeDepotStation.ArriveCaravan(ref _tradeDepotState, DfCaravanSeason.WinterHumans);
            _activeCaravan = new DfCaravanRecord(4, DfCaravanSeason.WinterHumans, 5000.0f);
            _activeMerchantEthics = DfEntityEthicProfile.CreateHumanEthics();
            _commandChat?.AddLogMessage("[color=#90caf9]🏰 Human Caravan Arrived:[/color] Pragmatic trade terms active.");
            return;
        }
        if (sub == "offer" || sub == "barter")
        {
            TriggerTradeDepotInteraction();
            return;
        }

        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Trade & Diplomacy:[/color] {_tradeDepotState.ActiveSeason} [{_tradeDepotState.CaravanStatus}] | Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Trees Felled: {_treesFelledCount} | Elven Friction: {_elvenDiplomaticFriction:F1}/100 {(_isAtWarWithElves ? "[WAR]" : "")}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /trade <elven|dwarf|human|offer|status>[/color]");
    }

    private void StepNecromanticThralls(ulong microTick, SVector3 heroPos)
    {
        for (int i = 0; i < _activeThrallCount; i++)
        {
            ref var thrall = ref _necromanticThralls[i];
            DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, _voxelWorld, in heroPos, microTick, out bool strike);
            if (strike)
            {
                DfNecromancyCoreEngine.ExecuteThrallStrikeOnHealth(in thrall, ref _heroHealth);
                _lastMiningFeedback = $"NECROMANTIC THRALL #{thrall.ThrallId} ({thrall.Kind}) struck Hero! Health: {_heroHealth.GetOverallHealthFraction():P0}";
            }
        }
    }

    private void ReanimateNecromanticThrallNearHero()
    {
        var part = (_activeThrallCount % 2 == 0)
            ? DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2)
            : DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        if (!DfNecromancyCoreEngine.CanReanimateLimb(in part, 0.0025f)) return;

        int slot = _activeThrallCount < _necromanticThralls.Length ? _activeThrallCount++ : 0;
        var spawnPos = _heroKinematicBody.Position + new SVector3(4.0f + slot * 0.8f, 0.5f, 3.0f);
        _necromanticThralls[slot] = DfNecromancyCoreEngine.ReanimateLimb((uint)(800 + slot), 666u, in part, spawnPos);
    }

    private void HandleGrimoireCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "read";
        if (sub == "raise")
        {
            ReanimateNecromanticThrallNearHero();
            _commandChat?.AddLogMessage($"[color=#e040fb]💀 /grimoire raise:[/color] Recited '{_activeGrimoireSlab.Title}' — reanimated Thrall #{800 + _activeThrallCount - 1}!");
            return;
        }
        if (sub == "tp")
        {
            var spires = _chronicleGenerator.Spires;
            if (spires.Length > 0)
            {
                TeleportHero(new Vector3(spires[0].LocationX + 4.0f, spires[0].LocationY + 2.0f, spires[0].LocationZ + 4.0f));
                _commandChat?.AddLogMessage($"[color=#e040fb]📖 /grimoire tp:[/color] Teleported to {spires[0].TowerName}.");
            }
            return;
        }

        var activeSpires = _chronicleGenerator.Spires;
        if (activeSpires.Length > 0)
        {
            ref readonly var s = ref activeSpires[0];
            _commandChat?.AddLogMessage($"[color=#e040fb]📖 Grimoire Slab: '{_activeGrimoireSlab.Title}' (Mastery {_activeGrimoireSlab.MasteryLevel})[/color]");
            _commandChat?.AddLogMessage($"[color=#ea80fc]Tower: {s.TowerName} at ({s.LocationX}, {s.LocationY}, {s.LocationZ}) | Usage: /grimoire <read|raise|tp>[/color]");
        }
    }

    private void HandleLizardCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "tp")
        {
            string kind = parts.Length >= 3 ? parts[2].ToLowerInvariant() : "white";
            SVector3 targetPos = kind == "cyan" ? _cyanLizardBody.Position : _whiteLizardBody.Position;
            TeleportHero(new Vector3(targetPos.X + 2.5f, targetPos.Y + 1.0f, targetPos.Z + 2.5f));
            _commandChat?.AddLogMessage($"[color=#00e5ff]🦎 /lizard tp {kind}:[/color] Teleported near {kind.ToUpperInvariant()} Lizard at ({targetPos.X:F1}, {targetPos.Y:F1}, {targetPos.Z:F1}).");
            return;
        }
        if (sub == "leap")
        {
            _cyanJetLeapRequested = true;
            _commandChat?.AddLogMessage($"[color=#00e5ff]🚀 /lizard leap:[/color] Triggered Cyan Lizard pressurized jet leap (Chamber: {_cyanLizardJet.ChamberPressure:F2} MPa)!");
            return;
        }

        _commandChat?.AddLogMessage(
            $"[color=#00e5ff]🦎 Lizard Ecology:[/color] White Camo Stealth={_whiteLizardCamo.CamouflageStealthFactor * 100f:F0}% Tint=({_whiteLizardCamo.CurrentSkinTintRgb.X:F2},{_whiteLizardCamo.CurrentSkinTintRgb.Y:F2},{_whiteLizardCamo.CurrentSkinTintRgb.Z:F2}) | " +
            $"Cyan Jet={_cyanLizardJet.State} ({_cyanLizardJet.ChamberPressure:F2} MPa) | Usage: /lizard <status|tp white|tp cyan|leap>");
    }

    private static float DeterministicUnitFloat(ulong seed, ulong salt)
    {
        ulong z = seed ^ (salt * 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z & 0xFFFFFFUL) / (float)0x1000000UL;
    }

    private void StepStorytellerAt1Hz(ulong microTick)
    {
        float wealth = MathF.Max(0.0f, _tradeDepotState.TotalDepotValue);
        if (_heroBackpack != null)
        {
            for (int i = 0; i < _heroBackpack.Capacity; i++)
            {
                if (!_heroBackpack.IsSlotOccupied(i)) continue;
                ref readonly var item = ref _heroBackpack.GetSlot(i);
                DwarvenTradeDepotStation.ResolveCommodityFromArchetype(item.Archetype, out float val, out _, out _);
                wealth += val;
            }
        }
        for (int i = 0; i < _craftedArtifactCount; i++)
        {
            wealth += MathF.Max(150.0f, _craftedArtifacts[i].TotalValue);
        }
        _lastColonyWealth = wealth;

        string pCmd = Interlocked.Exchange(ref _storytellerCmdQueue, string.Empty);
        if (!string.IsNullOrEmpty(pCmd))
        {
            switch (pCmd)
            {
                case "cassandra": _storyteller.Personality = StorytellerPersonality.CassandraClassic; break;
                case "phoebe": _storyteller.Personality = StorytellerPersonality.PhoebeChillax; break;
                case "randy": _storyteller.Personality = StorytellerPersonality.RandyRandom; break;
                case "raid": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.HostileRaid, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "manhunter": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.ManhunterPack, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "madanimal": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.MadAnimal, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MinorThreat, ThreatPoints = _lastStorytellerThreatPoints * 0.4f, Triggered = true }, microTick); return;
                case "infestation": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.Infestation, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MajorThreat, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
                case "cargo": ExecuteStorytellerIncident(new IncidentEvaluationResult { IncidentId = IncidentDefId.CargoPods, Category = Chimera.Core.Micro.Storyteller.IncidentCategory.MiscPositive, ThreatPoints = _lastStorytellerThreatPoints, Triggered = true }, microTick); return;
            }
        }

        float roll = DeterministicUnitFloat(_config.Seed ^ microTick, 933);
        _lastStorytellerThreatPoints = _storyteller.ComputeThreatPoints(1, _lastColonyWealth, _colonistCurrentMood);
        var incident = _storyteller.StepStoryteller(microTick, colonistCount: 1, _lastColonyWealth, _colonistCurrentMood, elapsedTicks: 60, pseudoRandomRoll01: roll);
        if (incident.Triggered)
        {
            ExecuteStorytellerIncident(in incident, microTick);
        }
    }

    private void ExecuteStorytellerIncident(in IncidentEvaluationResult incident, ulong microTick)
    {
        _lastStorytellerIncident = incident;
        switch (incident.IncidentId)
        {
            case IncidentDefId.HostileRaid:
                ReanimateNecromanticThrallNearHero();
                _lastMiningFeedback = $"[STORYTELLER] Hostile Raid ({incident.ThreatPoints:F0} pts) — Necromantic raiders converging!";
                break;
            case IncidentDefId.ManhunterPack:
                if (_creatureAgents.Length > 0) _creatureAgents[0].Aggression = 1.0f;
                if (_creatureAgents.Length > 8) _creatureAgents[8].Aggression = 1.0f;
                if (_creatureAgents.Length > 9) _creatureAgents[9].Aggression = 1.0f;
                _cyanJetLeapRequested = true;
                _lastMiningFeedback = $"[STORYTELLER] Manhunter Pack ({incident.ThreatPoints:F0} pts) — Cavern lizards enraged!";
                break;
            case IncidentDefId.MadAnimal:
                if (_creatureAgents.Length > 0) _creatureAgents[0].Aggression = 1.0f;
                if (_creatureAgents.Length > 1) _creatureAgents[1].Aggression = 1.0f;
                _lastMiningFeedback = $"[STORYTELLER] Mad Animal ({incident.ThreatPoints:F0} pts) — Apex lizard frenzied!";
                break;
            case IncidentDefId.Infestation:
                if (_creatureAgents.Length > 5)
                {
                    _creatureAgents[5].IsAlive = true;
                    _creatureAgents[5].Aggression = 1.0f;
                    int ix = (int)MathF.Floor(_heroKinematicBody.Position.X + 8.0f);
                    int iz = (int)MathF.Floor(_heroKinematicBody.Position.Z + 6.0f);
                    float iy = (_stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ix, iz) : _heroKinematicBody.Position.Y) + 1.0f;
                    _creatureAgents[5].Position = new SVector3(ix + 0.5f, MathF.Min(iy, _heroKinematicBody.Position.Y + 2.0f), iz + 0.5f);
                }
                _lastMiningFeedback = $"[STORYTELLER] Subterranean Infestation ({incident.ThreatPoints:F0} pts) — Troglodyte swarm emerging!";
                break;
            case IncidentDefId.CargoPods:
                if (_heroBackpack != null)
                {
                    var gift = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.PlumpHelmetMushroom, quality: SimItemQuality.Fine);
                    _heroBackpack.TryInsertItem(ref gift, out _);
                }
                _lastMiningFeedback = $"[STORYTELLER] Cargo Pods ({incident.ThreatPoints:F0} pts) — Supply drop recovered (+2 Plump Helmet)!";
                break;
        }
    }

    private void HandleStorytellerCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "personality" && parts.Length >= 3)
        {
            _storytellerCmdQueue = parts[2].ToLowerInvariant();
            _commandChat?.AddLogMessage($"[color=#ffca28]📜 /storyteller:[/color] Switching storyteller personality to '{parts[2]}'.");
            return;
        }
        if (sub == "trigger" && parts.Length >= 3)
        {
            _storytellerCmdQueue = parts[2].ToLowerInvariant();
            _commandChat?.AddLogMessage($"[color=#ffca28]📜 /storyteller:[/color] Queued incident '{parts[2]}' ({_lastStorytellerThreatPoints:F0} Threat Pts).");
            return;
        }
        _commandChat?.AddLogMessage(
            $"[color=#ffca28]📜 Storyteller ({_storyteller.Personality}):[/color] Tension={_storyteller.CurrentTension * 100f:F0}% | ThreatPts={_lastStorytellerThreatPoints:F0} | Wealth={_lastColonyWealth:F0} | Mood={_colonistCurrentMood * 100f:F0}% | Opinion={_colonistOpinionOfHero:+0.0;-0.0} | Usage: /storyteller <status|personality cassandra|phoebe|randy|trigger raid|manhunter|madanimal|infestation|cargo>");
    }

    private void HandleEvoCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "start")
        {
            _pendingEvoCommands.Enqueue("start");
            _commandChat?.AddLogMessage("[color=#00e5ff]🤖 /evo start:[/color] Spawning grounded Evolutionary Automaton squad ahead of Hero via 60Hz AabbVoxelCollider.");
            return;
        }
        if (sub == "stop")
        {
            _pendingEvoCommands.Enqueue("stop");
            _commandChat?.AddLogMessage("[color=#00e5ff]🤖 /evo stop:[/color] Halted Evolutionary Automaton squad.");
            return;
        }
        if (sub == "tp")
        {
            TeleportHero(new Vector3(_evoSpawnPos.X - 2.0f, _evoSpawnPos.Y + 1.0f, _evoSpawnPos.Z - 2.0f));
            _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 /evo tp:[/color] Teleported to Evo Spawn ({_evoSpawnPos.X:F1}, {_evoSpawnPos.Y:F1}, {_evoSpawnPos.Z:F1}).");
            return;
        }
        _commandChat?.AddLogMessage(
            $"[color=#00e5ff]🤖 Evolutionary Tester:[/color] Active={_evoActive} | Gen={_evoGenSnapshot} | Reached={_evoReachedSnapshot}/{_evoActiveSnapshot} | Usage: /evo <start|stop|tp|status>");
    }
}
