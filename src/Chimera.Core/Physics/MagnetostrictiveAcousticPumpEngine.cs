using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and cavitation/thermal fault state of a <see cref="MagnetostrictivePumpNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MagnetostrictivePumpStatus : byte
{
    Standby = 0,
    Pumping = 1,
    ResonantPeak = 2,
    Cavitating = 3,
    CurieDerated = 4
}

/// <summary>
/// Giant magnetostrictive transducer core alloy formulation.
/// </summary>
public enum MagnetostrictiveAlloyMode : byte
{
    TerfenolD = 0,
    Galfenol = 1
}

/// <summary>
/// Unmanaged magnetostrictive acoustic pump node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MagnetostrictiveAcousticPumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetostrictivePumpNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 HornAxis;
    public float TargetDriveCurrentAmps;
    public float DriveCurrentAmps;
    public float TargetDriveFrequencyHz;
    public float DriveFrequencyHz;
    public float MagneticBiasTesla;
    public float MagneticFluxDensityTesla;
    public float JouleStrainPpm;
    public float HornAmplitudeMicrons;
    public float RodAcousticImpedanceRayls;
    public float FluidAcousticImpedanceRayls;
    public float ImpedanceTransmissionCoeff;
    public float CavitationThresholdPa;
    public float RawAcousticPressurePa;
    public float AcousticHeadPressurePa;
    public float VolumetricFlowM3s;
    public float EddyCurrentHeatWatts;
    public float CoilJouleHeatWatts;
    public float TotalHeatWatts;
    public float RodTempK;
    public float AmbientTempK;
    public float FluidHydrostaticHeadM;
    public int CoupledVoxelsSampled;
    public int FluidVoxelsSampled;
    public MagnetostrictivePumpStatus Status;
    public MagnetostrictiveAlloyMode AlloyMode;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Terfenol-D / Galfenol core temperature in Celsius.</summary>
    public readonly float RodTempC => SimulationConstants.KelvinToCelsius(RodTempK);

    /// <summary>Clamped acoustic head pressure in kilopascals.</summary>
    public readonly float AcousticHeadKpa => AcousticHeadPressurePa * 0.001f;

    /// <summary>Remaining pressure headroom before acoustic cavitation inception (Pa).</summary>
    public readonly float CavitationMarginPa => CavitationThresholdPa - RawAcousticPressurePa;

    /// <summary>True when acoustic rarefaction exceeds local cavitation threshold.</summary>
    public readonly bool IsCavitating => Status == MagnetostrictivePumpStatus.Cavitating;

    /// <summary>True when transducer core temperature exceeds safe Curie derating threshold.</summary>
    public readonly bool IsCurieDerated => Status == MagnetostrictivePumpStatus.CurieDerated;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MagnetostrictiveAcousticPumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetostrictivePumpSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int PumpingCount;
    public int ResonantPeakCount;
    public int CavitatingCount;
    public int CurieDeratedCount;
    public float TotalAcousticHeadKpa;
    public float TotalVolumetricFlowLps;
    public float TotalHeatKw;
    public float MeanJouleStrainPpm;
    public float MeanImpedanceMatch01;
    public float MeanRodTempK;
    public float MaxRodTempK;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class MagnetostrictiveAcousticPumpSnapshotBuffer
{
    public MagnetostrictivePumpSnapshotFrame Frame;
    public readonly MagnetostrictivePumpNode[] Nodes =
        new MagnetostrictivePumpNode[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    public int NodeCount;

    public void CopyFrom(
        in MagnetostrictivePumpSnapshotFrame frame,
        ReadOnlySpan<MagnetostrictivePumpNode> sourceNodes)
    {
        Frame = frame;
        int count = Math.Min(sourceNodes.Length, Nodes.Length);
        sourceNodes.Slice(0, count).CopyTo(Nodes);
        NodeCount = count;
    }
}

/// <summary>
/// Pure C# 60 Hz zero-allocation Terfenol-D / Galfenol magnetostrictive acoustic pump engine.
/// Models Joule magnetostriction strain, longitudinal horn acoustic impedance matching,
/// Blake/hydrostatic cavitation threshold clamping, acoustic head pressure, eddy-current
/// Joule heating, and bidirectional coupling with <see cref="VoxelWorld"/>,
/// <see cref="UnifiedPotentialField"/>, and <see cref="CausalFluxBus"/>.
/// </summary>
public sealed class MagnetostrictiveAcousticPumpEngine
{
    public const int MaxNodes = 16;
    public const float FixedDeltaTime = 1.0f / 60.0f;

    // Physical & material constants
    public const float AmbientCavernTempK = 288.15f;
    public const float MinRodTempK = 220.0f;
    public const float MaxRodTempK = 700.0f;
    public const float CurieDerateTempK = 475.0f;
    public const float TerfenolCurieTempK = 653.15f;
    public const float GalfenolCurieTempK = 943.15f;

    public const float TerfenolSaturationStrain = 1.65e-3f; // 1650 ppm
    public const float GalfenolSaturationStrain = 3.80e-4f; // 380 ppm
    public const float TerfenolSaturationFluxTesla = 1.15f;
    public const float GalfenolSaturationFluxTesla = 1.45f;

    public const float TerfenolDensityKgM3 = 9250.0f;
    public const float TerfenolSoundSpeedMps = 1690.0f;
    public const float GalfenolDensityKgM3 = 7800.0f;
    public const float GalfenolSoundSpeedMps = 3550.0f;

    public const float WaterDensityKgM3 = 1000.0f;
    public const float WaterSoundSpeedMps = 1482.0f;
    public const float AirDensityKgM3 = 1.225f;
    public const float AirSoundSpeedMps = 340.0f;

    public const float AtmosphericPressurePa = 101_325.0f;
    public const float GravityMs2 = 9.81f;
    public const float MaxDriveCurrentAmps = 12.0f;
    public const float MinDriveFrequencyHz = 200.0f;
    public const float MaxDriveFrequencyHz = 28_000.0f;
    public const float ResonantCenterFreqHz = 6_800.0f;
    public const float DefaultBiasFluxTesla = 0.18f;
    public const float DefaultRodLengthM = 0.24f;
    public const float DefaultHornGain = 3.2f;
    public const float DefaultThroatAreaM2 = 0.0028f;
    public const float CoilResistanceOhms = 0.85f;
    public const float RodThermalCapacityJPerK = 920.0f;
    public const float RodCoolingCoeffWPerK = 18.0f;

    private readonly MagnetostrictivePumpNode[] _nodes = new MagnetostrictivePumpNode[MaxNodes];
    private int _nodeCount;
    private uint _nextNodeId = 1;
    private float _globalDriveScale = 1.0f;
    private MagnetostrictivePumpSnapshotFrame _latestFrame;

    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public int NodeCount => _nodeCount;
    public float GlobalDriveScale => _globalDriveScale;
    public ref readonly MagnetostrictivePumpSnapshotFrame LatestFrame => ref _latestFrame;
    public ReadOnlySpan<MagnetostrictivePumpNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    public void AttachFluxBus(CausalFluxBus? fluxBus) => _fluxBus = fluxBus;
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public void Reset()
    {
        Array.Clear(_nodes, 0, _nodes.Length);
        _nodeCount = 0;
        _nextNodeId = 1;
        _globalDriveScale = 1.0f;
        _latestFrame = default;
    }

    public void SetGlobalDriveScale(float scale)
    {
        if (!float.IsFinite(scale))
        {
            return;
        }
        _globalDriveScale = Math.Clamp(scale, 0.0f, 2.5f);
    }

    public uint RegisterPump(
        Vector3 position,
        Vector3 hornAxis,
        float targetDriveCurrentAmps = 4.5f,
        float targetDriveFrequencyHz = ResonantCenterFreqHz,
        MagnetostrictiveAlloyMode alloyMode = MagnetostrictiveAlloyMode.TerfenolD,
        float magneticBiasTesla = DefaultBiasFluxTesla)
    {
        if (_nodeCount >= MaxNodes)
        {
            return 0;
        }

        Vector3 dir = hornAxis.LengthSquared() > 1e-6f
            ? Vector3.Normalize(hornAxis)
            : Vector3.UnitY;

        float safeCurrent = float.IsFinite(targetDriveCurrentAmps)
            ? Math.Clamp(targetDriveCurrentAmps, 0.0f, MaxDriveCurrentAmps)
            : 4.5f;
        float safeFreq = float.IsFinite(targetDriveFrequencyHz)
            ? Math.Clamp(targetDriveFrequencyHz, MinDriveFrequencyHz, MaxDriveFrequencyHz)
            : ResonantCenterFreqHz;
        float safeBias = float.IsFinite(magneticBiasTesla)
            ? Math.Clamp(magneticBiasTesla, 0.0f, 0.65f)
            : DefaultBiasFluxTesla;

        uint id = _nextNodeId++;
        ref MagnetostrictivePumpNode node = ref _nodes[_nodeCount];
        node = new MagnetostrictivePumpNode
        {
            NodeId = id,
            Position = position,
            HornAxis = dir,
            TargetDriveCurrentAmps = safeCurrent,
            DriveCurrentAmps = 0.0f,
            TargetDriveFrequencyHz = safeFreq,
            DriveFrequencyHz = safeFreq,
            MagneticBiasTesla = safeBias,
            RodAcousticImpedanceRayls = alloyMode == MagnetostrictiveAlloyMode.Galfenol
                ? ComputeAcousticImpedanceRayls(GalfenolDensityKgM3, GalfenolSoundSpeedMps)
                : ComputeAcousticImpedanceRayls(TerfenolDensityKgM3, TerfenolSoundSpeedMps),
            FluidAcousticImpedanceRayls = ComputeAcousticImpedanceRayls(WaterDensityKgM3, WaterSoundSpeedMps),
            RodTempK = AmbientCavernTempK,
            AmbientTempK = AmbientCavernTempK,
            AlloyMode = alloyMode,
            Status = MagnetostrictivePumpStatus.Standby,
            IsActive = 1
        };

        _nodeCount++;
        return id;
    }

    public bool TrySetDrive(uint nodeId, float driveCurrentAmps, float driveFrequencyHz = float.NaN)
    {
        if (!float.IsFinite(driveCurrentAmps))
        {
            return false;
        }
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }

        _nodes[idx].TargetDriveCurrentAmps = Math.Clamp(driveCurrentAmps, 0.0f, MaxDriveCurrentAmps);
        if (float.IsFinite(driveFrequencyHz))
        {
            _nodes[idx].TargetDriveFrequencyHz = Math.Clamp(driveFrequencyHz, MinDriveFrequencyHz, MaxDriveFrequencyHz);
        }
        return true;
    }

    public bool TrySetAlloyMode(uint nodeId, MagnetostrictiveAlloyMode alloyMode)
    {
        int idx = FindNodeIndex(nodeId);
        if (idx < 0)
        {
            return false;
        }
        _nodes[idx].AlloyMode = alloyMode;
        _nodes[idx].RodAcousticImpedanceRayls = alloyMode == MagnetostrictiveAlloyMode.Galfenol
            ? ComputeAcousticImpedanceRayls(GalfenolDensityKgM3, GalfenolSoundSpeedMps)
            : ComputeAcousticImpedanceRayls(TerfenolDensityKgM3, TerfenolSoundSpeedMps);
        return true;
    }

    public bool TryGetNode(uint nodeId, out MagnetostrictivePumpNode node)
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
    // Analytical Magnetostrictive, Acoustic Impedance & Cavitation Physics
    // ------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeMagneticFluxDensityTesla(
        float driveCurrentAmps,
        float biasFluxTesla,
        MagnetostrictiveAlloyMode mode)
    {
        float safeI = float.IsFinite(driveCurrentAmps) ? Math.Clamp(driveCurrentAmps, 0.0f, MaxDriveCurrentAmps) : 0.0f;
        float safeBias = float.IsFinite(biasFluxTesla) ? Math.Clamp(biasFluxTesla, 0.0f, 0.65f) : 0.0f;
        float bSat = mode == MagnetostrictiveAlloyMode.Galfenol ? GalfenolSaturationFluxTesla : TerfenolSaturationFluxTesla;
        float iSat = mode == MagnetostrictiveAlloyMode.Galfenol ? 4.2f : 3.6f;

        float dynamicB = (bSat - safeBias) * MathF.Tanh(safeI / iSat);
        return Math.Clamp(safeBias + MathF.Max(0.0f, dynamicB), 0.0f, bSat);
    }

    /// <summary>
    /// Computes Terfenol-D / Galfenol Joule magnetostriction strain (dimensionless)
    /// using quadratic domain-rotation saturation: lambda = lambda_s * (B / B_sat)^2
    /// modulated by Weiss-Curie thermal roll-off.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTerfenolJouleStrain(
        float fluxDensityTesla,
        float rodTempK,
        MagnetostrictiveAlloyMode mode = MagnetostrictiveAlloyMode.TerfenolD)
    {
        float safeB = float.IsFinite(fluxDensityTesla) ? MathF.Max(0.0f, fluxDensityTesla) : 0.0f;
        float bSat = mode == MagnetostrictiveAlloyMode.Galfenol ? GalfenolSaturationFluxTesla : TerfenolSaturationFluxTesla;
        float lambdaSat = mode == MagnetostrictiveAlloyMode.Galfenol ? GalfenolSaturationStrain : TerfenolSaturationStrain;
        float curieK = mode == MagnetostrictiveAlloyMode.Galfenol ? GalfenolCurieTempK : TerfenolCurieTempK;

        float normB = Math.Clamp(safeB / bSat, 0.0f, 1.0f);
        float safeT = float.IsFinite(rodTempK) ? Math.Clamp(rodTempK, MinRodTempK, MaxRodTempK) : AmbientCavernTempK;

        float thermalFactor = safeT >= curieK
            ? 0.05f
            : Math.Clamp(MathF.Sqrt(1.0f - MathF.Pow(safeT / curieK, 2.0f)), 0.08f, 1.0f);

        // Quadratic Joule magnetostriction curve with saturation compression
        float m2 = normB * normB;
        float strainCurve = m2 / (0.65f + (0.35f * m2));
        return lambdaSat * strainCurve * thermalFactor;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeTerfenolJouleStrainPpm(
        float fluxDensityTesla,
        float rodTempK,
        MagnetostrictiveAlloyMode mode = MagnetostrictiveAlloyMode.TerfenolD)
    {
        return ComputeTerfenolJouleStrain(fluxDensityTesla, rodTempK, mode) * 1_000_000.0f;
    }

    /// <summary>
    /// Specific acoustic impedance Z = rho * c in Rayls (Pa*s/m).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAcousticImpedanceRayls(float densityKgM3, float soundSpeedMps)
    {
        float safeRho = float.IsFinite(densityKgM3) ? MathF.Max(0.1f, densityKgM3) : AirDensityKgM3;
        float safeC = float.IsFinite(soundSpeedMps) ? MathF.Max(10.0f, soundSpeedMps) : AirSoundSpeedMps;
        return safeRho * safeC;
    }

    /// <summary>
    /// Acoustic power transmission coefficient T = 4*Z1*Z2 / (Z1 + Z2)^2 in [0, 1].
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeImpedanceTransmissionCoeff(float sourceImpedanceRayls, float loadImpedanceRayls)
    {
        float z1 = float.IsFinite(sourceImpedanceRayls) ? MathF.Max(1.0f, sourceImpedanceRayls) : 1.0f;
        float z2 = float.IsFinite(loadImpedanceRayls) ? MathF.Max(1.0f, loadImpedanceRayls) : 1.0f;
        float sum = z1 + z2;
        return Math.Clamp((4.0f * z1 * z2) / (sum * sum), 0.0f, 1.0f);
    }

    /// <summary>
    /// Computes local cavitation inception threshold pressure (Pa) from ambient cavern
    /// pressure, hydrostatic head, and temperature-dependent water vapor pressure.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeCavitationThresholdPa(
        float ambientPressurePa,
        float fluidHydrostaticHeadM,
        float fluidTempK,
        float fluidDensityKgM3 = WaterDensityKgM3)
    {
        float safeAmb = float.IsFinite(ambientPressurePa) ? MathF.Max(10_000.0f, ambientPressurePa) : AtmosphericPressurePa;
        float safeHead = float.IsFinite(fluidHydrostaticHeadM) ? Math.Clamp(fluidHydrostaticHeadM, 0.0f, 500.0f) : 0.0f;
        float safeRho = float.IsFinite(fluidDensityKgM3) ? MathF.Max(100.0f, fluidDensityKgM3) : WaterDensityKgM3;
        float safeT = float.IsFinite(fluidTempK) ? Math.Clamp(fluidTempK, 273.15f, 450.0f) : AmbientCavernTempK;

        float tempC = Math.Clamp(safeT - 273.15f, 0.0f, 150.0f);
        // Tetens vapor pressure approximation in Pa
        float vaporPressurePa = 610.78f * MathF.Exp((17.27f * tempC) / (tempC + 237.3f));
        float hydrostaticPa = safeRho * GravityMs2 * safeHead;

        return MathF.Max(5_000.0f, (safeAmb + hydrostaticPa) - vaporPressurePa);
    }

    /// <summary>
    /// Clamps acoustic pressure at the cavitation ceiling with bubble-cloud attenuation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ClampCavitationPressurePa(
        float rawAcousticPressurePa,
        float cavitationThresholdPa,
        out bool isCavitating)
    {
        float safeRaw = float.IsFinite(rawAcousticPressurePa) ? MathF.Max(0.0f, rawAcousticPressurePa) : 0.0f;
        float safeThresh = float.IsFinite(cavitationThresholdPa) ? MathF.Max(1_000.0f, cavitationThresholdPa) : AtmosphericPressurePa;

        if (safeRaw > safeThresh)
        {
            isCavitating = true;
            // Bubble screening limits effective transmitted head slightly below threshold
            return safeThresh * 0.94f;
        }

        isCavitating = false;
        return safeRaw;
    }

    /// <summary>
    /// Computes acoustic head pressure (Pa) radiated into the coupled fluid column:
    /// P = Z_load * v_horn * sqrt(T_impedance) * Q_resonance, where v_horn = 2*pi*f*amplitude*gain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAcousticHeadPressurePa(
        float jouleStrain,
        float driveFrequencyHz,
        float transmissionCoeff,
        float hornGain,
        float loadImpedanceRayls,
        float rodLengthM = DefaultRodLengthM)
    {
        float safeStrain = float.IsFinite(jouleStrain) ? MathF.Max(0.0f, jouleStrain) : 0.0f;
        float safeFreq = float.IsFinite(driveFrequencyHz) ? Math.Clamp(driveFrequencyHz, MinDriveFrequencyHz, MaxDriveFrequencyHz) : ResonantCenterFreqHz;
        float safeT = float.IsFinite(transmissionCoeff) ? Math.Clamp(transmissionCoeff, 0.0f, 1.0f) : 0.0f;
        float safeGain = float.IsFinite(hornGain) ? Math.Clamp(hornGain, 0.5f, 8.0f) : DefaultHornGain;
        float safeZ = float.IsFinite(loadImpedanceRayls) ? MathF.Max(1.0f, loadImpedanceRayls) : WaterDensityKgM3 * WaterSoundSpeedMps;
        float safeLen = float.IsFinite(rodLengthM) ? Math.Clamp(rodLengthM, 0.05f, 1.0f) : DefaultRodLengthM;

        // Lorentzian horn resonance magnification centered around ResonantCenterFreqHz
        float detune = (safeFreq - ResonantCenterFreqHz) / (0.28f * ResonantCenterFreqHz);
        float resonanceQ = 1.0f + (1.85f / (1.0f + (detune * detune)));

        float displacementM = safeStrain * safeLen;
        float particleVelMps = 2.0f * MathF.PI * safeFreq * displacementM * safeGain * resonanceQ;
        // Effective acoustic rectification / radiation pressure scaled by impedance coupling
        return 0.028f * safeZ * particleVelMps * MathF.Sqrt(safeT);
    }

    /// <summary>
    /// Computes Steinmetz/lamination eddy-current thermal losses in Watts inside the core rod.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeEddyCurrentHeatWatts(
        float fluxDensityTesla,
        float driveFrequencyHz,
        float rodTempK,
        MagnetostrictiveAlloyMode mode)
    {
        float safeB = float.IsFinite(fluxDensityTesla) ? MathF.Max(0.0f, fluxDensityTesla) : 0.0f;
        float safeFreq = float.IsFinite(driveFrequencyHz) ? Math.Clamp(driveFrequencyHz, 0.0f, MaxDriveFrequencyHz) : 0.0f;
        float safeT = float.IsFinite(rodTempK) ? Math.Clamp(rodTempK, MinRodTempK, MaxRodTempK) : AmbientCavernTempK;

        // Terfenol-D has higher electrical resistivity (~60 uOhm*cm) than Galfenol (~45 uOhm*cm)
        float coeff = mode == MagnetostrictiveAlloyMode.Galfenol ? 1.42e-6f : 1.05e-6f;
        float tempResistivityFactor = 1.0f / (1.0f + (0.0022f * (safeT - AmbientCavernTempK)));
        float fKhz = safeFreq * 0.001f;
        return coeff * safeB * safeB * fKhz * fKhz * 1_000.0f * tempResistivityFactor;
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
        int pumpingCount = 0;
        int resonantCount = 0;
        int cavitatingCount = 0;
        int curieDeratedCount = 0;
        float totalHeadKpa = 0.0f;
        float totalFlowLps = 0.0f;
        float totalHeatKw = 0.0f;
        float sumStrainPpm = 0.0f;
        float sumTransmission = 0.0f;
        float sumTempK = 0.0f;
        float maxTempK = 0.0f;
        int coupledVoxels = 0;

        Span<MagnetostrictivePumpNode> nodes = _nodes.AsSpan(0, _nodeCount);
        for (int i = 0; i < nodes.Length; i++)
        {
            ref MagnetostrictivePumpNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }
            activeCount++;

            // 1. Sample VoxelWorld neighborhood for fluid fraction, head, & ambient temperature
            SampleVoxelNeighborhood(
                ref node,
                voxelWorld,
                out float envTempK,
                out float fluidFraction,
                out float hydrostaticHeadM,
                out int sampledVoxels,
                out int fluidVoxels);
            node.AmbientTempK = envTempK;
            node.FluidHydrostaticHeadM = hydrostaticHeadM;
            node.CoupledVoxelsSampled = sampledVoxels;
            node.FluidVoxelsSampled = fluidVoxels;
            coupledVoxels += sampledVoxels;

            // 2. Sample CausalFluxBus external pressure & thermal load
            float busHydrology = 0.0f;
            float busThermal = 0.0f;
            if (fluxBus != null)
            {
                busHydrology = fluxBus.Sample(node.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                busThermal = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
            }
            float safeBusHydro = float.IsFinite(busHydrology) && busHydrology > 0.0f ? Math.Clamp(busHydrology, 0.0f, 50.0f) : 0.0f;
            float safeBusTherm = float.IsFinite(busThermal) && busThermal > 0.0f ? Math.Clamp(busThermal, 0.0f, 50.0f) : 0.0f;

            // 3. Drive current & frequency slew
            float targetI = Math.Clamp(node.TargetDriveCurrentAmps * _globalDriveScale, 0.0f, MaxDriveCurrentAmps);
            node.DriveCurrentAmps += (targetI - node.DriveCurrentAmps) * Math.Clamp(16.0f * FixedDeltaTime, 0.0f, 1.0f);
            node.DriveFrequencyHz += (node.TargetDriveFrequencyHz - node.DriveFrequencyHz) * Math.Clamp(12.0f * FixedDeltaTime, 0.0f, 1.0f);

            // 4. Magnetic flux density & Terfenol-D / Galfenol Joule magnetostriction strain
            node.MagneticFluxDensityTesla = ComputeMagneticFluxDensityTesla(
                node.DriveCurrentAmps,
                node.MagneticBiasTesla,
                node.AlloyMode);

            float jouleStrain = ComputeTerfenolJouleStrain(
                node.MagneticFluxDensityTesla,
                node.RodTempK,
                node.AlloyMode);
            node.JouleStrainPpm = jouleStrain * 1_000_000.0f;
            node.HornAmplitudeMicrons = jouleStrain * DefaultRodLengthM * DefaultHornGain * 1_000_000.0f;

            // 5. Acoustic impedance matching (rod -> fluid/slurry/air mixture)
            float rodZ = node.AlloyMode == MagnetostrictiveAlloyMode.Galfenol
                ? ComputeAcousticImpedanceRayls(GalfenolDensityKgM3, GalfenolSoundSpeedMps)
                : ComputeAcousticImpedanceRayls(TerfenolDensityKgM3, TerfenolSoundSpeedMps);
            node.RodAcousticImpedanceRayls = rodZ;

            float waterZ = ComputeAcousticImpedanceRayls(WaterDensityKgM3, WaterSoundSpeedMps);
            float airZ = ComputeAcousticImpedanceRayls(AirDensityKgM3, AirSoundSpeedMps);
            // Coupled submerged/primed chamber mixes water impedance with air impedance
            float effectiveFluidFrac = Math.Clamp(0.35f + (0.65f * fluidFraction), 0.15f, 1.0f);
            float loadZ = airZ + ((waterZ - airZ) * effectiveFluidFrac);
            node.FluidAcousticImpedanceRayls = loadZ;
            node.ImpedanceTransmissionCoeff = ComputeImpedanceTransmissionCoeff(rodZ, loadZ);

            // 6. Cavitation threshold clamping & acoustic head pressure
            float effectiveHeadM = hydrostaticHeadM + (safeBusHydro * 0.25f);
            node.CavitationThresholdPa = ComputeCavitationThresholdPa(
                AtmosphericPressurePa,
                effectiveHeadM,
                envTempK);

            float rawPressurePa = ComputeAcousticHeadPressurePa(
                jouleStrain,
                node.DriveFrequencyHz,
                node.ImpedanceTransmissionCoeff,
                DefaultHornGain,
                loadZ,
                DefaultRodLengthM);
            node.RawAcousticPressurePa = rawPressurePa;

            float clampedHeadPa = ClampCavitationPressurePa(
                rawPressurePa,
                node.CavitationThresholdPa,
                out bool isCavitating);
            node.AcousticHeadPressurePa = clampedHeadPa;

            // Volumetric pumping flow via Bernoulli/Darcy horn throat discharge
            float flowVelMps = MathF.Sqrt((2.0f * clampedHeadPa) / WaterDensityKgM3);
            node.VolumetricFlowM3s = DefaultThroatAreaM2 * flowVelMps * effectiveFluidFrac;

            // 7. Eddy-current + coil Joule heating -> thermal integration
            node.EddyCurrentHeatWatts = ComputeEddyCurrentHeatWatts(
                node.MagneticFluxDensityTesla,
                node.DriveFrequencyHz,
                node.RodTempK,
                node.AlloyMode);
            node.CoilJouleHeatWatts = node.DriveCurrentAmps * node.DriveCurrentAmps * CoilResistanceOhms;
            node.TotalHeatWatts = node.EddyCurrentHeatWatts + node.CoilJouleHeatWatts;

            float ambientCoolingW = RodCoolingCoeffWPerK * (node.RodTempK - (envTempK + (safeBusTherm * 1.2f)));
            float dTempK = ((node.TotalHeatWatts - ambientCoolingW) / RodThermalCapacityJPerK) * FixedDeltaTime;
            node.RodTempK = Math.Clamp(node.RodTempK + dTempK, MinRodTempK, MaxRodTempK);

            // 8. Couple thermal enthalpy, hydrostatic head & cavitation stress to UnifiedPotentialField & CausalFluxBus
            int wx = (int)MathF.Floor(node.Position.X);
            int wy = (int)MathF.Floor(node.Position.Y);
            int wz = (int)MathF.Floor(node.Position.Z);

            if (unifiedField != null)
            {
                if (node.TotalHeatWatts > 0.5f)
                {
                    unifiedField.AddThermalEnthalpy(wx, wy, wz, node.TotalHeatWatts * FixedDeltaTime);
                }

                if (node.VolumetricFlowM3s > 1e-4f)
                {
                    float pumpedWaterKg = node.VolumetricFlowM3s * WaterDensityKgM3 * FixedDeltaTime * 0.15f;
                    unifiedField.AddFluidMass(
                        wx + (int)MathF.Round(node.HornAxis.X),
                        wy + (int)MathF.Round(node.HornAxis.Y),
                        wz + (int)MathF.Round(node.HornAxis.Z),
                        pumpedWaterKg);
                }

                if (isCavitating)
                {
                    unifiedField.AddElasticStress(wx, wy, wz, clampedHeadPa * 0.05f, 0.0005f, 0.25f);
                }
            }

            if (fluxBus != null && (microTickIndex % 6UL == (ulong)(i % 6)))
            {
                if (clampedHeadPa > 2_500.0f)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position + (node.HornAxis * 1.5f),
                        Math.Clamp(clampedHeadPa * 0.0002f, 0.2f, 25.0f),
                        6.5f,
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        sourcePillarId: 2));
                }

                if (node.TotalHeatWatts > 12.0f)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position,
                        Math.Clamp(node.TotalHeatWatts * 0.04f, 0.1f, 18.0f),
                        3.5f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        sourcePillarId: 2));
                }

                if (isCavitating)
                {
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        node.Position + node.HornAxis,
                        Math.Clamp((rawPressurePa - node.CavitationThresholdPa) * 0.0003f, 0.3f, 15.0f),
                        4.5f,
                        microTickIndex,
                        CausalFluxKind.KineticShockwave,
                        sourcePillarId: 2));
                }
            }

            // 9. Status classification
            float freqRatio = MathF.Abs(node.DriveFrequencyHz - ResonantCenterFreqHz) / ResonantCenterFreqHz;
            if (node.RodTempK >= CurieDerateTempK)
            {
                node.Status = MagnetostrictivePumpStatus.CurieDerated;
                curieDeratedCount++;
            }
            else if (isCavitating)
            {
                node.Status = MagnetostrictivePumpStatus.Cavitating;
                cavitatingCount++;
            }
            else if (node.DriveCurrentAmps > 0.25f && freqRatio < 0.12f && clampedHeadPa > 5_000.0f)
            {
                node.Status = MagnetostrictivePumpStatus.ResonantPeak;
                resonantCount++;
            }
            else if (node.DriveCurrentAmps > 0.25f && clampedHeadPa > 500.0f)
            {
                node.Status = MagnetostrictivePumpStatus.Pumping;
                pumpingCount++;
            }
            else
            {
                node.Status = MagnetostrictivePumpStatus.Standby;
            }

            totalHeadKpa += node.AcousticHeadKpa;
            totalFlowLps += node.VolumetricFlowM3s * 1_000.0f;
            totalHeatKw += node.TotalHeatWatts * 0.001f;
            sumStrainPpm += node.JouleStrainPpm;
            sumTransmission += node.ImpedanceTransmissionCoeff;
            sumTempK += node.RodTempK;
            if (node.RodTempK > maxTempK) maxTempK = node.RodTempK;
        }

        _latestFrame = new MagnetostrictivePumpSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            PumpingCount = pumpingCount,
            ResonantPeakCount = resonantCount,
            CavitatingCount = cavitatingCount,
            CurieDeratedCount = curieDeratedCount,
            TotalAcousticHeadKpa = totalHeadKpa,
            TotalVolumetricFlowLps = totalFlowLps,
            TotalHeatKw = totalHeatKw,
            MeanJouleStrainPpm = activeCount > 0 ? sumStrainPpm / activeCount : 0.0f,
            MeanImpedanceMatch01 = activeCount > 0 ? sumTransmission / activeCount : 0.0f,
            MeanRodTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            MaxRodTempK = activeCount > 0 ? maxTempK : AmbientCavernTempK,
            CoupledVoxelsStepped = coupledVoxels
        };
    }

    public void CaptureSnapshot(MagnetostrictiveAcousticPumpSnapshotBuffer targetBuffer)
    {
        targetBuffer.CopyFrom(in _latestFrame, _nodes.AsSpan(0, _nodeCount));
    }

    private static void SampleVoxelNeighborhood(
        ref MagnetostrictivePumpNode node,
        VoxelWorld? voxelWorld,
        out float envTempK,
        out float fluidFraction,
        out float hydrostaticHeadM,
        out int sampledCount,
        out int fluidCount)
    {
        envTempK = AmbientCavernTempK;
        fluidFraction = 0.0f;
        hydrostaticHeadM = 0.0f;
        sampledCount = 0;
        fluidCount = 0;

        if (voxelWorld == null)
        {
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        float tempSum = 0.0f;
        float fluidVolumeSum = 0.0f;

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    Voxel v = voxelWorld.GetVoxel(cx + dx, cy + dy, cz + dz);
                    if (v.Material != MaterialId.None)
                    {
                        tempSum += v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        sampledCount++;
                    }
                    if (v.IsFluid)
                    {
                        fluidCount++;
                        fluidVolumeSum += v.FluidSlider;
                    }
                }
            }
        }

        // Sample overhead water column up to +6m for local hydrostatic head
        for (int up = 1; up <= 6; up++)
        {
            Voxel above = voxelWorld.GetVoxel(cx, cy + up, cz);
            if (above.IsFluid)
            {
                hydrostaticHeadM += above.FluidSlider;
            }
        }

        if (sampledCount > 0)
        {
            envTempK = Math.Clamp(tempSum / sampledCount, MinRodTempK, MaxRodTempK);
        }
        fluidFraction = Math.Clamp(fluidVolumeSum / 27.0f, 0.0f, 1.0f);
    }
}
