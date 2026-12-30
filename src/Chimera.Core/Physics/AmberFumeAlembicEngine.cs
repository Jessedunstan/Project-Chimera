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
/// Alchemical distillation discipline for an <see cref="AmberFumeAlembicNode"/>.
/// </summary>
public enum AmberAlembicMode : byte
{
    Dormant = 0,
    SimmeringRetort = 1,
    SerpentineCondensing = 2,
    SporeSteeping = 3,
    HearthReliefDraft = 4,
    SealPurging = 5
}

/// <summary>
/// Observed thermodynamic and alchemical distillation state of an <see cref="AmberFumeAlembicNode"/>.
/// </summary>
public enum AmberAlembicOperationalState : byte
{
    Cold = 0,
    WarmingResin = 1,
    BoilingAmberFume = 2,
    CondensingTincture = 3,
    PhialsFull = 4,
    HearthOverheatRelief = 5,
    SealVenting = 6,
    FloodedChoked = 7
}

/// <summary>
/// Amber-resin and cavern spore charge loaded into the boiling retort of an <see cref="AmberFumeAlembicNode"/>.
/// </summary>
public enum AmberResinChargeKind : byte
{
    None = 0,
    PineAmberSap = 1,
    GlowCapSporeResin = 2,
    DeepMyceliumPitch = 3,
    RunicGoldleafBalm = 4,
    ViperMossTallow = 5
}

