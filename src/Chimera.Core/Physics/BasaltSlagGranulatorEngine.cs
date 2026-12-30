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
/// Operating discipline for a dwarven <see cref="BasaltSlagGranulatorNode"/>.
/// </summary>
public enum BasaltGranulatorMode : byte
{
    Dormant = 0,
    SlagSluicing = 1,
    QuenchGranulating = 2,
    SiftingGrit = 3,
    HopperDumping = 4,
    TroughFlushing = 5
}

/// <summary>
/// Observed thermal-shattering and sifting state of a <see cref="BasaltSlagGranulatorNode"/>.
/// </summary>
public enum BasaltGranulatorState : byte
{
    Idle = 0,
    SluiceWarming = 1,
    QuenchShattering = 2,
    DrumSifting = 3,
    SteamSurging = 4,
    HopperFull = 5,
    SlagChoked = 6,
    TroughDry = 7
}

/// <summary>
/// Molten volcanic slag feed poured down the sluice chute of a <see cref="BasaltSlagGranulatorNode"/>.
/// </summary>
public enum SlagFeedKind : byte
{
    None = 0,
    BasaltMagmaSlag = 1,
    PumiceFrothSlag = 2,
    ObsidianFritSlag = 3,
    IronBloomSlag = 4
}

/// <summary>
/// Unmanaged steam-plume boil-off record emitted above an active quench-trough.
/// Pure C#, 4-byte packed for zero-GC snapshot transport.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltSteamPlumeNode
{
    public uint GranulatorId;
    public Vector3 Origin;
    public Vector3 PlumeApex;
    public float PlumeTempK;
    public float SteamDensity01;
    public float PumiceDustDensity01;
    public float UpdraftVelocityMps;
    public float RadiusMeters;
    public byte IsActive;
    public byte IsSteamSurge;
    public ushort Reserved;
}

/// <summary>
/// Unmanaged dwarven Basalt Slag Granulator, Quench-Trough Grit Mill &amp; Pumice-Glass Sifter state.
/// Pure C#, 4-byte packed for zero-GC contiguous stepping inside <see cref="BasaltSlagGranulatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltSlagGranulatorNode
{
    public uint GranulatorId;
    public Vector3 Position;
    public float FacingYawRad;

    // Molten basalt-slag sluice jet
    public float SlagChargeMassKg;
    public float SlagTempK;
    public float SlagSluiceJetFlowKgPerSec;
    public float SlagJetAperture01;
    public float SlagJetGlow01;

    // Quench-trough thermal shattering
    public float QuenchJetFlow01;
    public float QuenchWaterTempK;
    public float QuenchWaterMassKg;
    public float ThermalShockRate01;
    public float ShatteredFritBufferKg;
    public float TroughSlagClog01;

    // Rotating bronze sieve drum & volcanic-glass grit yield
    public float SieveDrumTargetSpeed01;
    public float SieveDrumAngularVelRadPerSec;
    public float SieveDrumAngleRad;
    public float VolcanicGlassGritKg;
    public float TotalVolcanicGlassGritYieldKg;
    public float MortarSandHopperKg;
    public float TotalMortarSandDepositedKg;
    public float HopperFillFraction01;

    // Steam-plume boil-off & energy rejection
    public float SteamBoilOffRateKgPerSec;
    public float SteamPlumeIntensity01;
    public float SteamPressureKPa;
    public float TotalSteamBoiledKg;
    public float HeatRejectedWatts;

    // Voxel & environmental coupling
    public int CoupledVoxelsCount;
    public BasaltGranulatorMode Mode;
    public BasaltGranulatorState OperationalState;
    public SlagFeedKind FeedKind;
    public byte HasMagmaSluiceFeed;
    public byte HasWaterTroughFeed;
    public byte IsHopperDumpPending;
    public byte IsActive;

    /// <summary>Molten basalt slag temperature in Celsius.</summary>
    public readonly float SlagTempC => SimulationConstants.KelvinToCelsius(SlagTempK);

    /// <summary>Quench-trough water temperature in Celsius.</summary>
    public readonly float QuenchWaterTempC => SimulationConstants.KelvinToCelsius(QuenchWaterTempK);

    /// <summary>True when molten slag jet is actively shattering inside the water trough.</summary>
    public readonly bool IsQuenchShattering =>
        IsActive != 0 && SlagSluiceJetFlowKgPerSec > 0.05f && ThermalShockRate01 > 0.12f;

    /// <summary>True when steam-plume boil-off is actively surging above the quench trough.</summary>
    public readonly bool IsSteamSurging =>
        IsActive != 0 && SteamPlumeIntensity01 > 0.15f;
}

/// <summary>
/// Unmanaged aggregate frame summary emitted once per 60 Hz micro-tick by <see cref="BasaltSlagGranulatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BasaltSlagGranulatorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveGranulatorCount;
    public int QuenchingCount;
    public int SiftingCount;
    public int SteamSurgeCount;
    public int ActivePlumeCount;
    public float MeanSlagTempK;
    public float MeanQuenchWaterTempK;
    public float TotalVolcanicGlassGritKg;
    public float TotalMortarSandDepositedKg;
    public float TotalSteamBoiledKg;
    public float TotalHeatRejectedWatts;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type snapshot exchanged lock-free through <see cref="DoubleBufferedSnapshot{T}"/>
/// with zero steady-state heap allocations.
/// </summary>
public sealed class BasaltSlagGranulatorSnapshot
{
    public bool Initialized;
    public BasaltSlagGranulatorSnapshotFrame Frame;
    public readonly BasaltSlagGranulatorNode[] Granulators =
        new BasaltSlagGranulatorNode[BasaltSlagGranulatorEngine.MaxGranulators];
    public readonly BasaltSteamPlumeNode[] SteamPlumes =
        new BasaltSteamPlumeNode[BasaltSlagGranulatorEngine.MaxSteamPlumes];
    public int GranulatorCount;
    public int SteamPlumeCount;

