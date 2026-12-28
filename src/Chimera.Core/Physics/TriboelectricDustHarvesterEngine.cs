using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fault state of a <see cref="TriboelectricHarvesterNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum TriboelectricHarvesterStatus : byte
{
    Idle = 0,
    Charging = 1,
    ArcDischarge = 2,
    Grounded = 3,
    DustClogged = 4
}

/// <summary>
/// Unmanaged state for a single triboelectric particulate dust harvester and HV capacitor tower.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="TriboelectricDustHarvesterEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TriboelectricHarvesterNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 LocalWindVelocityMps;
    public float WindSpeedMps;
    public float AmbientDustMgM3;
    public float DustMassFluxKgPerSec;
    public float TriboSeriesAffinity;
    public float TriboCurrentMicroAmps;
    public float CapacitorBankVoltageV;
    public float PaschenBreakdownVoltageV;
    public float GapDistanceM;
    public float CapacitanceMicroFarads;
    public float StoredEnergyJoules;
    public float TotalDischargedEnergyJoules;
    public float LastArcPulseEnergyJoules;
    public float LocalPressurePa;
    public float AmbientTempK;
    public float AmbientMoisture01;
    public float LeakageCurrentMicroAmps;
    public float DustCakeLoadKg;
    public float DustCakeCapacityKg;
    public float DustCake01;
    public int ArcPulseTicksRemaining;
    public int ShakeCleanTicksRemaining;
    public uint ArcDischargeCount;
    public uint ShakeCleanCount;
    public TriboelectricHarvesterStatus Status;
    public byte IsActive;
    public byte AutoShakeCleanEnabled;
    private byte _reserved;

    /// <summary>True while an HV Paschen breakdown arc-pulse is actively discharging.</summary>
    public readonly bool IsArcing => Status == TriboelectricHarvesterStatus.ArcDischarge || ArcPulseTicksRemaining > 0;

    /// <summary>True when moisture or fluid immersion shunts the HV insulator to ground.</summary>
    public readonly bool IsGrounded => Status == TriboelectricHarvesterStatus.Grounded;

    /// <summary>True when accumulated dielectric dust cake shields triboelectric charge separation.</summary>
    public readonly bool IsDustClogged => Status == TriboelectricHarvesterStatus.DustClogged;

    /// <summary>Normalized capacitor voltage relative to the current Paschen breakdown threshold [0.0..1.0].</summary>
    public readonly float CapacitorCharge01 =>
        PaschenBreakdownVoltageV > 1.0f
            ? Math.Clamp(CapacitorBankVoltageV / PaschenBreakdownVoltageV, 0.0f, 1.0f)
            : 0.0f;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="TriboelectricDustHarvesterEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TriboelectricHarvesterSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int ChargingNodeCount;
    public int ArcingNodeCount;
    public int GroundedNodeCount;
    public int CloggedNodeCount;
    public float MeanWindSpeedMps;
    public float MeanTriboCurrentMicroAmps;
    public float PeakCapacitorVoltageV;
    public float MeanPaschenBreakdownV;
    public float TotalStoredEnergyJoules;
    public float TotalDischargedEnergyJoules;
    public float MeanDustCake01;
    public uint TotalArcDischarges;
    public uint TotalShakeCleans;
    public int CoupledVoxelsSampled;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class TriboelectricHarvesterSnapshotBuffer
{
    public TriboelectricHarvesterSnapshotFrame Summary;
    public readonly TriboelectricHarvesterNode[] Nodes =
        new TriboelectricHarvesterNode[TriboelectricDustHarvesterEngine.MaxNodes];
    public int NodeCount;
    public Vector3 GlobalWindVelocityMps;
    public float GlobalAmbientDustMgM3;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic triboelectric particulate dust harvester engine.
/// Models tribo-series contact electrification (<c>I_tribo proportional to m_dot_dust * v_wind</c>),
/// HV polypropylene capacitor bank voltage buildup, Paschen's Law breakdown arc-pulse discharge
/// (<c>V_b(p * d)</c>), dielectric moisture grounding leakage, collector dust-cake clogging and
/// mechanical shake-clean cycles, read-only <see cref="IVoxelVolume"/> mineral/strata coupling,
/// optional <see cref="AtmosphericWeatherEngine"/> wind/humidity sampling, bidirectional
/// <see cref="UnifiedPotentialField"/> thermal/stress flux coupling (zero raw <c>SetVoxel</c> bypasses),
/// and <see cref="CausalFluxBus"/> shockwave/bio-electric emission &amp; thermal/hydrology sampling.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class TriboelectricDustHarvesterEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    // Physical SI & Paschen Air Breakdown Constants
    public const float StandardAtmosphericPressurePa = 101325.0f;
    public const float AmbientCavernTempK = 293.15f;
    public const float PaschenAirA = 11.25f;              // 1 / (Pa * m)
    public const float PaschenAirB = 273.8f;              // V / (Pa * m)
    public const float PaschenSecondaryGamma = 0.02f;     // Secondary electron emission coeff
    public const float DefaultGapDistanceM = 0.006f;      // 6 mm spark gap (~22.2 kV at 1 atm)
    public const float MinGapDistanceM = 0.001f;
    public const float MaxGapDistanceM = 0.030f;
    public const float DefaultCapacitanceUf = 0.25f;      // 250 nF HV pulse bank
    public const float MinCapacitanceUf = 0.02f;
    public const float MaxCapacitanceUf = 20.0f;
    public const float DefaultTriboSeriesAffinity = 1.15f;
    public const float DefaultDustCakeCapacityKg = 0.40f;
    public const float DustClogThreshold01 = 0.85f;
    public const float AutoShakeTrigger01 = 0.96f;
    public const float MoistureGroundThreshold01 = 0.78f;
    public const float DefaultGlobalDustMgM3 = 38.0f;
    public const float CollectorVaneAreaM2 = 1.80f;
    public const int ArcPulseDurationTicks = 12;
    public const int ShakeCleanDurationTicks = 18;

    private const float BarometricScaleDecayPerM = 0.00012f;
    private const float PaschenDenominatorFloor = 0.65f;
    private const float QuenchVoltageFraction = 0.08f;
    private const float DustAdhesionYield = 0.14f;
    private const float DryInsulatorResistanceGOhm = 120.0f;
    private const int SampleRadiusVoxels = 1;
    private const byte TriboPillarId = 15;

    private readonly ContiguousBuffer<TriboelectricHarvesterNode> _nodes;
    private readonly ulong[] _nextFluxEmitTick;
    private readonly TriboelectricHarvesterSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<TriboelectricHarvesterSnapshotBuffer> _snapshotBuffer;

    private int _snapshotBufferIdx;
    private uint _nextNodeId;
    private Vector3 _globalWindVelocityMps;
    private Vector3 _windGustVelocityMps;
    private float _globalAmbientDustMgM3;
    private float _dustGustBoostMgM3;
    private uint _totalArcDischarges;
    private uint _totalShakeCleans;
    private TriboelectricHarvesterSnapshotFrame _latestSnapshot;
    private UnifiedPotentialField? _unifiedField;
    private CausalFluxBus? _fluxBus;

    public TriboelectricDustHarvesterEngine()
    {
        _nodes = new ContiguousBuffer<TriboelectricHarvesterNode>(MaxNodes);
        _nextFluxEmitTick = new ulong[MaxNodes];
        _nextNodeId = 1u;
        _globalWindVelocityMps = new Vector3(5.2f, 0.0f, 1.4f);
        _windGustVelocityMps = Vector3.Zero;
        _globalAmbientDustMgM3 = DefaultGlobalDustMgM3;
        _dustGustBoostMgM3 = 0.0f;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalWindVelocityMps = _globalWindVelocityMps;
        _snapshotBuffers[0].GlobalAmbientDustMgM3 = _globalAmbientDustMgM3;
        _snapshotBuffer = new DoubleBufferedSnapshot<TriboelectricHarvesterSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public Vector3 GlobalWindVelocityMps => _globalWindVelocityMps;
    public float GlobalAmbientDustMgM3 => _globalAmbientDustMgM3;
    public UnifiedPotentialField? UnifiedField => _unifiedField;
    public CausalFluxBus? FluxBus => _fluxBus;
    public TriboelectricHarvesterSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<TriboelectricHarvesterSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<TriboelectricHarvesterNode> Nodes => _nodes.AsReadOnlySpan();

    /// <summary>
    /// Attaches or detaches the authoritative <see cref="UnifiedPotentialField"/> for 0B GC
    /// thermal/moisture/stress coupling without raw <c>SetVoxel</c> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar shockwave,
    /// bio-electric somatic, thermal, and hydrology pressure coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Computes Paschen's Law breakdown voltage <c>V_b(p * d)</c> for air at pressure
    /// <paramref name="pressurePa"/> and electrode spark-gap <paramref name="gapDistanceM"/>,
    /// attenuated smoothly by dielectric humidity <paramref name="moisture01"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputePaschenBreakdownVoltage(
        float pressurePa,
        float gapDistanceM,
        float moisture01 = 0.25f)
    {
        float p = float.IsFinite(pressurePa) ? Math.Clamp(pressurePa, 2000.0f, 350000.0f) : StandardAtmosphericPressurePa;
        float d = float.IsFinite(gapDistanceM) ? Math.Clamp(gapDistanceM, MinGapDistanceM, MaxGapDistanceM) : DefaultGapDistanceM;
        float rh = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.25f;

        float gammaTerm = MathF.Log(1.0f + (1.0f / PaschenSecondaryGamma));
        float minPd = (MathF.E * gammaTerm) / PaschenAirA;
        float pd = MathF.Max(p * d, minPd * 1.15f);

        float denom = MathF.Max(PaschenDenominatorFloor, MathF.Log(PaschenAirA * pd) - MathF.Log(gammaTerm));
        float dryBreakdownV = (PaschenAirB * pd) / denom;
        float humidityAtten = 1.0f - (0.18f * Math.Clamp(rh, 0.0f, 0.85f));
        return Math.Clamp(dryBreakdownV * humidityAtten, 327.0f, 150000.0f);
    }

    /// <summary>
    /// Computes tribo-series particulate separation current (microAmps) proportional to
    /// dust mass impingement rate (<c>m_dot_dust</c>) and impact wind speed (<c>v_wind</c>),
    /// scaled by tribo-series affinity and attenuated by dielectric dust-cake shielding.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTriboelectricCurrentMicroAmps(
        float dustMassFluxKgPerSec,
        float windSpeedMps,
        float triboSeriesAffinity,
        float dustCake01)
    {
        if (!float.IsFinite(dustMassFluxKgPerSec) || dustMassFluxKgPerSec <= 0.0f ||
            !float.IsFinite(windSpeedMps) || windSpeedMps <= 0.0f)
        {
            return 0.0f;
        }

        float affinity = float.IsFinite(triboSeriesAffinity) ? Math.Clamp(triboSeriesAffinity, 0.10f, 2.50f) : DefaultTriboSeriesAffinity;
        float cake = float.IsFinite(dustCake01) ? Math.Clamp(dustCake01, 0.0f, 1.0f) : 0.0f;
        float shielding = 1.0f - (0.90f * cake * cake);

        // Charge-to-mass yield scales linearly with impact wind speed: I_tribo ~ m_dot_dust * v_wind
        const float TriboYieldMicroCoulombsPerKgPerMps = 4.2e5f;
        float rawMicroAmps = dustMassFluxKgPerSec * windSpeedMps * TriboYieldMicroCoulombsPerKgPerMps * affinity * shielding;
        return float.IsFinite(rawMicroAmps) ? Math.Clamp(rawMicroAmps, 0.0f, 25000.0f) : 0.0f;
    }

    /// <summary>
    /// Registers a triboelectric dust harvester tower at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterHarvester(
        Vector3 position,
        float gapDistanceM = DefaultGapDistanceM,
        float capacitanceUf = DefaultCapacitanceUf,
        float triboSeriesAffinity = DefaultTriboSeriesAffinity,
        bool autoShakeCleanEnabled = true)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = SanitizeVector(position, Vector3.Zero);
        float safeGap = float.IsFinite(gapDistanceM)
            ? Math.Clamp(gapDistanceM, MinGapDistanceM, MaxGapDistanceM)
            : DefaultGapDistanceM;
        float safeCapUf = float.IsFinite(capacitanceUf)
            ? Math.Clamp(capacitanceUf, MinCapacitanceUf, MaxCapacitanceUf)
            : DefaultCapacitanceUf;
        float safeAffinity = float.IsFinite(triboSeriesAffinity)
            ? Math.Clamp(triboSeriesAffinity, 0.25f, 2.50f)
            : DefaultTriboSeriesAffinity;

        float initialPressurePa = ComputeAltitudePressurePa(safePos.Y);
        float initialVb = ComputePaschenBreakdownVoltage(initialPressurePa, safeGap, 0.25f);

        uint id = _nextNodeId++;
        int slot = _nodes.Count;
        _nextFluxEmitTick[slot] = 0UL;

        _nodes.Add(new TriboelectricHarvesterNode
        {
            NodeId = id,
            Position = safePos,
            LocalWindVelocityMps = _globalWindVelocityMps,
            WindSpeedMps = _globalWindVelocityMps.Length(),
            AmbientDustMgM3 = _globalAmbientDustMgM3,
            DustMassFluxKgPerSec = 0.0f,
            TriboSeriesAffinity = safeAffinity,
            TriboCurrentMicroAmps = 0.0f,
            CapacitorBankVoltageV = 0.0f,
            PaschenBreakdownVoltageV = initialVb,
            GapDistanceM = safeGap,
            CapacitanceMicroFarads = safeCapUf,
            StoredEnergyJoules = 0.0f,
            TotalDischargedEnergyJoules = 0.0f,
            LastArcPulseEnergyJoules = 0.0f,
            LocalPressurePa = initialPressurePa,
            AmbientTempK = AmbientCavernTempK,
            AmbientMoisture01 = 0.25f,
            LeakageCurrentMicroAmps = 0.0f,
            DustCakeLoadKg = 0.0f,
            DustCakeCapacityKg = DefaultDustCakeCapacityKg,
            DustCake01 = 0.0f,
            ArcPulseTicksRemaining = 0,
            ShakeCleanTicksRemaining = 0,
            ArcDischargeCount = 0u,
            ShakeCleanCount = 0u,
            Status = TriboelectricHarvesterStatus.Idle,
            IsActive = 1,
            AutoShakeCleanEnabled = autoShakeCleanEnabled ? (byte)1 : (byte)0
        });

        return id;
    }

    /// <summary>
    /// Sets the baseline ambient wind velocity (m/s) used when no external wind source overrides it.
    /// </summary>
    public void SetGlobalWindVelocity(Vector3 windVelocityMps)
    {
        Vector3 safe = SanitizeVector(windVelocityMps, Vector3.Zero);
        float speed = safe.Length();
        if (speed > 80.0f)
        {
            safe = (safe / speed) * 80.0f;
        }
        _globalWindVelocityMps = safe;
    }

    /// <summary>
    /// Sets the baseline ambient suspended dust concentration (mg/m^3).
    /// </summary>
    public void SetAmbientDustLoadMgM3(float dustMgM3)
    {
        if (!float.IsFinite(dustMgM3)) return;
        _globalAmbientDustMgM3 = Math.Clamp(dustMgM3, 0.0f, 500.0f);
    }

    /// <summary>
    /// Injects a transient particulate wind gust (m/s) and optional suspended dust burst (mg/m^3)
    /// that decays smoothly over subsequent ticks.
    /// </summary>
    public void InjectWindGust(Vector3 gustVelocityMps, float dustBoostMgM3 = 35.0f)
    {
        Vector3 safe = SanitizeVector(gustVelocityMps, Vector3.Zero);
        _windGustVelocityMps = ClampVectorLength(_windGustVelocityMps + safe, 85.0f);
        if (float.IsFinite(dustBoostMgM3) && dustBoostMgM3 > 0.0f)
        {
            _dustGustBoostMgM3 = Math.Clamp(_dustGustBoostMgM3 + dustBoostMgM3, 0.0f, 450.0f);
        }
    }

    /// <summary>
    /// Manually triggers an HV arc-pulse discharge on <paramref name="nodeId"/> if any stored voltage exists.
    /// </summary>
    public bool TriggerArcDischarge(uint nodeId)
    {
        Span<TriboelectricHarvesterNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0 || nodes[idx].IsActive == 0)
        {
            return false;
        }

        return ExecuteArcDischarge(ref nodes[idx], idx, _latestSnapshot.MicroTickIndex, _unifiedField, _fluxBus);
    }

    /// <summary>
    /// Manually triggers an HV arc-pulse discharge across all active harvesters with stored capacitor voltage.
    /// </summary>
    public int TriggerArcDischargeAll()
    {
        Span<TriboelectricHarvesterNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0 &&
                ExecuteArcDischarge(ref nodes[i], i, _latestSnapshot.MicroTickIndex, _unifiedField, _fluxBus))
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// Triggers a mechanical collector shake-clean cycle on <paramref name="nodeId"/>, shedding accumulated dust cake.
    /// </summary>
    public bool ShakeCleanNode(uint nodeId)
    {
        Span<TriboelectricHarvesterNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0 || nodes[idx].IsActive == 0)
        {
            return false;
        }

        ExecuteShakeClean(ref nodes[idx], _latestSnapshot.MicroTickIndex, _fluxBus);
        return true;
    }

    /// <summary>
    /// Triggers a mechanical shake-clean cycle across all active harvesters.
    /// </summary>
    public int ShakeCleanAll()
    {
        Span<TriboelectricHarvesterNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                ExecuteShakeClean(ref nodes[i], _latestSnapshot.MicroTickIndex, _fluxBus);
                count++;
            }
        }
        return count;
    }

    /// <summary>
    /// Looks up a registered harvester node by <paramref name="nodeId"/> without heap allocations.
    /// </summary>
    public bool TryGetHarvester(uint nodeId, out TriboelectricHarvesterNode node)
    {
        ReadOnlySpan<TriboelectricHarvesterNode> nodes = _nodes.AsReadOnlySpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx >= 0)
        {
            node = nodes[idx];
            return true;
        }
        node = default;
        return false;
    }

    /// <summary>
    /// Copies active harvester nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyNodesTo(Span<TriboelectricHarvesterNode> destination)
    {
        ReadOnlySpan<TriboelectricHarvesterNode> span = _nodes.AsReadOnlySpan();
        int count = Math.Min(span.Length, destination.Length);
        span.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Clears all registered harvesters and resets telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
        _nextNodeId = 1u;
        _globalWindVelocityMps = new Vector3(5.2f, 0.0f, 1.4f);
        _windGustVelocityMps = Vector3.Zero;
        _globalAmbientDustMgM3 = DefaultGlobalDustMgM3;
        _dustGustBoostMgM3 = 0.0f;
        _totalArcDischarges = 0u;
        _totalShakeCleans = 0u;
        _latestSnapshot = default;

        _snapshotBufferIdx ^= 1;
        TriboelectricHarvesterSnapshotBuffer buf = _snapshotBuffers[_snapshotBufferIdx];
        buf.Summary = default;
        buf.NodeCount = 0;
        buf.GlobalWindVelocityMps = _globalWindVelocityMps;
        buf.GlobalAmbientDustMgM3 = _globalAmbientDustMgM3;
        buf.Initialized = true;
        _snapshotBuffer.Publish(buf);
    }

    /// <summary>
    /// Advances all active triboelectric dust harvesters by one deterministic 60 Hz micro-tick,
    /// coupling read-only <see cref="IVoxelVolume"/> strata, optional <see cref="AtmosphericWeatherEngine"/>
    /// wind &amp; humidity, bidirectional <see cref="UnifiedPotentialField"/> flux (zero raw <c>SetVoxel</c> bypasses),
    /// and <see cref="CausalFluxBus"/> shockwave/bio-electric emission &amp; thermal/hydrology sampling.
    /// Strictly 0-byte steady-state GC allocation.
    /// </summary>
    public TriboelectricHarvesterSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        AtmosphericWeatherEngine? orographicWeather = null,
        UnifiedPotentialField? unifiedField = null,
        CausalFluxBus? fluxBus = null)
    {
        unifiedField ??= _unifiedField;
        fluxBus ??= _fluxBus;

        // Exponentially relax transient gusts each fixed tick
        float gustDecay = MathF.Exp(-0.14f * FixedDeltaTime);
        _windGustVelocityMps *= gustDecay;
        if (_windGustVelocityMps.LengthSquared() < 1.0e-4f)
        {
            _windGustVelocityMps = Vector3.Zero;
        }

        _dustGustBoostMgM3 *= gustDecay;
        if (_dustGustBoostMgM3 < 0.05f)
        {
            _dustGustBoostMgM3 = 0.0f;
        }

        Span<TriboelectricHarvesterNode> nodes = _nodes.AsSpan();
        int activeCount = 0;
        int chargingCount = 0;
        int arcingCount = 0;
        int groundedCount = 0;
        int cloggedCount = 0;
        int totalVoxelsSampled = 0;

        float sumWindMps = 0.0f;
        float sumCurrentUa = 0.0f;
        float peakVoltageV = 0.0f;
        float sumPaschenV = 0.0f;
        float totalStoredJ = 0.0f;
        float sumDustCake01 = 0.0f;

        for (int i = 0; i < nodes.Length; i++)
        {
            ref TriboelectricHarvesterNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            if (node.ArcPulseTicksRemaining > 0)
            {
                node.ArcPulseTicksRemaining--;
            }
            if (node.ShakeCleanTicksRemaining > 0)
            {
                node.ShakeCleanTicksRemaining--;
            }

            // 1. Sample read-only IVoxelVolume and UnifiedPotentialField strata (zero SetVoxel calls)
            SampleStrataAndDustEnvironment(
                node.Position,
                voxelVolume,
                unifiedField,
                out float strataTempK,
                out float strataMoisture01,
                out float strataDustBonusMgM3,
                out float strataAffinity,
                out bool isSubmerged,
                out int voxelsSampled);

            totalVoxelsSampled += voxelsSampled;

            // 2. Sample optional AtmosphericWeatherEngine wind, pressure, and relative humidity
            float pressurePa = ComputeAltitudePressurePa(node.Position.Y);
            float envTempK = strataTempK;
            float envMoisture01 = strataMoisture01;
            Vector3 windVelMps = _globalWindVelocityMps + _windGustVelocityMps;

            if (orographicWeather != null)
            {
                SampleWeatherAtPosition(
                    node.Position,
                    orographicWeather,
                    ref pressurePa,
                    ref envTempK,
                    ref envMoisture01,
                    ref windVelMps);
            }

            // 3. Sample CausalFluxBus Thermal (convective updraft & air heating) and HydrologyPressure (grounding mist)
            if (fluxBus != null && fluxBus.ActiveCount > 0)
            {
                float thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                float hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);

                if (float.IsFinite(thermalFlux) && thermalFlux > 0.0f)
                {
                    envTempK = Math.Clamp(envTempK + (thermalFlux * 42.0f), 190.0f, 1200.0f);
                    // Thermal buoyancy drives vertical particulate updraft
                    windVelMps.Y += Math.Clamp(thermalFlux * 1.85f, 0.0f, 12.0f);
                }

                if (float.IsFinite(hydroFlux) && hydroFlux > 0.0f)
                {
                    envMoisture01 = Math.Clamp(envMoisture01 + (hydroFlux * 0.28f), 0.0f, 1.0f);
                }
            }

            node.LocalPressurePa = pressurePa;
            node.AmbientTempK = envTempK;
            node.AmbientMoisture01 = envMoisture01;
            node.LocalWindVelocityMps = windVelMps;

            float windSpeed = windVelMps.Length();
            node.WindSpeedMps = windSpeed;

            // Wet air & ground moisture suppress dry particulate suspension
            float wetnessDustSuppression = 1.0f - (0.82f * Math.Clamp((envMoisture01 - 0.35f) / 0.65f, 0.0f, 1.0f));
            float effectiveDustMgM3 = Math.Clamp(
                (_globalAmbientDustMgM3 + _dustGustBoostMgM3 + strataDustBonusMgM3) * wetnessDustSuppression,
                0.0f,
                600.0f);
            node.AmbientDustMgM3 = effectiveDustMgM3;

            // 4. Particulate impingement rate m_dot_dust (kg/s) and tribo-series charge separation
            float dustDensityKgM3 = effectiveDustMgM3 * 1.0e-6f;
            float mDotDustKgPerSec = dustDensityKgM3 * CollectorVaneAreaM2 * windSpeed;
            node.DustMassFluxKgPerSec = mDotDustKgPerSec;
            node.TriboSeriesAffinity = strataAffinity;

            float dustCapacity = node.DustCakeCapacityKg > 0.01f ? node.DustCakeCapacityKg : DefaultDustCakeCapacityKg;
            node.DustCakeCapacityKg = dustCapacity;

            // Dust cake accumulation from impinging particulate flux
            if (mDotDustKgPerSec > 0.0f && !isSubmerged)
            {
                float adhesion = DustAdhesionYield * (0.65f + (0.75f * envMoisture01));
                node.DustCakeLoadKg = Math.Clamp(
                    node.DustCakeLoadKg + (mDotDustKgPerSec * adhesion * FixedDeltaTime),
                    0.0f,
                    dustCapacity);
            }
            node.DustCake01 = Math.Clamp(node.DustCakeLoadKg / dustCapacity, 0.0f, 1.0f);

            // Auto-shake cleaning when dust cake reaches near-saturation
            if (node.AutoShakeCleanEnabled != 0 && node.DustCake01 >= AutoShakeTrigger01)
            {
                ExecuteShakeClean(ref node, microTickIndex, fluxBus);
            }

            float triboCurrentUa = (isSubmerged || envMoisture01 >= MoistureGroundThreshold01)
                ? 0.0f
                : ComputeTriboelectricCurrentMicroAmps(mDotDustKgPerSec, windSpeed, strataAffinity, node.DustCake01);
            node.TriboCurrentMicroAmps = triboCurrentUa;

            // 5. Paschen breakdown voltage V_b(p * d) and capacitor bank charge/leakage integration
            float vb = ComputePaschenBreakdownVoltage(pressurePa, node.GapDistanceM, envMoisture01);
            node.PaschenBreakdownVoltageV = vb;

            float capFarads = Math.Clamp(node.CapacitanceMicroFarads, MinCapacitanceUf, MaxCapacitanceUf) * 1.0e-6f;
            bool grounded = isSubmerged || envMoisture01 >= MoistureGroundThreshold01;

            if (grounded)
            {
                // Dielectric insulator moisture shunts HV bank safely to ground
                float drainUa = (node.CapacitorBankVoltageV * 2.5e-3f) * 1.0e6f;
                node.LeakageCurrentMicroAmps = drainUa;
                node.CapacitorBankVoltageV *= MathF.Exp(-6.0f * FixedDeltaTime);
                if (node.CapacitorBankVoltageV < 1.0f)
                {
                    node.CapacitorBankVoltageV = 0.0f;
                }
            }
            else
            {
                // Exponential moisture-accelerated surface leakage across ceramic/PTFE insulator skirts
                float resistanceOhms = (DryInsulatorResistanceGOhm * 1.0e9f) * MathF.Exp(-6.2f * envMoisture01);
                float leakageAmps = node.CapacitorBankVoltageV / MathF.Max(1.0e5f, resistanceOhms);
                float leakageUa = leakageAmps * 1.0e6f;
                node.LeakageCurrentMicroAmps = leakageUa;

                float netCurrentAmps = (triboCurrentUa - leakageUa) * 1.0e-6f;
                node.CapacitorBankVoltageV = Math.Clamp(
                    node.CapacitorBankVoltageV + ((netCurrentAmps / capFarads) * FixedDeltaTime),
                    0.0f,
                    vb * 1.05f);
            }

            // 6. Check Paschen breakdown threshold -> autonomous HV arc-pulse discharge
            if (!grounded && node.CapacitorBankVoltageV >= vb)
            {
                ExecuteArcDischarge(ref node, i, microTickIndex, unifiedField, fluxBus);
            }

            node.StoredEnergyJoules = 0.5f * capFarads * node.CapacitorBankVoltageV * node.CapacitorBankVoltageV;

            // 7. Write gentle corona/dust stress coupling into UnifiedPotentialField (zero SetVoxel)
            if (unifiedField != null && node.CapacitorBankVoltageV > 1000.0f)
            {
                WriteCoronaStressToUnifiedField(unifiedField, node.Position, node.CapacitorCharge01);
            }

            // 8. Classify semantic status
            if (grounded)
            {
                node.Status = TriboelectricHarvesterStatus.Grounded;
                groundedCount++;
            }
            else if (node.ArcPulseTicksRemaining > 0)
            {
                node.Status = TriboelectricHarvesterStatus.ArcDischarge;
                arcingCount++;
            }
            else if (node.DustCake01 >= DustClogThreshold01)
            {
                node.Status = TriboelectricHarvesterStatus.DustClogged;
                cloggedCount++;
            }
            else if (triboCurrentUa > 5.0f || node.CapacitorBankVoltageV > 50.0f)
            {
                node.Status = TriboelectricHarvesterStatus.Charging;
                chargingCount++;
            }
            else
            {
                node.Status = TriboelectricHarvesterStatus.Idle;
            }

            sumWindMps += windSpeed;
            sumCurrentUa += triboCurrentUa;
            if (node.CapacitorBankVoltageV > peakVoltageV)
            {
                peakVoltageV = node.CapacitorBankVoltageV;
            }
            sumPaschenV += vb;
            totalStoredJ += node.StoredEnergyJoules;
            sumDustCake01 += node.DustCake01;
        }

        _latestSnapshot = new TriboelectricHarvesterSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            ChargingNodeCount = chargingCount,
            ArcingNodeCount = arcingCount,
            GroundedNodeCount = groundedCount,
            CloggedNodeCount = cloggedCount,
            MeanWindSpeedMps = activeCount > 0 ? sumWindMps / activeCount : 0.0f,
            MeanTriboCurrentMicroAmps = activeCount > 0 ? sumCurrentUa / activeCount : 0.0f,
            PeakCapacitorVoltageV = peakVoltageV,
            MeanPaschenBreakdownV = activeCount > 0 ? sumPaschenV / activeCount : 0.0f,
            TotalStoredEnergyJoules = totalStoredJ,
            TotalDischargedEnergyJoules = ComputeTotalDischargedEnergy(nodes),
            MeanDustCake01 = activeCount > 0 ? sumDustCake01 / activeCount : 0.0f,
            TotalArcDischarges = _totalArcDischarges,
            TotalShakeCleans = _totalShakeCleans,
            CoupledVoxelsSampled = totalVoxelsSampled
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private bool ExecuteArcDischarge(
        ref TriboelectricHarvesterNode node,
        int nodeSlot,
        ulong microTickIndex,
        UnifiedPotentialField? unifiedField,
        CausalFluxBus? fluxBus)
    {
        if (node.CapacitorBankVoltageV < 10.0f)
        {
            return false;
        }

        float capFarads = Math.Clamp(node.CapacitanceMicroFarads, MinCapacitanceUf, MaxCapacitanceUf) * 1.0e-6f;
        float vInitial = node.CapacitorBankVoltageV;
        float vQuench = vInitial * QuenchVoltageFraction;
        float deltaEnergyJ = MathF.Max(0.0f, 0.5f * capFarads * ((vInitial * vInitial) - (vQuench * vQuench)));

        node.CapacitorBankVoltageV = vQuench;
        node.StoredEnergyJoules = 0.5f * capFarads * vQuench * vQuench;
        node.LastArcPulseEnergyJoules = deltaEnergyJ;
        node.TotalDischargedEnergyJoules += deltaEnergyJ;
        node.ArcPulseTicksRemaining = ArcPulseDurationTicks;
        node.ArcDischargeCount++;
        node.Status = TriboelectricHarvesterStatus.ArcDischarge;
        _totalArcDischarges++;

        // Arc shock helps vibrate loose a minor fraction of dry dust cake
        if (node.DustCakeLoadKg > 0.0f)
        {
            node.DustCakeLoadKg = MathF.Max(0.0f, node.DustCakeLoadKg * 0.88f);
            float cap = node.DustCakeCapacityKg > 0.01f ? node.DustCakeCapacityKg : DefaultDustCakeCapacityKg;
            node.DustCake01 = Math.Clamp(node.DustCakeLoadKg / cap, 0.0f, 1.0f);
        }

        if (unifiedField != null && deltaEnergyJ > 0.0f)
        {
            int cx = (int)MathF.Floor(node.Position.X);
            int cy = (int)MathF.Floor(node.Position.Y);
            int cz = (int)MathF.Floor(node.Position.Z);
            unifiedField.AddThermalEnthalpy(cx, cy, cz, deltaEnergyJ);
            unifiedField.AccumulateThermalFlux(cx, cy, cz, deltaEnergyJ);
            unifiedField.AccumulateStressImpulse(cx, cy, cz, Math.Clamp(deltaEnergyJ * 0.25f, 0.1f, 80.0f));
        }

        if (fluxBus != null && microTickIndex >= _nextFluxEmitTick[nodeSlot])
        {
            _nextFluxEmitTick[nodeSlot] = microTickIndex + 4UL;
            float shockMag = Math.Clamp(0.45f + (deltaEnergyJ * 0.04f), 0.45f, 6.0f);
            float bioElectricMag = Math.Clamp(0.65f + (vInitial / 12000.0f), 0.65f, 8.0f);
            float radius = Math.Clamp(8.0f + (deltaEnergyJ * 0.18f), 8.0f, 28.0f);

            fluxBus.Emit(CausalFluxQuantum.Create(
                node.Position,
                shockMag,
                radius,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                sourcePillarId: TriboPillarId));

            fluxBus.Emit(CausalFluxQuantum.Create(
                node.Position,
                bioElectricMag,
                radius * 1.15f,
                microTickIndex,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: TriboPillarId));
        }

        return true;
    }

    private void ExecuteShakeClean(
        ref TriboelectricHarvesterNode node,
        ulong microTickIndex,
        CausalFluxBus? fluxBus)
    {
        float shedKg = node.DustCakeLoadKg;
        node.DustCakeLoadKg = 0.0f;
        node.DustCake01 = 0.0f;
        node.ShakeCleanTicksRemaining = ShakeCleanDurationTicks;
        node.ShakeCleanCount++;
        _totalShakeCleans++;

        if (node.Status == TriboelectricHarvesterStatus.DustClogged)
        {
            node.Status = node.CapacitorBankVoltageV > 50.0f
                ? TriboelectricHarvesterStatus.Charging
                : TriboelectricHarvesterStatus.Idle;
        }

        if (fluxBus != null && shedKg > 0.05f)
        {
            fluxBus.Emit(CausalFluxQuantum.Create(
                node.Position,
                Math.Clamp(0.25f + (shedKg * 2.0f), 0.25f, 2.5f),
                6.0f,
                microTickIndex,
                CausalFluxKind.KineticShockwave,
                sourcePillarId: TriboPillarId));
        }
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        TriboelectricHarvesterSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalWindVelocityMps = _globalWindVelocityMps + _windGustVelocityMps;
        next.GlobalAmbientDustMgM3 = _globalAmbientDustMgM3 + _dustGustBoostMgM3;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeTotalDischargedEnergy(ReadOnlySpan<TriboelectricHarvesterNode> nodes)
    {
        float total = 0.0f;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive != 0)
            {
                total += nodes[i].TotalDischargedEnergyJoules;
            }
        }
        return total;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<TriboelectricHarvesterNode> nodes, uint nodeId)
    {
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                return i;
            }
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeAltitudePressurePa(float worldY)
    {
        float altM = float.IsFinite(worldY) ? Math.Clamp(worldY, -500.0f, 4000.0f) : 0.0f;
        return StandardAtmosphericPressurePa * MathF.Exp(-BarometricScaleDecayPerM * altM);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleWeatherAtPosition(
        Vector3 position,
        AtmosphericWeatherEngine weather,
        ref float pressurePa,
        ref float tempK,
        ref float moisture01,
        ref Vector3 windVelMps)
    {
        if (weather.DimX <= 0 || weather.DimY <= 0 || weather.DimZ <= 0)
        {
            return;
        }

        int wx = Math.Clamp((int)MathF.Floor(position.X / AtmosphericWeatherEngine.CellWidthM) + (weather.DimX / 2), 0, weather.DimX - 1);
        int wy = Math.Clamp((int)MathF.Floor(MathF.Max(0.0f, position.Y) / AtmosphericWeatherEngine.CellHeightM), 0, weather.DimY - 1);
        int wz = Math.Clamp((int)MathF.Floor(position.Z / AtmosphericWeatherEngine.CellWidthM) + (weather.DimZ / 2), 0, weather.DimZ - 1);

        ref readonly AtmosphericCellState cell = ref weather.GetCell(wx, wy, wz);
        if (float.IsFinite(cell.PressureHPa) && cell.PressureHPa > 200.0f)
        {
            pressurePa = cell.PressureHPa * 100.0f;
        }
        if (float.IsFinite(cell.TemperatureKelvin) && cell.TemperatureKelvin > 150.0f)
        {
            tempK = Math.Clamp((tempK * 0.5f) + (cell.TemperatureKelvin * 0.5f), 190.0f, 1200.0f);
        }
        if (float.IsFinite(cell.RelativeHumidity))
        {
            float precipBoost = cell.IsPrecipitating ? Math.Clamp(cell.PrecipitationRateMmHr / 25.0f, 0.0f, 0.45f) : 0.0f;
            moisture01 = Math.Clamp(MathF.Max(moisture01, cell.RelativeHumidity + precipBoost), 0.0f, 1.0f);
        }

        Vector3 weatherWind = SanitizeVector(cell.WindVelocity, Vector3.Zero);
        if (weatherWind.LengthSquared() > 0.001f)
        {
            windVelMps += weatherWind;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleStrataAndDustEnvironment(
        Vector3 position,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envMoisture01,
        out float dustBonusMgM3,
        out float triboAffinity,
        out bool isSubmerged,
        out int voxelsSampled)
    {
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envMoisture01 = 0.25f;
            dustBonusMgM3 = 0.0f;
            triboAffinity = DefaultTriboSeriesAffinity;
            isSubmerged = false;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);

        int count = 0;
        int fluidCount = 0;
        int silicaQuartzCount = 0;
        int sedimentDustCount = 0;
        float tempSumK = 0.0f;
        float moistureSum = 0.0f;
        float siltMassSumKg = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    MaterialId mat = MaterialId.None;
                    float vTempK = AmbientCavernTempK;
                    float vMoist = 0.20f;
                    bool cellFluid = false;

                    if (unifiedField != null && unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState uCell))
                    {
                        count++;
                        vTempK = uCell.TemperatureKelvin > 0.0f ? uCell.TemperatureKelvin : AmbientCavernTempK;
                        vMoist = Math.Clamp(uCell.SubstrateMoisture01, 0.0f, 1.0f);
                        siltMassSumKg += MathF.Max(0.0f, uCell.SiltMassKg);
                        mat = (MaterialId)uCell.MaterialIdRaw;
                        cellFluid = (uCell.Flags & (ushort)UnifiedCellFlags.Fluid) != 0 || uCell.WaterMassKg > 80.0f;
                        if (cellFluid)
                        {
                            vMoist = MathF.Max(vMoist, 0.92f);
                        }
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;
                        vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        vMoist = Math.Clamp(v.Sliders.MoistureSlider, 0.0f, 1.0f);
                        siltMassSumKg += v.CustomData.MudSiltLevel * 8.0f;
                        mat = v.Material;
                        cellFluid = v.IsFluid;
                        if (cellFluid)
                        {
                            vMoist = MathF.Max(vMoist, 0.95f);
                        }
                    }

                    tempSumK += vTempK;
                    moistureSum += vMoist;
                    if (cellFluid)
                    {
                        fluidCount++;
                    }
                    else if (IsHighTriboSilicaMaterial(mat))
                    {
                        silicaQuartzCount++;
                    }
                    else if (IsDustySedimentMaterial(mat))
                    {
                        sedimentDustCount++;
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? Math.Clamp(tempSumK / count, 190.0f, 1200.0f) : AmbientCavernTempK;
        envMoisture01 = count > 0 ? Math.Clamp(moistureSum / count, 0.0f, 1.0f) : 0.25f;
        isSubmerged = fluidCount >= 2;
        if (isSubmerged)
        {
            envMoisture01 = MathF.Max(envMoisture01, 0.96f);
        }

        dustBonusMgM3 = Math.Clamp((sedimentDustCount * 4.5f) + (silicaQuartzCount * 2.5f) + (siltMassSumKg * 0.45f), 0.0f, 160.0f);
        triboAffinity = Math.Clamp(
            DefaultTriboSeriesAffinity + (silicaQuartzCount * 0.06f) + (sedimentDustCount * 0.025f) - (fluidCount * 0.15f),
            0.55f,
            2.10f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteCoronaStressToUnifiedField(
        UnifiedPotentialField unifiedField,
        Vector3 position,
        float charge01)
    {
        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);
        float coronaHeatJ = charge01 * 4.5f * FixedDeltaTime;
        if (coronaHeatJ > 0.0f)
        {
            unifiedField.AccumulateThermalFlux(cx, cy, cz, coronaHeatJ);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsHighTriboSilicaMaterial(MaterialId mat) => mat is
        MaterialId.SoilSand or
        MaterialId.RockSandstone or
        MaterialId.RockQuartzite or
        MaterialId.GemCrystal or
        MaterialId.GemOpal or
        MaterialId.GemAmethyst or
        MaterialId.GemDiamond;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDustySedimentMaterial(MaterialId mat) => mat is
        MaterialId.SoilSilt or
        MaterialId.SoilLoam or
        MaterialId.SoilClay or
        MaterialId.RockLimestone or
        MaterialId.RockChalk or
        MaterialId.RockShale or
        MaterialId.RockMudstone or
        MaterialId.RockBituminousCoal or
        MaterialId.RockLignite or
        MaterialId.MineralSlag;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector(Vector3 v, Vector3 fallback) =>
        (float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)) ? v : fallback;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 ClampVectorLength(Vector3 v, float maxLen)
    {
        float lenSq = v.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq <= maxLen * maxLen)
        {
            return v;
        }
        return (v / MathF.Sqrt(lenSq)) * maxLen;
    }
}
