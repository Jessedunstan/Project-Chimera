using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Unmanaged bio-electric fungal mycelium relay node record.
/// Pack = 4, 0-byte steady-state GC, pure C# Model-View isolated (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MyceliumRelayNode : IEquatable<MyceliumRelayNode>
{
    public uint NodeId;
    public Vector3 Position;
    public float MembranePotentialMv;
    public float Moisture01;
    public int RefractoryTicksRemaining;
    public ulong LastFireTick;
    public byte SporeChamberLoaded;
    public byte IsActive;

    public readonly bool Equals(MyceliumRelayNode other) =>
        NodeId == other.NodeId &&
        Position.Equals(other.Position) &&
        MembranePotentialMv.Equals(other.MembranePotentialMv) &&
        Moisture01.Equals(other.Moisture01) &&
        RefractoryTicksRemaining == other.RefractoryTicksRemaining &&
        LastFireTick == other.LastFireTick &&
        SporeChamberLoaded == other.SporeChamberLoaded &&
        IsActive == other.IsActive;

    public override readonly bool Equals(object? obj) => obj is MyceliumRelayNode other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(NodeId, Position, MembranePotentialMv, Moisture01, RefractoryTicksRemaining, LastFireTick, SporeChamberLoaded, IsActive);
}

/// <summary>
/// Unmanaged propagating action-potential wave along a mycelial hypha filament.
/// Pack = 4, 0-byte steady-state GC, pure C# Model-View isolated (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MyceliumImpulseWave : IEquatable<MyceliumImpulseWave>
{
    public uint SourceNodeId;
    public uint TargetNodeId;
    public float AmplitudeMv;
    public float Progress01;
    public float PropagationSpeedMps;
    public ushort PayloadCode;
    public byte Active;

    public readonly bool Equals(MyceliumImpulseWave other) =>
        SourceNodeId == other.SourceNodeId &&
        TargetNodeId == other.TargetNodeId &&
        AmplitudeMv.Equals(other.AmplitudeMv) &&
        Progress01.Equals(other.Progress01) &&
        PropagationSpeedMps.Equals(other.PropagationSpeedMps) &&
        PayloadCode == other.PayloadCode &&
        Active == other.Active;

    public override readonly bool Equals(object? obj) => obj is MyceliumImpulseWave other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(SourceNodeId, TargetNodeId, AmplitudeMv, Progress01, PropagationSpeedMps, PayloadCode, Active);
}

/// <summary>
/// Unmanaged telemetry summary frame published by <see cref="FungalMyceliumTelegraphEngine"/>.
/// Pack = 4, 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MyceliumTelegraphSnapshotFrame : IEquatable<MyceliumTelegraphSnapshotFrame>
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int ActiveWaveCount;
    public ulong TotalImpulsesFired;
    public ulong TotalImpulsesDelivered;
    public float MeanMoisture01;
    public float PeakMembranePotentialMv;
    public ushort LastPayloadCode;

    public readonly bool Equals(MyceliumTelegraphSnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        ActiveNodeCount == other.ActiveNodeCount &&
        ActiveWaveCount == other.ActiveWaveCount &&
        TotalImpulsesFired == other.TotalImpulsesFired &&
        TotalImpulsesDelivered == other.TotalImpulsesDelivered &&
        MeanMoisture01.Equals(other.MeanMoisture01) &&
        PeakMembranePotentialMv.Equals(other.PeakMembranePotentialMv) &&
        LastPayloadCode == other.LastPayloadCode;

    public override readonly bool Equals(object? obj) => obj is MyceliumTelegraphSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode() =>
        HashCode.Combine(
            MicroTickIndex,
            ActiveNodeCount,
            ActiveWaveCount,
            TotalImpulsesFired,
            TotalImpulsesDelivered,
            MeanMoisture01,
            PeakMembranePotentialMv,
            LastPayloadCode);
}

