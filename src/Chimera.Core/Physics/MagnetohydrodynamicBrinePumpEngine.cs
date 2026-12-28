using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Operational and fault state of a <see cref="MagnetohydrodynamicPumpNode"/>.
/// Backed by <see cref="byte"/> for strict blittable unmanaged struct layout.
/// </summary>
public enum MagnetohydrodynamicPumpStatus : byte
{
    Idle = 0,
    Pumping = 1,
    GasBleedWarning = 2,
    CavitationOrDry = 3,
    ThermalOverload = 4,
    Purged = 5
}

/// <summary>
/// Unmanaged magnetohydrodynamic (MHD) brine pump unit state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MagnetohydrodynamicBrinePumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetohydrodynamicPumpNode
{
    public uint PumpId;
    public Vector3 Position;
    public Vector3 FlowDirection;
    public float CoilMagneticFieldT;
    public float AppliedCurrentDensityAm2;
    public float EffectiveCurrentDensityAm2;
    public float SalinityMassFraction;
    public float BrineTempK;
    public float ElectricalConductivitySm;
    public float HartmannNumber;
    public float StuartNumber;
    public float LorentzThrustN;
    public float PressureHeadKpa;
    public float FlowVelocityMps;
    public float MassFlowKgPerSec;
    public float JouleHeatingKw;
    public float ElectrolysisGasMolPerSec;
    public float GasPocketFraction01;
    public float TotalGasBledMol;
    public float DuctCrossSectionAreaM2;
    public float DuctLengthM;
    public MagnetohydrodynamicPumpStatus Status;
    public byte IsEnergized;
    public byte AutoBleedEnabled;
    public byte IsActive;

    /// <summary>Brine temperature converted to Celsius.</summary>
    public readonly float BrineTempC => SimulationConstants.KelvinToCelsius(BrineTempK);

    /// <summary>True when the pump is faulted by thermal overload or unbled electrolysis gas lock.</summary>
    public readonly bool IsFaulted =>
        Status == MagnetohydrodynamicPumpStatus.ThermalOverload ||
        Status == MagnetohydrodynamicPumpStatus.GasBleedWarning;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MagnetohydrodynamicBrinePumpEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagnetohydrodynamicPumpSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActivePumpCount;
    public int PumpingCount;
    public int GasWarningCount;
    public int ThermalOverloadCount;
    public float TotalMassFlowKgPerSec;
    public float MeanPressureHeadKpa;
    public float MaxPressureHeadKpa;
    public float MeanConductivitySm;
    public float MaxHartmannNumber;
    public float MeanStuartNumber;
    public float TotalJouleHeatingKw;
    public float TotalElectrolysisGasMolPerSec;
    public float TotalGasBledMol;
    public float MeanBrineTempK;
    public int CoupledVoxelsStepped;
    public int HydrologyCellsPumped;
}

/// <summary>
/// Preallocated reference-type packet exchanged through <see cref="DoubleBufferedSnapshot{T}"/>
/// without steady-state heap allocations.
/// </summary>
public sealed class MagnetohydrodynamicPumpSnapshotBuffer
{
    public MagnetohydrodynamicPumpSnapshotFrame Summary;
    public readonly MagnetohydrodynamicPumpNode[] Nodes = new MagnetohydrodynamicPumpNode[MagnetohydrodynamicBrinePumpEngine.MaxPumps];
    public int PumpCount;
    public float GlobalFieldScale;
    public float GlobalCurrentScale;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz deterministic magnetohydrodynamic (MHD) brine pump simulation engine.
/// Models silent no-moving-parts Lorentz force (<c>J x B</c>) brine propulsion, salinity- and
/// temperature-dependent saline electrical conductivity (<c>sigma(S, T)</c>), Faraday back-EMF drag,
/// Hartmann (<c>Ha</c>) and Stuart (<c>N</c>) MHD pressure head scaling, Ohmic Joule heating,
/// Faradaic chlorine/hydrogen (<c>Cl2/H2</c>) electrolysis gas bleed, bidirectional
/// <see cref="IVoxelVolume"/> / <see cref="DfPressurizedHydrologyEngine"/> fluid pumping,
/// and <see cref="CausalFluxBus"/> cross-pillar pressure/thermal flux coupling.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class MagnetohydrodynamicBrinePumpEngine
{
    public const int MaxPumps = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultMagneticFieldT = 6.5f;
    public const float MinMagneticFieldT = 0.0f;
    public const float MaxMagneticFieldT = 18.0f;
    public const float DefaultCurrentDensityAm2 = 3200.0f;
    public const float MinCurrentDensityAm2 = 0.0f;
    public const float MaxCurrentDensityAm2 = 25000.0f;
    public const float DefaultSalinityMassFraction = 0.18f;
    public const float MaxSalinityMassFraction = 0.30f;
    public const float DefaultDuctAreaM2 = 0.16f;
    public const float DefaultDuctLengthM = 1.60f;
    public const float ThermalOverloadTempK = 383.15f; // 110 C boiling/coil quench trip
    public const float GasBleedWarningThreshold01 = 0.65f;
    public const float AutoBleedTriggerFraction01 = 0.40f;

    private const float AmbientCavernTempK = 293.15f;
    private const float BrineSpecificHeatKjKgK = 3.35f;
    private const float FaradayConstantCPerMol = 96485.332f;
    private const float MinConductivityForPumpSm = 0.15f;
    private const int SampleRadiusVoxels = 1;
    private const byte SourcePillarId = 12;

    private readonly ContiguousBuffer<MagnetohydrodynamicPumpNode> _pumps;
    private readonly float[] _thermalPhaseAccumKj;
    private readonly float[] _voxelTransferAccum;
    private readonly MagnetohydrodynamicPumpSnapshotBuffer[] _snapshotBuffers = { new(), new() };
    private readonly DoubleBufferedSnapshot<MagnetohydrodynamicPumpSnapshotBuffer> _snapshotBuffer;
    private int _snapshotBufferIdx;

    private float _globalFieldScale;
    private float _globalCurrentScale;
    private uint _nextPumpId;
    private MagnetohydrodynamicPumpSnapshotFrame _latestSnapshot;
    private CausalFluxBus? _fluxBus;

    public MagnetohydrodynamicBrinePumpEngine()
    {
        _pumps = new ContiguousBuffer<MagnetohydrodynamicPumpNode>(MaxPumps);
        _thermalPhaseAccumKj = new float[MaxPumps];
        _voxelTransferAccum = new float[MaxPumps];

        _globalFieldScale = 1.0f;
        _globalCurrentScale = 1.0f;
        _nextPumpId = 1u;

        _snapshotBufferIdx = 0;
        _snapshotBuffers[0].Initialized = true;
        _snapshotBuffers[0].GlobalFieldScale = _globalFieldScale;
        _snapshotBuffers[0].GlobalCurrentScale = _globalCurrentScale;
        _snapshotBuffer = new DoubleBufferedSnapshot<MagnetohydrodynamicPumpSnapshotBuffer>(_snapshotBuffers[0]);
    }

    public int PumpCount => _pumps.Count;
    public float GlobalFieldScale => _globalFieldScale;
    public float GlobalCurrentScale => _globalCurrentScale;
    public MagnetohydrodynamicPumpSnapshotFrame LatestSnapshot => _latestSnapshot;
    public DoubleBufferedSnapshot<MagnetohydrodynamicPumpSnapshotBuffer> SnapshotBuffer => _snapshotBuffer;
    public ReadOnlySpan<MagnetohydrodynamicPumpNode> Pumps => _pumps.AsReadOnlySpan();

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar hydrology and thermal coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? fluxBus)
    {
        _fluxBus = fluxBus;
    }

