using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Unmanaged 4-byte packed state for a single bioluminescent fungal spore lantern node.
/// Models Michaelis-Menten luciferin-luciferase kinetics, oxygen-gated glow, substrate moisture
/// coupling, spore aerosol dispersion, and subterranean Fog-of-War visibility reveal.
/// Pure C#, zero Godot references, 0-byte steady-state GC (Law I).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BioluminescentSporeLanternNode : IEquatable<BioluminescentSporeLanternNode>
{
    public uint NodeId;
    public Vector3 Position;
    public float LuciferinConcentrationMm;
    public float LuciferaseActivity01;
    public float OxygenFraction01;
    public float Moisture01;
    public float ReactionRateMmPerSec;
    public float LuminanceLux;
    public float EffectiveLightRadiusMeters;
    public float SporeReservoir01;
    public float SporeCloudDensityPerM3;
    public float TemperatureK;
    public float PulseBoost01;
    public ulong LastPulseTick;
    public ulong LastFogRevealTick;
    public int FogCellsRevealedByNode;
    public byte IsActive;
    public byte OxygenQuenched;
    public ushort Reserved;

    public readonly bool Equals(BioluminescentSporeLanternNode other) =>
        NodeId == other.NodeId &&
        Position.Equals(other.Position) &&
        LuciferinConcentrationMm.Equals(other.LuciferinConcentrationMm) &&
        LuciferaseActivity01.Equals(other.LuciferaseActivity01) &&
        OxygenFraction01.Equals(other.OxygenFraction01) &&
        Moisture01.Equals(other.Moisture01) &&
        ReactionRateMmPerSec.Equals(other.ReactionRateMmPerSec) &&
        LuminanceLux.Equals(other.LuminanceLux) &&
        EffectiveLightRadiusMeters.Equals(other.EffectiveLightRadiusMeters) &&
        SporeReservoir01.Equals(other.SporeReservoir01) &&
        SporeCloudDensityPerM3.Equals(other.SporeCloudDensityPerM3) &&
        TemperatureK.Equals(other.TemperatureK) &&
        PulseBoost01.Equals(other.PulseBoost01) &&
        LastPulseTick == other.LastPulseTick &&
        LastFogRevealTick == other.LastFogRevealTick &&
        FogCellsRevealedByNode == other.FogCellsRevealedByNode &&
        IsActive == other.IsActive &&
        OxygenQuenched == other.OxygenQuenched &&
        Reserved == other.Reserved;

    public override readonly bool Equals(object? obj) => obj is BioluminescentSporeLanternNode other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(NodeId);
        hash.Add(Position);
        hash.Add(LuciferinConcentrationMm);
        hash.Add(OxygenFraction01);
        hash.Add(Moisture01);
        hash.Add(LuminanceLux);
        hash.Add(SporeCloudDensityPerM3);
        hash.Add(IsActive);
        hash.Add(OxygenQuenched);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Unmanaged telemetry summary frame published once per 60 Hz micro-tick by
/// <see cref="BioluminescentSporeLanternEngine"/>. Pack = 4, 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BioluminescentSporeLanternSnapshotFrame : IEquatable<BioluminescentSporeLanternSnapshotFrame>
{
    public ulong MicroTickIndex;
    public int ActiveLanternCount;
    public int GlowingLanternCount;
    public int OxygenQuenchedCount;
    public int FogCellsRevealed;
    public ulong TotalSporesDispersedCount;
    public ulong TotalPulsesTriggered;
    public float TotalLuminanceLux;
    public float PeakLuminanceLux;
    public float MeanLuciferinMm;
    public float MeanReactionRateMmPerSec;
    public float MeanOxygenFraction01;
    public float MeanMoisture01;
    public float MeanSporeCloudDensityPerM3;

    public readonly bool Equals(BioluminescentSporeLanternSnapshotFrame other) =>
        MicroTickIndex == other.MicroTickIndex &&
        ActiveLanternCount == other.ActiveLanternCount &&
        GlowingLanternCount == other.GlowingLanternCount &&
        OxygenQuenchedCount == other.OxygenQuenchedCount &&
        FogCellsRevealed == other.FogCellsRevealed &&
        TotalSporesDispersedCount == other.TotalSporesDispersedCount &&
        TotalPulsesTriggered == other.TotalPulsesTriggered &&
        TotalLuminanceLux.Equals(other.TotalLuminanceLux) &&
        PeakLuminanceLux.Equals(other.PeakLuminanceLux) &&
        MeanLuciferinMm.Equals(other.MeanLuciferinMm) &&
        MeanReactionRateMmPerSec.Equals(other.MeanReactionRateMmPerSec) &&
        MeanOxygenFraction01.Equals(other.MeanOxygenFraction01) &&
        MeanMoisture01.Equals(other.MeanMoisture01) &&
        MeanSporeCloudDensityPerM3.Equals(other.MeanSporeCloudDensityPerM3);

    public override readonly bool Equals(object? obj) => obj is BioluminescentSporeLanternSnapshotFrame other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MicroTickIndex);
        hash.Add(ActiveLanternCount);
        hash.Add(GlowingLanternCount);
        hash.Add(OxygenQuenchedCount);
        hash.Add(FogCellsRevealed);
        hash.Add(TotalSporesDispersedCount);
        hash.Add(TotalLuminanceLux);
        hash.Add(PeakLuminanceLux);
        return hash.ToHashCode();
    }
}

