using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Firing and draft discipline governing a dwarven Aether Kiln Retort's twin runic bellows,
/// slag tapping spout, and anneal quench cycle.
/// </summary>
public enum AetherKilnDraftDiscipline : byte
{
    BankedEmbers = 0,
    TwinBellowsSteady = 1,
    ForcedGaleDraft = 2,
    SlagTapPurge = 3,
    AnnealQuenchCycle = 4
}

/// <summary>
/// Live thermodynamic, fluid-glass, and refractory state of an <see cref="AetherKilnRetortNode"/>.
/// </summary>
public enum AetherKilnRetortState : byte
{
    Dormant = 0,
    KindlingDome = 1,
    BellowsStoking = 2,
    QuartzCrucibleMolten = 3,
    SlagTapping = 4,
    AnnealShockWave = 5,
    WaterChoked = 6,
    DomeOverheat = 7
}

/// <summary>
/// Vitreous quartz or runic silica batch charged inside the retort crucible.
/// </summary>
public enum AetherKilnQuartzCharge : byte
{
    Empty = 0,
    RawSilicaSand = 1,
    AetherQuartz = 2,
    ObsidianFrit = 3,
    StarlightCrystal = 4,
    RunicGlaze = 5
}

/// <summary>
/// Discrete physical interaction event emitted by <see cref="AetherKilnRetortEngine"/>.
/// </summary>
public enum AetherKilnRetortEventKind : byte
{
    None = 0,
    BellowsStroke = 1,
    CrucibleLiquefied = 2,
    SlagTapOpened = 3,
    SlagTapSolidified = 4,
    ThermalShockAnneal = 5,
    ChimneyConvectionSurge = 6,
    RefractoryDomeCrack = 7,
    HeroBellowsPump = 8
}

/// <summary>
/// Unmanaged 4-byte-packed state for a refractory clay-brick kiln dome, twin runic bellows draft flues,
/// molten quartz-glass retort crucible, chimney updraft convection stack, vitrified glaze slag spout,
/// and thermal shock anneal wave emitter. Zero-GC contiguous iteration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnRetortNode
{
    public uint KilnId;
    public Vector3 Position;
    public float FacingYawRad;

    // Refractory clay-brick kiln dome
    public float BaseBurnerHeatWatts;
    public float CombustionHeatWatts;
    public float DomeTempK;
    public float AmbientTempK;
    public float RefractoryLiningIntegrity01;
    public float DomeThermalStress01;
    public float DomeGlow01;

    // Twin runic bellows draft flues (180-deg out-of-phase alternating strokes)
    public float BellowsCycleHz;
    public float LeftBellowsPhaseRad;
    public float RightBellowsPhaseRad;
    public float LeftBellowsCompression01;
    public float RightBellowsCompression01;
    public float DraftAirflowKgPerSec;
    public float FluePressureKPa;
    public float EmberglowIntensity01;
    public float HeroPumpBoost01;

    // Molten quartz-glass retort crucible
    public float CrucibleChargeMassKg;
    public float CrucibleTempK;
    public float QuartzMeltPointK;
    public float CrucibleMeltFraction01;
    public float CrucibleViscosityPaS;
    public float CrucibleGlow01;
    public float RetortVaporPressureKPa;
    public float RetortDistillateYieldKg;
    public float TotalGlassBatchKg;
    public uint CompletedBatchesCount;

    // Chimney updraft convection
    public float ChimneyHeightMeters;
    public float ChimneyDraftVelocityMps;
    public float ChimneyMassFlowKgPerSec;
    public float UpdraftConvectionWatts;
    public float FlueEmberLoad01;

    // Vitrified glaze slag tapping
    public float SlagPoolMassKg;
    public float SlagTapValveOpen01;
    public float SlagFlowKgPerSec;
    public float VitrifiedGlazeMassKg;
    public float TotalSlagTappedKg;
    public float SlagTapTimerSec;

    // Thermal shock anneal wave state
    public float AnnealWaveIntensity01;
    public float AnnealTempGradientK;
    public float AnnealStressRelief01;
    public float AnnealCooldownSec;
    public uint AnnealWaveCount;

    // Coupling & discrete flags
    public int CoupledVoxelsCount;
    public AetherKilnQuartzCharge QuartzCharge;
    public AetherKilnDraftDiscipline DraftDiscipline;
    public AetherKilnRetortState OperationalState;
    public byte IsActive;
    public byte IsAnchoredInBrickOrStone;
    public byte HasMagmaHearthBelow;
    public byte IsFloodedChoked;
    public byte IsSlagTapping;
    public byte WasCrucibleMolten;
    public byte AnnealPulse;
    public byte HeroPumpPulse;

    /// <summary>Refractory dome interior temperature in degrees Celsius.</summary>
    public readonly float DomeTempC => SimulationConstants.KelvinToCelsius(DomeTempK);

    /// <summary>Quartz-glass retort crucible temperature in degrees Celsius.</summary>
    public readonly float CrucibleTempC => SimulationConstants.KelvinToCelsius(CrucibleTempK);

    /// <summary>True when chimney buoyancy updraft is actively pulling flue heat.</summary>
    public readonly bool IsConvecting =>
        IsActive != 0 && ChimneyDraftVelocityMps >= 0.45f && IsFloodedChoked == 0;

    /// <summary>True when crucible quartz-glass has reached molten fluidity.</summary>
    public readonly bool IsCrucibleMolten =>
        IsActive != 0 && CrucibleMeltFraction01 >= 0.50f;
}

/// <summary>
/// Unmanaged rising chimney updraft convection and emberglow plume node.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnConvectionPlumeNode
{
    public uint SourceKilnId;
    public Vector3 Origin;
    public Vector3 Apex;
    public float RadiusMeters;
    public float UpdraftVelocityMps;
    public float EmberDensity01;
    public float HeatIntensity01;
    public float PlumeTempK;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsAnnealSteamBurst;
    public byte IsActive;
}

/// <summary>
/// Unmanaged molten vitrified glaze slag tap stream / vitrified droplet node.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnSlagStreamNode
{
    public uint SourceKilnId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float MassKg;
    public float TempK;
    public float Vitrification01;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsSolidifiedBead;
    public byte IsActive;
}

/// <summary>
/// Unmanaged expanding thermal shock anneal wave ring emitted from a kiln retort.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnAnnealWaveNode
{
    public uint SourceKilnId;
    public Vector3 Origin;
    public float RadiusMeters;
    public float ExpansionSpeedMps;
    public float Amplitude01;
    public float PeakTempGradientK;
    public float AgeSec;
    public float MaxLifeSec;
    public byte IsActive;
}

/// <summary>
/// Fixed unmanaged event record stored in <see cref="AetherKilnRetortEngine"/>'s ring buffer.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnRetortEvent
{
    public ulong MicroTickIndex;
    public uint KilnId;
    public Vector3 WorldPosition;
    public float Magnitude;
    public float TempK;
    public AetherKilnRetortEventKind Kind;
    public byte Reserved0;
    public ushort Reserved1;
}

