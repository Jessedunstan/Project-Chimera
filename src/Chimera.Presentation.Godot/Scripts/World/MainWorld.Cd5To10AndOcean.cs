using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Genetics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.WorldGen.CavernBiomes;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for CD-5..CD-10 &amp; Ocean Soliton polish:
/// <list type="bullet">
/// <item>CD-5 / CD-6: <see cref="PickpocketAndJailEngine"/> (dynamic pickpockets, rope hogtie, shoulder carry, voxel jail).</item>
/// <item>CD-7: <see cref="AllometricWyvernState"/> (Kleiber's-Law M^0.75 allometric growth &amp; saddle capacity).</item>
/// <item>CD-8: <see cref="BrassBathysphereState"/> (riveted bronze &amp; iron pressure-bell with ballast cisterns).</item>
/// <item>CD-10: <see cref="SkyStoneAirshipState"/> (shuttered altitude-locked magnetic sky-stone airship).</item>
/// <item>Ocean Soliton: <see cref="SpectralOceanField.SampleShoalingAndSolitonWave"/> KdV sech^2 swell &amp; shoaling foam.</item>
/// </list>
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated buffers (0B steady-state GC),
/// and strict Godot CW <c>CullModeEnum.Back</c> procedural voxel/mesh geometry (zero BoxMesh/SphereMesh/CylinderMesh).
/// </summary>
public partial class MainWorld
{
    private enum Cd5To10RequestKind : byte
    {
        RegisterPickpocket = 0,
        HogtieCriminal = 1,
        CarryCriminal = 2,
        LockInJail = 3,
        SetJailWalls = 4,
        FeedWyvern = 5,
        ResetWyvern = 6,
        SetSubmarineBallast = 7,
        PressurizeSubmarine = 8,
        ResetSubmarine = 9,
        SetSkyshipShutter = 10,
        SetSkyshipLockAlt = 11,
        SetSkyshipSail = 12,
        ConfigureSoliton = 13
    }

    private readonly record struct Cd5To10Request(
        Cd5To10RequestKind Kind,
        float FloatA = 0.0f,
        float FloatB = 0.0f,
        float FloatC = 0.0f,
        float FloatD = 0.0f,
        int IntA = -1,
        ulong EntityId = 0UL,
        SVector3 VecA = default);

    public sealed class Cd5To10SnapshotFrame
    {
        public readonly ThiefBountyRecord[] Criminals = new ThiefBountyRecord[PickpocketAndJailEngine.MaxCriminals];
        public int ActiveCriminalCount;
        public bool JailWallsIntact;
        public float HeroCarryBurdenKg;
        public float TotalJailBountyPaid;
        public SVector3 JailAnchor;

        public AllometricWyvernState Wyvern;
        public CreatureSomaticState WyvernSomatic;
        public MultiSpeciesGenome WyvernGenome;
        public float Daylight01;
        public SVector3 WyvernAnchor;

        public BrassBathysphereState Submarine;
        public SVector3 SubmarineAnchor;
        public float SubmarineVelocityY;

        public SkyStoneAirshipState Airship;
        public SVector3 AirshipPos;
        public SVector3 AirshipVelocity;
        public float AirshipYawRad;

        public OceanSurfaceSample SolitonCenterSample;
        public float SolitonAmplitudeM;
        public float SolitonCenterX;
        public float SolitonPhaseSpeedMs;
        public float SolitonWaterDepthM;
        public float SolitonOpenFetchM;
        public float SolitonWindSpeedMs;
        public SVector3 OceanAnchor;

        public double SimTimeSeconds;
        public ulong MicroTickIndex;
        public bool Initialized;
    }

    private const int SolitonGridRes = 17;
    private const int SolitonVertexCount = SolitonGridRes * SolitonGridRes;
    private const float SolitonPatchSpanMeters = 48.0f;

    private readonly PickpocketAndJailEngine _pickpocketJailEngine = new();
    private readonly ConcurrentQueue<Cd5To10Request> _pendingCd5To10Requests = new();

    private readonly Cd5To10SnapshotFrame[] _cd5To10SnapshotBuffers =
    {
        new Cd5To10SnapshotFrame(),
        new Cd5To10SnapshotFrame()
    };
    private DoubleBufferedSnapshot<Cd5To10SnapshotFrame>? _cd5To10SnapshotBuffer;
    private int _cd5To10SnapshotBufIdx;
    private bool _cd5To10Initialized;

    private bool _cdJailWallsIntact = true;
    private bool _cdJailVoxelsStamped;
    private float _cdHeroCarryBurdenKg;
    private float _cdTotalJailBountyPaid;
    private ulong _cdNextCriminalId = 5000UL;
    private SVector3 _cdJailAnchor;

    private AllometricWyvernState _wyvernState;
    private CreatureSomaticState _wyvernSomatic;
    private MultiSpeciesGenome _wyvernGenome;
    private SVector3 _cdWyvernAnchor;

    private BrassBathysphereState _submarineState;
    private float _submarineTargetBallast01;
    private float _prevSubmarineDepthMeters = 4.0f;
    private float _submarineVelocityY;
    private SVector3 _cdSubmarineAnchor;

    private SkyStoneAirshipState _skyshipState;
    private float _skyshipTargetShutter01 = 0.55f;
    private float _skyshipSailTrim01 = 0.65f;
    private float _skyshipWindSpeedMs = 11.5f;
    private float _skyshipOrbitPhaseRad;
    private float _prevAirshipAltitudeMeters = 42.0f;
    private float _airshipVelocityY;
    private SVector3 _cdAirshipAnchor;

    private float _solitonCenterX;
    private float _solitonPhaseSpeedMs = 8.0f;
    private float _solitonAmplitudeM = 3.5f;
    private float _solitonWaterDepthM = 80.0f;
    private float _solitonOpenFetchM = 280.0f;
    private OceanSurfaceSample _latestSolitonSample;

    // Main-thread procedural CW CullModeEnum.Back nodes & pre-allocated soliton buffers
    private Node3D? _cd5To10Root;
    private MeshInstance3D? _cdJailCellMesh;
    private readonly MeshInstance3D?[] _cdCriminalMeshes = new MeshInstance3D?[PickpocketAndJailEngine.MaxCriminals];
    private readonly StandardMaterial3D?[] _cdCriminalMats = new StandardMaterial3D?[PickpocketAndJailEngine.MaxCriminals];

    private Node3D? _cdWyvernNode;
    private MeshInstance3D? _cdWyvernBodyMesh;
    private MeshInstance3D? _cdWyvernLeftWingMesh;
    private MeshInstance3D? _cdWyvernRightWingMesh;
    private StandardMaterial3D? _cdWyvernBodyMat;

    private MeshInstance3D? _cdSubmarineMesh;
    private StandardMaterial3D? _cdSubmarineMat;

    private Node3D? _cdAirshipNode;
    private MeshInstance3D? _cdAirshipHullMesh;
    private MeshInstance3D? _cdAirshipShutterMesh;

    private MeshInstance3D? _cdSolitonWaveMesh;
    private ArrayMesh? _cdSolitonArrayMesh;
    private StandardMaterial3D? _cdSolitonMat;
    private readonly GVector3[] _cdSolitonVerts = new GVector3[SolitonVertexCount];
    private readonly GVector3[] _cdSolitonNormals = new GVector3[SolitonVertexCount];
    private readonly GColor[] _cdSolitonColors = new GColor[SolitonVertexCount];
    private readonly int[] _cdSolitonIndices = BuildSolitonGridIndices(SolitonGridRes);
    private readonly global::Godot.Collections.Array _cdSolitonMeshArrays = CreateCdSolitonArrayBuffer();
    private ulong _lastSolitonVisualTick = ulong.MaxValue;