/// <summary>
/// Reference-typed double-buffered snapshot packet published by <see cref="BioluminescentSporeLanternEngine"/>
/// for lock-free Godot presentation consumption with 0-byte steady-state GC.
/// </summary>
public sealed class BioluminescentSporeLanternSnapshotBuffer
{
    public BioluminescentSporeLanternSnapshotFrame Summary;
    public readonly BioluminescentSporeLanternNode[] Nodes = new BioluminescentSporeLanternNode[BioluminescentSporeLanternEngine.MaxLanternNodes];
    public int NodeCount;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic subterranean bioluminescent fungal spore lantern engine.
/// Models enzymatic Michaelis-Menten luciferin-luciferase kinetics
/// (<c>v = V_max * [S] / (K_m + [S])</c>), oxygen-gated chemiluminescence, moisture &amp; thermal coupling
/// from <see cref="IVoxelVolume"/> and <see cref="CausalFluxBus"/>, fungal spore aerosol dispersion,
/// and ray-occluded subterranean <see cref="SubterraneanFogOfWarEngine"/> visibility reveal.
/// Zero Godot references. Strictly 0-byte steady-state heap allocations (Law I).
/// </summary>
public sealed class BioluminescentSporeLanternEngine
{
    public const int MaxLanternNodes = 32;
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;

    public const float DefaultVMaxMmPerSec = 0.24f;
    public const float DefaultKmMm = 0.65f;
    public const float DefaultKmOxygen = 0.045f;
    public const float OxygenQuenchThreshold = 0.030f;
    public const float DefaultAmbientOxygen01 = 0.21f;
    public const float DefaultLuciferinMm = 2.50f;
    public const float MaxLuciferinMm = 12.0f;
    public const float BaseBiosynthesisMmPerSec = 0.14f;
    public const float DefaultLuxPerReactionUnit = 150.0f;
    public const float MaxLuminanceLux = 42.0f;
    public const float MinFogRevealLux = 1.50f;
    public const float MaxLightRadiusMeters = 14.0f;
    public const float SporeBurstDensityPerM3 = 260.0f;
    public const float MaxSporeCloudDensityPerM3 = 1200.0f;
    public const float SporeDispersionRadiusMeters = 10.0f;
    public const ulong FogRevealIntervalTicks = 15UL;
    public const ulong FluxEmitIntervalTicks = 30UL;

    private static readonly Vector3[] FogRevealRayDirections = BuildIsotropic26Directions();

    private readonly ContiguousBuffer<BioluminescentSporeLanternNode> _nodes = new(MaxLanternNodes);
    private readonly BioluminescentSporeLanternSnapshotBuffer[] _snapshotBuffers =
    {
        new BioluminescentSporeLanternSnapshotBuffer(),
        new BioluminescentSporeLanternSnapshotBuffer()
    };
    private readonly DoubleBufferedSnapshot<BioluminescentSporeLanternSnapshotBuffer> _snapshotBuffer;

    private int _snapshotBufferIdx;
    private uint _nextNodeId = 1u;
    private ulong _lastMicroTick;
    private ulong _totalSporesDispersedCount;
    private ulong _totalPulsesTriggered;
    private int _fogCellsRevealed;
    private BioluminescentSporeLanternSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;

    public BioluminescentSporeLanternEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<BioluminescentSporeLanternSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public ulong TotalSporesDispersedCount => _totalSporesDispersedCount;
    public ulong TotalPulsesTriggered => _totalPulsesTriggered;
    public int FogCellsRevealed => _fogCellsRevealed;
    public BioluminescentSporeLanternSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<BioluminescentSporeLanternSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<BioluminescentSporeLanternNode> Nodes => _nodes.AsReadOnlySpan();

    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Registers a new bioluminescent spore lantern node at <paramref name="position"/>.
    /// Returns the assigned non-zero <c>NodeId</c>, or <c>0</c> if capacity is full or coordinates are non-finite.
    /// </summary>
    public uint RegisterLantern(
        Vector3 position,
        float initialLuciferinMm = DefaultLuciferinMm,
        float initialMoisture01 = 0.65f)
    {
        if (!IsFiniteVector(position))
        {
            return 0u;
        }

        float safeLuciferin = float.IsFinite(initialLuciferinMm)
            ? Math.Clamp(initialLuciferinMm, 0.0f, MaxLuciferinMm)
            : DefaultLuciferinMm;
        float safeMoisture = float.IsFinite(initialMoisture01)
            ? Math.Clamp(initialMoisture01, 0.05f, 1.0f)
            : 0.65f;

        uint nodeId = _nextNodeId++;
        if (nodeId == 0u) nodeId = _nextNodeId++;

        var node = new BioluminescentSporeLanternNode
        {
            NodeId = nodeId,
            Position = position,
            LuciferinConcentrationMm = safeLuciferin,
            LuciferaseActivity01 = 1.0f,
            OxygenFraction01 = DefaultAmbientOxygen01,
            Moisture01 = safeMoisture,
            ReactionRateMmPerSec = 0.0f,
            LuminanceLux = 0.0f,
            EffectiveLightRadiusMeters = 0.0f,
            SporeReservoir01 = 0.35f,
            SporeCloudDensityPerM3 = 45.0f,
            TemperatureK = 293.15f,
            PulseBoost01 = 0.0f,
            LastPulseTick = 0UL,
            LastFogRevealTick = 0UL,
            FogCellsRevealedByNode = 0,
            IsActive = 1,
            OxygenQuenched = 0,
            Reserved = 0
        };

        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0)
            {
                nodes[i] = node;
                return nodeId;
            }
        }

        if (_nodes.Count >= MaxLanternNodes)
        {
            return 0u;
        }