/// <summary>
/// Unmanaged per-tick telemetry summary emitted by <see cref="AetherKilnRetortEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherKilnRetortSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveKilnCount;
    public int MoltenCrucibleCount;
    public int SlagTappingCount;
    public int AnnealWaveActiveCount;
    public int ActivePlumeCount;
    public int ActiveSlagStreamCount;
    public int EventCount;
    public uint TotalBatchesCompleted;
    public uint TotalAnnealWaves;
    public float MeanDomeTempK;
    public float PeakCrucibleTempK;
    public float MeanChimneyDraftMps;
    public float TotalSlagTappedKg;
    public float TotalDistillateYieldKg;
    public float TotalUpdraftConvectionWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated snapshot container exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class AetherKilnRetortSnapshot
{
    public bool Initialized;
    public AetherKilnRetortSnapshotFrame Frame;
    public readonly AetherKilnRetortNode[] Kilns =
        new AetherKilnRetortNode[AetherKilnRetortEngine.MaxKilns];
    public readonly AetherKilnConvectionPlumeNode[] Plumes =
        new AetherKilnConvectionPlumeNode[AetherKilnRetortEngine.MaxConvectionPlumes];
    public readonly AetherKilnSlagStreamNode[] SlagStreams =
        new AetherKilnSlagStreamNode[AetherKilnRetortEngine.MaxSlagStreams];
    public readonly AetherKilnAnnealWaveNode[] AnnealWaves =
        new AetherKilnAnnealWaveNode[AetherKilnRetortEngine.MaxAnnealWaves];
    public readonly AetherKilnRetortEvent[] Events =
        new AetherKilnRetortEvent[AetherKilnRetortEngine.MaxEvents];
    public int KilnCount;
    public int PlumeCount;
    public int SlagStreamCount;
    public int AnnealWaveCount;
    public int EventCount;

    public void CopyFrom(
        in AetherKilnRetortSnapshotFrame frame,
        ReadOnlySpan<AetherKilnRetortNode> sourceKilns,
        ReadOnlySpan<AetherKilnConvectionPlumeNode> sourcePlumes,
        ReadOnlySpan<AetherKilnSlagStreamNode> sourceSlags,
        ReadOnlySpan<AetherKilnAnnealWaveNode> sourceWaves,
        ReadOnlySpan<AetherKilnRetortEvent> sourceEvents)
    {
        Initialized = true;
        Frame = frame;

        int kCount = Math.Min(sourceKilns.Length, Kilns.Length);
        sourceKilns.Slice(0, kCount).CopyTo(Kilns);
        KilnCount = kCount;

        int pCount = Math.Min(sourcePlumes.Length, Plumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(Plumes);
        PlumeCount = pCount;

        int sCount = Math.Min(sourceSlags.Length, SlagStreams.Length);
        sourceSlags.Slice(0, sCount).CopyTo(SlagStreams);
        SlagStreamCount = sCount;

        int wCount = Math.Min(sourceWaves.Length, AnnealWaves.Length);
        sourceWaves.Slice(0, wCount).CopyTo(AnnealWaves);
        AnnealWaveCount = wCount;

        int eCount = Math.Min(sourceEvents.Length, Events.Length);
        sourceEvents.Slice(0, eCount).CopyTo(Events);
        EventCount = eCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Aether Kiln Retort engine.
/// Simulates refractory clay-brick kiln domes, twin alternating runic bellows draft flues,
/// molten quartz-glass retort crucibles, buoyancy-driven chimney updraft convection,
/// vitrified glaze slag tapping, and expanding thermal shock anneal waves coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfThermodynamicsEngine"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class AetherKilnRetortEngine
{
    public const int MaxKilns = 16;
    public const int MaxConvectionPlumes = 32;
    public const int MaxSlagStreams = 48;
    public const int MaxAnnealWaves = 24;
    public const int MaxEvents = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float AtmosphericPressureKPa = 101.325f;
    public const float MaxDomeTempK = 2120.0f;
    public const float SafeRefractoryTempK = 1880.0f;
    public const float MaxCrucibleTempK = 2050.0f;
    public const float VisibleGlowStartTempK = 780.0f;
    public const float WhiteHeatTempK = 1620.0f;

    public const float DefaultBaseBurnerHeatWatts = 38000.0f;
    public const float MaxBaseBurnerHeatWatts = 120000.0f;
    public const float DefaultBellowsCycleHz = 0.85f;
    public const float DefaultChimneyHeightMeters = 4.25f;
    public const float DefaultCrucibleChargeKg = 28.0f;
    public const float SlagTapAutoThresholdKg = 2.60f;

    public const float KilnFootprintRadiusMeters = 1.18f;
    public const float KilnDomeHeightMeters = 2.75f;

    private const float GravityMps2 = 9.81f;
    private const float StefanBoltzmannCoeff = 5.670374e-8f;
    private const byte FluxSourcePillarId = 26;

    private readonly AetherKilnRetortNode[] _kilns = new AetherKilnRetortNode[MaxKilns];
    private readonly AetherKilnConvectionPlumeNode[] _plumes = new AetherKilnConvectionPlumeNode[MaxConvectionPlumes];
    private readonly AetherKilnSlagStreamNode[] _slagStreams = new AetherKilnSlagStreamNode[MaxSlagStreams];
    private readonly AetherKilnAnnealWaveNode[] _annealWaves = new AetherKilnAnnealWaveNode[MaxAnnealWaves];
    private readonly AetherKilnRetortEvent[] _events = new AetherKilnRetortEvent[MaxEvents];

    private int _kilnCount;
    private int _plumeCursor;
    private int _slagCursor;
    private int _waveCursor;
    private int _eventWriteCursor;
    private int _eventCount;
    private uint _nextKilnId = 1u;
    private AetherKilnRetortSnapshotFrame _latestFrame;

    private readonly AetherKilnRetortSnapshot _backBufferA = new();
    private readonly AetherKilnRetortSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<AetherKilnRetortSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public AetherKilnRetortEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<AetherKilnRetortSnapshot>(_backBufferA);
    }

    public int KilnCount => _kilnCount;
    public int EventCount => _eventCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly AetherKilnRetortSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<AetherKilnRetortNode> Kilns => _kilns.AsSpan(0, _kilnCount);
    public ReadOnlySpan<AetherKilnConvectionPlumeNode> Plumes => _plumes;
    public ReadOnlySpan<AetherKilnSlagStreamNode> SlagStreams => _slagStreams;
    public ReadOnlySpan<AetherKilnAnnealWaveNode> AnnealWaves => _annealWaves;
    public ReadOnlySpan<AetherKilnRetortEvent> RecentEvents => _events.AsSpan(0, _eventCount);
    public DoubleBufferedSnapshot<AetherKilnRetortSnapshot> SnapshotBuffer => _snapshotBuffer;

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void AttachDfThermodynamics(DfThermodynamicsEngine? dfThermo, Vector3 gridAnchorWorld = default)
    {
        _dfThermo = dfThermo;
        if (IsFiniteVector(gridAnchorWorld))
        {
            _thermoGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void SetThermoGridAnchor(Vector3 gridAnchorWorld)
    {
        if (IsFiniteVector(gridAnchorWorld))
        {
            _thermoGridAnchorWorld = gridAnchorWorld;
        }
    }

    public void Reset()
    {
        Array.Clear(_kilns, 0, _kilns.Length);
        Array.Clear(_plumes, 0, _plumes.Length);
        Array.Clear(_slagStreams, 0, _slagStreams.Length);
        Array.Clear(_annealWaves, 0, _annealWaves.Length);
        Array.Clear(_events, 0, _events.Length);

        _kilnCount = 0;
        _plumeCursor = 0;
        _slagCursor = 0;
        _waveCursor = 0;
        _eventWriteCursor = 0;
        _eventCount = 0;
        _nextKilnId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<AetherKilnRetortNode>.Empty,
            ReadOnlySpan<AetherKilnConvectionPlumeNode>.Empty,
            ReadOnlySpan<AetherKilnSlagStreamNode>.Empty,
            ReadOnlySpan<AetherKilnAnnealWaveNode>.Empty,
            ReadOnlySpan<AetherKilnRetortEvent>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<AetherKilnRetortNode>.Empty,
            ReadOnlySpan<AetherKilnConvectionPlumeNode>.Empty,
            ReadOnlySpan<AetherKilnSlagStreamNode>.Empty,
            ReadOnlySpan<AetherKilnAnnealWaveNode>.Empty,
            ReadOnlySpan<AetherKilnRetortEvent>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterKiln(
        Vector3 position,
        float facingYawRad = 0.0f,
        AetherKilnQuartzCharge quartzCharge = AetherKilnQuartzCharge.AetherQuartz,
        float crucibleChargeMassKg = DefaultCrucibleChargeKg,
        float baseBurnerHeatWatts = DefaultBaseBurnerHeatWatts,
        float initialDomeTempK = 1480.0f,
        float initialCrucibleTempK = 1460.0f,
        float bellowsCycleHz = DefaultBellowsCycleHz,
        float chimneyHeightMeters = DefaultChimneyHeightMeters,
        AetherKilnDraftDiscipline draftDiscipline = AetherKilnDraftDiscipline.TwinBellowsSteady)
    {
        if (!IsFiniteVector(position) || _kilnCount >= MaxKilns)
        {
            return 0u;
        }

        float clampedHeat = Math.Clamp(float.IsFinite(baseBurnerHeatWatts) ? baseBurnerHeatWatts : DefaultBaseBurnerHeatWatts, 0.0f, MaxBaseBurnerHeatWatts);
        float clampedDomeK = Math.Clamp(float.IsFinite(initialDomeTempK) ? initialDomeTempK : 1480.0f, AmbientCavernTempK, MaxDomeTempK);
        float clampedCrucibleK = Math.Clamp(float.IsFinite(initialCrucibleTempK) ? initialCrucibleTempK : 1460.0f, AmbientCavernTempK, MaxCrucibleTempK);
        float clampedMassKg = quartzCharge == AetherKilnQuartzCharge.Empty
            ? 0.0f
            : Math.Clamp(float.IsFinite(crucibleChargeMassKg) ? crucibleChargeMassKg : DefaultCrucibleChargeKg, 4.0f, 80.0f);
        float clampedHz = Math.Clamp(float.IsFinite(bellowsCycleHz) ? bellowsCycleHz : DefaultBellowsCycleHz, 0.1f, 3.2f);
        float clampedChimneyM = Math.Clamp(float.IsFinite(chimneyHeightMeters) ? chimneyHeightMeters : DefaultChimneyHeightMeters, 1.8f, 9.5f);

        float meltPointK = GetQuartzChargeMeltPointK(quartzCharge);
        float meltFrac = quartzCharge == AetherKilnQuartzCharge.Empty
            ? 0.0f
            : ComputeMeltFraction01(clampedCrucibleK, meltPointK);

        uint id = _nextKilnId++;
        int idx = _kilnCount++;
        _kilns[idx] = new AetherKilnRetortNode
        {
            KilnId = id,
            Position = position,
            FacingYawRad = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f,
            BaseBurnerHeatWatts = clampedHeat,
            CombustionHeatWatts = clampedHeat,
            DomeTempK = clampedDomeK,
            AmbientTempK = AmbientCavernTempK,
            RefractoryLiningIntegrity01 = 1.0f,
            DomeThermalStress01 = 0.08f,
            DomeGlow01 = ComputeThermalGlow01(clampedDomeK),
            BellowsCycleHz = clampedHz,
            LeftBellowsPhaseRad = 0.0f,
            RightBellowsPhaseRad = MathF.PI,
            LeftBellowsCompression01 = 0.5f,
            RightBellowsCompression01 = 0.5f,
            DraftAirflowKgPerSec = 0.42f,
            FluePressureKPa = AtmosphericPressureKPa + 1.8f,
            EmberglowIntensity01 = ComputeThermalGlow01(clampedDomeK),
            HeroPumpBoost01 = 0.0f,
            CrucibleChargeMassKg = clampedMassKg,
            CrucibleTempK = quartzCharge == AetherKilnQuartzCharge.Empty ? AmbientCavernTempK : clampedCrucibleK,
            QuartzMeltPointK = meltPointK,
            CrucibleMeltFraction01 = meltFrac,
            CrucibleViscosityPaS = ComputeMoltenQuartzViscosityPaS(clampedCrucibleK, meltPointK),
            CrucibleGlow01 = quartzCharge == AetherKilnQuartzCharge.Empty ? 0.0f : ComputeThermalGlow01(clampedCrucibleK),
            RetortVaporPressureKPa = AtmosphericPressureKPa,
            RetortDistillateYieldKg = 0.0f,
            TotalGlassBatchKg = 0.0f,
            CompletedBatchesCount = 0u,
            ChimneyHeightMeters = clampedChimneyM,
            ChimneyDraftVelocityMps = 1.2f,
            ChimneyMassFlowKgPerSec = 0.48f,
            UpdraftConvectionWatts = 6400.0f,
            FlueEmberLoad01 = 0.45f,
            SlagPoolMassKg = quartzCharge == AetherKilnQuartzCharge.Empty ? 0.0f : 0.85f,
            SlagTapValveOpen01 = 0.0f,
            SlagFlowKgPerSec = 0.0f,
            VitrifiedGlazeMassKg = 0.0f,
            TotalSlagTappedKg = 0.0f,
            SlagTapTimerSec = 0.0f,
            AnnealWaveIntensity01 = 0.0f,
            AnnealTempGradientK = 0.0f,
            AnnealStressRelief01 = 0.0f,
            AnnealCooldownSec = 0.0f,
            AnnealWaveCount = 0u,
            CoupledVoxelsCount = 0,
            QuartzCharge = quartzCharge,
            DraftDiscipline = draftDiscipline,
            OperationalState = meltFrac >= 0.5f ? AetherKilnRetortState.QuartzCrucibleMolten : AetherKilnRetortState.BellowsStoking,
            IsActive = 1,
            IsAnchoredInBrickOrStone = 1,
            HasMagmaHearthBelow = 0,
            IsFloodedChoked = 0,
            IsSlagTapping = 0,
            WasCrucibleMolten = meltFrac >= 0.5f ? (byte)1 : (byte)0,
            AnnealPulse = 0,
            HeroPumpPulse = 0
        };

        return id;
    }

    public bool TryGetKiln(uint kilnId, out AetherKilnRetortNode node)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _kilns[idx];
        return true;
    }

    public bool SetDraftDiscipline(uint kilnId, AetherKilnDraftDiscipline discipline)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref AetherKilnRetortNode k = ref _kilns[idx];
        k.DraftDiscipline = discipline;
        if (discipline == AetherKilnDraftDiscipline.SlagTapPurge)
        {
            k.IsSlagTapping = 1;
            k.SlagTapValveOpen01 = 1.0f;
            k.SlagTapTimerSec = MathF.Max(k.SlagTapTimerSec, 2.8f);
        }
        else if (discipline == AetherKilnDraftDiscipline.AnnealQuenchCycle)
        {
            k.AnnealPulse = 1;
        }
        return true;
    }

    public bool SetBellowsRate(uint kilnId, float cycleHz)
    {
        if (!float.IsFinite(cycleHz)) return false;
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        _kilns[idx].BellowsCycleHz = Math.Clamp(cycleHz, 0.1f, 3.2f);
        return true;
    }

    public bool PumpRunicBellows(uint kilnId, float pumpBoost01 = 0.85f)
    {
        if (!float.IsFinite(pumpBoost01)) return false;
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref AetherKilnRetortNode k = ref _kilns[idx];
        k.HeroPumpBoost01 = Math.Clamp(MathF.Max(k.HeroPumpBoost01, pumpBoost01), 0.1f, 1.0f);
        k.HeroPumpPulse = 1;
        k.LeftBellowsPhaseRad = (k.LeftBellowsPhaseRad + 0.85f) % MathF.Tau;
        k.RightBellowsPhaseRad = (k.LeftBellowsPhaseRad + MathF.PI) % MathF.Tau;
        return true;
    }

    public bool StokeKilnBurner(uint kilnId, float burnerHeatWatts)
    {
        if (!float.IsFinite(burnerHeatWatts)) return false;
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        _kilns[idx].BaseBurnerHeatWatts = Math.Clamp(burnerHeatWatts, 0.0f, MaxBaseBurnerHeatWatts);
        return true;
    }

    public bool LoadQuartzCharge(uint kilnId, AetherKilnQuartzCharge charge, float chargeMassKg = DefaultCrucibleChargeKg, float initialTempK = -1.0f)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref AetherKilnRetortNode k = ref _kilns[idx];
        k.QuartzCharge = charge;
        k.QuartzMeltPointK = GetQuartzChargeMeltPointK(charge);

        if (charge == AetherKilnQuartzCharge.Empty)
        {
            k.CrucibleChargeMassKg = 0.0f;
            k.CrucibleMeltFraction01 = 0.0f;
            k.CrucibleGlow01 = 0.0f;
            k.WasCrucibleMolten = 0;
            return true;
        }

        k.CrucibleChargeMassKg = Math.Clamp(float.IsFinite(chargeMassKg) ? chargeMassKg : DefaultCrucibleChargeKg, 4.0f, 80.0f);
        if (float.IsFinite(initialTempK) && initialTempK > 0.0f)
        {
            k.CrucibleTempK = Math.Clamp(initialTempK, AmbientCavernTempK, MaxCrucibleTempK);
        }
        k.CrucibleMeltFraction01 = ComputeMeltFraction01(k.CrucibleTempK, k.QuartzMeltPointK);
        k.CrucibleViscosityPaS = ComputeMoltenQuartzViscosityPaS(k.CrucibleTempK, k.QuartzMeltPointK);
        k.CrucibleGlow01 = ComputeThermalGlow01(k.CrucibleTempK);
        k.WasCrucibleMolten = k.CrucibleMeltFraction01 >= 0.5f ? (byte)1 : (byte)0;
        k.SlagPoolMassKg = Math.Clamp(k.SlagPoolMassKg + 0.55f, 0.0f, 12.0f);
        return true;
    }

    public bool TriggerSlagTap(uint kilnId, float tapDurationSec = 3.2f)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref AetherKilnRetortNode k = ref _kilns[idx];
        k.IsSlagTapping = 1;
        k.SlagTapValveOpen01 = 1.0f;
        k.SlagTapTimerSec = Math.Clamp(float.IsFinite(tapDurationSec) ? tapDurationSec : 3.2f, 0.8f, 8.0f);
        if (k.SlagPoolMassKg < 0.45f)
        {
            k.SlagPoolMassKg = 0.85f;
        }
        return true;
    }

    public bool TriggerAnnealShockWave(uint kilnId, float intensity01 = 0.90f)
    {
        if (!float.IsFinite(intensity01)) return false;
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref AetherKilnRetortNode k = ref _kilns[idx];
        k.AnnealWaveIntensity01 = Math.Clamp(MathF.Max(k.AnnealWaveIntensity01, intensity01), 0.15f, 1.0f);
        k.AnnealPulse = 1;
        return true;
    }

    public int DrainEvents(Span<AetherKilnRetortEvent> destination)
    {
        int count = Math.Min(_eventCount, destination.Length);
        if (count > 0)
        {
            int start = (_eventWriteCursor - _eventCount + MaxEvents) % MaxEvents;
            for (int i = 0; i < count; i++)
            {
                destination[i] = _events[(start + i) % MaxEvents];
            }
        }
        _eventCount = 0;
        return count;
    }

    /// <summary>
    /// Resolves physical capsule-vs-kiln solid dome &amp; hearth plinth collision for the Hero (0-byte GC).
    /// Returns true if the Hero made contact with or stood on the kiln apron.
    /// </summary>
    public bool ResolveHeroCollision(
        ref Vector3 heroPosition,
        ref Vector3 heroVelocity,
        ref bool isGrounded,
        float heroRadius = 0.34f,
        float heroHeight = 1.75f)
    {
        bool anyContact = false;
        float clampedRadius = Math.Clamp(heroRadius, 0.18f, 1.25f);
        float clampedHeight = Math.Clamp(heroHeight, 0.80f, 3.00f);

        for (int i = 0; i < _kilnCount; i++)
        {
            ref readonly AetherKilnRetortNode k = ref _kilns[i];
            if (k.IsActive == 0) continue;

            float dx = heroPosition.X - k.Position.X;
            float dz = heroPosition.Z - k.Position.Z;
            float horizDistSq = (dx * dx) + (dz * dz);

            float plinthRadius = KilnFootprintRadiusMeters + clampedRadius;
            float plinthTopY = k.Position.Y + 0.36f;
            float domeTopY = k.Position.Y + KilnDomeHeightMeters;

            // Outside vertical span of the kiln dome + plinth
            if (heroPosition.Y + clampedHeight < k.Position.Y - 0.1f || heroPosition.Y > domeTopY + 0.25f)
            {
                continue;
            }

            if (horizDistSq >= plinthRadius * plinthRadius)
            {
                continue;
            }

            // Hero can step onto the low refractory brick hearth plinth lip (0.36m high)
            if (heroPosition.Y >= plinthTopY - 0.22f &&
                heroPosition.Y <= plinthTopY + 0.18f &&
                heroVelocity.Y <= 0.15f &&
                horizDistSq > 0.72f * 0.72f)
            {
                heroPosition.Y = plinthTopY;
                heroVelocity.Y = 0.0f;
                isGrounded = true;
                anyContact = true;
                continue;
            }

            // Solid horizontal push-out from kiln dome body (radius tapers smoothly upward)
            float heightRatio = Math.Clamp((heroPosition.Y - k.Position.Y) / KilnDomeHeightMeters, 0.0f, 1.0f);
            float bodyRadius = Math.Clamp(1.02f - (0.38f * heightRatio), 0.45f, 1.06f) + clampedRadius;
            if (horizDistSq < bodyRadius * bodyRadius)
            {
                float dist = MathF.Sqrt(horizDistSq);
                Vector3 pushDir = dist > 1e-4f
                    ? new Vector3(dx / dist, 0.0f, dz / dist)
                    : new Vector3(1.0f, 0.0f, 0.0f);

                heroPosition.X = k.Position.X + (pushDir.X * bodyRadius);
                heroPosition.Z = k.Position.Z + (pushDir.Z * bodyRadius);

                float inwardVel = (heroVelocity.X * pushDir.X) + (heroVelocity.Z * pushDir.Z);
                if (inwardVel < 0.0f)
                {
                    heroVelocity.X -= inwardVel * pushDir.X;
                    heroVelocity.Z -= inwardVel * pushDir.Z;
                }
                anyContact = true;
            }
        }

        return anyContact;
    }

    /// <summary>
    /// Applies Hero proximity contact interaction with twin runic bellows treadles (0-byte GC).
    /// </summary>
    public void StepHeroProximityInteraction(Vector3 heroPosition, bool pumpContactActive, ulong microTickIndex)
    {
        if (!IsFiniteVector(heroPosition)) return;

        for (int i = 0; i < _kilnCount; i++)
        {
            ref AetherKilnRetortNode k = ref _kilns[i];
            if (k.IsActive == 0) continue;

            float distSq = Vector3.DistanceSquared(heroPosition, k.Position);
            if (pumpContactActive && distSq <= 9.0f)
            {
                k.HeroPumpBoost01 = Math.Clamp(MathF.Max(k.HeroPumpBoost01, 0.72f), 0.0f, 1.0f);
                if ((microTickIndex % 20UL) == 0UL)
                {
                    k.HeroPumpPulse = 1;
                    EmitEvent(microTickIndex, k.KilnId, k.Position + new Vector3(-1.1f, 0.85f, 0.0f), k.HeroPumpBoost01, k.DomeTempK, AetherKilnRetortEventKind.HeroBellowsPump);
                }
            }
        }
    }

    /// <summary>
    /// Advances all refractory kiln domes, twin runic bellows, molten quartz-glass retorts,
    /// chimney convection plumes, vitrified slag streams, and thermal shock anneal waves by 1/60s (0-byte GC).
    /// </summary>
    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        dfThermo ??= _dfThermo;
        unifiedField ??= _unifiedField;

        StepActivePlumes(FixedDeltaTime);
        StepActiveSlagStreams(FixedDeltaTime);
        StepActiveAnnealWaves(FixedDeltaTime);

        Span<AetherKilnRetortNode> kilns = _kilns.AsSpan(0, _kilnCount);
        for (int i = 0; i < kilns.Length; i++)
        {
            ref AetherKilnRetortNode k = ref kilns[i];
            if (k.IsActive == 0) continue;

            k.CoupledVoxelsCount = 0;
            bool annealRequested = k.AnnealPulse != 0;
            k.AnnealPulse = 0;
            k.HeroPumpPulse = 0;

            int bx = (int)MathF.Floor(k.Position.X);
            int by = (int)MathF.Floor(k.Position.Y);
            int bz = (int)MathF.Floor(k.Position.Z);

            // 1. Sample VoxelWorld hearth foundation, magma channels, floodwater, and ambient temperature
            float ambientTempSumK = 0.0f;
            float ambientTempCount = 0.0f;
            bool anchoredInMasonry = voxelWorld == null;
            bool magmaBelow = false;
            bool floodedChoked = false;

            if (voxelWorld != null)
            {
                Voxel baseVoxel = voxelWorld.GetVoxel(bx, by - 1, bz);
                k.CoupledVoxelsCount++;
                if (baseVoxel.IsSolid)
                {
                    MaterialCategory cat = MaterialRegistry.GetProperties(baseVoxel.Material).Category;
                    anchoredInMasonry =
                        baseVoxel.Material == MaterialId.SoilClay ||
                        cat == MaterialCategory.IgneousExtrusiveRock ||
                        cat == MaterialCategory.IgneousIntrusiveRock ||
                        cat == MaterialCategory.MetamorphicRock ||
                        cat == MaterialCategory.SedimentaryRock ||
                        cat == MaterialCategory.Metal;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Voxel sub = voxelWorld.GetVoxel(bx + dx, by - 1, bz + dz);
                        k.CoupledVoxelsCount++;
                        if (sub.Material == MaterialId.LiquidMagma || sub.TemperatureK >= 950)
                        {
                            magmaBelow = true;
                        }
                        if (sub.TemperatureK > 0)
                        {
                            ambientTempSumK += Math.Clamp((float)sub.TemperatureK, 230.0f, 1400.0f);
                            ambientTempCount += 1.0f;
                        }

                        Voxel chamber = voxelWorld.GetVoxel(bx + dx, by, bz + dz);
                        k.CoupledVoxelsCount++;
                        if (chamber.IsFluid && chamber.Material == MaterialId.LiquidWater && chamber.FluidDepth1To7 >= 4)
                        {
                            floodedChoked = true;
                        }
                    }
                }
            }

            // 2. Sample DfThermodynamicsEngine, UnifiedPotentialField, and CausalFluxBus
            if (dfThermo != null)
            {
                int lx = Math.Clamp((int)MathF.Floor(k.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
                int ly = Math.Clamp((int)MathF.Floor(k.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
                int lz = Math.Clamp((int)MathF.Floor(k.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref readonly DfThermalCell cell = ref dfThermo.GetCell(lx, ly, lz);
                    ambientTempSumK += Math.Clamp(UnifiedCellState.UristToKelvin(cell.TemperatureUrist), 230.0f, 1400.0f);
                    ambientTempCount += 1.0f;
                }
            }

            if (unifiedField != null && unifiedField.TryGetCell(bx, by, bz, out UnifiedCellState uCell))
            {
                k.CoupledVoxelsCount++;
                if (float.IsFinite(uCell.TemperatureKelvin))
                {
                    ambientTempSumK += Math.Clamp(uCell.TemperatureKelvin, 230.0f, 1400.0f);
                    ambientTempCount += 1.0f;
                }
                if (float.IsFinite(uCell.WaterMassKg) && uCell.WaterMassKg > 550.0f)
                {
                    floodedChoked = true;
                }
            }

            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(k.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    ambientTempSumK += Math.Clamp(AmbientCavernTempK + (thermalFlux * 36.0f), 230.0f, 1400.0f);
                    ambientTempCount += 1.0f;
                }
            }

            float targetAmbientK = ambientTempCount > 0.0f
                ? Math.Clamp(ambientTempSumK / ambientTempCount, 230.0f, 1100.0f)
                : AmbientCavernTempK;
            k.AmbientTempK += (targetAmbientK - k.AmbientTempK) * 0.08f;
            k.IsAnchoredInBrickOrStone = anchoredInMasonry ? (byte)1 : (byte)0;
            k.HasMagmaHearthBelow = magmaBelow ? (byte)1 : (byte)0;
            k.IsFloodedChoked = floodedChoked ? (byte)1 : (byte)0;

            // 3. Step Twin Runic Bellows Draft Flues (180-deg out-of-phase alternating draft pumping)
            StepTwinRunicBellows(ref k, microTickIndex);

            // 4. Step Chimney Updraft Convection & Refractory Clay-Brick Dome Thermodynamics
            StepKilnDomeAndChimneyConvection(ref k, microTickIndex, fluxBus);

            // 5. Step Molten Quartz-Glass Retort Crucible
            StepMoltenQuartzCrucible(ref k, microTickIndex);

            // 6. Step Vitrified Glaze Slag Tapping
            StepVitrifiedSlagTapping(ref k, microTickIndex);

            // 7. Step Thermal Shock Anneal Waves
            StepThermalShockAnneal(ref k, microTickIndex, annealRequested, unifiedField, fluxBus);

            // 8. Push convective heat & draft flux back into DfThermodynamicsEngine, UnifiedPotentialField, and CausalFluxBus
            PushKilnEnvironmentalCoupling(ref k, microTickIndex, dfThermo, unifiedField, fluxBus);

            // 9. Classify operational state
            ClassifyKilnState(ref k);
        }

        PublishSnapshot(microTickIndex);
    }

    public void CaptureSnapshot(AetherKilnRetortSnapshot targetBuffer)
    {
        CopySnapshotInto(targetBuffer);
    }

    private void StepTwinRunicBellows(ref AetherKilnRetortNode k, ulong microTickIndex)
    {
        if (k.HeroPumpBoost01 > 0.0f)
        {
            k.HeroPumpBoost01 = MathF.Max(0.0f, k.HeroPumpBoost01 - (0.35f * FixedDeltaTime));
        }

        if (k.IsFloodedChoked != 0)
        {
            k.DraftAirflowKgPerSec *= MathF.Exp(-4.5f * FixedDeltaTime);
            k.FluePressureKPa = AtmosphericPressureKPa;
            k.EmberglowIntensity01 *= MathF.Exp(-3.0f * FixedDeltaTime);
            return;
        }

        float disciplineMult = k.DraftDiscipline switch
        {
            AetherKilnDraftDiscipline.BankedEmbers => 0.22f,
            AetherKilnDraftDiscipline.TwinBellowsSteady => 1.00f,
            AetherKilnDraftDiscipline.ForcedGaleDraft => 1.55f,
            AetherKilnDraftDiscipline.SlagTapPurge => 1.20f,
            AetherKilnDraftDiscipline.AnnealQuenchCycle => 0.35f,
            _ => 1.0f
        };

        float effectiveHz = k.BellowsCycleHz * disciplineMult * (1.0f + (0.65f * k.HeroPumpBoost01));
        float prevLeftSin = MathF.Sin(k.LeftBellowsPhaseRad);
        k.LeftBellowsPhaseRad = (k.LeftBellowsPhaseRad + (MathF.Tau * effectiveHz * FixedDeltaTime)) % MathF.Tau;
        k.RightBellowsPhaseRad = (k.LeftBellowsPhaseRad + MathF.PI) % MathF.Tau;

        float leftSin = MathF.Sin(k.LeftBellowsPhaseRad);
        float rightSin = MathF.Sin(k.RightBellowsPhaseRad);

        // Compression 0..1: positive stroke compresses leather-and-bronze bellows wing into draft tuyere
        k.LeftBellowsCompression01 = 0.5f + (0.5f * leftSin);
        k.RightBellowsCompression01 = 0.5f + (0.5f * rightSin);

        float strokePulse = MathF.Max(0.0f, MathF.Cos(k.LeftBellowsPhaseRad)) + MathF.Max(0.0f, MathF.Cos(k.RightBellowsPhaseRad));
        float targetAirflow = (0.14f + (0.48f * disciplineMult) + (0.36f * k.HeroPumpBoost01)) * (0.55f + (0.45f * strokePulse));
        k.DraftAirflowKgPerSec += (targetAirflow - k.DraftAirflowKgPerSec) * 0.22f;

        k.FluePressureKPa = AtmosphericPressureKPa + (k.DraftAirflowKgPerSec * 7.8f);
        k.CombustionHeatWatts = k.BaseBurnerHeatWatts * Math.Clamp(0.45f + (k.DraftAirflowKgPerSec * 1.35f), 0.35f, 2.35f);

        if (prevLeftSin < 0.0f && leftSin >= 0.0f && (microTickIndex % 3UL) == 0UL)
        {
            EmitEvent(
                microTickIndex,
                k.KilnId,
                k.Position + new Vector3(0.0f, 0.85f, 0.0f),
                k.DraftAirflowKgPerSec,
                k.DomeTempK,
                AetherKilnRetortEventKind.BellowsStroke);
        }
    }

    private void StepKilnDomeAndChimneyConvection(ref AetherKilnRetortNode k, ulong microTickIndex, CausalFluxBus? fluxBus)
    {
        float magmaBoostW = k.HasMagmaHearthBelow != 0 ? 18500.0f : 0.0f;
        float floodQuenchW = k.IsFloodedChoked != 0 ? 34000.0f : 0.0f;

        // Chimney buoyancy-driven stack updraft: v = C_d * sqrt(2 * g * H * (T_dome - T_amb) / max(T_dome, 300))
        float tempDeltaK = MathF.Max(0.0f, k.DomeTempK - k.AmbientTempK);
        float buoyancyFactor = tempDeltaK / MathF.Max(310.0f, k.DomeTempK);
        float draftMps = k.IsFloodedChoked != 0
            ? 0.0f
            : 0.72f * MathF.Sqrt(2.0f * GravityMps2 * k.ChimneyHeightMeters * buoyancyFactor) + (k.DraftAirflowKgPerSec * 0.85f);

        k.ChimneyDraftVelocityMps += (Math.Clamp(draftMps, 0.0f, 14.0f) - k.ChimneyDraftVelocityMps) * 0.16f;
        float flueAreaM2 = 0.16f;
        float hotAirDensityKgM3 = 1.225f * (293.15f / MathF.Max(293.15f, k.DomeTempK));
        k.ChimneyMassFlowKgPerSec = k.ChimneyDraftVelocityMps * flueAreaM2 * hotAirDensityKgM3;
        k.UpdraftConvectionWatts = k.ChimneyMassFlowKgPerSec * 1040.0f * tempDeltaK;

        // Refractory clay-brick dome conductive & radiative balance (insulated brick U ~ 2.4 W/m^2K)
        float domeSurfaceM2 = 6.8f;
        float liningLossFactor = 1.0f + ((1.0f - k.RefractoryLiningIntegrity01) * 0.75f);
        float wallConductiveLossW = 2.4f * domeSurfaceM2 * tempDeltaK * liningLossFactor;
        float t4 = k.DomeTempK * k.DomeTempK * k.DomeTempK * k.DomeTempK;
        float a4 = k.AmbientTempK * k.AmbientTempK * k.AmbientTempK * k.AmbientTempK;
        // Insulated refractory clay-brick exterior radiates a small fraction of inner dome blackbody flux
        float wallRadiativeLossW = 0.008f * StefanBoltzmannCoeff * domeSurfaceM2 * MathF.Max(0.0f, t4 - a4);

        // Heat transfer into the quartz-glass crucible sitting inside the kiln dome
        float crucibleCouplingW = k.QuartzCharge != AetherKilnQuartzCharge.Empty
            ? 80.0f * (k.DomeTempK - k.CrucibleTempK)
            : 0.0f;

        float netDomeW = (k.CombustionHeatWatts + magmaBoostW) -
                         (wallConductiveLossW + wallRadiativeLossW + (k.UpdraftConvectionWatts * 0.14f) + crucibleCouplingW + floodQuenchW);

        const float refractoryThermalCapJPerK = 148000.0f;
        float prevDomeK = k.DomeTempK;
        float dDomeK = (netDomeW * FixedDeltaTime) / refractoryThermalCapJPerK;
        k.DomeTempK = Math.Clamp(k.DomeTempK + dDomeK, 230.0f, MaxDomeTempK);
        k.DomeGlow01 = ComputeThermalGlow01(k.DomeTempK);
        k.EmberglowIntensity01 = Math.Clamp((k.DomeGlow01 * 0.75f) + (Math.Clamp(k.DraftAirflowKgPerSec, 0.0f, 1.5f) * 0.22f), 0.0f, 1.0f);
        k.FlueEmberLoad01 = Math.Clamp((k.ChimneyDraftVelocityMps / 8.5f) * k.EmberglowIntensity01, 0.0f, 1.0f);

        // Refractory clay-brick thermal stress & lining spall check
        float rateOfChangeKPerSec = MathF.Abs(k.DomeTempK - prevDomeK) / FixedDeltaTime;
        float overheatRatio = Math.Clamp((k.DomeTempK - SafeRefractoryTempK) / (MaxDomeTempK - SafeRefractoryTempK), 0.0f, 1.0f);
        float targetStress = Math.Clamp((rateOfChangeKPerSec / 140.0f) + (overheatRatio * 0.85f) + (k.IsFloodedChoked != 0 && k.DomeTempK > 600.0f ? 0.55f : 0.0f), 0.0f, 1.0f);
        k.DomeThermalStress01 += (targetStress - k.DomeThermalStress01) * 0.14f;

        if (k.DomeThermalStress01 >= 0.76f)
        {
            k.RefractoryLiningIntegrity01 = MathF.Max(0.15f, k.RefractoryLiningIntegrity01 - (0.045f * k.DomeThermalStress01 * FixedDeltaTime));
            if ((microTickIndex % 45UL) == 0UL)
            {
                EmitEvent(
                    microTickIndex,
                    k.KilnId,
                    k.Position + new Vector3(0.0f, 1.65f, 0.0f),
                    k.DomeThermalStress01,
                    k.DomeTempK,
                    AetherKilnRetortEventKind.RefractoryDomeCrack);
            }
        }

        // Spawn rising chimney updraft convection plumes periodically when hot
        if (k.IsConvecting && (microTickIndex % 16UL) == 0UL)
        {
            Vector3 crownPos = k.Position + new Vector3(0.0f, 2.75f + (k.ChimneyHeightMeters * 0.35f), 0.0f);
            SpawnConvectionPlume(
                k.KilnId,
                crownPos,
                Math.Clamp(k.ChimneyDraftVelocityMps * 0.68f, 0.9f, 7.2f),
                Math.Clamp(0.32f + (k.FlueEmberLoad01 * 0.65f), 0.15f, 1.0f),
                k.EmberglowIntensity01,
                Math.Clamp(k.DomeTempK * 0.72f, AmbientCavernTempK, 1450.0f),
                isAnnealBurst: false);

            if (k.ChimneyDraftVelocityMps >= 4.2f)
            {
                EmitEvent(microTickIndex, k.KilnId, crownPos, k.ChimneyDraftVelocityMps, k.DomeTempK, AetherKilnRetortEventKind.ChimneyConvectionSurge);
            }
        }

        if (fluxBus != null && k.IsConvecting && (microTickIndex % 18UL) == 0UL)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                k.Position + new Vector3(0.0f, 2.6f, 0.0f),
                Math.Clamp(k.UpdraftConvectionWatts * 0.00018f, 0.3f, 9.5f),
                14.0f,
                microTickIndex,
                CausalFluxKind.Thermal,
                FluxSourcePillarId));
        }
    }

    private void StepMoltenQuartzCrucible(ref AetherKilnRetortNode k, ulong microTickIndex)
    {
        if (k.QuartzCharge == AetherKilnQuartzCharge.Empty || k.CrucibleChargeMassKg <= 0.05f)
        {
            k.CrucibleTempK += (k.AmbientTempK - k.CrucibleTempK) * 0.08f;
            k.CrucibleMeltFraction01 = 0.0f;
            k.CrucibleGlow01 = 0.0f;
            k.CrucibleViscosityPaS = 1.0e6f;
            k.RetortVaporPressureKPa = AtmosphericPressureKPa;
            k.WasCrucibleMolten = 0;
            return;
        }

        float kilnTransferW = 240.0f * (k.DomeTempK - k.CrucibleTempK);
        float retortCondenserLossW = 4.5f * MathF.Max(0.0f, k.CrucibleTempK - k.AmbientTempK);
        float specificHeat = GetQuartzChargeSpecificHeatJPerKgK(k.QuartzCharge);
        float crucibleThermalCap = MathF.Max(6000.0f, (k.CrucibleChargeMassKg * specificHeat) + 18000.0f);

        float dCrucibleK = ((kilnTransferW - retortCondenserLossW) * FixedDeltaTime) / crucibleThermalCap;
        k.CrucibleTempK = Math.Clamp(k.CrucibleTempK + dCrucibleK, 230.0f, MaxCrucibleTempK);
        k.CrucibleGlow01 = ComputeThermalGlow01(k.CrucibleTempK);

        float targetMelt = ComputeMeltFraction01(k.CrucibleTempK, k.QuartzMeltPointK);
        k.CrucibleMeltFraction01 += (targetMelt - k.CrucibleMeltFraction01) * 0.12f;
        k.CrucibleViscosityPaS = ComputeMoltenQuartzViscosityPaS(k.CrucibleTempK, k.QuartzMeltPointK);

        bool nowMolten = k.CrucibleMeltFraction01 >= 0.50f;
        if (nowMolten && k.WasCrucibleMolten == 0)
        {
            EmitEvent(
                microTickIndex,
                k.KilnId,
                k.Position + new Vector3(0.0f, 1.35f, 0.0f),
                k.CrucibleChargeMassKg,
                k.CrucibleTempK,
                AetherKilnRetortEventKind.CrucibleLiquefied);
        }
        k.WasCrucibleMolten = nowMolten ? (byte)1 : (byte)0;

        if (nowMolten)
        {
            float superheat01 = Math.Clamp((k.CrucibleTempK - k.QuartzMeltPointK) / 380.0f, 0.05f, 1.0f);
            k.RetortVaporPressureKPa = AtmosphericPressureKPa + (85.0f * superheat01 * k.CrucibleMeltFraction01);

            float distillRateKgPerSec = 0.12f * k.CrucibleMeltFraction01 * (0.4f + (0.6f * superheat01));
            float slagRateKgPerSec = 0.085f * k.CrucibleMeltFraction01 * GetQuartzImpurityFactor(k.QuartzCharge);

            float yieldStep = distillRateKgPerSec * FixedDeltaTime;
            k.RetortDistillateYieldKg += yieldStep;
            k.TotalGlassBatchKg += yieldStep;
            k.SlagPoolMassKg = Math.Clamp(k.SlagPoolMassKg + (slagRateKgPerSec * FixedDeltaTime), 0.0f, 12.0f);

            if (k.TotalGlassBatchKg >= 1.25f)
            {
                k.TotalGlassBatchKg -= 1.25f;
                k.CompletedBatchesCount++;
                if (k.DraftDiscipline == AetherKilnDraftDiscipline.AnnealQuenchCycle)
                {
                    k.AnnealPulse = 1;
                }
            }
        }
        else
        {
            k.RetortVaporPressureKPa = AtmosphericPressureKPa;
        }
    }

    private void StepVitrifiedSlagTapping(ref AetherKilnRetortNode k, ulong microTickIndex)
    {
        if (k.IsSlagTapping == 0 && k.SlagPoolMassKg >= SlagTapAutoThresholdKg && k.CrucibleMeltFraction01 >= 0.35f)
        {
            k.IsSlagTapping = 1;
            k.SlagTapValveOpen01 = 1.0f;
            k.SlagTapTimerSec = 3.0f;
            EmitEvent(
                microTickIndex,
                k.KilnId,
                k.Position + new Vector3(0.95f, 0.72f, 0.28f),
                k.SlagPoolMassKg,
                k.CrucibleTempK,
                AetherKilnRetortEventKind.SlagTapOpened);
        }

        if (k.IsSlagTapping == 0)
        {
            k.SlagTapValveOpen01 = MathF.Max(0.0f, k.SlagTapValveOpen01 - (1.8f * FixedDeltaTime));
            k.SlagFlowKgPerSec = 0.0f;
            return;
        }

        k.SlagTapTimerSec = MathF.Max(0.0f, k.SlagTapTimerSec - FixedDeltaTime);
        float viscosityFactor = Math.Clamp(42.0f / MathF.Max(4.0f, k.CrucibleViscosityPaS), 0.12f, 1.5f);
        float tapRate = Math.Clamp(0.68f * k.SlagTapValveOpen01 * viscosityFactor, 0.10f, 1.65f);
        float drained = MathF.Min(k.SlagPoolMassKg, tapRate * FixedDeltaTime);

        k.SlagPoolMassKg -= drained;
        k.SlagFlowKgPerSec = drained / FixedDeltaTime;
        k.TotalSlagTappedKg += drained;
        k.VitrifiedGlazeMassKg += drained * 0.92f;

        if (drained > 0.0005f && (microTickIndex % 5UL) == 0UL)
        {
            Vector3 spoutPos = k.Position + new Vector3(0.96f, 0.76f, 0.28f);
            SpawnSlagStreamNode(k.KilnId, spoutPos, drained * 5.0f, MathF.Max(k.CrucibleTempK, 1220.0f), microTickIndex);
        }

        if (k.SlagPoolMassKg <= 0.05f || k.SlagTapTimerSec <= 0.0f)
        {
            k.IsSlagTapping = 0;
            k.SlagTapValveOpen01 = 0.0f;
            k.SlagFlowKgPerSec = 0.0f;
            EmitEvent(
                microTickIndex,
                k.KilnId,
                k.Position + new Vector3(1.18f, 0.22f, 0.34f),
                k.TotalSlagTappedKg,
                k.CrucibleTempK,
                AetherKilnRetortEventKind.SlagTapSolidified);
        }
    }

    private void StepThermalShockAnneal(
        ref AetherKilnRetortNode k,
        ulong microTickIndex,
        bool annealRequested,
        UnifiedPotentialField? unifiedField,
        CausalFluxBus? fluxBus)
    {
        if (k.AnnealCooldownSec > 0.0f)
        {
            k.AnnealCooldownSec = MathF.Max(0.0f, k.AnnealCooldownSec - FixedDeltaTime);
        }

        if (k.AnnealWaveIntensity01 > 0.0f)
        {
            k.AnnealWaveIntensity01 = MathF.Max(0.0f, k.AnnealWaveIntensity01 - (0.55f * FixedDeltaTime));
        }

        bool autoThermalShock = k.IsFloodedChoked != 0 && k.DomeTempK > 780.0f && k.AnnealCooldownSec <= 0.0f;
        if ((annealRequested || autoThermalShock) && k.AnnealCooldownSec <= 0.0f)
        {
            float intensity = annealRequested
                ? Math.Clamp(MathF.Max(k.AnnealWaveIntensity01, 0.85f), 0.2f, 1.0f)
                : 0.78f;

            float gradientK = MathF.Max(80.0f, k.CrucibleTempK - k.AmbientTempK) * (0.45f + (0.55f * intensity));
            k.AnnealTempGradientK = gradientK;
            k.AnnealWaveIntensity01 = intensity;
            k.AnnealStressRelief01 = Math.Clamp(1.0f - (gradientK / 1450.0f), 0.12f, 0.96f);
            k.AnnealCooldownSec = 1.65f;
            k.AnnealWaveCount++;

            // Rapid anneal quench drops outer crucible skin temperature slightly while relieving glass strain
            k.CrucibleTempK = MathF.Max(k.AmbientTempK + 60.0f, k.CrucibleTempK - (gradientK * 0.14f));
            k.DomeTempK = MathF.Max(k.AmbientTempK + 50.0f, k.DomeTempK - (gradientK * 0.08f));

            Vector3 waveOrigin = k.Position + new Vector3(0.0f, 1.15f, 0.0f);
            SpawnAnnealWave(k.KilnId, waveOrigin, intensity, gradientK);
            SpawnConvectionPlume(k.KilnId, waveOrigin + new Vector3(0.0f, 0.6f, 0.0f), 3.4f, 0.92f, 0.65f, 520.0f, isAnnealBurst: true);

            EmitEvent(microTickIndex, k.KilnId, waveOrigin, gradientK, k.CrucibleTempK, AetherKilnRetortEventKind.ThermalShockAnneal);

            int bx = (int)MathF.Floor(k.Position.X);
            int by = (int)MathF.Floor(k.Position.Y);
            int bz = (int)MathF.Floor(k.Position.Z);
            if (unifiedField != null)
            {
                unifiedField.AccumulateStressImpulse(bx, by, bz, Math.Clamp(intensity * 6.5f, 0.5f, 12.0f));
                unifiedField.AddThermalEnthalpy(bx, by + 1, bz, gradientK * 24.0f);
            }

            if (fluxBus != null)
            {
                fluxBus.Emit(CausalFluxQuantum.Create(
                    waveOrigin,
                    Math.Clamp(intensity * 7.5f, 0.8f, 14.0f),
                    20.0f,
                    microTickIndex,
                    CausalFluxKind.KineticShockwave,
                    FluxSourcePillarId));

                fluxBus.Emit(CausalFluxQuantum.Create(
                    waveOrigin,
                    Math.Clamp(gradientK * 0.008f, 0.6f, 12.0f),
                    18.0f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    FluxSourcePillarId));
            }
        }
    }

    private void PushKilnEnvironmentalCoupling(
        ref AetherKilnRetortNode k,
        ulong microTickIndex,
        DfThermodynamicsEngine? dfThermo,
        UnifiedPotentialField? unifiedField,
        CausalFluxBus? fluxBus)
    {
        if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
        {
            int lx = Math.Clamp((int)MathF.Floor(k.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2), 0, dfThermo.SizeX - 1);
            int ly = Math.Clamp((int)MathF.Floor(k.Position.Y - _thermoGridAnchorWorld.Y) + 1, 0, dfThermo.SizeY - 1);
            int lz = Math.Clamp((int)MathF.Floor(k.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2), 0, dfThermo.SizeZ - 1);
            if (dfThermo.InBounds(lx, ly, lz))
            {
                ref DfThermalCell cell = ref dfThermo.GetCell(lx, ly, lz);
                float kilnExteriorK = Math.Clamp(k.AmbientTempK + ((k.DomeTempK - k.AmbientTempK) * 0.28f), 240.0f, 1320.0f);
                float targetUrist = UnifiedCellState.KelvinToUrist(kilnExteriorK);
                cell.TemperatureUrist += (targetUrist - cell.TemperatureUrist) * 0.20f;
            }
        }

        if (unifiedField != null && (microTickIndex % 6UL) == 0UL && k.DomeTempK > k.AmbientTempK + 40.0f)
        {
            int bx = (int)MathF.Floor(k.Position.X);
            int by = (int)MathF.Floor(k.Position.Y);
            int bz = (int)MathF.Floor(k.Position.Z);
            unifiedField.AddThermalEnthalpy(bx, by + 1, bz, Math.Clamp((k.DomeTempK - k.AmbientTempK) * 6.5f, 100.0f, 9500.0f));
        }

        if (fluxBus != null && (microTickIndex % 20UL) == 0UL && k.IsSlagTapping != 0)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                k.Position + new Vector3(1.0f, 0.4f, 0.3f),
                Math.Clamp(k.SlagFlowKgPerSec * 3.5f, 0.4f, 9.0f),
                10.0f,
                microTickIndex,
                CausalFluxKind.Thermal,
                FluxSourcePillarId));
        }
    }

    private void StepActivePlumes(float dt)
    {
        for (int i = 0; i < _plumes.Length; i++)
        {
            ref AetherKilnConvectionPlumeNode p = ref _plumes[i];
            if (p.IsActive == 0) continue;

            p.AgeSec += dt;
            if (p.AgeSec >= p.MaxLifeSec)
            {
                p.IsActive = 0;
                continue;
            }

            float life01 = p.AgeSec / MathF.Max(0.1f, p.MaxLifeSec);
            p.Apex = new Vector3(
                p.Apex.X,
                p.Apex.Y + (p.UpdraftVelocityMps * dt * (1.0f - (0.30f * life01))),
                p.Apex.Z);
            p.RadiusMeters += (0.36f + (0.24f * p.HeatIntensity01)) * dt;
            p.EmberDensity01 *= MathF.Exp(-0.82f * dt);
            p.PlumeTempK += (AmbientCavernTempK - p.PlumeTempK) * (0.60f * dt);
        }
    }

    private void StepActiveSlagStreams(float dt)
    {
        for (int i = 0; i < _slagStreams.Length; i++)
        {
            ref AetherKilnSlagStreamNode s = ref _slagStreams[i];
            if (s.IsActive == 0) continue;

            s.AgeSec += dt;
            if (s.AgeSec >= s.MaxLifeSec)
            {
                s.IsActive = 0;
                continue;
            }

            if (s.IsSolidifiedBead == 0)
            {
                s.Velocity = new Vector3(
                    s.Velocity.X * (1.0f - (0.9f * dt)),
                    s.Velocity.Y - (GravityMps2 * dt),
                    s.Velocity.Z * (1.0f - (0.9f * dt)));
                Vector3 next = s.Position + (s.Velocity * dt);
                float catchFloorY = MathF.Floor(s.Position.Y) + 0.08f;
                if (s.AgeSec > 0.24f && s.Velocity.Y < 0.0f && next.Y <= catchFloorY)
                {
                    next.Y = catchFloorY;
                    s.Velocity = Vector3.Zero;
                    s.IsSolidifiedBead = 1;
                }
                s.Position = next;
            }

            s.TempK = MathF.Max(AmbientCavernTempK, s.TempK - ((s.IsSolidifiedBead != 0 ? 410.0f : 185.0f) * dt));
            s.Vitrification01 = Math.Clamp(1.0f - ((s.TempK - 720.0f) / 760.0f), 0.0f, 1.0f);
        }
    }

    private void StepActiveAnnealWaves(float dt)
    {
        for (int i = 0; i < _annealWaves.Length; i++)
        {
            ref AetherKilnAnnealWaveNode w = ref _annealWaves[i];
            if (w.IsActive == 0) continue;

            w.AgeSec += dt;
            if (w.AgeSec >= w.MaxLifeSec)
            {
                w.IsActive = 0;
                continue;
            }

            w.RadiusMeters += w.ExpansionSpeedMps * dt;
            w.Amplitude01 *= MathF.Exp(-1.65f * dt);
        }
    }

    private void SpawnConvectionPlume(
        uint kilnId,
        Vector3 origin,
        float updraftMps,
        float emberDensity01,
        float heatIntensity01,
        float tempK,
        bool isAnnealBurst)
    {
        int slot = _plumeCursor;
        _plumeCursor = (_plumeCursor + 1) % MaxConvectionPlumes;
        _plumes[slot] = new AetherKilnConvectionPlumeNode
        {
            SourceKilnId = kilnId,
            Origin = origin,
            Apex = origin + new Vector3(0.0f, 0.55f, 0.0f),
            RadiusMeters = isAnnealBurst ? 0.62f : 0.34f,
            UpdraftVelocityMps = Math.Clamp(updraftMps, 0.8f, 7.5f),
            EmberDensity01 = Math.Clamp(emberDensity01, 0.1f, 1.0f),
            HeatIntensity01 = Math.Clamp(heatIntensity01, 0.05f, 1.0f),
            PlumeTempK = tempK,
            AgeSec = 0.0f,
            MaxLifeSec = isAnnealBurst ? 2.1f : 2.5f,
            IsAnnealSteamBurst = isAnnealBurst ? (byte)1 : (byte)0,
            IsActive = 1
        };
    }

    private void SpawnSlagStreamNode(
        uint kilnId,
        Vector3 spoutPos,
        float massKg,
        float tempK,
        ulong microTickIndex)
    {
        uint hash = (uint)(microTickIndex * 747796405UL + (ulong)(kilnId * 2891336453U));
        float jitterX = (((hash & 255U) / 255.0f) - 0.5f) * 0.25f;
        float jitterZ = ((((hash >> 8) & 255U) / 255.0f) - 0.5f) * 0.25f;

        int slot = _slagCursor;
        _slagCursor = (_slagCursor + 1) % MaxSlagStreams;
        _slagStreams[slot] = new AetherKilnSlagStreamNode
        {
            SourceKilnId = kilnId,
            Position = spoutPos,
            Velocity = new Vector3(0.65f + jitterX, -0.35f, 0.18f + jitterZ),
            MassKg = Math.Clamp(massKg, 0.05f, 1.5f),
            TempK = tempK,
            Vitrification01 = 0.0f,
            AgeSec = 0.0f,
            MaxLifeSec = 2.4f,
            IsSolidifiedBead = 0,
            IsActive = 1
        };
    }

    private void SpawnAnnealWave(
        uint kilnId,
        Vector3 origin,
        float intensity01,
        float gradientK)
    {
        int slot = _waveCursor;
        _waveCursor = (_waveCursor + 1) % MaxAnnealWaves;
        _annealWaves[slot] = new AetherKilnAnnealWaveNode
        {
            SourceKilnId = kilnId,
            Origin = origin,
            RadiusMeters = 1.10f,
            ExpansionSpeedMps = 4.6f + (3.2f * intensity01),
            Amplitude01 = intensity01,
            PeakTempGradientK = gradientK,
            AgeSec = 0.0f,
            MaxLifeSec = 1.45f,
            IsActive = 1
        };
    }

    private static void ClassifyKilnState(ref AetherKilnRetortNode k)
    {
        if (k.IsFloodedChoked != 0)
        {
            k.OperationalState = AetherKilnRetortState.WaterChoked;
        }
        else if (k.DomeTempK >= SafeRefractoryTempK)
        {
            k.OperationalState = AetherKilnRetortState.DomeOverheat;
        }
        else if (k.AnnealWaveIntensity01 >= 0.35f)
        {
            k.OperationalState = AetherKilnRetortState.AnnealShockWave;
        }
        else if (k.IsSlagTapping != 0)
        {
            k.OperationalState = AetherKilnRetortState.SlagTapping;
        }
        else if (k.CrucibleMeltFraction01 >= 0.50f)
        {
            k.OperationalState = AetherKilnRetortState.QuartzCrucibleMolten;
        }
        else if (k.DraftAirflowKgPerSec >= 0.38f && k.CombustionHeatWatts >= 12000.0f)
        {
            k.OperationalState = AetherKilnRetortState.BellowsStoking;
        }
        else if (k.DomeTempK >= k.AmbientTempK + 45.0f)
        {
            k.OperationalState = AetherKilnRetortState.KindlingDome;
        }
        else
        {
            k.OperationalState = AetherKilnRetortState.Dormant;
        }
    }

    private void PublishSnapshot(ulong microTickIndex)
    {
        int activeCount = 0;
        int moltenCount = 0;
        int tappingCount = 0;
        uint totalBatches = 0u;
        uint totalWaves = 0u;
        float sumDomeK = 0.0f;
        float peakCrucibleK = 0.0f;
        float sumDraftMps = 0.0f;
        float totalSlagKg = 0.0f;
        float totalDistillateKg = 0.0f;
        float totalConvectionW = 0.0f;
        int totalVoxels = 0;

        for (int i = 0; i < _kilnCount; i++)
        {
            ref readonly AetherKilnRetortNode k = ref _kilns[i];
            if (k.IsActive == 0) continue;

            activeCount++;
            if (k.IsCrucibleMolten) moltenCount++;
            if (k.IsSlagTapping != 0) tappingCount++;
            totalBatches += k.CompletedBatchesCount;
            totalWaves += k.AnnealWaveCount;
            sumDomeK += k.DomeTempK;
            if (k.CrucibleTempK > peakCrucibleK) peakCrucibleK = k.CrucibleTempK;
            sumDraftMps += k.ChimneyDraftVelocityMps;
            totalSlagKg += k.TotalSlagTappedKg;
            totalDistillateKg += k.RetortDistillateYieldKg;
            totalConvectionW += k.UpdraftConvectionWatts;
            totalVoxels += k.CoupledVoxelsCount;
        }

        int activePlumes = 0;
        for (int p = 0; p < _plumes.Length; p++)
        {
            if (_plumes[p].IsActive != 0) activePlumes++;
        }

        int activeSlags = 0;
        for (int s = 0; s < _slagStreams.Length; s++)
        {
            if (_slagStreams[s].IsActive != 0) activeSlags++;
        }

        int activeWaves = 0;
        for (int w = 0; w < _annealWaves.Length; w++)
        {
            if (_annealWaves[w].IsActive != 0) activeWaves++;
        }

        _latestFrame = new AetherKilnRetortSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveKilnCount = activeCount,
            MoltenCrucibleCount = moltenCount,
            SlagTappingCount = tappingCount,
            AnnealWaveActiveCount = activeWaves,
            ActivePlumeCount = activePlumes,
            ActiveSlagStreamCount = activeSlags,
            EventCount = _eventCount,
            TotalBatchesCompleted = totalBatches,
            TotalAnnealWaves = totalWaves,
            MeanDomeTempK = activeCount > 0 ? sumDomeK / activeCount : AmbientCavernTempK,
            PeakCrucibleTempK = peakCrucibleK > 0.0f ? peakCrucibleK : AmbientCavernTempK,
            MeanChimneyDraftMps = activeCount > 0 ? sumDraftMps / activeCount : 0.0f,
            TotalSlagTappedKg = totalSlagKg,
            TotalDistillateYieldKg = totalDistillateKg,
            TotalUpdraftConvectionWatts = totalConvectionW,
            CoupledVoxelsStepped = totalVoxels
        };

        AetherKilnRetortSnapshot target = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        CopySnapshotInto(target);
        _snapshotBuffer.Publish(target);
    }

    private void CopySnapshotInto(AetherKilnRetortSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _kilns.AsSpan(0, _kilnCount),
            _plumes,
            _slagStreams,
            _annealWaves,
            _events.AsSpan(0, _eventCount));
    }

    private int FindKilnIndex(uint kilnId)
    {
        for (int i = 0; i < _kilnCount; i++)
        {
            if (_kilns[i].IsActive != 0 && _kilns[i].KilnId == kilnId)
            {
                return i;
            }
        }
        return -1;
    }

    private void EmitEvent(
        ulong microTickIndex,
        uint kilnId,
        Vector3 worldPos,
        float magnitude,
        float tempK,
        AetherKilnRetortEventKind kind)
    {
        _events[_eventWriteCursor] = new AetherKilnRetortEvent
        {
            MicroTickIndex = microTickIndex,
            KilnId = kilnId,
            WorldPosition = worldPos,
            Magnitude = magnitude,
            TempK = tempK,
            Kind = kind,
            Reserved0 = 0,
            Reserved1 = 0
        };
        _eventWriteCursor = (_eventWriteCursor + 1) % MaxEvents;
        if (_eventCount < MaxEvents)
        {
            _eventCount++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeThermalGlow01(float tempK)
    {
        if (tempK <= VisibleGlowStartTempK) return 0.0f;
        return Math.Clamp((tempK - VisibleGlowStartTempK) / (WhiteHeatTempK - VisibleGlowStartTempK), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMeltFraction01(float tempK, float meltPointK)
    {
        float startMeltK = meltPointK - 120.0f;
        float fullMeltK = meltPointK + 140.0f;
        return Math.Clamp((tempK - startMeltK) / MathF.Max(40.0f, fullMeltK - startMeltK), 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMoltenQuartzViscosityPaS(float tempK, float meltPointK)
    {
        float superheat = tempK - meltPointK;
        if (superheat <= -220.0f) return 1.0e6f;
        float tNorm = Math.Clamp((superheat + 220.0f) / 620.0f, 0.0f, 1.0f);
        return Math.Clamp(6800.0f * MathF.Exp(-6.2f * tNorm), 8.5f, 1.0e6f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetQuartzChargeMeltPointK(AetherKilnQuartzCharge charge) => charge switch
    {
        AetherKilnQuartzCharge.RawSilicaSand => 1480.0f,
        AetherKilnQuartzCharge.AetherQuartz => 1420.0f,
        AetherKilnQuartzCharge.ObsidianFrit => 1280.0f,
        AetherKilnQuartzCharge.StarlightCrystal => 1560.0f,
        AetherKilnQuartzCharge.RunicGlaze => 1340.0f,
        _ => 1480.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetQuartzChargeSpecificHeatJPerKgK(AetherKilnQuartzCharge charge) => charge switch
    {
        AetherKilnQuartzCharge.ObsidianFrit => 840.0f,
        AetherKilnQuartzCharge.StarlightCrystal => 980.0f,
        AetherKilnQuartzCharge.RunicGlaze => 790.0f,
        _ => 740.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetQuartzImpurityFactor(AetherKilnQuartzCharge charge) => charge switch
    {
        AetherKilnQuartzCharge.RawSilicaSand => 1.35f,
        AetherKilnQuartzCharge.ObsidianFrit => 1.20f,
        AetherKilnQuartzCharge.RunicGlaze => 1.15f,
        AetherKilnQuartzCharge.StarlightCrystal => 0.72f,
        _ => 0.95f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
