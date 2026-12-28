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
/// Operational and electrochemical state of a <see cref="ThermogalvanicBrineCellNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum ThermogalvanicCellStatus : byte
{
    Offline = 0,
    Harvesting = 1,
    SoretPolarized = 2,
    ElectrodeFouled = 3,
    Dryout = 4
}

/// <summary>
/// Aqueous redox couple used in the subterranean thermogalvanic brine cell.
/// </summary>
public enum ThermogalvanicRedoxCouple : byte
{
    FerriFerrocyanide = 0,
    IronChlorideBrine = 1
}

/// <summary>
/// Unmanaged thermogalvanic brine cell stack node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ThermogalvanicBrineCellEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermogalvanicBrineCellNode
{
    public uint NodeId;
    public Vector3 Position;
    public float HotElectrodeTempK;
    public float ColdElectrodeTempK;
    public float SeebeckCoeffMvPerK;
    public float OpenCircuitVoltageV;
    public float SoretPolarizationV;
    public float ButlerVolmerOverpotentialV;
    public float TerminalVoltageV;
    public float LoadResistanceOhms;
    public float InternalResistanceOhms;
    public float LoadCurrentAmps;
    public float OutputPowerWatts;
    public float BrineSalinity01;
    public float ElectrodeFouling01;
    public float ExchangeCurrentDensityAm2;
    public float ElectrodeAreaM2;
    public float CumulativeEnergyJ;
    public int CoupledVoxelsSampled;
    public ThermogalvanicCellStatus Status;
    public ThermogalvanicRedoxCouple RedoxCouple;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Thermal gradient across the brine stack in Kelvin.</summary>
    public readonly float DeltaTempK => MathF.Max(0.0f, HotElectrodeTempK - ColdElectrodeTempK);

    /// <summary>Hot electrode temperature in Celsius.</summary>
    public readonly float HotElectrodeTempC => SimulationConstants.KelvinToCelsius(HotElectrodeTempK);

    /// <summary>Cold electrode temperature in Celsius.</summary>
    public readonly float ColdElectrodeTempC => SimulationConstants.KelvinToCelsius(ColdElectrodeTempK);

    /// <summary>True when mineral/halite scale has fouled the electrodes beyond 75%.</summary>
    public readonly bool IsFouled => Status == ThermogalvanicCellStatus.ElectrodeFouled;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="ThermogalvanicBrineCellEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermogalvanicBrineCellSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int HarvestingCount;
    public int SoretPolarizedCount;
    public int FouledCount;
    public int DryoutCount;
    public float TotalOutputPowerW;
    public float MeanOpenCircuitVoltageV;
    public float MeanDeltaTempK;
    public float MeanFouling01;
    public float TotalEnergyHarvestedKj;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class ThermogalvanicBrineCellSnapshotBuffer
{
    public ThermogalvanicBrineCellSnapshotFrame Frame;
    public readonly ThermogalvanicBrineCellNode[] Nodes =
        new ThermogalvanicBrineCellNode[ThermogalvanicBrineCellEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in ThermogalvanicBrineCellSnapshotFrame frame,
        ReadOnlySpan<ThermogalvanicBrineCellNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation thermogalvanic brine cell engine.
/// Models ionic Seebeck thermopower, Soret concentration polarization, Butler-Volmer redox
/// activation kinetics, and mineral fouling coupled to <see cref="VoxelWorld"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class ThermogalvanicBrineCellEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    public const float AmbientCavernTempK = 288.15f;
    public const float MinTempK = 250.0f;
    public const float MaxTempK = 1400.0f;
    public const float GasConstantJPerMolK = 8.31446f;
    public const float FaradayConstantCPerMol = 96485.33f;
    public const float FoulingTripThreshold = 0.75f;
    public const float SoretPolarizationRatioTrip = 0.35f;

    private readonly ThermogalvanicBrineCellNode[] _nodes = new ThermogalvanicBrineCellNode[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalLoadScale = 1.0f;
    private ThermogalvanicBrineCellSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalLoadScale => _globalLoadScale;
    public ref readonly ThermogalvanicBrineCellSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<ThermogalvanicBrineCellNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalLoadScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalLoadScale(float scale)
    {
        if (!float.IsFinite(scale)) return;
        _globalLoadScale = Math.Clamp(scale, 0.1f, 5.0f);
    }

    public uint RegisterCell(
        Vector3 position,
        ThermogalvanicRedoxCouple couple = ThermogalvanicRedoxCouple.FerriFerrocyanide,
        float loadResistanceOhms = 1.8f,
        float electrodeAreaM2 = 0.35f,
        float initialSalinity01 = 0.65f)
    {
        if (_nodeCount >= MaxNodes) return 0;

        uint id = _nextNodeId++;
        float seebeckMvPerK = couple == ThermogalvanicRedoxCouple.FerriFerrocyanide ? 1.42f : 1.15f;

        ref ThermogalvanicBrineCellNode node = ref _nodes[_nodeCount];
        node = new ThermogalvanicBrineCellNode
        {
            NodeId = id,
            Position = position,
            HotElectrodeTempK = AmbientCavernTempK + 45.0f,
            ColdElectrodeTempK = AmbientCavernTempK,
            SeebeckCoeffMvPerK = seebeckMvPerK,
            LoadResistanceOhms = Math.Clamp(float.IsFinite(loadResistanceOhms) ? loadResistanceOhms : 1.8f, 0.15f, 50.0f),
            InternalResistanceOhms = 0.45f,
            BrineSalinity01 = Math.Clamp(float.IsFinite(initialSalinity01) ? initialSalinity01 : 0.65f, 0.0f, 1.0f),
            ElectrodeAreaM2 = Math.Clamp(float.IsFinite(electrodeAreaM2) ? electrodeAreaM2 : 0.35f, 0.05f, 4.0f),
            RedoxCouple = couple,
            Status = ThermogalvanicCellStatus.Harvesting,
            IsActive = 1
        };

        _nodeCount++;
        return id;
    }

    public bool TryCleanElectrodes(uint nodeId)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].ElectrodeFouling01 = 0.0f;
        return true;
    }

    public bool TrySetLoadResistance(uint nodeId, float ohms)
    {
        if (!float.IsFinite(ohms)) return false;
        int idx = FindNodeIndex(nodeId);
        if (idx < 0) return false;
        _nodes[idx].LoadResistanceOhms = Math.Clamp(ohms, 0.15f, 50.0f);
        return true;
    }

    public bool TryGetNode(uint nodeId, out ThermogalvanicBrineCellNode node)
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

    // ------------------------------------------------------------------------
    // Analytical Seebeck, Soret & Butler-Volmer Kinetics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSeebeckOpenCircuitVoltage(float seebeckMvPerK, float hotTempK, float coldTempK)
    {
        if (!float.IsFinite(seebeckMvPerK) || !float.IsFinite(hotTempK) || !float.IsFinite(coldTempK))
        {
            return 0.0f;
        }
        float deltaT = MathF.Max(0.0f, hotTempK - coldTempK);
        return MathF.Max(0.0f, seebeckMvPerK) * 0.001f * deltaT;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeExchangeCurrentDensityAm2(
        float meanTempK,
        float salinity01,
        float fouling01,
        ThermogalvanicRedoxCouple couple)
    {
        float safeT = float.IsFinite(meanTempK) ? Math.Clamp(meanTempK, MinTempK, MaxTempK) : AmbientCavernTempK;
        float safeSal = float.IsFinite(salinity01) ? Math.Clamp(salinity01, 0.0f, 1.0f) : 0.0f;
        float safeFoul = float.IsFinite(fouling01) ? Math.Clamp(fouling01, 0.0f, 0.98f) : 0.0f;

        float j0Ref = couple == ThermogalvanicRedoxCouple.FerriFerrocyanide ? 48.0f : 32.0f;
        const float activationK = 2200.0f;
        float arrhenius = MathF.Exp(Math.Clamp(-activationK * ((1.0f / safeT) - (1.0f / AmbientCavernTempK)), -3.0f, 3.0f));
        return j0Ref * arrhenius * (0.2f + (0.8f * safeSal)) * (1.0f - safeFoul);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeButlerVolmerOverpotentialV(
        float currentDensityAm2,
        float exchangeCurrentDensityAm2,
        float meanTempK)
    {
        float safeJ = float.IsFinite(currentDensityAm2) ? MathF.Abs(currentDensityAm2) : 0.0f;
        float safeJ0 = MathF.Max(1e-3f, float.IsFinite(exchangeCurrentDensityAm2) ? exchangeCurrentDensityAm2 : 1.0f);
        float safeT = float.IsFinite(meanTempK) ? Math.Clamp(meanTempK, MinTempK, MaxTempK) : AmbientCavernTempK;

        // Symmetric Butler-Volmer (alpha = 0.5): eta = (2 R T / F) * asinh(j / (2 j0))
        float thermalVoltage = (2.0f * GasConstantJPerMolK * safeT) / FaradayConstantCPerMol;
        return thermalVoltage * MathF.Asinh(safeJ / (2.0f * safeJ0));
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
        int harvestingCount = 0;
        int soretCount = 0;
        int fouledCount = 0;
        int dryoutCount = 0;
        float totalPowerW = 0.0f;
        float sumVoc = 0.0f;
        float sumDeltaT = 0.0f;
        float sumFouling = 0.0f;
        float totalEnergyKj = 0.0f;
        int coupledVoxels = 0;

        Span<ThermogalvanicBrineCellNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref ThermogalvanicBrineCellNode node = ref nodes[i];
            if (node.IsActive == 0) continue;
            activeCount++;

            SampleThermalGradient(
                ref node,
                voxelWorld,
                out float hotTargetK,
                out float coldTargetK,
                out bool hasBrine,
                out int sampled);
            node.CoupledVoxelsSampled = sampled;
            coupledVoxels += sampled;

            float thermalFlux = fluxBus != null
                ? fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex)
                : 0.0f;
            float safeThermalFlux = float.IsFinite(thermalFlux) && thermalFlux > 0.0f
                ? Math.Clamp(thermalFlux, 0.0f, 120.0f)
                : 0.0f;

            hotTargetK = Math.Clamp(hotTargetK + (safeThermalFlux * 1.25f), MinTempK, MaxTempK);

            node.HotElectrodeTempK += (hotTargetK - node.HotElectrodeTempK) * Math.Clamp(0.65f * FixedDeltaTime, 0.0f, 1.0f);
            node.ColdElectrodeTempK += (coldTargetK - node.ColdElectrodeTempK) * Math.Clamp(0.75f * FixedDeltaTime, 0.0f, 1.0f);

            if (!hasBrine && node.BrineSalinity01 < 0.05f)
            {
                node.Status = ThermogalvanicCellStatus.Dryout;
                node.OpenCircuitVoltageV = 0.0f;
                node.TerminalVoltageV = 0.0f;
                node.LoadCurrentAmps = 0.0f;
                node.OutputPowerWatts = 0.0f;
                dryoutCount++;
                continue;
            }

            float deltaT = node.DeltaTempK;
            float meanT = 0.5f * (node.HotElectrodeTempK + node.ColdElectrodeTempK);

            // Seebeck open-circuit voltage
            node.OpenCircuitVoltageV = ComputeSeebeckOpenCircuitVoltage(
                node.SeebeckCoeffMvPerK,
                node.HotElectrodeTempK,
                node.ColdElectrodeTempK);

            // Soret concentration polarization builds slowly under persistent deltaT
            float targetSoret = node.OpenCircuitVoltageV * Math.Clamp(deltaT / 280.0f, 0.0f, 0.42f);
            node.SoretPolarizationV += (targetSoret - node.SoretPolarizationV) * Math.Clamp(0.18f * FixedDeltaTime, 0.0f, 1.0f);

            // Mineral fouling accumulates proportionally to salinity and temperature gradient
            float foulingRate = 0.00018f * node.BrineSalinity01 * (1.0f + (deltaT * 0.01f));
            node.ElectrodeFouling01 = Math.Clamp(node.ElectrodeFouling01 + (foulingRate * FixedDeltaTime), 0.0f, 0.96f);

            node.ExchangeCurrentDensityAm2 = ComputeExchangeCurrentDensityAm2(
                meanT,
                node.BrineSalinity01,
                node.ElectrodeFouling01,
                node.RedoxCouple);

            node.InternalResistanceOhms = 0.35f + (1.8f * node.ElectrodeFouling01) + (0.25f * (1.0f - node.BrineSalinity01));
            float effectiveLoadOhms = MathF.Max(0.1f, node.LoadResistanceOhms * _globalLoadScale);

            float netDrivenV = MathF.Max(0.0f, node.OpenCircuitVoltageV - node.SoretPolarizationV);
            float estCurrent = netDrivenV / (node.InternalResistanceOhms + effectiveLoadOhms);
            float currentDensity = estCurrent / MathF.Max(0.05f, node.ElectrodeAreaM2);

            node.ButlerVolmerOverpotentialV = ComputeButlerVolmerOverpotentialV(
                currentDensity,
                node.ExchangeCurrentDensityAm2,
                meanT);

            float terminalV = MathF.Max(0.0f, netDrivenV - node.ButlerVolmerOverpotentialV - (estCurrent * node.InternalResistanceOhms));
            node.TerminalVoltageV = terminalV;
            node.LoadCurrentAmps = terminalV / effectiveLoadOhms;
            node.OutputPowerWatts = terminalV * node.LoadCurrentAmps;
            node.CumulativeEnergyJ += node.OutputPowerWatts * FixedDeltaTime;

            if (unifiedField != null && node.OutputPowerWatts > 0.05f)
            {
                // Peltier-like heat extraction from hot side to cold side
                unifiedField.AddThermalEnthalpy(
                    (int)MathF.Floor(node.Position.X),
                    (int)MathF.Floor(node.Position.Y),
                    (int)MathF.Floor(node.Position.Z),
                    node.OutputPowerWatts * 0.25f * FixedDeltaTime);
            }

            if (node.ElectrodeFouling01 >= FoulingTripThreshold)
            {
                node.Status = ThermogalvanicCellStatus.ElectrodeFouled;
                fouledCount++;
            }
            else if (node.OpenCircuitVoltageV > 1e-4f &&
                     (node.SoretPolarizationV / node.OpenCircuitVoltageV) >= SoretPolarizationRatioTrip)
            {
                node.Status = ThermogalvanicCellStatus.SoretPolarized;
                soretCount++;
            }
            else if (node.OutputPowerWatts > 1e-4f)
            {
                node.Status = ThermogalvanicCellStatus.Harvesting;
                harvestingCount++;
            }
            else
            {
                node.Status = ThermogalvanicCellStatus.Offline;
            }

            totalPowerW += node.OutputPowerWatts;
            sumVoc += node.OpenCircuitVoltageV;
            sumDeltaT += deltaT;
            sumFouling += node.ElectrodeFouling01;
            totalEnergyKj += node.CumulativeEnergyJ * 0.001f;
        }

        _latestFrame = new ThermogalvanicBrineCellSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            HarvestingCount = harvestingCount,
            SoretPolarizedCount = soretCount,
            FouledCount = fouledCount,
            DryoutCount = dryoutCount,
            TotalOutputPowerW = totalPowerW,
            MeanOpenCircuitVoltageV = activeCount > 0 ? sumVoc / activeCount : 0.0f,
            MeanDeltaTempK = activeCount > 0 ? sumDeltaT / activeCount : 0.0f,
            MeanFouling01 = activeCount > 0 ? sumFouling / activeCount : 0.0f,
            TotalEnergyHarvestedKj = totalEnergyKj,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(ThermogalvanicBrineCellSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SampleThermalGradient(
        ref ThermogalvanicBrineCellNode node,
        VoxelWorld? voxelWorld,
        out float hotTargetK,
        out float coldTargetK,
        out bool hasBrine,
        out int sampledCount)
    {
        hotTargetK = AmbientCavernTempK + 45.0f;
        coldTargetK = AmbientCavernTempK;
        hasBrine = true;
        sampledCount = 0;

        if (voxelWorld == null) return;

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        float minT = float.MaxValue;
        float maxT = float.MinValue;
        bool sawFluid = false;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (v.Material == MaterialId.None) continue;

                    sampledCount++;
                    float tK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    if (v.Material == MaterialId.LiquidMagma && tK < 900.0f) tK = 1050.0f;
                    if (v.Material == MaterialId.LiquidWater) sawFluid = true;

                    if (tK < minT) minT = tK;
                    if (tK > maxT) maxT = tK;
                }
            }
        }

        if (sampledCount > 0)
        {
            coldTargetK = Math.Clamp(minT, MinTempK, MaxTempK);
            hotTargetK = Math.Clamp(MathF.Max(maxT, coldTargetK + 12.0f), MinTempK, MaxTempK);
            hasBrine = sawFluid || node.BrineSalinity01 > 0.1f;
        }
    }
}