    /// <summary>
    /// Computes saline electrical conductivity <c>sigma(S, T)</c> in Siemens per meter (S/m).
    /// Models NaCl brine dissociation up to the ~0.26 ion-pairing peak and positive electrolyte
    /// ion-mobility temperature dependence, dropping sharply if brine freezes below 268 K.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeSalineConductivitySm(float salinityMassFraction, float tempK)
    {
        float s = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;

        float t = float.IsFinite(tempK)
            ? Math.Clamp(tempK, 200.0f, 1400.0f)
            : AmbientCavernTempK;

        if (s <= 1e-5f)
        {
            return 0.005f;
        }

        // Empirical NaCl aqueous conductivity curve at 298.15 K:
        // Seawater (0.035) ~ 5.3 S/m; 18% brine ~ 21.5 S/m; 25% saturated brine ~ 24.8 S/m.
        float sRatio = s / 0.26f;
        float baseConductivity25C = 25.0f * ((1.72f * sRatio) - (0.72f * sRatio * sRatio));
        baseConductivity25C = MathF.Max(0.005f, baseConductivity25C);

        float tempFactor = 1.0f + (0.021f * (t - 298.15f));
        tempFactor = Math.Clamp(tempFactor, 0.22f, 3.4f);

        // Frozen crystal lattice suppresses ionic mobility
        if (t < 268.0f)
        {
            float freezeScale = Math.Clamp((t - 245.0f) / 23.0f, 0.02f, 1.0f);
            tempFactor *= freezeScale;
        }

        return MathF.Max(0.005f, baseConductivity25C * tempFactor);
    }

    /// <summary>
    /// Computes brine mass density in kg/m^3 as a function of salinity mass fraction.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeBrineDensityKgM3(float salinityMassFraction)
    {
        float s = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;
        return 1000.0f + (750.0f * s);
    }

    /// <summary>
    /// Computes brine dynamic viscosity in Pa*s as a function of salinity and temperature.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeDynamicViscosityPaS(float salinityMassFraction, float tempK)
    {
        float s = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;
        float t = float.IsFinite(tempK)
            ? Math.Clamp(tempK, 220.0f, 1400.0f)
            : AmbientCavernTempK;

        float coldDelta = MathF.Max(0.0f, 293.15f - t);
        float hotDelta = MathF.Max(0.0f, t - 293.15f);
        float tempExp = MathF.Exp((0.020f * coldDelta) - (0.007f * hotDelta));
        float mu = 0.001002f * tempExp * (1.0f + (1.85f * s));
        return Math.Clamp(mu, 0.0002f, 0.05f);
    }