        _nodes.Add(in node);
        return nodeId;
    }

    public bool RemoveLantern(uint nodeId)
    {
        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0 && nodes[i].NodeId == nodeId)
            {
                nodes[i].IsActive = 0;
                nodes[i].LuminanceLux = 0.0f;
                nodes[i].EffectiveLightRadiusMeters = 0.0f;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Feeds luciferin substrate (<c>[S]</c>, mM) into a specific lantern node.
    /// </summary>
    public bool FeedLuciferin(uint nodeId, float luciferinDeltaMm)
    {
        if (!float.IsFinite(luciferinDeltaMm) || luciferinDeltaMm <= 0.0f)
        {
            return false;
        }

        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        int idx = FindActiveNodeIndex(nodes, nodeId);
        if (idx < 0) return false;

        nodes[idx].LuciferinConcentrationMm = Math.Clamp(
            nodes[idx].LuciferinConcentrationMm + luciferinDeltaMm,
            0.0f,
            MaxLuciferinMm);
        return true;
    }

    /// <summary>
    /// Feeds luciferin substrate (<c>[S]</c>, mM) into all active lantern nodes.
    /// </summary>
    public int FeedAll(float luciferinDeltaMm)
    {
        if (!float.IsFinite(luciferinDeltaMm) || luciferinDeltaMm <= 0.0f)
        {
            return 0;
        }

        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        int fed = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0) continue;
            nodes[i].LuciferinConcentrationMm = Math.Clamp(
                nodes[i].LuciferinConcentrationMm + luciferinDeltaMm,
                0.0f,
                MaxLuciferinMm);
            fed++;
        }
        return fed;
    }

    /// <summary>
    /// Triggers a bio-electric luminescence surge and immediate spore aerosol burst on <paramref name="nodeId"/>,
    /// emitting a <see cref="CausalFluxKind.BioElectricSomatic"/> quantum when <paramref name="fluxBus"/> is available.
    /// </summary>
    public bool TriggerPulse(
        uint nodeId,
        float intensity01 = 1.0f,
        ulong microTickIndex = 0UL,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        if (!float.IsFinite(intensity01) || intensity01 <= 0.0f)
        {
            return false;
        }

        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        int idx = FindActiveNodeIndex(nodes, nodeId);
        if (idx < 0) return false;

        float clamped = Math.Clamp(intensity01, 0.1f, 2.0f);
        ApplyPulseToNode(nodes, idx, clamped, microTickIndex, fluxBus);
        return true;
    }

    /// <summary>
    /// Triggers a bio-electric luminescence surge and spore dispersion burst across all active lanterns.
    /// </summary>
    public int TriggerPulseAll(
        float intensity01 = 1.0f,
        ulong microTickIndex = 0UL,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        if (!float.IsFinite(intensity01) || intensity01 <= 0.0f)
        {
            return 0;
        }

        float clamped = Math.Clamp(intensity01, 0.1f, 2.0f);
        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();
        int pulsed = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0) continue;
            ApplyPulseToNode(nodes, i, clamped, microTickIndex, fluxBus);
            pulsed++;
        }
        return pulsed;
    }

    public void Clear()
    {
        _nodes.Clear();
        _nextNodeId = 1u;
        _lastMicroTick = 0UL;
        _totalSporesDispersedCount = 0UL;
        _totalPulsesTriggered = 0UL;
        _fogCellsRevealed = 0;
        _latestSnapshot = default;
    }

    public void Reset()
    {
        Clear();
        PublishDoubleBufferedSnapshot(new BioluminescentSporeLanternSnapshotFrame(), initialized: true);
    }

    /// <summary>
    /// Pure Michaelis-Menten enzymatic reaction velocity:
    /// <c>v = (V_max * [S]) / (K_m + [S])</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMichaelisMentenRate(float substrateMm, float vMaxMmPerSec, float kmMm)
    {
        if (!float.IsFinite(substrateMm) || !float.IsFinite(vMaxMmPerSec) || !float.IsFinite(kmMm))
        {
            return 0.0f;
        }
        if (substrateMm <= 0.0f || vMaxMmPerSec <= 0.0f || kmMm <= 0.0f)
        {
            return 0.0f;
        }

        return (vMaxMmPerSec * substrateMm) / (kmMm + substrateMm);
    }

    /// <summary>
    /// Advances all spore lanterns by one discrete 60 Hz micro-tick.
    /// Evaluates <see cref="IVoxelVolume"/> moisture and oxygen gating, samples
    /// <see cref="CausalFluxKind.Thermal"/> &amp; <see cref="CausalFluxKind.HydrologyPressure"/>,
    /// steps Michaelis-Menten luciferin-luciferase kinetics, disperses spores, emits
    /// <see cref="CausalFluxKind.BioElectricSomatic"/>, reveals <see cref="SubterraneanFogOfWarEngine"/>,
    /// and publishes a lock-free <see cref="DoubleBufferedSnapshot{T}"/>.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public BioluminescentSporeLanternSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        SubterraneanFogOfWarEngine? fogOfWar = null,
        CausalFluxBus? fluxBus = null)
    {
        fluxBus ??= _fluxBus;
        _lastMicroTick = microTickIndex;
        Span<BioluminescentSporeLanternNode> nodes = _nodes.AsSpan();

        int activeCount = 0;
        int glowingCount = 0;
        int quenchedCount = 0;
        float totalLux = 0.0f;
        float peakLux = 0.0f;
        float luciferinSum = 0.0f;
        float rateSum = 0.0f;
        float oxygenSum = 0.0f;
        float moistureSum = 0.0f;
        float sporeDensitySum = 0.0f;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref BioluminescentSporeLanternNode node = ref nodes[i];
            if (node.IsActive == 0) continue;

            activeCount++;

            // 1. Sample IVoxelVolume moisture, local temperature, and O2 aeration state
            if (voxelVolume != null)
            {
                SampleVoxelEnvironment(
                    voxelVolume,
                    node.Position,
                    out float sampledMoisture,
                    out float sampledTempK,
                    out float targetOxygen01);

                node.Moisture01 = Math.Clamp(node.Moisture01 + (sampledMoisture - node.Moisture01) * 0.18f, 0.05f, 1.0f);
                node.TemperatureK = Math.Clamp(node.TemperatureK + (sampledTempK - node.TemperatureK) * 0.12f, 220.0f, 450.0f);
                node.OxygenFraction01 = Math.Clamp(node.OxygenFraction01 + (targetOxygen01 - node.OxygenFraction01) * 0.14f, 0.0f, 0.35f);
            }
            else
            {
                node.OxygenFraction01 = Math.Clamp(node.OxygenFraction01 + (DefaultAmbientOxygen01 - node.OxygenFraction01) * 0.10f, 0.0f, 0.35f);
            }

            // 2. Sample CausalFluxBus thermal and hydrology pressure fields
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
                    float desiccation = Math.Clamp(thermalFlux * 0.025f, 0.0f, 0.20f);
                    node.Moisture01 = Math.Clamp(node.Moisture01 - (desiccation * 0.12f), 0.05f, 1.0f);
                    float heatDeltaK = Math.Clamp(thermalFlux * 1.4f, 0.0f, 45.0f) * FixedDt;
                    node.TemperatureK = Math.Clamp(node.TemperatureK + heatDeltaK, 220.0f, 450.0f);
                }
            }

            // 3. Decay pulse excitation and aerosol settling
            if (node.PulseBoost01 > 0.0f)
            {
                node.PulseBoost01 = MathF.Max(0.0f, node.PulseBoost01 - (0.42f * FixedDt));
            }
            node.SporeCloudDensityPerM3 = Math.Clamp(
                node.SporeCloudDensityPerM3 * MathF.Exp(-0.18f * FixedDt),
                0.0f,
                MaxSporeCloudDensityPerM3);

            // 4. Enzyme thermal curve & moisture gating
            float thermalFactor = ComputeThermalEnzymeActivity(node.TemperatureK);
            float moistureGate = Math.Clamp((node.Moisture01 - 0.10f) / 0.75f, 0.05f, 1.0f);
            node.LuciferaseActivity01 = Math.Clamp(thermalFactor * (0.35f + 0.65f * moistureGate), 0.0f, 1.4f);

            // 5. Oxygen-gated Michaelis-Menten luciferin-luciferase reaction
            bool quenched = node.OxygenFraction01 < OxygenQuenchThreshold;
            node.OxygenQuenched = quenched ? (byte)1 : (byte)0;

            float oxygenGate = quenched
                ? 0.0f
                : node.OxygenFraction01 / (DefaultKmOxygen + node.OxygenFraction01);

            float mmBaseRate = ComputeMichaelisMentenRate(node.LuciferinConcentrationMm, DefaultVMaxMmPerSec, DefaultKmMm);
            float pulseGain = 1.0f + (0.65f * node.PulseBoost01);
            float effectiveRate = mmBaseRate * oxygenGate * node.LuciferaseActivity01 * pulseGain;
            if (!float.IsFinite(effectiveRate) || effectiveRate < 0.0f)
            {
                effectiveRate = 0.0f;
            }

            node.ReactionRateMmPerSec = effectiveRate;

            // Consume luciferin by reaction; replenish via hydrated mycelial biosynthesis
            float consumedMm = effectiveRate * FixedDt;
            float biosynthesisMm = BaseBiosynthesisMmPerSec * moistureGate * Math.Clamp(thermalFactor, 0.15f, 1.15f) * FixedDt;
            node.LuciferinConcentrationMm = Math.Clamp(
                node.LuciferinConcentrationMm - consumedMm + biosynthesisMm,
                0.0f,
                MaxLuciferinMm);

            // 6. Photometric Lux emission & effective light radius
            float lux = quenched
                ? 0.0f
                : Math.Clamp(effectiveRate * DefaultLuxPerReactionUnit * (1.0f + 0.45f * node.PulseBoost01), 0.0f, MaxLuminanceLux);
            node.LuminanceLux = lux;

            float lightRadius = lux >= MinFogRevealLux
                ? Math.Clamp(1.5f + MathF.Sqrt(lux) * 1.85f, 1.5f, MaxLightRadiusMeters)
                : 0.0f;
            node.EffectiveLightRadiusMeters = lightRadius;

            // 7. Fungal spore maturation & aerosol dispersion
            float sporeChargeGain = (0.14f * moistureGate + 0.28f * (lux / MaxLuminanceLux)) * FixedDt;
            node.SporeReservoir01 += sporeChargeGain;
            if (node.SporeReservoir01 >= 1.0f)
            {
                DisperseSporeBurst(nodes, i, intensity01: 1.0f, microTickIndex, fluxBus);
            }

            // 8. Periodic somatic flux emission when strongly bioluminescent
            if (fluxBus != null && lux >= 4.0f && (microTickIndex % FluxEmitIntervalTicks) == ((ulong)i % FluxEmitIntervalTicks))
            {
                float fluxMag = Math.Clamp(lux * 0.09f, 0.20f, 6.0f);
                fluxBus.Emit(CausalFluxQuantum.Create(
                    node.Position,
                    fluxMag,
                    MathF.Max(3.0f, lightRadius),
                    microTickIndex,
                    CausalFluxKind.BioElectricSomatic,
                    sourcePillarId: 22));
            }

            // 9. Subterranean Fog-of-War visibility reveal (ray-occluded, 0B GC)
            if (fogOfWar != null && lux >= MinFogRevealLux && lightRadius >= 1.5f)
            {
                bool due = node.LastFogRevealTick == 0UL ||
                           (microTickIndex >= node.LastFogRevealTick && (microTickIndex - node.LastFogRevealTick) >= FogRevealIntervalTicks);
                if (due)
                {
                    int revealed = RevealFogAroundLantern(ref node, voxelVolume, fogOfWar, microTickIndex);
                    _fogCellsRevealed += revealed;
                }
            }

            // 10. Accumulate telemetry
            if (lux >= MinFogRevealLux) glowingCount++;
            if (quenched) quenchedCount++;
            totalLux += lux;
            if (lux > peakLux) peakLux = lux;
            luciferinSum += node.LuciferinConcentrationMm;
            rateSum += effectiveRate;
            oxygenSum += node.OxygenFraction01;
            moistureSum += node.Moisture01;
            sporeDensitySum += node.SporeCloudDensityPerM3;
        }

        _latestSnapshot = new BioluminescentSporeLanternSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveLanternCount = activeCount,
            GlowingLanternCount = glowingCount,
            OxygenQuenchedCount = quenchedCount,
            FogCellsRevealed = _fogCellsRevealed,
            TotalSporesDispersedCount = _totalSporesDispersedCount,
            TotalPulsesTriggered = _totalPulsesTriggered,
            TotalLuminanceLux = totalLux,
            PeakLuminanceLux = peakLux,
            MeanLuciferinMm = activeCount > 0 ? luciferinSum / activeCount : 0.0f,
            MeanReactionRateMmPerSec = activeCount > 0 ? rateSum / activeCount : 0.0f,
            MeanOxygenFraction01 = activeCount > 0 ? oxygenSum / activeCount : 0.0f,
            MeanMoisture01 = activeCount > 0 ? moistureSum / activeCount : 0.0f,
            MeanSporeCloudDensityPerM3 = activeCount > 0 ? sporeDensitySum / activeCount : 0.0f
        };

        PublishDoubleBufferedSnapshot(_latestSnapshot, initialized: true);
        return _latestSnapshot;
    }

    /// <summary>
    /// Convenience alias for <see cref="Step"/> matching <see cref="FungalMyceliumTelegraphEngine"/>.
    /// </summary>
    public void Tick(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        SubterraneanFogOfWarEngine? fogOfWar = null,
        CausalFluxBus? fluxBus = null)
    {
        Step(microTickIndex, voxelVolume, fogOfWar, fluxBus);
    }

    public bool TryGetNode(uint nodeId, out BioluminescentSporeLanternNode node)
    {
        ReadOnlySpan<BioluminescentSporeLanternNode> nodes = _nodes.AsReadOnlySpan();
        int idx = FindActiveNodeIndex(nodes, nodeId);
        if (idx >= 0)
        {
            node = nodes[idx];
            return true;
        }

        node = default;
        return false;
    }

    public BioluminescentSporeLanternSnapshotFrame GetSnapshot() => _latestSnapshot;

    public int CopyNodesTo(Span<BioluminescentSporeLanternNode> destination)
    {
        ReadOnlySpan<BioluminescentSporeLanternNode> nodes = _nodes.AsReadOnlySpan();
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

    private void ApplyPulseToNode(
        Span<BioluminescentSporeLanternNode> nodes,
        int idx,
        float intensity01,
        ulong microTickIndex,
        CausalFluxBus? fluxBus)
    {
        ref BioluminescentSporeLanternNode node = ref nodes[idx];
        node.PulseBoost01 = Math.Clamp(MathF.Max(node.PulseBoost01, intensity01), 0.0f, 2.0f);
        node.LuciferinConcentrationMm = Math.Clamp(node.LuciferinConcentrationMm + (0.35f * intensity01), 0.0f, MaxLuciferinMm);
        node.LastPulseTick = microTickIndex;
        _totalPulsesTriggered++;

        DisperseSporeBurst(nodes, idx, intensity01, microTickIndex, fluxBus);

        if (fluxBus != null)
        {
            float range = Math.Clamp(MathF.Max(4.0f, node.EffectiveLightRadiusMeters + 3.0f * intensity01), 4.0f, 18.0f);
            fluxBus.Emit(CausalFluxQuantum.Create(
                node.Position,
                Math.Clamp(3.5f * intensity01, 0.5f, 12.0f),
                range,
                microTickIndex,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 22));
        }
    }

    private void DisperseSporeBurst(
        Span<BioluminescentSporeLanternNode> nodes,
        int sourceIdx,
        float intensity01,
        ulong microTickIndex,
        CausalFluxBus? fluxBus)
    {
        ref BioluminescentSporeLanternNode src = ref nodes[sourceIdx];
        src.SporeReservoir01 = 0.15f;
        src.SporeCloudDensityPerM3 = Math.Clamp(
            src.SporeCloudDensityPerM3 + (SporeBurstDensityPerM3 * intensity01),
            0.0f,
            MaxSporeCloudDensityPerM3);
        _totalSporesDispersedCount++;

        float rangeSq = SporeDispersionRadiusMeters * SporeDispersionRadiusMeters;
        for (int j = 0; j < nodes.Length; j++)
        {
            if (j == sourceIdx) continue;
            ref BioluminescentSporeLanternNode neighbor = ref nodes[j];
            if (neighbor.IsActive == 0) continue;

            float distSq = Vector3.DistanceSquared(src.Position, neighbor.Position);
            if (distSq <= rangeSq)
            {
                float falloff = 1.0f - (MathF.Sqrt(distSq) / SporeDispersionRadiusMeters);
                neighbor.LuciferinConcentrationMm = Math.Clamp(
                    neighbor.LuciferinConcentrationMm + (0.12f * falloff * intensity01),
                    0.0f,
                    MaxLuciferinMm);
                neighbor.SporeCloudDensityPerM3 = Math.Clamp(
                    neighbor.SporeCloudDensityPerM3 + (45.0f * falloff * intensity01),
                    0.0f,
                    MaxSporeCloudDensityPerM3);
            }
        }

        if (fluxBus != null)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                src.Position,
                Math.Clamp(1.6f * intensity01, 0.25f, 8.0f),
                SporeDispersionRadiusMeters,
                microTickIndex,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 22));
        }
    }

    private int RevealFogAroundLantern(
        ref BioluminescentSporeLanternNode node,
        IVoxelVolume? voxelVolume,
        SubterraneanFogOfWarEngine fogOfWar,
        ulong microTickIndex)
    {
        node.LastFogRevealTick = microTickIndex;
        int ox = (int)MathF.Floor(node.Position.X);
        int oy = (int)MathF.Floor(node.Position.Y);
        int oz = (int)MathF.Floor(node.Position.Z);

        int revealed = 0;
        if (fogOfWar.GetDiscoveryState(ox, oy, oz) == DiscoveryState.Undiscovered &&
            fogOfWar.SetDiscoveryState(ox, oy, oz, DiscoveryState.ExploredFog))
        {
            revealed++;
        }

        float radius = Math.Clamp(node.EffectiveLightRadiusMeters, 1.5f, MaxLightRadiusMeters);

        if (voxelVolume == null)
        {
            for (int r = 0; r < FogRevealRayDirections.Length; r++)
            {
                Vector3 dir = FogRevealRayDirections[r];
                int maxSteps = (int)MathF.Floor(radius);
                for (int step = 1; step <= maxSteps; step++)
                {
                    int vx = (int)MathF.Floor(node.Position.X + dir.X * step);
                    int vy = (int)MathF.Floor(node.Position.Y + dir.Y * step);
                    int vz = (int)MathF.Floor(node.Position.Z + dir.Z * step);
                    if (fogOfWar.GetDiscoveryState(vx, vy, vz) == DiscoveryState.Undiscovered &&
                        fogOfWar.SetDiscoveryState(vx, vy, vz, DiscoveryState.ExploredFog))
                    {
                        revealed++;
                    }
                }
            }
            node.FogCellsRevealedByNode += revealed;
            return revealed;
        }

        for (int r = 0; r < FogRevealRayDirections.Length; r++)
        {
            Vector3 dir = FogRevealRayDirections[r];
            bool hit = VoxelRaycast.Cast(voxelVolume, node.Position, dir, radius, out VoxelRaycastHit rayHit, hitFluids: false);
            float clearDist = hit ? MathF.Max(0.0f, rayHit.Distance - 0.1f) : radius;

            int steps = (int)MathF.Floor(clearDist);
            for (int s = 1; s <= steps; s++)
            {
                int vx = (int)MathF.Floor(node.Position.X + dir.X * s);
                int vy = (int)MathF.Floor(node.Position.Y + dir.Y * s);
                int vz = (int)MathF.Floor(node.Position.Z + dir.Z * s);
                if (fogOfWar.GetDiscoveryState(vx, vy, vz) == DiscoveryState.Undiscovered &&
                    fogOfWar.SetDiscoveryState(vx, vy, vz, DiscoveryState.ExploredFog))
                {
                    revealed++;
                }
            }

            if (hit &&
                fogOfWar.GetDiscoveryState(rayHit.VoxelX, rayHit.VoxelY, rayHit.VoxelZ) == DiscoveryState.Undiscovered &&
                fogOfWar.SetDiscoveryState(rayHit.VoxelX, rayHit.VoxelY, rayHit.VoxelZ, DiscoveryState.ExploredFog))
            {
                revealed++;
            }
        }

        node.FogCellsRevealedByNode += revealed;
        return revealed;
    }

    private void PublishDoubleBufferedSnapshot(BioluminescentSporeLanternSnapshotFrame summary, bool initialized)
    {
        _snapshotBufferIdx ^= 1;
        BioluminescentSporeLanternSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = summary;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.Initialized = initialized;
        _snapshotBuffer.Publish(next);
    }

    private static void SampleVoxelEnvironment(
        IVoxelVolume volume,
        Vector3 worldPos,
        out float moisture01,
        out float temperatureK,
        out float targetOxygen01)
    {
        int cx = (int)MathF.Floor(worldPos.X);
        int cy = (int)MathF.Floor(worldPos.Y);
        int cz = (int)MathF.Floor(worldPos.Z);

        Voxel center = volume.GetVoxel(cx, cy, cz);
        Voxel above = volume.GetVoxel(cx, cy + 1, cz);

        if ((center.IsFluid && !center.IsSolid) || (above.IsFluid && !above.IsSolid))
        {
            targetOxygen01 = 0.012f; // Submerged/waterlogged hypoxia
        }
        else if (center.IsSolid && above.IsSolid)
        {
            targetOxygen01 = 0.018f; // Entombed rock pocket hypoxia
        }
        else
        {
            targetOxygen01 = DefaultAmbientOxygen01;
        }

        float weightedMoisture = 0.0f;
        float totalWeight = 0.0f;
        float tempSum = 0.0f;
        int tempSamples = 0;

        for (int dy = -1; dy <= 0; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = volume.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (v.TemperatureK > 100)
                    {
                        tempSum += v.TemperatureK;
                        tempSamples++;
                    }

                    if (v.Material == MaterialId.None) continue;

                    if (v.Material == MaterialId.LiquidWater || v.IsFluid)
                    {
                        float waterFactor = Math.Max(0.80f, v.FluidSlider);
                        weightedMoisture += waterFactor * 2.0f;
                        totalWeight += 2.0f;
                    }
                    else if (MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Soil)
                    {
                        float soilMoisture = Math.Clamp(
                            Math.Max(0.24f, v.Sliders.MoistureSlider) + (v.Sliders.MudSiltLevel / 3.0f) * 0.18f,
                            0.15f,
                            1.0f);
                        weightedMoisture += soilMoisture * 1.5f;
                        totalWeight += 1.5f;
                    }
                    else if (v.IsSolid)
                    {
                        float rockMoisture = Math.Clamp(0.12f + v.Sliders.MoistureSlider * 0.55f, 0.08f, 0.65f);
                        weightedMoisture += rockMoisture * 0.5f;
                        totalWeight += 0.5f;
                    }
                }
            }
        }

        moisture01 = totalWeight > 1e-4f
            ? Math.Clamp(weightedMoisture / totalWeight, 0.05f, 1.0f)
            : 0.22f;
        temperatureK = tempSamples > 0 ? tempSum / tempSamples : 293.15f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeThermalEnzymeActivity(float temperatureK)
    {
        if (!float.IsFinite(temperatureK)) return 1.0f;
        if (temperatureK < 255.0f || temperatureK > 345.0f) return 0.05f;
        if (temperatureK <= 303.0f)
        {
            return Math.Clamp(0.25f + ((temperatureK - 255.0f) / 48.0f) * 0.90f, 0.05f, 1.15f);
        }
        // Heat denaturation above 303 K
        return Math.Clamp(1.15f - ((temperatureK - 303.0f) / 42.0f) * 1.10f, 0.05f, 1.15f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindActiveNodeIndex(ReadOnlySpan<BioluminescentSporeLanternNode> nodes, uint nodeId)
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFiniteVector(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static Vector3[] BuildIsotropic26Directions()
    {
        var dirs = new Vector3[26];
        int idx = 0;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    dirs[idx++] = Vector3.Normalize(new Vector3(dx, dy, dz));
                }
            }
        }
        return dirs;
    }
}