    private static global::Godot.Collections.Array CreateCdSolitonArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    /// <summary>
    /// Startup hook (`_Ready` in `MainWorld.Startup.cs`): initializes CD-5..CD-10 engines
    /// (<see cref="PickpocketAndJailEngine"/>, <see cref="AllometricWyvernState"/>,
    /// <see cref="BrassBathysphereState"/>, <see cref="SkyStoneAirshipState"/>) and
    /// <see cref="SpectralOceanField.SampleShoalingAndSolitonWave"/> telemetry, grounded from real terrain/ocean anchors.
    /// </summary>
    public void InitCd5To10AndOcean()
    {
        int jx = (int)MathF.Floor(_shelterCenterPos.X - 14.0f);
        int jz = (int)MathF.Floor(_shelterCenterPos.Z + 14.0f);
        int jy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(jx, jz) + 1 : (int)MathF.Floor(_shelterCenterPos.Y);
        _cdJailAnchor = new SVector3(jx + 0.5f, jy, jz + 0.5f);

        int wx = (int)MathF.Floor(_shelterCenterPos.X + 18.0f);
        int wz = (int)MathF.Floor(_shelterCenterPos.Z - 16.0f);
        int wy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(wx, wz) + 1 : (int)MathF.Floor(_shelterCenterPos.Y);
        _cdWyvernAnchor = new SVector3(wx + 0.5f, wy, wz + 0.5f);

        int ax = (int)MathF.Floor(_shelterCenterPos.X - 26.0f);
        int az = (int)MathF.Floor(_shelterCenterPos.Z - 28.0f);
        int ay = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ax, az) + 1 : (int)MathF.Floor(_shelterCenterPos.Y);
        _cdAirshipAnchor = new SVector3(ax + 0.5f, ay, az + 0.5f);

        SVector3 oceanOrigin = _oceanAnchorOrigin.LengthSquared() > 1e-4f
            ? _oceanAnchorOrigin
            : new SVector3(_shelterCenterPos.X + 48.0f, _config.WaterSeaLevelY, _shelterCenterPos.Z + 48.0f);
        _cdSubmarineAnchor = new SVector3(oceanOrigin.X + 6.0f, _config.WaterSeaLevelY, oceanOrigin.Z + 6.0f);

        _wyvernState = AllometricWyvernState.CreateHatchling();
        ulong wyvernSeed = (_config.Seed != 0 ? _config.Seed : 0x3249654f4f44954UL) ^ 0x7799AABBUL;
        _wyvernGenome = MultiSpeciesGenome.CreateDefault(SpeciesArchetype.SubterraneanLizard, wyvernSeed);
        _wyvernSomatic = CreatureSomaticState.FromMultiSpeciesGenome(
            in _wyvernGenome,
            isNocturnal: false,
            isCarnivore: true,
            initialHunger01: _wyvernState.Vitality.Hunger01,
            initialDaylight01: 1.0f);
        _wyvernState.Vitality.BodyScale = _wyvernSomatic.SizeScale;
        _wyvernState.Vitality.MetabolicRate = _wyvernSomatic.MetabolismScale;
        _submarineState = new BrassBathysphereState
        {
            DepthMeters = 4.0f,
            BallastFill01 = 0.25f,
            HullYieldKpa = 1200.0f,
            InternalPressureKpa = 101.325f,
            IsHullCrushed = false
        };
        _submarineTargetBallast01 = 0.25f;

        _skyshipState = new SkyStoneAirshipState
        {
            AltitudeMeters = 42.0f,
            SkyStoneShutter01 = _skyshipTargetShutter01,
            TargetLockAltitudeM = 180.0f,
            ForwardSpeedMs = 6.5f
        };

        _solitonCenterX = oceanOrigin.X;
        _latestSolitonSample = SpectralOceanField.SampleShoalingAndSolitonWave(
            oceanOrigin.X,
            oceanOrigin.Z,
            0.0,
            MathF.Max(2.0f, _spectralOceanField.CurrentParameters.WindSpeedMs),
            _solitonWaterDepthM,
            _solitonOpenFetchM,
            _solitonCenterX,
            _solitonPhaseSpeedMs,
            _solitonAmplitudeM);

