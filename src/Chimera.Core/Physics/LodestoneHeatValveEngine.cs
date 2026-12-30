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
/// Operational and thermal-gating state of a <see cref="LodestoneHeatValveNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum LodestoneHeatValveStatus : byte
{
    Dormant = 0,
    ForwardFlow = 1,
    ReverseLocked = 2,
    PolarityShifting = 3,
    Overheated = 4
}

/// <summary>
/// Lodestone polarity orientation controlling the permitted one-way direction of rune-heat flow.
/// </summary>
public enum LodestoneValvePolarity : byte
{
    NorthForward = 0,
    SouthReverse = 1
}

/// <summary>
/// Unmanaged lodestone heat valve node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="LodestoneHeatValveEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LodestoneHeatValveNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 ForwardAxis;
    public float PortATempC;
    public float PortBTempC;
    public float BaseConductance;
    public float CrystalConductance;
    public float ReverseLeakageRatio;
    public float EffectiveConductance;
    public float HeatFlux;
    public float RectificationRatio;
    public float LodestoneFieldStrength;
    public float CrystalInterfaceResistance;
    public float CumulativeHeatRouted;
    public int CoupledVoxelsSampled;
    public LodestoneHeatValveStatus Status;
    public LodestoneValvePolarity Polarity;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Signed thermal difference from Port A to Port B in degrees Celsius.</summary>
    public readonly float DeltaTempC => PortATempC - PortBTempC;

    /// <summary>Absolute thermal magnitude across the valve ports in degrees Celsius.</summary>
    public readonly float AbsDeltaTempC => MathF.Abs(PortATempC - PortBTempC);

    /// <summary>True when the lodestone polarity gate is blocking reverse heat flow.</summary>
    public readonly bool IsReverseLocked => Status == LodestoneHeatValveStatus.ReverseLocked;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="LodestoneHeatValveEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LodestoneHeatValveSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int ForwardFlowCount;
    public int ReverseLockedCount;
    public int PolarityShiftingCount;
    public int OverheatedCount;
    public float TotalHeatFlux;
    public float MeanConductance;
    public float MeanRectificationRatio;
    public float MeanDeltaTempC;
    public float TotalHeatRouted;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class LodestoneHeatValveSnapshotBuffer
{
    public LodestoneHeatValveSnapshotFrame Frame;
    public readonly LodestoneHeatValveNode[] Nodes =
        new LodestoneHeatValveNode[LodestoneHeatValveEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in LodestoneHeatValveSnapshotFrame frame,
        ReadOnlySpan<LodestoneHeatValveNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation lodestone heat valve engine.
/// Models directional rune-heat flow, crystal-interface thermal conductance, and
/// lodestone polarity gating coupled to <see cref="VoxelWorld"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class LodestoneHeatValveEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float AmbientCavernTempC = 15.0f;
    public const float MinTempC = -40.0f;
    public const float MaxTempC = 1100.0f;
    public const float CurieOverheatTempC = 680.0f;
    public const float FlowThresholdDeltaC = 1.5f;
    public const float MinConductance = 0.25f;
    public const float MaxConductance = 40.0f;

    private readonly LodestoneHeatValveNode[] _nodes = new LodestoneHeatValveNode[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalConductanceScale = 1.0f;
    private LodestoneHeatValveSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalConductanceScale => _globalConductanceScale;
    public ref readonly LodestoneHeatValveSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<LodestoneHeatValveNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalConductanceScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalConductanceScale(float scale)
    {
        if (!float.IsFinite(scale)) return;
        _globalConductanceScale = Math.Clamp(scale, 0.1f, 5.0f);
    }

    public uint RegisterValve(
        Vector3 position,
        Vector3 forwardAxis,
        LodestoneValvePolarity polarity = LodestoneValvePolarity.NorthForward,
        float lodestoneFieldStrength = 1.25f,
        float baseConductance = 8.5f,
        float reverseLeakageRatio = 0.04f)
    {
        if (_nodeCount >= MaxNodes) return 0;

        Vector3 cleanAxis = NormalizeAxisOrDefault(forwardAxis);
        float safeField = float.IsFinite(lodestoneFieldStrength)
            ? Math.Clamp(lodestoneFieldStrength, 0.15f, 3.0f)
            : 1.25f;
        float safeCond = float.IsFinite(baseConductance)
            ? Math.Clamp(baseConductance, MinConductance, MaxConductance)
            : 8.5f;
        float safeLeak = float.IsFinite(reverseLeakageRatio)
            ? Math.Clamp(reverseLeakageRatio, 0.005f, 0.25f)
            : 0.04f;

        uint id = _nextNodeId++;
        ref LodestoneHeatValveNode node = ref _nodes[_nodeCount];
        node = new LodestoneHeatValveNode
        {
            NodeId = id,
            Position = position,
            ForwardAxis = cleanAxis,
            PortATempC = AmbientCavernTempC + 28.0f,
            PortBTempC = AmbientCavernTempC,
            BaseConductance = safeCond,
            CrystalConductance = safeCond,
            ReverseLeakageRatio = safeLeak,
            EffectiveConductance = safeCond,
            HeatFlux = 0.0f,
            RectificationRatio = 1.0f / safeLeak,
            LodestoneFieldStrength = safeField,
            CrystalInterfaceResistance = 0.18f,
            CumulativeHeatRouted = 0.0f,
            CoupledVoxelsSampled = 0,
            Status = LodestoneHeatValveStatus.Dormant,
            Polarity = polarity,
            IsActive = 1
        };

        _nodeCount++;
        return id;
    }

    public bool TrySetPolarity(uint nodeId, LodestoneValvePolarity polarity)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].Polarity = polarity;
        return true;
    }

    public bool TryTogglePolarity(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].Polarity = _nodes[idx].Polarity == LodestoneValvePolarity.NorthForward
            ? LodestoneValvePolarity.SouthReverse
            : LodestoneValvePolarity.NorthForward;
        return true;
    }

    public bool TrySetLodestoneField(uint nodeId, float strength)
    {
        if (!float.IsFinite(strength)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].LodestoneFieldStrength = Math.Clamp(strength, 0.15f, 3.0f);
        return true;
    }

    public bool TryGetNode(uint nodeId, out LodestoneHeatValveNode node)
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
            if (_nodes[i].NodeId == nodeId) return i;
        }
        return -1;
    }

    private static Vector3 NormalizeAxisOrDefault(Vector3 axis)
    {
        if (!float.IsFinite(axis.X) || !float.IsFinite(axis.Y) || !float.IsFinite(axis.Z))
        {
            return Vector3.UnitX;
        }
        float lenSq = axis.LengthSquared();
        if (lenSq < 1e-6f) return Vector3.UnitX;
        return axis / MathF.Sqrt(lenSq);
    }

    // ------------------------------------------------------------------------
    // Analytical Crystal-Interface Conductance & Lodestone Polarity Gating
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCrystalInterfaceConductance(
        float baseConductance,
        float interfaceResistance,
        float lodestoneFieldStrength,
        float meanTempC)
    {
        float safeBase = float.IsFinite(baseConductance) ? Math.Clamp(baseConductance, MinConductance, MaxConductance) : 8.5f;
        float safeRes = float.IsFinite(interfaceResistance) ? Math.Clamp(interfaceResistance, 0.0f, 10.0f) : 0.18f;
        float safeField = float.IsFinite(lodestoneFieldStrength) ? Math.Clamp(lodestoneFieldStrength, 0.15f, 3.0f) : 1.25f;
        float safeTemp = float.IsFinite(meanTempC) ? Math.Clamp(meanTempC, MinTempC, MaxTempC) : AmbientCavernTempC;

        float latticeFactor = 1.0f / (1.0f + safeRes);
        float lodestoneAlignment = 0.65f + (0.35f * safeField);

        // Above Curie overheat threshold, lodestone alignment weakens gracefully
        float thermalStability = 1.0f;
        if (safeTemp > CurieOverheatTempC)
        {
            float excess = (safeTemp - CurieOverheatTempC) / MathF.Max(1.0f, MaxTempC - CurieOverheatTempC);
            thermalStability = Math.Clamp(1.0f - (0.65f * excess), 0.35f, 1.0f);
        }

        return safeBase * latticeFactor * lodestoneAlignment * thermalStability;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePolarityGateFactor(
        float signedDeltaTempC,
        LodestoneValvePolarity polarity,
        float lodestoneFieldStrength,
        float reverseLeakageRatio)
    {
        if (!float.IsFinite(signedDeltaTempC)) return 0.0f;
        float safeField = float.IsFinite(lodestoneFieldStrength) ? Math.Clamp(lodestoneFieldStrength, 0.15f, 3.0f) : 1.25f;
        float safeLeak = float.IsFinite(reverseLeakageRatio) ? Math.Clamp(reverseLeakageRatio, 0.005f, 0.25f) : 0.04f;

        float orientedDelta = polarity == LodestoneValvePolarity.NorthForward
            ? signedDeltaTempC
            : -signedDeltaTempC;

        float lockedLeak = Math.Clamp(safeLeak / MathF.Max(0.45f, safeField), 0.005f, 0.25f);
        if (orientedDelta <= 0.0f)
        {
            return lockedLeak;
        }

        float openFraction = orientedDelta / (orientedDelta + 1.5f);
        return lockedLeak + ((1.0f - lockedLeak) * openFraction);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeRectificationRatio(float forwardConductance, float reverseConductance)
    {
        if (!float.IsFinite(forwardConductance) || !float.IsFinite(reverseConductance)) return 1.0f;
        return Math.Clamp(forwardConductance / MathF.Max(1e-4f, reverseConductance), 1.0f, 250.0f);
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
        int forwardCount = 0;
        int reverseLockedCount = 0;
        int shiftingCount = 0;
        int overheatedCount = 0;
        float totalHeatFlux = 0.0f;
        float sumConductance = 0.0f;
        float sumRectification = 0.0f;
        float sumDeltaTemp = 0.0f;
        float totalHeatRouted = 0.0f;
        int coupledVoxels = 0;

        Span<LodestoneHeatValveNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref LodestoneHeatValveNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            Vector3 portAPos = node.Position - node.ForwardAxis;
            Vector3 portBPos = node.Position + node.ForwardAxis;

            SamplePortTemperatures(
                portAPos,
                portBPos,
                voxelWorld,
                out float targetPortAC,
                out float targetPortBC,
                out int sampled);
            node.CoupledVoxelsSampled = sampled;
            coupledVoxels += sampled;

            float seismicFlux = 0.0f;
            if (fluxBus != null)
            {
                float fluxA = fluxBus.Sample(portAPos, CausalFluxKind.Thermal, microTickIndex);
                float fluxB = fluxBus.Sample(portBPos, CausalFluxKind.Thermal, microTickIndex);
                if (float.IsFinite(fluxA) && fluxA > 0.0f)
                {
                    targetPortAC = Math.Clamp(targetPortAC + Math.Clamp(fluxA * 1.15f, 0.0f, 180.0f), MinTempC, MaxTempC);
                }
                if (float.IsFinite(fluxB) && fluxB > 0.0f)
                {
                    targetPortBC = Math.Clamp(targetPortBC + Math.Clamp(fluxB * 1.15f, 0.0f, 180.0f), MinTempC, MaxTempC);
                }

                float sampledSeismic = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                if (float.IsFinite(sampledSeismic) && sampledSeismic > 0.0f)
                {
                    seismicFlux = Math.Clamp(sampledSeismic, 0.0f, 25.0f);
                }
            }

            float relaxAlpha = Math.Clamp(0.85f * FixedDeltaTime, 0.0f, 1.0f);
            node.PortATempC += (targetPortAC - node.PortATempC) * relaxAlpha;
            node.PortBTempC += (targetPortBC - node.PortBTempC) * relaxAlpha;

            // Seismic strain slightly raises crystal-interface resistance, settling back over time
            float targetInterfaceRes = 0.18f + (seismicFlux * 0.025f);
            node.CrystalInterfaceResistance += (targetInterfaceRes - node.CrystalInterfaceResistance) *
                                               Math.Clamp(0.6f * FixedDeltaTime, 0.0f, 1.0f);

            float meanTempC = 0.5f * (node.PortATempC + node.PortBTempC);
            float maxPortTempC = MathF.Max(node.PortATempC, node.PortBTempC);

            float crystalConductance = ComputeCrystalInterfaceConductance(
                node.BaseConductance * _globalConductanceScale,
                node.CrystalInterfaceResistance,
                node.LodestoneFieldStrength,
                meanTempC);
            node.CrystalConductance = crystalConductance;

            float signedDelta = node.PortATempC - node.PortBTempC;
            float orientedDelta = node.Polarity == LodestoneValvePolarity.NorthForward
                ? signedDelta
                : -signedDelta;

            float gateFactor = ComputePolarityGateFactor(
                signedDelta,
                node.Polarity,
                node.LodestoneFieldStrength,
                node.ReverseLeakageRatio);

            float reverseGateFactor = Math.Clamp(
                node.ReverseLeakageRatio / MathF.Max(0.45f, node.LodestoneFieldStrength),
                0.005f,
                0.25f);

            node.EffectiveConductance = crystalConductance * gateFactor;
            node.RectificationRatio = ComputeRectificationRatio(crystalConductance, crystalConductance * reverseGateFactor);

            // Directed heat flux along the active polarity direction (positive when passing forward, small leak when locked)
            float rawOrientedFlux = node.EffectiveConductance * orientedDelta;
            node.HeatFlux = rawOrientedFlux;
            if (rawOrientedFlux > 0.0f)
            {
                node.CumulativeHeatRouted += rawOrientedFlux * FixedDeltaTime;
            }

            if (unifiedField != null && rawOrientedFlux > 0.05f)
            {
                Vector3 sourcePos = node.Polarity == LodestoneValvePolarity.NorthForward ? portAPos : portBPos;
                Vector3 sinkPos = node.Polarity == LodestoneValvePolarity.NorthForward ? portBPos : portAPos;
                float transferredJ = rawOrientedFlux * 0.35f * FixedDeltaTime;

                unifiedField.AddThermalEnthalpy(
                    (int)MathF.Floor(sourcePos.X),
                    (int)MathF.Floor(sourcePos.Y),
                    (int)MathF.Floor(sourcePos.Z),
                    -transferredJ);
                unifiedField.AddThermalEnthalpy(
                    (int)MathF.Floor(sinkPos.X),
                    (int)MathF.Floor(sinkPos.Y),
                    (int)MathF.Floor(sinkPos.Z),
                    transferredJ);
            }

            if (fluxBus != null && rawOrientedFlux > 6.0f && (microTickIndex % 15UL) == 0UL)
            {
                Vector3 sinkPos = node.Polarity == LodestoneValvePolarity.NorthForward ? portBPos : portAPos;
                fluxBus.Emit(CausalFluxQuantum.Create(
                    sinkPos,
                    Math.Clamp(rawOrientedFlux * 0.04f, 0.25f, 16.0f),
                    3.5f,
                    microTickIndex,
                    CausalFluxKind.Thermal,
                    sourcePillarId: 1));
            }

            if (maxPortTempC >= CurieOverheatTempC)
            {
                node.Status = LodestoneHeatValveStatus.Overheated;
                overheatedCount++;
            }
            else if (seismicFlux > 3.5f)
            {
                node.Status = LodestoneHeatValveStatus.PolarityShifting;
                shiftingCount++;
            }
            else if (orientedDelta <= -FlowThresholdDeltaC)
            {
                node.Status = LodestoneHeatValveStatus.ReverseLocked;
                reverseLockedCount++;
            }
            else if (orientedDelta >= FlowThresholdDeltaC)
            {
                node.Status = LodestoneHeatValveStatus.ForwardFlow;
                forwardCount++;
            }
            else
            {
                node.Status = LodestoneHeatValveStatus.Dormant;
            }

            totalHeatFlux += MathF.Max(0.0f, node.HeatFlux);
            sumConductance += node.EffectiveConductance;
            sumRectification += node.RectificationRatio;
            sumDeltaTemp += node.AbsDeltaTempC;
            totalHeatRouted += node.CumulativeHeatRouted;
        }

        _latestFrame = new LodestoneHeatValveSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            ForwardFlowCount = forwardCount,
            ReverseLockedCount = reverseLockedCount,
            PolarityShiftingCount = shiftingCount,
            OverheatedCount = overheatedCount,
            TotalHeatFlux = totalHeatFlux,
            MeanConductance = activeCount > 0 ? sumConductance / activeCount : 0.0f,
            MeanRectificationRatio = activeCount > 0 ? sumRectification / activeCount : 0.0f,
            MeanDeltaTempC = activeCount > 0 ? sumDeltaTemp / activeCount : 0.0f,
            TotalHeatRouted = totalHeatRouted,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(LodestoneHeatValveSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SamplePortTemperatures(
        Vector3 portAPos,
        Vector3 portBPos,
        VoxelWorld? voxelWorld,
        out float targetPortAC,
        out float targetPortBC,
        out int sampledCount)
    {
        targetPortAC = AmbientCavernTempC + 28.0f;
        targetPortBC = AmbientCavernTempC;
        sampledCount = 0;

        if (voxelWorld == null) return;

        float sumA = 0.0f;
        int countA = 0;
        SampleNeighborhoodTempC(voxelWorld, portAPos, ref sumA, ref countA, ref sampledCount);

        float sumB = 0.0f;
        int countB = 0;
        SampleNeighborhoodTempC(voxelWorld, portBPos, ref sumB, ref countB, ref sampledCount);

        if (countA > 0)
        {
            targetPortAC = Math.Clamp(sumA / countA, MinTempC, MaxTempC);
        }
        if (countB > 0)
        {
            targetPortBC = Math.Clamp(sumB / countB, MinTempC, MaxTempC);
        }

        // Preserve a modest baseline gradient when both ports sit in uniform unheated cavern rock
        if (countA == 0 && countB == 0)
        {
            targetPortAC = AmbientCavernTempC + 28.0f;
            targetPortBC = AmbientCavernTempC;
        }
    }

    private static void SampleNeighborhoodTempC(
        VoxelWorld voxelWorld,
        Vector3 center,
        ref float sumTempC,
        ref int validCount,
        ref int totalSampled)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz);
                if (v.Material == MaterialId.None) continue;

                totalSampled++;
                float tC = v.TemperatureK > 0
                    ? SimulationConstants.KelvinToCelsius(v.TemperatureK)
                    : AmbientCavernTempC;
                if (v.Material == MaterialId.LiquidMagma && tC < 650.0f)
                {
                    tC = 780.0f;
                }
                else if (v.Material == MaterialId.SolidIce && tC > -2.0f)
                {
                    tC = -10.0f;
                }

                sumTempC += tC;
                validCount++;
            }
        }
    }
}
