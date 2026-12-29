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
/// Unmanaged magma-vent pressure wheel generator state.
/// Pure C#, 4-byte packed for zero-GC contiguous iteration inside <see cref="MagmaVentPressureWheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaVentPressureWheelUnit
{
    public uint TurbineId;
    public Vector3 Position;
    public float RotorRpm;
    public float SteamPressureKpa;
    public float EnthalpyDropKjKg;
    public float CondenserTempK;
    public float ShaftTorqueNm;
    public float PowerOutputKw;
    public float GovernorValve01;
    public bool OverspeedTripped;
    public bool IsActive;
}

/// <summary>
/// Unmanaged telemetry summary emitted once per 60 Hz micro-tick by <see cref="MagmaVentPressureWheelEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaVentPressureWheelSnapshotFrame
{
    public ulong MicroTickIndex;
    public int ActiveTurbineCount;
    public float TotalPowerOutputKw;
    public float PeakRotorRpm;
    public float MeanCondenserTempK;
    public float PeakSteamPressureKpa;
    public int OverspeedTripCount;
    public int CoupledVoxelsStepped;
}

/// <summary>
/// Pure C# 60 Hz deterministic magma-vent pressure wheel simulation engine.
/// Samples local <see cref="IVoxelVolume"/> and <see cref="UnifiedPotentialField"/> heat, water, and magma strata around each wheel,
/// computes saturation steam pressure, steam enthalpy drop, condenser cooling, overspeed
/// governor valve modulation, wheel torque and power output, and injects cavern
/// exhaust heat into <see cref="UnifiedPotentialField"/> and <see cref="CausalFluxBus"/>.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class MagmaVentPressureWheelEngine
{
    public const int MaxTurbines = 32;
    public const float FixedDeltaTime = SimulationConstants.FixedMicroDeltaTime;
    public const float DefaultGovernorTargetRpm = 3000.0f;
    public const float MinGovernorTargetRpm = 600.0f;
    public const float MaxGovernorTargetRpm = 5400.0f;
    public const float OverspeedTripRpm = 4200.0f;

    private const float AmbientCavernTempK = 293.15f;
    private const float BoilingTempWaterK = 373.15f;
    private const float MagmaBoilingTempK = 1420.0f;
    private const float AtmosphericPressureKpa = 101.325f;
    private const float MaxSteamPressureKpa = 16500.0f;
    private const float RotorMomentOfInertiaKgM2 = 18.0f;
    private const float IsentropicEfficiency = 0.84f;
    private const float GeneratorElectromechanicalEfficiency = 0.94f;
    private const int SampleRadiusVoxels = 2;

    private readonly ContiguousBuffer<MagmaVentPressureWheelUnit> _turbines;
    private readonly float[] _governorIntegrals;
    private readonly ulong[] _nextFluxEmitTick;
    private CausalFluxBus? _fluxBus;
    private UnifiedPotentialField? _unifiedField;
    private float _governorTargetRpm;
    private uint _nextTurbineId;
    private MagmaVentPressureWheelSnapshotFrame _latestSnapshot;

    public MagmaVentPressureWheelEngine()
    {
        _turbines = new ContiguousBuffer<MagmaVentPressureWheelUnit>(MaxTurbines);
        _governorIntegrals = new float[MaxTurbines];
        _nextFluxEmitTick = new ulong[MaxTurbines];
        _governorTargetRpm = DefaultGovernorTargetRpm;
        _nextTurbineId = 1u;
    }

    /// <summary>
    /// Attaches or detaches a shared <see cref="CausalFluxBus"/> for cross-pillar thermal/hydrology coupling.
    /// </summary>
    public void AttachFluxBus(CausalFluxBus? bus) => _fluxBus = bus;

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for Cluster 1 thermal enthalpy
    /// and turbine steam exhaust coupling.
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? unifiedField) => _unifiedField = unifiedField;

    public int TurbineCount => _turbines.Count;
    public float GovernorTargetRpm => _governorTargetRpm;
    public MagmaVentPressureWheelSnapshotFrame LatestSnapshot => _latestSnapshot;
    public ReadOnlySpan<MagmaVentPressureWheelUnit> Units => _turbines.AsReadOnlySpan();
    public UnifiedPotentialField? UnifiedField => _unifiedField;

    /// <summary>
    /// Registers a geothermal steam turbine at <paramref name="position"/>.
    /// Returns the assigned 1-based <c>TurbineId</c>, or <c>0</c> if <see cref="MaxTurbines"/> is reached.
    /// </summary>
    public uint RegisterTurbine(Vector3 position, float initialCondenserTempK = 310.0f)
    {
        if (_turbines.Count >= MaxTurbines)
        {
            return 0u;
        }

        float safeCondenserK = float.IsFinite(initialCondenserTempK)
            ? Math.Clamp(initialCondenserTempK, 250.0f, 900.0f)
            : 310.0f;

        Vector3 safePos = new(
            float.IsFinite(position.X) ? position.X : 0.0f,
            float.IsFinite(position.Y) ? position.Y : 0.0f,
            float.IsFinite(position.Z) ? position.Z : 0.0f);

        uint id = _nextTurbineId++;
        int slot = _turbines.Count;
        _governorIntegrals[slot] = 0.0f;
        _nextFluxEmitTick[slot] = 0UL;

        _turbines.Add(new MagmaVentPressureWheelUnit
        {
            TurbineId = id,
            Position = safePos,
            RotorRpm = 0.0f,
            SteamPressureKpa = AtmosphericPressureKpa,
            EnthalpyDropKjKg = 0.0f,
            CondenserTempK = safeCondenserK,
            ShaftTorqueNm = 0.0f,
            PowerOutputKw = 0.0f,
            GovernorValve01 = 0.65f,
            OverspeedTripped = false,
            IsActive = true
        });

        return id;
    }

    /// <summary>
    /// Sets the synchronous governor target speed (RPM) across all active turbines.
    /// </summary>
    public void SetGovernorTargetRpm(float targetRpm)
    {
        if (!float.IsFinite(targetRpm))
        {
            return;
        }

        _governorTargetRpm = Math.Clamp(targetRpm, MinGovernorTargetRpm, MaxGovernorTargetRpm);
    }

    /// <summary>
    /// Clears a latched overspeed trip on <paramref name="turbineId"/> and reopens the startup governor valve.
    /// </summary>
    public bool ResetOverspeedTrip(uint turbineId)
    {
        Span<MagmaVentPressureWheelUnit> span = _turbines.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].TurbineId != turbineId)
            {
                continue;
            }

            span[i].OverspeedTripped = false;
            span[i].GovernorValve01 = 0.35f;
            _governorIntegrals[i] = 0.0f;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Looks up a registered turbine by <paramref name="turbineId"/> without heap allocations.
    /// </summary>
    public bool TryGetTurbine(uint turbineId, out MagmaVentPressureWheelUnit unit)
    {
        ReadOnlySpan<MagmaVentPressureWheelUnit> span = _turbines.AsReadOnlySpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].TurbineId == turbineId)
            {
                unit = span[i];
                return true;
            }
        }

        unit = default;
        return false;
    }

    /// <summary>
    /// Copies active turbine units into <paramref name="destination"/> for lock-free snapshot publishing.
    /// </summary>
    public int CopyUnitsTo(Span<MagmaVentPressureWheelUnit> destination)
    {
        ReadOnlySpan<MagmaVentPressureWheelUnit> span = _turbines.AsReadOnlySpan();
        int count = Math.Min(span.Length, destination.Length);
        span.Slice(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Resets all registered turbines and clears telemetry state without freeing underlying buffers.
    /// </summary>
    public void Clear()
    {
        _turbines.Clear();
        Array.Clear(_governorIntegrals, 0, _governorIntegrals.Length);
        Array.Clear(_nextFluxEmitTick, 0, _nextFluxEmitTick.Length);
        _nextTurbineId = 1u;
        _latestSnapshot = default;
    }

    /// <summary>
    /// Advances all active turbines by one deterministic 60 Hz tick, sampling local
    /// <see cref="IVoxelVolume"/> and/or <see cref="UnifiedPotentialField"/> strata, injecting cavern exhaust heat into
    /// <paramref name="unifiedField"/>, and coupling Thermal/HydrologyPressure quanta via
    /// <paramref name="fluxBus"/> when supplied (0-byte steady-state GC).
    /// </summary>
    public MagmaVentPressureWheelSnapshotFrame Tick(
        ulong microTickIndex,
        IVoxelVolume? voxelVolume = null,
        CausalFluxBus? fluxBus = null,
        UnifiedPotentialField? unifiedField = null)
    {
        fluxBus ??= _fluxBus;
        unifiedField ??= _unifiedField;
        Span<MagmaVentPressureWheelUnit> units = _turbines.AsSpan();
        int activeCount = 0;
        int tripCount = 0;
        int coupledVoxels = 0;
        float totalPowerKw = 0.0f;
        float peakRpm = 0.0f;
        float condenserTempSumK = 0.0f;
        float peakPressureKpa = 0.0f;

        for (int i = 0; i < units.Length; i++)
        {
            ref MagmaVentPressureWheelUnit unit = ref units[i];
            if (!unit.IsActive)
            {
                continue;
            }

            activeCount++;

            // 1. Sample local IVoxelVolume / UnifiedPotentialField geothermal strata (magma / water / ice / rock)
            SampleStrataEnvironment(
                unit.Position,
                voxelVolume,
                unifiedField,
                out float boilerTempK,
                out float waterAvailability,
                out float sinkTargetK,
                out float coolingCoeff,
                out int voxelsSampled);

            coupledVoxels += voxelsSampled;

            // 1b. Sample shared CausalFluxBus (Thermal & HydrologyPressure) to modulate boiler enthalpy & feedwater
            if (fluxBus != null && fluxBus.ActiveCount > 0)
            {
                float busThermal = fluxBus.Sample(unit.Position, CausalFluxKind.Thermal, microTickIndex);
                float busHydro = fluxBus.Sample(unit.Position, CausalFluxKind.HydrologyPressure, microTickIndex);
                if (busThermal > 0.0f)
                {
                    boilerTempK = Math.Clamp(boilerTempK + (busThermal * 85.0f), 265.0f, 1550.0f);
                }
                if (busHydro > 0.0f)
                {
                    waterAvailability = Math.Clamp(waterAvailability + (busHydro * 0.35f), 0.10f, 1.80f);
                    coolingCoeff = Math.Clamp(coolingCoeff + (busHydro * 0.10f), 0.15f, 1.35f);
                }
            }

            // 2. Boiler saturation vapor pressure (Clausius-Clapeyron / Antoine ramp)
            float targetPressureKpa = ComputeSteamSaturationPressureKpa(boilerTempK, waterAvailability);
            float pressureRate = targetPressureKpa > unit.SteamPressureKpa ? 2.2f : 1.4f;
            unit.SteamPressureKpa += (targetPressureKpa - unit.SteamPressureKpa) * Math.Clamp(pressureRate * FixedDeltaTime, 0.0f, 1.0f);
            unit.SteamPressureKpa = Math.Clamp(unit.SteamPressureKpa, 12.0f, MaxSteamPressureKpa);

            // 3. Rankine cycle enthalpy drop (kJ/kg) bounded by Carnot & condenser backpressure
            float condenserBackpressureKpa = ComputeCondenserBackpressureKpa(unit.CondenserTempK);
            float pressureRatio = MathF.Max(1.0f, unit.SteamPressureKpa / MathF.Max(8.0f, condenserBackpressureKpa));
            float expansionFactor = 1.0f - MathF.Pow(pressureRatio, -0.24f);
            float hInletKjKg = 2676.0f + 2.05f * MathF.Max(0.0f, boilerTempK - BoilingTempWaterK);
            float hCondensateKjKg = 419.0f + 4.18f * MathF.Max(0.0f, unit.CondenserTempK - 273.15f);
            float carnotLimit = boilerTempK > unit.CondenserTempK + 1.0f
                ? (1.0f - (unit.CondenserTempK / boilerTempK))
                : 0.0f;

            unit.EnthalpyDropKjKg = MathF.Max(0.0f, (hInletKjKg - hCondensateKjKg) * expansionFactor * IsentropicEfficiency * Math.Clamp(carnotLimit * 1.35f, 0.0f, 1.0f));

            // 4. PI overspeed governor valve modulation & overspeed trip latch
            if (unit.RotorRpm >= OverspeedTripRpm && !unit.OverspeedTripped)
            {
                unit.OverspeedTripped = true;
                unit.GovernorValve01 = 0.0f;
            }

            if (unit.OverspeedTripped)
            {
                unit.GovernorValve01 = 0.0f;
                _governorIntegrals[i] *= 0.90f;
            }
            else
            {
                float rpmError = _governorTargetRpm - unit.RotorRpm;
                const float kp = 0.00055f;
                const float ki = 0.00022f;
                _governorIntegrals[i] = Math.Clamp(_governorIntegrals[i] + (rpmError * FixedDeltaTime), -1500.0f, 1500.0f);

                float targetValve = Math.Clamp(0.35f + (kp * rpmError) + (ki * _governorIntegrals[i]), 0.04f, 1.0f);
                float maxSlew = 1.85f * FixedDeltaTime;
                unit.GovernorValve01 = Math.Clamp(
                    unit.GovernorValve01 + Math.Clamp(targetValve - unit.GovernorValve01, -maxSlew, maxSlew),
                    0.0f,
                    1.0f);
            }

            // 5. Steam mass flow, shaft torque, rotor inertia & generator kW output
            float effectiveDeltaPKpa = MathF.Max(0.0f, unit.SteamPressureKpa - condenserBackpressureKpa);
            float massFlowKgPerSec = unit.GovernorValve01 * (effectiveDeltaPKpa / 1000.0f) * 1.45f;
            float grossFluidPowerKw = massFlowKgPerSec * unit.EnthalpyDropKjKg;

            float omega = unit.RotorRpm * (MathF.Tau / 60.0f);
            float fluidTorqueNm = massFlowKgPerSec > 0.0001f
                ? (grossFluidPowerKw * 1000.0f) / MathF.Max(omega, 28.0f)
                : 0.0f;

            float excitationFactor = unit.OverspeedTripped
                ? 0.0f
                : Math.Clamp(unit.RotorRpm / 900.0f, 0.0f, 1.0f);
            float electricalLoadTorqueNm = excitationFactor * (6.5f * omega);
            float mechanicalDragTorqueNm = omega > 0.01f
                ? 14.0f + (0.65f * omega) + (0.0075f * omega * omega)
                : 0.0f;

            float netTorqueNm = fluidTorqueNm - electricalLoadTorqueNm - mechanicalDragTorqueNm;
            omega = MathF.Max(0.0f, omega + (netTorqueNm / RotorMomentOfInertiaKgM2) * FixedDeltaTime);

            unit.RotorRpm = omega * (60.0f / MathF.Tau);
            unit.ShaftTorqueNm = MathF.Max(0.0f, fluidTorqueNm);
            unit.PowerOutputKw = unit.OverspeedTripped
                ? 0.0f
                : MathF.Max(0.0f, (electricalLoadTorqueNm * omega) * 0.001f * GeneratorElectromechanicalEfficiency);

            if (unit.RotorRpm >= OverspeedTripRpm && !unit.OverspeedTripped)
            {
                unit.OverspeedTripped = true;
                unit.GovernorValve01 = 0.0f;
                unit.PowerOutputKw = 0.0f;
            }

            // 6. Condenser cooling & cavern waste heat exhaust injection
            float rejectedCondenserKw = MathF.Max(0.0f, grossFluidPowerKw - unit.PowerOutputKw);
            float condenserHeatingKPerSec = rejectedCondenserKw * 0.012f;
            float condenserCoolingKPerSec = coolingCoeff * (unit.CondenserTempK - sinkTargetK);
            unit.CondenserTempK = Math.Clamp(
                unit.CondenserTempK + (condenserHeatingKPerSec - condenserCoolingKPerSec) * FixedDeltaTime,
                265.0f,
                750.0f);

            float exhaustHeatKw = rejectedCondenserKw + (MathF.Max(0.0f, condenserCoolingKPerSec) * 18.0f);
            float exhaustSteamKg = massFlowKgPerSec * FixedDeltaTime;

            if (unifiedField != null && (exhaustHeatKw > 0.01f || exhaustSteamKg > 0.0f))
            {
                InjectVentExhaust(unifiedField, unit.Position, exhaustHeatKw, exhaustSteamKg);
            }

            // 6b. Emit Thermal & HydrologyPressure quanta on steam exhaust or overpressure
            if (fluxBus != null &&
                (exhaustHeatKw > 1.0f || unit.SteamPressureKpa >= 800.0f || unit.OverspeedTripped) &&
                microTickIndex >= _nextFluxEmitTick[i])
            {
                _nextFluxEmitTick[i] = microTickIndex + 6;

                if (exhaustHeatKw > 1.0f)
                {
                    float thermalMag = Math.Clamp(exhaustHeatKw / 250.0f, 0.08f, 4.0f);
                    float thermalRadius = Math.Clamp(10.0f + (exhaustHeatKw * 0.02f), 10.0f, 32.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        unit.Position,
                        thermalMag,
                        thermalRadius,
                        microTickIndex,
                        CausalFluxKind.Thermal,
                        sourcePillarId: 12));
                }

                if (unit.SteamPressureKpa >= 800.0f || unit.OverspeedTripped)
                {
                    float hydroMag = Math.Clamp((unit.SteamPressureKpa - AtmosphericPressureKpa) / 2500.0f, 0.08f, 4.0f);
                    float hydroRadius = Math.Clamp(10.0f + (unit.SteamPressureKpa * 0.002f), 10.0f, 32.0f);
                    fluxBus.Emit(CausalFluxQuantum.Create(
                        unit.Position,
                        hydroMag,
                        hydroRadius,
                        microTickIndex,
                        CausalFluxKind.HydrologyPressure,
                        sourcePillarId: 12));
                }
            }

            // 7. Aggregate telemetry
            if (unit.OverspeedTripped)
            {
                tripCount++;
            }

            totalPowerKw += unit.PowerOutputKw;
            condenserTempSumK += unit.CondenserTempK;
            if (unit.RotorRpm > peakRpm) peakRpm = unit.RotorRpm;
            if (unit.SteamPressureKpa > peakPressureKpa) peakPressureKpa = unit.SteamPressureKpa;
        }

        _latestSnapshot = new MagmaVentPressureWheelSnapshotFrame
        {
            MicroTickIndex = microTickIndex,
            ActiveTurbineCount = activeCount,
            TotalPowerOutputKw = totalPowerKw,
            PeakRotorRpm = peakRpm,
            MeanCondenserTempK = activeCount > 0 ? condenserTempSumK / activeCount : AmbientCavernTempK,
            PeakSteamPressureKpa = peakPressureKpa,
            OverspeedTripCount = tripCount,
            CoupledVoxelsStepped = coupledVoxels
        };

        return _latestSnapshot;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void SampleStrataEnvironment(
        Vector3 position,
        IVoxelVolume? voxelVolume,
        UnifiedPotentialField? unifiedField,
        out float boilerTempK,
        out float waterAvailability,
        out float sinkTargetK,
        out float coolingCoeff,
        out int voxelsSampled)
    {
        float depthHeatK = AmbientCavernTempK + (MathF.Max(0.0f, 64.0f - position.Y) * 6.5f);
        float fieldExhaustOffsetK = 0.0f;
        if (unifiedField != null &&
            unifiedField.TryGetCell((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y) + 1, (int)MathF.Floor(position.Z), out UnifiedCellState exhaustCell))
        {
            fieldExhaustOffsetK = Math.Clamp(exhaustCell.TemperatureKelvin - AmbientCavernTempK, 0.0f, 140.0f);
        }

        if (voxelVolume == null && unifiedField == null)
        {
            boilerTempK = Math.Clamp(depthHeatK + 140.0f, 430.0f, 1250.0f);
            waterAvailability = 0.72f;
            sinkTargetK = AmbientCavernTempK + (fieldExhaustOffsetK * 0.35f);
            coolingCoeff = 0.32f;
            voxelsSampled = 0;
            return;
        }

        int cx = (int)MathF.Floor(position.X);
        int cy = (int)MathF.Floor(position.Y);
        int cz = (int)MathF.Floor(position.Z);

        int magmaCount = 0;
        int waterCount = 0;
        int iceCount = 0;
        int hotSolidCount = 0;
        float magmaTempSum = 0.0f;
        float maxSourceTemp = 0.0f;
        float waterSupplySum = 0.0f;
        float sinkTempSum = 0.0f;
        float hotSolidTempSum = 0.0f;
        int count = 0;
        int fieldHits = 0;

        for (int dy = -SampleRadiusVoxels; dy <= SampleRadiusVoxels; dy++)
        {
            for (int dz = -SampleRadiusVoxels; dz <= SampleRadiusVoxels; dz++)
            {
                for (int dx = -SampleRadiusVoxels; dx <= SampleRadiusVoxels; dx++)
                {
                    int vx = cx + dx;
                    int vy = cy + dy;
                    int vz = cz + dz;

                    if (unifiedField != null && unifiedField.TryGetCell(vx, vy, vz, out UnifiedCellState uCell))
                    {
                        fieldHits++;
                        count++;
                        MaterialId uMat = (MaterialId)uCell.MaterialIdRaw;
                        float uTempK = uCell.TemperatureKelvin;
                        if (uMat == MaterialId.LiquidMagma || uTempK >= 1000.0f)
                        {
                            float tK = MathF.Max(uTempK, MagmaBoilingTempK);
                            magmaCount++;
                            magmaTempSum += tK;
                            if (tK > maxSourceTemp) maxSourceTemp = tK;
                        }
                        else if (uMat == MaterialId.LiquidWater || uCell.WaterMassKg > 1.0f)
                        {
                            waterCount++;
                            waterSupplySum += Math.Clamp(uCell.WaterMassKg / 1000.0f, 0.25f, 1.0f);
                            sinkTempSum += Math.Clamp(uTempK, 273.15f, 365.0f);
                        }
                        else if (uMat == MaterialId.SolidIce || uMat == MaterialId.SolidSnow)
                        {
                            iceCount++;
                            sinkTempSum += Math.Clamp(uTempK, 245.0f, 273.15f);
                        }
                        else if (uCell.IsSolid)
                        {
                            if (uTempK > maxSourceTemp) maxSourceTemp = uTempK;
                            if (uTempK >= 360.0f)
                            {
                                hotSolidCount++;
                                hotSolidTempSum += uTempK;
                            }
                        }
                        continue;
                    }

                    if (voxelVolume == null)
                    {
                        continue;
                    }

                    Voxel v = voxelVolume.GetVoxel(vx, vy, vz);
                    count++;

                    if (v.Material == MaterialId.LiquidMagma)
                    {
                        float tK = MathF.Max(v.TemperatureK, MagmaBoilingTempK);
                        magmaCount++;
                        magmaTempSum += tK;
                        if (tK > maxSourceTemp) maxSourceTemp = tK;
                    }
                    else if (v.Material == MaterialId.LiquidWater)
                    {
                        waterCount++;
                        waterSupplySum += MathF.Max(0.25f, v.FluidSlider);
                        sinkTempSum += Math.Clamp(v.TemperatureK, 273.15f, 365.0f);
                    }
                    else if (v.Material == MaterialId.SolidIce || v.Material == MaterialId.SolidSnow)
                    {
                        iceCount++;
                        sinkTempSum += Math.Clamp(v.TemperatureK, 245.0f, 273.15f);
                    }
                    else if (v.IsSolid)
                    {
                        float tK = v.TemperatureK;
                        if (tK > maxSourceTemp) maxSourceTemp = tK;
                        if (tK >= 360.0f)
                        {
                            hotSolidCount++;
                            hotSolidTempSum += tK;
                        }
                    }
                }
            }
        }

        if (voxelVolume == null && fieldHits == 0)
        {
            boilerTempK = Math.Clamp(depthHeatK + 140.0f, 430.0f, 1250.0f);
            waterAvailability = 0.72f;
            sinkTargetK = AmbientCavernTempK + (fieldExhaustOffsetK * 0.35f);
            coolingCoeff = 0.32f;
            voxelsSampled = 0;
            return;
        }

        voxelsSampled = count;

        // Boiler source temperature driven by magma contact, hot geothermal strata, and crustal depth
        if (magmaCount > 0)
        {
            float meanMagmaK = magmaTempSum / magmaCount;
            float magmaCoupling = Math.Clamp(0.55f + (magmaCount * 0.09f), 0.55f, 1.0f);
            boilerTempK = Math.Clamp(
                AmbientCavernTempK + ((MathF.Max(meanMagmaK, maxSourceTemp) - AmbientCavernTempK) * magmaCoupling),
                480.0f,
                1450.0f);
        }
        else if (hotSolidCount > 0)
        {
            float meanHotK = hotSolidTempSum / hotSolidCount;
            boilerTempK = Math.Clamp(MathF.Max(meanHotK, depthHeatK), 320.0f, 1150.0f);
        }
        else
        {
            boilerTempK = Math.Clamp(MathF.Max(maxSourceTemp, depthHeatK * 0.92f), 285.0f, 760.0f);
        }

        // Feedwater availability: liquid water pockets boost hydrothermal steam mass flow; dry rock has trace pore steam
        waterAvailability = waterCount > 0
            ? Math.Clamp(0.50f + (waterSupplySum * 0.22f), 0.50f, 1.30f)
            : (magmaCount > 0 ? 0.34f : 0.20f);

        int coolingVoxelCount = waterCount + iceCount;
        if (coolingVoxelCount > 0)
        {
            sinkTargetK = (sinkTempSum / coolingVoxelCount) + (fieldExhaustOffsetK * 0.12f);
            coolingCoeff = Math.Clamp(0.45f + (coolingVoxelCount * 0.04f), 0.45f, 1.10f);
        }
        else
        {
            sinkTargetK = AmbientCavernTempK + (fieldExhaustOffsetK * 0.35f);
            coolingCoeff = 0.18f;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeSteamSaturationPressureKpa(float boilerTempK, float waterAvailability)
    {
        if (boilerTempK <= BoilingTempWaterK)
        {
            float subCool = (BoilingTempWaterK - boilerTempK) / 100.0f;
            return AtmosphericPressureKpa * MathF.Exp(-3.2f * subCool);
        }

        float superheatRatio = (boilerTempK - BoilingTempWaterK) / 100.0f;
        float pressureKpa = AtmosphericPressureKpa + ((460.0f * superheatRatio + 310.0f * superheatRatio * superheatRatio) * waterAvailability);
        return Math.Clamp(pressureKpa, AtmosphericPressureKpa, MaxSteamPressureKpa);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeCondenserBackpressureKpa(float condenserTempK)
    {
        float deltaFromDesign = (condenserTempK - 310.0f) / 63.15f;
        return Math.Clamp(12.0f + (89.325f * MathF.Exp(deltaFromDesign)), 8.0f, 800.0f);
    }

    /// <summary>
    /// Shared choked-nozzle &amp; impulse-turbine thermodynamic evaluator delegated to by
    /// <c>GeothermalSteamVentEngine</c> (Cluster 1 consolidation, 0B steady-state GC).
    /// </summary>
    public static void EvaluateVentNozzleThermodynamics(
        ref float reservoirPressureKPa,
        float steamTemperatureKelvin,
        float reliefThresholdKPa,
        ref byte isReliefValveOpen,
        byte isTurbineConnected,
        float rechargePressureRateKPaPerSec,
        float dtSeconds,
        float nozzleAreaM2,
        float steamSpecificGasConstantR,
        float steamGamma,
        float turbineEfficiencyEta,
        out float massFlowRateKgPerSec,
        out float jetVelocityMps,
        out float turbinePowerOutputWatts,
        ref float turbineRpm,
        out float exhaustHeatKw,
        out float exhaustSteamKg)
    {
        reservoirPressureKPa += MathF.Max(0.0f, rechargePressureRateKPaPerSec) * dtSeconds;

        if (reservoirPressureKPa >= reliefThresholdKPa)
        {
            isReliefValveOpen = 1;
        }
        else if (isReliefValveOpen == 1 && reservoirPressureKPa < reliefThresholdKPa * 0.75f)
        {
            isReliefValveOpen = 0;
        }

        float effectiveAreaM2 = 0.0f;
        if (isTurbineConnected == 1)
        {
            effectiveAreaM2 += nozzleAreaM2;
        }
        if (isReliefValveOpen == 1)
        {
            effectiveAreaM2 += nozzleAreaM2 * 1.5f;
        }

        if (effectiveAreaM2 <= 0.0f || reservoirPressureKPa <= AtmosphericPressureKpa)
        {
            massFlowRateKgPerSec = 0.0f;
            jetVelocityMps = 0.0f;
            turbinePowerOutputWatts = 0.0f;
            turbineRpm = MathF.Max(0.0f, turbineRpm - 20.0f * dtSeconds);
            exhaustHeatKw = 0.0f;
            exhaustSteamKg = 0.0f;
            return;
        }

        float pressurePa = reservoirPressureKPa * 1000.0f;
        float sonicVelocityMps = MathF.Sqrt(steamGamma * steamSpecificGasConstantR * steamTemperatureKelvin);
        jetVelocityMps = sonicVelocityMps;

        float chokedCoefficient = MathF.Pow(
            2.0f / (steamGamma + 1.0f),
            (steamGamma + 1.0f) / (2.0f * (steamGamma - 1.0f)));
        massFlowRateKgPerSec = 0.85f * effectiveAreaM2 * pressurePa *
            MathF.Sqrt(steamGamma / (steamSpecificGasConstantR * steamTemperatureKelvin)) * chokedCoefficient;

        float pressureDrawdownRateKPa = (massFlowRateKgPerSec * 12.5f) * dtSeconds;
        reservoirPressureKPa = MathF.Max(AtmosphericPressureKpa, reservoirPressureKPa - pressureDrawdownRateKPa);

        float totalJetPowerWatts = 0.5f * massFlowRateKgPerSec * (jetVelocityMps * jetVelocityMps);
        if (isTurbineConnected == 1)
        {
            float turbineSteamPortion = nozzleAreaM2 / effectiveAreaM2;
            float turbineMassFlow = massFlowRateKgPerSec * turbineSteamPortion;
            float jetPowerWatts = 0.5f * turbineMassFlow * (jetVelocityMps * jetVelocityMps);

            turbinePowerOutputWatts = jetPowerWatts * turbineEfficiencyEta;

            float targetRpm = (jetVelocityMps / (MathF.PI * 0.40f)) * 60.0f;
            turbineRpm = float.Lerp(turbineRpm, targetRpm, 4.0f * dtSeconds);
        }
        else
        {
            turbinePowerOutputWatts = 0.0f;
            turbineRpm = MathF.Max(0.0f, turbineRpm - 25.0f * dtSeconds);
        }

        float steamSuperheatSensibleKw = massFlowRateKgPerSec * 2.02f * MathF.Max(0.0f, steamTemperatureKelvin - AmbientCavernTempK);
        float rejectedJetKw = MathF.Max(0.0f, totalJetPowerWatts - turbinePowerOutputWatts) * 0.001f;
        exhaustHeatKw = steamSuperheatSensibleKw + rejectedJetKw;
        exhaustSteamKg = massFlowRateKgPerSec * dtSeconds;
    }

    /// <summary>
    /// Injects vent nozzle exhaust enthalpy, steam mass, and bypass pressure pulse into
    /// <see cref="UnifiedPotentialField"/> (0B steady-state GC).
    /// </summary>
    public static void InjectVentExhaust(
        UnifiedPotentialField unifiedField,
        Vector3 position,
        float exhaustHeatKw,
        float exhaustSteamKg,
        float reliefOverpressureKPa = 0.0f)
    {
        if (unifiedField == null) return;
        int tx = (int)MathF.Floor(position.X);
        int ty = (int)MathF.Floor(position.Y) + 1;
        int tz = (int)MathF.Floor(position.Z);

        if (float.IsFinite(exhaustHeatKw) && exhaustHeatKw > 0.0f)
        {
            float exhaustEnthalpyJ = Math.Clamp(exhaustHeatKw * 1000.0f * FixedDeltaTime, 0.0f, 50000.0f);
            unifiedField.AddThermalEnthalpy(tx, ty, tz, exhaustEnthalpyJ);
        }

        if (float.IsFinite(exhaustSteamKg) && exhaustSteamKg > 0.0f)
        {
            unifiedField.AddFluidMass(tx, ty, tz, 0.0f, 0.0f, exhaustSteamKg);
        }

        if (float.IsFinite(reliefOverpressureKPa) && reliefOverpressureKPa > 0.0f)
        {
            unifiedField.AddElasticStress(tx, ty, tz, reliefOverpressureKPa * 1000.0f, 0.0f, 0.0f);
        }
    }
}