/// <summary>
/// Unmanaged buoyant amber-vapor &amp; aromatic spore-mist plume record emitted per active alembic.
/// Pure C#, 4-byte packed for zero-GC snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AmberVaporPlumeNode
{
    public uint AlembicId;
    public Vector3 Origin;
    public Vector3 PlumeApex;
    public float VaporTempK;
    public float BuoyancyVelocityMps;
    public float AmberFumeDensity01;
    public float SporeAroma01;
    public float RadiusMeters;
    public byte IsReliefVenting;
    public byte IsActive;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged Amber Fume Alembic, Copper Serpentine Still &amp; Spore-Tincture Condenser state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="AmberFumeAlembicEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AmberFumeAlembicNode
{
    public uint AlembicId;
    public Vector3 Position;
    public float FacingYawRad;

    // Boiling amber-resin retort thermal inertia & vapor head
    public float RetortTempK;
    public float RetortTargetTempK;
    public float RetortThermalMassJPerK;
    public float HearthDraftTempK;
    public float NetHeatFluxWatts;
    public float AmberResinChargeKg;
    public float ResinBoilFraction01;
    public float VaporHeadPressureKPa;

    // Coiled copper serpentine vapor condenser
    public float CondenserCoilFlow01;
    public float CoilTempK;
    public float CoilVerdigris01;
    public float VaporCondensationRateKgPerSec;
    public float CondenserHeatRejectionWatts;

    // Alembic pressure seal & hearth overheating relief
    public float PressureSealIntegrity01;
    public float PressureSealLift01;
    public float HearthOverheatRelief01;
    public float ReliefVentFluxWatts;
    public float TotalVentedVaporKg;

    // Aromatic spore-tincture drip collection
    public float SporeHerbChargeKg;
    public float DripRateMlPerSec;
    public float CollectedTinctureMl;
    public float PhialCapacityMl;
    public int FilledTincturePhials;
    public float TincturePotency01;
    public float CavernAromaStrength01;

    // Cavern vapor-fume buoyancy & voxel coupling
    public float CavernVaporBuoyancyMps;
    public int CoupledVoxelsCount;
    public AmberAlembicMode Mode;
    public AmberAlembicOperationalState OperationalState;
    public AmberResinChargeKind ResinKind;
    public byte HasHearthHeatBelow;
    public byte HasCoolantWaterNearby;
    public byte HasSporeFloraNearby;
    public byte IsVentClear;
    public byte IsActive;

    /// <summary>Boiling amber-resin retort temperature in Celsius.</summary>
    public readonly float RetortTempC => SimulationConstants.KelvinToCelsius(RetortTempK);

    /// <summary>Copper serpentine condenser coil temperature in Celsius.</summary>
    public readonly float CoilTempC => SimulationConstants.KelvinToCelsius(CoilTempK);

    /// <summary>True when amber resin is actively simmering or boiling into vapor fume.</summary>
    public readonly bool IsBoilingResin =>
        IsActive != 0 &&
        AmberResinChargeKg > 0.05f &&
        RetortTempK >= AmberFumeAlembicEngine.AmberBoilThresholdK;

    /// <summary>True when cooled copper serpentine turns are dripping spore-tincture.</summary>
    public readonly bool IsCondensingTincture =>
        IsActive != 0 &&
        DripRateMlPerSec > 0.05f;

    /// <summary>True when the weighted pressure seal is lifted and venting vapor.</summary>
    public readonly bool IsSealVenting =>
        IsActive != 0 &&
        PressureSealLift01 > 0.08f;

    /// <summary>Current phial fill fraction in [0, 1].</summary>
    public readonly float PhialFillFraction01 =>
        PhialCapacityMl > 1.0f ? Math.Clamp(CollectedTinctureMl / PhialCapacityMl, 0.0f, 1.0f) : 0.0f;
}

/// <summary>
/// Unmanaged aggregate frame summary emitted once per 60 Hz micro-tick by <see cref="AmberFumeAlembicEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AmberFumeAlembicSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveAlembicCount;
    public int BoilingAlembicCount;
    public int CondensingAlembicCount;
    public int ReliefVentingCount;
    public int ActivePlumeCount;
    public float MeanRetortTempK;
    public float PeakRetortTempK;
    public float MeanVaporPressureKPa;
    public float TotalCollectedTinctureMl;
    public int TotalFilledPhials;
    public float TotalVentedVaporKg;
    public float TotalHearthReliefWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class AmberFumeAlembicSnapshot
{
    public bool Initialized;
    public AmberFumeAlembicSnapshotFrame Frame;
    public readonly AmberFumeAlembicNode[] Alembics =
        new AmberFumeAlembicNode[AmberFumeAlembicEngine.MaxAlembics];
    public readonly AmberVaporPlumeNode[] VaporPlumes =
        new AmberVaporPlumeNode[AmberFumeAlembicEngine.MaxVaporPlumes];
    public int AlembicCount;
    public int VaporPlumeCount;

    public void CopyFrom(
        in AmberFumeAlembicSnapshotFrame frame,
        ReadOnlySpan<AmberFumeAlembicNode> sourceAlembics,
        ReadOnlySpan<AmberVaporPlumeNode> sourcePlumes)
    {
        Initialized = true;
        Frame = frame;

        int aCount = Math.Min(sourceAlembics.Length, Alembics.Length);
        sourceAlembics.Slice(0, aCount).CopyTo(Alembics);
        AlembicCount = aCount;

        int pCount = Math.Min(sourcePlumes.Length, VaporPlumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(VaporPlumes);
        VaporPlumeCount = pCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Amber Fume Alembics, Copper Serpentine Stills &amp; Spore-Tincture Condensers engine.
/// Models boiling amber-resin retorts, coiled copper serpentine vapor condensers, weighted alembic pressure seals,
/// aromatic spore-tincture drip collection, cavern vapor-fume buoyancy, and hearth overheating relief coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfThermodynamicsEngine"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class AmberFumeAlembicEngine
{
    public const int MaxAlembics = 16;
    public const int MaxVaporPlumes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float AtmosphericPressureKPa = 101.325f;
    public const float ResinSofteningTempK = 355.0f;
    public const float AmberBoilThresholdK = 415.0f;
    public const float OptimalDistillTempK = 465.0f;
    public const float ResinScorchThresholdK = 545.0f;
    public const float MaxRetortTempK = 780.0f;
    public const float DefaultRetortThermalMassJPerK = 6400.0f;
    public const float ReliefPopPressureKPa = 225.0f;
    public const float MaxSealPressureKPa = 360.0f;
    public const float MaxResinChargeKg = 40.0f;
    public const float MaxSporeHerbChargeKg = 16.0f;
    public const float DefaultPhialCapacityMl = 500.0f;

    private const float ResinVaporizationLatentJPerKg = 4.10e5f;
    private const float GravityMps2 = 9.81f;
    private const float AlembicStackHeightM = 2.6f;
    private const byte FluxSourcePillarId = 16;

    private readonly AmberFumeAlembicNode[] _alembics = new AmberFumeAlembicNode[MaxAlembics];
    private readonly AmberVaporPlumeNode[] _vaporPlumes = new AmberVaporPlumeNode[MaxVaporPlumes];
    private int _alembicCount;
    private int _vaporPlumeCount;
    private uint _nextAlembicId = 1u;
    private AmberFumeAlembicSnapshotFrame _latestFrame;

    private readonly AmberFumeAlembicSnapshot _backBufferA = new();
    private readonly AmberFumeAlembicSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<AmberFumeAlembicSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public AmberFumeAlembicEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<AmberFumeAlembicSnapshot>(_backBufferA);
    }

    public int AlembicCount => _alembicCount;
    public int VaporPlumeCount => _vaporPlumeCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly AmberFumeAlembicSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<AmberFumeAlembicNode> Alembics => _alembics.AsSpan(0, _alembicCount);
    public ReadOnlySpan<AmberVaporPlumeNode> VaporPlumes => _vaporPlumes.AsSpan(0, _vaporPlumeCount);
    public DoubleBufferedSnapshot<AmberFumeAlembicSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_alembics, 0, _alembics.Length);
        Array.Clear(_vaporPlumes, 0, _vaporPlumes.Length);
        _alembicCount = 0;
        _vaporPlumeCount = 0;
        _nextAlembicId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<AmberFumeAlembicNode>.Empty,
            ReadOnlySpan<AmberVaporPlumeNode>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<AmberFumeAlembicNode>.Empty,
            ReadOnlySpan<AmberVaporPlumeNode>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterAlembic(
        Vector3 position,
        float facingYawRad = 0.0f,
        float condenserCoilFlow01 = 0.72f,
        AmberResinChargeKind resinKind = AmberResinChargeKind.GlowCapSporeResin,
        float initialRetortTempK = 445.0f,
        float initialResinKg = 18.0f,
        float initialSporeHerbKg = 6.0f,
        AmberAlembicMode mode = AmberAlembicMode.SerpentineCondensing)
    {
        if (!IsFiniteVector(position) || _alembicCount >= MaxAlembics) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeFlow = float.IsFinite(condenserCoilFlow01) ? Math.Clamp(condenserCoilFlow01, 0.0f, 1.0f) : 0.72f;
        float safeTempK = float.IsFinite(initialRetortTempK)
            ? Math.Clamp(initialRetortTempK, AmbientCavernTempK, MaxRetortTempK)
            : 445.0f;
        float safeResin = resinKind == AmberResinChargeKind.None
            ? 0.0f
            : (float.IsFinite(initialResinKg) ? Math.Clamp(initialResinKg, 0.0f, MaxResinChargeKg) : 18.0f);
        float safeSpore = float.IsFinite(initialSporeHerbKg)
            ? Math.Clamp(initialSporeHerbKg, 0.0f, MaxSporeHerbChargeKg)
            : 6.0f;

        uint id = _nextAlembicId++;
        ref AmberFumeAlembicNode node = ref _alembics[_alembicCount++];
        node = new AmberFumeAlembicNode
        {
            AlembicId = id,
            Position = position,
            FacingYawRad = safeYaw,
            RetortTempK = safeTempK,
            RetortTargetTempK = safeTempK,
            RetortThermalMassJPerK = DefaultRetortThermalMassJPerK,
            HearthDraftTempK = MathF.Max(AmbientCavernTempK + 80.0f, safeTempK),
            NetHeatFluxWatts = 0.0f,
            AmberResinChargeKg = safeResin,
            ResinBoilFraction01 = safeTempK >= AmberBoilThresholdK ? 0.35f : 0.0f,
            VaporHeadPressureKPa = AtmosphericPressureKPa,
            CondenserCoilFlow01 = safeFlow,
            CoilTempK = AmbientCavernTempK + 18.0f,
            CoilVerdigris01 = 0.08f,
            VaporCondensationRateKgPerSec = 0.0f,
            CondenserHeatRejectionWatts = 0.0f,
            PressureSealIntegrity01 = 0.94f,
            PressureSealLift01 = 0.0f,
            HearthOverheatRelief01 = 0.0f,
            ReliefVentFluxWatts = 0.0f,
            TotalVentedVaporKg = 0.0f,
            SporeHerbChargeKg = safeSpore,
            DripRateMlPerSec = 0.0f,
            CollectedTinctureMl = 0.0f,
            PhialCapacityMl = DefaultPhialCapacityMl,
            FilledTincturePhials = 0,
            TincturePotency01 = GetBaseResinPotency(resinKind),
            CavernAromaStrength01 = 0.0f,
            CavernVaporBuoyancyMps = 0.0f,
            CoupledVoxelsCount = 0,
            Mode = mode,
            OperationalState = safeTempK >= AmberBoilThresholdK
                ? AmberAlembicOperationalState.BoilingAmberFume
                : AmberAlembicOperationalState.WarmingResin,
            ResinKind = resinKind,
            HasHearthHeatBelow = 0,
            HasCoolantWaterNearby = 0,
            HasSporeFloraNearby = 0,
            IsVentClear = 1,
            IsActive = 1
        };

        return id;
    }

    public bool TryGetAlembic(uint alembicId, out AmberFumeAlembicNode alembic)
    {
        for (int i = 0; i < _alembicCount; i++)
        {
            if (_alembics[i].IsActive != 0 && _alembics[i].AlembicId == alembicId)
            {
                alembic = _alembics[i];
                return true;
            }
        }

        alembic = default;
        return false;
    }

    public bool LoadAmberResinCharge(
        uint alembicId,
        AmberResinChargeKind resinKind,
        float resinMassKg,
        float sporeHerbKg = 4.0f)
    {
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return false;

        float safeResin = float.IsFinite(resinMassKg) ? Math.Clamp(resinMassKg, 0.0f, MaxResinChargeKg) : 12.0f;
        float safeSpore = float.IsFinite(sporeHerbKg) ? Math.Clamp(sporeHerbKg, 0.0f, MaxSporeHerbChargeKg) : 0.0f;

        ref AmberFumeAlembicNode a = ref _alembics[idx];
        a.ResinKind = resinKind;
        a.AmberResinChargeKg = resinKind == AmberResinChargeKind.None
            ? 0.0f
            : Math.Clamp(a.AmberResinChargeKg + safeResin, 0.0f, MaxResinChargeKg);
        a.SporeHerbChargeKg = Math.Clamp(a.SporeHerbChargeKg + safeSpore, 0.0f, MaxSporeHerbChargeKg);
        a.TincturePotency01 = MathF.Max(a.TincturePotency01, GetBaseResinPotency(resinKind));
        if (resinKind != AmberResinChargeKind.None && a.Mode == AmberAlembicMode.Dormant)
        {
            a.Mode = AmberAlembicMode.SerpentineCondensing;
        }
        return true;
    }

    public bool SetCondenserCoilFlow(uint alembicId, float flow01)
    {
        if (!float.IsFinite(flow01)) return false;
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return false;

        _alembics[idx].CondenserCoilFlow01 = Math.Clamp(flow01, 0.0f, 1.0f);
        return true;
    }

    public bool VentPressureSeal(uint alembicId, float ventIntensity01 = 1.0f)
    {
        if (!float.IsFinite(ventIntensity01)) return false;
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return false;

        ref AmberFumeAlembicNode a = ref _alembics[idx];
        float lift = Math.Clamp(ventIntensity01, 0.2f, 1.0f);
        a.PressureSealLift01 = MathF.Max(a.PressureSealLift01, lift);
        a.Mode = AmberAlembicMode.SealPurging;
        return true;
    }

    public int CollectTincturePhials(uint alembicId)
    {
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return 0;

        ref AmberFumeAlembicNode a = ref _alembics[idx];
        int collected = a.FilledTincturePhials;
        if (a.CollectedTinctureMl >= 50.0f && collected == 0)
        {
            collected = 1;
            a.CollectedTinctureMl = 0.0f;
        }
        else
        {
            a.FilledTincturePhials = 0;
        }
        return collected;
    }

    public bool ScourVerdigrisCoil(uint alembicId)
    {
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return false;

        _alembics[idx].CoilVerdigris01 = MathF.Max(0.0f, _alembics[idx].CoilVerdigris01 - 0.85f);
        return true;
    }

    public bool SetAlembicMode(uint alembicId, AmberAlembicMode mode)
    {
        int idx = FindAlembicIndex(alembicId);
        if (idx < 0) return false;

        _alembics[idx].Mode = mode;
        return true;
    }

    public void UpdateSimulation(
        ulong tickIndex,
        float deltaTime,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null)
    {
        // Law I: fixed 60Hz deterministic tick cadence regardless of caller frame jitter
        _ = float.IsFinite(deltaTime) ? deltaTime : FixedDeltaTime;
        Step(tickIndex, voxelWorld, unifiedField, dfThermo, fluxBus);
    }

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        UnifiedPotentialField? unifiedField = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        dfThermo ??= _dfThermo;

        Span<AmberFumeAlembicNode> alembics = _alembics.AsSpan(0, _alembicCount);
        _vaporPlumeCount = 0;

        int boilingCount = 0;
        int condensingCount = 0;
        int reliefVentingCount = 0;
        float sumTempK = 0.0f;
        float peakTempK = AmbientCavernTempK;
        float sumPressureKPa = 0.0f;
        float totalTinctureMl = 0.0f;
        int totalPhials = 0;
        float totalVentedKg = 0.0f;
        float totalReliefW = 0.0f;
        int totalCoupledVoxels = 0;

        for (int i = 0; i < alembics.Length; i++)
        {
            ref AmberFumeAlembicNode alembic = ref alembics[i];
            if (alembic.IsActive == 0) continue;

            alembic.CoupledVoxelsCount = 0;
            bool hearthHotBelow = false;
            bool coolantWaterNear = false;
            bool sporeFloraNear = false;
            bool waterFlooded = false;
            bool ventClear = true;
            float hearthSamplePeakK = AmbientCavernTempK;
            float hearthSampleSumK = 0.0f;
            float hearthSampleWeight = 0.0f;

            int bx = (int)MathF.Floor(alembic.Position.X);
            int by = (int)MathF.Floor(alembic.Position.Y);
            int bz = (int)MathF.Floor(alembic.Position.Z);

            // 1. VoxelWorld hearth, coolant water, spore flora & chimney vent coupling
            if (voxelWorld != null)
            {
                Voxel under = voxelWorld.GetVoxel(bx, by - 1, bz);
                alembic.CoupledVoxelsCount++;
                SampleVoxelMaterialCoupling(
                    in under,
                    isDirectUnder: true,
                    ref hearthHotBelow,
                    ref coolantWaterNear,
                    ref sporeFloraNear,
                    ref waterFlooded,
                    ref hearthSamplePeakK,
                    ref hearthSampleSumK,
                    ref hearthSampleWeight);

                uint slotMix = (uint)(microTickIndex + (ulong)(alembic.AlembicId * 11U));
                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset((int)((slotMix + (uint)s) & 7U), 1, out int ox, out int oz);
                    Voxel around = voxelWorld.GetVoxel(bx + ox, by, bz + oz);
                    alembic.CoupledVoxelsCount++;
                    SampleVoxelMaterialCoupling(
                        in around,
                        isDirectUnder: false,
                        ref hearthHotBelow,
                        ref coolantWaterNear,
                        ref sporeFloraNear,
                        ref waterFlooded,
                        ref hearthSamplePeakK,
                        ref hearthSampleSumK,
                        ref hearthSampleWeight);
                }

                // Overhead chimney & vapor vent clearance
                int solidCaps = 0;
                for (int vy = 2; vy <= 4; vy++)
                {
                    Voxel vv = voxelWorld.GetVoxel(bx, by + vy, bz);
                    alembic.CoupledVoxelsCount++;
                    if (vv.IsSolid) solidCaps++;
                }
                ventClear = solidCaps < 2;
            }

            // 2. UnifiedPotentialField & CausalFluxBus environmental sampling
            if (unifiedField != null && unifiedField.TryGetCell(bx, by - 1, bz, out UnifiedCellState uHearth))
            {
                alembic.CoupledVoxelsCount++;
                if (float.IsFinite(uHearth.TemperatureKelvin))
                {
                    float uk = Math.Clamp(uHearth.TemperatureKelvin, 240.0f, MaxRetortTempK);
                    if (uk >= AmberBoilThresholdK) hearthHotBelow = true;
                    if (uk > hearthSamplePeakK) hearthSamplePeakK = uk;
                    hearthSampleSumK += uk;
                    hearthSampleWeight += 1.0f;
                }
                if (float.IsFinite(uHearth.WaterMassKg) && uHearth.WaterMassKg > 650.0f)
                {
                    waterFlooded = true;
                }
                else if (float.IsFinite(uHearth.WaterMassKg) && uHearth.WaterMassKg > 15.0f)
                {
                    coolantWaterNear = true;
                }
            }

            float fluxHeatBoostK = 0.0f;
            float fluxHydroPressure = 0.0f;
            float fluxSporeVitality = 0.0f;
            if (fluxBus != null)
            {
                float tFlux = fluxBus.Sample(alembic.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(tFlux) && tFlux > 0.0f)
                {
                    fluxHeatBoostK = MathF.Min(165.0f, tFlux * 22.0f);
                }

                float hFlux = fluxBus.Sample(alembic.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hFlux) && hFlux > 0.0f)
                {
                    fluxHydroPressure = hFlux;
                }

                float bFlux = fluxBus.Sample(alembic.Position, CausalFluxKind.BioElectricSomatic, microTickIndex);
                if (float.IsFinite(bFlux) && bFlux > 0.0f)
                {
                    fluxSporeVitality = MathF.Min(1.0f, bFlux * 0.15f);
                }
            }

            alembic.HasHearthHeatBelow = hearthHotBelow ? (byte)1 : (byte)0;
            alembic.HasCoolantWaterNearby = coolantWaterNear ? (byte)1 : (byte)0;
            alembic.HasSporeFloraNearby = sporeFloraNear ? (byte)1 : (byte)0;
            alembic.IsVentClear = ventClear ? (byte)1 : (byte)0;

            if (sporeFloraNear && alembic.SporeHerbChargeKg < MaxSporeHerbChargeKg && (microTickIndex % 30UL) == 0UL)
            {
                alembic.SporeHerbChargeKg = MathF.Min(MaxSporeHerbChargeKg, alembic.SporeHerbChargeKg + 0.02f);
            }

            // 3. Hearth heating & automatic hearth overheating relief baffle
            float simmerBaselineK = alembic.Mode == AmberAlembicMode.Dormant ? AmbientCavernTempK : 485.0f;
            float meanHearthK = hearthSampleWeight > 0.0f ? (hearthSampleSumK / hearthSampleWeight) : simmerBaselineK;
            float rawDraftK = MathF.Max(simmerBaselineK, MathF.Max(meanHearthK, hearthSamplePeakK * 0.78f)) + fluxHeatBoostK;
            float targetHearthK = Math.Clamp(rawDraftK, AmbientCavernTempK, MaxRetortTempK);
            alembic.HearthDraftTempK += (targetHearthK - alembic.HearthDraftTempK) * 0.16f;

            // Relief baffle opens smoothly if retort approaches amber-resin scorch threshold or mode is HearthReliefDraft
            float overheatExcess01 = Math.Clamp((alembic.RetortTempK - (ResinScorchThresholdK - 45.0f)) / 95.0f, 0.0f, 1.0f);
            float pressureAssist01 = Math.Clamp((alembic.VaporHeadPressureKPa - ReliefPopPressureKPa) / 110.0f, 0.0f, 1.0f);
            float targetRelief01 = alembic.Mode == AmberAlembicMode.HearthReliefDraft
                ? MathF.Max(0.75f, overheatExcess01)
                : Math.Clamp(overheatExcess01 * 0.85f + pressureAssist01 * 0.35f, 0.0f, 1.0f);
            alembic.HearthOverheatRelief01 += (targetRelief01 - alembic.HearthOverheatRelief01) * (3.2f * FixedDeltaTime);

            float hearthCouplingW = (alembic.Mode == AmberAlembicMode.Dormant || waterFlooded)
                ? 0.0f
                : MathF.Max(0.0f, (alembic.HearthDraftTempK - alembic.RetortTempK) * (72.0f + (alembic.HasHearthHeatBelow != 0 ? 48.0f : 16.0f)));
            float reliefBypassFraction = 0.72f * alembic.HearthOverheatRelief01;
            float deliveredHearthW = hearthCouplingW * (1.0f - reliefBypassFraction);
            alembic.ReliefVentFluxWatts = (hearthCouplingW * reliefBypassFraction) +
                                          (MathF.Max(0.0f, alembic.RetortTempK - OptimalDistillTempK) * 32.0f * alembic.HearthOverheatRelief01);

            float ambientRetortLossW = (alembic.RetortTempK - AmbientCavernTempK) * (18.0f + (waterFlooded ? 280.0f : 0.0f));

            // 4. Boiling amber-resin retort & vapor head pressure
            float boilWindow01 = (alembic.AmberResinChargeKg > 0.02f && alembic.Mode != AmberAlembicMode.Dormant && !waterFlooded)
                ? Math.Clamp((alembic.RetortTempK - ResinSofteningTempK) / (OptimalDistillTempK - ResinSofteningTempK + 20.0f), 0.0f, 1.25f)
                : 0.0f;
            alembic.ResinBoilFraction01 += (Math.Clamp(boilWindow01, 0.0f, 1.0f) - alembic.ResinBoilFraction01) * (2.4f * FixedDeltaTime);

            float boilTempExcessK = MathF.Max(0.0f, alembic.RetortTempK - AmberBoilThresholdK);
            float vaporGenerationKgPerSec = (alembic.AmberResinChargeKg > 0.02f && alembic.Mode != AmberAlembicMode.Dormant && !waterFlooded)
                ? MathF.Min(alembic.AmberResinChargeKg / FixedDeltaTime, 0.004f + (0.028f * Math.Clamp(boilTempExcessK / 85.0f, 0.0f, 1.5f)))
                : 0.0f;
            float vaporizationCoolingW = vaporGenerationKgPerSec * ResinVaporizationLatentJPerKg * 0.28f;

            // 5. Coiled copper serpentine vapor condenser & spore-tincture drip collection
            float effectiveFlow01 = Math.Clamp(
                alembic.CondenserCoilFlow01 * (alembic.HasCoolantWaterNearby != 0 ? 1.22f : 1.0f),
                0.05f,
                1.25f);
            float verdigrisPenalty = 1.0f - (0.58f * alembic.CoilVerdigris01);
            float coolantTargetK = alembic.HasCoolantWaterNearby != 0 ? AmbientCavernTempK - 4.0f : AmbientCavernTempK + 12.0f;
            float vaporHeatLoadK = alembic.IsBoilingResin ? MathF.Max(0.0f, alembic.RetortTempK - coolantTargetK) * 0.22f : 0.0f;
            float targetCoilK = Math.Clamp(coolantTargetK + (vaporHeatLoadK / MathF.Max(0.25f, effectiveFlow01 * verdigrisPenalty)), AmbientCavernTempK - 6.0f, MaxRetortTempK);
            alembic.CoilTempK += (targetCoilK - alembic.CoilTempK) * (1.8f * FixedDeltaTime);

            float condenserDeltaK = MathF.Max(0.0f, alembic.RetortTempK - alembic.CoilTempK);
            float condensationEfficiency = Math.Clamp((condenserDeltaK / 140.0f) * effectiveFlow01 * verdigrisPenalty, 0.0f, 1.1f);
            float condensedKgPerSec = vaporGenerationKgPerSec * Math.Clamp(condensationEfficiency * (1.0f - 0.55f * alembic.PressureSealLift01), 0.0f, 0.96f);
            alembic.VaporCondensationRateKgPerSec = condensedKgPerSec;
            alembic.CondenserHeatRejectionWatts = (condensedKgPerSec * ResinVaporizationLatentJPerKg * 0.55f) + (condenserDeltaK * effectiveFlow01 * 18.0f);

            // Slowly accumulate verdigris patina when warm copper coil meets acidic amber-spore vapor
            if (condensedKgPerSec > 0.001f)
            {
                alembic.CoilVerdigris01 = Math.Clamp(alembic.CoilVerdigris01 + (0.0028f * FixedDeltaTime), 0.0f, 0.85f);
            }

            // Consume amber resin & aromatic spore herbs proportionally to vapor yield
            float consumedResinKg = vaporGenerationKgPerSec * FixedDeltaTime * 0.45f;
            alembic.AmberResinChargeKg = MathF.Max(0.0f, alembic.AmberResinChargeKg - consumedResinKg);

            float steepFactor = alembic.SporeHerbChargeKg > 0.02f
                ? Math.Clamp(0.45f + (alembic.SporeHerbChargeKg / MaxSporeHerbChargeKg) * 0.55f + (alembic.Mode == AmberAlembicMode.SporeSteeping ? 0.25f : 0.0f), 0.15f, 1.2f)
                : 0.25f;
            if (alembic.SporeHerbChargeKg > 0.01f && condensedKgPerSec > 0.0005f)
            {
                alembic.SporeHerbChargeKg = MathF.Max(0.0f, alembic.SporeHerbChargeKg - (condensedKgPerSec * 0.22f * FixedDeltaTime));
            }

            float scorchPenalty = alembic.RetortTempK > ResinScorchThresholdK
                ? Math.Clamp((alembic.RetortTempK - ResinScorchThresholdK) / 140.0f, 0.0f, 0.65f)
                : 0.0f;
            alembic.TincturePotency01 = Math.Clamp(
                (GetBaseResinPotency(alembic.ResinKind) * steepFactor * (1.0f - scorchPenalty)) + fluxSporeVitality * 0.15f,
                0.05f,
                1.0f);

            // 1 kg condensed aromatic resin-spore distillate yields ~1050 mL tincture
            alembic.DripRateMlPerSec = condensedKgPerSec * 1050.0f;
            if (alembic.DripRateMlPerSec > 0.01f)
            {
                alembic.CollectedTinctureMl += alembic.DripRateMlPerSec * FixedDeltaTime;
                while (alembic.CollectedTinctureMl >= alembic.PhialCapacityMl)
                {
                    alembic.CollectedTinctureMl -= alembic.PhialCapacityMl;
                    alembic.FilledTincturePhials++;
                }
            }

            // 6. Alembic pressure seal & cavern vapor-fume buoyancy
            float uncondensedVaporKgPerSec = MathF.Max(0.0f, vaporGenerationKgPerSec - condensedKgPerSec);
            float pressureBuildKPa = (uncondensedVaporKgPerSec * 1450.0f) + (boilTempExcessK * 0.42f);
            float sealVentDrainKPa = alembic.PressureSealLift01 * 210.0f * (alembic.IsVentClear != 0 ? 1.0f : 0.42f);
            float targetPressureKPa = Math.Clamp(
                AtmosphericPressureKPa + pressureBuildKPa - (sealVentDrainKPa * 0.55f),
                AtmosphericPressureKPa,
                MaxSealPressureKPa);
            alembic.VaporHeadPressureKPa += (targetPressureKPa - alembic.VaporHeadPressureKPa) * (2.6f * FixedDeltaTime);

            if (alembic.Mode == AmberAlembicMode.SealPurging)
            {
                alembic.PressureSealLift01 = Math.Clamp(alembic.PressureSealLift01 + (1.4f * FixedDeltaTime), 0.0f, 1.0f);
                if (alembic.VaporHeadPressureKPa <= AtmosphericPressureKPa + 18.0f)
                {
                    alembic.Mode = AmberAlembicMode.SerpentineCondensing;
                }
            }
            else if (alembic.VaporHeadPressureKPa >= ReliefPopPressureKPa)
            {
                float popTarget = Math.Clamp((alembic.VaporHeadPressureKPa - ReliefPopPressureKPa) / 95.0f, 0.15f, 1.0f);
                alembic.PressureSealLift01 = MathF.Max(alembic.PressureSealLift01, popTarget);
            }
            else
            {
                alembic.PressureSealLift01 = MathF.Max(0.0f, alembic.PressureSealLift01 - (0.65f * FixedDeltaTime));
            }

            float ventedVaporKgPerSec = (uncondensedVaporKgPerSec * (0.25f + 0.75f * alembic.PressureSealLift01)) +
                                        (alembic.PressureSealLift01 * 0.018f);
            alembic.TotalVentedVaporKg += ventedVaporKgPerSec * FixedDeltaTime;
            alembic.CavernAromaStrength01 = Math.Clamp(
                (ventedVaporKgPerSec * 28.0f) + (alembic.DripRateMlPerSec * 0.025f) * alembic.TincturePotency01,
                0.0f,
                1.0f);

            // Retort thermal ODE integration
            float netRetortHeatW = deliveredHearthW - ambientRetortLossW - vaporizationCoolingW - (alembic.PressureSealLift01 * 185.0f);
            alembic.NetHeatFluxWatts = netRetortHeatW;
            float thermalMass = MathF.Max(1500.0f, alembic.RetortThermalMassJPerK);
            alembic.RetortTempK = Math.Clamp(
                alembic.RetortTempK + ((netRetortHeatW * FixedDeltaTime) / thermalMass),
                AmbientCavernTempK,
                MaxRetortTempK);
            alembic.RetortTargetTempK = Math.Clamp(
                alembic.HearthDraftTempK * (1.0f - 0.35f * alembic.HearthOverheatRelief01),
                AmbientCavernTempK,
                MaxRetortTempK);

            // Cavern vapor-fume buoyancy updraft speed
            float deltaTVapor = MathF.Max(0.0f, alembic.RetortTempK - AmbientCavernTempK);
            float buoyantMps = MathF.Sqrt((2.0f * GravityMps2 * AlembicStackHeightM * deltaTVapor) / MathF.Max(AmbientCavernTempK, alembic.RetortTempK));
            float ventJetMps = alembic.PressureSealLift01 * 4.2f + alembic.HearthOverheatRelief01 * 2.1f;
            float ventClearFactor = alembic.IsVentClear != 0 ? 1.0f : 0.35f;
            alembic.CavernVaporBuoyancyMps = (waterFlooded || (ventedVaporKgPerSec < 0.0005f && alembic.ReliefVentFluxWatts < 80.0f))
                ? 0.0f
                : Math.Clamp((buoyantMps + ventJetMps) * ventClearFactor, 0.0f, 12.0f);

            // 7. Push cavern vapor-fume buoyancy, aromatic spore-tincture drips & hearth relief to UnifiedPotentialField, DfThermodynamicsEngine & CausalFluxBus
            if (unifiedField != null)
            {
                float reliefDeltaJ = (alembic.ReliefVentFluxWatts + alembic.CondenserHeatRejectionWatts * 0.4f) * FixedDeltaTime * 0.30f;
                if (reliefDeltaJ > 0.5f)
                {
                    unifiedField.AddThermalEnthalpy(bx, by + 2, bz, reliefDeltaJ);
                }

                float vaporSteamKg = ventedVaporKgPerSec * FixedDeltaTime;
                if (vaporSteamKg > 0.0001f)
                {
                    unifiedField.AddFluidMass(bx, by + 2, bz, deltaWaterKg: 0.0f, deltaSiltKg: 0.0f, deltaSteamKg: vaporSteamKg);
                }

                if (alembic.CavernAromaStrength01 > 0.05f)
                {
                    unifiedField.AddTrophicBiomass(bx, by + 1, bz, alembic.CavernAromaStrength01 * 0.008f);
                }
            }

            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = (int)MathF.Floor(alembic.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2);
                int ly = (int)MathF.Floor(alembic.Position.Y - _thermoGridAnchorWorld.Y) + 2;
                int lz = (int)MathF.Floor(alembic.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2);
                lx = Math.Clamp(lx, 0, dfThermo.SizeX - 1);
                ly = Math.Clamp(ly, 0, dfThermo.SizeY - 1);
                lz = Math.Clamp(lz, 0, dfThermo.SizeZ - 1);

                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float localPlumeK = Math.Clamp(
                        AmbientCavernTempK + ((alembic.RetortTempK - AmbientCavernTempK) * (0.28f + 0.24f * alembic.HearthOverheatRelief01)),
                        AmbientCavernTempK,
                        MaxRetortTempK);
                    float targetUrist = UnifiedCellState.KelvinToUrist(localPlumeK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.18f;
                }
            }

            if (fluxBus != null && ((microTickIndex % 10UL) == 0UL || (alembic.IsSealVenting && (microTickIndex % 5UL) == 0UL)))
            {
                if (alembic.ReliefVentFluxWatts > 120.0f || alembic.CondenserHeatRejectionWatts > 180.0f)
                {
                    float thermalMag = Math.Clamp((alembic.ReliefVentFluxWatts + alembic.CondenserHeatRejectionWatts) / 9000.0f, 0.15f, 8.5f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        alembic.Position + new Vector3(0.0f, 2.3f, 0.0f),
                        thermalMag,
                        12.0f + (8.0f * alembic.HearthOverheatRelief01),
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        FluxSourcePillarId));
                }

                if (alembic.CavernAromaStrength01 > 0.12f)
                {
                    float aromaMag = Math.Clamp(alembic.CavernAromaStrength01 * 4.8f, 0.2f, 6.5f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        alembic.Position + new Vector3(0.0f, 1.8f, 0.0f),
                        aromaMag,
                        14.0f + (10.0f * alembic.CavernAromaStrength01),
                        microTickIndex,
                        CausalFluxKind.BioElectricSomatic,
                        FluxSourcePillarId));
                }
            }

            // 8. Classify operational state
            if (waterFlooded || fluxHydroPressure > 10.0f)
            {
                alembic.OperationalState = AmberAlembicOperationalState.FloodedChoked;
            }
            else if (alembic.IsSealVenting)
            {
                alembic.OperationalState = AmberAlembicOperationalState.SealVenting;
            }
            else if (alembic.HearthOverheatRelief01 >= 0.45f)
            {
                alembic.OperationalState = AmberAlembicOperationalState.HearthOverheatRelief;
            }
            else if (alembic.FilledTincturePhials >= 6 && alembic.PhialFillFraction01 >= 0.85f)
            {
                alembic.OperationalState = AmberAlembicOperationalState.PhialsFull;
            }
            else if (alembic.IsCondensingTincture)
            {
                alembic.OperationalState = AmberAlembicOperationalState.CondensingTincture;
            }
            else if (alembic.IsBoilingResin)
            {
                alembic.OperationalState = AmberAlembicOperationalState.BoilingAmberFume;
            }
            else if (alembic.RetortTempK > AmbientCavernTempK + 22.0f && alembic.Mode != AmberAlembicMode.Dormant)
            {
                alembic.OperationalState = AmberAlembicOperationalState.WarmingResin;
            }
            else
            {
                alembic.OperationalState = AmberAlembicOperationalState.Cold;
            }

            // 9. Emit buoyant amber-vapor & aromatic spore-mist plume
            if (_vaporPlumeCount < MaxVaporPlumes &&
                (alembic.CavernVaporBuoyancyMps > 0.2f || alembic.IsSealVenting || alembic.HearthOverheatRelief01 > 0.2f))
            {
                float plumeHeight = 1.8f + (2.8f * Math.Clamp(alembic.CavernVaporBuoyancyMps / 8.0f, 0.0f, 1.0f)) + (1.2f * alembic.PressureSealLift01);
                Vector3 plumeOrigin = alembic.Position + new Vector3(0.0f, 2.35f, 0.0f);
                Vector3 plumeApex = plumeOrigin + new Vector3(0.0f, plumeHeight, 0.0f);
                float fumeDens = Math.Clamp((alembic.ResinBoilFraction01 * 0.55f) + (alembic.PressureSealLift01 * 0.55f), 0.0f, 1.0f);

                _vaporPlumes[_vaporPlumeCount++] = new AmberVaporPlumeNode
                {
                    AlembicId = alembic.AlembicId,
                    Origin = plumeOrigin,
                    PlumeApex = plumeApex,
                    VaporTempK = Math.Clamp(AmbientCavernTempK + ((alembic.RetortTempK - AmbientCavernTempK) * 0.55f), AmbientCavernTempK, MaxRetortTempK),
                    BuoyancyVelocityMps = alembic.CavernVaporBuoyancyMps,
                    AmberFumeDensity01 = fumeDens,
                    SporeAroma01 = alembic.CavernAromaStrength01,
                    RadiusMeters = 0.26f + (0.28f * fumeDens) + (0.16f * alembic.HearthOverheatRelief01),
                    IsReliefVenting = (alembic.IsSealVenting || alembic.HearthOverheatRelief01 > 0.4f) ? (byte)1 : (byte)0,
                    IsActive = 1,
                    Reserved = 0
                };
            }

            // Aggregate telemetry
            if (alembic.IsBoilingResin) boilingCount++;
            if (alembic.IsCondensingTincture) condensingCount++;
            if (alembic.IsSealVenting || alembic.HearthOverheatRelief01 > 0.4f) reliefVentingCount++;

            sumTempK += alembic.RetortTempK;
            if (alembic.RetortTempK > peakTempK) peakTempK = alembic.RetortTempK;
            sumPressureKPa += alembic.VaporHeadPressureKPa;
            totalTinctureMl += alembic.CollectedTinctureMl + (alembic.FilledTincturePhials * alembic.PhialCapacityMl);
            totalPhials += alembic.FilledTincturePhials;
            totalVentedKg += alembic.TotalVentedVaporKg;
            totalReliefW += alembic.ReliefVentFluxWatts;
            totalCoupledVoxels += alembic.CoupledVoxelsCount;
        }

        int activeCount = 0;
        for (int i = 0; i < alembics.Length; i++)
        {
            if (alembics[i].IsActive != 0) activeCount++;
        }

        _latestFrame = new AmberFumeAlembicSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveAlembicCount = activeCount,
            BoilingAlembicCount = boilingCount,
            CondensingAlembicCount = condensingCount,
            ReliefVentingCount = reliefVentingCount,
            ActivePlumeCount = _vaporPlumeCount,
            MeanRetortTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            PeakRetortTempK = peakTempK,
            MeanVaporPressureKPa = activeCount > 0 ? sumPressureKPa / activeCount : AtmosphericPressureKPa,
            TotalCollectedTinctureMl = totalTinctureMl,
            TotalFilledPhials = totalPhials,
            TotalVentedVaporKg = totalVentedKg,
            TotalHearthReliefWatts = totalReliefW,
            CoupledVoxelsStepped = totalCoupledVoxels
        };

        AmberFumeAlembicSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _alembics.AsSpan(0, _alembicCount),
            _vaporPlumes.AsSpan(0, _vaporPlumeCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(AmberFumeAlembicSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _alembics.AsSpan(0, _alembicCount),
            _vaporPlumes.AsSpan(0, _vaporPlumeCount));
    }

    private int FindAlembicIndex(uint alembicId)
    {
        for (int i = 0; i < _alembicCount; i++)
        {
            if (_alembics[i].IsActive != 0 && _alembics[i].AlembicId == alembicId) return i;
        }
        return -1;
    }

    private static void SampleVoxelMaterialCoupling(
        in Voxel voxel,
        bool isDirectUnder,
        ref bool hearthHotBelow,
        ref bool coolantWaterNear,
        ref bool sporeFloraNear,
        ref bool waterFlooded,
        ref float hearthSamplePeakK,
        ref float hearthSampleSumK,
        ref float hearthSampleWeight)
    {
        if (voxel.IsAir) return;

        RawMaterialProperties props = MaterialRegistry.GetProperties(voxel.Material);
        float vtK = voxel.TemperatureK > 0 ? voxel.TemperatureK : AmbientCavernTempK;

        if (props.Category == MaterialCategory.Liquid)
        {
            if (props.MeltingPointK > 700.0f || vtK > 700.0f)
            {
                hearthHotBelow = true;
                vtK = MathF.Max(vtK, props.MeltingPointK > 0.0f ? props.MeltingPointK : 1100.0f);
            }
            else
            {
                coolantWaterNear = true;
                if (isDirectUnder && voxel.FluidDepth1To7 >= 4)
                {
                    waterFlooded = true;
                }
                else if (voxel.FluidDepth1To7 >= 6)
                {
                    waterFlooded = true;
                }
            }
        }
        else if (props.Category == MaterialCategory.Organic)
        {
            sporeFloraNear = true;
        }
        else if (vtK > AmberBoilThresholdK)
        {
            hearthHotBelow = true;
        }

        if (isDirectUnder || vtK > AmbientCavernTempK + 5.0f)
        {
            if (vtK > hearthSamplePeakK) hearthSamplePeakK = vtK;
            hearthSampleSumK += vtK;
            hearthSampleWeight += 1.0f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetBaseResinPotency(AmberResinChargeKind kind) => kind switch
    {
        AmberResinChargeKind.PineAmberSap => 0.62f,
        AmberResinChargeKind.GlowCapSporeResin => 0.86f,
        AmberResinChargeKind.DeepMyceliumPitch => 0.78f,
        AmberResinChargeKind.RunicGoldleafBalm => 0.96f,
        AmberResinChargeKind.ViperMossTallow => 0.72f,
        _ => 0.40f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetDeterministicSampleOffset(int slot, int radius, out int ox, out int oz)
    {
        switch (slot & 7)
        {
            case 0: ox = radius; oz = 0; break;
            case 1: ox = radius; oz = radius; break;
            case 2: ox = 0; oz = radius; break;
            case 3: ox = -radius; oz = radius; break;
            case 4: ox = -radius; oz = 0; break;
            case 5: ox = -radius; oz = -radius; break;
            case 6: ox = 0; oz = -radius; break;
            default: ox = radius; oz = -radius; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
