using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational regime of an <see cref="AetherStormSailNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum AetherStormSailStatus : byte
{
    Dormant = 0,
    AetherPrimed = 1,
    GaleThrusting = 2,
    PurgeDrafting = 3,
    StormfireArcing = 4
}

/// <summary>
/// Structural rigging configuration of an <see cref="AetherStormSailNode"/>.
/// </summary>
public enum AetherStormSailRigMode : byte
{
    GaleEmitterMast = 0,
    AirCurtainBlower = 1
}

/// <summary>
/// Unmanaged aether storm-sail emitter node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="AetherStormSailEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherStormSailNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 ThrustDirection;
    public float TargetRuneCharge;
    public float RuneCharge;
    public float InceptionThreshold;
    public float StormfireArcThreshold;
    public float AetherDriftCurrent;
    public float GaleThrustNewtons;
    public float PurgeDraftFlowM3PerS;
    public float DustPurgedMassKg;
    public float StormfireArcHeatRate;
    public float SailTempK;
    public float AmbientTempK;
    public float SailDeflectionAngleRad;
    public float ArcStressLoad;
    public int CoupledVoxelsSampled;
    public int PurgedVoxelCount;
    public AetherStormSailStatus Status;
    public AetherStormSailRigMode RigMode;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Sail assembly temperature in Celsius.</summary>
    public readonly float SailTempC => SimulationConstants.KelvinToCelsius(SailTempK);

    /// <summary>Normalized rune excitation relative to the stormfire arc threshold.</summary>
    public readonly float NormalizedCharge => StormfireArcThreshold > 1e-4f
        ? Math.Clamp(RuneCharge / StormfireArcThreshold, 0.0f, 1.5f)
        : 0.0f;

    /// <summary>True while generating sustained gale thrust or dust-purge airflow.</summary>
    public readonly bool IsGaleActive =>
        Status == AetherStormSailStatus.GaleThrusting || Status == AetherStormSailStatus.PurgeDrafting;

    /// <summary>True when over-charged rune tension discharges as stormfire arcs.</summary>
    public readonly bool IsStormfireArcing => Status == AetherStormSailStatus.StormfireArcing;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="AetherStormSailEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AetherStormSailSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int PrimedCount;
    public int GaleThrustingCount;
    public int PurgeDraftingCount;
    public int StormfireArcingCount;
    public float TotalGaleThrustNewtons;
    public float TotalPurgeDraftFlowM3PerS;
    public float TotalAetherDriftCurrent;
    public float TotalDustPurgedMassKg;
    public float MeanRuneCharge;
    public float MeanSailTempK;
    public int CoupledVoxelsStepped;
    public int PurgedVoxelsThisTick;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class AetherStormSailSnapshotBuffer
{
    public AetherStormSailSnapshotFrame Frame;
    public readonly AetherStormSailNode[] Nodes =
        new AetherStormSailNode[AetherStormSailEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in AetherStormSailSnapshotFrame frame,
        ReadOnlySpan<AetherStormSailNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation aether storm-sail engine.
/// Models storm-rune inception threshold, aether-drift wind momentum thrust,
/// cavern dust-purge airflow, and stormfire-arc discharge coupled to
/// <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class AetherStormSailEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const byte SourcePillarId = 18;

    public const float AmbientCavernTempK = 288.15f;
    public const float MinTempK = 210.0f;
    public const float MaxTempK = 680.0f;
    public const float BaseInceptionThreshold = 8.0f;
    public const float BaseArcThreshold = 42.0f;
    public const float MaxRuneCharge = 64.0f;
    public const float EffectiveGapMeters = 0.45f;
    public const float AetherDriftMobility = 0.028f;
    public const float SailThermalCapacity = 1_850.0f;
    public const float SailCoolingCoeff = 28.0f;
    public const float PurgeSiltMassPerLevelKg = 3.2f;

    private readonly AetherStormSailNode[] _nodes = new AetherStormSailNode[MaxNodes];
    private readonly float[] _purgeWorkAccum = new float[MaxNodes];
    private readonly float[] _fluxEmitAccum = new float[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalChargeScale = 1.0f;
    private AetherStormSailSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalChargeScale => _globalChargeScale;
    public ref readonly AetherStormSailSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<AetherStormSailNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_purgeWorkAccum, 0, _purgeWorkAccum.Length);
        Array.Clear(_fluxEmitAccum, 0, _fluxEmitAccum.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalChargeScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalChargeScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }
        _globalChargeScale = Math.Clamp(scale, 0.0f, 2.5f);
    }

    public uint RegisterStormSail(
        Vector3 position,
        Vector3 thrustDirection,
        float targetRuneCharge = 22.0f,
        AetherStormSailRigMode rigMode = AetherStormSailRigMode.GaleEmitterMast)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0;
        }

        Vector3 horizontalDir = new Vector3(thrustDirection.X, 0.0f, thrustDirection.Z);
        Vector3 dir = horizontalDir.LengthSquared() > 1e-6f
            ? Vector3.Normalize(horizontalDir)
            : (thrustDirection.LengthSquared() > 1e-6f ? Vector3.Normalize(thrustDirection) : Vector3.UnitX);

        uint id = _nextNodeId++;
        ref AetherStormSailNode node = ref _nodes[_nodeCount];
        node = new AetherStormSailNode
        {
            NodeId = id,
            Position = position,
            ThrustDirection = dir,
            TargetRuneCharge = Math.Clamp(
                float.IsFinite(targetRuneCharge) ? targetRuneCharge : 22.0f,
                0.0f,
                MaxRuneCharge),
            RuneCharge = 0.0f,
            InceptionThreshold = BaseInceptionThreshold,
            StormfireArcThreshold = BaseArcThreshold,
            SailTempK = AmbientCavernTempK,
            AmbientTempK = AmbientCavernTempK,
            RigMode = rigMode,
            Status = AetherStormSailStatus.Dormant,
            IsActive = 1
        };

        _purgeWorkAccum[_nodeCount] = 0.0f;
        _fluxEmitAccum[_nodeCount] = 0.0f;
        _nodeCount++;
        return id;
    }

    public bool TrySetRuneCharge(uint nodeId, float runeCharge)
    {
        if (!float.IsFinite(runeCharge))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].TargetRuneCharge = Math.Clamp(runeCharge, 0.0f, MaxRuneCharge);
        return true;
    }

    public bool TrySetRigMode(uint nodeId, AetherStormSailRigMode rigMode)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].RigMode = rigMode;
        return true;
    }

    public bool TrySetThrustDirection(uint nodeId, Vector3 thrustDirection)
    {
        if (!float.IsFinite(thrustDirection.X) ||
            !float.IsFinite(thrustDirection.Y) ||
            !float.IsFinite(thrustDirection.Z) ||
            thrustDirection.LengthSquared() <= 1e-6f)
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].ThrustDirection = Vector3.Normalize(thrustDirection);
        return true;
    }

    public bool TryGetNode(uint nodeId, out AetherStormSailNode node)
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
    // Analytical Aether-Drift & Gale Momentum Physics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeInceptionThreshold(
        float ambientTempK,
        float moisture01,
        float dustLoad01,
        AetherStormSailRigMode rigMode)
    {
        float safeT = float.IsFinite(ambientTempK) ? Math.Clamp(ambientTempK, MinTempK, MaxTempK) : AmbientCavernTempK;
        float safeMoist = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.0f;
        float safeDust = float.IsFinite(dustLoad01) ? Math.Clamp(dustLoad01, 0.0f, 1.0f) : 0.0f;

        // Warmer cavern air lowers relative air density and inception barrier; dense mist raises it slightly
        float densityFactor = AmbientCavernTempK / safeT;
        float modeScale = rigMode == AetherStormSailRigMode.AirCurtainBlower ? 0.90f : 1.0f;
        float threshold = BaseInceptionThreshold * modeScale *
                          Math.Clamp((0.88f * densityFactor) + (0.18f * safeMoist) - (0.14f * safeDust), 0.45f, 1.65f);
        return Math.Clamp(threshold, 3.5f, 20.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeStormfireArcThreshold(
        float ambientTempK,
        float moisture01,
        float dustLoad01,
        float inceptionThreshold,
        AetherStormSailRigMode rigMode)
    {
        float safeT = float.IsFinite(ambientTempK) ? Math.Clamp(ambientTempK, MinTempK, MaxTempK) : AmbientCavernTempK;
        float safeMoist = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.0f;
        float safeDust = float.IsFinite(dustLoad01) ? Math.Clamp(dustLoad01, 0.0f, 1.0f) : 0.0f;

        float densityFactor = AmbientCavernTempK / safeT;
        float modeScale = rigMode == AetherStormSailRigMode.AirCurtainBlower ? 0.92f : 1.05f;
        float rawArc = BaseArcThreshold * modeScale *
                       Math.Clamp(densityFactor - (0.28f * safeDust) - (0.18f * safeMoist), 0.38f, 1.35f);
        return MathF.Max(inceptionThreshold + 8.0f, rawArc);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAetherDriftCurrent(
        float runeCharge,
        float inceptionThreshold,
        float arcThreshold,
        float arcStressLoad,
        AetherStormSailRigMode rigMode)
    {
        if (!float.IsFinite(runeCharge) || runeCharge <= inceptionThreshold)
        {
            return 0.0f;
        }

        float overCharge = runeCharge - inceptionThreshold;
        float modeGain = rigMode == AetherStormSailRigMode.AirCurtainBlower ? 1.18f : 1.0f;
        // Space-charge drift scales quadratically above inception, damped during arc short-circuiting
        float rawCurrent = AetherDriftMobility * modeGain * overCharge * (overCharge + 2.5f);
        float arcCollapse = runeCharge >= arcThreshold
            ? 0.42f
            : Math.Clamp(1.0f - (0.45f * Math.Clamp(arcStressLoad, 0.0f, 1.0f)), 0.35f, 1.0f);
        return Math.Clamp(rawCurrent * arcCollapse, 0.0f, 180.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeGaleThrustAndPurge(
        float aetherDriftCurrent,
        float runeCharge,
        bool isArcing,
        AetherStormSailRigMode rigMode,
        out float galeThrustNewtons,
        out float purgeDraftFlowM3PerS)
    {
        float safeDrift = float.IsFinite(aetherDriftCurrent) ? MathF.Max(0.0f, aetherDriftCurrent) : 0.0f;
        float safeCharge = float.IsFinite(runeCharge) ? MathF.Max(0.0f, runeCharge) : 0.0f;

        if (safeDrift <= 1e-5f)
        {
            galeThrustNewtons = 0.0f;
            purgeDraftFlowM3PerS = 0.0f;
            return;
        }

        // Momentum thrust F = (I_drift * d_gap) / mu_eff, scaled by rig aerodynamics
        float thrustFactor = rigMode == AetherStormSailRigMode.GaleEmitterMast ? 14.5f : 11.2f;
        float purgeFactor = rigMode == AetherStormSailRigMode.AirCurtainBlower ? 0.56f : 0.34f;
        float arcPenalty = isArcing ? 0.38f : 1.0f;

        float rawThrust = (safeDrift * EffectiveGapMeters * thrustFactor) + (0.35f * safeCharge);
        galeThrustNewtons = Math.Clamp(rawThrust * arcPenalty, 0.0f, 2_400.0f);
        purgeDraftFlowM3PerS = Math.Clamp(
            MathF.Sqrt(galeThrustNewtons) * purgeFactor * (isArcing ? 0.5f : 1.0f),
            0.0f,
            32.0f);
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
        int primedCount = 0;
        int galeCount = 0;
        int purgeCount = 0;
        int arcCount = 0;
        float totalThrustN = 0.0f;
        float totalPurgeM3S = 0.0f;
        float totalDrift = 0.0f;
        float totalPurgedKg = 0.0f;
        float sumCharge = 0.0f;
        float sumTempK = 0.0f;
        int coupledVoxels = 0;
        int purgedThisTick = 0;

        Span<AetherStormSailNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref AetherStormSailNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            // 1. Sample VoxelWorld neighborhood & dust/silt burden
            SampleEnvironment(
                in node,
                voxelWorld,
                unifiedField,
                out float envTempK,
                out float dustLoad01,
                out float moisture01,
                out int sampledCount);
            node.AmbientTempK = envTempK;
            node.CoupledVoxelsSampled = sampledCount;
            coupledVoxels += sampledCount;

            // 2. Sample CausalFluxBus (Thermal & HydrologyPressure / SeismicStrain)
            float thermalFlux = 0.0f;
            float hydroFlux = 0.0f;
            if (fluxBus != null)
            {
                thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                hydroFlux = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
            }

            float safeThermalFlux = float.IsFinite(thermalFlux) && thermalFlux > 0.0f
                ? Math.Clamp(thermalFlux, 0.0f, 50.0f)
                : 0.0f;
            float safeHydroFlux = float.IsFinite(hydroFlux) && hydroFlux > 0.0f
                ? Math.Clamp(hydroFlux, 0.0f, 1.0f)
                : 0.0f;
            float combinedMoisture01 = Math.Clamp(moisture01 + (0.35f * safeHydroFlux), 0.0f, 1.0f);

            // 3. Smooth rune charge and evaluate thresholds
            float targetCharge = Math.Clamp(node.TargetRuneCharge * _globalChargeScale, 0.0f, MaxRuneCharge);
            node.RuneCharge += (targetCharge - node.RuneCharge) * Math.Clamp(10.0f * FixedDeltaTime, 0.0f, 1.0f);

            float effectiveAmbientK = Math.Clamp(envTempK + (safeThermalFlux * 1.4f), MinTempK, MaxTempK);
            node.InceptionThreshold = ComputeInceptionThreshold(
                effectiveAmbientK,
                combinedMoisture01,
                dustLoad01,
                node.RigMode);
            node.StormfireArcThreshold = ComputeStormfireArcThreshold(
                effectiveAmbientK,
                combinedMoisture01,
                dustLoad01,
                node.InceptionThreshold,
                node.RigMode);

            // 4. Continuous stormfire arc stress load (hysteresis without rigid integer cooldowns)
            bool overArc = node.RuneCharge >= node.StormfireArcThreshold;
            if (overArc)
            {
                float excessRatio = (node.RuneCharge - node.StormfireArcThreshold) /
                                    MathF.Max(4.0f, node.StormfireArcThreshold);
                node.ArcStressLoad = Math.Clamp(
                    node.ArcStressLoad + ((0.85f + (2.5f * excessRatio)) * FixedDeltaTime),
                    0.0f,
                    1.0f);
            }
            else
            {
                node.ArcStressLoad = Math.Clamp(node.ArcStressLoad - (0.55f * FixedDeltaTime), 0.0f, 1.0f);
            }

            bool isArcing = overArc || node.ArcStressLoad >= 0.72f;

            // 5. Aether-drift current, gale momentum thrust & dust-purge airflow
            node.AetherDriftCurrent = ComputeAetherDriftCurrent(
                node.RuneCharge,
                node.InceptionThreshold,
                node.StormfireArcThreshold,
                node.ArcStressLoad,
                node.RigMode);

            ComputeGaleThrustAndPurge(
                node.AetherDriftCurrent,
                node.RuneCharge,
                isArcing,
                node.RigMode,
                out float thrustN,
                out float purgeM3S);

            node.GaleThrustNewtons = thrustN;
            node.PurgeDraftFlowM3PerS = purgeM3S;

            // Smooth billowing deflection angle for sail presentation
            float thrustRatio01 = Math.Clamp(thrustN / 600.0f, 0.0f, 1.0f);
            float flutter = 0.06f * thrustRatio01 * MathF.Sin((microTickIndex * 0.22f) + (node.NodeId * 1.3f));
            float targetDeflection = (0.48f * thrustRatio01) + flutter;
            node.SailDeflectionAngleRad += (targetDeflection - node.SailDeflectionAngleRad) *
                                           Math.Clamp(8.0f * FixedDeltaTime, 0.0f, 1.0f);

            // 6. Couple purge airflow to VoxelWorld silt clearing & UnifiedPotentialField mixing
            int purgedNow = 0;
            if (voxelWorld != null && purgeM3S > 0.35f && !isArcing)
            {
                _purgeWorkAccum[i] += purgeM3S * FixedDeltaTime * 0.45f;
                if (_purgeWorkAccum[i] >= 1.0f)
                {
                    int clearBudget = Math.Min(3, (int)MathF.Floor(_purgeWorkAccum[i]));
                    _purgeWorkAccum[i] -= clearBudget;
                    purgedNow = PurgeDownstreamSilt(ref node, voxelWorld, clearBudget);
                    node.PurgedVoxelCount += purgedNow;
                    node.DustPurgedMassKg += purgedNow * PurgeSiltMassPerLevelKg;
                    purgedThisTick += purgedNow;
                }
            }

            // 7. Thermal dissipation & stormfire-arc discharge into UnifiedPotentialField / CausalFluxBus
            float driftHeat = 0.42f * node.AetherDriftCurrent * node.RuneCharge;
            float arcHeat = isArcing
                ? 220.0f + (18.0f * MathF.Max(0.0f, node.RuneCharge - node.InceptionThreshold))
                : 0.0f;
            node.StormfireArcHeatRate = arcHeat;

            float totalHeat = driftHeat + arcHeat;
            float cooling = (SailCoolingCoeff + (4.5f * purgeM3S)) * (node.SailTempK - effectiveAmbientK);
            float dTempK = ((totalHeat - cooling) / SailThermalCapacity) * FixedDeltaTime;
            node.SailTempK = Math.Clamp(node.SailTempK + dTempK, MinTempK, MaxTempK);

            if (unifiedField != null)
            {
                int vx = (int)MathF.Floor(node.Position.X);
                int vy = (int)MathF.Floor(node.Position.Y);
                int vz = (int)MathF.Floor(node.Position.Z);

                if (totalHeat > 1.0f)
                {
                    unifiedField.AddThermalEnthalpy(vx, vy, vz, totalHeat * FixedDeltaTime);
                }

                // Downstream air-curtain momentum stirs mild stress/moisture dispersion
                if (purgeM3S > 1.0f)
                {
                    int dx = (int)MathF.Round(node.Position.X + (node.ThrustDirection.X * 2.0f));
                    int dy = (int)MathF.Round(node.Position.Y + (node.ThrustDirection.Y * 2.0f));
                    int dz = (int)MathF.Round(node.Position.Z + (node.ThrustDirection.Z * 2.0f));
                    unifiedField.AddElasticStress(dx, dy, dz, purgeM3S * 2.5f * FixedDeltaTime);
                }
            }

            if (fluxBus != null)
            {
                if (isArcing)
                {
                    _fluxEmitAccum[i] += (1.2f + (2.0f * node.ArcStressLoad)) * FixedDeltaTime;
                    if (_fluxEmitAccum[i] >= 0.45f)
                    {
                        _fluxEmitAccum[i] -= 0.45f;
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            Math.Clamp(arcHeat * 0.015f, 1.5f, 14.0f),
                            7.5f,
                            microTickIndex,
                            CausalFluxKind.Thermal,
                            SourcePillarId));
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            Math.Clamp(1.2f + (node.RuneCharge * 0.06f), 1.2f, 8.5f),
                            6.0f,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            SourcePillarId));
                    }
                }
                else if (thrustN > 80.0f)
                {
                    _fluxEmitAccum[i] += (thrustN * 0.0025f) * FixedDeltaTime;
                    if (_fluxEmitAccum[i] >= 1.0f)
                    {
                        _fluxEmitAccum[i] -= 1.0f;
                        Vector3 plumePos = node.Position + (node.ThrustDirection * 2.5f);
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            plumePos,
                            Math.Clamp(thrustN * 0.006f, 0.4f, 5.0f),
                            5.5f,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            SourcePillarId));
                    }
                }
            }

            // 8. Status classification
            if (isArcing)
            {
                node.Status = AetherStormSailStatus.StormfireArcing;
                arcCount++;
            }
            else if (purgedNow > 0 || (purgeM3S > 1.8f && dustLoad01 > 0.05f))
            {
                node.Status = AetherStormSailStatus.PurgeDrafting;
                purgeCount++;
            }
            else if (thrustN > 1.0f)
            {
                node.Status = AetherStormSailStatus.GaleThrusting;
                galeCount++;
            }
            else if (node.RuneCharge > 0.5f)
            {
                node.Status = AetherStormSailStatus.AetherPrimed;
                primedCount++;
            }
            else
            {
                node.Status = AetherStormSailStatus.Dormant;
            }

            totalThrustN += node.GaleThrustNewtons;
            totalPurgeM3S += node.PurgeDraftFlowM3PerS;
            totalDrift += node.AetherDriftCurrent;
            totalPurgedKg += node.DustPurgedMassKg;
            sumCharge += node.RuneCharge;
            sumTempK += node.SailTempK;
        }

        _latestFrame = new AetherStormSailSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            PrimedCount = primedCount,
            GaleThrustingCount = galeCount,
            PurgeDraftingCount = purgeCount,
            StormfireArcingCount = arcCount,
            TotalGaleThrustNewtons = totalThrustN,
            TotalPurgeDraftFlowM3PerS = totalPurgeM3S,
            TotalAetherDriftCurrent = totalDrift,
            TotalDustPurgedMassKg = totalPurgedKg,
            MeanRuneCharge = activeCount > 0 ? sumCharge / activeCount : 0.0f,
            MeanSailTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            CoupledVoxelsStepped = coupledVoxels,
            PurgedVoxelsThisTick = purgedThisTick
        };
    }

    public void CaptureSnapshot(AetherStormSailSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SampleEnvironment(
        in AetherStormSailNode node,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float dustLoad01,
        out float moisture01,
        out int sampledCount)
    {
        envTempK = AmbientCavernTempK;
        dustLoad01 = 0.0f;
        moisture01 = 0.0f;
        sampledCount = 0;

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        if (unifiedField != null && unifiedField.TryGetCell(cx, cy, cz, out UnifiedCellState cell))
        {
            if (float.IsFinite(cell.TemperatureKelvin) && cell.TemperatureKelvin > 1.0f)
            {
                envTempK = Math.Clamp(cell.TemperatureKelvin, MinTempK, MaxTempK);
            }
            if (float.IsFinite(cell.WaterMassKg))
            {
                moisture01 = Math.Clamp(cell.WaterMassKg * 0.005f, 0.0f, 1.0f);
            }
        }

        if (voxelWorld == null)
        {
            return;
        }

        float tempSum = 0.0f;
        float siltSum = 0.0f;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (!v.IsAir)
                    {
                        float tK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSum += tK;
                        siltSum += v.CustomData.MudSiltLevel / 3.0f;
                        sampledCount++;
                    }
                }
            }
        }

        if (sampledCount > 0)
        {
            float voxelTempK = Math.Clamp(tempSum / sampledCount, MinTempK, MaxTempK);
            envTempK = unifiedField != null ? 0.5f * (envTempK + voxelTempK) : voxelTempK;
            dustLoad01 = Math.Clamp(siltSum / sampledCount, 0.0f, 1.0f);
        }
    }

    private static int PurgeDownstreamSilt(
        ref AetherStormSailNode node,
        VoxelWorld voxelWorld,
        int maxClearBudget)
    {
        int cleared = 0;
        for (int step = 1; step <= 4 && cleared < maxClearBudget; step++)
        {
            Vector3 probe = node.Position + (node.ThrustDirection * step);
            int px = (int)MathF.Floor(probe.X);
            int py = (int)MathF.Floor(probe.Y);
            int pz = (int)MathF.Floor(probe.Z);

            for (int dy = -1; dy <= 0 && cleared < maxClearBudget; dy++)
            {
                Voxel v = voxelWorld.GetVoxel(px, py + dy, pz);
                byte siltLevel = v.CustomData.MudSiltLevel;
                if (!v.IsAir && siltLevel > 0)
                {
                    if (voxelWorld.SetVoxelMudSilt(px, py + dy, pz, (byte)(siltLevel - 1)))
                    {
                        cleared++;
                    }
                }
            }
        }
        return cleared;
    }
}
