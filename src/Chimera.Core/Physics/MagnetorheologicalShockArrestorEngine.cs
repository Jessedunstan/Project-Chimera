using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fault state of a <see cref="MagnetorheologicalArrestorNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MagnetorheologicalArrestorStatus : byte
{
    Standby = 0,
    Damping = 1,
    YieldLocked = 2,
    Cavitation = 3,
    ThermalDerated = 4
}

/// <summary>
/// Carrier suspension formulation inside the magnetorheological shock arrestor cylinder.
/// </summary>
public enum MagnetorheologicalFluidMode : byte
{
    CarbonylIronSilicone = 0,
    CobaltFerriteSynthetic = 1
}

/// <summary>
/// Unmanaged Bingham-plastic magnetorheological shock arrestor node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MagnetorheologicalShockArrestorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetorheologicalArrestorNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 AxisDirection;
    public float TargetCoilCurrentAmps;
    public float CoilCurrentAmps;
    public float MagneticFluxDensityTesla;
    public float DynamicYieldStressPa;
    public float BaseViscosityPaS;
    public float ApparentViscosityPaS;
    public float OrificePressureDropPa;
    public float ViscousForceN;
    public float BinghamYieldForceN;
    public float TotalArrestForceN;
    public float PistonStrokeM;
    public float PistonVelocityMps;
    public float MaxStrokeM;
    public float PistonAreaM2;
    public float OrificeGapM;
    public float OrificeLengthM;
    public float ShearHeatWatts;
    public float FluidTempK;
    public float AmbientTempK;
    public float EnergyDissipatedJ;
    public float ExternalImpactImpulseNs;
    public int CoupledVoxelsSampled;
    public MagnetorheologicalArrestorStatus Status;
    public MagnetorheologicalFluidMode FluidMode;
    public byte IsActive;
    private byte _reserved;

    /// <summary>MR carrier fluid temperature in Celsius.</summary>
    public readonly float FluidTempC => SimulationConstants.KelvinToCelsius(FluidTempK);

    /// <summary>Total arrest force in kilonewtons.</summary>
    public readonly float TotalArrestForceKn => TotalArrestForceN * 0.001f;

    /// <summary>Orifice pressure drop in megapascals.</summary>
    public readonly float OrificePressureDropMpa => OrificePressureDropPa * 1e-6f;

    /// <summary>Normalized stroke position in [-1, 1].</summary>
    public readonly float NormalizedStroke => MaxStrokeM > 1e-5f
        ? Math.Clamp(PistonStrokeM / MaxStrokeM, -1.0f, 1.0f)
        : 0.0f;

    /// <summary>True when Bingham yield stress holds the piston near zero velocity under load.</summary>
    public readonly bool IsYieldLocked => Status == MagnetorheologicalArrestorStatus.YieldLocked;

    /// <summary>True when carrier fluid viscosity/yield has thermally derated above safe limits.</summary>
    public readonly bool IsThermalDerated => Status == MagnetorheologicalArrestorStatus.ThermalDerated;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MagnetorheologicalShockArrestorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetorheologicalArrestorSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int DampingCount;
    public int YieldLockedCount;
    public int CavitationCount;
    public int ThermalDeratedCount;
    public float TotalArrestForceKn;
    public float TotalShearHeatKw;
    public float MeanFluidTempK;
    public float MaxFluidTempK;
    public float MeanYieldStressKpa;
    public float MeanOrificeDropMpa;
    public float TotalEnergyDissipatedKj;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class MagnetorheologicalArrestorSnapshotBuffer
{
    public MagnetorheologicalArrestorSnapshotFrame Frame;
    public readonly MagnetorheologicalArrestorNode[] Nodes =
        new MagnetorheologicalArrestorNode[MagnetorheologicalShockArrestorEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in MagnetorheologicalArrestorSnapshotFrame frame,
        ReadOnlySpan<MagnetorheologicalArrestorNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Bingham-plastic magnetorheological shock arrestor engine.
/// Models field-dependent carbonyl-iron / cobalt-ferrite yield stress, Arrhenius carrier viscosity,
/// annular orifice pressure drop, drawbridge/elevator impact arrest, cavitation limits, and
/// voxel/thermal/seismic coupling via <see cref="VoxelWorld"/>, <see cref="UnifiedPotentialField"/>,
/// and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class MagnetorheologicalShockArrestorEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    // Physical constants
    public const float AmbientCavernTempK = 288.15f;
    public const float MinFluidTempK = 220.0f;
    public const float MaxFluidTempK = 520.0f;
    public const float ThermalDerateTempK = 415.0f;
    public const float SaturationFluxTesla = 0.85f;
    public const float CoilSaturationCurrentAmps = 2.4f;
    public const float CoilResistanceOhms = 1.8f;
    public const float MaxCoilCurrentAmps = 6.0f;
    public const float CavitationPressurePa = 18_500_000.0f;
    public const float EffectivePistonMassKg = 420.0f;
    public const float SpringReturnStiffnessNPerM = 6_400.0f;
    public const float FluidThermalCapacityJPerK = 2_800.0f;
    public const float FluidCoolingCoeffWPerK = 22.0f;

    private readonly MagnetorheologicalArrestorNode[] _nodes = new MagnetorheologicalArrestorNode[MaxNodes];
    private readonly float[] _thermalAccumKj = new float[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalCurrentScale = 1.0f;
    private MagnetorheologicalArrestorSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalCurrentScale => _globalCurrentScale;
    public ref readonly MagnetorheologicalArrestorSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<MagnetorheologicalArrestorNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        Array.Clear(_thermalAccumKj, 0, _thermalAccumKj.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalCurrentScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalCurrentScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }
        _globalCurrentScale = Math.Clamp(scale, 0.0f, 2.5f);
    }

    public uint RegisterArrestor(
        Vector3 position,
        Vector3 axisDirection,
        float targetCoilCurrentAmps = 2.2f,
        MagnetorheologicalFluidMode fluidMode = MagnetorheologicalFluidMode.CarbonylIronSilicone,
        float maxStrokeM = 0.65f,
        float pistonAreaM2 = 0.014f,
        float orificeGapM = 0.0022f,
        float orificeLengthM = 0.045f)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0;
        }

        Vector3 dir = axisDirection.LengthSquared() > 1e-6f
            ? Vector3.Normalize(axisDirection)
            : Vector3.UnitY;

        uint id = _nextNodeId++;
        ref MagnetorheologicalArrestorNode node = ref _nodes[_nodeCount];
        node = new MagnetorheologicalArrestorNode
        {
            NodeId = id,
            Position = position,
            AxisDirection = dir,
            TargetCoilCurrentAmps = Math.Clamp(
                float.IsFinite(targetCoilCurrentAmps) ? targetCoilCurrentAmps : 2.0f,
                0.0f,
                MaxCoilCurrentAmps),
            CoilCurrentAmps = 0.0f,
            MaxStrokeM = Math.Clamp(float.IsFinite(maxStrokeM) ? maxStrokeM : 0.65f, 0.15f, 2.5f),
            PistonAreaM2 = Math.Clamp(float.IsFinite(pistonAreaM2) ? pistonAreaM2 : 0.014f, 0.002f, 0.12f),
            OrificeGapM = Math.Clamp(float.IsFinite(orificeGapM) ? orificeGapM : 0.0022f, 0.0006f, 0.012f),
            OrificeLengthM = Math.Clamp(float.IsFinite(orificeLengthM) ? orificeLengthM : 0.045f, 0.01f, 0.25f),
            FluidTempK = AmbientCavernTempK,
            AmbientTempK = AmbientCavernTempK,
            FluidMode = fluidMode,
            Status = MagnetorheologicalArrestorStatus.Standby,
            IsActive = 1
        };

        _thermalAccumKj[_nodeCount] = 0.0f;
        _nodeCount++;
        return id;
    }

    public bool TrySetCoilCurrent(uint nodeId, float currentAmps)
    {
        if (!float.IsFinite(currentAmps))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].TargetCoilCurrentAmps = Math.Clamp(currentAmps, 0.0f, MaxCoilCurrentAmps);
        return true;
    }

    public bool TryInjectImpactImpulse(uint nodeId, float impulseNs)
    {
        if (!float.IsFinite(impulseNs))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].ExternalImpactImpulseNs = Math.Clamp(
            _nodes[idx].ExternalImpactImpulseNs + impulseNs,
            -250_000.0f,
            250_000.0f);
        return true;
    }

    public bool TrySetFluidMode(uint nodeId, MagnetorheologicalFluidMode mode)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].FluidMode = mode;
        return true;
    }

    public bool TryGetNode(uint nodeId, out MagnetorheologicalArrestorNode node)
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
    // Analytical Bingham-Plastic Magnetorheological Physics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMagneticFluxDensityTesla(float coilCurrentAmps, MagnetorheologicalFluidMode mode)
    {
        float safeI = float.IsFinite(coilCurrentAmps) ? Math.Clamp(coilCurrentAmps, 0.0f, MaxCoilCurrentAmps) : 0.0f;
        float bSat = mode == MagnetorheologicalFluidMode.CobaltFerriteSynthetic ? 1.02f : SaturationFluxTesla;
        float iSat = mode == MagnetorheologicalFluidMode.CobaltFerriteSynthetic ? 2.1f : CoilSaturationCurrentAmps;
        return bSat * MathF.Tanh(safeI / iSat);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBinghamYieldStressPa(
        float fluxDensityTesla,
        float fluidTempK,
        MagnetorheologicalFluidMode mode)
    {
        float safeB = float.IsFinite(fluxDensityTesla) ? MathF.Max(0.0f, fluxDensityTesla) : 0.0f;
        float bSat = mode == MagnetorheologicalFluidMode.CobaltFerriteSynthetic ? 1.02f : SaturationFluxTesla;
        float maxTau = mode == MagnetorheologicalFluidMode.CobaltFerriteSynthetic ? 78_000.0f : 58_000.0f;
        float normB = Math.Clamp(safeB / bSat, 0.0f, 1.0f);

        float safeT = float.IsFinite(fluidTempK) ? Math.Clamp(fluidTempK, MinFluidTempK, MaxFluidTempK) : AmbientCavernTempK;
        float thermalDerate = safeT > ThermalDerateTempK
            ? Math.Clamp(1.0f - ((safeT - ThermalDerateTempK) / 140.0f), 0.25f, 1.0f)
            : 1.0f;

        return maxTau * MathF.Pow(normB, 1.5f) * thermalDerate;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBaseViscosityPaS(float fluidTempK, MagnetorheologicalFluidMode mode)
    {
        float safeT = float.IsFinite(fluidTempK) ? Math.Clamp(fluidTempK, MinFluidTempK, MaxFluidTempK) : AmbientCavernTempK;
        float muRef = mode == MagnetorheologicalFluidMode.CobaltFerriteSynthetic ? 0.16f : 0.11f;
        const float activationK = 1450.0f;
        float exponent = Math.Clamp(activationK * ((1.0f / safeT) - (1.0f / AmbientCavernTempK)), -2.5f, 3.5f);
        return Math.Clamp(muRef * MathF.Exp(exponent), 0.015f, 4.5f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeOrificeDropAndForces(
        float baseViscosityPaS,
        float yieldStressPa,
        float pistonVelocityMps,
        float pistonAreaM2,
        float orificeGapM,
        float orificeLengthM,
        out float orificeDropPa,
        out float viscousForceN,
        out float binghamForceN,
        out float apparentViscosityPaS)
    {
        float absV = float.IsFinite(pistonVelocityMps) ? MathF.Abs(pistonVelocityMps) : 0.0f;
        float safeArea = MathF.Max(1e-4f, pistonAreaM2);
        float safeGap = MathF.Max(5e-4f, orificeGapM);
        float safeLen = MathF.Max(0.005f, orificeLengthM);

        // Annular channel width approximated from piston circumference
        float pistonRadius = MathF.Sqrt(safeArea / MathF.PI);
        float channelWidth = MathF.Max(0.02f, 2.0f * MathF.PI * pistonRadius);
        float flowRateQ = safeArea * absV;

        float viscousDrop = (12.0f * baseViscosityPaS * safeLen * flowRateQ) /
                            (channelWidth * safeGap * safeGap * safeGap);

        // Bingham plasticity factor c in [2.0, 3.0] smoothly approaches 3 at low velocity
        float shearRate = MathF.Max(1e-3f, absV / safeGap);
        float binghamNumber = yieldStressPa / MathF.Max(1e-2f, baseViscosityPaS * shearRate);
        float cFactor = 2.0f + (1.0f / (1.0f + (0.25f * binghamNumber)));
        float binghamDrop = absV > 1e-4f
            ? (cFactor * safeLen * yieldStressPa) / safeGap
            : 0.0f;

        viscousForceN = viscousDrop * safeArea;
        binghamForceN = binghamDrop * safeArea;
        orificeDropPa = viscousDrop + binghamDrop;
        apparentViscosityPaS = baseViscosityPaS + (yieldStressPa / MathF.Max(1.0f, shearRate));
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
        int dampingCount = 0;
        int yieldLockedCount = 0;
        int cavitationCount = 0;
        int thermalDeratedCount = 0;
        float totalForceKn = 0.0f;
        float totalHeatKw = 0.0f;
        float sumTempK = 0.0f;
        float maxTempK = 0.0f;
        float sumYieldKpa = 0.0f;
        float sumDropMpa = 0.0f;
        float totalEnergyKj = 0.0f;
        int coupledVoxels = 0;

        Span<MagnetorheologicalArrestorNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref MagnetorheologicalArrestorNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            // 1. Sample voxel neighborhood & UnifiedPotentialField temperature
            SampleVoxelNeighborhood(
                ref node,
                voxelWorld,
                unifiedField,
                out float envTempK,
                out int sampled);
            node.AmbientTempK = envTempK;
            node.CoupledVoxelsSampled = sampled;
            coupledVoxels += sampled;

            // 2. Sample CausalFluxBus (SeismicStrain impact excitation + Thermal ambient load)
            float seismicFlux = 0.0f;
            float thermalFlux = 0.0f;
            if (fluxBus != null)
            {
                seismicFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
                thermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
            }

            float safeSeismic = float.IsFinite(seismicFlux) && seismicFlux > 0.0f
                ? Math.Clamp(seismicFlux, 0.0f, 80.0f)
                : 0.0f;
            float safeThermal = float.IsFinite(thermalFlux) && thermalFlux > 0.0f
                ? Math.Clamp(thermalFlux, 0.0f, 50.0f)
                : 0.0f;

            // 3. Coil current & magnetic flux density
            float targetI = Math.Clamp(node.TargetCoilCurrentAmps * _globalCurrentScale, 0.0f, MaxCoilCurrentAmps);
            node.CoilCurrentAmps += (targetI - node.CoilCurrentAmps) * Math.Clamp(14.0f * FixedDeltaTime, 0.0f, 1.0f);
            node.MagneticFluxDensityTesla = ComputeMagneticFluxDensityTesla(node.CoilCurrentAmps, node.FluidMode);

            // 4. Bingham yield stress & Arrhenius carrier viscosity
            node.DynamicYieldStressPa = ComputeBinghamYieldStressPa(
                node.MagneticFluxDensityTesla,
                node.FluidTempK,
                node.FluidMode);
            node.BaseViscosityPaS = ComputeBaseViscosityPaS(node.FluidTempK, node.FluidMode);

            // 5. External impact impulse & seismic excitation -> piston kinematics
            float seismicForceN = safeSeismic * 1_650.0f;
            if (MathF.Abs(node.ExternalImpactImpulseNs) > 1e-3f)
            {
                node.PistonVelocityMps += node.ExternalImpactImpulseNs / EffectivePistonMassKg;
                node.ExternalImpactImpulseNs = 0.0f;
            }

            float springForceN = -SpringReturnStiffnessNPerM * node.PistonStrokeM;
            float drivingForceN = seismicForceN + springForceN;

            ComputeOrificeDropAndForces(
                node.BaseViscosityPaS,
                node.DynamicYieldStressPa,
                node.PistonVelocityMps,
                node.PistonAreaM2,
                node.OrificeGapM,
                node.OrificeLengthM,
                out float orificeDropPa,
                out float viscousForceN,
                out float binghamForceN,
                out float apparentViscosityPaS);

            float maxStaticHoldN = 3.0f * node.OrificeLengthM * node.DynamicYieldStressPa *
                                   node.PistonAreaM2 / MathF.Max(5e-4f, node.OrificeGapM);

            bool yieldLocked = MathF.Abs(node.PistonVelocityMps) < 0.015f &&
                               MathF.Abs(drivingForceN) <= maxStaticHoldN &&
                               node.DynamicYieldStressPa > 5_000.0f;

            if (yieldLocked)
            {
                node.PistonVelocityMps *= 0.25f;
                node.TotalArrestForceN = MathF.Abs(drivingForceN);
                node.ViscousForceN = 0.0f;
                node.BinghamYieldForceN = node.TotalArrestForceN;
                node.OrificePressureDropPa = node.TotalArrestForceN / MathF.Max(1e-4f, node.PistonAreaM2);
                node.ApparentViscosityPaS = apparentViscosityPaS;
            }
            else
            {
                float dampingSign = node.PistonVelocityMps >= 0.0f ? -1.0f : 1.0f;
                float rawArrestN = viscousForceN + binghamForceN;
                float netForceN = drivingForceN + (dampingSign * rawArrestN);
                node.PistonVelocityMps += (netForceN / EffectivePistonMassKg) * FixedDeltaTime;
                node.PistonVelocityMps = Math.Clamp(node.PistonVelocityMps, -12.0f, 12.0f);

                node.PistonStrokeM += node.PistonVelocityMps * FixedDeltaTime;
                if (node.PistonStrokeM > node.MaxStrokeM)
                {
                    node.PistonStrokeM = node.MaxStrokeM;
                    if (node.PistonVelocityMps > 0.0f) node.PistonVelocityMps = 0.0f;
                }
                else if (node.PistonStrokeM < -node.MaxStrokeM)
                {
                    node.PistonStrokeM = -node.MaxStrokeM;
                    if (node.PistonVelocityMps < 0.0f) node.PistonVelocityMps = 0.0f;
                }

                node.OrificePressureDropPa = orificeDropPa;
                node.ViscousForceN = viscousForceN;
                node.BinghamYieldForceN = binghamForceN;
                node.TotalArrestForceN = rawArrestN;
                node.ApparentViscosityPaS = apparentViscosityPaS;
            }

            // 6. Shear & Joule heat dissipation -> fluid temperature + UnifiedPotentialField
            float mechanicalPowerW = node.TotalArrestForceN * MathF.Abs(node.PistonVelocityMps);
            float coilJouleW = node.CoilCurrentAmps * node.CoilCurrentAmps * CoilResistanceOhms;
            node.ShearHeatWatts = mechanicalPowerW + coilJouleW;
            node.EnergyDissipatedJ += mechanicalPowerW * FixedDeltaTime;

            float ambientCoolingW = FluidCoolingCoeffWPerK * (node.FluidTempK - (envTempK + (safeThermal * 1.5f)));
            float dTempK = ((node.ShearHeatWatts - ambientCoolingW) / FluidThermalCapacityJPerK) * FixedDeltaTime;
            node.FluidTempK = Math.Clamp(node.FluidTempK + dTempK, MinFluidTempK, MaxFluidTempK);

            if (unifiedField != null && node.ShearHeatWatts > 0.5f)
            {
                unifiedField.AddThermalEnthalpy(
                    (int)MathF.Floor(node.Position.X),
                    (int)MathF.Floor(node.Position.Y),
                    (int)MathF.Floor(node.Position.Z),
                    node.ShearHeatWatts * FixedDeltaTime);
            }

            // 7. Status classification
            if (node.FluidTempK >= ThermalDerateTempK)
            {
                node.Status = MagnetorheologicalArrestorStatus.ThermalDerated;
                thermalDeratedCount++;
            }
            else if (node.OrificePressureDropPa >= CavitationPressurePa)
            {
                node.Status = MagnetorheologicalArrestorStatus.Cavitation;
                cavitationCount++;
            }
            else if (yieldLocked)
            {
                node.Status = MagnetorheologicalArrestorStatus.YieldLocked;
                yieldLockedCount++;
            }
            else if (MathF.Abs(node.PistonVelocityMps) > 0.015f || node.TotalArrestForceN > 50.0f)
            {
                node.Status = MagnetorheologicalArrestorStatus.Damping;
                dampingCount++;
            }
            else
            {
                node.Status = MagnetorheologicalArrestorStatus.Standby;
            }

            totalForceKn += node.TotalArrestForceKn;
            totalHeatKw += node.ShearHeatWatts * 0.001f;
            sumTempK += node.FluidTempK;
            if (node.FluidTempK > maxTempK) maxTempK = node.FluidTempK;
            sumYieldKpa += node.DynamicYieldStressPa * 0.001f;
            sumDropMpa += node.OrificePressureDropMpa;
            totalEnergyKj += node.EnergyDissipatedJ * 0.001f;
        }

        _latestFrame = new MagnetorheologicalArrestorSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            DampingCount = dampingCount,
            YieldLockedCount = yieldLockedCount,
            CavitationCount = cavitationCount,
            ThermalDeratedCount = thermalDeratedCount,
            TotalArrestForceKn = totalForceKn,
            TotalShearHeatKw = totalHeatKw,
            MeanFluidTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            MaxFluidTempK = activeCount > 0 ? maxTempK : AmbientCavernTempK,
            MeanYieldStressKpa = activeCount > 0 ? sumYieldKpa / activeCount : 0.0f,
            MeanOrificeDropMpa = activeCount > 0 ? sumDropMpa / activeCount : 0.0f,
            TotalEnergyDissipatedKj = totalEnergyKj,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(MagnetorheologicalArrestorSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SampleVoxelNeighborhood(
        ref MagnetorheologicalArrestorNode node,
        VoxelWorld? voxelWorld,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out int sampledCount)
    {
        envTempK = AmbientCavernTempK;
        sampledCount = 0;

        if (voxelWorld == null)
        {
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        float tempSum = 0.0f;
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    Voxel v = voxelWorld.GetVoxel(vx, vy, vz);

                    if (v.Material != MaterialId.None)
                    {
                        float tK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSum += tK;
                        sampledCount++;
                    }
                }
            }
        }

        if (sampledCount > 0)
        {
            envTempK = Math.Clamp(tempSum / sampledCount, MinFluidTempK, MaxFluidTempK);
        }
    }
}
