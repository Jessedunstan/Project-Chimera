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
/// Operational regime of a <see cref="WyrmfireBellowsForgeNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum WyrmfireForgeStatus : byte
{
    Cold = 0,
    Drafting = 1,
    EmberCombusting = 2,
    CrucibleSmelting = 3,
    ReadyToTap = 4,
    SlagQuenching = 5,
    TuyereFlareBack = 6
}

/// <summary>
/// Dwarven forge rig archetype driving draft amplification and hearth geometry.
/// </summary>
public enum WyrmfireForgeRig : byte
{
    TwinLeatherBellows = 0,
    RunicWyrmHearth = 1
}

/// <summary>
/// Unmanaged dwarven wyrmfire bellows forge, hearth-ember bed, and mithril crucible state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="WyrmfireBellowsForgeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WyrmfireBellowsForgeNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 DraftDirection;
    public float BellowsDrive01;
    public float StrokeFrequencyHz;
    public float StrokePhaseRad;
    public float LeftBellowsCompression01;
    public float RightBellowsCompression01;
    public float BellowsAirflowM3S;
    public float CavernOxygen01;
    public float TuyereBackPressure01;
    public float EmberBedTempK;
    public float CrucibleTempK;
    public float AmbientTempK;
    public float FuelMassKg;
    public float MithrilOreMassKg;
    public float MoltenMithrilKg;
    public float MoltenSlagKg;
    public float SmeltProgress01;
    public float HeatOutputKw;
    public float TotalTappedMithrilKg;
    public float TotalQuenchedSlagKg;
    public float QuenchSteamRateKgPerSec;
    public float FlareBackIntensity01;
    public uint FlareBackCount;
    public int CoupledVoxelsSampled;
    public int CoupledDfCellsSampled;
    public WyrmfireForgeStatus Status;
    public WyrmfireForgeRig RigMode;
    public byte IsActive;
    public byte ManualTapRequested;
    public byte ManualQuenchRequested;
    public byte ManualFlareBackRequested;
    private ushort _reserved;

    /// <summary>Hearth ember bed temperature in Celsius.</summary>
    public readonly float EmberBedTempC => SimulationConstants.KelvinToCelsius(EmberBedTempK);

    /// <summary>Mithril crucible temperature in Celsius.</summary>
    public readonly float CrucibleTempC => SimulationConstants.KelvinToCelsius(CrucibleTempK);

    /// <summary>True when crucible exceeds mithril melting threshold.</summary>
    public readonly bool IsMolten => CrucibleTempK >= WyrmfireBellowsForgeEngine.MithrilMeltingPointK;

    /// <summary>True when molten mithril is ready to tap into ingots.</summary>
    public readonly bool IsReadyToTap =>
        MoltenMithrilKg >= 0.5f &&
        (Status == WyrmfireForgeStatus.ReadyToTap || CrucibleTempK >= WyrmfireBellowsForgeEngine.MithrilMeltingPointK);

    /// <summary>True while a runic tuyere flare-back surge is actively venting.</summary>
    public readonly bool IsFlaringBack =>
        Status == WyrmfireForgeStatus.TuyereFlareBack || FlareBackIntensity01 > 0.12f;

    /// <summary>True while slag quenching is boiling trough water into steam.</summary>
    public readonly bool IsQuenchingSlag =>
        Status == WyrmfireForgeStatus.SlagQuenching || QuenchSteamRateKgPerSec > 0.05f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="WyrmfireBellowsForgeEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WyrmfireBellowsForgeSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int CombustingCount;
    public int SmeltingCount;
    public int ReadyToTapCount;
    public int QuenchingCount;
    public int FlareBackCount;
    public float TotalAirflowM3S;
    public float MeanCavernOxygen01;
    public float MeanEmberBedTempK;
    public float MeanCrucibleTempK;
    public float TotalFuelMassKg;
    public float TotalMithrilOreKg;
    public float TotalMoltenMithrilKg;
    public float TotalSlagMassKg;
    public float TotalTappedMithrilKg;
    public float TotalQuenchedSlagKg;
    public uint TotalFlareBackCount;
    public int CoupledVoxelsStepped;
    public int CoupledDfCellsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class WyrmfireBellowsForgeSnapshotBuffer
{
    public WyrmfireBellowsForgeSnapshotFrame Frame;
    public readonly WyrmfireBellowsForgeNode[] Nodes =
        new WyrmfireBellowsForgeNode[WyrmfireBellowsForgeEngine.MaxNodes];
    public int NodeCount;
    public float GlobalBellowsDrive01;
    public bool Initialized;

    public void CopyFrom(
        in WyrmfireBellowsForgeSnapshotFrame frame,
        ReadOnlySpan<WyrmfireBellowsForgeNode> sourceNodes,
        float globalBellowsDrive01 = WyrmfireBellowsForgeEngine.DefaultBellowsDrive01)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
        GlobalBellowsDrive01 = globalBellowsDrive01;
        Initialized = true;
    }
}