/// <summary>
/// Pure C# 60 Hz bio-electric subterranean fungal mycelium telegraph engine.
/// Models leaky-integrate-and-fire membrane potentials across <see cref="ContiguousBuffer{T}"/>
/// relay nodes coupled by moisture-conductive mycelial hyphae sampled directly from <see cref="IVoxelVolume"/>
/// soil and water voxels. Strictly zero heap allocations in steady-state ticks (Law I).
/// </summary>
public sealed class FungalMyceliumTelegraphEngine
{
    public const int MaxNodes = 64;
    public const int MaxWaves = 128;
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultHyphaRangeMeters = 24.0f;
    public const float RestingMembranePotentialMv = -70.0f;
    public const float ActionPotentialThresholdMv = -35.0f;
    public const float MaxDepolarizationMv = 45.0f;
    public const float MinMembranePotentialMv = -90.0f;
    public const int DefaultRefractoryTicks = 30;
    public const float BasePropagationSpeedMps = 4.0f;
    public const float MinCascadeAmplitudeMv = 5.0f;

    private ContiguousBuffer<MyceliumRelayNode> _nodes = new(MaxNodes);
    private ContiguousBuffer<MyceliumImpulseWave> _waves = new(MaxWaves);
    private readonly float _hyphaRangeMeters;
    private readonly float _hyphaRangeSq;

    private uint _nextNodeId = 1;
    private ulong _lastMicroTick;
    private ulong _totalImpulsesFired;
    private ulong _totalImpulsesDelivered;
    private ushort _lastPayloadCode;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public FungalMyceliumTelegraphEngine(float hyphaRangeMeters = DefaultHyphaRangeMeters)
    {
        if (!float.IsFinite(hyphaRangeMeters) || hyphaRangeMeters <= 0.5f)
        {
            hyphaRangeMeters = DefaultHyphaRangeMeters;
        }
        _hyphaRangeMeters = hyphaRangeMeters;
        _hyphaRangeSq = hyphaRangeMeters * hyphaRangeMeters;
    }

    public int NodeCount => _nodes.Count;
    public int WaveCount => _waves.Count;
    public float HyphaRangeMeters => _hyphaRangeMeters;
    public ReadOnlySpan<MyceliumRelayNode> Nodes => _nodes.AsReadOnlySpan();
    public ReadOnlySpan<MyceliumImpulseWave> Waves => _waves.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Registers a new fungal mycelium relay node at <paramref name="position"/>.
    /// Returns the assigned non-zero NodeId, or 0 if capacity (<see cref="MaxNodes"/>) is reached or input is invalid.
    /// </summary>
    public uint RegisterNode(Vector3 position, bool sporeChamberLoaded = false)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
        {
            return 0;
        }

        uint nodeId = _nextNodeId++;
        if (nodeId == 0) nodeId = _nextNodeId++;

        var node = new MyceliumRelayNode
        {
            NodeId = nodeId,
            Position = position,
            MembranePotentialMv = RestingMembranePotentialMv,
            Moisture01 = 0.50f,
            RefractoryTicksRemaining = 0,
            LastFireTick = 0,
            SporeChamberLoaded = sporeChamberLoaded ? (byte)1 : (byte)0,
            IsActive = 1
        };

