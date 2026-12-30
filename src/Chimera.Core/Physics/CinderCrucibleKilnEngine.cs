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
/// Firing discipline and metallurgical/ceramic process mode for a <see cref="CinderCrucibleKilnNode"/>.
/// </summary>
public enum CinderKilnMode : byte
{
    Dormant = 0,
    PreheatingBrick = 1,
    CupelSmelting = 2,
    GlazeVitrifying = 3,
    WaterQuenching = 4,
    AshFluePurging = 5
}

/// <summary>
/// Observed thermodynamic and metallurgical state of a <see cref="CinderCrucibleKilnNode"/>.
/// </summary>
public enum CinderKilnOperationalState : byte
{
    Cold = 0,
    Kindling = 1,
    RefractorySoaking = 2,
    CupelSeparating = 3,
    GlazeVitrified = 4,
    SteamQuenchBurst = 5,
    OverfiredSlagLock = 6,
    FloodedChoked = 7
}

/// <summary>
/// Mineral or ceramic charge loaded into the runic slag cupel of a <see cref="CinderCrucibleKilnNode"/>.
/// </summary>
public enum CupelChargeKind : byte
{
    None = 0,
    RunicBronzeOre = 1,
    CinnabarSilicaGlaze = 2,
    SlagIronBloom = 3,
    ObsidianFrit = 4,
    AdamantFluxClay = 5
}