    /// <summary>
    /// Computes the Lorentz body-force thrust vector <c>J x B * V_duct</c> along a normalized
    /// <paramref name="flowDirection"/> given orthogonal transverse current density and magnetic field.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeLorentzThrustVector(
        Vector3 flowDirection,
        float effectiveCurrentDensityAm2,
        float magneticFieldT,
        float ductVolumeM3)
    {
        if (!float.IsFinite(effectiveCurrentDensityAm2) ||
            !float.IsFinite(magneticFieldT) ||
            !float.IsFinite(ductVolumeM3) ||
            ductVolumeM3 <= 0.0f)
        {
            return Vector3.Zero;
        }

        Vector3 dir = NormalizeSafe(flowDirection, Vector3.UnitX);
        // Choose orthogonal basis (J_dir, B_dir) such that J_dir x B_dir == dir
        Vector3 refUp = MathF.Abs(dir.Y) < 0.92f ? Vector3.UnitY : Vector3.UnitZ;
        Vector3 jDir = Vector3.Normalize(Vector3.Cross(refUp, dir));
        Vector3 bDir = Vector3.Normalize(Vector3.Cross(dir, jDir));

        Vector3 jVec = jDir * effectiveCurrentDensityAm2;
        Vector3 bVec = bDir * magneticFieldT;
        return Vector3.Cross(jVec, bVec) * ductVolumeM3;
    }

    /// <summary>
    /// Registers an MHD brine pump at <paramref name="position"/> propelling fluid along <paramref name="flowDirection"/>.
    /// Returns the assigned 1-based <c>PumpId</c>, or <c>0</c> if <see cref="MaxPumps"/> is reached.
    /// </summary>
    public uint RegisterPump(
        Vector3 position,
        Vector3 flowDirection,
        float magneticFieldT = DefaultMagneticFieldT,
        float currentDensityAm2 = DefaultCurrentDensityAm2,
        float salinityMassFraction = DefaultSalinityMassFraction,
        float initialTempK = AmbientCavernTempK,
        float ductAreaM2 = DefaultDuctAreaM2,
        float ductLengthM = DefaultDuctLengthM,
        bool autoBleedEnabled = true)
    {
        if (_pumps.Count >= MaxPumps)
        {
            return 0u;
        }

        Vector3 safePos = SanitizeVector3(position, Vector3.Zero);
        Vector3 safeDir = NormalizeSafe(flowDirection, Vector3.UnitX);

        float safeField = float.IsFinite(magneticFieldT)
            ? Math.Clamp(magneticFieldT, MinMagneticFieldT, MaxMagneticFieldT)
            : DefaultMagneticFieldT;

        float safeCurrent = float.IsFinite(currentDensityAm2)
            ? Math.Clamp(currentDensityAm2, MinCurrentDensityAm2, MaxCurrentDensityAm2)
            : DefaultCurrentDensityAm2;

        float safeSalinity = float.IsFinite(salinityMassFraction)
            ? Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction)
            : DefaultSalinityMassFraction;

        float safeTempK = float.IsFinite(initialTempK)
            ? Math.Clamp(initialTempK, 220.0f, 1200.0f)
            : AmbientCavernTempK;

        float safeArea = float.IsFinite(ductAreaM2)
            ? Math.Clamp(ductAreaM2, 0.02f, 2.0f)
            : DefaultDuctAreaM2;

        float safeLen = float.IsFinite(ductLengthM)
            ? Math.Clamp(ductLengthM, 0.35f, 8.0f)
            : DefaultDuctLengthM;

        uint id = _nextPumpId++;
        int slot = _pumps.Count;
        _thermalPhaseAccumKj[slot] = 0.0f;
        _voxelTransferAccum[slot] = 0.0f;

        float conductivity = ComputeSalineConductivitySm(safeSalinity, safeTempK);

        _pumps.Add(new MagnetohydrodynamicPumpNode
        {
            PumpId = id,
            Position = safePos,
            FlowDirection = safeDir,
            CoilMagneticFieldT = safeField,
            AppliedCurrentDensityAm2 = safeCurrent,
            EffectiveCurrentDensityAm2 = 0.0f,
            SalinityMassFraction = safeSalinity,
            BrineTempK = safeTempK,
            ElectricalConductivitySm = conductivity,
            HartmannNumber = 0.0f,
            StuartNumber = 0.0f,
            LorentzThrustN = 0.0f,
            PressureHeadKpa = 0.0f,
            FlowVelocityMps = 0.0f,
            MassFlowKgPerSec = 0.0f,
            JouleHeatingKw = 0.0f,
            ElectrolysisGasMolPerSec = 0.0f,
            GasPocketFraction01 = 0.0f,
            TotalGasBledMol = 0.0f,
            DuctCrossSectionAreaM2 = safeArea,
            DuctLengthM = safeLen,
            Status = MagnetohydrodynamicPumpStatus.Idle,
            IsEnergized = 1,
            AutoBleedEnabled = autoBleedEnabled ? (byte)1 : (byte)0,
            IsActive = 1
        });

        return id;
    }

    public bool SetPumpFieldT(uint pumpId, float magneticFieldT)
    {
        if (!float.IsFinite(magneticFieldT))
        {
            return false;
        }

        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        pumps[idx].CoilMagneticFieldT = Math.Clamp(magneticFieldT, MinMagneticFieldT, MaxMagneticFieldT);
        return true;
    }

    public int SetAllPumpsFieldT(float magneticFieldT)
    {
        if (!float.IsFinite(magneticFieldT))
        {
            return 0;
        }

        float clamped = Math.Clamp(magneticFieldT, MinMagneticFieldT, MaxMagneticFieldT);
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int updated = 0;
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].IsActive == 0) continue;
            pumps[i].CoilMagneticFieldT = clamped;
            updated++;
        }
        return updated;
    }

    public bool SetPumpCurrentDensityAm2(uint pumpId, float currentDensityAm2)
    {
        if (!float.IsFinite(currentDensityAm2))
        {
            return false;
        }

        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        pumps[idx].AppliedCurrentDensityAm2 = Math.Clamp(currentDensityAm2, MinCurrentDensityAm2, MaxCurrentDensityAm2);
        return true;
    }

    public int SetAllPumpsCurrentDensityAm2(float currentDensityAm2)
    {
        if (!float.IsFinite(currentDensityAm2))
        {
            return 0;
        }

        float clamped = Math.Clamp(currentDensityAm2, MinCurrentDensityAm2, MaxCurrentDensityAm2);
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int updated = 0;
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].IsActive == 0) continue;
            pumps[i].AppliedCurrentDensityAm2 = clamped;
            updated++;
        }
        return updated;
    }

    public bool SetPumpSalinity(uint pumpId, float salinityMassFraction)
    {
        if (!float.IsFinite(salinityMassFraction))
        {
            return false;
        }

        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        pumps[idx].SalinityMassFraction = Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction);
        return true;
    }

    public int SetAllPumpsSalinity(float salinityMassFraction)
    {
        if (!float.IsFinite(salinityMassFraction))
        {
            return 0;
        }

        float clamped = Math.Clamp(salinityMassFraction, 0.0f, MaxSalinityMassFraction);
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int updated = 0;
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].IsActive == 0) continue;
            pumps[i].SalinityMassFraction = clamped;
            updated++;
        }
        return updated;
    }

    public bool SetPumpEnergized(uint pumpId, bool energized)
    {
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        pumps[idx].IsEnergized = energized ? (byte)1 : (byte)0;
        return true;
    }

    public bool SetPumpAutoBleed(uint pumpId, bool autoBleedEnabled)
    {
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        pumps[idx].AutoBleedEnabled = autoBleedEnabled ? (byte)1 : (byte)0;
        return true;
    }

    public void SetGlobalScales(float fieldScale, float currentScale)
    {
        if (float.IsFinite(fieldScale))
        {
            _globalFieldScale = Math.Clamp(fieldScale, 0.0f, 2.5f);
        }

        if (float.IsFinite(currentScale))
        {
            _globalCurrentScale = Math.Clamp(currentScale, 0.0f, 2.5f);
        }
    }

    /// <summary>
    /// Vents accumulated <c>Cl2/H2</c> electrolysis gas from <paramref name="pumpId"/> and clears thermal trip locks
    /// once brine cools below overload threshold.
    /// </summary>
    public bool BleedGasAndResetFault(uint pumpId)
    {
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int idx = FindIndexById(pumps, pumpId);
        if (idx < 0)
        {
            return false;
        }

        ref MagnetohydrodynamicPumpNode pump = ref pumps[idx];
        float trappedMol = pump.GasPocketFraction01 * 1.25f;
        pump.TotalGasBledMol += trappedMol;
        pump.GasPocketFraction01 = 0.0f;
        if (pump.BrineTempK >= ThermalOverloadTempK - 2.0f)
        {
            pump.BrineTempK = AmbientCavernTempK + 25.0f;
        }
        pump.Status = MagnetohydrodynamicPumpStatus.Purged;
        pump.IsEnergized = 1;
        return true;
    }

    /// <summary>
    /// Vents accumulated <c>Cl2/H2</c> gas and clears fault locks across all active MHD brine pumps.
    /// </summary>
    public int BleedAllGasAndResetFaults()
    {
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int count = 0;
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].IsActive == 0)
            {
                continue;
            }

            if (pumps[i].GasPocketFraction01 > 0.02f || pumps[i].IsFaulted)
            {
                BleedGasAndResetFault(pumps[i].PumpId);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Looks up a pump node by <paramref name="pumpId"/> without heap allocations.
    /// </summary>
    public bool TryGetPump(uint pumpId, out MagnetohydrodynamicPumpNode pump)
    {
        ReadOnlySpan<MagnetohydrodynamicPumpNode> pumps = _pumps.AsReadOnlySpan();
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].PumpId == pumpId)
            {
                pump = pumps[i];
                return true;
            }
        }

        pump = default;
        return false;
    }

    /// <summary>
    /// Copies active pump nodes into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyPumpsTo(Span<MagnetohydrodynamicPumpNode> destination)
    {
        ReadOnlySpan<MagnetohydrodynamicPumpNode> pumps = _pumps.AsReadOnlySpan();
        int count = Math.Min(pumps.Length, destination.Length);
        pumps.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Reads the latest published <see cref="MagnetohydrodynamicPumpSnapshotFrame"/> lock-free via <see cref="DoubleBufferedSnapshot{T}"/>.
    /// </summary>
    public MagnetohydrodynamicPumpSnapshotFrame ReadSnapshot() => _snapshotBuffer.Current.Summary;

    /// <summary>
    /// Attempts to read the latest published <see cref="MagnetohydrodynamicPumpSnapshotFrame"/> lock-free.
    /// </summary>
    public bool TryGetSnapshot(out MagnetohydrodynamicPumpSnapshotFrame frame)
    {
        MagnetohydrodynamicPumpSnapshotBuffer current = _snapshotBuffer.Current;
        frame = current.Summary;
        return current.Initialized;
    }

    /// <summary>
    /// Clears all registered pumps and telemetry without freeing preallocated buffers.
    /// </summary>
    public void Reset()
    {
        _pumps.Clear();
        Array.Clear(_thermalPhaseAccumKj, 0, _thermalPhaseAccumKj.Length);
        Array.Clear(_voxelTransferAccum, 0, _voxelTransferAccum.Length);

        _nextPumpId = 1u;
        _latestSnapshot = default;
        PublishSnapshotLocked();
    }

    /// <summary>
    /// Advances all registered MHD brine pumps by one deterministic 60 Hz micro-tick, coupling
    /// Lorentz pumping, Joule heating, and electrolysis off-gas with <paramref name="voxelVolume"/>,
    /// <paramref name="pressurizedHydrology"/>, and <paramref name="fluxBus"/>, and publishing an atomic
    /// <see cref="DoubleBufferedSnapshot{T}"/>. Zero steady-state heap allocations.
    /// </summary>
    public MagnetohydrodynamicPumpSnapshotFrame Step(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        DfPressurizedHydrologyEngine? pressurizedHydrology = null,
        int hydrologyOffsetX = 0,
        int hydrologyOffsetY = 0,
        int hydrologyOffsetZ = 0)
    {
        fluxBus ??= _fluxBus;
        Span<MagnetohydrodynamicPumpNode> pumps = _pumps.AsSpan();
        int len = pumps.Length;

        int activeCount = 0;
        int pumpingCount = 0;
        int gasWarningCount = 0;
        int thermalOverloadCount = 0;
        int coupledVoxels = 0;
        int hydrologyCellsPumped = 0;

        float totalMassFlow = 0.0f;
        float sumPressureHeadKpa = 0.0f;
        float maxPressureHeadKpa = 0.0f;
        float sumConductivitySm = 0.0f;
        float maxHartmann = 0.0f;
        float sumStuart = 0.0f;
        float totalJouleKw = 0.0f;
        float totalGasRate = 0.0f;
        float totalGasBled = 0.0f;
        float sumTempK = 0.0f;

        for (int i = 0; i < len; i++)
        {
            ref MagnetohydrodynamicPumpNode pump = ref pumps[i];
            if (pump.IsActive == 0)
            {
                continue;
            }

            activeCount++;

            // Sanitize direction & geometry invariants
            pump.FlowDirection = NormalizeSafe(pump.FlowDirection, Vector3.UnitX);
            pump.DuctCrossSectionAreaM2 = Math.Clamp(pump.DuctCrossSectionAreaM2, 0.02f, 2.0f);
            pump.DuctLengthM = Math.Clamp(pump.DuctLengthM, 0.35f, 8.0f);

            // 1. Sample surrounding voxel environment (salinity leaching, ambient temp, water/ice/magma)
            SampleVoxelEnvironment(
                ref pump,
                ref _thermalPhaseAccumKj[i],
                microTickIndex,
                voxelVolume,
                out float envTempK,
                out float envHeatConductanceKwPerK,
                out int waterNeighbors,
                out int voxelsSampled);
            coupledVoxels += voxelsSampled;

            // 2. Sample CausalFluxBus external thermal & hydrology pressure loads
            float externalThermalFlux = 0.0f;
            float externalHydroFlux = 0.0f;
            if (fluxBus != null)
            {
                externalThermalFlux = fluxBus.Sample(pump.Position, CausalFluxKind.Thermal, microTickIndex);
                externalHydroFlux = fluxBus.Sample(pump.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (!float.IsFinite(externalThermalFlux)) externalThermalFlux = 0.0f;
                if (!float.IsFinite(externalHydroFlux)) externalHydroFlux = 0.0f;
            }

            // 3. Sample DfPressurizedHydrologyEngine intake & discharge backpressure if available
            float hydroBackpressureKpa = 0.0f;
            float hydroIntakeHeadKpa = 0.0f;
            bool hasHydroCoupling = SampleHydrologyCells(
                in pump,
                pressurizedHydrology,
                hydrologyOffsetX,
                hydrologyOffsetY,
                hydrologyOffsetZ,
                out hydroIntakeHeadKpa,
                out hydroBackpressureKpa);

            // 4. Thermophysical & magnetohydrodynamic fluid properties
            float densityKgM3 = ComputeBrineDensityKgM3(pump.SalinityMassFraction);
            float viscosityPaS = ComputeDynamicViscosityPaS(pump.SalinityMassFraction, pump.BrineTempK);
            float conductivitySm = ComputeSalineConductivitySm(pump.SalinityMassFraction, pump.BrineTempK);
            pump.ElectricalConductivitySm = conductivitySm;

            float bFieldT = Math.Clamp(pump.CoilMagneticFieldT * _globalFieldScale, MinMagneticFieldT, MaxMagneticFieldT * 2.0f);
            float appliedJ0 = pump.IsEnergized != 0
                ? Math.Clamp(pump.AppliedCurrentDensityAm2 * _globalCurrentScale, 0.0f, MaxCurrentDensityAm2 * 2.0f)
                : 0.0f;

            // Thermal overload trip check (coil quench / brine vapor lock)
            bool thermalTripped = pump.BrineTempK >= ThermalOverloadTempK;
            if (thermalTripped)
            {
                appliedJ0 = 0.0f;
            }

            // Wetted electrode area reduced by unbled Cl2/H2 gas pockets
            float wettedAreaFactor = Math.Clamp(1.0f - (0.85f * pump.GasPocketFraction01), 0.10f, 1.0f);
            float ductWidthM = MathF.Sqrt(pump.DuctCrossSectionAreaM2);
            float halfWidthM = ductWidthM * 0.5f;
            float ductVolumeM3 = pump.DuctCrossSectionAreaM2 * pump.DuctLengthM;
            float ductFluidMassKg = MathF.Max(1.0f, densityKgM3 * ductVolumeM3);

            // 5. Lorentz force J x B with Faraday back-EMF drag (sigma * v * B)
            float backEmfCurrent = conductivitySm * MathF.Max(0.0f, pump.FlowVelocityMps) * bFieldT;
            float jEffective = conductivitySm >= MinConductivityForPumpSm
                ? MathF.Max(0.0f, (appliedJ0 * wettedAreaFactor) - backEmfCurrent)
                : 0.0f;

            pump.EffectiveCurrentDensityAm2 = jEffective;

            Vector3 thrustVec = ComputeLorentzThrustVector(
                pump.FlowDirection,
                jEffective,
                bFieldT,
                ductVolumeM3);
            pump.LorentzThrustN = thrustVec.Length();

            // Dimensionless MHD numbers: Hartmann Ha = B * L_char * sqrt(sigma / mu), Stuart N = sigma * B^2 * L / (rho * v)
            float hartmann = bFieldT * halfWidthM * MathF.Sqrt(conductivitySm / MathF.Max(1e-6f, viscosityPaS));
            pump.HartmannNumber = hartmann;

            float refVel = MathF.Max(MathF.Abs(pump.FlowVelocityMps), 0.15f);
            float stuart = (conductivitySm * bFieldT * bFieldT * pump.DuctLengthM) / (densityKgM3 * refVel);
            pump.StuartNumber = stuart;

            // 6. MHD pressure balance: Lorentz head vs Hartmann wall shear + Darcy drag + external backpressure
            float lorentzHeadPa = jEffective * bFieldT * pump.DuctLengthM;
            float hartmannShearFactor = hartmann > 0.05f
                ? (hartmann / MathF.Max(0.05f, MathF.Tanh(MathF.Min(hartmann, 20.0f))))
                : 1.0f;
            float viscousDragPa = (8.0f * viscosityPaS * pump.DuctLengthM / MathF.Max(1e-4f, halfWidthM * halfWidthM))
                * hartmannShearFactor * pump.FlowVelocityMps;
            float turbulentDragPa = 0.5f * densityKgM3 * pump.FlowVelocityMps * MathF.Abs(pump.FlowVelocityMps) * 0.025f * (pump.DuctLengthM / ductWidthM);
            float externalBackpressurePa = MathF.Max(0.0f, hydroBackpressureKpa - hydroIntakeHeadKpa) * 1000.0f
                + Math.Clamp(externalHydroFlux * 120.0f, 0.0f, 25000.0f);

            float netPressurePa = lorentzHeadPa - viscousDragPa - turbulentDragPa - (externalBackpressurePa * 0.25f);
            float accelMps2 = netPressurePa / MathF.Max(10.0f, densityKgM3 * pump.DuctLengthM);

            float nextVelocity = pump.FlowVelocityMps + (accelMps2 * FixedDeltaTime);
            // Natural damping when idle or reverse head is modest
            if (jEffective <= 1e-3f)
            {
                nextVelocity *= MathF.Exp(-2.2f * FixedDeltaTime);
            }

            pump.FlowVelocityMps = Math.Clamp(nextVelocity, 0.0f, 28.0f);
            pump.MassFlowKgPerSec = densityKgM3 * pump.DuctCrossSectionAreaM2 * pump.FlowVelocityMps;

            float netHeadKpa = MathF.Max(0.0f, (lorentzHeadPa - viscousDragPa - turbulentDragPa) * 0.001f);
            pump.PressureHeadKpa = netHeadKpa;

            // 7. Ohmic Joule heating: P_J = (J_eff^2 / sigma) * V_duct
            float jouleKw = (jEffective > 0.0f && conductivitySm > 0.005f)
                ? ((jEffective * jEffective) / conductivitySm) * ductVolumeM3 * 0.001f
                : 0.0f;
            jouleKw = Math.Clamp(jouleKw, 0.0f, 2500.0f);
            pump.JouleHeatingKw = jouleKw;

            float causalThermalKw = Math.Clamp(externalThermalFlux * 0.35f, 0.0f, 25.0f);
            float envHeatKw = envHeatConductanceKwPerK * (envTempK - pump.BrineTempK);
            // Open-duct brine throughput rejects Joule heat downstream at bulk thermal capacity m_dot * c_p * (T - T_env)
            float convectiveRejectionKw = pump.MassFlowKgPerSec * BrineSpecificHeatKjKgK * MathF.Max(0.0f, pump.BrineTempK - envTempK) * 0.25f;
            float netHeatKw = jouleKw + causalThermalKw + envHeatKw - convectiveRejectionKw;

            float thermalCapKjPerK = ductFluidMassKg * BrineSpecificHeatKjKgK;
            pump.BrineTempK = Math.Clamp(
                pump.BrineTempK + ((netHeatKw / thermalCapKjPerK) * FixedDeltaTime),
                220.0f,
                1200.0f);

            // 8. Faradaic Cl2 / H2 electrolysis gas generation & bleed management
            float electrodeAreaM2 = ductWidthM * pump.DuctLengthM;
            float totalCurrentA = jEffective * electrodeAreaM2;
            float gasMolPerSec = (totalCurrentA / FaradayConstantCPerMol) * 0.5f;
            pump.ElectrolysisGasMolPerSec = gasMolPerSec;

            // Unbled Cl2/H2 microbubbles accumulate in the upper electrode manifold when the bleed valve is closed
            float sweepRemovalPerSec = pump.AutoBleedEnabled != 0
                ? 0.04f + (0.05f * pump.FlowVelocityMps)
                : 0.015f + (0.012f * pump.FlowVelocityMps);
            float gasAccumRate = (gasMolPerSec * 14.0f) - (pump.GasPocketFraction01 * sweepRemovalPerSec);
            pump.GasPocketFraction01 = Math.Clamp(pump.GasPocketFraction01 + (gasAccumRate * FixedDeltaTime), 0.0f, 1.0f);

            if (pump.AutoBleedEnabled != 0 && pump.GasPocketFraction01 >= AutoBleedTriggerFraction01)
            {
                float bledFraction = (pump.GasPocketFraction01 - (AutoBleedTriggerFraction01 * 0.35f)) * Math.Clamp(4.0f * FixedDeltaTime, 0.0f, 1.0f);
                pump.GasPocketFraction01 = MathF.Max(0.0f, pump.GasPocketFraction01 - bledFraction);
                pump.TotalGasBledMol += bledFraction * 1.25f;
            }

            // 9. Couple fluid transfer to IVoxelVolume and DfPressurizedHydrologyEngine
            if (pump.PressureHeadKpa > 0.25f && pump.MassFlowKgPerSec > 0.05f)
            {
                if (voxelVolume != null && waterNeighbors > 0)
                {
                    PumpVoxelFluid(in pump, ref _voxelTransferAccum[i], voxelVolume);
                }

                if (hasHydroCoupling && pressurizedHydrology != null)
                {
                    if (ApplyHydrologyPumpTransfer(
                        in pump,
                        pressurizedHydrology,
                        hydrologyOffsetX,
                        hydrologyOffsetY,
                        hydrologyOffsetZ))
                    {
                        hydrologyCellsPumped++;
                    }
                }
            }

            // 10. Determine operational status
            if (pump.BrineTempK >= ThermalOverloadTempK)
            {
                pump.Status = MagnetohydrodynamicPumpStatus.ThermalOverload;
            }
            else if (pump.GasPocketFraction01 >= GasBleedWarningThreshold01)
            {
                pump.Status = MagnetohydrodynamicPumpStatus.GasBleedWarning;
            }
            else if (pump.IsEnergized == 0 || appliedJ0 <= 1e-2f || bFieldT <= 1e-3f)
            {
                pump.Status = MagnetohydrodynamicPumpStatus.Idle;
            }
            else if (conductivitySm < MinConductivityForPumpSm)
            {
                pump.Status = MagnetohydrodynamicPumpStatus.CavitationOrDry;
            }
            else
            {
                pump.Status = MagnetohydrodynamicPumpStatus.Pumping;
            }

            // 11. Emit CausalFluxBus quanta (HydrologyPressure for pumping head, Thermal for Joule/overload)
            if (fluxBus != null)
            {
                if (pump.Status == MagnetohydrodynamicPumpStatus.Pumping &&
                    pump.PressureHeadKpa > 0.5f &&
                    (microTickIndex == 1UL || (microTickIndex % 6UL) == 0UL))
                {
                    float pressureMag = Math.Clamp(pump.PressureHeadKpa * 0.08f, 0.25f, 12.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        pump.Position + (pump.FlowDirection * (pump.DuctLengthM * 0.5f)),
                        pressureMag,
                        9.0f,
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        SourcePillarId));
                }

                if ((pump.Status == MagnetohydrodynamicPumpStatus.ThermalOverload || pump.JouleHeatingKw > 3.0f) &&
                    (microTickIndex == 1UL || (microTickIndex % 10UL) == 0UL))
                {
                    float thermalMag = Math.Clamp(pump.JouleHeatingKw * 0.12f, 0.35f, 10.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        pump.Position,
                        thermalMag,
                        7.0f,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        SourcePillarId));
                }
            }

            // 12. Accumulate snapshot telemetry
            if (pump.Status == MagnetohydrodynamicPumpStatus.Pumping) pumpingCount++;
            else if (pump.Status == MagnetohydrodynamicPumpStatus.GasBleedWarning) gasWarningCount++;
            else if (pump.Status == MagnetohydrodynamicPumpStatus.ThermalOverload) thermalOverloadCount++;

            totalMassFlow += pump.MassFlowKgPerSec;
            sumPressureHeadKpa += pump.PressureHeadKpa;
            if (pump.PressureHeadKpa > maxPressureHeadKpa) maxPressureHeadKpa = pump.PressureHeadKpa;
            sumConductivitySm += pump.ElectricalConductivitySm;
            if (pump.HartmannNumber > maxHartmann) maxHartmann = pump.HartmannNumber;
            sumStuart += pump.StuartNumber;
            totalJouleKw += pump.JouleHeatingKw;
            totalGasRate += pump.ElectrolysisGasMolPerSec;
            totalGasBled += pump.TotalGasBledMol;
            sumTempK += pump.BrineTempK;
        }

        _latestSnapshot = new MagnetohydrodynamicPumpSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActivePumpCount = activeCount,
            PumpingCount = pumpingCount,
            GasWarningCount = gasWarningCount,
            ThermalOverloadCount = thermalOverloadCount,
            TotalMassFlowKgPerSec = totalMassFlow,
            MeanPressureHeadKpa = activeCount > 0 ? sumPressureHeadKpa / activeCount : 0.0f,
            MaxPressureHeadKpa = maxPressureHeadKpa,
            MeanConductivitySm = activeCount > 0 ? sumConductivitySm / activeCount : 0.0f,
            MaxHartmannNumber = maxHartmann,
            MeanStuartNumber = activeCount > 0 ? sumStuart / activeCount : 0.0f,
            TotalJouleHeatingKw = totalJouleKw,
            TotalElectrolysisGasMolPerSec = totalGasRate,
            TotalGasBledMol = totalGasBled,
            MeanBrineTempK = activeCount > 0 ? sumTempK / activeCount : AmbientCavernTempK,
            CoupledVoxelsStepped = coupledVoxels,
            HydrologyCellsPumped = hydrologyCellsPumped
        };

        PublishSnapshotLocked();
        return _latestSnapshot;
    }

    private void PublishSnapshotLocked()
    {
        _snapshotBufferIdx ^= 1;
        MagnetohydrodynamicPumpSnapshotBuffer next = _snapshotBuffers[_snapshotBufferIdx];
        next.Summary = _latestSnapshot;
        next.PumpCount = CopyPumpsTo(next.Nodes);
        next.GlobalFieldScale = _globalFieldScale;
        next.GlobalCurrentScale = _globalCurrentScale;
        next.Initialized = true;
        _snapshotBuffer.Publish(next);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindIndexById(ReadOnlySpan<MagnetohydrodynamicPumpNode> pumps, uint pumpId)
    {
        for (int i = 0; i < pumps.Length; i++)
        {
            if (pumps[i].PumpId == pumpId)
            {
                return i;
            }
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector3(Vector3 v, Vector3 fallback) =>
        new(
            float.IsFinite(v.X) ? v.X : fallback.X,
            float.IsFinite(v.Y) ? v.Y : fallback.Y,
            float.IsFinite(v.Z) ? v.Z : fallback.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeSafe(Vector3 v, Vector3 fallback)
    {
        Vector3 clean = SanitizeVector3(v, fallback);
        float lenSq = clean.LengthSquared();
        if (lenSq <= 1e-8f)
        {
            return fallback;
        }

        return clean / MathF.Sqrt(lenSq);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleVoxelEnvironment(
        ref MagnetohydrodynamicPumpNode pump,
        ref float thermalPhaseAccumKj,
        ulong microTickIndex,
        IVoxelVolume? voxelVolume,
        out float envTempK,
        out float heatConductanceKwPerK,
        out int waterNeighbors,
        out int voxelsSampled)
    {
        waterNeighbors = 0;
        if (voxelVolume == null)
        {
            envTempK = AmbientCavernTempK;
            heatConductanceKwPerK = 0.22f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(pump.Position.X);
        int cy = (int)MathF.Floor(pump.Position.Y);
        int cz = (int)MathF.Floor(pump.Position.Z);

        int count = 0;
        int saltCount = 0;
        int iceCount = 0;
        int magmaCount = 0;
        float tempSumK = 0.0f;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;
                    Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                    count++;

                    float vTempK = v.TemperatureK > 0 ? v.TemperatureK : AmbientCavernTempK;
                    tempSumK += vTempK;

                    if (v.Material == MaterialId.LiquidWater)
                    {
                        waterNeighbors++;

                        // Joule heat warms adjacent water gently
                        if (pump.JouleHeatingKw > 2.0f && (microTickIndex % 10UL) == 0UL && pump.BrineTempK > vTempK + 2.0f)
                        {
                            ushort warmedK = (ushort)Math.Clamp(v.TemperatureK + 1, 273, 372);
                            if (warmedK > v.TemperatureK)
                            {
                                voxelVolume.SetVoxel(vx, vy, vz, new Voxel(
                                    v.Material, warmedK, v.Bioluminescence, v.Flags, v.LightLevel, v.FluidVolume, v.Sliders));
                            }
                        }
                    }
                    else if (v.Material == MaterialId.RockRockSalt)
                    {
                        saltCount++;
                    }
                    else if (v.Material == MaterialId.SolidIce)
                    {
                        iceCount++;
                        if (pump.BrineTempK > 276.0f && pump.JouleHeatingKw > 1.0f)
                        {
                            thermalPhaseAccumKj += (pump.BrineTempK - 273.15f) * 0.05f * FixedDeltaTime;
                            if (thermalPhaseAccumKj >= 1.5f)
                            {
                                if (voxelVolume.SetVoxel(vx, vy, vz, Voxel.CreateFluid(MaterialId.LiquidWater, 275, fluidDepth: 6)))
                                {
                                    thermalPhaseAccumKj = MathF.Max(0.0f, thermalPhaseAccumKj - 1.5f);
                                }
                            }
                        }
                    }
                    else if (v.Material == MaterialId.LiquidMagma)
                    {
                        magmaCount++;
                    }
                }
            }
        }

        // Halite/rock-salt strata leach dissolved NaCl into circulating brine
        if (saltCount > 0 && pump.FlowVelocityMps > 0.1f)
        {
            float leachRate = saltCount * 0.0025f * FixedDeltaTime;
            pump.SalinityMassFraction = Math.Clamp(pump.SalinityMassFraction + leachRate, 0.0f, MaxSalinityMassFraction);
        }

        voxelsSampled = count;
        envTempK = count > 0 ? tempSumK / count : AmbientCavernTempK;
        heatConductanceKwPerK = 0.14f + (waterNeighbors * 0.09f) + (iceCount * 0.07f) + (magmaCount * 0.35f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void PumpVoxelFluid(
        in MagnetohydrodynamicPumpNode pump,
        ref float voxelTransferAccum,
        IVoxelVolume voxelVolume)
    {
        float halfSpan = MathF.Max(0.8f, pump.DuctLengthM * 0.55f);
        Vector3 intakePos = pump.Position - (pump.FlowDirection * halfSpan);
        Vector3 dischargePos = pump.Position + (pump.FlowDirection * halfSpan);

        int ix = (int)MathF.Floor(intakePos.X);
        int iy = (int)MathF.Floor(intakePos.Y);
        int iz = (int)MathF.Floor(intakePos.Z);

        int ox = (int)MathF.Floor(dischargePos.X);
        int oy = (int)MathF.Floor(dischargePos.Y);
        int oz = (int)MathF.Floor(dischargePos.Z);

        if (ix == ox && iy == oy && iz == oz)
        {
            return;
        }

        Voxel src = voxelVolume.GetVoxel(ix, iy, iz);
        Voxel dst = voxelVolume.GetVoxel(ox, oy, oz);

        if (src.Material != MaterialId.LiquidWater || src.FluidVolume == 0)
        {
            return;
        }

        if (dst.IsSolid)
        {
            return;
        }

        if (dst.Material != MaterialId.None && dst.Material != MaterialId.LiquidWater)
        {
            return;
        }

        voxelTransferAccum += pump.MassFlowKgPerSec * 0.025f * FixedDeltaTime;
        if (voxelTransferAccum < 1.0f)
        {
            return;
        }

        int quanta = Math.Clamp((int)voxelTransferAccum, 1, 32);
        byte moveVol = (byte)Math.Min(quanta * 8, src.FluidVolume);
        int dstRoom = 255 - dst.FluidVolume;
        moveVol = (byte)Math.Min(moveVol, dstRoom);
        if (moveVol == 0)
        {
            return;
        }

        voxelTransferAccum -= quanta;
        byte newSrcVol = (byte)(src.FluidVolume - moveVol);
        byte newDstVol = (byte)(dst.FluidVolume + moveVol);
        ushort fluidTempK = (ushort)Math.Clamp((int)MathF.Round(pump.BrineTempK), 273, 372);

        if (newSrcVol == 0)
        {
            voxelVolume.SetVoxel(ix, iy, iz, Voxel.Air);
        }
        else
        {
            voxelVolume.SetVoxel(ix, iy, iz, new Voxel(
                MaterialId.LiquidWater, src.TemperatureK, src.Bioluminescence, VoxelFlags.Fluid | VoxelFlags.Transparent, src.LightLevel, newSrcVol, src.Sliders));
        }

        voxelVolume.SetVoxel(ox, oy, oz, new Voxel(
            MaterialId.LiquidWater, fluidTempK, dst.Bioluminescence, VoxelFlags.Fluid | VoxelFlags.Transparent, dst.LightLevel, newDstVol, dst.Sliders));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool SampleHydrologyCells(
        in MagnetohydrodynamicPumpNode pump,
        DfPressurizedHydrologyEngine? hydrology,
        int offsetX,
        int offsetY,
        int offsetZ,
        out float intakeHeadKpa,
        out float dischargeHeadKpa)
    {
        intakeHeadKpa = 0.0f;
        dischargeHeadKpa = 0.0f;
        if (hydrology == null)
        {
            return false;
        }

        float halfSpan = MathF.Max(0.8f, pump.DuctLengthM * 0.55f);
        Vector3 intakePos = pump.Position - (pump.FlowDirection * halfSpan);
        Vector3 dischargePos = pump.Position + (pump.FlowDirection * halfSpan);

        int ix = (int)MathF.Floor(intakePos.X) - offsetX;
        int iy = (int)MathF.Floor(intakePos.Y) - offsetY;
        int iz = (int)MathF.Floor(intakePos.Z) - offsetZ;

        int ox = (int)MathF.Floor(dischargePos.X) - offsetX;
        int oy = (int)MathF.Floor(dischargePos.Y) - offsetY;
        int oz = (int)MathF.Floor(dischargePos.Z) - offsetZ;

        if (!hydrology.TryGetCellSample(ix, iy, iz, out DfPressurizedFluidCell inCell) ||
            !hydrology.TryGetCellSample(ox, oy, oz, out DfPressurizedFluidCell outCell))
        {
            return false;
        }

        intakeHeadKpa = inCell.PressureHeadKPa;
        dischargeHeadKpa = outCell.PressureHeadKPa;
        return !inCell.IsSolid && !outCell.IsSolid;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ApplyHydrologyPumpTransfer(
        in MagnetohydrodynamicPumpNode pump,
        DfPressurizedHydrologyEngine hydrology,
        int offsetX,
        int offsetY,
        int offsetZ)
    {
        float halfSpan = MathF.Max(0.8f, pump.DuctLengthM * 0.55f);
        Vector3 intakePos = pump.Position - (pump.FlowDirection * halfSpan);
        Vector3 dischargePos = pump.Position + (pump.FlowDirection * halfSpan);

        int ix = (int)MathF.Floor(intakePos.X) - offsetX;
        int iy = (int)MathF.Floor(intakePos.Y) - offsetY;
        int iz = (int)MathF.Floor(intakePos.Z) - offsetZ;

        int ox = (int)MathF.Floor(dischargePos.X) - offsetX;
        int oy = (int)MathF.Floor(dischargePos.Y) - offsetY;
        int oz = (int)MathF.Floor(dischargePos.Z) - offsetZ;

        if (!hydrology.InBounds(ix, iy, iz) || !hydrology.InBounds(ox, oy, oz))
        {
            return false;
        }

        ref DfPressurizedFluidCell src = ref hydrology.GetCell(ix, iy, iz);
        ref DfPressurizedFluidCell dst = ref hydrology.GetCell(ox, oy, oz);
        if (src.IsSolid || dst.IsSolid)
        {
            return false;
        }

        if (src.WaterDepth == 0)
        {
            return false;
        }

        if (dst.WaterDepth < 7)
        {
            src.WaterDepth = (byte)(src.WaterDepth - 1);
            hydrology.AddWater(ox, oy, oz, 1);
        }

        dst.PressureHeadKPa = MathF.Max(dst.PressureHeadKPa, pump.PressureHeadKpa);
        dst.FlowVelocityX = pump.FlowDirection.X * pump.FlowVelocityMps;
        dst.FlowVelocityY = pump.FlowDirection.Y * pump.FlowVelocityMps;
        dst.FlowVelocityZ = pump.FlowDirection.Z * pump.FlowVelocityMps;
        return true;
    }
}