        Span<MyceliumRelayNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                nodes[i] = node;
                return nodeId;
            }
        }

        if (_nodes.Count >= MaxNodes)
        {
            return 0;
        }

        _nodes.Add(in node);
        return nodeId;
    }

    /// <summary>
    /// Clears all nodes, propagating waves, and counters without reallocating buffers.
    /// </summary>
    public void Clear()
    {
        _nodes.Clear();
        _waves.Clear();
        _nextNodeId = 1;
        _lastMicroTick = 0;
        _totalImpulsesFired = 0;
        _totalImpulsesDelivered = 0;
        _lastPayloadCode = 0;
    }

    /// <summary>
    /// Triggers a bio-electric action potential from <paramref name="sourceNodeId"/> that radiates
    /// along all mycelial hyphae within <see cref="HyphaRangeMeters"/>.
    /// </summary>
    public bool TriggerBioImpulse(
        uint sourceNodeId,
        float amplitudeMv,
        ushort payloadCode,
        ulong microTickIndex,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        if (!float.IsFinite(amplitudeMv) || amplitudeMv <= 0.0f)
        {
            return false;
        }

        Span<MyceliumRelayNode> nodes = _nodes.AsSpan();
        int sourceIdx = FindActiveNodeIndex(nodes, sourceNodeId);
        if (sourceIdx < 0)
        {
            return false;
        }

        ref MyceliumRelayNode src = ref nodes[sourceIdx];
        if (src.RefractoryTicksRemaining > 0)
        {
            return false;
        }

        src.MembranePotentialMv = Math.Clamp(src.MembranePotentialMv + amplitudeMv, MinMembranePotentialMv, MaxDepolarizationMv);
        src.LastFireTick = microTickIndex;
        src.RefractoryTicksRemaining = DefaultRefractoryTicks;
        _lastPayloadCode = payloadCode;
        _totalImpulsesFired++;

        float chamberGain = src.SporeChamberLoaded != 0 ? 1.15f : 1.0f;
        float emitAmplitude = Math.Clamp(amplitudeMv * chamberGain, 0.0f, 120.0f);

        if (fluxBus != null)
        {
            float fluxMag = Math.Clamp(emitAmplitude * 0.08f, 0.25f, 12.0f);
            fluxBus.Emit(CausalFluxQuantum.Create(
                src.Position,
                fluxMag,
                _hyphaRangeMeters,
                microTickIndex,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 21));
        }

        if (_unifiedField != null)
        {
            int wx = (int)MathF.Floor(src.Position.X);
            int wy = (int)MathF.Floor(src.Position.Y);
            int wz = (int)MathF.Floor(src.Position.Z);
            float chargeDelta = Math.Clamp(emitAmplitude * 0.008f, 0.02f, 0.35f);
            _unifiedField.AddTrophicBiomass(wx, wy, wz, 0.0f, 0.0f, chargeDelta);
        }

        EmitNeighborWaves(nodes, sourceIdx, excludedNodeId: 0, emitAmplitude, payloadCode);
        return true;
    }

    /// <summary>
    /// Advances the mycelium network by one discrete 60 Hz tick:
    /// samples surrounding <see cref="IVoxelVolume"/> soil/water moisture and optional <see cref="CausalFluxBus"/>
    /// thermal/hydrology fields, decays membrane potentials, ticks refractory windows, propagates &amp;
    /// attenuates bio-electric waves, and cascades suprathreshold relays.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public void Tick(ulong microTickIndex, IVoxelVolume? soilVoxelVolume = null, CausalFluxBus? fluxBus = null)
    {
        Tick(microTickIndex, soilVoxelVolume, fluxBus, _unifiedField);
    }

    public void Tick(
        ulong microTickIndex,
        IVoxelVolume? soilVoxelVolume,
        CausalFluxBus? fluxBus,
        UnifiedPotentialField? unifiedField)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        _lastMicroTick = microTickIndex;
        Span<MyceliumRelayNode> nodes = _nodes.AsSpan();

        // 1. Sample soil/water moisture conductance and UnifiedCellState.SubstrateMoisture01 via UnifiedPotentialField,
        //    evaluate causal thermal/hydrology flux, decrement refractory timers, and relax membrane potential.
        for (int i = 0; i < nodes.Length; i++)
        {
            ref MyceliumRelayNode node = ref nodes[i];
            if (node.IsActive == 0) continue;

            float targetMoisture = UnifiedPotentialField.SampleUnifiedCellMoisture(
                unifiedField,
                soilVoxelVolume,
                node.Position,
                out float fieldMycelialCharge,
                out bool hasFieldCell,
                out bool hasMoistureSample);

            if (hasMoistureSample)
            {
                node.Moisture01 = Math.Clamp(node.Moisture01 + (targetMoisture - node.Moisture01) * 0.20f, 0.05f, 1.0f);
            }

            float thermalStress = 0.0f;
            if (fluxBus != null)
            {
                float thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                float hydrologyFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);

                if (float.IsFinite(hydrologyFlux) && hydrologyFlux > 0.0f)
                {
                    float hydrationBoost = Math.Clamp(hydrologyFlux * 0.05f, 0.0f, 0.35f);
                    node.Moisture01 = Math.Clamp(node.Moisture01 + (hydrationBoost * 0.25f), 0.05f, 1.0f);
                }

                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    float desiccation = Math.Clamp(thermalFlux * 0.03f, 0.0f, 0.25f);
                    node.Moisture01 = Math.Clamp(node.Moisture01 - (desiccation * 0.15f), 0.05f, 1.0f);
                    thermalStress = Math.Clamp(thermalFlux * 0.85f, 0.0f, 8.0f) * FixedDt * 6.0f;
                }
            }

            if (node.RefractoryTicksRemaining > 0)
            {
                node.RefractoryTicksRemaining--;
            }

            float fieldDriveMv = hasFieldCell && fieldMycelialCharge >= 0.65f && node.RefractoryTicksRemaining == 0
                ? fieldMycelialCharge * 8.0f
                : 0.0f;

            // Leaky membrane relaxation back toward resting potential (-70 mV) plus thermal/mycelial stress
            node.MembranePotentialMv += ((RestingMembranePotentialMv - node.MembranePotentialMv) * 0.08f) + thermalStress + fieldDriveMv;
            node.MembranePotentialMv = Math.Clamp(node.MembranePotentialMv, MinMembranePotentialMv, MaxDepolarizationMv);

            if (unifiedField != null &&
                node.RefractoryTicksRemaining == 0 &&
                node.MembranePotentialMv >= ActionPotentialThresholdMv)
            {
                node.RefractoryTicksRemaining = DefaultRefractoryTicks;
                node.LastFireTick = microTickIndex;
                _totalImpulsesFired++;

                float chamberGain = node.SporeChamberLoaded != 0 ? 1.15f : 1.0f;
                float emitMv = Math.Clamp((node.MembranePotentialMv - RestingMembranePotentialMv) * chamberGain, 10.0f, 120.0f);
                if (fluxBus != null)
                {
                    float fluxMag = Math.Clamp(emitMv * 0.08f, 0.25f, 12.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        fluxMag,
                        _hyphaRangeMeters,
                        microTickIndex,
                        CausalFluxKind.BioElectricSomatic,
                        sourcePillarId: 21));
                }

                EmitNeighborWaves(nodes, i, excludedNodeId: 0, emitMv, _lastPayloadCode);
            }
        }

        // 2. Advance active waves existing at start of tick (new cascade waves start next tick).
        int initialWaveCount = _waves.Count;
        Span<MyceliumImpulseWave> waves = _waves.AsSpan();

        for (int w = 0; w < initialWaveCount; w++)
        {
            // Re-acquire span reference because EmitNeighborWaves may append beyond initialWaveCount
            ref MyceliumImpulseWave wave = ref _waves[w];
            if (wave.Active == 0) continue;

            int srcIdx = FindActiveNodeIndex(nodes, wave.SourceNodeId);
            int dstIdx = FindActiveNodeIndex(nodes, wave.TargetNodeId);
            if (srcIdx < 0 || dstIdx < 0)
            {
                wave.Active = 0;
                continue;
            }

            Vector3 srcPos = nodes[srcIdx].Position;
            Vector3 dstPos = nodes[dstIdx].Position;
            float distance = MathF.Max(0.10f, Vector3.Distance(srcPos, dstPos));

            float conductance01 = Math.Clamp(0.5f * (nodes[srcIdx].Moisture01 + nodes[dstIdx].Moisture01), 0.05f, 1.0f);
            float speedMps = ComputePropagationSpeed(conductance01);
            wave.PropagationSpeedMps = speedMps;

            float stepMeters = speedMps * FixedDt;
            wave.Progress01 += stepMeters / distance;

            // Cable-theory attenuation: wet soil conducts farther with less resistive loss
            float attenuationPerMeter = 0.085f - (0.068f * conductance01);
            wave.AmplitudeMv *= MathF.Exp(-attenuationPerMeter * stepMeters);

            if (!float.IsFinite(wave.AmplitudeMv) || wave.AmplitudeMv < 0.5f)
            {
                wave.Active = 0;
                continue;
            }

            if (wave.Progress01 >= 1.0f)
            {
                uint incomingSrcId = wave.SourceNodeId;
                float deliveredMv = wave.AmplitudeMv;
                ushort payloadCode = wave.PayloadCode;
                wave.Active = 0;

                _totalImpulsesDelivered++;
                _lastPayloadCode = payloadCode;

                ref MyceliumRelayNode dst = ref nodes[dstIdx];
                if (dst.RefractoryTicksRemaining == 0)
                {
                    dst.MembranePotentialMv = Math.Clamp(
                        dst.MembranePotentialMv + deliveredMv,
                        MinMembranePotentialMv,
                        MaxDepolarizationMv);

                    if (dst.MembranePotentialMv >= ActionPotentialThresholdMv)
                    {
                        dst.RefractoryTicksRemaining = DefaultRefractoryTicks;
                        dst.LastFireTick = microTickIndex;
                        _totalImpulsesFired++;

                        float sporeBoost = dst.SporeChamberLoaded != 0 ? 1.12f : 1.0f;
                        float cascadeMv = deliveredMv * (0.72f + 0.20f * conductance01) * sporeBoost;
                        if (fluxBus != null)
                        {
                            float fluxMag = Math.Clamp(cascadeMv * 0.06f, 0.20f, 10.0f);
                            fluxBus.Emit(CausalFluxQuantum.Create(
                                dst.Position,
                                fluxMag,
                                _hyphaRangeMeters,
                                microTickIndex,
                                CausalFluxKind.BioElectricSomatic,
                                sourcePillarId: 21));
                        }
                        if (unifiedField != null)
                        {
                            int wx = (int)MathF.Floor(dst.Position.X);
                            int wy = (int)MathF.Floor(dst.Position.Y);
                            int wz = (int)MathF.Floor(dst.Position.Z);
                            unifiedField.AddTrophicBiomass(wx, wy, wz, 0.0f, 0.0f, Math.Clamp(cascadeMv * 0.006f, 0.01f, 0.30f));
                        }
                        if (cascadeMv >= MinCascadeAmplitudeMv)
                        {
                            EmitNeighborWaves(nodes, dstIdx, incomingSrcId, cascadeMv, payloadCode);
                        }
                    }
                }
            }
        }

        // 3. Compact deactivated waves in-place so _waves.Count equals live waves (0B GC).
        CompactInactiveWaves();
    }

    public bool TryGetNode(uint nodeId, out MyceliumRelayNode node)
    {
        ReadOnlySpan<MyceliumRelayNode> nodes = _nodes.AsReadOnlySpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0 && nodes[i].NodeId == nodeId)
            {
                node = nodes[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    public MyceliumTelegraphSnapshotFrame GetSnapshot()
    {
        ReadOnlySpan<MyceliumRelayNode> nodes = _nodes.AsReadOnlySpan();
        ReadOnlySpan<MyceliumImpulseWave> waves = _waves.AsReadOnlySpan();

        int activeNodes = 0;
        float moistureSum = 0.0f;
        float peakMv = RestingMembranePotentialMv;

        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0) continue;
            activeNodes++;
            moistureSum += nodes[i].Moisture01;
            if (activeNodes == 1 || nodes[i].MembranePotentialMv > peakMv)
            {
                peakMv = nodes[i].MembranePotentialMv;
            }
        }

        int activeWaves = 0;
        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].Active != 0) activeWaves++;
        }

        return new MyceliumTelegraphSnapshotFrame
        {
            MicroTickIndex = _lastMicroTick,
            ActiveNodeCount = activeNodes,
            ActiveWaveCount = activeWaves,
            TotalImpulsesFired = _totalImpulsesFired,
            TotalImpulsesDelivered = _totalImpulsesDelivered,
            MeanMoisture01 = activeNodes > 0 ? moistureSum / activeNodes : 0.0f,
            PeakMembranePotentialMv = activeNodes > 0 ? peakMv : 0.0f,
            LastPayloadCode = _lastPayloadCode
        };
    }

    public int CopyNodesTo(Span<MyceliumRelayNode> destination)
    {
        ReadOnlySpan<MyceliumRelayNode> nodes = _nodes.AsReadOnlySpan();
        int copied = 0;
        for (int i = 0; i < nodes.Length && copied < destination.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                destination[copied++] = nodes[i];
            }
        }
        return copied;
    }

    public int CopyWavesTo(Span<MyceliumImpulseWave> destination)
    {
        ReadOnlySpan<MyceliumImpulseWave> waves = _waves.AsReadOnlySpan();
        int copied = 0;
        for (int i = 0; i < waves.Length && copied < destination.Length; i++)
        {
            if (waves[i].Active != 0)
            {
                destination[copied++] = waves[i];
            }
        }
        return copied;
    }

    private void EmitNeighborWaves(
        Span<MyceliumRelayNode> nodes,
        int sourceIdx,
        uint excludedNodeId,
        float amplitudeMv,
        ushort payloadCode)
    {
        ref readonly MyceliumRelayNode src = ref nodes[sourceIdx];
        for (int j = 0; j < nodes.Length; j++)
        {
            if (j == sourceIdx) continue;
            ref readonly MyceliumRelayNode dst = ref nodes[j];
            if (dst.IsActive == 0 || dst.NodeId == excludedNodeId) continue;

            float distSq = Vector3.DistanceSquared(src.Position, dst.Position);
            if (distSq > _hyphaRangeSq) continue;

            float conductance01 = Math.Clamp(0.5f * (src.Moisture01 + dst.Moisture01), 0.05f, 1.0f);
            float speedMps = ComputePropagationSpeed(conductance01);

            var wave = new MyceliumImpulseWave
            {
                SourceNodeId = src.NodeId,
                TargetNodeId = dst.NodeId,
                AmplitudeMv = amplitudeMv,
                Progress01 = 0.0f,
                PropagationSpeedMps = speedMps,
                PayloadCode = payloadCode,
                Active = 1
            };

            if (!TryEnqueueWave(in wave))
            {
                break;
            }
        }
    }

    private bool TryEnqueueWave(in MyceliumImpulseWave wave)
    {
        Span<MyceliumImpulseWave> waves = _waves.AsSpan();
        for (int i = 0; i < waves.Length; i++)
        {
            if (waves[i].Active == 0)
            {
                waves[i] = wave;
                return true;
            }
        }

        if (_waves.Count >= MaxWaves)
        {
            return false;
        }

        _waves.Add(in wave);
        return true;
    }

    private void CompactInactiveWaves()
    {
        Span<MyceliumImpulseWave> waves = _waves.AsSpan();
        int writeIdx = 0;
        for (int readIdx = 0; readIdx < waves.Length; readIdx++)
        {
            if (waves[readIdx].Active != 0)
            {
                if (writeIdx != readIdx)
                {
                    waves[writeIdx] = waves[readIdx];
                }
                writeIdx++;
            }
        }
        _waves.Count = writeIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputePropagationSpeed(float conductance01) =>
        BasePropagationSpeedMps * (0.45f + 1.35f * Math.Clamp(conductance01, 0.05f, 1.0f));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindActiveNodeIndex(ReadOnlySpan<MyceliumRelayNode> nodes, uint nodeId)
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0 && nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }
}