/// <summary>
/// Unmanaged ash-flue heat rejection &amp; quench steam plume record emitted per active kiln.
/// Pure C#, 4-byte packed for zero-GC snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CinderFluePlumeNode
{
    public uint KilnId;
    public Vector3 Origin;
    public Vector3 PlumeApex;
    public float FlueTempK;
    public float SteamDensity01;
    public float AshDensity01;
    public float UpdraftVelocityMps;
    public float RadiusMeters;
    public byte IsQuenchBurst;
    public byte IsActive;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged dwarven Cinder Crucible Kiln, Runic Slag Cupel &amp; Magma-Hearth Glaze Furnace state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="CinderCrucibleKilnEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CinderCrucibleKilnNode
{
    public uint KilnId;
    public Vector3 Position;
    public float FacingYawRad;

    // Refractory firebrick thermal inertia
    public float FirebrickTempK;
    public float FirebrickTargetTempK;
    public float FirebrickThermalMassJPerK;
    public float HearthMagmaDraftTempK;
    public float HeatFluxWatts;
    public float RunicHeatSeal01;

    // Tuyere draft-shutter firing
    public float TuyereShutterOpen01;
    public float TuyereDraftVelocityMps;
    public float FuelChargeKg;
    public float FuelBurnRateKgPerSec;
    public float FlueAshClog01;

    // Runic slag cupel separation
    public float CupelChargeMassKg;
    public float MoltenPoolFraction01;
    public float SlagTapFraction01;
    public float RefinedMetalYieldKg;
    public float SlagSkimMassKg;
    public float CupelTiltingAngleRad;

    // Ceramic glaze vitrification
    public int GlazeBatchCount;
    public int VitrifiedVesselCount;
    public float GlazeVitrification01;
    public float GlazeLuster01;

    // Water-quench steam bursts
    public float QuenchWaterStoredKg;
    public float SteamBurstIntensity01;
    public float SteamBurstMassKg;
    public float SteamPressureKPa;
    public float QuenchShockCooldownSec;
    public float TotalSteamQuenchedKg;

    // Cavern ash-flue heat rejection & voxel coupling
    public float AshFlueHeatRejectionWatts;
    public int CoupledVoxelsCount;
    public CinderKilnMode Mode;
    public CinderKilnOperationalState OperationalState;
    public CupelChargeKind ChargeKind;
    public byte HasMagmaHearthBelow;
    public byte HasWaterContact;
    public byte IsFlueClear;
    public byte IsActive;
    public byte Reserved;

    /// <summary>Refractory firebrick temperature in Celsius.</summary>
    public readonly float FirebrickTempC => SimulationConstants.KelvinToCelsius(FirebrickTempK);

    /// <summary>Magma-hearth draft temperature in Celsius.</summary>
    public readonly float HearthTempC => SimulationConstants.KelvinToCelsius(HearthMagmaDraftTempK);

    /// <summary>True when refractory brick glows incandescently above dull red heat.</summary>
    public readonly bool IsIncandescent => IsActive != 0 && FirebrickTempK >= 860.0f;

    /// <summary>True when ceramic glaze soak is actively vitrifying.</summary>
    public readonly bool IsVitrifying =>
        IsActive != 0 &&
        HasWaterContact == 0 &&
        FirebrickTempK >= CinderCrucibleKilnEngine.GlazeVitrificationThresholdK &&
        (GlazeBatchCount > 0 || Mode == CinderKilnMode.GlazeVitrifying);

    /// <summary>True when a water-quench steam burst is actively flashing.</summary>
    public readonly bool IsQuenchBursting =>
        IsActive != 0 && SteamBurstIntensity01 > 0.08f;
}

/// <summary>
/// Unmanaged aggregate frame summary emitted once per 60 Hz micro-tick by <see cref="CinderCrucibleKilnEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CinderCrucibleKilnSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveKilnCount;
    public int FiringKilnCount;
    public int VitrifiedKilnCount;
    public int ActiveQuenchBurstCount;
    public int ActivePlumeCount;
    public float MeanFirebrickTempK;
    public float PeakFirebrickTempK;
    public float TotalMoltenMetalYieldKg;
    public float TotalSlagSkimmedKg;
    public int TotalVitrifiedVessels;
    public float TotalSteamBurstMassKg;
    public float TotalFlueHeatRejectionWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class CinderCrucibleKilnSnapshot
{
    public bool Initialized;
    public CinderCrucibleKilnSnapshotFrame Frame;
    public readonly CinderCrucibleKilnNode[] Kilns =
        new CinderCrucibleKilnNode[CinderCrucibleKilnEngine.MaxKilns];
    public readonly CinderFluePlumeNode[] FluePlumes =
        new CinderFluePlumeNode[CinderCrucibleKilnEngine.MaxFluePlumes];
    public int KilnCount;
    public int FluePlumeCount;

    public void CopyFrom(
        in CinderCrucibleKilnSnapshotFrame frame,
        ReadOnlySpan<CinderCrucibleKilnNode> sourceKilns,
        ReadOnlySpan<CinderFluePlumeNode> sourcePlumes)
    {
        Initialized = true;
        Frame = frame;

        int kCount = Math.Min(sourceKilns.Length, Kilns.Length);
        sourceKilns.Slice(0, kCount).CopyTo(Kilns);
        KilnCount = kCount;

        int pCount = Math.Min(sourcePlumes.Length, FluePlumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(FluePlumes);
        FluePlumeCount = pCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Cinder Crucible Kiln, Runic Slag Cupel &amp; Magma-Hearth Glaze Furnace engine.
/// Models refractory firebrick thermal inertia, tuyere draft-shutter firing, molten slag cupel
/// density separation, Arrhenius ceramic glaze vitrification, and water-quench steam bursts coupled to
/// <see cref="VoxelWorld"/>, <see cref="DfThermodynamicsEngine"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class CinderCrucibleKilnEngine
{
    public const int MaxKilns = 16;
    public const int MaxFluePlumes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float WaterBoilingTempK = 373.15f;
    public const float RedHeatTempK = 860.0f;
    public const float GlazeVitrificationThresholdK = 1080.0f;
    public const float OptimalGlazeSoakTempK = 1240.0f;
    public const float OverfireSlagThresholdK = 1620.0f;
    public const float MaxFirebrickTempK = 1850.0f;
    public const float DefaultFirebrickThermalMassJPerK = 18500.0f;
    public const float MaxFuelChargeKg = 80.0f;
    public const float MaxCupelChargeKg = 60.0f;
    public const float MaxQuenchWaterKg = 50.0f;

    private const float FuelEnergyDensityJPerKg = 2.65e7f;
    private const float SteamLatentHeatJPerKg = 2.257e6f;
    private const float GravityMps2 = 9.81f;
    private const float FlueStackHeightM = 3.4f;
    private const byte FluxSourcePillarId = 15;

    private readonly CinderCrucibleKilnNode[] _kilns = new CinderCrucibleKilnNode[MaxKilns];
    private readonly CinderFluePlumeNode[] _fluePlumes = new CinderFluePlumeNode[MaxFluePlumes];
    private int _kilnCount;
    private int _fluePlumeCount;
    private uint _nextKilnId = 1u;
    private CinderCrucibleKilnSnapshotFrame _latestFrame;

    private readonly CinderCrucibleKilnSnapshot _backBufferA = new();
    private readonly CinderCrucibleKilnSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<CinderCrucibleKilnSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public CinderCrucibleKilnEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<CinderCrucibleKilnSnapshot>(_backBufferA);
    }

    public int KilnCount => _kilnCount;
    public int FluePlumeCount => _fluePlumeCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly CinderCrucibleKilnSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<CinderCrucibleKilnNode> Kilns => _kilns.AsSpan(0, _kilnCount);
    public ReadOnlySpan<CinderFluePlumeNode> FluePlumes => _fluePlumes.AsSpan(0, _fluePlumeCount);
    public DoubleBufferedSnapshot<CinderCrucibleKilnSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_fluePlumes, 0, _fluePlumes.Length);
        _kilnCount = 0;
        _fluePlumeCount = 0;
        _nextKilnId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<CinderCrucibleKilnNode>.Empty,
            ReadOnlySpan<CinderFluePlumeNode>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<CinderCrucibleKilnNode>.Empty,
            ReadOnlySpan<CinderFluePlumeNode>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterKiln(
        Vector3 position,
        float facingYawRad = 0.0f,
        float tuyereShutterOpen01 = 0.65f,
        CupelChargeKind chargeKind = CupelChargeKind.RunicBronzeOre,
        float initialFirebrickTempK = 680.0f,
        float initialFuelKg = 24.0f,
        CinderKilnMode mode = CinderKilnMode.CupelSmelting,
        int glazeBatchCount = 4)
    {
        if (!IsFiniteVector(position) || _kilnCount >= MaxKilns) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeShutter = float.IsFinite(tuyereShutterOpen01) ? Math.Clamp(tuyereShutterOpen01, 0.0f, 1.0f) : 0.65f;
        float safeTempK = float.IsFinite(initialFirebrickTempK)
            ? Math.Clamp(initialFirebrickTempK, AmbientCavernTempK, MaxFirebrickTempK)
            : 680.0f;
        float safeFuelKg = float.IsFinite(initialFuelKg) ? Math.Clamp(initialFuelKg, 0.0f, MaxFuelChargeKg) : 24.0f;
        int safeBatch = Math.Clamp(glazeBatchCount, 0, 24);

        uint id = _nextKilnId++;
        ref CinderCrucibleKilnNode node = ref _kilns[_kilnCount++];
        node = new CinderCrucibleKilnNode
        {
            KilnId = id,
            Position = position,
            FacingYawRad = safeYaw,
            FirebrickTempK = safeTempK,
            FirebrickTargetTempK = safeTempK,
            FirebrickThermalMassJPerK = DefaultFirebrickThermalMassJPerK,
            HearthMagmaDraftTempK = AmbientCavernTempK,
            HeatFluxWatts = 0.0f,
            RunicHeatSeal01 = 0.88f,
            TuyereShutterOpen01 = safeShutter,
            TuyereDraftVelocityMps = 0.0f,
            FuelChargeKg = safeFuelKg,
            FuelBurnRateKgPerSec = 0.0f,
            FlueAshClog01 = 0.05f,
            CupelChargeMassKg = chargeKind == CupelChargeKind.None ? 0.0f : 14.0f,
            MoltenPoolFraction01 = 0.0f,
            SlagTapFraction01 = 0.0f,
            RefinedMetalYieldKg = 0.0f,
            SlagSkimMassKg = 0.0f,
            CupelTiltingAngleRad = 0.0f,
            GlazeBatchCount = safeBatch,
            VitrifiedVesselCount = 0,
            GlazeVitrification01 = 0.0f,
            GlazeLuster01 = 0.0f,
            QuenchWaterStoredKg = 0.0f,
            SteamBurstIntensity01 = 0.0f,
            SteamBurstMassKg = 0.0f,
            SteamPressureKPa = 0.0f,
            QuenchShockCooldownSec = 0.0f,
            TotalSteamQuenchedKg = 0.0f,
            AshFlueHeatRejectionWatts = 0.0f,
            CoupledVoxelsCount = 0,
            Mode = mode,
            OperationalState = safeTempK >= RedHeatTempK ? CinderKilnOperationalState.RefractorySoaking : CinderKilnOperationalState.Kindling,
            ChargeKind = chargeKind,
            HasMagmaHearthBelow = 0,
            HasWaterContact = 0,
            IsFlueClear = 1,
            IsActive = 1,
            Reserved = 0
        };

        return id;
    }

    public bool TryGetKiln(uint kilnId, out CinderCrucibleKilnNode kiln)
    {
        for (int i = 0; i < _kilnCount; i++)
        {
            if (_kilns[i].IsActive != 0 && _kilns[i].KilnId == kilnId)
            {
                kiln = _kilns[i];
                return true;
            }
        }

        kiln = default;
        return false;
    }

    public bool SetTuyereShutter(uint kilnId, float open01)
    {
        if (!float.IsFinite(open01)) return false;
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        _kilns[idx].TuyereShutterOpen01 = Math.Clamp(open01, 0.0f, 1.0f);
        return true;
    }

    public bool SetKilnMode(uint kilnId, CinderKilnMode mode)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        _kilns[idx].Mode = mode;
        return true;
    }

    public bool LoadCupelCharge(
        uint kilnId,
        CupelChargeKind chargeKind,
        float chargeMassKg,
        float fuelAddKg = 12.0f)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        float safeMass = float.IsFinite(chargeMassKg) ? Math.Clamp(chargeMassKg, 0.0f, MaxCupelChargeKg) : 12.0f;
        float safeFuel = float.IsFinite(fuelAddKg) ? Math.Max(0.0f, fuelAddKg) : 0.0f;

        ref CinderCrucibleKilnNode k = ref _kilns[idx];
        k.ChargeKind = chargeKind;
        k.CupelChargeMassKg = chargeKind == CupelChargeKind.None ? 0.0f : Math.Clamp(k.CupelChargeMassKg + safeMass, 0.0f, MaxCupelChargeKg);
        k.FuelChargeKg = Math.Clamp(k.FuelChargeKg + safeFuel, 0.0f, MaxFuelChargeKg);
        if (chargeKind == CupelChargeKind.CinnabarSilicaGlaze || chargeKind == CupelChargeKind.ObsidianFrit)
        {
            k.GlazeBatchCount = Math.Clamp(k.GlazeBatchCount + 4, 0, 24);
            if (k.Mode == CinderKilnMode.Dormant) k.Mode = CinderKilnMode.GlazeVitrifying;
        }
        else if (chargeKind != CupelChargeKind.None && k.Mode == CinderKilnMode.Dormant)
        {
            k.Mode = CinderKilnMode.CupelSmelting;
        }

        return true;
    }

    public bool LoadGlazeBatch(uint kilnId, int vesselCount = 4)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref CinderCrucibleKilnNode k = ref _kilns[idx];
        int add = Math.Clamp(vesselCount, 1, 24);
        k.GlazeBatchCount = Math.Clamp(k.GlazeBatchCount + add, 0, 24);
        k.GlazeVitrification01 = MathF.Min(k.GlazeVitrification01, 0.35f);
        if (k.Mode == CinderKilnMode.Dormant || k.Mode == CinderKilnMode.PreheatingBrick)
        {
            k.Mode = CinderKilnMode.GlazeVitrifying;
        }
        return true;
    }

    public bool TriggerWaterQuench(uint kilnId, float quenchWaterKg = 18.0f)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        float safeWater = float.IsFinite(quenchWaterKg) ? Math.Clamp(quenchWaterKg, 1.0f, MaxQuenchWaterKg) : 18.0f;
        ref CinderCrucibleKilnNode k = ref _kilns[idx];
        k.QuenchWaterStoredKg = Math.Clamp(k.QuenchWaterStoredKg + safeWater, 0.0f, MaxQuenchWaterKg);
        k.Mode = CinderKilnMode.WaterQuenching;
        return true;
    }

    public bool SkimSlagAndTapCupel(uint kilnId)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref CinderCrucibleKilnNode k = ref _kilns[idx];
        if (k.CupelChargeMassKg <= 0.05f || k.MoltenPoolFraction01 < 0.25f) return false;

        float metalRatio = GetMetalYieldFraction(k.ChargeKind);
        float extractedTotal = k.CupelChargeMassKg * k.MoltenPoolFraction01;
        float separatedQuality = Math.Clamp(0.45f + (0.55f * k.SlagTapFraction01), 0.1f, 1.0f);
        float metalTap = extractedTotal * metalRatio * separatedQuality;
        float slagTap = MathF.Max(0.0f, extractedTotal - metalTap);

        k.RefinedMetalYieldKg += metalTap;
        k.SlagSkimMassKg += slagTap;
        k.CupelChargeMassKg = MathF.Max(0.0f, k.CupelChargeMassKg - extractedTotal);
        k.MoltenPoolFraction01 *= 0.15f;
        k.SlagTapFraction01 *= 0.10f;
        k.CupelTiltingAngleRad = 0.58f;
        return true;
    }

    public bool PurgeAshFlue(uint kilnId)
    {
        int idx = FindKilnIndex(kilnId);
        if (idx < 0) return false;

        ref CinderCrucibleKilnNode k = ref _kilns[idx];
        k.FlueAshClog01 = MathF.Max(0.0f, k.FlueAshClog01 - 0.72f);
        k.Mode = CinderKilnMode.AshFluePurging;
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

        Span<CinderCrucibleKilnNode> kilns = _kilns.AsSpan(0, _kilnCount);
        _fluePlumeCount = 0;

        int firingCount = 0;
        int vitrifiedCount = 0;
        int quenchBurstCount = 0;
        float sumTempK = 0.0f;
        float peakTempK = AmbientCavernTempK;
        float totalMetalKg = 0.0f;
        float totalSlagKg = 0.0f;
        int totalVitrifiedVessels = 0;
        float totalSteamMassKg = 0.0f;
        float totalFlueWatts = 0.0f;
        int totalCoupledVoxels = 0;

        for (int i = 0; i < kilns.Length; i++)
        {
            ref CinderCrucibleKilnNode kiln = ref kilns[i];
            if (kiln.IsActive == 0) continue;

            kiln.CoupledVoxelsCount = 0;
            bool magmaBelow = false;
            bool waterFlooded = false;
            bool flueClear = true;
            float hearthSamplePeakK = AmbientCavernTempK;
            float hearthSampleSumK = 0.0f;
            float hearthSampleWeight = 0.0f;

            int bx = (int)MathF.Floor(kiln.Position.X);
            int by = (int)MathF.Floor(kiln.Position.Y);
            int bz = (int)MathF.Floor(kiln.Position.Z);

            // 1. VoxelWorld hearth, magma vent, water trench, and flue chimney coupling
            if (voxelWorld != null)
            {
                Voxel under = voxelWorld.GetVoxel(bx, by - 1, bz);
                kiln.CoupledVoxelsCount++;
                if (under.Material == MaterialId.LiquidMagma)
                {
                    magmaBelow = true;
                    hearthSamplePeakK = MathF.Max(hearthSamplePeakK, 1340.0f);
                }
                else if (under.IsFluid && under.FluidDepth1To7 >= 4)
                {
                    waterFlooded = true;
                }

                uint slotMix = (uint)(microTickIndex + (ulong)(kiln.KilnId * 7U));
                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset((int)((slotMix + (uint)s) & 7U), 1, out int ox, out int oz);
                    Voxel hv = voxelWorld.GetVoxel(bx + ox, by - 1, bz + oz);
                    kiln.CoupledVoxelsCount++;

                    float vtK = hv.TemperatureK > 0 ? hv.TemperatureK : AmbientCavernTempK;
                    if (hv.Material == MaterialId.LiquidMagma)
                    {
                        magmaBelow = true;
                        vtK = MathF.Max(vtK, 1360.0f);
                    }
                    else if (hv.IsFluid && hv.Material == MaterialId.LiquidWater && hv.FluidDepth1To7 >= 2)
                    {
                        if (kiln.FirebrickTempK > 520.0f && hv.FluidDepth1To7 <= 2 && !hv.IsPlayerBuilt)
                        {
                            // Flash-boil thin water contact puddle into steam burst
                            kiln.QuenchWaterStoredKg = Math.Clamp(kiln.QuenchWaterStoredKg + 3.5f, 0.0f, MaxQuenchWaterKg);
                            voxelWorld.SetVoxel(bx + ox, by - 1, bz + oz, Voxel.Air);
                        }
                        else if (hv.FluidDepth1To7 >= 5)
                        {
                            waterFlooded = true;
                        }
                    }

                    if (vtK > hearthSamplePeakK) hearthSamplePeakK = vtK;
                    hearthSampleSumK += vtK;
                    hearthSampleWeight += 1.0f;
                }

                // Check chimney flue clearance above kiln stack
                int solidFlueCaps = 0;
                for (int fy = 2; fy <= 4; fy++)
                {
                    Voxel fv = voxelWorld.GetVoxel(bx, by + fy, bz);
                    kiln.CoupledVoxelsCount++;
                    if (fv.IsSolid) solidFlueCaps++;
                }
                flueClear = solidFlueCaps < 2;

                // Emergent clay vitrification in adjacent non-player-built hearth cells
                if (kiln.GlazeVitrification01 >= 0.99f && (microTickIndex % 30UL) == 0UL)
                {
                    GetDeterministicSampleOffset((int)(kiln.KilnId + microTickIndex), 1, out int cx, out int cz);
                    Voxel adj = voxelWorld.GetVoxel(bx + cx, by, bz + cz);
                    if (adj.Material == MaterialId.SoilClay && !adj.IsPlayerBuilt && !adj.IsArchitectural)
                    {
                        ushort vitK = (ushort)Math.Clamp((int)kiln.FirebrickTempK, 600, 1500);
                        voxelWorld.SetVoxel(bx + cx, by, bz + cz, Voxel.CreateSolid(MaterialId.MineralSlag, vitK));
                        kiln.CoupledVoxelsCount++;
                    }
                }
            }

            // 2. UnifiedPotentialField & DfThermodynamicsEngine state sampling
            if (unifiedField != null && unifiedField.TryGetCell(bx, by - 1, bz, out UnifiedCellState uHearth))
            {
                kiln.CoupledVoxelsCount++;
                if (float.IsFinite(uHearth.TemperatureKelvin))
                {
                    float uk = Math.Clamp(uHearth.TemperatureKelvin, 220.0f, MaxFirebrickTempK);
                    if (uk > 920.0f) magmaBelow = true;
                    if (uk > hearthSamplePeakK) hearthSamplePeakK = uk;
                    hearthSampleSumK += uk;
                    hearthSampleWeight += 1.0f;
                }
                if (float.IsFinite(uHearth.WaterMassKg) && uHearth.WaterMassKg > 600.0f)
                {
                    waterFlooded = true;
                }
            }

            float fluxDraftHeatBoostK = 0.0f;
            float fluxHydroBoost = 0.0f;
            if (fluxBus != null)
            {
                float tFlux = fluxBus.Sample(kiln.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(tFlux) && tFlux > 0.0f)
                {
                    fluxDraftHeatBoostK = MathF.Min(260.0f, tFlux * 36.0f);
                }

                float hFlux = fluxBus.Sample(kiln.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hFlux) && hFlux > 0.0f)
                {
                    fluxHydroBoost = hFlux;
                }
            }

            kiln.HasMagmaHearthBelow = magmaBelow ? (byte)1 : (byte)0;
            kiln.HasWaterContact = (waterFlooded || fluxHydroBoost > 8.5f) ? (byte)1 : (byte)0;
            kiln.IsFlueClear = flueClear ? (byte)1 : (byte)0;

            float meanHearthK = hearthSampleWeight > 0.0f
                ? hearthSampleSumK / hearthSampleWeight
                : AmbientCavernTempK + 45.0f;
            float targetMagmaDraftK = Math.Clamp(
                MathF.Max(meanHearthK, hearthSamplePeakK * 0.72f) + fluxDraftHeatBoostK,
                AmbientCavernTempK,
                MaxFirebrickTempK);
            kiln.HearthMagmaDraftTempK += (targetMagmaDraftK - kiln.HearthMagmaDraftTempK) * 0.14f;

            // 3. Tuyere draft-shutter airflow & ash-clogging kinematics
            if (kiln.Mode == CinderKilnMode.AshFluePurging)
            {
                kiln.FlueAshClog01 = MathF.Max(0.0f, kiln.FlueAshClog01 - (0.35f * FixedDeltaTime));
                if (kiln.FlueAshClog01 <= 0.02f)
                {
                    kiln.Mode = CinderKilnMode.CupelSmelting;
                }
            }

            float deltaTStack = MathF.Max(0.0f, kiln.FirebrickTempK - AmbientCavernTempK);
            float flueClearanceFactor = kiln.IsFlueClear != 0 ? 1.0f : 0.34f;
            float ashRestriction = 1.0f - (0.68f * kiln.FlueAshClog01);
            float buoyantDraftMps = MathF.Sqrt((2.0f * GravityMps2 * FlueStackHeightM * deltaTStack) / MathF.Max(AmbientCavernTempK, kiln.FirebrickTempK));
            float forcedTuyereBoostMps = kiln.TuyereShutterOpen01 * (2.4f + (fluxDraftHeatBoostK * 0.022f));
            kiln.TuyereDraftVelocityMps = (kiln.HasWaterContact != 0 || kiln.Mode == CinderKilnMode.Dormant)
                ? 0.0f
                : Math.Clamp((buoyantDraftMps + forcedTuyereBoostMps) * kiln.TuyereShutterOpen01 * flueClearanceFactor * ashRestriction, 0.0f, 18.0f);

            // 4. Fuel combustion & refractory firebrick thermal inertia ODE
            bool activelyFiring = kiln.Mode != CinderKilnMode.Dormant && kiln.HasWaterContact == 0;
            float burnRateKgPerSec = 0.0f;
            if (activelyFiring && kiln.FuelChargeKg > 0.0f && kiln.TuyereShutterOpen01 > 0.02f)
            {
                float maxRate = 0.008f + (0.048f * kiln.TuyereShutterOpen01 * ashRestriction * flueClearanceFactor);
                burnRateKgPerSec = MathF.Min(kiln.FuelChargeKg / FixedDeltaTime, maxRate);
                kiln.FuelChargeKg = MathF.Max(0.0f, kiln.FuelChargeKg - (burnRateKgPerSec * FixedDeltaTime));
                kiln.FlueAshClog01 = Math.Clamp(kiln.FlueAshClog01 + (burnRateKgPerSec * 0.015f * FixedDeltaTime), 0.0f, 0.92f);
            }
            kiln.FuelBurnRateKgPerSec = burnRateKgPerSec;

            float combustionPowerW = burnRateKgPerSec * FuelEnergyDensityJPerKg * 0.42f;
            float magmaHearthPowerW = kiln.HasMagmaHearthBelow != 0
                ? MathF.Max(0.0f, (kiln.HearthMagmaDraftTempK - kiln.FirebrickTempK) * (165.0f + 120.0f * kiln.TuyereShutterOpen01))
                : MathF.Max(0.0f, (kiln.HearthMagmaDraftTempK - kiln.FirebrickTempK) * 28.0f);

            // High-shutter purge scours loose ash slightly
            if (kiln.TuyereDraftVelocityMps > 6.5f)
            {
                kiln.FlueAshClog01 = MathF.Max(0.0f, kiln.FlueAshClog01 - (0.025f * FixedDeltaTime));
            }

            // Refractory cooling & ash-flue heat rejection
            float sealInsulation = 1.0f - (0.58f * kiln.RunicHeatSeal01 * (1.0f - 0.5f * kiln.TuyereShutterOpen01));
            float brickLossW = (kiln.FirebrickTempK - AmbientCavernTempK) * (45.0f + (165.0f * kiln.TuyereShutterOpen01)) * sealInsulation;
            float flueRejectionW = MathF.Max(0.0f, (kiln.FirebrickTempK - AmbientCavernTempK) * (24.0f + 36.0f * kiln.TuyereDraftVelocityMps) * flueClearanceFactor);
            if (kiln.HasWaterContact != 0)
            {
                brickLossW += (kiln.FirebrickTempK - AmbientCavernTempK) * 620.0f;
            }

            // 5. Water-quench steam bursts
            if (kiln.QuenchShockCooldownSec > 0.0f)
            {
                kiln.QuenchShockCooldownSec = MathF.Max(0.0f, kiln.QuenchShockCooldownSec - FixedDeltaTime);
            }

            float quenchCoolingW = 0.0f;
            float stepSteamMassKg = 0.0f;
            if (kiln.QuenchWaterStoredKg > 0.01f && kiln.FirebrickTempK > WaterBoilingTempK + 35.0f)
            {
                float superheat01 = Math.Clamp((kiln.FirebrickTempK - WaterBoilingTempK) / 900.0f, 0.05f, 1.0f);
                float flashRateKgPerSec = MathF.Min(kiln.QuenchWaterStoredKg / FixedDeltaTime, 1.6f + (6.8f * superheat01));
                stepSteamMassKg = flashRateKgPerSec * FixedDeltaTime;
                kiln.QuenchWaterStoredKg = MathF.Max(0.0f, kiln.QuenchWaterStoredKg - stepSteamMassKg);
                kiln.TotalSteamQuenchedKg += stepSteamMassKg;
                quenchCoolingW = flashRateKgPerSec * SteamLatentHeatJPerKg * 0.085f;
                kiln.QuenchShockCooldownSec = 1.15f;

                float targetBurst01 = Math.Clamp((stepSteamMassKg * 9.5f) * (0.45f + 0.55f * superheat01), 0.15f, 1.0f);
                kiln.SteamBurstIntensity01 = MathF.Max(kiln.SteamBurstIntensity01, targetBurst01);
                kiln.SteamBurstMassKg += stepSteamMassKg;
                kiln.SteamPressureKPa = Math.Clamp(101.325f + (kiln.SteamBurstIntensity01 * 580.0f), 101.325f, 950.0f);

                if (kiln.QuenchWaterStoredKg <= 0.01f && kiln.Mode == CinderKilnMode.WaterQuenching)
                {
                    kiln.Mode = CinderKilnMode.CupelSmelting;
                }
            }
            else
            {
                kiln.SteamBurstIntensity01 = MathF.Max(0.0f, kiln.SteamBurstIntensity01 - (1.45f * FixedDeltaTime));
                kiln.SteamPressureKPa = MathF.Max(0.0f, kiln.SteamPressureKPa - (420.0f * FixedDeltaTime));
                if (kiln.SteamBurstIntensity01 <= 0.01f)
                {
                    kiln.SteamBurstMassKg *= 0.85f;
                }
            }

            float netHeatW = combustionPowerW + magmaHearthPowerW - brickLossW - flueRejectionW - quenchCoolingW;
            kiln.HeatFluxWatts = netHeatW;
            kiln.AshFlueHeatRejectionWatts = flueRejectionW + (quenchCoolingW * 0.35f);

            float thermalMass = MathF.Max(2500.0f, kiln.FirebrickThermalMassJPerK);
            kiln.FirebrickTempK = Math.Clamp(
                kiln.FirebrickTempK + ((netHeatW * FixedDeltaTime) / thermalMass),
                AmbientCavernTempK,
                MaxFirebrickTempK);

            float equilibriumDenom = MathF.Max(65.0f, (45.0f + 165.0f * kiln.TuyereShutterOpen01) * sealInsulation + 24.0f);
            kiln.FirebrickTargetTempK = Math.Clamp(
                AmbientCavernTempK + ((combustionPowerW + magmaHearthPowerW) / equilibriumDenom),
                AmbientCavernTempK,
                MaxFirebrickTempK);

            // 6. Runic slag cupel melting & density separation
            if (kiln.CupelTiltingAngleRad > 0.0f)
            {
                kiln.CupelTiltingAngleRad = MathF.Max(0.0f, kiln.CupelTiltingAngleRad - (1.15f * FixedDeltaTime));
            }

            float meltPointK = GetCupelMeltTempK(kiln.ChargeKind);
            if (kiln.ChargeKind != CupelChargeKind.None && kiln.CupelChargeMassKg > 0.01f)
            {
                if (kiln.FirebrickTempK >= meltPointK)
                {
                    float superheat = Math.Clamp((kiln.FirebrickTempK - meltPointK) / 360.0f, 0.08f, 1.0f);
                    kiln.MoltenPoolFraction01 = Math.Clamp(kiln.MoltenPoolFraction01 + (0.28f * superheat * FixedDeltaTime), 0.0f, 1.0f);

                    // Silicate slag floats above runic metal/matte when molten pool forms
                    if (kiln.MoltenPoolFraction01 > 0.25f)
                    {
                        float sepRate = 0.22f * kiln.MoltenPoolFraction01 * (0.5f + 0.5f * superheat);
                        kiln.SlagTapFraction01 = Math.Clamp(kiln.SlagTapFraction01 + (sepRate * FixedDeltaTime), 0.0f, 1.0f);
                    }
                }
                else
                {
                    // Refractory thermal inertia slows solidification
                    kiln.MoltenPoolFraction01 = MathF.Max(0.0f, kiln.MoltenPoolFraction01 - (0.045f * FixedDeltaTime));
                }
            }
            else
            {
                kiln.MoltenPoolFraction01 = 0.0f;
                kiln.SlagTapFraction01 = 0.0f;
            }

            // 7. Ceramic glaze vitrification
            if (kiln.GlazeBatchCount > 0 && kiln.FirebrickTempK >= GlazeVitrificationThresholdK && kiln.HasWaterContact == 0)
            {
                float soakWindow = Math.Clamp((kiln.FirebrickTempK - GlazeVitrificationThresholdK) / 260.0f, 0.05f, 1.4f);
                kiln.GlazeVitrification01 = Math.Clamp(kiln.GlazeVitrification01 + (0.16f * soakWindow * FixedDeltaTime), 0.0f, 1.0f);

                float overfirePenalty = kiln.FirebrickTempK > OverfireSlagThresholdK
                    ? Math.Clamp((kiln.FirebrickTempK - OverfireSlagThresholdK) / 300.0f, 0.0f, 0.45f)
                    : 0.0f;
                kiln.GlazeLuster01 = Math.Clamp(kiln.GlazeVitrification01 * (1.0f - overfirePenalty), 0.0f, 1.0f);

                if (kiln.GlazeVitrification01 >= 0.999f)
                {
                    kiln.VitrifiedVesselCount += kiln.GlazeBatchCount;
                    kiln.GlazeBatchCount = 0;
                    kiln.GlazeLuster01 = MathF.Max(0.65f, 1.0f - overfirePenalty);
                }
            }

            // 8. Push ash-flue heat rejection & water-quench steam bursts to UnifiedPotentialField, DfThermodynamicsEngine, and CausalFluxBus
            if (unifiedField != null)
            {
                // Flue cell 2m above kiln hearth
                float flueDeltaJ = kiln.AshFlueHeatRejectionWatts * FixedDeltaTime * 0.28f;
                if (flueDeltaJ > 1.0f)
                {
                    unifiedField.AddThermalEnthalpy(bx, by + 2, bz, flueDeltaJ);
                }

                if (stepSteamMassKg > 0.001f)
                {
                    unifiedField.AddFluidMass(bx, by + 1, bz, deltaWaterKg: 0.0f, deltaSiltKg: 0.0f, deltaSteamKg: stepSteamMassKg);
                    unifiedField.AddThermalEnthalpy(bx, by + 1, bz, -quenchCoolingW * FixedDeltaTime * 0.25f);
                    unifiedField.AddElasticStress(bx, by + 1, bz, kiln.SteamPressureKPa * 120.0f, 0.0f, kiln.SteamBurstIntensity01 * 4.0f);
                }
            }

            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = (int)MathF.Floor(kiln.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2);
                int ly = (int)MathF.Floor(kiln.Position.Y - _thermoGridAnchorWorld.Y) + 2;
                int lz = (int)MathF.Floor(kiln.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2);
                lx = Math.Clamp(lx, 0, dfThermo.SizeX - 1);
                ly = Math.Clamp(ly, 0, dfThermo.SizeY - 1);
                lz = Math.Clamp(lz, 0, dfThermo.SizeZ - 1);

                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float targetLocalK = Math.Clamp(
                        AmbientCavernTempK + ((kiln.FirebrickTempK - AmbientCavernTempK) * 0.45f),
                        AmbientCavernTempK,
                        MaxFirebrickTempK);
                    float targetUrist = UnifiedCellState.KelvinToUrist(targetLocalK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.20f;
                }
            }

            if (fluxBus != null && ((microTickIndex % 10UL) == 0UL || kiln.IsQuenchBursting && (microTickIndex % 4UL) == 0UL))
            {
                if (kiln.AshFlueHeatRejectionWatts > 450.0f)
                {
                    float thermalMag = Math.Clamp(kiln.AshFlueHeatRejectionWatts / 22000.0f, 0.25f, 14.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        kiln.Position + new Vector3(0.0f, 2.8f, 0.0f),
                        thermalMag,
                        18.0f + (10.0f * kiln.TuyereShutterOpen01),
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        FluxSourcePillarId));
                }

                if (kiln.IsQuenchBursting)
                {
                    float steamMag = Math.Clamp(kiln.SteamBurstIntensity01 * 12.0f, 0.4f, 16.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        kiln.Position + new Vector3(0.0f, 1.8f, 0.0f),
                        steamMag,
                        14.0f + (12.0f * kiln.SteamBurstIntensity01),
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        FluxSourcePillarId));

                    fluxBus.Emit(CausalFluxQuantum.Create(
                        kiln.Position + new Vector3(0.0f, 1.6f, 0.0f),
                        Math.Clamp(kiln.SteamBurstIntensity01 * 7.5f, 0.25f, 10.0f),
                        12.0f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }

            // 9. Classify operational state
            if (kiln.HasWaterContact != 0)
            {
                kiln.OperationalState = CinderKilnOperationalState.FloodedChoked;
            }
            else if (kiln.IsQuenchBursting)
            {
                kiln.OperationalState = CinderKilnOperationalState.SteamQuenchBurst;
            }
            else if (kiln.FirebrickTempK >= OverfireSlagThresholdK)
            {
                kiln.OperationalState = CinderKilnOperationalState.OverfiredSlagLock;
            }
            else if (kiln.GlazeVitrification01 >= 0.85f || (kiln.VitrifiedVesselCount > 0 && kiln.Mode == CinderKilnMode.GlazeVitrifying))
            {
                kiln.OperationalState = CinderKilnOperationalState.GlazeVitrified;
            }
            else if (kiln.MoltenPoolFraction01 >= 0.35f && kiln.SlagTapFraction01 >= 0.15f)
            {
                kiln.OperationalState = CinderKilnOperationalState.CupelSeparating;
            }
            else if (kiln.FirebrickTempK >= RedHeatTempK)
            {
                kiln.OperationalState = CinderKilnOperationalState.RefractorySoaking;
            }
            else if (kiln.FuelBurnRateKgPerSec > 0.001f || kiln.HasMagmaHearthBelow != 0)
            {
                kiln.OperationalState = CinderKilnOperationalState.Kindling;
            }
            else
            {
                kiln.OperationalState = CinderKilnOperationalState.Cold;
            }

            // 10. Emit ash-flue / steam plume node for rendering & spatial sensing
            if (_fluePlumeCount < MaxFluePlumes &&
                (kiln.AshFlueHeatRejectionWatts > 250.0f || kiln.IsQuenchBursting))
            {
                float plumeHeight = 2.6f + (3.2f * Math.Clamp(kiln.TuyereDraftVelocityMps / 12.0f, 0.0f, 1.0f)) + (2.8f * kiln.SteamBurstIntensity01);
                Vector3 plumeOrigin = kiln.Position + new Vector3(0.0f, 2.95f, 0.0f);
                Vector3 plumeApex = plumeOrigin + new Vector3(0.0f, plumeHeight, 0.0f);
                float steamDens = Math.Clamp(kiln.SteamBurstIntensity01, 0.0f, 1.0f);
                float ashDens = Math.Clamp((kiln.FuelBurnRateKgPerSec * 14.0f) + (kiln.FlueAshClog01 * 0.45f), 0.0f, 1.0f);

                _fluePlumes[_fluePlumeCount++] = new CinderFluePlumeNode
                {
                    KilnId = kiln.KilnId,
                    Origin = plumeOrigin,
                    PlumeApex = plumeApex,
                    FlueTempK = Math.Clamp(AmbientCavernTempK + ((kiln.FirebrickTempK - AmbientCavernTempK) * 0.58f), AmbientCavernTempK, MaxFirebrickTempK),
                    SteamDensity01 = steamDens,
                    AshDensity01 = ashDens,
                    UpdraftVelocityMps = MathF.Max(kiln.TuyereDraftVelocityMps, kiln.SteamBurstIntensity01 * 14.0f),
                    RadiusMeters = 0.34f + (0.42f * steamDens) + (0.14f * ashDens),
                    IsQuenchBurst = kiln.IsQuenchBursting ? (byte)1 : (byte)0,
                    IsActive = 1,
                    Reserved = 0
                };
            }

            // Aggregate frame telemetry
            if (kiln.FirebrickTempK >= RedHeatTempK || kiln.FuelBurnRateKgPerSec > 0.001f) firingCount++;
            if (kiln.VitrifiedVesselCount > 0 || kiln.GlazeVitrification01 >= 0.99f) vitrifiedCount++;
            if (kiln.IsQuenchBursting) quenchBurstCount++;

            sumTempK += kiln.FirebrickTempK;
            if (kiln.FirebrickTempK > peakTempK) peakTempK = kiln.FirebrickTempK;
            totalMetalKg += kiln.RefinedMetalYieldKg;
            totalSlagKg += kiln.SlagSkimMassKg;
            totalVitrifiedVessels += kiln.VitrifiedVesselCount;
            totalSteamMassKg += kiln.TotalSteamQuenchedKg;
            totalFlueWatts += kiln.AshFlueHeatRejectionWatts;
            totalCoupledVoxels += kiln.CoupledVoxelsCount;
        }

        int activeCount = 0;
        for (int i = 0; i < kilns.Length; i++)
        {
            if (kilns[i].IsActive != 0) activeCount++;
        }

        _latestFrame = new CinderCrucibleKilnSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveKilnCount = activeCount,
            FiringKilnCount = firingCount,
            VitrifiedKilnCount = vitrifiedCount,
            ActiveQuenchBurstCount = quenchBurstCount,
            ActivePlumeCount = _fluePlumeCount,
            MeanFirebrickTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            PeakFirebrickTempK = peakTempK,
            TotalMoltenMetalYieldKg = totalMetalKg,
            TotalSlagSkimmedKg = totalSlagKg,
            TotalVitrifiedVessels = totalVitrifiedVessels,
            TotalSteamBurstMassKg = totalSteamMassKg,
            TotalFlueHeatRejectionWatts = totalFlueWatts,
            CoupledVoxelsStepped = totalCoupledVoxels
        };

        CinderCrucibleKilnSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _kilns.AsSpan(0, _kilnCount),
            _fluePlumes.AsSpan(0, _fluePlumeCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(CinderCrucibleKilnSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _kilns.AsSpan(0, _kilnCount),
            _fluePlumes.AsSpan(0, _fluePlumeCount));
    }

    private int FindKilnIndex(uint kilnId)
    {
        for (int i = 0; i < _kilnCount; i++)
        {
            if (_kilns[i].IsActive != 0 && _kilns[i].KilnId == kilnId) return i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetCupelMeltTempK(CupelChargeKind kind) => kind switch
    {
        CupelChargeKind.RunicBronzeOre => 1060.0f,
        CupelChargeKind.CinnabarSilicaGlaze => 1120.0f,
        CupelChargeKind.SlagIronBloom => 1260.0f,
        CupelChargeKind.ObsidianFrit => 1320.0f,
        CupelChargeKind.AdamantFluxClay => 1400.0f,
        _ => 1180.0f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetMetalYieldFraction(CupelChargeKind kind) => kind switch
    {
        CupelChargeKind.RunicBronzeOre => 0.64f,
        CupelChargeKind.CinnabarSilicaGlaze => 0.34f,
        CupelChargeKind.SlagIronBloom => 0.56f,
        CupelChargeKind.ObsidianFrit => 0.28f,
        CupelChargeKind.AdamantFluxClay => 0.72f,
        _ => 0.45f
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