    public void CopyFrom(
        in BasaltSlagGranulatorSnapshotFrame frame,
        ReadOnlySpan<BasaltSlagGranulatorNode> sourceGranulators,
        ReadOnlySpan<BasaltSteamPlumeNode> sourcePlumes)
    {
        Initialized = true;
        Frame = frame;

        int gCount = Math.Min(sourceGranulators.Length, Granulators.Length);
        sourceGranulators.Slice(0, gCount).CopyTo(Granulators);
        GranulatorCount = gCount;

        int pCount = Math.Min(sourcePlumes.Length, SteamPlumes.Length);
        sourcePlumes.Slice(0, pCount).CopyTo(SteamPlumes);
        SteamPlumeCount = pCount;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Basalt Slag Granulator, Quench-Trough Grit Mill &amp;
/// Pumice-Glass Sifter engine. Models molten basalt-slag sluice jets, quench-trough thermal
/// shattering, rotating bronze sieve drums, quenched volcanic-glass grit yield, steam-plume
/// boil-off, and mortar-sand hopper deposits coupled to <see cref="VoxelWorld"/>,
/// <see cref="DfThermodynamicsEngine"/>, <see cref="UnifiedPotentialField"/>, and
/// <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class BasaltSlagGranulatorEngine
{
    public const int MaxGranulators = 16;
    public const int MaxSteamPlumes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float AmbientCavernTempK = 293.15f;
    public const float WaterBoilingTempK = 373.15f;
    public const float BasaltSlagLiquidusTempK = 1360.0f;
    public const float MaxSlagTempK = 1780.0f;
    public const float MaxSlagChargeKg = 160.0f;
    public const float MaxQuenchWaterKg = 120.0f;
    public const float MaxShatteredFritKg = 90.0f;
    public const float MaxGritBinKg = 140.0f;
    public const float MaxHopperCapacityKg = 80.0f;
    public const float MaxDrumAngularVelRadPerSec = 8.4f;

    private const float SlagSpecificHeatJPerKgK = 1120.0f;
    private const float WaterSpecificHeatJPerKgK = 4184.0f;
    private const float SteamLatentHeatJPerKg = 2.257e6f;
    private const float StandardPressureKPa = 101.325f;
    private const byte FluxSourcePillarId = 18;

    private readonly BasaltSlagGranulatorNode[] _granulators = new BasaltSlagGranulatorNode[MaxGranulators];
    private readonly BasaltSteamPlumeNode[] _steamPlumes = new BasaltSteamPlumeNode[MaxSteamPlumes];
    private int _granulatorCount;
    private int _steamPlumeCount;
    private uint _nextGranulatorId = 1u;
    private BasaltSlagGranulatorSnapshotFrame _latestFrame;

    private readonly BasaltSlagGranulatorSnapshot _backBufferA = new();
    private readonly BasaltSlagGranulatorSnapshot _backBufferB = new();
    private readonly DoubleBufferedSnapshot<BasaltSlagGranulatorSnapshot> _snapshotBuffer;
    private bool _useBufferA = true;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private DfThermodynamicsEngine? _dfThermo;
    private Vector3 _thermoGridAnchorWorld;

    public BasaltSlagGranulatorEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<BasaltSlagGranulatorSnapshot>(_backBufferA);
    }

    public int GranulatorCount => _granulatorCount;
    public int SteamPlumeCount => _steamPlumeCount;
    public Vector3 ThermoGridAnchorWorld => _thermoGridAnchorWorld;
    public ref readonly BasaltSlagGranulatorSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<BasaltSlagGranulatorNode> Granulators => _granulators.AsSpan(0, _granulatorCount);
    public ReadOnlySpan<BasaltSteamPlumeNode> SteamPlumes => _steamPlumes.AsSpan(0, _steamPlumeCount);
    public DoubleBufferedSnapshot<BasaltSlagGranulatorSnapshot> SnapshotBuffer => _snapshotBuffer;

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
        Array.Clear(_granulators, 0, _granulators.Length);
        Array.Clear(_steamPlumes, 0, _steamPlumes.Length);
        _granulatorCount = 0;
        _steamPlumeCount = 0;
        _nextGranulatorId = 1u;
        _latestFrame = default;

        _backBufferA.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltSlagGranulatorNode>.Empty,
            ReadOnlySpan<BasaltSteamPlumeNode>.Empty);
        _backBufferB.CopyFrom(
            in _latestFrame,
            ReadOnlySpan<BasaltSlagGranulatorNode>.Empty,
            ReadOnlySpan<BasaltSteamPlumeNode>.Empty);
        _snapshotBuffer.Publish(_backBufferA);
        _useBufferA = false;
    }

    public uint RegisterGranulator(
        Vector3 position,
        float facingYawRad = 0.0f,
        SlagFeedKind feedKind = SlagFeedKind.BasaltMagmaSlag,
        float initialSlagChargeKg = 54.0f,
        float initialSlagTempK = 1480.0f,
        float quenchJetFlow01 = 0.74f,
        float sieveDrumSpeed01 = 0.68f,
        BasaltGranulatorMode mode = BasaltGranulatorMode.QuenchGranulating)
    {
        if (!IsFiniteVector(position) || _granulatorCount >= MaxGranulators) return 0u;

        float safeYaw = float.IsFinite(facingYawRad) ? facingYawRad : 0.0f;
        float safeSlagKg = float.IsFinite(initialSlagChargeKg)
            ? Math.Clamp(initialSlagChargeKg, 0.0f, MaxSlagChargeKg)
            : 54.0f;
        float safeSlagTempK = float.IsFinite(initialSlagTempK)
            ? Math.Clamp(initialSlagTempK, AmbientCavernTempK, MaxSlagTempK)
            : 1480.0f;
        float safeJet = float.IsFinite(quenchJetFlow01) ? Math.Clamp(quenchJetFlow01, 0.0f, 1.0f) : 0.74f;
        float safeSieve = float.IsFinite(sieveDrumSpeed01) ? Math.Clamp(sieveDrumSpeed01, 0.0f, 1.0f) : 0.68f;

        uint id = _nextGranulatorId++;
        ref BasaltSlagGranulatorNode node = ref _granulators[_granulatorCount++];
        node = new BasaltSlagGranulatorNode
        {
            GranulatorId = id,
            Position = position,
            FacingYawRad = safeYaw,
            SlagChargeMassKg = feedKind == SlagFeedKind.None ? 0.0f : safeSlagKg,
            SlagTempK = safeSlagTempK,
            SlagSluiceJetFlowKgPerSec = 0.0f,
            SlagJetAperture01 = feedKind == SlagFeedKind.None ? 0.0f : 0.72f,
            SlagJetGlow01 = Math.Clamp((safeSlagTempK - 900.0f) / 720.0f, 0.0f, 1.0f),
            QuenchJetFlow01 = safeJet,
            QuenchWaterTempK = AmbientCavernTempK + 22.0f,
            QuenchWaterMassKg = 48.0f * MathF.Max(0.25f, safeJet),
            ThermalShockRate01 = 0.0f,
            ShatteredFritBufferKg = 2.0f,
            TroughSlagClog01 = 0.02f,
            SieveDrumTargetSpeed01 = safeSieve,
            SieveDrumAngularVelRadPerSec = safeSieve * MaxDrumAngularVelRadPerSec * 0.5f,
            SieveDrumAngleRad = 0.0f,
            VolcanicGlassGritKg = 0.0f,
            TotalVolcanicGlassGritYieldKg = 0.0f,
            MortarSandHopperKg = 0.0f,
            TotalMortarSandDepositedKg = 0.0f,
            HopperFillFraction01 = 0.0f,
            SteamBoilOffRateKgPerSec = 0.0f,
            SteamPlumeIntensity01 = 0.0f,
            SteamPressureKPa = StandardPressureKPa,
            TotalSteamBoiledKg = 0.0f,
            HeatRejectedWatts = 0.0f,
            CoupledVoxelsCount = 0,
            Mode = mode,
            OperationalState = safeSlagTempK >= BasaltSlagLiquidusTempK
                ? BasaltGranulatorState.QuenchShattering
                : BasaltGranulatorState.SluiceWarming,
            FeedKind = feedKind,
            HasMagmaSluiceFeed = 0,
            HasWaterTroughFeed = 0,
            IsHopperDumpPending = 0,
            IsActive = 1
        };

        return id;
    }

    public bool TryGetGranulator(uint granulatorId, out BasaltSlagGranulatorNode granulator)
    {
        for (int i = 0; i < _granulatorCount; i++)
        {
            if (_granulators[i].IsActive != 0 && _granulators[i].GranulatorId == granulatorId)
            {
                granulator = _granulators[i];
                return true;
            }
        }

        granulator = default;
        return false;
    }

    public bool LoadMoltenSlagCharge(
        uint granulatorId,
        SlagFeedKind feedKind,
        float massKg,
        float slagTempK = 1480.0f)
    {
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        float safeMass = float.IsFinite(massKg) ? Math.Clamp(massKg, 0.0f, MaxSlagChargeKg) : 32.0f;
        float safeTempK = float.IsFinite(slagTempK)
            ? Math.Clamp(slagTempK, AmbientCavernTempK, MaxSlagTempK)
            : 1480.0f;

        ref BasaltSlagGranulatorNode g = ref _granulators[idx];
        g.FeedKind = feedKind;
        if (feedKind == SlagFeedKind.None)
        {
            g.SlagChargeMassKg = 0.0f;
            g.SlagJetAperture01 = 0.0f;
            return true;
        }

        float prevMass = g.SlagChargeMassKg;
        float newMass = Math.Clamp(prevMass + safeMass, 0.0f, MaxSlagChargeKg);
        if (newMass > 0.01f)
        {
            float added = newMass - prevMass;
            g.SlagTempK = Math.Clamp(
                ((prevMass * g.SlagTempK) + (MathF.Max(0.0f, added) * safeTempK)) / newMass,
                AmbientCavernTempK,
                MaxSlagTempK);
        }

        g.SlagChargeMassKg = newMass;
        g.SlagJetAperture01 = MathF.Max(g.SlagJetAperture01, 0.72f);
        if (g.Mode == BasaltGranulatorMode.Dormant)
        {
            g.Mode = BasaltGranulatorMode.QuenchGranulating;
        }
        return true;
    }

    public bool SetQuenchJetFlow(uint granulatorId, float flow01)
    {
        if (!float.IsFinite(flow01)) return false;
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        _granulators[idx].QuenchJetFlow01 = Math.Clamp(flow01, 0.0f, 1.0f);
        return true;
    }

    public bool SetSieveDrumSpeed(uint granulatorId, float speed01)
    {
        if (!float.IsFinite(speed01)) return false;
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        _granulators[idx].SieveDrumTargetSpeed01 = Math.Clamp(speed01, 0.0f, 1.0f);
        return true;
    }

    public bool SetGranulatorMode(uint granulatorId, BasaltGranulatorMode mode)
    {
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        _granulators[idx].Mode = mode;
        return true;
    }

    public bool EmptyMortarHopper(uint granulatorId, bool depositToVoxelWorld = true)
    {
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        ref BasaltSlagGranulatorNode g = ref _granulators[idx];
        if (g.MortarSandHopperKg <= 0.05f && g.VolcanicGlassGritKg <= 0.05f) return false;

        if (depositToVoxelWorld)
        {
            g.IsHopperDumpPending = 1;
            g.Mode = BasaltGranulatorMode.HopperDumping;
        }
        else
        {
            g.TotalMortarSandDepositedKg += g.MortarSandHopperKg;
            g.MortarSandHopperKg = 0.0f;
            g.HopperFillFraction01 = 0.0f;
        }

        return true;
    }

    public bool FlushQuenchTrough(uint granulatorId)
    {
        int idx = FindGranulatorIndex(granulatorId);
        if (idx < 0) return false;

        ref BasaltSlagGranulatorNode g = ref _granulators[idx];
        g.TroughSlagClog01 = MathF.Max(0.0f, g.TroughSlagClog01 - 0.85f);
        g.QuenchWaterMassKg = Math.Clamp(g.QuenchWaterMassKg + 32.0f, 0.0f, MaxQuenchWaterKg);
        g.QuenchWaterTempK = MathF.Min(g.QuenchWaterTempK, AmbientCavernTempK + 28.0f);
        g.Mode = BasaltGranulatorMode.TroughFlushing;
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

        Span<BasaltSlagGranulatorNode> granulators = _granulators.AsSpan(0, _granulatorCount);
        _steamPlumeCount = 0;

        int quenchingCount = 0;
        int siftingCount = 0;
        int steamSurgeCount = 0;
        float sumSlagTempK = 0.0f;
        float sumWaterTempK = 0.0f;
        float totalGritKg = 0.0f;
        float totalMortarKg = 0.0f;
        float totalSteamKg = 0.0f;
        float totalHeatWatts = 0.0f;
        int totalCoupledVoxels = 0;

        for (int i = 0; i < granulators.Length; i++)
        {
            ref BasaltSlagGranulatorNode g = ref granulators[i];
            if (g.IsActive == 0) continue;

            g.CoupledVoxelsCount = 0;
            bool magmaFeedNearby = false;
            bool waterFeedNearby = false;
            float envFeedTempK = AmbientCavernTempK;

            int bx = (int)MathF.Floor(g.Position.X);
            int by = (int)MathF.Floor(g.Position.Y);
            int bz = (int)MathF.Floor(g.Position.Z);

            // 1. VoxelWorld environmental sensing (magma sluice feed, quench water trough feed, hot stone hearths)
            if (voxelWorld != null)
            {
                uint slotMix = (uint)(microTickIndex + (ulong)(g.GranulatorId * 11U));
                for (int s = 0; s < 4; s++)
                {
                    GetDeterministicSampleOffset((int)((slotMix + (uint)s) & 7U), 1, out int ox, out int oz);
                    Voxel hv = voxelWorld.GetVoxel(bx + ox, by - 1, bz + oz);
                    g.CoupledVoxelsCount++;

                    RawMaterialProperties props = MaterialRegistry.GetProperties(hv.Material);
                    float vtK = hv.TemperatureK > 0 ? hv.TemperatureK : AmbientCavernTempK;
                    if (hv.IsFluid)
                    {
                        if (props.MeltingPointK >= 1000.0f)
                        {
                            magmaFeedNearby = true;
                            envFeedTempK = MathF.Max(envFeedTempK, MathF.Max(vtK, 1420.0f));
                        }
                        else if (hv.FluidDepth1To7 >= 1)
                        {
                            waterFeedNearby = true;
                        }
                    }
                    else if (hv.IsSolid &&
                             (props.Category == MaterialCategory.IgneousExtrusiveRock ||
                              props.Category == MaterialCategory.IgneousIntrusiveRock ||
                              props.Category == MaterialCategory.MetamorphicRock ||
                              props.Category == MaterialCategory.SedimentaryRock) &&
                             vtK >= 1080.0f)
                    {
                        magmaFeedNearby = true;
                        envFeedTempK = MathF.Max(envFeedTempK, vtK);
                    }
                }
            }

            // 2. UnifiedPotentialField & CausalFluxBus environmental coupling
            if (unifiedField != null && unifiedField.TryGetCell(bx, by - 1, bz, out UnifiedCellState uBelow))
            {
                g.CoupledVoxelsCount++;
                if (float.IsFinite(uBelow.TemperatureKelvin) && uBelow.TemperatureKelvin >= 1120.0f)
                {
                    magmaFeedNearby = true;
                    envFeedTempK = MathF.Max(envFeedTempK, Math.Clamp(uBelow.TemperatureKelvin, AmbientCavernTempK, MaxSlagTempK));
                }
                if (float.IsFinite(uBelow.WaterMassKg) && uBelow.WaterMassKg >= 120.0f)
                {
                    waterFeedNearby = true;
                }
            }

            float fluxThermalBoostK = 0.0f;
            float fluxHydroBoost = 0.0f;
            if (fluxBus != null)
            {
                float tFlux = fluxBus.Sample(g.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(tFlux) && tFlux > 0.0f)
                {
                    fluxThermalBoostK = MathF.Min(180.0f, tFlux * 22.0f);
                }

                float hFlux = fluxBus.Sample(g.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hFlux) && hFlux > 0.0f)
                {
                    fluxHydroBoost = hFlux;
                }
            }

            g.HasMagmaSluiceFeed = magmaFeedNearby ? (byte)1 : (byte)0;
            g.HasWaterTroughFeed = (waterFeedNearby || fluxHydroBoost > 1.5f) ? (byte)1 : (byte)0;

            // 3. Quench trough flushing & water jet intake
            if (g.Mode == BasaltGranulatorMode.TroughFlushing)
            {
                g.TroughSlagClog01 = MathF.Max(0.0f, g.TroughSlagClog01 - (0.55f * FixedDeltaTime));
                if (g.TroughSlagClog01 <= 0.02f)
                {
                    g.Mode = BasaltGranulatorMode.QuenchGranulating;
                }
            }

            float waterInflowKgPerSec = g.QuenchJetFlow01 * (3.2f + (g.HasWaterTroughFeed != 0 ? 2.8f : 0.0f) + MathF.Min(2.4f, fluxHydroBoost * 0.25f));
            if (g.Mode == BasaltGranulatorMode.Dormant)
            {
                waterInflowKgPerSec *= 0.1f;
            }
            float addedWaterKg = waterInflowKgPerSec * FixedDeltaTime;
            if (addedWaterKg > 0.0f && g.QuenchWaterMassKg < MaxQuenchWaterKg)
            {
                float prevWater = g.QuenchWaterMassKg;
                float newWater = Math.Clamp(prevWater + addedWaterKg, 0.0f, MaxQuenchWaterKg);
                float deltaWater = newWater - prevWater;
                if (newWater > 0.01f)
                {
                    g.QuenchWaterTempK = ((prevWater * g.QuenchWaterTempK) + (deltaWater * (AmbientCavernTempK + 12.0f))) / newWater;
                }
                g.QuenchWaterMassKg = newWater;
            }

            // 4. Molten basalt-slag sluice jet feed & heat balance
            if (g.HasMagmaSluiceFeed != 0 && g.FeedKind != SlagFeedKind.None && g.Mode != BasaltGranulatorMode.Dormant)
            {
                float trickleKg = 0.85f * FixedDeltaTime;
                g.SlagChargeMassKg = Math.Clamp(g.SlagChargeMassKg + trickleKg, 0.0f, MaxSlagChargeKg);
                g.SlagTempK = Math.Clamp(g.SlagTempK + ((MathF.Max(envFeedTempK, 1480.0f) - g.SlagTempK) * 0.08f), AmbientCavernTempK, MaxSlagTempK);
            }
            else if (fluxThermalBoostK > 10.0f && g.SlagChargeMassKg > 0.05f)
            {
                g.SlagTempK = Math.Clamp(g.SlagTempK + (fluxThermalBoostK * 0.08f * FixedDeltaTime), AmbientCavernTempK, MaxSlagTempK);
            }

            float liquidusK = GetSlagLiquidusTempK(g.FeedKind);
            float meltMobility01 = Math.Clamp((g.SlagTempK - (liquidusK - 180.0f)) / 260.0f, 0.0f, 1.0f);
            float clogRestriction = 1.0f - (0.80f * g.TroughSlagClog01);
            bool canSluice = g.Mode != BasaltGranulatorMode.Dormant &&
                             g.FeedKind != SlagFeedKind.None &&
                             g.SlagChargeMassKg > 0.02f &&
                             meltMobility01 > 0.05f;

            float jetFlowKgPerSec = 0.0f;
            float pouredSlagKg = 0.0f;
            if (canSluice)
            {
                float targetRateKgPerSec = (0.45f + (2.35f * g.SlagJetAperture01)) * meltMobility01 * clogRestriction;
                jetFlowKgPerSec = MathF.Min(g.SlagChargeMassKg / FixedDeltaTime, targetRateKgPerSec);
                pouredSlagKg = jetFlowKgPerSec * FixedDeltaTime;
                g.SlagChargeMassKg = MathF.Max(0.0f, g.SlagChargeMassKg - pouredSlagKg);
            }
            g.SlagSluiceJetFlowKgPerSec = jetFlowKgPerSec;
            g.SlagJetGlow01 = Math.Clamp(((g.SlagTempK - 820.0f) / 760.0f) * (0.25f + 0.75f * MathF.Min(1.0f, jetFlowKgPerSec / 1.8f + 0.25f)), 0.0f, 1.0f);

            // Slag crucible radiant cooling when unheated
            if (g.HasMagmaSluiceFeed == 0)
            {
                g.SlagTempK = MathF.Max(AmbientCavernTempK, g.SlagTempK - (3.2f * FixedDeltaTime));
            }

            // 5. Quench-trough thermal shattering & steam-plume boil-off
            float stepSteamKg = 0.0f;
            float stepHeatRejectedJ = 0.0f;

            if (pouredSlagKg > 0.0001f)
            {
                if (g.QuenchWaterMassKg > 1.5f && g.QuenchJetFlow01 > 0.08f)
                {
                    float deltaT = MathF.Max(0.0f, g.SlagTempK - g.QuenchWaterTempK);
                    float shock01 = Math.Clamp((deltaT / 1150.0f) * (0.35f + 0.65f * g.QuenchJetFlow01), 0.10f, 1.0f);
                    g.ThermalShockRate01 = g.ThermalShockRate01 + ((shock01 - g.ThermalShockRate01) * 0.35f);

                    float shatteredMassKg = pouredSlagKg * (0.72f + (0.28f * shock01));
                    g.ShatteredFritBufferKg = Math.Clamp(g.ShatteredFritBufferKg + shatteredMassKg, 0.0f, MaxShatteredFritKg);

                    // Heat released by quenching molten basalt slag from SlagTempK to ~400 K
                    float slagThermalEnergyJ = pouredSlagKg * SlagSpecificHeatJPerKgK * MathF.Max(0.0f, g.SlagTempK - 400.0f);
                    stepHeatRejectedJ += slagThermalEnergyJ;

                    float waterThermalCapJPerK = MathF.Max(1.0f, g.QuenchWaterMassKg * WaterSpecificHeatJPerKgK);
                    float energyToBoilStartJ = MathF.Max(0.0f, (WaterBoilingTempK - g.QuenchWaterTempK) * waterThermalCapJPerK);

                    if (slagThermalEnergyJ <= energyToBoilStartJ)
                    {
                        g.QuenchWaterTempK = Math.Clamp(g.QuenchWaterTempK + (slagThermalEnergyJ / waterThermalCapJPerK), AmbientCavernTempK, WaterBoilingTempK);
                    }
                    else
                    {
                        float excessBoilJ = slagThermalEnergyJ - energyToBoilStartJ;
                        g.QuenchWaterTempK = WaterBoilingTempK;
                        float boiledKg = MathF.Min(g.QuenchWaterMassKg * 0.65f, excessBoilJ / SteamLatentHeatJPerKg);
                        stepSteamKg = boiledKg;
                        g.QuenchWaterMassKg = MathF.Max(0.0f, g.QuenchWaterMassKg - boiledKg);
                        g.TotalSteamBoiledKg += boiledKg;
                    }
                }
                else
                {
                    // Starved quench trough: molten slag solidifies into vitreous clinker clog
                    g.ThermalShockRate01 = MathF.Max(0.0f, g.ThermalShockRate01 - (1.4f * FixedDeltaTime));
                    g.TroughSlagClog01 = Math.Clamp(g.TroughSlagClog01 + (pouredSlagKg * 0.06f), 0.0f, 0.96f);
                }
            }
            else
            {
                g.ThermalShockRate01 = MathF.Max(0.0f, g.ThermalShockRate01 - (1.2f * FixedDeltaTime));
                // Ambient trough water cooling
                g.QuenchWaterTempK = MathF.Max(AmbientCavernTempK, g.QuenchWaterTempK - (4.5f * FixedDeltaTime));
            }

            // Steady convective steam boil-off while water remains near boiling
            if (g.QuenchWaterMassKg > 0.5f && g.QuenchWaterTempK >= WaterBoilingTempK - 18.0f)
            {
                float simBoilKg = MathF.Min(g.QuenchWaterMassKg, (0.04f + 0.14f * g.ThermalShockRate01) * FixedDeltaTime);
                stepSteamKg += simBoilKg;
                g.QuenchWaterMassKg = MathF.Max(0.0f, g.QuenchWaterMassKg - simBoilKg);
                g.TotalSteamBoiledKg += simBoilKg;
                stepHeatRejectedJ += simBoilKg * SteamLatentHeatJPerKg * 0.12f;
            }

            g.SteamBoilOffRateKgPerSec = stepSteamKg / FixedDeltaTime;
            float targetSteam01 = Math.Clamp((g.SteamBoilOffRateKgPerSec * 1.15f) + (g.ThermalShockRate01 * 0.35f), 0.0f, 1.0f);
            g.SteamPlumeIntensity01 = targetSteam01 > g.SteamPlumeIntensity01
                ? g.SteamPlumeIntensity01 + ((targetSteam01 - g.SteamPlumeIntensity01) * 0.45f)
                : MathF.Max(0.0f, g.SteamPlumeIntensity01 - (0.85f * FixedDeltaTime));

            g.SteamPressureKPa = StandardPressureKPa + (g.SteamPlumeIntensity01 * 340.0f);
            g.HeatRejectedWatts = stepHeatRejectedJ / FixedDeltaTime;

            // 6. Rotating bronze sieve drum & volcanic-glass grit / mortar-sand separation
            float targetRadPerSec = g.Mode == BasaltGranulatorMode.Dormant
                ? 0.0f
                : g.SieveDrumTargetSpeed01 * MaxDrumAngularVelRadPerSec;
            g.SieveDrumAngularVelRadPerSec += (targetRadPerSec - g.SieveDrumAngularVelRadPerSec) * 0.12f;
            g.SieveDrumAngleRad += g.SieveDrumAngularVelRadPerSec * FixedDeltaTime;
            if (g.SieveDrumAngleRad >= MathF.Tau)
            {
                g.SieveDrumAngleRad -= MathF.Tau;
            }

            float stepSiftedFinesKg = 0.0f;
            if (g.ShatteredFritBufferKg > 0.005f && g.SieveDrumAngularVelRadPerSec > 0.35f)
            {
                float drumSpeed01 = Math.Clamp(g.SieveDrumAngularVelRadPerSec / MaxDrumAngularVelRadPerSec, 0.0f, 1.0f);
                float throughputKgPerSec = (0.55f + (2.60f * drumSpeed01)) * (0.4f + 0.6f * g.ThermalShockRate01 + 0.4f);
                float siftedKg = MathF.Min(g.ShatteredFritBufferKg, throughputKgPerSec * FixedDeltaTime);
                g.ShatteredFritBufferKg = MathF.Max(0.0f, g.ShatteredFritBufferKg - siftedKg);

                float coarseGlassFraction = GetCoarseVolcanicGlassFraction(g.FeedKind);
                float coarseGritKg = siftedKg * coarseGlassFraction;
                float fineMortarSandKg = siftedKg - coarseGritKg;

                g.VolcanicGlassGritKg = Math.Clamp(g.VolcanicGlassGritKg + coarseGritKg, 0.0f, MaxGritBinKg);
                g.TotalVolcanicGlassGritYieldKg += coarseGritKg;

                g.MortarSandHopperKg = Math.Clamp(g.MortarSandHopperKg + fineMortarSandKg, 0.0f, MaxHopperCapacityKg);
                stepSiftedFinesKg = fineMortarSandKg;
            }

            g.HopperFillFraction01 = Math.Clamp(g.MortarSandHopperKg / MaxHopperCapacityKg, 0.0f, 1.0f);

            // 7. Mortar-sand hopper & quenched volcanic-glass grit deposits into VoxelWorld + UnifiedPotentialField
            bool autoDumpHopper = g.IsHopperDumpPending != 0 || g.MortarSandHopperKg >= MaxHopperCapacityKg * 0.92f;
            float depositedSandKg = 0.0f;
            if (autoDumpHopper && g.MortarSandHopperKg > 0.1f)
            {
                depositedSandKg = g.MortarSandHopperKg;
                g.TotalMortarSandDepositedKg += depositedSandKg;
                g.MortarSandHopperKg = 0.0f;
                g.HopperFillFraction01 = 0.0f;
                g.IsHopperDumpPending = 0;
                if (g.Mode == BasaltGranulatorMode.HopperDumping)
                {
                    g.Mode = BasaltGranulatorMode.QuenchGranulating;
                }

                if (voxelWorld != null)
                {
                    GetDirectionalDischargeOffset(g.FacingYawRad, lateralOffset: 2, forwardOffset: 1, out int dx, out int dz);
                    Voxel targetCell = voxelWorld.GetVoxel(bx + dx, by, bz + dz);
                    if ((targetCell.IsAir || targetCell.IsFluid) && !targetCell.IsPlayerBuilt && !targetCell.IsArchitectural)
                    {
                        MaterialId mortarMat = GetMortarSandDepositMaterial(g.FeedKind);
                        ushort depTempK = (ushort)Math.Clamp((int)g.QuenchWaterTempK, 280, 420);
                        voxelWorld.SetVoxel(bx + dx, by, bz + dz, Voxel.CreateSolid(mortarMat, depTempK));
                        g.CoupledVoxelsCount++;
                    }
                }
            }

            // Overflow volcanic-glass grit chute deposits solid glass grit block onto grit apron when bin saturates
            if (voxelWorld != null && g.VolcanicGlassGritKg >= MaxGritBinKg * 0.90f)
            {
                GetDirectionalDischargeOffset(g.FacingYawRad, lateralOffset: -2, forwardOffset: 1, out int gx, out int gz);
                Voxel gritCell = voxelWorld.GetVoxel(bx + gx, by, bz + gz);
                if ((gritCell.IsAir || gritCell.IsFluid) && !gritCell.IsPlayerBuilt && !gritCell.IsArchitectural)
                {
                    MaterialId gritMat = GetGlassGritDepositMaterial(g.FeedKind);
                    ushort gritTempK = (ushort)Math.Clamp((int)g.QuenchWaterTempK + 40, 290, 520);
                    voxelWorld.SetVoxel(bx + gx, by, bz + gz, Voxel.CreateSolid(gritMat, gritTempK));
                    g.VolcanicGlassGritKg = MathF.Max(0.0f, g.VolcanicGlassGritKg - 24.0f);
                    g.CoupledVoxelsCount++;
                }
            }

            // 8. Push steam-plume boil-off, grit-mill stress, and mortar-sand mass to UnifiedPotentialField, DfThermodynamicsEngine, and CausalFluxBus
            if (unifiedField != null)
            {
                if (stepSteamKg > 0.0005f || stepSiftedFinesKg > 0.0005f || depositedSandKg > 0.05f)
                {
                    unifiedField.AddFluidMass(
                        bx,
                        by + 1,
                        bz,
                        deltaWaterKg: 0.0f,
                        deltaSiltKg: stepSiftedFinesKg + (depositedSandKg * 0.25f),
                        deltaSteamKg: stepSteamKg);
                }

                if (stepHeatRejectedJ > 5.0f)
                {
                    unifiedField.AddThermalEnthalpy(bx, by + 2, bz, stepHeatRejectedJ * 0.35f);
                }

                if (g.IsQuenchShattering || g.SieveDrumAngularVelRadPerSec > 1.0f)
                {
                    float stressPa = (g.ThermalShockRate01 * 4800.0f) + (g.SieveDrumAngularVelRadPerSec * 240.0f);
                    unifiedField.AddElasticStress(
                        bx,
                        by,
                        bz,
                        stressPa,
                        0.0f,
                        g.ThermalShockRate01 * 2.5f);
                }
            }

            if (dfThermo != null && (microTickIndex % 4UL) == 0UL)
            {
                int lx = (int)MathF.Floor(g.Position.X - _thermoGridAnchorWorld.X) + (dfThermo.SizeX / 2);
                int ly = (int)MathF.Floor(g.Position.Y - _thermoGridAnchorWorld.Y) + 1;
                int lz = (int)MathF.Floor(g.Position.Z - _thermoGridAnchorWorld.Z) + (dfThermo.SizeZ / 2);
                lx = Math.Clamp(lx, 0, dfThermo.SizeX - 1);
                ly = Math.Clamp(ly, 0, dfThermo.SizeY - 1);
                lz = Math.Clamp(lz, 0, dfThermo.SizeZ - 1);

                if (dfThermo.InBounds(lx, ly, lz))
                {
                    ref DfThermalCell tCell = ref dfThermo.GetCell(lx, ly, lz);
                    float localTargetK = Math.Clamp(
                        g.QuenchWaterTempK + (g.SlagJetGlow01 * 185.0f) + (g.SteamPlumeIntensity01 * 90.0f),
                        AmbientCavernTempK,
                        MaxSlagTempK);
                    float targetUrist = UnifiedCellState.KelvinToUrist(localTargetK);
                    tCell.TemperatureUrist += (targetUrist - tCell.TemperatureUrist) * 0.18f;
                }
            }

            if (fluxBus != null && ((microTickIndex % 8UL) == 0UL || (g.IsSteamSurging && (microTickIndex % 4UL) == 0UL)))
            {
                if (g.HeatRejectedWatts > 300.0f)
                {
                    float thermalMag = Math.Clamp(g.HeatRejectedWatts / 18000.0f, 0.25f, 12.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        g.Position + new Vector3(0.0f, 2.1f, 0.0f),
                        thermalMag,
                        14.0f + (8.0f * g.SteamPlumeIntensity01),
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        FluxSourcePillarId));
                }

                if (g.IsSteamSurging)
                {
                    float hydroMag = Math.Clamp(g.SteamPlumeIntensity01 * 9.5f, 0.35f, 14.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        g.Position + new Vector3(0.0f, 1.8f, 0.0f),
                        hydroMag,
                        12.0f + (10.0f * g.SteamPlumeIntensity01),
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        FluxSourcePillarId));
                }

                if (g.IsQuenchShattering)
                {
                    float shockMag = Math.Clamp(g.ThermalShockRate01 * 6.5f, 0.25f, 9.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        g.Position + new Vector3(0.0f, 0.8f, 0.0f),
                        shockMag,
                        10.0f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        FluxSourcePillarId));
                }
            }

            // 9. Classify operational state
            if (g.TroughSlagClog01 >= 0.78f)
            {
                g.OperationalState = BasaltGranulatorState.SlagChoked;
            }
            else if (g.QuenchWaterMassKg <= 1.5f && pouredSlagKg > 0.0f)
            {
                g.OperationalState = BasaltGranulatorState.TroughDry;
            }
            else if (g.HopperFillFraction01 >= 0.88f)
            {
                g.OperationalState = BasaltGranulatorState.HopperFull;
            }
            else if (g.IsSteamSurging)
            {
                g.OperationalState = BasaltGranulatorState.SteamSurging;
            }
            else if (g.IsQuenchShattering)
            {
                g.OperationalState = BasaltGranulatorState.QuenchShattering;
            }
            else if (g.SieveDrumAngularVelRadPerSec > 0.5f && g.ShatteredFritBufferKg > 0.05f)
            {
                g.OperationalState = BasaltGranulatorState.DrumSifting;
            }
            else if (g.SlagChargeMassKg > 0.05f && g.Mode != BasaltGranulatorMode.Dormant)
            {
                g.OperationalState = BasaltGranulatorState.SluiceWarming;
            }
            else
            {
                g.OperationalState = BasaltGranulatorState.Idle;
            }

            // 10. Emit steam-plume boil-off node
            if (_steamPlumeCount < MaxSteamPlumes &&
                (g.SteamPlumeIntensity01 > 0.06f || g.HeatRejectedWatts > 250.0f))
            {
                float plumeHeight = 1.8f + (3.8f * g.SteamPlumeIntensity01);
                Vector3 plumeOrigin = g.Position + new Vector3(0.0f, 1.45f, 0.0f);
                Vector3 plumeApex = plumeOrigin + new Vector3(0.0f, plumeHeight, 0.0f);
                float pumiceDust = Math.Clamp((g.SieveDrumAngularVelRadPerSec / MaxDrumAngularVelRadPerSec) * 0.45f, 0.0f, 1.0f);

                _steamPlumes[_steamPlumeCount++] = new BasaltSteamPlumeNode
                {
                    GranulatorId = g.GranulatorId,
                    Origin = plumeOrigin,
                    PlumeApex = plumeApex,
                    PlumeTempK = Math.Clamp(g.QuenchWaterTempK + (g.SteamPlumeIntensity01 * 95.0f), AmbientCavernTempK, 620.0f),
                    SteamDensity01 = g.SteamPlumeIntensity01,
                    PumiceDustDensity01 = pumiceDust,
                    UpdraftVelocityMps = 1.8f + (g.SteamPlumeIntensity01 * 11.5f),
                    RadiusMeters = 0.36f + (0.48f * g.SteamPlumeIntensity01),
                    IsActive = 1,
                    IsSteamSurge = g.IsSteamSurging ? (byte)1 : (byte)0,
                    Reserved = 0
                };
            }

            // Aggregate frame summary
            if (g.IsQuenchShattering) quenchingCount++;
            if (g.SieveDrumAngularVelRadPerSec > 0.5f && (g.ShatteredFritBufferKg > 0.05f || g.VolcanicGlassGritKg > 0.05f)) siftingCount++;
            if (g.IsSteamSurging) steamSurgeCount++;

            sumSlagTempK += g.SlagTempK;
            sumWaterTempK += g.QuenchWaterTempK;
            totalGritKg += g.TotalVolcanicGlassGritYieldKg;
            totalMortarKg += g.TotalMortarSandDepositedKg;
            totalSteamKg += g.TotalSteamBoiledKg;
            totalHeatWatts += g.HeatRejectedWatts;
            totalCoupledVoxels += g.CoupledVoxelsCount;
        }

        int activeCount = 0;
        for (int i = 0; i < granulators.Length; i++)
        {
            if (granulators[i].IsActive != 0) activeCount++;
        }

        _latestFrame = new BasaltSlagGranulatorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveGranulatorCount = activeCount,
            QuenchingCount = quenchingCount,
            SiftingCount = siftingCount,
            SteamSurgeCount = steamSurgeCount,
            ActivePlumeCount = _steamPlumeCount,
            MeanSlagTempK = activeCount > 0 ? sumSlagTempK / activeCount : AmbientCavernTempK,
            MeanQuenchWaterTempK = activeCount > 0 ? sumWaterTempK / activeCount : AmbientCavernTempK,
            TotalVolcanicGlassGritKg = totalGritKg,
            TotalMortarSandDepositedKg = totalMortarKg,
            TotalSteamBoiledKg = totalSteamKg,
            TotalHeatRejectedWatts = totalHeatWatts,
            CoupledVoxelsStepped = totalCoupledVoxels
        };

        BasaltSlagGranulatorSnapshot targetSnapshot = _useBufferA ? _backBufferA : _backBufferB;
        _useBufferA = !_useBufferA;
        targetSnapshot.CopyFrom(
            in _latestFrame,
            _granulators.AsSpan(0, _granulatorCount),
            _steamPlumes.AsSpan(0, _steamPlumeCount));
        _snapshotBuffer.Publish(targetSnapshot);
    }

    public void CaptureSnapshot(BasaltSlagGranulatorSnapshot targetBuffer)
    {
        targetBuffer.CopyFrom(
            in _latestFrame,
            _granulators.AsSpan(0, _granulatorCount),
            _steamPlumes.AsSpan(0, _steamPlumeCount));
    }

    private int FindGranulatorIndex(uint granulatorId)
    {
        for (int i = 0; i < _granulatorCount; i++)
        {
            if (_granulators[i].IsActive != 0 && _granulators[i].GranulatorId == granulatorId) return i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetSlagLiquidusTempK(SlagFeedKind kind) => kind switch
    {
        SlagFeedKind.PumiceFrothSlag => 1260.0f,
        SlagFeedKind.ObsidianFritSlag => 1320.0f,
        SlagFeedKind.IronBloomSlag => 1440.0f,
        _ => BasaltSlagLiquidusTempK
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float GetCoarseVolcanicGlassFraction(SlagFeedKind kind) => kind switch
    {
        SlagFeedKind.PumiceFrothSlag => 0.36f,
        SlagFeedKind.ObsidianFritSlag => 0.72f,
        SlagFeedKind.IronBloomSlag => 0.58f,
        _ => 0.54f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId GetMortarSandDepositMaterial(SlagFeedKind kind) => kind switch
    {
        SlagFeedKind.PumiceFrothSlag => MaterialId.SoilWhiteSand,
        _ => MaterialId.SoilSand
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static MaterialId GetGlassGritDepositMaterial(SlagFeedKind kind) => kind switch
    {
        SlagFeedKind.ObsidianFritSlag => MaterialId.RockObsidian,
        SlagFeedKind.PumiceFrothSlag => MaterialId.RockBasalt,
        _ => MaterialId.MineralSlag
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
    private static void GetDirectionalDischargeOffset(
        float yawRad,
        int lateralOffset,
        int forwardOffset,
        out int dx,
        out int dz)
    {
        float cos = MathF.Cos(yawRad);
        float sin = MathF.Sin(yawRad);
        float wx = (lateralOffset * cos) + (forwardOffset * sin);
        float wz = (-lateralOffset * sin) + (forwardOffset * cos);
        dx = (int)MathF.Round(wx);
        dz = (int)MathF.Round(wz);
        if (dx == 0 && dz == 0) dx = 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
