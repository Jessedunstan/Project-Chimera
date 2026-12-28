using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Appearance;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Ecology.Realization;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Beasts;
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
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Siege;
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
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Core.WorldGen.MacroGeometry;
using Chimera.Core.Logistics;
using Chimera.Core.Director;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Audio;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Scripts.Voxel;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.UI;
using Chimera.Presentation.Godot.Voxel;
using Chimera.Presentation.Godot.Magic;
using Chimera.Staging.HypergraphGenetics;
using Chimera.Staging.MagicSliders;
using Chimera.Staging.SubterraneanFauna;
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
    private MicroVoxelForestPresenter? _microVoxelForestPresenter;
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
    private readonly List<ChunkMeshData> _workerDirtyMeshesScratch = new(128);
    private readonly struct SpeechBubbleEvent
    {
        public readonly ulong EntityId;
        public readonly string Text;
        public readonly string Tone;
        public readonly float Duration;
        public readonly bool SpeakTts;
        public SpeechBubbleEvent(ulong entityId, string text, string tone, float duration = 4.0f, bool speakTts = true)
        {
            EntityId = entityId;
            Text = text;
            Tone = tone;
            Duration = duration;
            SpeakTts = speakTts;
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
    private readonly FluvialHydrologyEngine _fluvialHydrologyEngine = new(16, 8, 16);
    private VoxelMiningOverlayState _lastVoxelFractureOverlay = VoxelMiningOverlayState.Inactive;
    private bool _autoCaptureGeothermalGeyserProof;
    private BinauralSpatialAudioProfile _shelterBinauralAcoustics;
    private MeshCompressionStats _simdMesherStats;
    private readonly MicroSeismicAcousticsEngine _microSeismicEngine = new(16, 8, 16);
    private bool _heroWasGrounded;
    private GroundVibrationPulse _lastHeroGroundPulse;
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
    private TestSeedFluidVfxSite? _fluidVfxSite;
    private ulong _lastFluidVfxCaveInTick = ulong.MaxValue;
    private string _activeFluidVfxSiteId = string.Empty;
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

    // Z-Level Slicing & Focus Cutaway Uniforms (disabled sentinel allows slicing inside 500m+ mega-trees)
    private float _currentSliceY = Chimera.Presentation.Godot.Voxel.VoxelSliceCapRenderer.SliceDisabledSentinel;
    private float _focusAlpha = 0.0f;

    // Ecology & Hazard Simulation components
    private HorizonTerrainSkirtRenderer? _horizonSkirtRenderer;
    private EnvironmentalHazardCycle _hazardCycle = null!;
    private DiluvianRainHazardEngine _diluvianHazardEngine = null!;
    private volatile float _heroDiluvianCrushForceNewtons;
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
    private ulong _simBotTick; // main thread only: one count for each _PhysicsProcess step of the SimBots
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
    private AudioStreamGenerator? _rumbleGenerator;
    private AudioStreamGeneratorPlayback? _rumblePlayback;
    private float _rumblePhase;
    private float _rumbleSubPhase;
    private float _rumbleFilteredNoise;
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
    private readonly DesignationCommandQueue _pendingArchitectOrders = new(); // main thread -> worker: orders and cancel boxes, in arrival order
    private volatile int _queuedColonistOrderCount;

    // WriteExact: the worker writes ExactVoxel only if the cell still holds ExpectedVoxel (main-thread pours, harvests, wear).
    private readonly record struct VoxelEditAction(int X, int Y, int Z, MaterialId Material, bool IsMine, StrikerGeometry Striker = default, int SlotIndex = 0, bool IsInstant = false,
        bool WriteExact = false, Chimera.Core.Voxels.Voxel ExactVoxel = default, Chimera.Core.Voxels.Voxel ExpectedVoxel = default,
        System.Numerics.Vector3? LocalHit = null, System.Numerics.Vector3? StrikeDir = null);

    /// <summary>Main thread: asks the worker (the only voxel writer) to change one cell from <paramref name="expected"/> to <paramref name="exact"/>.</summary>
    private void EnqueueExactVoxelWrite(int x, int y, int z, in Chimera.Core.Voxels.Voxel expected, in Chimera.Core.Voxels.Voxel exact) =>
        _pendingEdits.Enqueue(new VoxelEditAction(x, y, z, exact.Material, IsMine: false, WriteExact: true, ExactVoxel: exact, ExpectedVoxel: expected));
    private readonly Dictionary<(int X, int Y, int Z), float> _accumulatedMiningDamage = new();
    private volatile string _lastMiningFeedback = "Ready (Pickaxe: 12.5cm Micro-Voxel Carving | [T] /detonate | /barn)";
    private readonly CopyOnWriteMicroBrickPool _fallbackMicroBrickPool = new();
    private CopyOnWriteMicroBrickPool _microBrickPool => _voxelWorld?.MicroBricks ?? _fallbackMicroBrickPool;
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

    private GpuParticles3D? _cavernSporeParticles;

    private int _avalancheCliffX = 12;
    private int _avalancheCliffZ = 12;
    private int _avalancheCliffBaseY = 60;

    private const float StorytellerBannerSeconds = 5.0f; // UI display time

    private TroglodyteTribeState _troglodyteTribeState = TroglodyteTribeState.CreateDefault(1);

    private bool _ttsAudioEnabled = true;

    private readonly TeleportPrewarmGate _teleportPrewarm = new();
    private volatile int _simWorkerThreadId;
    private Vector3 _teleportPrewarmTarget;
    private volatile int _postTeleportBurstTicks;
    private readonly SimBotPersistentMemorySidecar _simBotMemorySidecar = new();

    public override void _ExitTree()
    {
        _isPaused = true;
        SavePlayerSession();
        _simBotMemorySidecar.SaveAndCompactAll(_config.SeedString, runSleepCompaction: true);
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
        _diplomacyGraph?.Dispose();
        _diplomacyLedger?.Dispose();
        _historicalLedger.Dispose();
        _rumblePlayback = null;
        try
        {
            AudioServer.Lock();
            try
            {
                if (_rumblePlayer != null)
                {
                    _rumblePlayer.Stop();
                    _rumblePlayer.Stream = null;
                }
                if (_placementAudioPlayer != null)
                {
                    _placementAudioPlayer.Stop();
                    _placementAudioPlayer.Stream = null;
                }
            }
            finally
            {
                AudioServer.Unlock();
            }
        }
        catch
        {
        }
        _rumbleGenerator = null;
        if (_commandChat != null)
        {
            _commandChat.OnCommandExecuted -= HandleChatCommand;
        }
        base._ExitTree();
    }

    private void SavePlayerSession()
    {
        _simBotMemorySidecar.SaveAndCompactAll(_config.SeedString, runSleepCompaction: false);
        if (_cameraController == null) return;
        // A capture run starts from the seed only, so it must not change the spawn of normal play.
        if (_isAutomatedCaptureRun) return;
        Vector3 pos = _cameraController.HeroPosition;
        bool invalidOverworldElevation = !IsRadialHollowEarthActive && pos.Y <= 0.0f;
        if (pos.LengthSquared() < 0.01f || invalidOverworldElevation) return;
        var state = new PlayerSessionState(
            _config.Seed,
            pos.X,
            pos.Y,
            pos.Z,
            0.0f,
            0.0f,
            _activeHotbarSlot,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            null,
            _orbWayfinder.IsNamed ? _orbWayfinder.OrbName : null
        );
        PlayerSessionPersistence.SaveSession(in state, _heroBackpackView); // the published copy: the worker owns the backpack
        // Auto-save backups (MainWorld.AutoSave.cs): a copy of this save when the ring wants one. Below the capture gate.
        int backupSlot = _autoSaveRing?.RecordSave(AutoSaveNow) ?? -1;
        if (backupSlot >= 0) PlayerSessionPersistence.CopySessionToBackup(_config.Seed, backupSlot);
    }
}
