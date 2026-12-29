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
/// Operational and fault state of a <see cref="ThermoacousticCryocoolerNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum ThermoacousticCryocoolerStatus : byte
{
    Offline = 0,
    Resonating = 1,
    CryoLock = 2,
    PulseTubeOverheat = 3,
    Stalled = 4
}

/// <summary>
/// Acoustic phasing topology executed inside the pressurized helium pulse-tube resonator.
/// </summary>
public enum ThermoacousticWaveMode : byte
{
    StandingWave = 0,
    TravelingWaveStirling = 1
}

/// <summary>
/// Unmanaged thermoacoustic pulse-tube / Stirling cryocooler node state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="ThermoacousticCryocoolerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermoacousticCryocoolerNode
{
    public uint NodeId;
    public Vector3 Position;
    public Vector3 AxisDirection;
    public float TargetDriveWatts;
    public float DrivePowerWatts;
    public float OperatingFrequencyHz;
    public float ResonantFrequencyHz;
    public float MeanGasPressurePa;
    public float TubeLengthMeters;
    public float CrossSectionAreaM2;
    public float GasDensityKgM3;
    public float SpeedOfSoundMps;
    public float AcousticImpedance;
    public float PressureAmplitudePa;
    public float VelocityAmplitudeMps;
    public float PhaseAngleRad;
    public float ThermalPenetrationMm;
    public float ViscousPenetrationMm;
    public float RottCoolingPowerWatts;
    public float ThermalLossWatts;
    public float ViscousLossWatts;
    public float NetCoolingWatts;
    public float HotHeatExchangerTempK;
    public float ColdHeadTempK;
    public float AmbientTempK;
    public float StandingWavePhaseRad;
    public float LinearPistonDispMm;
    public float AcousticSplDb;
    public float CarnotEfficiencyRatio;
    public ThermoacousticCryocoolerStatus Status;
    public ThermoacousticWaveMode WaveMode;
    public byte IsActive;
    private byte _reserved;

    /// <summary>Cold-head cryogenic temperature in Celsius.</summary>
    public readonly float ColdHeadTempC => SimulationConstants.KelvinToCelsius(ColdHeadTempK);

    /// <summary>Hot aftercooler heat-exchanger temperature in Celsius.</summary>
    public readonly float HotHeatExchangerTempC => SimulationConstants.KelvinToCelsius(HotHeatExchangerTempK);

    /// <summary>Net refrigeration capacity in kilowatts after pulse-tube thermal and viscous losses.</summary>
    public readonly float NetCoolingKw => NetCoolingWatts * 0.001f;

    /// <summary>True when the pulse-tube cold-head has reached cryogenic lock temperature (&lt;= 85 K).</summary>
    public readonly bool IsCryoLocked =>
        Status == ThermoacousticCryocoolerStatus.CryoLock ||
        ColdHeadTempK <= ThermoacousticCryocoolerEngine.CryoLockTempK;

    /// <summary>True when the hot aftercooler has tripped into pulse-tube thermal overheat.</summary>
    public readonly bool IsOverheated => Status == ThermoacousticCryocoolerStatus.PulseTubeOverheat;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="ThermoacousticCryocoolerEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ThermoacousticCryocoolerSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveNodeCount;
    public int ResonatingCount;
    public int CryoLockCount;
    public int OverheatCount;
    public int StalledCount;
    public float MeanColdHeadTempK;
    public float MinColdHeadTempK;
    public float MeanHotHxTempK;
    public float TotalRottCoolingKw;
    public float TotalLossesKw;
    public float MeanAcousticImpedance;
    public float MeanPressureAmplitudeKpa;
    public int CoupledVoxelsStepped;
    public int VoxelsFrozenCount;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class ThermoacousticCryocoolerSnapshotBuffer
{
    public ThermoacousticCryocoolerSnapshotFrame Summary;
    public readonly ThermoacousticCryocoolerNode[] Nodes =
        new ThermoacousticCryocoolerNode[ThermoacousticCryocoolerEngine.MaxNodes];
    public int NodeCount;
    public float GlobalDriveScale;
    public ThermoacousticWaveMode DefaultWaveMode;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic thermoacoustic pulse-tube / Stirling cryocooler engine.
/// Models pressurized helium working-gas standing-wave and traveling-wave Stirling acoustic
/// impedance (<c>Z = rho * c / A</c>), Rott thermoacoustic enthalpy pumping (<c>Q_dot_c</c>),
/// pulse-tube viscous boundary-layer and axial thermal/shuttle losses, cryogenic cold-head cooling
/// down to 22 K, and coupled <see cref="UnifiedPotentialField"/>, <see cref="IVoxelVolume"/>,
/// and <see cref="CausalFluxBus"/> physics.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class ThermoacousticCryocoolerEngine
{
    public const int MaxNodes = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;

    public const float DefaultDriveWatts = 650.0f;
    public const float MinDriveWatts = 0.0f;
    public const float MaxDriveWatts = 2500.0f;

    public const float DefaultFrequencyHz = 60.0f;
    public const float MinFrequencyHz = 20.0f;
    public const float MaxFrequencyHz = 240.0f;

    public const float DefaultMeanPressurePa = 2.6e6f; // 2.6 MPa pressurized He
    public const float MinMeanPressurePa = 2.0e5f;
    public const float MaxMeanPressurePa = 6.0e6f;

    public const float DefaultTubeLengthMeters = 1.15f;
    public const float DefaultCrossSectionAreaM2 = 0.0045f; // ~75 mm bore pulse-tube resonator

    public const float MinCryoTempK = 22.0f;
    public const float CryoLockTempK = 85.0f;
    public const float PulseTubeOverheatTempK = 395.0f;
    public const float AmbientCavernTempK = 293.15f;

    // Helium (He) monatomic working gas physical constants
    private const float HeliumGamma = 1.6667f;
    private const float HeliumGasConstantJPerKgK = 2077.1f;
    private const float HeliumCpJPerKgK = 5193.0f;
    private const float HeliumPrandtl = 0.67f;
    private const float HeliumRefViscosityPaSec = 1.96e-5f;
    private const float HeliumRefConductivityWPerMK = 0.152f;

    private const float AcousticReferencePressurePa = 20e-6f;
    private const float SeismicStallThreshold = 8.5f;
    private const int SampleRadiusVoxels = 1;
    private const int MaxPhaseTransitionsPerNodePerTick = 2;
    private const byte SourcePillarId = 15;

    private readonly ContiguousBuffer<ThermoacousticCryocoolerNode> _nodes;
    private readonly float[] _phaseEnergyAccumulatorKj;
    private readonly ThermoacousticCryocoolerSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<ThermoacousticCryocoolerSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalDriveScale;
    private ThermoacousticWaveMode _defaultWaveMode;
    private uint _nextNodeId;
    private ThermoacousticCryocoolerSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;

    public ThermoacousticCryocoolerEngine()
    {
        _nodes = new ContiguousBuffer<ThermoacousticCryocoolerNode>(MaxNodes);
        _phaseEnergyAccumulatorKj = new float[MaxNodes];

        _globalDriveScale = 1.0f;
        _defaultWaveMode = ThermoacousticWaveMode.TravelingWaveStirling;
        _nextNodeId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalDriveScale = _globalDriveScale;
        _snapshotBuffers[0].DefaultWaveMode = _defaultWaveMode;
        _snapshotBuffer = new DoubleBufferedSnapshot<ThermoacousticCryocoolerSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int NodeCount => _nodes.Count;
    public float GlobalDriveScale => _globalDriveScale;
    public ThermoacousticWaveMode DefaultWaveMode => _defaultWaveMode;
    public ThermoacousticCryocoolerSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<ThermoacousticCryocoolerSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<ThermoacousticCryocoolerNode> Nodes => _nodes.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar thermal and
    /// kinetic shockwave emission as well as thermal and seismic strain sampling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> so cryogenic enthalpy extraction
    /// and voxel phase commits route through Cluster 1 instead of raw <see cref="IVoxelVolume.SetVoxel"/> bypasses.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField)
    {
        _unifiedField = unifiedField;
    }

    /// <summary>
    /// Computes pressurized helium working-gas density <c>rho = P_m / (R_He * T_m)</c> in kg/m^3.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeGasDensityKgM3(float meanPressurePa, float meanGasTempK)
    {
        float safeP = float.IsFinite(meanPressurePa)
            ? Math.Clamp(meanPressurePa, MinMeanPressurePa, MaxMeanPressurePa)
            : DefaultMeanPressurePa;
        float safeT = float.IsFinite(meanGasTempK)
            ? Math.Clamp(meanGasTempK, MinCryoTempK, 900.0f)
            : AmbientCavernTempK;
        return safeP / (HeliumGasConstantJPerKgK * safeT);
    }

    /// <summary>
    /// Computes speed of sound in monatomic helium <c>c = sqrt(gamma * R_He * T_m)</c> in m/s.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSpeedOfSoundMps(float meanGasTempK)
    {
        float safeT = float.IsFinite(meanGasTempK)
            ? Math.Clamp(meanGasTempK, MinCryoTempK, 900.0f)
            : AmbientCavernTempK;
        return MathF.Sqrt(HeliumGamma * HeliumGasConstantJPerKgK * safeT);
    }

    /// <summary>
    /// Computes acoustic impedance <c>Z = (rho * c) / A</c> in Pa*s/m^3 for a pulse-tube resonator
    /// of cross-sectional area <paramref name="crossSectionAreaM2"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeAcousticImpedance(
        float densityKgM3,
        float speedOfSoundMps,
        float crossSectionAreaM2)
    {
        float safeRho = float.IsFinite(densityKgM3) ? MathF.Max(0.05f, densityKgM3) : 1.0f;
        float safeC = float.IsFinite(speedOfSoundMps) ? MathF.Max(150.0f, speedOfSoundMps) : 1000.0f;
        float safeArea = float.IsFinite(crossSectionAreaM2) ? Math.Clamp(crossSectionAreaM2, 0.0002f, 0.5f) : DefaultCrossSectionAreaM2;
        return (safeRho * safeC) / safeArea;
    }

    /// <summary>
    /// Computes acoustic viscous and thermal penetration depths (in meters) at angular frequency <c>omega</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputePenetrationDepthsMeters(
        float frequencyHz,
        float gasDensityKgM3,
        float meanGasTempK,
        out float viscousDepthMeters,
        out float thermalDepthMeters)
    {
        float safeFreq = float.IsFinite(frequencyHz) ? Math.Clamp(frequencyHz, MinFrequencyHz, MaxFrequencyHz) : DefaultFrequencyHz;
        float safeRho = float.IsFinite(gasDensityKgM3) ? MathF.Max(0.05f, gasDensityKgM3) : 4.2f;
        float safeT = float.IsFinite(meanGasTempK) ? Math.Clamp(meanGasTempK, MinCryoTempK, 900.0f) : AmbientCavernTempK;

        float omega = MathF.Tau * safeFreq;
        float tempRatio = safeT / AmbientCavernTempK;
        float mu = HeliumRefViscosityPaSec * MathF.Pow(tempRatio, 0.68f);
        float kappa = HeliumRefConductivityWPerMK * MathF.Pow(tempRatio, 0.72f);

        float nu = mu / safeRho;
        float alphaThermal = kappa / (safeRho * HeliumCpJPerKgK);

        viscousDepthMeters = MathF.Sqrt((2.0f * nu) / omega);
        thermalDepthMeters = MathF.Sqrt((2.0f * alphaThermal) / omega);
    }

    /// <summary>
    /// Computes gross Rott thermoacoustic enthalpy pumping <c>Q_dot_c</c> (Watts) from acoustic
    /// pressure amplitude, particle velocity amplitude, Stirling/standing phasing, and thermal lift ratio.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeRottCoolingPowerWatts(
        float pressureAmplitudePa,
        float velocityAmplitudeMps,
        float crossSectionAreaM2,
        float phaseAngleRad,
        float coldTempK,
        float hotTempK,
        ThermoacousticWaveMode waveMode)
    {
        if (!float.IsFinite(phaseAngleRad))
        {
            return 0.0f;
        }

        float safeP1 = float.IsFinite(pressureAmplitudePa) ? MathF.Max(0.0f, pressureAmplitudePa) : 0.0f;
        float safeU1 = float.IsFinite(velocityAmplitudeMps) ? MathF.Max(0.0f, velocityAmplitudeMps) : 0.0f;
        float safeArea = float.IsFinite(crossSectionAreaM2) ? Math.Clamp(crossSectionAreaM2, 0.0002f, 0.5f) : DefaultCrossSectionAreaM2;
        float safeTc = float.IsFinite(coldTempK) ? Math.Clamp(coldTempK, MinCryoTempK, 900.0f) : AmbientCavernTempK;
        float safeTh = float.IsFinite(hotTempK) ? Math.Clamp(hotTempK, MinCryoTempK, 900.0f) : AmbientCavernTempK;

        // Acoustic work flux Re[p1 * u1*] * A / 2
        float cosTheta = Math.Clamp(MathF.Cos(phaseAngleRad), 0.05f, 1.0f);
        float acousticWorkWatts = 0.5f * safeP1 * safeU1 * safeArea * cosTheta;

        // Traveling-wave Stirling regenerator matches pressure & velocity in phase for higher second-law efficiency;
        // standing-wave stacks rely on thermal relaxation phase lag and carry intrinsic irreversibility.
        float rottCouplingCoeff = waveMode == ThermoacousticWaveMode.TravelingWaveStirling ? 0.62f : 0.34f;
        float tempLiftRatio = MathF.Max(0.0f, safeTh - safeTc) / MathF.Max(40.0f, safeTh);
        float rottLiftDamping = Math.Clamp(1.0f - (0.42f * tempLiftRatio), 0.24f, 1.0f);
        float coldCapacityFactor = Math.Clamp(safeTc / AmbientCavernTempK, 0.14f, 1.15f);

        return MathF.Max(0.0f, acousticWorkWatts * rottCouplingCoeff * rottLiftDamping * (0.38f + (0.62f * coldCapacityFactor)));
    }

    /// <summary>
    /// Computes pulse-tube axial thermal conduction, shuttle heat leak, and viscous boundary-layer
    /// dissipation losses in Watts.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputePulseTubeLossesWatts(
        float pressureAmplitudePa,
        float velocityAmplitudeMps,
        float frequencyHz,
        float tubeLengthMeters,
        float crossSectionAreaM2,
        float gasDensityKgM3,
        float coldTempK,
        float hotTempK,
        out float thermalLossWatts,
        out float viscousLossWatts)
    {
        float safeP1 = float.IsFinite(pressureAmplitudePa) ? MathF.Max(0.0f, pressureAmplitudePa) : 0.0f;
        float safeU1 = float.IsFinite(velocityAmplitudeMps) ? MathF.Max(0.0f, velocityAmplitudeMps) : 0.0f;
        float safeFreq = float.IsFinite(frequencyHz) ? Math.Clamp(frequencyHz, MinFrequencyHz, MaxFrequencyHz) : DefaultFrequencyHz;
        float safeLen = float.IsFinite(tubeLengthMeters) ? Math.Clamp(tubeLengthMeters, 0.2f, 4.0f) : DefaultTubeLengthMeters;
        float safeArea = float.IsFinite(crossSectionAreaM2) ? Math.Clamp(crossSectionAreaM2, 0.0002f, 0.5f) : DefaultCrossSectionAreaM2;
        float safeRho = float.IsFinite(gasDensityKgM3) ? MathF.Max(0.05f, gasDensityKgM3) : 4.2f;
        float safeTc = float.IsFinite(coldTempK) ? Math.Clamp(coldTempK, MinCryoTempK, 900.0f) : AmbientCavernTempK;
        float safeTh = float.IsFinite(hotTempK) ? Math.Clamp(hotTempK, MinCryoTempK, 900.0f) : AmbientCavernTempK;

        float meanTempK = 0.5f * (safeTc + safeTh);
        ComputePenetrationDepthsMeters(safeFreq, safeRho, meanTempK, out float deltaNu, out float deltaKappa);

        float deltaT = MathF.Max(0.0f, safeTh - safeTc);
        float wallConductanceWPerK = 0.068f * (safeArea / DefaultCrossSectionAreaM2) / safeLen;
        float axialConductionW = wallConductanceWPerK * deltaT;

        // Pulse-tube oscillatory shuttle enthalpy leak scales with acoustic displacement and delta_kappa
        float hydraulicRadiusM = MathF.Sqrt(safeArea / MathF.PI);
        float shuttleLeakW = 0.00018f * safeP1 * safeU1 * safeArea * (deltaKappa / MathF.Max(0.005f, hydraulicRadiusM));
        thermalLossWatts = Math.Clamp(axialConductionW + shuttleLeakW, 0.0f, 1500.0f);

        // Viscous dissipation in regenerator mesh & resonator boundary layer scales with rho * u1^2 / delta_nu
        float boundaryPerimeterM = MathF.Tau * hydraulicRadiusM;
        float viscousFactor = (HeliumRefViscosityPaSec / MathF.Max(1e-5f, deltaNu)) * boundaryPerimeterM * safeLen;
        float regeneratorDragW = 0.35f * safeRho * safeU1 * safeU1 * safeArea * (1.0f + (0.004f * safeFreq));
        viscousLossWatts = Math.Clamp((viscousFactor * safeU1 * safeU1 * 18.0f) + regeneratorDragW, 0.0f, 1500.0f);
    }

    /// <summary>
    /// Registers a thermoacoustic pulse-tube / Stirling cryocooler at <paramref name="position"/>.
    /// Returns the 1-based <c>NodeId</c>, or <c>0</c> if <see cref="MaxNodes"/> is reached.
    /// </summary>
    public uint RegisterCryocooler(
        Vector3 position,
        Vector3 axisDirection = default,
        float targetDriveWatts = DefaultDriveWatts,
        float operatingFrequencyHz = DefaultFrequencyHz,
        ThermoacousticWaveMode waveMode = ThermoacousticWaveMode.TravelingWaveStirling,
        float meanGasPressurePa = DefaultMeanPressurePa,
        float tubeLengthMeters = DefaultTubeLengthMeters,
        float crossSectionAreaM2 = DefaultCrossSectionAreaM2,
        float initialTempK = AmbientCavernTempK)
    {
        if (_nodes.Count >= MaxNodes)
        {
            return 0u;
        }

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        Vector3 safeAxis = new(
            float.IsFinite(axisDirection.X) ? axisDirection.X : 0.0f,
            float.IsFinite(axisDirection.Y) ? axisDirection.Y : 0.0f,
            float.IsFinite(axisDirection.Z) ? axisDirection.Z : 0.0f);
        if (safeAxis.LengthSquared() < 1e-6f)
        {
            safeAxis = Vector3.UnitZ;
        }
        else
        {
            safeAxis = Vector3.Normalize(safeAxis);
        }

        float safeDrive = float.IsFinite(targetDriveWatts)
            ? Math.Clamp(targetDriveWatts, MinDriveWatts, MaxDriveWatts)
            : DefaultDriveWatts;
        float safeFreq = float.IsFinite(operatingFrequencyHz)
            ? Math.Clamp(operatingFrequencyHz, MinFrequencyHz, MaxFrequencyHz)
            : DefaultFrequencyHz;
        float safePressure = float.IsFinite(meanGasPressurePa)
            ? Math.Clamp(meanGasPressurePa, MinMeanPressurePa, MaxMeanPressurePa)
            : DefaultMeanPressurePa;
        float safeLen = float.IsFinite(tubeLengthMeters)
            ? Math.Clamp(tubeLengthMeters, 0.2f, 4.0f)
            : DefaultTubeLengthMeters;
        float safeArea = float.IsFinite(crossSectionAreaM2)
            ? Math.Clamp(crossSectionAreaM2, 0.0002f, 0.5f)
            : DefaultCrossSectionAreaM2;
        float safeTemp = float.IsFinite(initialTempK)
            ? Math.Clamp(initialTempK, MinCryoTempK, 900.0f)
            : AmbientCavernTempK;

        float rho = ComputeGasDensityKgM3(safePressure, safeTemp);
        float c = ComputeSpeedOfSoundMps(safeTemp);
        float z = ComputeAcousticImpedance(rho, c, safeArea);
        ComputePenetrationDepthsMeters(safeFreq, rho, safeTemp, out float deltaNu, out float deltaKappa);

        uint id = _nextNodeId++;
        var node = new ThermoacousticCryocoolerNode
        {
            NodeId = id,
            Position = safePos,
            AxisDirection = safeAxis,
            TargetDriveWatts = safeDrive,
            DrivePowerWatts = 0.0f,
            OperatingFrequencyHz = safeFreq,
            ResonantFrequencyHz = c / (2.0f * safeLen * (waveMode == ThermoacousticWaveMode.TravelingWaveStirling ? 1.0f : 1.0f)),
            MeanGasPressurePa = safePressure,
            TubeLengthMeters = safeLen,
            CrossSectionAreaM2 = safeArea,
            GasDensityKgM3 = rho,
            SpeedOfSoundMps = c,
            AcousticImpedance = z,
            PressureAmplitudePa = 0.0f,
            VelocityAmplitudeMps = 0.0f,
            PhaseAngleRad = waveMode == ThermoacousticWaveMode.TravelingWaveStirling ? 0.14f : 1.05f,
            ThermalPenetrationMm = deltaKappa * 1000.0f,
            ViscousPenetrationMm = deltaNu * 1000.0f,
            RottCoolingPowerWatts = 0.0f,
            ThermalLossWatts = 0.0f,
            ViscousLossWatts = 0.0f,
            NetCoolingWatts = 0.0f,
            HotHeatExchangerTempK = safeTemp,
            ColdHeadTempK = safeTemp,
            AmbientTempK = safeTemp,
            StandingWavePhaseRad = 0.0f,
            LinearPistonDispMm = 0.0f,
            AcousticSplDb = 0.0f,
            CarnotEfficiencyRatio = 0.0f,
            Status = safeDrive > 1.0f ? ThermoacousticCryocoolerStatus.Resonating : ThermoacousticCryocoolerStatus.Offline,
            WaveMode = waveMode,
            IsActive = 1
        };

        int slot = _nodes.Count;
        _nodes.Add(in node);
        if ((uint)slot < (uint)_phaseEnergyAccumulatorKj.Length)
        {
            _phaseEnergyAccumulatorKj[slot] = 0.0f;
        }

        PublishSnapshotLocked();
        return id;
    }

    public bool SetNodeDriveWatts(uint nodeId, float driveWatts)
    {
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0) return false;

        float safeDrive = float.IsFinite(driveWatts)
            ? Math.Clamp(driveWatts, MinDriveWatts, MaxDriveWatts)
            : DefaultDriveWatts;
        nodes[idx].TargetDriveWatts = safeDrive;

        if (nodes[idx].Status != ThermoacousticCryocoolerStatus.PulseTubeOverheat &&
            nodes[idx].Status != ThermoacousticCryocoolerStatus.Stalled)
        {
            nodes[idx].Status = safeDrive * _globalDriveScale > 1.0f
                ? (nodes[idx].ColdHeadTempK <= CryoLockTempK
                    ? ThermoacousticCryocoolerStatus.CryoLock
                    : ThermoacousticCryocoolerStatus.Resonating)
                : ThermoacousticCryocoolerStatus.Offline;
        }

        return true;
    }

    public void SetGlobalDriveScale(float scale)
    {
        _globalDriveScale = float.IsFinite(scale) ? Math.Clamp(scale, 0.0f, 2.0f) : 1.0f;
    }

    public bool SetNodeFrequencyHz(uint nodeId, float frequencyHz)
    {
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0) return false;

        nodes[idx].OperatingFrequencyHz = float.IsFinite(frequencyHz)
            ? Math.Clamp(frequencyHz, MinFrequencyHz, MaxFrequencyHz)
            : DefaultFrequencyHz;
        return true;
    }

    public bool SetWaveMode(uint nodeId, ThermoacousticWaveMode waveMode)
    {
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0) return false;

        nodes[idx].WaveMode = waveMode;
        return true;
    }

    public void SetAllWaveModes(ThermoacousticWaveMode waveMode)
    {
        _defaultWaveMode = waveMode;
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].WaveMode = waveMode;
        }
    }

    public bool RecoverNode(uint nodeId)
    {
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int idx = FindIndexById(nodes, nodeId);
        if (idx < 0) return false;

        ref ThermoacousticCryocoolerNode node = ref nodes[idx];
        node.HotHeatExchangerTempK = AmbientCavernTempK;
        node.ColdHeadTempK = AmbientCavernTempK;
        node.DrivePowerWatts = 0.0f;
        node.StandingWavePhaseRad = 0.0f;
        node.LinearPistonDispMm = 0.0f;
        node.Status = node.TargetDriveWatts * _globalDriveScale > 1.0f
            ? ThermoacousticCryocoolerStatus.Resonating
            : ThermoacousticCryocoolerStatus.Offline;
        _phaseEnergyAccumulatorKj[idx] = 0.0f;
        return true;
    }

    public int ResetAllNodesThermalState()
    {
        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int count = 0;
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].IsActive == 0) continue;

            nodes[i].HotHeatExchangerTempK = AmbientCavernTempK;
            nodes[i].ColdHeadTempK = AmbientCavernTempK;
            nodes[i].DrivePowerWatts = 0.0f;
            nodes[i].StandingWavePhaseRad = 0.0f;
            nodes[i].LinearPistonDispMm = 0.0f;
            nodes[i].Status = nodes[i].TargetDriveWatts * _globalDriveScale > 1.0f
                ? ThermoacousticCryocoolerStatus.Resonating
                : ThermoacousticCryocoolerStatus.Offline;
            _phaseEnergyAccumulatorKj[i] = 0.0f;
            count++;
        }

        return count;
    }

    public bool TryGetNode(uint nodeId, out ThermoacousticCryocoolerNode node)
    {
        ReadOnlySpan<ThermoacousticCryocoolerNode> nodes = _nodes.AsReadOnlySpan();
        for (int i = 0; i < nodes.Length; i++)
        {
            if (nodes[i].NodeId == nodeId)
            {
                node = nodes[i];
                return true;
            }
        }

        node = default;
        return false;
    }

    public int CopyNodesTo(Span<ThermoacousticCryocoolerNode> destination)
    {
        ReadOnlySpan<ThermoacousticCryocoolerNode> nodes = _nodes.AsReadOnlySpan();
        int count = Math.Min(nodes.Length, destination.Length);
        nodes.Slice(0, count).CopyTo(destination);
        return count;
    }

    public ThermoacousticCryocoolerSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    public bool TryGetSnapshot(out ThermoacousticCryocoolerSnapshotFrame frame)
    {
        ThermoacousticCryocoolerSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    public void Reset()
    {
        _nodes.Clear();
        Array.Clear(_phaseEnergyAccumulatorKj, 0, _phaseEnergyAccumulatorKj.Length);
        _nextNodeId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all registered thermoacoustic cryocoolers by one deterministic 60 Hz tick,
    /// coupling with <see cref="UnifiedPotentialField"/>, <see cref="IVoxelVolume"/>, and
    /// <see cref="CausalFluxBus"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public ThermoacousticCryocoolerSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;

        Span<ThermoacousticCryocoolerNode> nodes = _nodes.AsSpan();
        int len = nodes.Length;

        int activeCount = 0;
        int resonatingCount = 0;
        int cryoLockCount = 0;
        int overheatCount = 0;
        int stalledCount = 0;
        int coupledVoxels = 0;
        int frozenVoxels = 0;

        float coldSumK = 0.0f;
        float minColdK = float.MaxValue;
        float hotSumK = 0.0f;
        float totalRottCoolingKw = 0.0f;
        float totalLossesKw = 0.0f;
        float impedanceSum = 0.0f;
        float pressureAmpSumKpa = 0.0f;

        for (int i = 0; i < len; i++)
        {
            ref ThermoacousticCryocoolerNode node = ref nodes[i];
            if (node.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // 1. Voxel & UnifiedPotentialField thermal sampling + phase-change coupling
            SampleAndCoupleVoxelNeighborhood(
                ref node,
                ref _phaseEnergyAccumulatorKj[i],
                microTickIndex,
                voxelVolume,
                unifiedField,
                out float envTempK,
                out float envConductanceWPerK,
                out int voxelsSampled,
                out int newlyFrozen);

            node.AmbientTempK = envTempK;
            coupledVoxels += voxelsSampled;
            frozenVoxels += newlyFrozen;

            // 2. CausalFluxBus sampling (Thermal load + SeismicStrain acoustic detuning)
            float externalThermalFlux = 0.0f;
            float seismicStrainFlux = 0.0f;
            if (fluxBus != null)
            {
                externalThermalFlux = fluxBus.Sample(node.Position, CausalFluxKind.Thermal, microTickIndex);
                seismicStrainFlux = fluxBus.Sample(node.Position, CausalFluxKind.SeismicStrain, microTickIndex);
            }

            float safeThermalLoad = float.IsFinite(externalThermalFlux) && externalThermalFlux > 0.0f
                ? Math.Clamp(externalThermalFlux, 0.0f, 50.0f)
                : 0.0f;
            float safeSeismicStrain = float.IsFinite(seismicStrainFlux) && seismicStrainFlux > 0.0f
                ? Math.Clamp(seismicStrainFlux, 0.0f, 30.0f)
                : 0.0f;

            // 3. Working-gas thermophysical properties & acoustic impedance Z = rho * c / A
            float meanGasTempK = Math.Clamp(0.5f * (node.HotHeatExchangerTempK + node.ColdHeadTempK), MinCryoTempK, 900.0f);
            float rho = ComputeGasDensityKgM3(node.MeanGasPressurePa, meanGasTempK);
            float c = ComputeSpeedOfSoundMps(meanGasTempK);
            float z = ComputeAcousticImpedance(rho, c, node.CrossSectionAreaM2);
            ComputePenetrationDepthsMeters(node.OperatingFrequencyHz, rho, meanGasTempK, out float deltaNu, out float deltaKappa);

            node.GasDensityKgM3 = rho;
            node.SpeedOfSoundMps = c;
            node.AcousticImpedance = z;
            node.ThermalPenetrationMm = deltaKappa * 1000.0f;
            node.ViscousPenetrationMm = deltaNu * 1000.0f;

            // Natural acoustic resonance scales with helium speed of sound and tube length;
            // traveling-wave Stirling loops match quarter/half-wave acoustic compliance around ~60 Hz.
            float modeLengthFactor = node.WaveMode == ThermoacousticWaveMode.TravelingWaveStirling ? 1.60f : 1.95f;
            float nominalResonanceHz = Math.Clamp(c / (modeLengthFactor * node.TubeLengthMeters * 9.10f), MinFrequencyHz, MaxFrequencyHz);
            node.ResonantFrequencyHz = nominalResonanceHz;

            float effectiveTargetDrive = Math.Clamp(node.TargetDriveWatts * _globalDriveScale, MinDriveWatts, MaxDriveWatts);

            // Check stall/overheat recovery or trips
            if (node.Status == ThermoacousticCryocoolerStatus.PulseTubeOverheat)
            {
                node.DrivePowerWatts += (0.0f - node.DrivePowerWatts) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.PressureAmplitudePa *= Math.Clamp(1.0f - (5.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.VelocityAmplitudeMps = node.PressureAmplitudePa / MathF.Max(1.0f, rho * c);
                node.RottCoolingPowerWatts = 0.0f;
                node.ThermalLossWatts = 0.0f;
                node.ViscousLossWatts = 0.0f;
                node.NetCoolingWatts = 0.0f;
                node.CarnotEfficiencyRatio = 0.0f;
                node.LinearPistonDispMm *= Math.Clamp(1.0f - (4.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.AcousticSplDb = 0.0f;

                // Cool hot HX and warm cold head back toward ambient
                node.HotHeatExchangerTempK += (envTempK - node.HotHeatExchangerTempK) * Math.Clamp(0.22f * FixedDeltaTime, 0.0f, 1.0f);
                node.ColdHeadTempK += (envTempK - node.ColdHeadTempK) * Math.Clamp(0.28f * FixedDeltaTime, 0.0f, 1.0f);

                if (unifiedField != null)
                {
                    unifiedField.AddThermalEnthalpy(
                        (int)MathF.Floor(node.Position.X),
                        (int)MathF.Floor(node.Position.Y),
                        (int)MathF.Floor(node.Position.Z),
                        MathF.Max(0.0f, node.HotHeatExchangerTempK - envTempK) * 14.0f * FixedDeltaTime);
                }
            }
            else if (node.Status == ThermoacousticCryocoolerStatus.Stalled)
            {
                node.DrivePowerWatts += (0.0f - node.DrivePowerWatts) * Math.Clamp(5.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.PressureAmplitudePa *= Math.Clamp(1.0f - (6.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.VelocityAmplitudeMps = 0.0f;
                node.RottCoolingPowerWatts = 0.0f;
                node.ThermalLossWatts = 0.0f;
                node.ViscousLossWatts = 0.0f;
                node.NetCoolingWatts = 0.0f;
                node.CarnotEfficiencyRatio = 0.0f;
                node.LinearPistonDispMm *= Math.Clamp(1.0f - (5.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.AcousticSplDb = 0.0f;

                node.HotHeatExchangerTempK += (envTempK - node.HotHeatExchangerTempK) * Math.Clamp(0.35f * FixedDeltaTime, 0.0f, 1.0f);
                node.ColdHeadTempK += (envTempK - node.ColdHeadTempK) * Math.Clamp(0.24f * FixedDeltaTime, 0.0f, 1.0f);
            }
            else if (effectiveTargetDrive <= 1.0f || node.Status == ThermoacousticCryocoolerStatus.Offline)
            {
                node.Status = ThermoacousticCryocoolerStatus.Offline;
                node.DrivePowerWatts += (0.0f - node.DrivePowerWatts) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);
                node.PressureAmplitudePa *= Math.Clamp(1.0f - (4.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.VelocityAmplitudeMps = node.PressureAmplitudePa / MathF.Max(1.0f, rho * c);
                node.RottCoolingPowerWatts = 0.0f;
                node.ThermalLossWatts = 0.0f;
                node.ViscousLossWatts = 0.0f;
                node.NetCoolingWatts = 0.0f;
                node.CarnotEfficiencyRatio = 0.0f;
                node.LinearPistonDispMm *= Math.Clamp(1.0f - (4.0f * FixedDeltaTime), 0.0f, 1.0f);
                node.AcousticSplDb = 0.0f;

                node.HotHeatExchangerTempK += (envTempK - node.HotHeatExchangerTempK) * Math.Clamp(0.30f * FixedDeltaTime, 0.0f, 1.0f);
                node.ColdHeadTempK += (envTempK - node.ColdHeadTempK) * Math.Clamp(0.20f * FixedDeltaTime, 0.0f, 1.0f);
            }
            else
            {
                // 4. Active acoustic resonance & linear-motor piston kinematics
                node.DrivePowerWatts += (effectiveTargetDrive - node.DrivePowerWatts) * Math.Clamp(3.5f * FixedDeltaTime, 0.0f, 1.0f);

                // Resonance quality factor Q ~ 8.5, detuned by frequency mismatch or seismic strain
                float freqRatio = node.OperatingFrequencyHz / MathF.Max(1.0f, node.ResonantFrequencyHz);
                float detune = freqRatio - (1.0f / MathF.Max(0.2f, freqRatio));
                float qFactor = 5.5f;
                float seismicDetune = safeSeismicStrain * 0.14f;
                float resonanceGain = 1.0f / MathF.Sqrt(1.0f + (qFactor * qFactor * detune * detune) + (seismicDetune * seismicDetune));
                float effectiveGain = Math.Clamp(resonanceGain, 0.18f, 1.0f);

                if (safeSeismicStrain >= SeismicStallThreshold && effectiveGain < 0.36f)
                {
                    node.Status = ThermoacousticCryocoolerStatus.Stalled;
                    if (fluxBus != null)
                    {
                        fluxBus.Emit(CausalFluxQuantum.Create(
                            node.Position,
                            6.5f,
                            8.0f,
                            microTickIndex,
                            CausalFluxKind.KineticShockwave,
                            SourcePillarId));
                    }
                }
                else
                {
                    // Acoustic phase angle theta between p1 and u1
                    float targetPhaseRad = node.WaveMode == ThermoacousticWaveMode.TravelingWaveStirling
                        ? 0.14f
                        : 1.02f;
                    node.PhaseAngleRad += (targetPhaseRad - node.PhaseAngleRad) * Math.Clamp(6.0f * FixedDeltaTime, 0.0f, 1.0f);
                    float cosTheta = Math.Clamp(MathF.Cos(node.PhaseAngleRad), 0.10f, 1.0f);

                    // From W_ac = 0.5 * |p1| * |u1| * A * cos(theta) and |u1| = |p1| / (Z * A) => W_ac = 0.5 * p1^2 * cos(theta) / (Z * A^2) * A
                    // Wait: Z = rho * c / A, volumetric flow U1 = u1 * A, W_ac = 0.5 * |p1| * |U1| * cos(theta) = 0.5 * p1^2 * cos(theta) / Z
                    // Therefore |p1| = sqrt(2 * W_ac * Z * effectiveGain / cos(theta)), clamped to 12% drive ratio of P_m
                    float acousticInputWatts = node.DrivePowerWatts * 0.84f * effectiveGain;
                    float rawP1 = MathF.Sqrt(MathF.Max(0.0f, (2.0f * acousticInputWatts * z) / cosTheta));
                    float maxLinearP1 = node.MeanGasPressurePa * 0.14f;
                    node.PressureAmplitudePa = Math.Clamp(rawP1, 0.0f, maxLinearP1);
                    node.VelocityAmplitudeMps = node.PressureAmplitudePa / MathF.Max(1.0f, rho * c);

                    // Acoustic standing-wave oscillation phase & linear-motor piston stroke displacement
                    float angularStep = MathF.Tau * node.OperatingFrequencyHz * FixedDeltaTime;
                    node.StandingWavePhaseRad = WrapAngleRad(node.StandingWavePhaseRad + angularStep);
                    float strokeScaleMm = Math.Clamp((node.DrivePowerWatts / MaxDriveWatts) * 14.0f * effectiveGain, 0.0f, 16.0f);
                    node.LinearPistonDispMm = strokeScaleMm * MathF.Sin(node.StandingWavePhaseRad);

                    float rmsPressurePa = node.PressureAmplitudePa * 0.70710678f;
                    node.AcousticSplDb = rmsPressurePa > 1.0f
                        ? Math.Clamp(20.0f * MathF.Log10(rmsPressurePa / AcousticReferencePressurePa), 0.0f, 210.0f)
                        : 0.0f;

                    // 5. Rott thermoacoustic cooling power & pulse-tube losses
                    float rottQcW = ComputeRottCoolingPowerWatts(
                        node.PressureAmplitudePa,
                        node.VelocityAmplitudeMps,
                        node.CrossSectionAreaM2,
                        node.PhaseAngleRad,
                        node.ColdHeadTempK,
                        node.HotHeatExchangerTempK,
                        node.WaveMode);

                    ComputePulseTubeLossesWatts(
                        node.PressureAmplitudePa,
                        node.VelocityAmplitudeMps,
                        node.OperatingFrequencyHz,
                        node.TubeLengthMeters,
                        node.CrossSectionAreaM2,
                        rho,
                        node.ColdHeadTempK,
                        node.HotHeatExchangerTempK,
                        out float thermalLossW,
                        out float viscousLossW);

                    node.RottCoolingPowerWatts = rottQcW;
                    node.ThermalLossWatts = thermalLossW;
                    node.ViscousLossWatts = viscousLossW;

                    float netCoolingW = rottQcW - thermalLossW - viscousLossW;
                    node.NetCoolingWatts = netCoolingW;

                    // Cold-head thermal balance against vacuum-jacketed ambient/voxel leak and external thermal flux
                    float ambientLeakW = (envConductanceWPerK * MathF.Max(0.0f, envTempK - node.ColdHeadTempK))
                                       + (safeThermalLoad * 6.5f);
                    float coldCapacityJPerK = 12.0f;
                    float coldDeltaK = ((ambientLeakW - netCoolingW) / coldCapacityJPerK) * FixedDeltaTime;
                    node.ColdHeadTempK = Math.Clamp(node.ColdHeadTempK + coldDeltaK, MinCryoTempK, 850.0f);

                    // Hot aftercooler heat-exchanger rejects acoustic drive + pumped heat + losses
                    float hotHeatInW = node.DrivePowerWatts + MathF.Max(0.0f, rottQcW) + viscousLossW + (safeThermalLoad * 24.0f);
                    float hotHxRejectW = (24.0f + (envConductanceWPerK * 140.0f)) * (node.HotHeatExchangerTempK - envTempK);
                    float hotCapacityJPerK = 120.0f;
                    float hotDeltaK = ((hotHeatInW - hotHxRejectW) / hotCapacityJPerK) * FixedDeltaTime;
                    node.HotHeatExchangerTempK = Math.Clamp(node.HotHeatExchangerTempK + hotDeltaK, MinCryoTempK, 850.0f);

                    // Relative Carnot COP ratio
                    float dT = MathF.Max(5.0f, node.HotHeatExchangerTempK - node.ColdHeadTempK);
                    float carnotCop = node.ColdHeadTempK / dT;
                    float actualCop = MathF.Max(0.0f, netCoolingW) / MathF.Max(1.0f, node.DrivePowerWatts);
                    node.CarnotEfficiencyRatio = Math.Clamp(actualCop / MathF.Max(0.05f, carnotCop), 0.0f, 0.85f);

                    // Status transition check
                    if (node.HotHeatExchangerTempK >= PulseTubeOverheatTempK)
                    {
                        node.Status = ThermoacousticCryocoolerStatus.PulseTubeOverheat;
                        if (fluxBus != null)
                        {
                            fluxBus.Emit(CausalFluxQuantum.Create(
                                node.Position,
                                8.0f,
                                9.0f,
                                microTickIndex,
                                CausalFluxKind.Thermal,
                                SourcePillarId));
                        }
                    }
                    else
                    {
                        node.Status = node.ColdHeadTempK <= CryoLockTempK
                            ? ThermoacousticCryocoolerStatus.CryoLock
                            : ThermoacousticCryocoolerStatus.Resonating;

                        if (fluxBus != null && (microTickIndex % 8UL) == 0UL)
                        {
                            if (netCoolingW > 15.0f)
                            {
                                float thermalFluxMag = Math.Clamp((netCoolingW * 0.008f) + (node.IsCryoLocked ? 1.4f : 0.35f), 0.25f, 7.5f);
                                fluxBus.Emit(CausalFluxQuantum.Create(
                                    node.Position,
                                    thermalFluxMag,
                                    6.5f,
                                    microTickIndex,
                                    CausalFluxKind.Thermal,
                                    SourcePillarId));
                            }

                            if (node.PressureAmplitudePa > 25000.0f)
                            {
                                float waveMag = Math.Clamp(node.PressureAmplitudePa / 120000.0f, 0.2f, 4.5f);
                                fluxBus.Emit(CausalFluxQuantum.Create(
                                    node.Position,
                                    waveMag,
                                    5.5f,
                                    microTickIndex,
                                    CausalFluxKind.KineticShockwave,
                                    SourcePillarId));
                            }
                        }
                    }
                }
            }

            // 6. Summary accumulation
            switch (node.Status)
            {
                case ThermoacousticCryocoolerStatus.Resonating: resonatingCount++; break;
                case ThermoacousticCryocoolerStatus.CryoLock: cryoLockCount++; break;
                case ThermoacousticCryocoolerStatus.PulseTubeOverheat: overheatCount++; break;
                case ThermoacousticCryocoolerStatus.Stalled: stalledCount++; break;
            }

            coldSumK += node.ColdHeadTempK;
            if (node.ColdHeadTempK < minColdK) minColdK = node.ColdHeadTempK;
            hotSumK += node.HotHeatExchangerTempK;
            totalRottCoolingKw += MathF.Max(0.0f, node.RottCoolingPowerWatts) * 0.001f;
            totalLossesKw += (node.ThermalLossWatts + node.ViscousLossWatts) * 0.001f;
            impedanceSum += node.AcousticImpedance;
            pressureAmpSumKpa += node.PressureAmplitudePa * 0.001f;
        }

        _latestSnapshot = new ThermoacousticCryocoolerSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveNodeCount = activeCount,
            ResonatingCount = resonatingCount,
            CryoLockCount = cryoLockCount,
            OverheatCount = overheatCount,
            StalledCount = stalledCount,
            MeanColdHeadTempK = activeCount > 0 ? coldSumK / activeCount : AmbientCavernTempK,
            MinColdHeadTempK = activeCount > 0 ? minColdK : AmbientCavernTempK,
            MeanHotHxTempK = activeCount > 0 ? hotSumK / activeCount : AmbientCavernTempK,
            TotalRottCoolingKw = totalRottCoolingKw,
            TotalLossesKw = totalLossesKw,
            MeanAcousticImpedance = activeCount > 0 ? impedanceSum / activeCount : 0.0f,
            MeanPressureAmplitudeKpa = activeCount > 0 ? pressureAmpSumKpa / activeCount : 0.0f,
            CoupledVoxelsStepped = coupledVoxels,
            VoxelsFrozenCount = frozenVoxels
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        ThermoacousticCryocoolerSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.NodeCount = CopyNodesTo(next.Nodes);
        next.GlobalDriveScale = _globalDriveScale;
        next.DefaultWaveMode = _defaultWaveMode;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<ThermoacousticCryocoolerNode> nodes, uint nodeId)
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
    private static float WrapAngleRad(float angle)
    {
        float twoPi = MathF.Tau;
        float wrapped = angle % twoPi;
        return wrapped < 0.0f ? wrapped + twoPi : wrapped;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleAndCoupleVoxelNeighborhood(
        ref ThermoacousticCryocoolerNode node,
        ref float phaseEnergyAccumulatorKj,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float envTempK,
        out float envConductanceWPerK,
        out int voxelsSampled,
        out int newlyFrozen)
    {
        newlyFrozen = 0;
        if (voxelVolume == null && unifiedField == null)
        {
            envTempK = AmbientCavernTempK;
            envConductanceWPerK = 0.045f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(node.Position.X);
        int cy = (int)MathF.Floor(node.Position.Y);
        int cz = (int)MathF.Floor(node.Position.Z);

        int count = 0;
        int waterCount = 0;
        int magmaCount = 0;
        int iceCount = 0;
        int solidCount = 0;
        float tempSumK = 0.0f;

        bool canCoolEnvironment = node.Status != ThermoacousticCryocoolerStatus.Offline &&
                                  node.Status != ThermoacousticCryocoolerStatus.PulseTubeOverheat &&
                                  node.Status != ThermoacousticCryocoolerStatus.Stalled &&
                                  node.ColdHeadTempK < 270.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    if (unifiedField != null)
                    {
                        bool inField = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState uCell);
                        if ((!inField || (uCell.Flags & (ushort)UnifiedCellFlags.InitializedFromVoxel) == 0) && voxelVolume != null)
                        {
                            Voxel vSeed = voxelVolume.GetVoxel(vx, vy, vz);
                            uCell = SeedUnifiedCellFromVoxel(in uCell, in vSeed, inField);
                            unifiedField.SetCell(vx, vy, vz, in uCell);
                        }
                        else if (!inField)
                        {
                            uCell = UnifiedCellState.CreateDefault();
                        }

                        count++;
                        float vTempK = uCell.TemperatureKelvin > 0.0f ? uCell.TemperatureKelvin : AmbientCavernTempK;
                        tempSumK += vTempK;

                        MaterialId mat = (MaterialId)uCell.MaterialIdRaw;
                        if (mat == MaterialId.LiquidWater || (mat == MaterialId.None && uCell.WaterMassKg > 1.0f))
                        {
                            waterCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdHeadTempK);
                                float extractedKj = deltaT * 0.18f * FixedDeltaTime;
                                phaseEnergyAccumulatorKj += extractedKj;

                                if (extractedKj > 0.0f)
                                {
                                    unifiedField.AddThermalEnthalpy(vx, vy, vz, -extractedKj * 1000.0f);
                                }

                                bool hasLatest = unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cooledCell);
                                float updatedTempK = hasLatest ? cooledCell.TemperatureKelvin : vTempK;

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (updatedTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.15f))
                                {
                                    if (!hasLatest) cooledCell = uCell;
                                    float iceTempK = Math.Clamp(MathF.Min(271.0f, MathF.Max(180.0f, node.ColdHeadTempK + 40.0f)), 180.0f, 272.0f);
                                    float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, cooledCell.WaterMassKg) * 4184.0f);
                                    cooledCell.MaterialIdRaw = (ushort)MaterialId.SolidIce;
                                    cooledCell.Flags = (ushort)((cooledCell.Flags | (ushort)UnifiedCellFlags.Solid | (ushort)UnifiedCellFlags.Active | (ushort)UnifiedCellFlags.InitializedFromVoxel) & ~(ushort)UnifiedCellFlags.Fluid);
                                    cooledCell.ThermalConductivityWmk = 2.22f;
                                    cooledCell.TemperatureKelvin = iceTempK;
                                    cooledCell.ThermalEnthalpyJ = (iceTempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
                                    if (unifiedField.SetCell(vx, vy, vz, in cooledCell))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.15f);
                                    }
                                }
                            }
                        }
                        else if (mat == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdHeadTempK);
                                float extractedJ = Math.Clamp(deltaT * 0.45f, 0.0f, 12000.0f);
                                if (extractedJ > 0.0f)
                                {
                                    unifiedField.AddThermalEnthalpy(vx, vy, vz, -extractedJ);
                                }

                                if (unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState cooledMagma) &&
                                    cooledMagma.TemperatureKelvin <= 1020.0f)
                                {
                                    cooledMagma.MaterialIdRaw = (ushort)MaterialId.RockObsidian;
                                    cooledMagma.Flags = (ushort)((cooledMagma.Flags | (ushort)UnifiedCellFlags.Solid | (ushort)UnifiedCellFlags.Active | (ushort)UnifiedCellFlags.InitializedFromVoxel) & ~(ushort)UnifiedCellFlags.Fluid);
                                    cooledMagma.ThermalConductivityWmk = 1.3f;
                                    unifiedField.SetCell(vx, vy, vz, in cooledMagma);
                                }
                            }
                        }
                        else if (mat == MaterialId.SolidIce || mat == MaterialId.SolidSnow)
                        {
                            iceCount++;
                        }
                        else if (uCell.IsSolid)
                        {
                            solidCount++;
                            if (canCoolEnvironment && MathF.Abs(vTempK - node.ColdHeadTempK) > 0.5f)
                            {
                                float rockTransferJ = (node.ColdHeadTempK - vTempK) * 12.0f * FixedDeltaTime;
                                unifiedField.AddThermalEnthalpy(vx, vy, vz, rockTransferJ);
                            }
                        }
                    }
                    else if (voxelVolume != null)
                    {
                        Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                        count++;
                        float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                        tempSumK += vTempK;

                        if (v.Material == MaterialId.LiquidWater)
                        {
                            waterCount++;
                            if (canCoolEnvironment)
                            {
                                float deltaT = MathF.Max(0.0f, vTempK - node.ColdHeadTempK);
                                phaseEnergyAccumulatorKj += deltaT * 0.18f * FixedDeltaTime;

                                if (vTempK > 273.15f && (microTickIndex % 6UL) == 0UL)
                                {
                                    ushort cooledK = (ushort)Math.Clamp((int)MathF.Floor(vTempK - MathF.Max(1.0f, deltaT * 0.08f)), 220, 373);
                                    if (cooledK < v.TemperatureK)
                                    {
                                        UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                            voxelVolume, vx, vy, vz,
                                            new Voxel(v.Material, cooledK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders),
                                            unifiedField);
                                    }
                                }

                                if (newlyFrozen < MaxPhaseTransitionsPerNodePerTick &&
                                    (vTempK <= 273.15f || phaseEnergyAccumulatorKj >= 1.15f))
                                {
                                    ushort iceTempK = (ushort)Math.Clamp((int)MathF.Round(MathF.Min(271.0f, MathF.Max(180.0f, node.ColdHeadTempK + 40.0f))), 180, 272);
                                    if (UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        Voxel.CreateSolid(MaterialId.SolidIce, iceTempK),
                                        unifiedField))
                                    {
                                        newlyFrozen++;
                                        phaseEnergyAccumulatorKj = MathF.Max(0.0f, phaseEnergyAccumulatorKj - 1.15f);
                                    }
                                }
                            }
                        }
                        else if (v.Material == MaterialId.LiquidMagma)
                        {
                            magmaCount++;
                            if (canCoolEnvironment && (microTickIndex % 12UL) == 0UL)
                            {
                                ushort cooledMagmaK = (ushort)Math.Clamp(v.TemperatureK - 5, 950, 1800);
                                if (cooledMagmaK <= 1020)
                                {
                                    UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        Voxel.CreateSolid(MaterialId.RockObsidian, cooledMagmaK),
                                        unifiedField);
                                }
                                else if (cooledMagmaK < v.TemperatureK)
                                {
                                    UnifiedPotentialField.CommitConservativeVoxelPhaseChange(
                                        voxelVolume, vx, vy, vz,
                                        new Voxel(v.Material, cooledMagmaK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders),
                                        unifiedField);
                                }
                            }
                        }
                        else if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow)
                        {
                            iceCount++;
                        }
                        else if (v.IsSolid)
                        {
                            solidCount++;
                        }
                    }
                }
            }
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        envConductanceWPerK = 0.032f
            + (waterCount * 0.014f)
            + (magmaCount * 0.055f)
            + (iceCount * 0.006f)
            + (solidCount * 0.004f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static UnifiedCellState SeedUnifiedCellFromVoxel(in UnifiedCellState existing, in Voxel v, bool hadCell)
    {
        UnifiedCellState uCell = hadCell ? existing : UnifiedCellState.CreateDefault();
        uCell.MaterialIdRaw = (ushort)v.Material;
        uCell.Flags |= (ushort)(UnifiedCellFlags.Active | UnifiedCellFlags.InitializedFromVoxel);
        if (v.IsSolid) uCell.Flags |= (ushort)UnifiedCellFlags.Solid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Solid;

        if (v.IsFluid) uCell.Flags |= (ushort)UnifiedCellFlags.Fluid;
        else uCell.Flags &= (ushort)~UnifiedCellFlags.Fluid;

        if (v.Material == MaterialId.LiquidWater && uCell.WaterMassKg <= 0.0f)
        {
            uCell.WaterMassKg = MathF.Max(1.0f, v.FluidSlider * 1000.0f);
            uCell.HydrostaticHeadMeters = uCell.WaterMassKg / 1000.0f;
        }

        uCell.SubstrateMoisture01 = Math.Clamp(v.Sliders.MoistureSlider, 0.0f, 1.0f);
        RawMaterialProperties matProps = MaterialRegistry.GetProperties(v.Material);
        uCell.ThermalConductivityWmk = v.IsFluid
            ? 0.6f
            : (v.IsSolid
                ? (matProps.Category == MaterialCategory.Liquid || (matProps.BreakShape == SingleVoxelBreakShape.IceShard && matProps.SolidDensity >= 700.0f) ? 2.22f : 2.5f)
                : 0.8f);

        float tempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
        float cap = UnifiedCellState.DefaultThermalCapacityJPerK + (MathF.Max(0.0f, uCell.WaterMassKg) * 4184.0f);
        uCell.TemperatureKelvin = tempK;
        uCell.ThermalEnthalpyJ = (tempK - UnifiedCellState.DefaultTemperatureKelvin) * cap;
        return uCell;
    }
}