        _cd5To10SnapshotBuffer ??= new DoubleBufferedSnapshot<Cd5To10SnapshotFrame>(_cd5To10SnapshotBuffers[0]);
        _prevSubmarineDepthMeters = _submarineState.DepthMeters;
        _submarineVelocityY = 0.0f;
        _prevAirshipAltitudeMeters = _skyshipState.AltitudeMeters;
        _airshipVelocityY = 0.0f;
        _cdJailVoxelsStamped = false;
        PublishCd5To10Snapshot(0UL);
        _cd5To10Initialized = true;
    }

    internal bool TryGetCd5To10CollisionSnapshot(out Cd5To10SnapshotFrame? snap)
    {
        if (!_cd5To10Initialized || _cd5To10SnapshotBuffer == null)
        {
            snap = null;
            return false;
        }
        snap = _cd5To10SnapshotBuffer.Current;
        return snap != null && snap.Initialized;
    }

    /// <summary>
    /// 60Hz simulation worker hook (`StartSimulationWorker` in `MainWorld.SimulationWorker.cs`):
    /// drains pending requests and steps CD-5..CD-10 engines + soliton sampling deterministically with 0B GC.
    /// </summary>
    public void StepCd5To10AndOcean(ulong microTick)
    {
        if (!_cd5To10Initialized)
        {
            InitCd5To10AndOcean();
        }

        DrainCd5To10Requests();

        if (!_cdJailVoxelsStamped && _voxelWorld != null)
        {
            StampCdJailCellFloorInVoxelWorld();
            _cdJailVoxelsStamped = true;
        }

        const float dt = SimulationConstants.FixedMicroDeltaTime;
        float daylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
        float wyvernThreat = ComputeNormalizedDiluvianHazard();
        if (_heroKinematicBody.Position != SVector3.Zero &&
            SVector3.DistanceSquared(_heroKinematicBody.Position, _cdWyvernAnchor) < 36.0f &&
            _wyvernState.Stage == WyvernGrowthStage.Hatchling)
        {
            wyvernThreat = MathF.Max(wyvernThreat, 0.35f);
        }
        bool wyvernExerting = _wyvernSomatic.BehaviorMode == CreatureBehaviorMode.Hunting ||
                              _wyvernSomatic.BehaviorMode == CreatureBehaviorMode.Fleeing;
        _wyvernSomatic.StepSomatic(
            microTick,
            dt,
            daylight01,
            wyvernExerting,
            hasTarget: _wyvernSomatic.Hunger01 > 0.42f,
            threatLevel01: wyvernThreat);
        _wyvernState.Vitality.Fear01 = MathF.Max(_wyvernState.Vitality.Fear01, _wyvernSomatic.Fear01);
        _wyvernState.Vitality.Step(dt, daylight01, wyvernExerting);

        // Real predatory biomass consumption from FoodWebEcosystem when hungry and awake (0B GC)
        if (_wyvernSomatic.IsSleeping == 0 &&
            _wyvernSomatic.Hunger01 > 0.45f &&
            (microTick % 60UL) == 37UL &&
            _ecosystemSim?.FoodWeb != null)
        {
            float biteKg = Math.Clamp(_wyvernState.BiomassKg * 0.04f, 0.35f, 4.0f);
            float preyKg = _wyvernSomatic.ConsumePreyBiomass(
                biteKg,
                MathF.Max(4.5f, _wyvernState.BiomassKg),
                _ecosystemSim.FoodWeb,
                predatorSpeciesId: null,
                preySpeciesId: null,
                fallbackPreyLevel: TrophicLevel.PrimaryConsumer,
                microTickIndex: microTick);
            if (preyKg > 0.0f)
            {
                _wyvernState.FeedBiomass(preyKg);
            }
        }

        _wyvernState.Vitality.Hunger01 = _wyvernSomatic.Hunger01;
        _wyvernState.Vitality.Stamina01 = _wyvernSomatic.Stamina01;
        _wyvernState.Vitality.RestEnergy01 = 1.0f - _wyvernSomatic.Fatigue01;
        _wyvernState.Vitality.Fear01 = _wyvernSomatic.Fear01;
        _wyvernState.Vitality.ActivityPhase = _wyvernSomatic.BehaviorMode switch
        {
            CreatureBehaviorMode.Resting => CreatureVitalityPhase.Resting,
            CreatureBehaviorMode.Hunting => CreatureVitalityPhase.Hunting,
            CreatureBehaviorMode.Fleeing => CreatureVitalityPhase.Fleeing,
            _ => CreatureVitalityPhase.Foraging
        };

        _pickpocketJailEngine.Step(dt, _cdJailWallsIntact);
        float prevSubDepth = _submarineState.DepthMeters;
        _submarineState.Step(dt, _submarineTargetBallast01);
        _submarineVelocityY = -( _submarineState.DepthMeters - prevSubDepth ) / dt;
        _prevSubmarineDepthMeters = _submarineState.DepthMeters;

        float prevAirAlt = _skyshipState.AltitudeMeters;
        _skyshipState.Step(dt, _skyshipTargetShutter01, _skyshipSailTrim01, _skyshipWindSpeedMs);
        _airshipVelocityY = (_skyshipState.AltitudeMeters - prevAirAlt) / dt;
        _prevAirshipAltitudeMeters = _skyshipState.AltitudeMeters;

        float orbitRadius = 42.0f;
        _skyshipOrbitPhaseRad += (_skyshipState.ForwardSpeedMs * dt) / orbitRadius;
        if (_skyshipOrbitPhaseRad > MathF.Tau) _skyshipOrbitPhaseRad -= MathF.Tau;

        double simSec = microTick * (double)dt;
        float windMs = MathF.Max(2.0f, _spectralOceanField.CurrentParameters.WindSpeedMs);
        SVector3 oceanOrigin = _oceanAnchorOrigin.LengthSquared() > 1e-4f
            ? _oceanAnchorOrigin
            : new SVector3(_shelterCenterPos.X + 48.0f, _config.WaterSeaLevelY, _shelterCenterPos.Z + 48.0f);

        _latestSolitonSample = SpectralOceanField.SampleShoalingAndSolitonWave(
            oceanOrigin.X,
            oceanOrigin.Z,
            simSec,
            windMs,
            _solitonWaterDepthM,
            _solitonOpenFetchM,
            _solitonCenterX,
            _solitonPhaseSpeedMs,
            _solitonAmplitudeM);

        PublishCd5To10Snapshot(microTick);
    }

    /// <summary>
    /// Frame presentation hook (`_Process` in `MainWorld.Process.cs`):
    /// updates procedural CW <c>CullModeEnum.Back</c> voxel/mesh geometry from the lock-free snapshot.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RenderCd5To10AndOcean()
    {
        if (!_cd5To10Initialized || _cd5To10SnapshotBuffer == null) return;
        Cd5To10SnapshotFrame snap = _cd5To10SnapshotBuffer.Current;
        if (!snap.Initialized) return;

        EnsureCd5To10VisualNodes();

        // 1. CD-5 / CD-6 Jail & Criminals
        if (_cdJailCellMesh != null)
        {
            _cdJailCellMesh.Position = new GVector3(snap.JailAnchor.X, snap.JailAnchor.Y, snap.JailAnchor.Z);
            _cdJailCellMesh.Visible = true;
        }

        GVector3 heroPos = _cameraController?.HeroPosition ?? new GVector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
        for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
        {
            var mesh = _cdCriminalMeshes[i];
            var mat = _cdCriminalMats[i];
            if (mesh == null || mat == null) continue;

            ref readonly ThiefBountyRecord c = ref snap.Criminals[i];
            if (c.Active == 0)
            {
                mesh.Visible = false;
                continue;
            }

            mesh.Visible = true;
            if (c.State == CriminalCaptureState.Carried)
            {
                mesh.Position = heroPos + new GVector3(0.45f, 1.35f, 0.0f);
                mesh.Rotation = new GVector3(0.0f, 0.0f, MathF.PI * 0.5f);
            }
            else if (c.State == CriminalCaptureState.Hogtied)
            {
                mesh.Position = new GVector3(c.Position.X, c.Position.Y + 0.35f, c.Position.Z);
                mesh.Rotation = new GVector3(MathF.PI * 0.5f, 0.0f, 0.0f);
            }
            else
            {
                mesh.Position = new GVector3(c.Position.X, c.Position.Y + 0.85f, c.Position.Z);
                mesh.Rotation = GVector3.Zero;
            }

            mat.AlbedoColor = c.State switch
            {
                CriminalCaptureState.Free => new GColor(0.95f, 0.32f, 0.18f),
                CriminalCaptureState.Hogtied => new GColor(0.98f, 0.82f, 0.18f),
                CriminalCaptureState.Carried => new GColor(0.24f, 0.88f, 0.96f),
                CriminalCaptureState.Jailed => new GColor(0.38f, 0.55f, 0.88f),
                _ => Colors.White
            };
        }

        // 2. CD-7 Allometric Wyvern (Somatic, Circadian, Genetics & FoodWeb expression)
        if (_cdWyvernNode != null && _cdWyvernBodyMesh != null && _cdWyvernLeftWingMesh != null && _cdWyvernRightWingMesh != null && _cdWyvernBodyMat != null)
        {
            bool isSleeping = snap.WyvernSomatic.IsSleeping != 0 || snap.WyvernSomatic.BehaviorMode == CreatureBehaviorMode.Resting;
            bool isHunting = !isSleeping && snap.WyvernSomatic.BehaviorMode == CreatureBehaviorMode.Hunting;
            bool isFleeing = !isSleeping && (snap.WyvernSomatic.BehaviorMode == CreatureBehaviorMode.Fleeing || snap.WyvernSomatic.Fear01 > 0.55f);

            float settleY = isSleeping ? 0.28f : 0.45f;
            _cdWyvernNode.Position = new GVector3(snap.WyvernAnchor.X, snap.WyvernAnchor.Y + settleY, snap.WyvernAnchor.Z);
            float span = Math.Max(0.85f, snap.Wyvern.WingspanMeters);
            float geneticScale = Math.Clamp(snap.WyvernSomatic.SizeScale > 0.0f ? snap.WyvernSomatic.SizeScale : 1.0f, 0.65f, 1.65f);
            float bodyScale = Math.Clamp(span * 0.32f * geneticScale, 0.30f, 2.40f);
            _cdWyvernBodyMesh.Scale = new GVector3(bodyScale, isSleeping ? bodyScale * 0.80f : bodyScale, bodyScale * 1.35f);

            float staminaAmp = Math.Clamp(0.40f + 0.60f * snap.WyvernSomatic.Stamina01, 0.30f, 1.0f);
            float flapFreq = isSleeping ? 0.9f : (isFleeing ? 6.4f : (isHunting ? 5.0f : 3.6f));
            float flapAmp = isSleeping ? 0.05f : (0.32f * staminaAmp * (isHunting || isFleeing ? 1.25f : 1.0f));
            float flap = isSleeping
                ? -0.42f + MathF.Sin((float)snap.SimTimeSeconds * flapFreq) * flapAmp
                : MathF.Sin((float)snap.SimTimeSeconds * flapFreq) * flapAmp;
            float halfSpan = span * 0.5f * geneticScale;
            _cdWyvernLeftWingMesh.Position = new GVector3(-bodyScale * 0.45f, bodyScale * 0.25f, 0.0f);
            _cdWyvernLeftWingMesh.Scale = new GVector3(halfSpan, bodyScale * 0.12f, bodyScale * 0.75f);
            _cdWyvernLeftWingMesh.Rotation = new GVector3(0.0f, 0.0f, flap);

            _cdWyvernRightWingMesh.Position = new GVector3(bodyScale * 0.45f, bodyScale * 0.25f, 0.0f);
            _cdWyvernRightWingMesh.Scale = new GVector3(halfSpan, bodyScale * 0.12f, bodyScale * 0.75f);
            _cdWyvernRightWingMesh.Rotation = new GVector3(0.0f, 0.0f, -flap);

            float heatGlow = Math.Clamp(snap.Wyvern.BreathThermalEnergyKj / 6500.0f, 0.0f, 1.0f);
            float stateGlow = isSleeping ? 0.15f : (isFleeing ? 1.35f : (isHunting ? 1.20f : 1.0f));
            float hungerDim = 1.0f - Math.Clamp(snap.WyvernSomatic.Hunger01 * 0.20f, 0.0f, 0.20f);
            GColor stageColor = snap.Wyvern.Stage switch
            {
                WyvernGrowthStage.Hatchling => new GColor(0.75f, 0.42f, 0.24f),
                WyvernGrowthStage.Juvenile => new GColor(0.84f, 0.34f, 0.18f),
                WyvernGrowthStage.SubAdult => new GColor(0.92f, 0.28f, 0.14f),
                WyvernGrowthStage.RideableDragon => new GColor(0.96f, 0.22f, 0.12f),
                _ => new GColor(0.8f, 0.3f, 0.2f)
            };
            _cdWyvernBodyMat.AlbedoColor = new GColor(
                Math.Clamp(stageColor.R * hungerDim, 0.1f, 1.0f),
                Math.Clamp(stageColor.G * hungerDim * (isFleeing ? 1.15f : 1.0f), 0.1f, 1.0f),
                Math.Clamp(stageColor.B * (isFleeing ? 1.35f : hungerDim), 0.1f, 1.0f));
            _cdWyvernBodyMat.Emission = isFleeing ? new GColor(0.55f, 0.85f, 1.0f) : new GColor(1.0f, 0.45f, 0.12f);
            _cdWyvernBodyMat.EmissionEnergyMultiplier = (0.25f + heatGlow * 2.2f) * stateGlow * staminaAmp;
        }

        // 3. CD-8 Brass Bathysphere (riveted bronze & iron pressure-bell with ballast cisterns)
        if (_cdSubmarineMesh != null && _cdSubmarineMat != null)
        {
            _cdSubmarineMesh.Position = new GVector3(
                snap.SubmarineAnchor.X,
                _config.WaterSeaLevelY - snap.Submarine.DepthMeters,
                snap.SubmarineAnchor.Z);
            _cdSubmarineMat.AlbedoColor = snap.Submarine.IsHullCrushed
                ? new GColor(0.88f, 0.16f, 0.14f)
                : new GColor(0.68f, 0.56f, 0.28f);
        }

        // 4. CD-10 Sky-Stone Airship
        if (_cdAirshipNode != null && _cdAirshipShutterMesh != null)
        {
            _cdAirshipNode.Position = new GVector3(snap.AirshipPos.X, snap.AirshipPos.Y, snap.AirshipPos.Z);
            _cdAirshipNode.Rotation = new GVector3(0.0f, snap.AirshipYawRad, 0.0f);
            float shutterAngle = snap.Airship.SkyStoneShutter01 * (MathF.PI * 0.42f);
            _cdAirshipShutterMesh.Rotation = new GVector3(shutterAngle, 0.0f, 0.0f);
        }

        // 5. Ocean Soliton KdV Wave Patch (throttled to 20Hz visual upload, 0B GC)
        UpdateSolitonWaveVisualMesh(snap);
    }

    /// <summary>
    /// Command Chat router for `/pickpocket`, `/jail`, `/wyvern`, `/bathysphere` (`/divingbell`), `/skyship`, `/ocean_soliton`.
    /// </summary>
    public bool TryHandleCd5To10AndOceanCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/pickpocket":
                return HandlePickpocketCommand(parts);
            case "/jail":
                return HandleJailCommand(parts);
            case "/wyvern":
                return HandleWyvernCommand(parts);
            case "/bathysphere":
            case "/divingbell":
                return HandleBathysphereCommand(parts);
            case "/skyship":
                return HandleSkyshipCommand(parts);
            case "/ocean_soliton":
                return HandleOceanSolitonCommand(parts);
            default:
                return false;
        }
    }

    private bool HandlePickpocketCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        switch (sub)
        {
            case "theft":
            case "steal":
            case "spawn":
            {
                float gold = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float g)
                    ? Math.Max(1.0f, g)
                    : 40.0f;
                ulong eid = _cdNextCriminalId++;
                SVector3 spawnPos = new(heroPos.X + 1.5f, heroPos.Y, heroPos.Z + 1.0f);
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(
                    Cd5To10RequestKind.RegisterPickpocket,
                    FloatA: gold,
                    EntityId: eid,
                    VecA: spawnPos));
                _commandChat?.AddLogMessage($"[color=#ff8a65]🕵️ Pickpocket (CD-5):[/color] Thief #{eid} fled with {gold:F0}g near Hero. Use `/pickpocket hogtie` while within 2.5m!");
                return true;
            }

            case "hogtie":
            {
                int idx = parts.Length >= 3 && int.TryParse(parts[2], out int i) ? i : FindNearestCriminalIndex(heroPos, CriminalCaptureState.Free);
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.HogtieCriminal, IntA: idx, VecA: heroPos));
                _commandChat?.AddLogMessage($"[color=#ffd54f]🪢 Hogtie (CD-5):[/color] Attempting rope hogtie on criminal slot {idx} (requires <=2.5m proximity).");
                return true;
            }

            case "carry":
            case "lift":
            {
                int idx = parts.Length >= 3 && int.TryParse(parts[2], out int i) ? i : FindNearestCriminalIndex(heroPos, CriminalCaptureState.Hogtied);
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.CarryCriminal, IntA: idx));
                _commandChat?.AddLogMessage($"[color=#4fc3f7]💪 Shoulder Carry (CD-5):[/color] Lifting hogtied criminal slot {idx} (+72 kg burden). Use `/jail lock {idx}` to incarcerate.");
                return true;
            }

            case "status":
            default:
            {
                var snap = _cd5To10SnapshotBuffer?.Current;
                if (snap == null)
                {
                    _commandChat?.AddLogMessage("[color=#ff8a65]🕵️ Pickpocket (CD-5):[/color] Initializing...");
                    return true;
                }
                _commandChat?.AddLogMessage(
                    $"[color=#ff8a65]🕵️ Pickpocket & Carry (CD-5):[/color] Active={snap.ActiveCriminalCount}/{PickpocketAndJailEngine.MaxCriminals} | CarryBurden={snap.HeroCarryBurdenKg:F0}kg | Subcommands: `/pickpocket theft [gold]`, `hogtie [idx]`, `carry [idx]`");
                for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
                {
                    ref readonly var c = ref snap.Criminals[i];
                    if (c.Active == 0) continue;
                    _commandChat?.AddLogMessage(
                        $"  Slot [{i}] ID={c.EntityId} | State={c.State} | Gold={c.StolenGoldValue:F0}g | Rope={c.RopeIntegrity01:P0} | DigOut={c.EscapeDigProgress01:P0}");
                }
                return true;
            }
        }
    }

    private bool HandleJailCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        switch (sub)
        {
            case "lock":
            case "cell":
            {
                int idx = parts.Length >= 3 && int.TryParse(parts[2], out int i) ? i : FindCriminalIndexForJail(heroPos);
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.LockInJail, IntA: idx));
                _commandChat?.AddLogMessage($"[color=#64b5f6]⛓ Voxel Jail (CD-6):[/color] Locking criminal slot {idx} into cell at ({_cdJailAnchor.X:F1}, {_cdJailAnchor.Y:F1}, {_cdJailAnchor.Z:F1}).");
                return true;
            }

            case "breach":
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetJailWalls, IntA: 0));
                _commandChat?.AddLogMessage("[color=#ef5350]⛓ Voxel Jail (CD-6):[/color] Jail walls breached! Jailed criminals escape to Free state.");
                return true;

            case "repair":
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetJailWalls, IntA: 1));
                _commandChat?.AddLogMessage("[color=#66bb6a]⛓ Voxel Jail (CD-6):[/color] Voxel jail perimeter walls restored.");
                return true;

            case "status":
            default:
            {
                var snap = _cd5To10SnapshotBuffer?.Current;
                int jailed = 0;
                if (snap != null)
                {
                    for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
                    {
                        if (snap.Criminals[i].Active != 0 && snap.Criminals[i].State == CriminalCaptureState.Jailed) jailed++;
                    }
                }
                _commandChat?.AddLogMessage(
                    $"[color=#64b5f6]⛓ Voxel Jail (CD-6):[/color] WallsIntact={snap?.JailWallsIntact ?? true} | Jailed={jailed} | TotalBounty={snap?.TotalJailBountyPaid ?? 0f:F0}g | Subcommands: `/jail lock [idx]`, `breach`, `repair`");
                return true;
            }
        }
    }

    private bool HandleWyvernCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "feed":
            {
                float meatKg = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float kg)
                    ? Math.Max(1.0f, kg)
                    : 140.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.FeedWyvern, FloatA: meatKg));
                _commandChat?.AddLogMessage($"[color=#ffa726]🐉 Allometric Wyvern (CD-7):[/color] Feeding {meatKg:F1} kg biomass (Kleiber M^0.75 scaling).");
                return true;
            }

            case "reset":
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.ResetWyvern));
                _commandChat?.AddLogMessage("[color=#ffa726]🐉 Allometric Wyvern (CD-7):[/color] Reset to 4.5 kg Hatchling.");
                return true;

            case "status":
            default:
            {
                var snap = _cd5To10SnapshotBuffer?.Current;
                var w = snap != null ? snap.Wyvern : _wyvernState;
                _commandChat?.AddLogMessage(
                    $"[color=#ffa726]🐉 Allometric Wyvern (CD-7):[/color] Stage={w.Stage} | Mass={w.BiomassKg:F1}kg | Wingspan={w.WingspanMeters:F2}m | Lift={w.LiftThrustNewtons:F0}N | Breath={w.BreathThermalEnergyKj:F0}kJ | SaddleCap={w.SaddleCapacityKg:F1}kg | Subcommands: `/wyvern feed [kg]`, `reset`");
                return true;
            }
        }
    }

    private bool HandleBathysphereCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "dive":
            {
                float ballast = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b)
                    ? Math.Clamp(b, 0.0f, 1.0f)
                    : 1.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetSubmarineBallast, FloatA: ballast));
                _commandChat?.AddLogMessage($"[color=#26c6da]⚓ Brass Bathysphere (CD-8):[/color] Flooding ballast cisterns to {ballast:P0}.");
                return true;
            }

            case "surface":
            case "purge":
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetSubmarineBallast, FloatA: 0.0f));
                _commandChat?.AddLogMessage("[color=#26c6da]⚓ Brass Bathysphere (CD-8):[/color] Purging ballast cisterns (0%) to surface.");
                return true;

            case "pressurize":
            {
                float kpa = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float p)
                    ? Math.Clamp(p, 101.325f, 5000.0f)
                    : 450.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.PressurizeSubmarine, FloatA: kpa, IntA: 1));
                _commandChat?.AddLogMessage($"[color=#26c6da]⚓ Brass Bathysphere (CD-8):[/color] Pressure-bell cabin internal pressure set to {kpa:F1} kPa.");
                return true;
            }

            case "reset":
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.ResetSubmarine));
                _commandChat?.AddLogMessage("[color=#26c6da]⚓ Brass Bathysphere (CD-8):[/color] Riveted bronze & iron pressure-bell repaired and surfaced.");
                return true;

            case "status":
            default:
            {
                var snap = _cd5To10SnapshotBuffer?.Current;
                var s = snap != null ? snap.Submarine : _submarineState;
                float extKpa = 101.325f + (1025.0f * 9.81f * s.DepthMeters) / 1000.0f;
                _commandChat?.AddLogMessage(
                    $"[color=#26c6da]⚓ Brass Bathysphere (CD-8):[/color] riveted bronze & iron pressure-bell with ballast cisterns | Depth={s.DepthMeters:F1}m | Ballast={s.BallastFill01:P0} | ExtP={extKpa:F1}kPa vs IntP={s.InternalPressureKpa:F1}kPa (Yield={s.HullYieldKpa:F0}kPa) | Crushed={s.IsHullCrushed} | Subcommands: `/bathysphere dive [0..1]`, `surface`, `pressurize [kpa]`, `reset` (alias `/divingbell`)");
                return true;
            }
        }
    }

    private bool HandleSkyshipCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "shutter":
            {
                float val = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float v)
                    ? Math.Clamp(v, 0.0f, 1.0f)
                    : 1.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetSkyshipShutter, FloatA: val));
                _commandChat?.AddLogMessage($"[color=#ce93d8]⛵ Sky-Stone Airship (CD-10):[/color] Magnetic sky-stone shutter set to {val:P0}.");
                return true;
            }

            case "lock":
            {
                float alt = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float a)
                    ? Math.Clamp(a, 10.0f, 400.0f)
                    : 180.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetSkyshipLockAlt, FloatA: alt));
                _commandChat?.AddLogMessage($"[color=#ce93d8]⛵ Sky-Stone Airship (CD-10):[/color] Altitude lock set to {alt:F1}m.");
                return true;
            }

            case "sail":
            {
                float trim = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float t)
                    ? Math.Clamp(t, 0.0f, 1.0f)
                    : 0.85f;
                float wind = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float w)
                    ? Math.Clamp(w, 0.0f, 40.0f)
                    : _skyshipWindSpeedMs;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(Cd5To10RequestKind.SetSkyshipSail, FloatA: trim, FloatB: wind));
                _commandChat?.AddLogMessage($"[color=#ce93d8]⛵ Sky-Stone Airship (CD-10):[/color] Sail trim={trim:P0}, Wind={wind:F1} m/s.");
                return true;
            }

            case "status":
            default:
            {
                var snap = _cd5To10SnapshotBuffer?.Current;
                var sh = snap != null ? snap.Airship : _skyshipState;
                _commandChat?.AddLogMessage(
                    $"[color=#ce93d8]⛵ Sky-Stone Airship (CD-10):[/color] Alt={sh.AltitudeMeters:F1}m | LockAlt={sh.TargetLockAltitudeM:F1}m | Shutter={sh.SkyStoneShutter01:P0} | Speed={sh.ForwardSpeedMs:F1}m/s | Subcommands: `/skyship shutter <0..1>`, `lock <altM>`, `sail <trim01> [windMs]`");
                return true;
            }
        }
    }

    private bool HandleOceanSolitonCommand(string[] parts)
    {
        if (parts.Length >= 2)
        {
            string sub = parts[1].ToLowerInvariant();
            if (sub == "spawn" || sub == "set")
            {
                float amp = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float a) ? Math.Clamp(a, 0.0f, 25.0f) : 14.0f;
                float spd = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) ? Math.Clamp(s, 0.0f, 30.0f) : 8.0f;
                float depth = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float d) ? Math.Clamp(d, 0.5f, 300.0f) : 120.0f;
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(
                    Cd5To10RequestKind.ConfigureSoliton,
                    FloatA: amp,
                    FloatB: spd,
                    FloatC: depth,
                    FloatD: _oceanAnchorOrigin.X));
                _commandChat?.AddLogMessage($"[color=#4dd0e1]🌊 Ocean Soliton:[/color] Configured KdV soliton Amp={amp:F1}m, PhaseSpeed={spd:F1}m/s, Depth={depth:F1}m.");
                return true;
            }

            if (float.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out float directAmp))
            {
                float clamped = Math.Clamp(directAmp, 0.0f, 25.0f);
                _pendingCd5To10Requests.Enqueue(new Cd5To10Request(
                    Cd5To10RequestKind.ConfigureSoliton,
                    FloatA: clamped,
                    FloatB: _solitonPhaseSpeedMs,
                    FloatC: clamped > 0.1f ? Math.Max(60.0f, _solitonWaterDepthM) : _solitonWaterDepthM,
                    FloatD: _oceanAnchorOrigin.X));
                _commandChat?.AddLogMessage($"[color=#4dd0e1]🌊 Ocean Soliton:[/color] KdV Soliton amplitude set to {clamped:F1}m.");
                return true;
            }
        }

        var snap = _cd5To10SnapshotBuffer?.Current;
        var sample = snap != null ? snap.SolitonCenterSample : _latestSolitonSample;
        _commandChat?.AddLogMessage(
            $"[color=#4dd0e1]🌊 Ocean Soliton (SampleShoalingAndSolitonWave):[/color] Height={sample.HeightOffsetMeters:F2}m | EffAmp={sample.EffectiveAmplitudeMeters:F2}m | Foam={sample.JacobianFoam:P0} | WaveVel=({sample.OrbitalVelX:F2}, {sample.OrbitalVelY:F2}, {sample.OrbitalVelZ:F2}) m/s | Usage: `/ocean_soliton spawn [ampM] [speedMs] [depthM]`");
        return true;
    }

    private int FindNearestCriminalIndex(SVector3 pos, CriminalCaptureState desiredState)
    {
        var snap = _cd5To10SnapshotBuffer?.Current;
        if (snap == null) return 0;
        int best = 0;
        float bestDistSq = float.PositiveInfinity;
        for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
        {
            ref readonly var c = ref snap.Criminals[i];
            if (c.Active == 0 || c.State != desiredState) continue;
            float dSq = SVector3.DistanceSquared(pos, c.Position);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = i;
            }
        }
        return best;
    }

    private int FindCriminalIndexForJail(SVector3 pos)
    {
        int carried = FindNearestCriminalIndex(pos, CriminalCaptureState.Carried);
        var snap = _cd5To10SnapshotBuffer?.Current;
        if (snap != null && snap.Criminals[carried].Active != 0 && snap.Criminals[carried].State == CriminalCaptureState.Carried)
        {
            return carried;
        }
        return FindNearestCriminalIndex(pos, CriminalCaptureState.Hogtied);
    }

    private void DrainCd5To10Requests()
    {
        while (_pendingCd5To10Requests.TryDequeue(out Cd5To10Request req))
        {
            switch (req.Kind)
            {
                case Cd5To10RequestKind.RegisterPickpocket:
                    _pickpocketJailEngine.RegisterPickpocketTheft(req.EntityId, req.VecA, req.FloatA);
                    break;

                case Cd5To10RequestKind.HogtieCriminal:
                {
                    if ((uint)req.IntA < PickpocketAndJailEngine.MaxCriminals)
                    {
                        float dist = SVector3.Distance(req.VecA, _pickpocketJailEngine.Criminals[req.IntA].Position);
                        _pickpocketJailEngine.TryHogtie(req.IntA, dist);
                    }
                    break;
                }

                case Cd5To10RequestKind.CarryCriminal:
                    if (_pickpocketJailEngine.TryLiftToShoulder(req.IntA, out float burdenKg))
                    {
                        _cdHeroCarryBurdenKg += burdenKg;
                    }
                    break;

                case Cd5To10RequestKind.LockInJail:
                    if (_pickpocketJailEngine.TryLockInVoxelJail(req.IntA, _cdJailAnchor, 3.0f, out float bountyPaid))
                    {
                        _cdTotalJailBountyPaid += bountyPaid;
                        _cdHeroCarryBurdenKg = MathF.Max(0.0f, _cdHeroCarryBurdenKg - 72.0f);
                    }
                    break;

                case Cd5To10RequestKind.SetJailWalls:
                    _cdJailWallsIntact = req.IntA != 0;
                    break;

                case Cd5To10RequestKind.FeedWyvern:
                {
                    float consumed = _ecosystemSim?.FoodWeb != null
                        ? _wyvernSomatic.ConsumePreyBiomass(req.FloatA, MathF.Max(4.5f, _wyvernState.BiomassKg), _ecosystemSim.FoodWeb, null, null, TrophicLevel.PrimaryConsumer, _oceanLastSimTick)
                        : _wyvernSomatic.ConsumePreyBiomass(req.FloatA, MathF.Max(4.5f, _wyvernState.BiomassKg), null, null, null, TrophicLevel.PrimaryConsumer, _oceanLastSimTick);
                    if (consumed > 0.0f) _wyvernState.FeedBiomass(consumed);
                    break;
                }

                case Cd5To10RequestKind.ResetWyvern:
                    _wyvernState = AllometricWyvernState.CreateHatchling();
                    _wyvernSomatic = CreatureSomaticState.FromMultiSpeciesGenome(
                        in _wyvernGenome,
                        isNocturnal: false,
                        isCarnivore: true,
                        initialHunger01: _wyvernState.Vitality.Hunger01,
                        initialDaylight01: 1.0f);
                    _wyvernState.Vitality.BodyScale = _wyvernSomatic.SizeScale;
                    _wyvernState.Vitality.MetabolicRate = _wyvernSomatic.MetabolismScale;
                    break;

                case Cd5To10RequestKind.SetSubmarineBallast:
                    _submarineTargetBallast01 = Math.Clamp(req.FloatA, 0.0f, 1.0f);
                    break;

                case Cd5To10RequestKind.PressurizeSubmarine:
                    _submarineState.InternalPressureKpa = req.FloatA;
                    if (req.IntA != 0) _submarineState.IsHullCrushed = false;
                    break;

                case Cd5To10RequestKind.ResetSubmarine:
                    _submarineState = new BrassBathysphereState
                    {
                        DepthMeters = 4.0f,
                        BallastFill01 = 0.25f,
                        HullYieldKpa = 1200.0f,
                        InternalPressureKpa = 101.325f,
                        IsHullCrushed = false
                    };
                    _submarineTargetBallast01 = 0.25f;
                    break;

                case Cd5To10RequestKind.SetSkyshipShutter:
                    _skyshipTargetShutter01 = Math.Clamp(req.FloatA, 0.0f, 1.0f);
                    break;

                case Cd5To10RequestKind.SetSkyshipLockAlt:
                    _skyshipState.TargetLockAltitudeM = Math.Clamp(req.FloatA, 10.0f, 400.0f);
                    break;

                case Cd5To10RequestKind.SetSkyshipSail:
                    _skyshipSailTrim01 = Math.Clamp(req.FloatA, 0.0f, 1.0f);
                    _skyshipWindSpeedMs = Math.Clamp(req.FloatB, 0.0f, 40.0f);
                    break;

                case Cd5To10RequestKind.ConfigureSoliton:
                    _solitonAmplitudeM = req.FloatA;
                    _solitonPhaseSpeedMs = req.FloatB;
                    _solitonWaterDepthM = req.FloatC;
                    _solitonCenterX = req.FloatD;
                    break;
            }
        }
    }

    private void PublishCd5To10Snapshot(ulong microTick)
    {
        _cd5To10SnapshotBufIdx ^= 1;
        Cd5To10SnapshotFrame frame = _cd5To10SnapshotBuffers[_cd5To10SnapshotBufIdx];

        var criminals = _pickpocketJailEngine.Criminals;
        int activeCount = 0;
        for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
        {
            frame.Criminals[i] = criminals[i];
            if (criminals[i].Active != 0) activeCount++;
        }

        frame.ActiveCriminalCount = activeCount;
        frame.JailWallsIntact = _cdJailWallsIntact;
        frame.HeroCarryBurdenKg = _cdHeroCarryBurdenKg;
        frame.TotalJailBountyPaid = _cdTotalJailBountyPaid;
        frame.JailAnchor = _cdJailAnchor;

        frame.Wyvern = _wyvernState;
        frame.WyvernSomatic = _wyvernSomatic;
        frame.WyvernGenome = _wyvernGenome;
        frame.Daylight01 = CavernAtmosphereBlender.EvaluateDayNight(microTick).Daylight01;
        frame.WyvernAnchor = _cdWyvernAnchor;

        frame.Submarine = _submarineState;
        frame.SubmarineAnchor = _cdSubmarineAnchor;
        frame.SubmarineVelocityY = _submarineVelocityY;

        const float orbitRadius = 42.0f;
        float cosP = MathF.Cos(_skyshipOrbitPhaseRad);
        float sinP = MathF.Sin(_skyshipOrbitPhaseRad);
        frame.Airship = _skyshipState;
        frame.AirshipPos = new SVector3(
            _cdAirshipAnchor.X + cosP * orbitRadius,
            _cdAirshipAnchor.Y + _skyshipState.AltitudeMeters,
            _cdAirshipAnchor.Z + sinP * orbitRadius);
        frame.AirshipVelocity = new SVector3(
            -sinP * _skyshipState.ForwardSpeedMs,
            _airshipVelocityY,
            cosP * _skyshipState.ForwardSpeedMs);
        frame.AirshipYawRad = MathF.Atan2(-sinP, cosP);

        SVector3 oceanOrigin = _oceanAnchorOrigin.LengthSquared() > 1e-4f
            ? _oceanAnchorOrigin
            : new SVector3(_shelterCenterPos.X + 48.0f, _config.WaterSeaLevelY, _shelterCenterPos.Z + 48.0f);
        frame.SolitonCenterSample = _latestSolitonSample;
        frame.SolitonAmplitudeM = _solitonAmplitudeM;
        frame.SolitonCenterX = _solitonCenterX;
        frame.SolitonPhaseSpeedMs = _solitonPhaseSpeedMs;
        frame.SolitonWaterDepthM = _solitonWaterDepthM;
        frame.SolitonOpenFetchM = _solitonOpenFetchM;
        frame.SolitonWindSpeedMs = MathF.Max(2.0f, _spectralOceanField.CurrentParameters.WindSpeedMs);
        frame.OceanAnchor = oceanOrigin;

        frame.SimTimeSeconds = microTick * (double)SimulationConstants.FixedMicroDeltaTime;
        frame.MicroTickIndex = microTick;
        frame.Initialized = true;

        _cd5To10SnapshotBuffer?.Publish(frame);
    }

    private void StampCdJailCellFloorInVoxelWorld()
    {
        if (_voxelWorld == null) return;
        int jx = (int)MathF.Floor(_cdJailAnchor.X);
        int jy = (int)MathF.Floor(_cdJailAnchor.Y);
        int jz = (int)MathF.Floor(_cdJailAnchor.Z);
        bool mutated = false;

        for (int dz = -2; dz <= 2; dz++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                if (_voxelWorld.SetVoxel(jx + dx, jy - 1, jz + dz, CoreVoxel.CreateArchitectural(MaterialId.RockGranite)))
                {
                    mutated = true;
                }
                for (int dy = 0; dy <= 3; dy++)
                {
                    if (_voxelWorld.SetVoxel(jx + dx, jy + dy, jz + dz, CoreVoxel.Air))
                    {
                        mutated = true;
                    }
                }
            }
        }

        if (mutated)
        {
            RequestRemesh(RemeshWriter.Construction);
        }
    }

    private void EnsureCd5To10VisualNodes()
    {
        if (_cd5To10Root != null && IsInstanceValid(_cd5To10Root)) return;

        _cd5To10Root = new Node3D { Name = "Cd5To10AndOceanRoot" };
        AddChild(_cd5To10Root);

        // 1. Voxel Jail Cell (procedural CW voxel stone posts + iron bars, zero BoxMesh/CylinderMesh)
        var jailMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.85f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdJailCellMesh = new MeshInstance3D
        {
            Name = "Cd6VoxelJailCell",
            Mesh = BuildProceduralJailCellCwMesh(),
            MaterialOverride = jailMat
        };
        _cd5To10Root.AddChild(_cdJailCellMesh);

        // Criminal voxel markers (up to 16)
        ArrayMesh criminalBoxMesh = BuildProceduralVoxelBoxCwMesh(0.32f, 0.82f, 0.26f);
        for (int i = 0; i < PickpocketAndJailEngine.MaxCriminals; i++)
        {
            var cMat = new StandardMaterial3D
            {
                AlbedoColor = new GColor(0.95f, 0.32f, 0.18f),
                Roughness = 0.65f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            var cMesh = new MeshInstance3D
            {
                Name = $"Cd5CriminalMarker_{i}",
                Mesh = criminalBoxMesh,
                MaterialOverride = cMat,
                Visible = false
            };
            _cdCriminalMats[i] = cMat;
            _cdCriminalMeshes[i] = cMesh;
            _cd5To10Root.AddChild(cMesh);
        }

        // 2. Allometric Wyvern (procedural CW body + articulating wings)
        _cdWyvernNode = new Node3D { Name = "Cd7AllometricWyvern" };
        _cdWyvernBodyMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.82f, 0.32f, 0.18f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.45f, 0.12f),
            EmissionEnergyMultiplier = 0.4f,
            Roughness = 0.55f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdWyvernBodyMesh = new MeshInstance3D
        {
            Name = "WyvernBody",
            Mesh = BuildProceduralVoxelBoxCwMesh(0.55f, 0.45f, 0.85f),
            MaterialOverride = _cdWyvernBodyMat
        };
        _cdWyvernLeftWingMesh = new MeshInstance3D
        {
            Name = "WyvernLeftWing",
            Mesh = BuildProceduralWingCwMesh(-1.0f),
            MaterialOverride = _cdWyvernBodyMat
        };
        _cdWyvernRightWingMesh = new MeshInstance3D
        {
            Name = "WyvernRightWing",
            Mesh = BuildProceduralWingCwMesh(1.0f),
            MaterialOverride = _cdWyvernBodyMat
        };
        _cdWyvernNode.AddChild(_cdWyvernBodyMesh);
        _cdWyvernNode.AddChild(_cdWyvernLeftWingMesh);
        _cdWyvernNode.AddChild(_cdWyvernRightWingMesh);
        _cd5To10Root.AddChild(_cdWyvernNode);

        // 3. Brass Bathysphere (riveted bronze & iron pressure-bell with ballast cisterns)
        _cdSubmarineMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            AlbedoColor = new GColor(0.68f, 0.56f, 0.28f),
            Metallic = 0.45f,
            Roughness = 0.48f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdSubmarineMesh = new MeshInstance3D
        {
            Name = "Cd8BrassBathysphere",
            Mesh = BuildProceduralSubmarineCwMesh(),
            MaterialOverride = _cdSubmarineMat
        };
        _cd5To10Root.AddChild(_cdSubmarineMesh);

        // 4. Sky-Stone Airship (procedural CW hull + animated magnetic shutter louvers)
        _cdAirshipNode = new Node3D { Name = "Cd10SkyStoneAirship" };
        var airshipMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.62f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdAirshipHullMesh = new MeshInstance3D
        {
            Name = "AirshipHull",
            Mesh = BuildProceduralSkyshipCwMesh(),
            MaterialOverride = airshipMat
        };
        var shutterMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.45f, 0.82f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.32f, 0.76f, 1.0f),
            EmissionEnergyMultiplier = 1.4f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdAirshipShutterMesh = new MeshInstance3D
        {
            Name = "AirshipSkyStoneShutter",
            Position = new GVector3(0.0f, -0.4f, 0.0f),
            Mesh = BuildProceduralVoxelBoxCwMesh(0.9f, 0.14f, 1.6f),
            MaterialOverride = shutterMat
        };
        _cdAirshipNode.AddChild(_cdAirshipHullMesh);
        _cdAirshipNode.AddChild(_cdAirshipShutterMesh);
        _cd5To10Root.AddChild(_cdAirshipNode);

        // 5. Ocean Soliton surface ribbon (procedural CW ArrayMesh updated with 0B GC)
        _cdSolitonMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.25f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _cdSolitonArrayMesh = new ArrayMesh();
        _cdSolitonWaveMesh = new MeshInstance3D
        {
            Name = "CdOceanSolitonPatch",
            Mesh = _cdSolitonArrayMesh,
            MaterialOverride = _cdSolitonMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _cd5To10Root.AddChild(_cdSolitonWaveMesh);
    }

    private void UpdateSolitonWaveVisualMesh(Cd5To10SnapshotFrame snap)
    {
        if (_cdSolitonArrayMesh == null || _cdSolitonWaveMesh == null) return;
        if (_lastSolitonVisualTick != ulong.MaxValue && (snap.MicroTickIndex - _lastSolitonVisualTick) < 3UL) return;
        _lastSolitonVisualTick = snap.MicroTickIndex;

        float step = SolitonPatchSpanMeters / (SolitonGridRes - 1);
        float halfSpan = SolitonPatchSpanMeters * 0.5f;
        float baseY = _config.WaterSeaLevelY + 0.06f;

        for (int gz = 0; gz < SolitonGridRes; gz++)
        {
            float localZ = (gz * step) - halfSpan;
            float worldZ = snap.OceanAnchor.Z + localZ;
            for (int gx = 0; gx < SolitonGridRes; gx++)
            {
                float localX = (gx * step) - halfSpan;
                float worldX = snap.OceanAnchor.X + localX;
                OceanSurfaceSample s = SpectralOceanField.SampleShoalingAndSolitonWave(
                    worldX,
                    worldZ,
                    snap.SimTimeSeconds,
                    snap.SolitonWindSpeedMs,
                    snap.SolitonWaterDepthM,
                    snap.SolitonOpenFetchM,
                    snap.SolitonCenterX,
                    snap.SolitonPhaseSpeedMs,
                    snap.SolitonAmplitudeM);

                int idx = (gz * SolitonGridRes) + gx;
                _cdSolitonVerts[idx] = new GVector3(worldX + s.DisplacementX, baseY + s.HeightOffsetMeters, worldZ + s.DisplacementZ);
                _cdSolitonNormals[idx] = new GVector3(s.NormalX, s.NormalY, s.NormalZ);
                float foam = s.JacobianFoam;
                _cdSolitonColors[idx] = new GColor(
                    Math.Clamp(0.08f + foam * 0.85f, 0.0f, 1.0f),
                    Math.Clamp(0.38f + foam * 0.58f, 0.0f, 1.0f),
                    Math.Clamp(0.68f + foam * 0.30f, 0.0f, 1.0f),
                    0.72f);
            }
        }

        _cdSolitonArrayMesh.ClearSurfaces();
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Vertex] = _cdSolitonVerts;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Normal] = _cdSolitonNormals;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Color] = _cdSolitonColors;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Index] = _cdSolitonIndices;
        _cdSolitonArrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _cdSolitonMeshArrays);
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Vertex] = default;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Normal] = default;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Color] = default;
        _cdSolitonMeshArrays[(int)Mesh.ArrayType.Index] = default;
    }

    private static int[] BuildSolitonGridIndices(int res)
    {
        int quads = (res - 1) * (res - 1);
        int[] indices = new int[quads * 6];
        int k = 0;
        for (int z = 0; z < res - 1; z++)
        {
            for (int x = 0; x < res - 1; x++)
            {
                int i00 = (z * res) + x;
                int i10 = i00 + 1;
                int i01 = i00 + res;
                int i11 = i01 + 1;

                // Godot CW front-face oriented upward (+Y)
                indices[k++] = i00;
                indices[k++] = i10;
                indices[k++] = i11;

                indices[k++] = i00;
                indices[k++] = i11;
                indices[k++] = i01;
            }
        }
        return indices;
    }

    private static ArrayMesh BuildProceduralVoxelBoxCwMesh(float halfX, float halfY, float halfZ)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitCdBox(st, GVector3.Zero, new GVector3(halfX, halfY, halfZ), Colors.White);
        return st.Commit();
    }

    private static ArrayMesh BuildProceduralWingCwMesh(float sideSign)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Wing box extends from root (0) outward along sideSign * X
        var center = new GVector3(sideSign * 0.5f, 0.0f, 0.0f);
        var half = new GVector3(0.5f, 0.5f, 0.5f);
        EmitCdBox(st, center, half, Colors.White);
        return st.Commit();
    }

    private static ArrayMesh BuildProceduralJailCellCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var stoneCol = new GColor(0.45f, 0.48f, 0.52f);
        var ironCol = new GColor(0.24f, 0.27f, 0.30f);

        // 4 corner voxel stone pillars around a 3x3m cell
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                EmitCdBox(st, new GVector3(sx * 1.5f, 1.25f, sz * 1.5f), new GVector3(0.22f, 1.25f, 0.22f), stoneCol);
            }
        }

        // Top lintels & vertical bars
        EmitCdBox(st, new GVector3(0.0f, 2.4f, -1.5f), new GVector3(1.5f, 0.14f, 0.14f), stoneCol);
        EmitCdBox(st, new GVector3(0.0f, 2.4f, 1.5f), new GVector3(1.5f, 0.14f, 0.14f), stoneCol);
        EmitCdBox(st, new GVector3(-1.5f, 2.4f, 0.0f), new GVector3(0.14f, 0.14f, 1.5f), stoneCol);
        EmitCdBox(st, new GVector3(1.5f, 2.4f, 0.0f), new GVector3(0.14f, 0.14f, 1.5f), stoneCol);

        for (int b = -1; b <= 1; b++)
        {
            float off = b * 0.65f;
            EmitCdBox(st, new GVector3(off, 1.2f, -1.5f), new GVector3(0.06f, 1.1f, 0.06f), ironCol);
            EmitCdBox(st, new GVector3(-1.5f, 1.2f, off), new GVector3(0.06f, 1.1f, 0.06f), ironCol);
            EmitCdBox(st, new GVector3(1.5f, 1.2f, off), new GVector3(0.06f, 1.1f, 0.06f), ironCol);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralSubmarineCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitCdBox(st, GVector3.Zero, new GVector3(1.1f, 0.85f, 2.4f), new GColor(0.85f, 0.72f, 0.34f));
        EmitCdBox(st, new GVector3(0.0f, 1.05f, 0.15f), new GVector3(0.45f, 0.45f, 0.75f), new GColor(0.52f, 0.45f, 0.24f));
        EmitCdBox(st, new GVector3(0.0f, 0.1f, -2.55f), new GVector3(0.75f, 0.12f, 0.35f), new GColor(0.32f, 0.36f, 0.42f));
        return st.Commit();
    }

    private static ArrayMesh BuildProceduralSkyshipCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        EmitCdBox(st, new GVector3(0.0f, 0.8f, 0.0f), new GVector3(1.6f, 1.1f, 4.2f), new GColor(0.76f, 0.68f, 0.56f));
        EmitCdBox(st, new GVector3(0.0f, -0.75f, 0.0f), new GVector3(0.85f, 0.55f, 2.4f), new GColor(0.44f, 0.30f, 0.18f));
        EmitCdBox(st, new GVector3(0.0f, 2.5f, 0.2f), new GVector3(0.12f, 1.4f, 0.12f), new GColor(0.38f, 0.26f, 0.16f));
        EmitCdBox(st, new GVector3(0.0f, 2.7f, 0.35f), new GVector3(1.9f, 0.9f, 0.06f), new GColor(0.92f, 0.88f, 0.78f));
        return st.Commit();
    }

    private static void EmitCdBox(SurfaceTool st, GVector3 center, GVector3 half, GColor color)
    {
        GVector3 p000 = center + new GVector3(-half.X, -half.Y, -half.Z);
        GVector3 p100 = center + new GVector3(half.X, -half.Y, -half.Z);
        GVector3 p110 = center + new GVector3(half.X, half.Y, -half.Z);
        GVector3 p010 = center + new GVector3(-half.X, half.Y, -half.Z);
        GVector3 p001 = center + new GVector3(-half.X, -half.Y, half.Z);
        GVector3 p101 = center + new GVector3(half.X, -half.Y, half.Z);
        GVector3 p111 = center + new GVector3(half.X, half.Y, half.Z);
        GVector3 p011 = center + new GVector3(-half.X, half.Y, half.Z);

        // +Z front
        EmitCdQuad(st, p001, p101, p111, p011, center, color);
        // -Z back
        EmitCdQuad(st, p100, p000, p010, p110, center, color);
        // +X right
        EmitCdQuad(st, p101, p100, p110, p111, center, color);
        // -X left
        EmitCdQuad(st, p000, p001, p011, p010, center, color);
        // +Y top
        EmitCdQuad(st, p011, p111, p110, p010, center, color);
        // -Y bottom
        EmitCdQuad(st, p000, p100, p101, p001, center, color);
    }

    private static void EmitCdQuad(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 interiorRef, GColor color)
    {
        EmitCdCwTri(st, a, b, c, interiorRef, color);
        EmitCdCwTri(st, a, c, d, interiorRef, color);
    }

    private static void EmitCdCwTri(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GVector3 interiorRef, GColor color)
    {
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        GVector3 outwardHint = (a + b + c) / 3.0f - interiorRef;
        if (cross.Dot(outwardHint) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        GVector3 n = (-cross).Normalized();
        st.SetNormal(n); st.SetColor(color); st.AddVertex(a);
        st.SetNormal(n); st.SetColor(color); st.AddVertex(b);
        st.SetNormal(n); st.SetColor(color); st.AddVertex(c);
    }
}