/// <summary>
/// Pure C# 60 Hz deterministic wyrmfire bellows forge engine.
/// Models twin opposing leather bellows draft strokes, cavern oxygen-draft intake,
/// hearth-ember bed combustion, mithril crucible smelting, water-trough slag quenching,
/// and runic tuyere flare-backs coupled to <see cref="VoxelWorld"/>,
/// <see cref="DfThermodynamicsEngine"/>, and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class WyrmfireBellowsForgeEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 21;

    public const float AmbientCavernTempK = 293.15f;
    public const float MinTempK = 200.0f;
    public const float MaxTempK = 2450.0f;
    public const float IgnitionTempK = 680.0f;
    public const float MithrilMeltingPointK = 1720.0f;
    public const float WyrmfirePeakTempK = 2280.0f;

    public const float DefaultFuelMassKg = 24.0f;
    public const float DefaultMithrilOreKg = 12.0f;
    public const float DefaultBellowsDrive01 = 1.0f;
    public const float MaxBellowsDrive01 = 2.0f;
    public const float MaxFuelMassKg = 240.0f;
    public const float MaxOreMassKg = 180.0f;

    private const float HearthThermalCapacityJPerK = 4_200.0f;
    private const float CrucibleThermalCapacityJPerK = 3_400.0f;
    private const float HearthCoolingCoeffWPerK = 18.0f;
    private const float CrucibleCouplingCoeffWPerK = 95.0f;
    private const float CrucibleLossCoeffWPerK = 3.5f;
    private const float BaseStrokeFrequencyHz = 0.85f;
    private const float MithrilYieldFraction = 0.78f;
    private const float SlagFraction = 0.22f;
    private const float FlareBackTriggerPressure = 0.92f;

    private readonly WyrmfireBellowsForgeNode[] _nodes = new WyrmfireBellowsForgeNode[MaxNodes];
    private readonly float[] _slagDepositAccumKg = new float[MaxNodes];
    private readonly float[] _fluxEmitAccum = new float[MaxNodes];
    private readonly float[] _voxelHeatAccum = new float[MaxNodes];

    private readonly WyrmfireBellowsForgeSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<WyrmfireBellowsForgeSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private int _nodeCount;
    private uint _nextNodeId = 1u;
    private float _globalBellowsDrive01 = DefaultBellowsDrive01;
    private WyrmfireBellowsForgeSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private DfThermodynamicsEngine? _dfThermo;

    public WyrmfireBellowsForgeEngine()
    {
        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalBellowsDrive01 = _globalBellowsDrive01;
        _snapshotBuffer = new DoubleBufferedSnapshot<WyrmfireBellowsForgeSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodeCount;
    public float GlobalBellowsDrive01 => _globalBellowsDrive01;
    public ref readonly WyrmfireBellowsForgeSnapshotFrame LatestFrame => ref _latestFrame;
    public DoubleBufferedSnapshot<WyrmfireBellowsForgeSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<WyrmfireBellowsForgeNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachDfThermodynamics(DfThermodynamicsEngine? dfThermo) => _dfThermo = dfThermo;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_slagDepositAccumKg, 0, _slagDepositAccumKg.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        Array.Clear(_voxelHeatAccum, 0, _voxelHeatAccum.Length);
        _nodeCount = 0;
        _nextNodeId = 1u;
        _globalBellowsDrive01 = DefaultBellowsDrive01;
        _latestFrame = default;
        PublishSnapshotInternal();
    }

    public void SetGlobalBellowsDrive(float drive01)
    {
        if (!float.IsFinite(drive01))
        {
            return;
        }
        _globalBellowsDrive01 = Math.Clamp(drive01, 0.0f, MaxBellowsDrive01);
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].BellowsDrive01 = _globalBellowsDrive01;
            }
        }
    }

    public uint RegisterForge(
        Vector3 position,
        Vector3 draftDirection,
        float initialFuelKg = DefaultFuelMassKg,
        float initialMithrilOreKg = DefaultMithrilOreKg,
        float bellowsDrive01 = DefaultBellowsDrive01,
        WyrmfireForgeRig rigMode = WyrmfireForgeRig.TwinLeatherBellows,
        float initialEmberTempK = 1150.0f)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        Vector3 flatDir = new(
            float.IsFinite(draftDirection.X) ? draftDirection.X : 1.0f,
            0.0f,
            float.IsFinite(draftDirection.Z) ? draftDirection.Z : 0.0f);
        Vector3 safeDir = flatDir.LengthSquared() > 1e-6f
            ? Vector3.Normalize(flatDir)
            : Vector3.UnitX;

        float safeFuel = float.IsFinite(initialFuelKg) ? Math.Clamp(initialFuelKg, 0.0f, MaxFuelMassKg) : DefaultFuelMassKg;
        float safeOre = float.IsFinite(initialMithrilOreKg) ? Math.Clamp(initialMithrilOreKg, 0.0f, MaxOreMassKg) : DefaultMithrilOreKg;
        float safeDrive = float.IsFinite(bellowsDrive01) ? Math.Clamp(bellowsDrive01, 0.0f, MaxBellowsDrive01) : DefaultBellowsDrive01;
        float safeEmberK = float.IsFinite(initialEmberTempK) ? Math.Clamp(initialEmberTempK, MinTempK, MaxTempK) : 1150.0f;

        uint id = _nextNodeId++;
        int slot = _nodeCount;
        _nodes[slot] = new WyrmfireBellowsForgeNode
        {
            NodeId = id,
            Position = safePos,
            DraftDirection = safeDir,
            BellowsDrive01 = safeDrive,
            StrokeFrequencyHz = BaseStrokeFrequencyHz * (0.4f + safeDrive),
            StrokePhaseRad = (slot * 0.85f) % MathF.Tau,
            CavernOxygen01 = 0.85f,
            EmberBedTempK = safeEmberK,
            CrucibleTempK = MathF.Min(safeEmberK, AmbientCavernTempK + 220.0f),
            AmbientTempK = AmbientCavernTempK,
            FuelMassKg = safeFuel,
            MithrilOreMassKg = safeOre,
            RigMode = rigMode,
            Status = safeFuel > 0.0f && safeEmberK >= IgnitionTempK
                ? WyrmfireForgeStatus.EmberCombusting
                : WyrmfireForgeStatus.Cold,
            IsActive = 1
        };

        _slagDepositAccumKg[slot] = 0.0f;
        _fluxEmitAccum[slot] = 0.0f;
        _voxelHeatAccum[slot] = 0.0f;
        _nodeCount++;
        return id;
    }

    public bool TrySetBellowsDrive(uint nodeId, float drive01)
    {
        if (!float.IsFinite(drive01))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].BellowsDrive01 = Math.Clamp(drive01, 0.0f, MaxBellowsDrive01);
        return true;
    }

    public bool TryChargeForge(uint nodeId, float addFuelKg, float addMithrilOreKg)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }

        if (float.IsFinite(addFuelKg) && addFuelKg > 0.0f)
        {
            _nodes[idx].FuelMassKg = Math.Clamp(_nodes[idx].FuelMassKg + addFuelKg, 0.0f, MaxFuelMassKg);
        }
        if (float.IsFinite(addMithrilOreKg) && addMithrilOreKg > 0.0f)
        {
            _nodes[idx].MithrilOreMassKg = Math.Clamp(_nodes[idx].MithrilOreMassKg + addMithrilOreKg, 0.0f, MaxOreMassKg);
        }
        if (_nodes[idx].FuelMassKg > 0.5f && _nodes[idx].EmberBedTempK < IgnitionTempK + 80.0f)
        {
            _nodes[idx].EmberBedTempK = IgnitionTempK + 140.0f;
        }
        return true;
    }

    public int ChargeAllForges(float addFuelKg, float addMithrilOreKg)
    {
        int charged = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0 && TryChargeForge(_nodes[i].NodeId, addFuelKg, addMithrilOreKg))
            {
                charged++;
            }
        }
        return charged;
    }

    public bool TryTapCrucible(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualTapRequested = 1;
        return true;
    }

    public int TapAllReadyCrucibles()
    {
        int tapped = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0 && _nodes[i].MoltenMithrilKg > 0.1f)
            {
                _nodes[i].ManualTapRequested = 1;
                tapped++;
            }
        }
        return tapped;
    }

    public bool TryQuenchSlag(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualQuenchRequested = 1;
        return true;
    }

    public int QuenchAllSlag()
    {
        int queued = 0;
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0 && _nodes[i].MoltenSlagKg > 0.05f)
            {
                _nodes[i].ManualQuenchRequested = 1;
                queued++;
            }
        }
        return queued;
    }

    public bool TryTriggerTuyereFlareBack(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualFlareBackRequested = 1;
        return true;
    }

    public bool TryGetNode(uint nodeId, out WyrmfireBellowsForgeNode node)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            node = default;
            return false;
        }
        node = _nodes[idx];
        return true;
    }

    private int FindNodeIndex(uint nodeId)
    {
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    // ------------------------------------------------------------------------
    // Analytical Twin-Bellows Draft, Hearth Combustion & Tuyere Back-Pressure
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeTwinBellowsAirflow(
        float bellowsDrive01,
        float strokePhaseRad,
        float strokeFreqHz,
        float cavernOxygen01,
        WyrmfireForgeRig rigMode,
        out float leftCompression01,
        out float rightCompression01,
        out float airflowM3S)
    {
        float safeDrive = float.IsFinite(bellowsDrive01) ? Math.Clamp(bellowsDrive01, 0.0f, MaxBellowsDrive01) : 0.0f;
        float safePhase = float.IsFinite(strokePhaseRad) ? strokePhaseRad : 0.0f;
        float safeFreq = float.IsFinite(strokeFreqHz) ? Math.Clamp(strokeFreqHz, 0.0f, 6.0f) : BaseStrokeFrequencyHz;
        float safeO2 = float.IsFinite(cavernOxygen01) ? Math.Clamp(cavernOxygen01, 0.0f, 1.0f) : 0.0f;

        // Opposing 180-degree phase twin leather chambers
        float leftWave = 0.5f * (1.0f + MathF.Sin(safePhase));
        float rightWave = 0.5f * (1.0f + MathF.Sin(safePhase + MathF.PI));

        float amplitude = Math.Clamp(safeDrive * 0.65f, 0.0f, 1.0f);
        leftCompression01 = Math.Clamp(leftWave * amplitude, 0.0f, 1.0f);
        rightCompression01 = Math.Clamp(rightWave * amplitude, 0.0f, 1.0f);

        // Rectified twin-chamber discharge: one chamber compresses while the opposite refills
        float rectifiedPulse = 0.55f + (0.45f * MathF.Abs(MathF.Cos(safePhase)));
        float rigGain = rigMode == WyrmfireForgeRig.RunicWyrmHearth ? 1.25f : 1.0f;
        float rawFlow = 0.42f * safeDrive * (0.5f + 0.5f * safeFreq) * rectifiedPulse * rigGain * safeO2;
        airflowM3S = Math.Clamp(rawFlow, 0.0f, 2.4f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeHearthCombustionTargetTempK(
        float fuelMassKg,
        float airflowM3S,
        float cavernOxygen01,
        WyrmfireForgeRig rigMode)
    {
        if (!float.IsFinite(fuelMassKg) || fuelMassKg <= 0.001f)
        {
            return AmbientCavernTempK;
        }

        float safeFlow = float.IsFinite(airflowM3S) ? Math.Clamp(airflowM3S, 0.0f, 2.4f) : 0.0f;
        float safeO2 = float.IsFinite(cavernOxygen01) ? Math.Clamp(cavernOxygen01, 0.0f, 1.0f) : 0.0f;
        if (safeO2 < 0.08f)
        {
            return AmbientCavernTempK + 85.0f;
        }

        float rigBonusK = rigMode == WyrmfireForgeRig.RunicWyrmHearth ? 140.0f : 0.0f;
        float naturalDraftK = 1220.0f * Math.Clamp(safeO2 / 0.65f, 0.35f, 1.05f);
        float forcedBlastK = safeFlow * 740.0f * safeO2;
        return Math.Clamp(naturalDraftK + forcedBlastK + rigBonusK, AmbientCavernTempK, WyrmfirePeakTempK);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTuyereBackPressure01(
        float airflowM3S,
        float moltenSlagKg,
        float cavernOxygen01,
        float intakeObstruction01,
        float emberTempK)
    {
        float safeFlow = float.IsFinite(airflowM3S) ? Math.Clamp(airflowM3S, 0.0f, 2.4f) : 0.0f;
        float safeSlag = float.IsFinite(moltenSlagKg) ? Math.Clamp(moltenSlagKg, 0.0f, 60.0f) : 0.0f;
        float safeO2 = float.IsFinite(cavernOxygen01) ? Math.Clamp(cavernOxygen01, 0.0f, 1.0f) : 0.0f;
        float safeObs = float.IsFinite(intakeObstruction01) ? Math.Clamp(intakeObstruction01, 0.0f, 1.0f) : 0.0f;
        float safeTemp = float.IsFinite(emberTempK) ? Math.Clamp(emberTempK, MinTempK, MaxTempK) : AmbientCavernTempK;

        float slagChoke = Math.Clamp(safeSlag / 7.5f, 0.0f, 0.85f);
        float thermalExpansion = MathF.Max(0.0f, (safeTemp - 1750.0f) / 600.0f) * 0.45f;
        float overblow = MathF.Max(0.0f, safeFlow - 0.92f) * 0.42f;
        float pressure = (safeFlow * (0.28f + slagChoke + (0.45f * safeObs)) * (0.5f + 0.5f * safeO2)) +
                         thermalExpansion +
                         overblow;
        return Math.Clamp(pressure, 0.0f, 1.5f);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public WyrmfireBellowsForgeSnapshotFrame Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld = null,
        DfThermodynamicsEngine? dfThermo = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        dfThermo ??= _dfThermo;

        int activeCount = 0;
        int combustingCount = 0;
        int smeltingCount = 0;
        int readyToTapCount = 0;
        int quenchingCount = 0;
        int flareBackCount = 0;
        float totalAirflow = 0.0f;
        float sumOxygen = 0.0f;
        float sumEmberK = 0.0f;
        float sumCrucibleK = 0.0f;
        float totalFuel = 0.0f;
        float totalOre = 0.0f;
        float totalMoltenMithril = 0.0f;
        float totalSlag = 0.0f;
        float totalTapped = 0.0f;
        float totalQuenched = 0.0f;
        uint totalFlareCount = 0u;
        int coupledVoxels = 0;
        int coupledDfCells = 0;

        Span<WyrmfireBellowsForgeNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref WyrmfireBellowsForgeNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            // 1. Cavern oxygen-draft intake & ambient neighborhood sampling (VoxelWorld)
            SampleCavernDraftEnvironment(
                in node,
                voxelWorld,
                out float envTempK,
                out float cavernO2,
                out float obstruction01,
                out int hasQuenchWater,
                out int voxelsSampled);

            // Sample DfThermodynamicsEngine local cell temperature if coupled
            int dfTouched = 0;
            if (dfThermo != null && dfThermo.SizeX > 0 && dfThermo.SizeY > 0 && dfThermo.SizeZ > 0)
            {
                int gx = PositiveMod((int)MathF.Floor(node.Position.X), dfThermo.SizeX);
                int gy = Math.Clamp((int)MathF.Floor(node.Position.Y), 0, dfThermo.SizeY - 1);
                int gz = PositiveMod((int)MathF.Floor(node.Position.Z), dfThermo.SizeZ);
                ref DfThermalCell hearthCell = ref dfThermo.GetCell(gx, gy, gz);
                float dfTempK = UnifiedCellState.UristToKelvin(hearthCell.TemperatureUrist);
                if (float.IsFinite(dfTempK) && dfTempK > 1.0f)
                {
                    envTempK = voxelWorld != null ? 0.5f * (envTempK + dfTempK) : dfTempK;
                }
            }

            // Sample CausalFluxBus external Thermal / Hydrology / Shockwave disturbances
            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    envTempK = Math.Clamp(envTempK + MathF.Min(180.0f, thermalFlux * 12.0f), MinTempK, 1400.0f);
                }

                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    cavernO2 = Math.Clamp(cavernO2 - MathF.Min(0.75f, hydroFlux * 0.25f), 0.04f, 1.0f);
                    envTempK = Math.Clamp(envTempK - MathF.Min(45.0f, hydroFlux * 6.0f), MinTempK, 1400.0f);
                }
            }

            node.AmbientTempK = Math.Clamp(envTempK, MinTempK, 1400.0f);
            node.CavernOxygen01 = cavernO2;
            node.CoupledVoxelsSampled = voxelsSampled;
            coupledVoxels += voxelsSampled;

            // 2. Twin leather bellows opposing draft stroke integration
            float targetFreq = node.BellowsDrive01 > 0.02f
                ? BaseStrokeFrequencyHz * (0.45f + node.BellowsDrive01 * 0.75f)
                : 0.0f;
            node.StrokeFrequencyHz = targetFreq;
            if (targetFreq > 0.0f)
            {
                node.StrokePhaseRad = (node.StrokePhaseRad + (MathF.Tau * targetFreq * FixedDeltaTime)) % MathF.Tau;
            }

            ComputeTwinBellowsAirflow(
                node.BellowsDrive01,
                node.StrokePhaseRad,
                node.StrokeFrequencyHz,
                cavernO2,
                node.RigMode,
                out float leftComp,
                out float rightComp,
                out float airflowM3S);

            node.LeftBellowsCompression01 = leftComp;
            node.RightBellowsCompression01 = rightComp;
            node.BellowsAirflowM3S = airflowM3S;

            // 3. Hearth-ember bed combustion & fuel burn
            bool hasFuel = node.FuelMassKg > 0.001f;
            bool emberLit = node.EmberBedTempK >= IgnitionTempK || node.AmbientTempK >= IgnitionTempK;

            if (hasFuel && !emberLit && airflowM3S > 0.15f && node.EmberBedTempK > 450.0f)
            {
                // Bellows draft fans smoldering coals across ignition threshold
                node.EmberBedTempK += 120.0f * airflowM3S * FixedDeltaTime;
                emberLit = node.EmberBedTempK >= IgnitionTempK;
            }

            float targetEmberK = (hasFuel && emberLit)
                ? ComputeHearthCombustionTargetTempK(node.FuelMassKg, airflowM3S, cavernO2, node.RigMode)
                : node.AmbientTempK;

            float burnRateKgPerSec = 0.0f;
            float combustionHeatW = 0.0f;
            if (hasFuel && emberLit && cavernO2 >= 0.08f)
            {
                burnRateKgPerSec = (0.014f + (0.068f * airflowM3S)) * Math.Clamp(cavernO2, 0.1f, 1.0f);
                float burnedKg = MathF.Min(node.FuelMassKg, burnRateKgPerSec * FixedDeltaTime);
                node.FuelMassKg = MathF.Max(0.0f, node.FuelMassKg - burnedKg);

                float burnFraction = burnRateKgPerSec > 1e-6f
                    ? Math.Clamp(burnedKg / (burnRateKgPerSec * FixedDeltaTime), 0.0f, 1.0f)
                    : 0.0f;
                float steadyLossAtTargetW = (HearthCoolingCoeffWPerK + CrucibleLossCoeffWPerK) *
                                            MathF.Max(0.0f, targetEmberK - node.AmbientTempK);
                float blastDriveW = MathF.Max(0.0f, targetEmberK - node.EmberBedTempK) * 140.0f;
                combustionHeatW = (steadyLossAtTargetW + blastDriveW) * burnFraction;
            }

            float hearthCoolingW = HearthCoolingCoeffWPerK * (node.EmberBedTempK - node.AmbientTempK);
            float crucibleTransferW = CrucibleCouplingCoeffWPerK * (node.EmberBedTempK - node.CrucibleTempK);
            float netHearthW = combustionHeatW - hearthCoolingW - crucibleTransferW;

            node.EmberBedTempK = Math.Clamp(
                node.EmberBedTempK + ((netHearthW / HearthThermalCapacityJPerK) * FixedDeltaTime),
                MinTempK,
                MaxTempK);

            float crucibleLossW = CrucibleLossCoeffWPerK * (node.CrucibleTempK - node.AmbientTempK);
            float netCrucibleW = crucibleTransferW - crucibleLossW;
            node.CrucibleTempK = Math.Clamp(
                node.CrucibleTempK + ((netCrucibleW / CrucibleThermalCapacityJPerK) * FixedDeltaTime),
                MinTempK,
                MaxTempK);

            node.HeatOutputKw = MathF.Max(0.0f, (hearthCoolingW + crucibleLossW) * 0.001f);

            // 4. Mithril crucible smelting & molten/slag separation
            if (node.CrucibleTempK >= MithrilMeltingPointK && node.MithrilOreMassKg > 0.001f)
            {
                float excessK = node.CrucibleTempK - MithrilMeltingPointK;
                float smeltRateKgPerSec = Math.Clamp(0.24f + (excessK * 0.0022f), 0.18f, 1.65f);
                float smeltedKg = MathF.Min(node.MithrilOreMassKg, smeltRateKgPerSec * FixedDeltaTime);
                node.MithrilOreMassKg = MathF.Max(0.0f, node.MithrilOreMassKg - smeltedKg);
                node.MoltenMithrilKg += smeltedKg * MithrilYieldFraction;
                node.MoltenSlagKg += smeltedKg * SlagFraction;
            }

            float totalChargeKg = node.MithrilOreMassKg + (node.MoltenMithrilKg / MithrilYieldFraction);
            node.SmeltProgress01 = totalChargeKg > 0.01f
                ? Math.Clamp((node.MoltenMithrilKg / MithrilYieldFraction) / totalChargeKg, 0.0f, 1.0f)
                : (node.MoltenMithrilKg >= 0.1f ? 1.0f : 0.0f);

            // Manual crucible tapping -> harvests molten mithril ingots and queues slag quench
            if (node.ManualTapRequested != 0)
            {
                node.ManualTapRequested = 0;
                if (node.MoltenMithrilKg > 0.05f)
                {
                    node.TotalTappedMithrilKg += node.MoltenMithrilKg;
                    node.MoltenMithrilKg = 0.0f;
                    if (node.MoltenSlagKg > 0.05f)
                    {
                        node.ManualQuenchRequested = 1;
                    }
                }
            }

            // 5. Slag quenching coupled to VoxelWorld water trough, DfThermodynamics & CausalFluxBus
            bool activelyQuenching = node.ManualQuenchRequested != 0 || node.MoltenSlagKg >= 6.0f;
            float quenchSteamRate = 0.0f;
            if (activelyQuenching && node.MoltenSlagKg > 0.01f)
            {
                float quenchRateKgPerSec = hasQuenchWater > 0 ? 3.2f : 1.15f;
                float quenchedKg = MathF.Min(node.MoltenSlagKg, quenchRateKgPerSec * FixedDeltaTime);
                node.MoltenSlagKg = MathF.Max(0.0f, node.MoltenSlagKg - quenchedKg);
                node.TotalQuenchedSlagKg += quenchedKg;
                quenchSteamRate = quenchedKg / FixedDeltaTime * (hasQuenchWater > 0 ? 0.65f : 0.12f);

                _slagDepositAccumKg[i] += quenchedKg;
                if (voxelWorld != null)
                {
                    CoupleSlagQuenchToVoxels(in node, ref _slagDepositAccumKg[i], voxelWorld, microTickIndex);
                }

                if (dfThermo != null && dfThermo.SizeX > 0 && dfThermo.SizeY > 0 && dfThermo.SizeZ > 0)
                {
                    int qx = PositiveMod((int)MathF.Floor(node.Position.X + node.DraftDirection.Z), dfThermo.SizeX);
                    int qy = Math.Clamp((int)MathF.Floor(node.Position.Y), 0, dfThermo.SizeY - 1);
                    int qz = PositiveMod((int)MathF.Floor(node.Position.Z - node.DraftDirection.X), dfThermo.SizeZ);
                    ref DfThermalCell quenchCell = ref dfThermo.GetCell(qx, qy, qz);
                    if (!quenchCell.IsInsulated)
                    {
                        float cap = MathF.Max(100.0f, quenchCell.SpecificHeat);
                        float dUrist = (quenchedKg * 14_000.0f * 1.8f) / cap;
                        quenchCell.TemperatureUrist = Math.Clamp(quenchCell.TemperatureUrist + dUrist, 5000.0f, 42000.0f);
                        dfTouched++;
                    }
                }

                if (node.MoltenSlagKg <= 0.01f)
                {
                    node.ManualQuenchRequested = 0;
                }
            }
            else
            {
                node.ManualQuenchRequested = 0;
            }
            node.QuenchSteamRateKgPerSec = quenchSteamRate;

            // 6. Runic tuyere flare-backs (clogged slag, blocked draft, or extreme overblow)
            float targetBackPressure = ComputeTuyereBackPressure01(
                airflowM3S,
                node.MoltenSlagKg,
                cavernO2,
                obstruction01,
                node.EmberBedTempK);
            node.TuyereBackPressure01 += (targetBackPressure - node.TuyereBackPressure01) * Math.Clamp(4.5f * FixedDeltaTime, 0.0f, 1.0f);

            bool manualFlare = node.ManualFlareBackRequested != 0;
            node.ManualFlareBackRequested = 0;

            bool triggerFlare = manualFlare ||
                                (node.TuyereBackPressure01 >= FlareBackTriggerPressure && node.EmberBedTempK > IgnitionTempK);

            if (triggerFlare)
            {
                node.FlareBackIntensity01 = 1.0f;
                node.FlareBackCount++;
                node.TuyereBackPressure01 = MathF.Max(0.25f, node.TuyereBackPressure01 - 0.55f);
                node.FuelMassKg = MathF.Max(0.0f, node.FuelMassKg - 0.25f);

                if (voxelWorld != null)
                {
                    PulseTuyereFlareBackVoxels(in node, voxelWorld);
                }

                if (dfThermo != null && dfThermo.SizeX > 0 && dfThermo.SizeY > 0 && dfThermo.SizeZ > 0)
                {
                    int fx = PositiveMod((int)MathF.Floor(node.Position.X), dfThermo.SizeX);
                    int fy = Math.Clamp((int)MathF.Floor(node.Position.Y), 0, dfThermo.SizeY - 1);
                    int fz = PositiveMod((int)MathF.Floor(node.Position.Z), dfThermo.SizeZ);
                    ref DfThermalCell flareCell = ref dfThermo.GetCell(fx, fy, fz);
                    if (!flareCell.IsInsulated)
                    {
                        flareCell.TemperatureUrist = Math.Clamp(flareCell.TemperatureUrist + 650.0f, 5000.0f, 45000.0f);
                        dfTouched++;
                    }
                }

                if (fluxBus != null)
                {
                    Vector3 tuyereMouth = node.Position + (node.DraftDirection * 1.1f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        tuyereMouth,
                        9.5f,
                        7.5f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        tuyereMouth,
                        6.8f,
                        6.0f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        SourcePillarId));
                }
            }
            else
            {
                node.FlareBackIntensity01 = Math.Clamp(node.FlareBackIntensity01 - (1.35f * FixedDeltaTime), 0.0f, 1.0f);
            }

            // 7. Continuous DfThermodynamicsEngine & CausalFluxBus hearth thermal coupling
            if (dfThermo != null && dfThermo.SizeX > 0 && dfThermo.SizeY > 0 && dfThermo.SizeZ > 0 && node.HeatOutputKw > 0.02f)
            {
                int gx = PositiveMod((int)MathF.Floor(node.Position.X), dfThermo.SizeX);
                int gy = Math.Clamp((int)MathF.Floor(node.Position.Y), 0, dfThermo.SizeY - 1);
                int gz = PositiveMod((int)MathF.Floor(node.Position.Z), dfThermo.SizeZ);
                ref DfThermalCell hearthCell = ref dfThermo.GetCell(gx, gy, gz);
                if (!hearthCell.IsInsulated)
                {
                    float cap = MathF.Max(100.0f, hearthCell.SpecificHeat);
                    float dUrist = (node.HeatOutputKw * 1000.0f * FixedDeltaTime * 1.8f) / cap;
                    hearthCell.TemperatureUrist = Math.Clamp(hearthCell.TemperatureUrist + dUrist, 5000.0f, 45000.0f);
                    dfTouched++;
                }
            }

            if (voxelWorld != null && node.EmberBedTempK > 900.0f)
            {
                _voxelHeatAccum[i] += node.HeatOutputKw * FixedDeltaTime;
                if (_voxelHeatAccum[i] >= 0.45f)
                {
                    _voxelHeatAccum[i] -= 0.45f;
                    WarmAdjacentHearthVoxel(in node, voxelWorld);
                }
            }

            if (fluxBus != null)
            {
                if (quenchSteamRate > 0.05f)
                {
                    _fluxEmitAccum[i] += (1.2f + quenchSteamRate * 0.25f) * FixedDeltaTime;
                    if (_fluxEmitAccum[i] >= 0.35f)
                    {
                        _fluxEmitAccum[i] -= 0.35f;
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            Math.Clamp(quenchSteamRate * 1.8f, 1.2f, 8.5f),
                            5.5f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            SourcePillarId));
                    }
                }
                else if (node.HeatOutputKw >= 1.5f && (microTickIndex % 15UL) == 0UL)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        Math.Clamp(node.HeatOutputKw * 0.35f, 0.5f, 6.5f),
                        5.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                }
            }

            node.CoupledDfCellsSampled = dfTouched;
            coupledDfCells += dfTouched;

            // 8. Operational status classification
            if (node.FlareBackIntensity01 > 0.15f)
            {
                node.Status = WyrmfireForgeStatus.TuyereFlareBack;
                flareBackCount++;
            }
            else if (quenchSteamRate > 0.05f)
            {
                node.Status = WyrmfireForgeStatus.SlagQuenching;
                quenchingCount++;
            }
            else if (node.MoltenMithrilKg >= 0.5f && node.MithrilOreMassKg < 0.05f)
            {
                node.Status = WyrmfireForgeStatus.ReadyToTap;
                readyToTapCount++;
            }
            else if (node.CrucibleTempK >= MithrilMeltingPointK && node.MithrilOreMassKg > 0.001f)
            {
                node.Status = WyrmfireForgeStatus.CrucibleSmelting;
                smeltingCount++;
            }
            else if (hasFuel && node.EmberBedTempK >= IgnitionTempK)
            {
                node.Status = WyrmfireForgeStatus.EmberCombusting;
                combustingCount++;
            }
            else if (airflowM3S > 0.05f)
            {
                node.Status = WyrmfireForgeStatus.Drafting;
            }
            else
            {
                node.Status = WyrmfireForgeStatus.Cold;
            }

            totalAirflow += node.BellowsAirflowM3S;
            sumOxygen += node.CavernOxygen01;
            sumEmberK += node.EmberBedTempK;
            sumCrucibleK += node.CrucibleTempK;
            totalFuel += node.FuelMassKg;
            totalOre += node.MithrilOreMassKg;
            totalMoltenMithril += node.MoltenMithrilKg;
            totalSlag += node.MoltenSlagKg;
            totalTapped += node.TotalTappedMithrilKg;
            totalQuenched += node.TotalQuenchedSlagKg;
            totalFlareCount += node.FlareBackCount;
        }

        _latestFrame = new WyrmfireBellowsForgeSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            CombustingCount = combustingCount,
            SmeltingCount = smeltingCount,
            ReadyToTapCount = readyToTapCount,
            QuenchingCount = quenchingCount,
            FlareBackCount = flareBackCount,
            TotalAirflowM3S = totalAirflow,
            MeanCavernOxygen01 = activeCount > 0 ? sumOxygen / activeCount : 0.0f,
            MeanEmberBedTempK = activeCount > 0 ? sumEmberK / activeCount : AmbientCavernTempK,
            MeanCrucibleTempK = activeCount > 0 ? sumCrucibleK / activeCount : AmbientCavernTempK,
            TotalFuelMassKg = totalFuel,
            TotalMithrilOreKg = totalOre,
            TotalMoltenMithrilKg = totalMoltenMithril,
            TotalSlagMassKg = totalSlag,
            TotalTappedMithrilKg = totalTapped,
            TotalQuenchedSlagKg = totalQuenched,
            TotalFlareBackCount = totalFlareCount,
            CoupledVoxelsStepped = coupledVoxels,
            CoupledDfCellsStepped = coupledDfCells
        };

        PublishSnapshotInternal();
        return _latestFrame;
    }

    public void CaptureSnapshot(WyrmfireBellowsForgeSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount), _globalBellowsDrive01);
    }

    private void PublishSnapshotInternal()
    {
        _snapshotBufferIdx ^= 1;
        WyrmfireBellowsForgeSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount), _globalBellowsDrive01);
        _snapshotBuffer.Publish(next);
    }

    private static void SampleCavernDraftEnvironment(
        in WyrmfireBellowsForgeNode node,
        VoxelWorld? voxelWorld,
        out float envTempK,
        out float cavernOxygen01,
        out float intakeObstruction01,
        out int waterVoxelsNearby,
        out int sampledCount)
    {
        if (voxelWorld == null)
        {
            envTempK = AmbientCavernTempK;
            cavernOxygen01 = 0.88f;
            intakeObstruction01 = 0.05f;
            waterVoxelsNearby = 0;
            sampledCount = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int airCount = 0;
        int waterCount = 0;
        int magmaCount = 0;
        float tempSum = 0.0f;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                    count++;
                    tempSum += v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;

                    if (v.IsAir)
                    {
                        airCount++;
                    }
                    else if (v.Material == MaterialId.LiquidWater)
                    {
                        waterCount++;
                    }
                    else if (v.Material == MaterialId.LiquidMagma)
                    {
                        magmaCount++;
                    }
                }
            }
        }

        // Check tuyere outlet and bellows intake along DraftDirection
        int frontX = cx + (int)MathF.Round(node.DraftDirection.X);
        int frontZ = cz + (int)MathF.Round(node.DraftDirection.Z);
        int backX = cx - (int)MathF.Round(node.DraftDirection.X);
        int backZ = cz - (int)MathF.Round(node.DraftDirection.Z);

        Voxel frontVoxel = voxelWorld.GetVoxel(frontX, cy, frontZ);
        Voxel backVoxel = voxelWorld.GetVoxel(backX, cy, backZ);

        float frontBlocked = frontVoxel.IsSolid ? 0.55f : 0.0f;
        float backBlocked = 0.0f;
        if (backVoxel.IsSolid)
        {
            backBlocked = 0.40f;
        }
        else if (backVoxel.IsFluid)
        {
            backBlocked = 0.35f;
        }

        float airFraction = count > 0 ? airCount / (float)count : 0.5f;
        // A single lateral quench trough voxel is standard forge gear; 2+ water voxels flood the draft chamber
        float floodPenalty = waterCount <= 1
            ? waterCount * 0.02f
            : Math.Clamp(waterCount * 0.20f, 0.0f, 0.85f);

        envTempK = count > 0 ? Math.Clamp(tempSum / count + (magmaCount * 22.0f), MinTempK, 1400.0f) : AmbientCavernTempK;
        cavernOxygen01 = Math.Clamp((0.20f + airFraction * 0.95f) - floodPenalty - (backBlocked * 0.5f), 0.04f, 1.0f);
        intakeObstruction01 = Math.Clamp(frontBlocked + backBlocked + (airCount == 0 ? 0.35f : 0.0f), 0.0f, 1.0f);
        waterVoxelsNearby = waterCount;
        sampledCount = count;
    }

    private static void CoupleSlagQuenchToVoxels(
        in WyrmfireBellowsForgeNode node,
        ref float slagDepositAccumKg,
        VoxelWorld voxelWorld,
        ulong microTickIndex)
    {
        if ((microTickIndex % 4UL) != 0UL)
        {
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        // Quench trough sits laterally beside the hearth
        int qx = cx + (int)MathF.Round(node.DraftDirection.Z);
        int qz = cz - (int)MathF.Round(node.DraftDirection.X);

        Voxel trough = voxelWorld.GetVoxel(qx, cy, qz);
        if (trough.Material == MaterialId.LiquidWater)
        {
            ushort heatedK = (ushort)Math.Clamp(trough.TemperatureK + 18, 280, 373);
            int remainingVol = trough.FluidVolume - 18;
            if (remainingVol <= 12)
            {
                if (slagDepositAccumKg >= 1.5f)
                {
                    voxelWorld.SetVoxel(qx, cy, qz, Voxel.CreateSolid(MaterialId.MineralSlag, 460));
                    slagDepositAccumKg = MathF.Max(0.0f, slagDepositAccumKg - 1.5f);
                }
                else
                {
                    voxelWorld.SetVoxel(qx, cy, qz, Voxel.Air);
                }
            }
            else
            {
                voxelWorld.SetVoxel(qx, cy, qz, new Voxel(
                    trough.Material,
                    heatedK,
                    trough.Bioluminescence,
                    trough.Flags,
                    trough.LightLevel,
                    (byte)remainingVol,
                    trough.Sliders));
            }
        }
        else if (trough.IsAir && slagDepositAccumKg >= 2.5f)
        {
            voxelWorld.SetVoxel(qx, cy, qz, Voxel.CreateSolid(MaterialId.MineralSlag, 520));
            slagDepositAccumKg = MathF.Max(0.0f, slagDepositAccumKg - 2.5f);
        }
    }

    private static void PulseTuyereFlareBackVoxels(in WyrmfireBellowsForgeNode node, VoxelWorld voxelWorld)
    {
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int fx = cx + (int)MathF.Round(node.DraftDirection.X);
        int fz = cz + (int)MathF.Round(node.DraftDirection.Z);

        Voxel v = voxelWorld.GetVoxel(fx, cy, fz);
        if (v.IsSolid)
        {
            byte curStrain = v.CustomData.StrainQuantum;
            byte nextStrain = (byte)Math.Min(15, curStrain + 2);
            if (nextStrain != curStrain)
            {
                voxelWorld.SetVoxelStrainQuantum(fx, cy, fz, nextStrain);
            }
        }
    }

    private static void WarmAdjacentHearthVoxel(in WyrmfireBellowsForgeNode node, VoxelWorld voxelWorld)
    {
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        Voxel baseVoxel = voxelWorld.GetVoxel(cx, cy - 1, cz);
        if (baseVoxel.IsSolid && baseVoxel.TemperatureK < 850)
        {
            ushort warmedK = (ushort)Math.Clamp(baseVoxel.TemperatureK + 4, 240, 850);
            voxelWorld.SetVoxel(cx, cy - 1, cz, new Voxel(
                baseVoxel.Material,
                warmedK,
                baseVoxel.Bioluminescence,
                baseVoxel.Flags,
                baseVoxel.LightLevel,
                baseVoxel.FluidVolume,
                baseVoxel.Sliders));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int PositiveMod(int value, int modulus)
    {
        int r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
