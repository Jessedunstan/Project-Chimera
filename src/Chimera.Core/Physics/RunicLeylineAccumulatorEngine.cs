using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational regime of a <see cref="RunicLeylineAccumulatorNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum RunicLeylineAccumulatorStatus : byte
{
    Dormant = 0,
    EarthVeinSeeping = 1,
    CrystalSaturated = 2,
    SurgeDischarging = 3,
    ManaOverflowVenting = 4
}

/// <summary>
/// Structural dwarven rig configuration of a <see cref="RunicLeylineAccumulatorNode"/>.
/// </summary>
public enum RunicLeylineReservoirRig : byte
{
    EarthVeinPylon = 0,
    SurgeDischargeBell = 1
}

/// <summary>
/// Unmanaged runic leyline accumulator &amp; earth-vein aether reservoir state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="RunicLeylineAccumulatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunicLeylineAccumulatorNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 VeinDirection;
    public float MaxCapacityAether;
    public float StoredAether;
    public float SurgeTriggerRatio;
    public float OverflowThresholdAether;
    public float EarthVeinSeepageRate;
    public float VeinConductivity;
    public float CrystalSaturation01;
    public float BellResonance01;
    public float SurgeDischargeRate;
    public float ManaOverflowVentRate;
    public float TotalDischargedAether;
    public float CrystalCoreTempK;
    public float AmbientTempK;
    public int CoupledVoxelsSampled;
    public int VeinTapsActivated;
    public RunicLeylineAccumulatorStatus Status;
    public RunicLeylineReservoirRig RigMode;
    public byte IsActive;
    public byte ManualDischargeRequested;

    /// <summary>Crystal core temperature in Celsius.</summary>
    public readonly float CrystalCoreTempC => SimulationConstants.KelvinToCelsius(CrystalCoreTempK);

    /// <summary>Linear fill ratio relative to maximum crystal reservoir capacity.</summary>
    public readonly float NormalizedFillRatio => MaxCapacityAether > 1e-4f
        ? Math.Clamp(StoredAether / MaxCapacityAether, 0.0f, 1.35f)
        : 0.0f;

    /// <summary>True when rune-crystal lattice approaches full saturation.</summary>
    public readonly bool IsSaturated => CrystalSaturation01 >= 0.78f;

    /// <summary>True while actively ringing a controlled surge discharge.</summary>
    public readonly bool IsDischarging => Status == RunicLeylineAccumulatorStatus.SurgeDischarging;

    /// <summary>True while excess pressure vents into the surrounding mana-well.</summary>
    public readonly bool IsOverflowVenting => Status == RunicLeylineAccumulatorStatus.ManaOverflowVenting;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="RunicLeylineAccumulatorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RunicLeylineAccumulatorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int SeepingCount;
    public int SaturatedCount;
    public int DischargingCount;
    public int OverflowVentingCount;
    public float TotalStoredAether;
    public float TotalSeepageRate;
    public float TotalSurgeDischargeRate;
    public float TotalManaOverflowVentRate;
    public float TotalDischargedAether;
    public float MeanCrystalSaturation01;
    public float MeanCrystalCoreTempK;
    public int CoupledVoxelsStepped;
    public int VeinTapsThisTick;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class RunicLeylineAccumulatorSnapshotBuffer
{
    public RunicLeylineAccumulatorSnapshotFrame Frame;
    public readonly RunicLeylineAccumulatorNode[] Nodes =
        new RunicLeylineAccumulatorNode[RunicLeylineAccumulatorEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in RunicLeylineAccumulatorSnapshotFrame frame,
        ReadOnlySpan<RunicLeylineAccumulatorNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation runic leyline accumulator engine.
/// Models earth-vein aether seepage, nonlinear rune-crystal saturation, surge discharge bell
/// resonance, and mana-well overflow venting coupled to <see cref="VoxelWorld"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class RunicLeylineAccumulatorEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 19;

    public const float AmbientCavernTempK = 288.15f;
    public const float MinTempK = 210.0f;
    public const float MaxTempK = 740.0f;
    public const float DefaultMaxCapacityAether = 120.0f;
    public const float MinCapacityAether = 20.0f;
    public const float MaxCapacityAetherLimit = 600.0f;
    public const float BaseSeepageRate = 7.5f;
    public const float CrystalThermalCapacity = 2_100.0f;
    public const float CrystalCoolingCoeff = 24.0f;
    public const float OverflowHeadroomRatio = 1.08f;

    private readonly RunicLeylineAccumulatorNode[] _nodes = new RunicLeylineAccumulatorNode[MaxNodes];
    private readonly float[] _veinTapAccum = new float[MaxNodes];
    private readonly float[] _fluxEmitAccum = new float[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalSeepageScale = 1.0f;
    private RunicLeylineAccumulatorSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalSeepageScale => _globalSeepageScale;
    public ref readonly RunicLeylineAccumulatorSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<RunicLeylineAccumulatorNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_veinTapAccum, 0, _veinTapAccum.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalSeepageScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalSeepageScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }
        _globalSeepageScale = Math.Clamp(scale, 0.0f, 4.0f);
    }

    public uint RegisterAccumulator(
        Vector3 position,
        Vector3 veinDirection,
        float maxCapacityAether = DefaultMaxCapacityAether,
        float surgeTriggerRatio = 0.85f,
        RunicLeylineReservoirRig rigMode = RunicLeylineReservoirRig.EarthVeinPylon)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0;
        }

        Vector3 safeDir = veinDirection.LengthSquared() > 1e-6f
            ? Vector3.Normalize(veinDirection)
            : Vector3.UnitX;

        float safeCap = float.IsFinite(maxCapacityAether)
            ? Math.Clamp(maxCapacityAether, MinCapacityAether, MaxCapacityAetherLimit)
            : DefaultMaxCapacityAether;

        float safeTrigger = float.IsFinite(surgeTriggerRatio)
            ? Math.Clamp(surgeTriggerRatio, 0.35f, 0.98f)
            : 0.85f;

        uint id = _nextNodeId++;
        ref RunicLeylineAccumulatorNode node = ref _nodes[_nodeCount];
        node = new RunicLeylineAccumulatorNode
        {
            NodeId = id,
            Position = position,
            VeinDirection = safeDir,
            MaxCapacityAether = safeCap,
            StoredAether = 0.0f,
            SurgeTriggerRatio = safeTrigger,
            OverflowThresholdAether = safeCap * OverflowHeadroomRatio,
            VeinConductivity = 1.0f,
            CrystalCoreTempK = AmbientCavernTempK,
            AmbientTempK = AmbientCavernTempK,
            RigMode = rigMode,
            Status = RunicLeylineAccumulatorStatus.Dormant,
            IsActive = 1,
            ManualDischargeRequested = 0
        };

        _veinTapAccum[_nodeCount] = 0.0f;
        _fluxEmitAccum[_nodeCount] = 0.0f;
        _nodeCount++;
        return id;
    }

    public bool TryTriggerDischarge(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0 || _nodes[idx].IsActive == 0)
        {
            return false;
        }
        _nodes[idx].ManualDischargeRequested = 1;
        return true;
    }

    public void TriggerAllDischarges()
    {
        for (int i = 0; i < _nodeCount; i++)
        {
            if (_nodes[i].IsActive != 0)
            {
                _nodes[i].ManualDischargeRequested = 1;
            }
        }
    }

    public bool TrySetSurgeTriggerRatio(uint nodeId, float surgeTriggerRatio)
    {
        if (!float.IsFinite(surgeTriggerRatio))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].SurgeTriggerRatio = Math.Clamp(surgeTriggerRatio, 0.35f, 0.98f);
        return true;
    }

    public bool TrySetRigMode(uint nodeId, RunicLeylineReservoirRig rigMode)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].RigMode = rigMode;
        return true;
    }

    public bool TryGetNode(uint nodeId, out RunicLeylineAccumulatorNode node)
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
    // Analytical Earth-Vein Seepage, Crystal Saturation & Surge Bell Physics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeEarthVeinSeepageRate(
        float depthElevationMeters,
        float veinConductivity,
        float crustalStrainEnergy,
        float moisture01,
        RunicLeylineReservoirRig rigMode)
    {
        float safeY = float.IsFinite(depthElevationMeters) ? depthElevationMeters : 0.0f;
        float safeCond = float.IsFinite(veinConductivity) ? Math.Clamp(veinConductivity, 0.25f, 3.5f) : 1.0f;
        float safeStrain = float.IsFinite(crustalStrainEnergy) ? Math.Clamp(crustalStrainEnergy, 0.0f, 8.0f) : 0.0f;
        float safeMoist = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.0f;

        // Deeper subterranean strata tap stronger telluric earth-vein currents
        float depthFactor = Math.Clamp(1.0f + MathF.Max(0.0f, -safeY * 0.018f), 0.75f, 2.4f);
        float rigGain = rigMode == RunicLeylineReservoirRig.EarthVeinPylon ? 1.18f : 0.94f;
        float strainBoost = 1.0f + (0.28f * safeStrain);
        float dampBoost = 1.0f + (0.16f * safeMoist);

        float rate = BaseSeepageRate * depthFactor * safeCond * rigGain * strainBoost * dampBoost;
        return Math.Clamp(rate, 0.0f, 95.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCrystalSaturationCurve(float storedAether, float maxCapacityAether)
    {
        if (!float.IsFinite(storedAether) || !float.IsFinite(maxCapacityAether) || maxCapacityAether <= 1e-4f || storedAether <= 0.0f)
        {
            return 0.0f;
        }

        float ratio = Math.Clamp(storedAether / maxCapacityAether, 0.0f, 1.5f);
        // Smooth asymptotic crystal lattice saturation: fast linear uptake early, flattening near capacity
        float sat = MathF.Tanh(1.65f * ratio) / MathF.Tanh(1.65f);
        return Math.Clamp(sat, 0.0f, 1.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCrystalLeakLossRate(
        float storedAether,
        float maxCapacityAether,
        float crystalTempK,
        float moisture01)
    {
        if (!float.IsFinite(storedAether) || storedAether <= 0.0f || maxCapacityAether <= 1e-4f)
        {
            return 0.0f;
        }

        float safeT = float.IsFinite(crystalTempK) ? Math.Clamp(crystalTempK, MinTempK, MaxTempK) : AmbientCavernTempK;
        float safeMoist = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.0f;
        float fill = Math.Clamp(storedAether / maxCapacityAether, 0.0f, 1.4f);

        float thermalLeak = 1.0f + MathF.Max(0.0f, (safeT - AmbientCavernTempK) * 0.008f);
        float dampLeak = 1.0f + (0.45f * safeMoist);
        return Math.Clamp(0.45f * fill * fill * thermalLeak * dampLeak, 0.0f, 22.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeSurgeDischargeAndOverflow(
        float storedAether,
        float maxCapacityAether,
        float surgeTriggerRatio,
        float bellResonance01,
        bool manualRequested,
        RunicLeylineReservoirRig rigMode,
        out float surgeDischargeRate,
        out float overflowVentRate)
    {
        float safeStored = float.IsFinite(storedAether) ? MathF.Max(0.0f, storedAether) : 0.0f;
        float safeCap = float.IsFinite(maxCapacityAether) && maxCapacityAether > 1e-4f
            ? maxCapacityAether
            : DefaultMaxCapacityAether;
        float safeTrigger = float.IsFinite(surgeTriggerRatio) ? Math.Clamp(surgeTriggerRatio, 0.35f, 0.98f) : 0.85f;
        float safeRes = float.IsFinite(bellResonance01) ? Math.Clamp(bellResonance01, 0.0f, 1.0f) : 0.0f;

        float overflowThreshold = safeCap * OverflowHeadroomRatio;
        if (safeStored > overflowThreshold)
        {
            float excess = safeStored - overflowThreshold;
            overflowVentRate = Math.Clamp(6.5f + (excess * 1.85f), 0.0f, 180.0f);
        }
        else
        {
            overflowVentRate = 0.0f;
        }

        float triggerLevel = safeCap * safeTrigger;
        bool shouldRing = (manualRequested && safeStored > 4.0f) ||
                          (safeStored >= triggerLevel) ||
                          (safeRes >= 0.32f && safeStored > 0.25f * safeCap);

        if (!shouldRing)
        {
            surgeDischargeRate = 0.0f;
            return;
        }

        float rigBellFactor = rigMode == RunicLeylineReservoirRig.SurgeDischargeBell ? 1.45f : 0.95f;
        float activeResonance = MathF.Max(safeRes, manualRequested ? 0.60f : 0.45f);
        float headRatio = Math.Clamp(safeStored / safeCap, 0.0f, 1.35f);
        surgeDischargeRate = Math.Clamp(
            26.0f * rigBellFactor * activeResonance * (0.4f + headRatio),
            0.0f,
            140.0f);
    }

    // ------------------------------------------------------------------------
    // 60 Hz Simulation Step
    // ------------------------------------------------------------------------

    public void Step(
        ulong microTickIndex,
        VoxelWorld? voxelWorld,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        int activeCount = 0;
        int seepingCount = 0;
        int saturatedCount = 0;
        int dischargingCount = 0;
        int overflowCount = 0;
        float totalStored = 0.0f;
        float totalSeepage = 0.0f;
        float totalDischarge = 0.0f;
        float totalOverflow = 0.0f;
        float totalDischargedCumul = 0.0f;
        float sumSat = 0.0f;
        float sumTempK = 0.0f;
        int coupledVoxels = 0;
        int veinTapsThisTick = 0;

        Span<RunicLeylineAccumulatorNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref RunicLeylineAccumulatorNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            // 1. Sample VoxelWorld rock/crystal vein neighborhood & UnifiedPotentialField
            SampleSubterraneanVein(
                in node,
                voxelWorld,
                unifiedField,
                out float envTempK,
                out float veinConductivity,
                out float moisture01,
                out float crustalStrain,
                out int sampledCount);

            node.AmbientTempK = envTempK;
            node.VeinConductivity = veinConductivity;
            node.CoupledVoxelsSampled = sampledCount;
            coupledVoxels += sampledCount;

            // 2. Sample CausalFluxBus (SeismicStrain & Thermal)
            float seismicFlux = 0.0f;
            float thermalFlux = 0.0f;
            if (fluxBus != null)
            {
                seismicFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
            }

            float safeSeismicFlux = float.IsFinite(seismicFlux) && seismicFlux > 0.0f
                ? Math.Clamp(seismicFlux, 0.0f, 12.0f)
                : 0.0f;
            float safeThermalFlux = float.IsFinite(thermalFlux) && thermalFlux > 0.0f
                ? Math.Clamp(thermalFlux, 0.0f, 40.0f)
                : 0.0f;

            float combinedStrain = Math.Clamp(crustalStrain + (0.25f * safeSeismicFlux), 0.0f, 8.0f);

            // 3. Earth-vein aether seepage & crystal lattice leak
            float rawSeepage = ComputeEarthVeinSeepageRate(
                node.Position.Y,
                veinConductivity,
                combinedStrain,
                moisture01,
                node.RigMode) * _globalSeepageScale;

            float leakRate = ComputeCrystalLeakLossRate(
                node.StoredAether,
                node.MaxCapacityAether,
                node.CrystalCoreTempK,
                moisture01);

            node.EarthVeinSeepageRate = rawSeepage;

            // 4. Continuous surge bell resonance & controlled discharge / mana-well overflow
            bool manualReq = node.ManualDischargeRequested != 0;
            bool aboveTrigger = node.StoredAether >= (node.MaxCapacityAether * node.SurgeTriggerRatio);

            if (manualReq || aboveTrigger)
            {
                float targetRes = manualReq ? 1.0f : 0.85f;
                node.BellResonance01 += (targetRes - node.BellResonance01) * Math.Clamp(7.5f * FixedDeltaTime, 0.0f, 1.0f);
                if (manualReq && node.StoredAether <= 0.15f * node.MaxCapacityAether)
                {
                    node.ManualDischargeRequested = 0;
                    manualReq = false;
                }
            }
            else
            {
                // Smooth harmonic bell ring-down without rigid integer timers
                node.BellResonance01 = Math.Clamp(node.BellResonance01 - (0.48f * FixedDeltaTime), 0.0f, 1.0f);
            }

            ComputeSurgeDischargeAndOverflow(
                node.StoredAether,
                node.MaxCapacityAether,
                node.SurgeTriggerRatio,
                node.BellResonance01,
                manualReq,
                node.RigMode,
                out float dischargeRate,
                out float overflowRate);

            node.SurgeDischargeRate = dischargeRate;
            node.ManaOverflowVentRate = overflowRate;

            // 5. Integrate conserved reservoir aether budget
            float netRate = rawSeepage - leakRate - dischargeRate - overflowRate;
            float nextStored = Math.Clamp(
                node.StoredAether + (netRate * FixedDeltaTime),
                0.0f,
                node.MaxCapacityAether * 1.35f);

            float actualReleased = MathF.Max(0.0f, (dischargeRate + overflowRate) * FixedDeltaTime);
            node.StoredAether = nextStored;
            node.TotalDischargedAether += actualReleased;
            node.OverflowThresholdAether = node.MaxCapacityAether * OverflowHeadroomRatio;
            node.CrystalSaturation01 = ComputeCrystalSaturationCurve(node.StoredAether, node.MaxCapacityAether);

            // 6. Thermal dissipation of crystal core & coupling into UnifiedPotentialField
            float effectiveAmbientK = Math.Clamp(envTempK + (safeThermalFlux * 1.1f), MinTempK, MaxTempK);
            float crystalHeating = (1.6f * leakRate) + (3.2f * dischargeRate) + (4.5f * overflowRate);
            float cooling = (CrystalCoolingCoeff + (6.0f * moisture01)) * (node.CrystalCoreTempK - effectiveAmbientK);
            float dTempK = ((crystalHeating - cooling) / CrystalThermalCapacity) * FixedDeltaTime;
            node.CrystalCoreTempK = Math.Clamp(node.CrystalCoreTempK + dTempK, MinTempK, MaxTempK);

            int tappedNow = 0;
            if (voxelWorld != null && (rawSeepage > 2.0f || dischargeRate > 1.0f || overflowRate > 1.0f))
            {
                float tapWork = ((rawSeepage * 0.08f) + (dischargeRate * 0.12f) + (overflowRate * 0.18f)) * FixedDeltaTime;
                _veinTapAccum[i] += tapWork;
                if (_veinTapAccum[i] >= 1.0f)
                {
                    int budget = Math.Min(3, (int)MathF.Floor(_veinTapAccum[i]));
                    _veinTapAccum[i] -= budget;
                    tappedNow = PulseSubterraneanVeinStrain(in node, voxelWorld, budget, dischargeRate > 1.0f || overflowRate > 1.0f);
                    node.VeinTapsActivated += tappedNow;
                    veinTapsThisTick += tappedNow;
                }
            }

            if (unifiedField != null)
            {
                int vx = (int)MathF.Floor(node.Position.X);
                int vy = (int)MathF.Floor(node.Position.Y);
                int vz = (int)MathF.Floor(node.Position.Z);

                if (crystalHeating > 1.0f)
                {
                    unifiedField.AddThermalEnthalpy(vx, vy, vz, crystalHeating * FixedDeltaTime);
                }

                float piezoHarmonicStress = (dischargeRate * 18.0f) + (overflowRate * 26.0f);
                if (piezoHarmonicStress > 1.0f)
                {
                    unifiedField.AddElasticStress(vx, vy - 1, vz, piezoHarmonicStress * FixedDeltaTime);
                }
            }

            // 7. Emit CausalFluxBus pulses during surge bell ringing & mana-well overflow venting
            if (fluxBus != null)
            {
                if (overflowRate > 1.5f)
                {
                    _fluxEmitAccum[i] += (1.4f + (overflowRate * 0.04f)) * FixedDeltaTime;
                    if (_fluxEmitAccum[i] >= 0.40f)
                    {
                        _fluxEmitAccum[i] -= 0.40f;
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            Math.Clamp(overflowRate * 0.12f, 1.5f, 16.0f),
                            8.5f,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            SourcePillarId));
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            Math.Clamp(overflowRate * 0.09f, 1.0f, 12.0f),
                            7.0f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            SourcePillarId));
                    }
                }
                else if (dischargeRate > 2.5f)
                {
                    _fluxEmitAccum[i] += (0.85f + (dischargeRate * 0.025f)) * FixedDeltaTime;
                    if (_fluxEmitAccum[i] >= 0.55f)
                    {
                        _fluxEmitAccum[i] -= 0.55f;
                        Vector3 veinTapPos = node.Position + (node.VeinDirection * 1.5f);
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            veinTapPos,
                            Math.Clamp(dischargeRate * 0.08f, 0.8f, 9.5f),
                            6.5f,
                            microTickIndex,
                            CausalFluxKind.SeismicStrain,
                            SourcePillarId));
                    }
                }
            }

            // 8. Status classification
            if (overflowRate > 0.5f)
            {
                node.Status = RunicLeylineAccumulatorStatus.ManaOverflowVenting;
                overflowCount++;
            }
            else if (dischargeRate > 0.5f)
            {
                node.Status = RunicLeylineAccumulatorStatus.SurgeDischarging;
                dischargingCount++;
            }
            else if (node.IsSaturated)
            {
                node.Status = RunicLeylineAccumulatorStatus.CrystalSaturated;
                saturatedCount++;
            }
            else if (rawSeepage > 0.25f)
            {
                node.Status = RunicLeylineAccumulatorStatus.EarthVeinSeeping;
                seepingCount++;
            }
            else
            {
                node.Status = RunicLeylineAccumulatorStatus.Dormant;
            }

            totalStored += node.StoredAether;
            totalSeepage += node.EarthVeinSeepageRate;
            totalDischarge += node.SurgeDischargeRate;
            totalOverflow += node.ManaOverflowVentRate;
            totalDischargedCumul += node.TotalDischargedAether;
            sumSat += node.CrystalSaturation01;
            sumTempK += node.CrystalCoreTempK;
        }

        _latestFrame = new RunicLeylineAccumulatorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            SeepingCount = seepingCount,
            SaturatedCount = saturatedCount,
            DischargingCount = dischargingCount,
            OverflowVentingCount = overflowCount,
            TotalStoredAether = totalStored,
            TotalSeepageRate = totalSeepage,
            TotalSurgeDischargeRate = totalDischarge,
            TotalManaOverflowVentRate = totalOverflow,
            TotalDischargedAether = totalDischargedCumul,
            MeanCrystalSaturation01 = activeCount > 0 ? sumSat / activeCount : 0.0f,
            MeanCrystalCoreTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            CoupledVoxelsStepped = coupledVoxels,
            VeinTapsThisTick = veinTapsThisTick
        };
    }

    public void CaptureSnapshot(RunicLeylineAccumulatorSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SampleSubterraneanVein(
        in RunicLeylineAccumulatorNode node,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float veinConductivity,
        out float moisture01,
        out float crustalStrain,
        out int sampledCount)
    {
        envTempK = AmbientCavernTempK;
        veinConductivity = 1.0f;
        moisture01 = 0.0f;
        crustalStrain = 0.0f;
        sampledCount = 0;

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        if (unifiedField != null)
        {
            if (unifiedField.TryGetCell(cx, cy, cz, out UnifiedCellState cell))
            {
                if (float.IsFinite(cell.TemperatureKelvin) && cell.TemperatureKelvin > 1.0f)
                {
                    envTempK = Math.Clamp(cell.TemperatureKelvin, MinTempK, MaxTempK);
                }
                if (float.IsFinite(cell.WaterMassKg))
                {
                    moisture01 = Math.Clamp(cell.WaterMassKg * 0.005f, 0.0f, 1.0f);
                }
                if (float.IsFinite(cell.ElasticStressPa))
                {
                    crustalStrain = Math.Clamp(cell.ElasticStressPa * 1e-5f, 0.0f, 4.0f);
                }
            }

            if (unifiedField.TryGetCrustalCell(cx, cz, out CrustalProjectionCell crustal))
            {
                if (float.IsFinite(crustal.WaveAmplitude))
                {
                    crustalStrain = Math.Clamp(crustalStrain + MathF.Abs(crustal.WaveAmplitude), 0.0f, 6.0f);
                }
            }
        }

        if (voxelWorld == null)
        {
            return;
        }

        float tempSum = 0.0f;
        float condSum = 0.0f;
        for (int dy = -2; dy <= 0; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (v.IsAir)
                    {
                        continue;
                    }

                    float tK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    tempSum += tK;
                    condSum += ComputeMaterialVeinConductivity(v.Material);
                    sampledCount++;
                }
            }
        }

        if (sampledCount > 0)
        {
            float voxelTempK = Math.Clamp(tempSum / sampledCount, MinTempK, MaxTempK);
            envTempK = unifiedField != null ? 0.5f * (envTempK + voxelTempK) : voxelTempK;
            veinConductivity = Math.Clamp(condSum / sampledCount, 0.35f, 3.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeMaterialVeinConductivity(MaterialId id)
    {
        if (id == MaterialId.None)
        {
            return 0.5f;
        }

        RawMaterialProperties props = MaterialRegistry.GetProperties(id);
        return props.Category switch
        {
            MaterialCategory.Gem => 2.65f,
            MaterialCategory.Ore => 2.15f,
            MaterialCategory.Metal => 1.95f,
            MaterialCategory.MetamorphicRock => 1.45f,
            MaterialCategory.IgneousIntrusiveRock => 1.35f,
            MaterialCategory.IgneousExtrusiveRock => 1.20f,
            MaterialCategory.SedimentaryRock => 0.95f,
            MaterialCategory.Soil => 0.65f,
            MaterialCategory.Liquid => 1.15f,
            _ => 0.80f
        };
    }

    private static int PulseSubterraneanVeinStrain(
        in RunicLeylineAccumulatorNode node,
        VoxelWorld voxelWorld,
        int maxBudget,
        bool isSurgeOrOverflow)
    {
        int pulsed = 0;
        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        for (int step = 1; step <= 3 && pulsed < maxBudget; step++)
        {
            int px = cx + (int)MathF.Round(node.VeinDirection.X * step);
            int pz = cz + (int)MathF.Round(node.VeinDirection.Z * step);

            for (int dy = -2; dy <= -1 && pulsed < maxBudget; dy++)
            {
                Voxel v = voxelWorld.GetVoxel(px, cy + dy, pz);
                if (!v.IsSolid)
                {
                    continue;
                }

                byte curStrain = v.CustomData.StrainQuantum;
                byte targetStrain = isSurgeOrOverflow
                    ? (byte)Math.Min(15, curStrain + 1)
                    : (byte)Math.Max(0, curStrain - 1);

                if (targetStrain != curStrain && voxelWorld.SetVoxelStrainQuantum(px, cy + dy, pz, targetStrain))
                {
                    pulsed++;
                }
            }
        }
        return pulsed;
    }
}
