using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.FluidSlurryErosion;

/// <summary>
/// Discrete 60Hz physics engine simulating multi-phase fluid-sediment transport,
/// stream power erosion, Stokes' settling, and alluvial fan terrace deposition.
/// Follows Law I (0-byte steady-state GC allocation) and Law V (deterministic derivations).
/// </summary>
public static class FluidSlurryErosionEngine
{
    public const float WaterBaseViscosityPaS = 0.001002f; // Pa*s at 20 deg C
    public const float QuartzSedimentDensityKgM3 = 2650.0f; // kg/m^3
    public const float PureWaterDensityKgM3 = 1000.0f;       // kg/m^3
    public const float Gravity = 9.80665f;                   // m/s^2
    public const float MaximumPackingFraction = 0.55f;       // Maximum solid volume fraction

    /// <summary>
    /// Computes effective slurry viscosity via Einstein-Roscoe suspension rheology.
    /// mu_slurry = mu_0 * (1 + 2.5*phi + 10.05*phi^2)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateSlurryViscosity(float suspendedMassKg, float fluidVolumeM3)
    {
        if (fluidVolumeM3 <= 0.001f || suspendedMassKg <= 0.0f)
        {
            return WaterBaseViscosityPaS;
        }

        float sedimentVolumeM3 = suspendedMassKg / QuartzSedimentDensityKgM3;
        float totalVolumeM3 = fluidVolumeM3 + sedimentVolumeM3;
        float phi = Math.Clamp(sedimentVolumeM3 / totalVolumeM3, 0.0f, MaximumPackingFraction);

        // Einstein-Roscoe quadratic polynomial
        float relativeViscosity = 1.0f + 2.5f * phi + 10.05f * (phi * phi);
        return WaterBaseViscosityPaS * relativeViscosity;
    }

    /// <summary>
    /// Calculates terminal settling velocity of sediment particles via Stokes' law:
    /// v_settle = (2/9) * ((rho_s - rho_f) * g * r^2) / mu_slurry
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateStokesSettlingVelocity(float particleRadiusMeters, float slurryViscosityPaS)
    {
        slurryViscosityPaS = Math.Max(0.0005f, slurryViscosityPaS);
        float densityDelta = QuartzSedimentDensityKgM3 - PureWaterDensityKgM3;
        float r2 = particleRadiusMeters * particleRadiusMeters;
        float vSettle = (2.0f / 9.0f) * (densityDelta * Gravity * r2) / slurryViscosityPaS;
        return Math.Clamp(vSettle, 0.00001f, 1.5f);
    }

    /// <summary>
    /// Calculates stream power carrying capacity (kg) for a given fluid depth and flow velocity:
    /// Capacity = k * (v^3 / (g * h)) * cellArea * rho_water
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateTransportCapacityKg(float flowVelocityMps, float waterDepthMeters, float cellAreaM2 = 1.0f)
    {
        if (waterDepthMeters <= 0.01f || flowVelocityMps <= 0.01f)
        {
            return 0.0f;
        }

        float v3 = flowVelocityMps * flowVelocityMps * flowVelocityMps;
        float unitStreamPower = v3 / (Gravity * Math.Max(0.05f, waterDepthMeters));
        const float CapacityFactor = 12.5f; // kg sediment per (m/s) unit stream power
        return unitStreamPower * CapacityFactor * cellAreaM2;
    }

    /// <summary>
    /// Evaluates erosion or deposition for a single cell across discrete tick dt.
    /// Strictly conserves solid mass: detached bed mass directly equals gained suspended mass.
    /// </summary>
    public static void StepCellErosionDeposition(
        ref SlurryCellState cell,
        float particleRadiusMeters,
        float dtSeconds,
        out float deltaErodedKg,
        out float deltaDepositedKg)
    {
        deltaErodedKg = 0.0f;
        deltaDepositedKg = 0.0f;

        if (cell.FluidVolumeMeters3 <= 0.01f)
        {
            // Dry cell: if any suspended silt remains, deposit immediately
            if (cell.SuspendedSiltMassKg > 0.0f)
            {
                deltaDepositedKg = cell.SuspendedSiltMassKg;
                cell.SuspendedSiltMassKg = 0.0f;
                float depositedVolume = deltaDepositedKg / QuartzSedimentDensityKgM3;
                cell.BedrockElevationMeters += depositedVolume;
            }
            cell.DynamicViscosityPaS = WaterBaseViscosityPaS;
            return;
        }

        // 1. Update slurry dynamic viscosity
        cell.DynamicViscosityPaS = CalculateSlurryViscosity(cell.SuspendedSiltMassKg, cell.FluidVolumeMeters3);

        // 2. Compute sediment transport capacity
        float waterDepth = cell.FluidVolumeMeters3; // 1m^2 unit cell
        float capacityKg = CalculateTransportCapacityKg(cell.FlowVelocityMps, waterDepth);

        // 3. Compute Stokes settling velocity
        float vSettle = CalculateStokesSettlingVelocity(particleRadiusMeters, cell.DynamicViscosityPaS);

        // 4. Detachment or Deposition
        if (cell.SuspendedSiltMassKg < capacityKg)
        {
            // Stream under-saturated: erode bed rock/sediment
            float deficitKg = capacityKg - cell.SuspendedSiltMassKg;
            const float DetachmentRate = 0.25f; // fraction per second
            float erodeAmountKg = Math.Min(deficitKg * DetachmentRate * dtSeconds, 25.0f);

            deltaErodedKg = erodeAmountKg;
            cell.SuspendedSiltMassKg += erodeAmountKg;
            float erodedBedVolume = erodeAmountKg / QuartzSedimentDensityKgM3;
            cell.BedrockElevationMeters -= erodedBedVolume;
        }
        else
        {
            // Stream over-saturated: precipitate silt onto bed
            float excessKg = cell.SuspendedSiltMassKg - capacityKg;
            float settlingFraction = Math.Clamp((vSettle / Math.Max(0.1f, waterDepth)) * dtSeconds, 0.0f, 1.0f);
            float depositAmountKg = Math.Min(excessKg, cell.SuspendedSiltMassKg * settlingFraction);

            deltaDepositedKg = depositAmountKg;
            cell.SuspendedSiltMassKg -= depositAmountKg;
            float depositedBedVolume = depositAmountKg / QuartzSedimentDensityKgM3;
            cell.BedrockElevationMeters += depositedBedVolume;
        }
    }

    /// <summary>
    /// Processes an array of slurry cells along a canyon-to-basin reach,
    /// tracking mass balance and profiling alluvial fan cones at deceleration zones.
    /// Zero steady-state heap allocations.
    /// </summary>
    public static void SimulateReaches(
        Span<SlurryCellState> reachCells,
        float particleRadiusMeters,
        float dtSeconds,
        Span<AlluvialFanConeDescriptor> outCones,
        out int coneCount,
        out SlurryTelemetry telemetry)
    {
        telemetry = default;
        coneCount = 0;

        float totalViscosity = 0.0f;
        float maxSuspension = 0.0f;
        ushort activeFlows = 0;

        for (int i = 0; i < reachCells.Length; i++)
        {
            ref var cell = ref reachCells[i];

            StepCellErosionDeposition(
                ref cell,
                particleRadiusMeters,
                dtSeconds,
                out float eroded,
                out float deposited);

            telemetry.TotalErodedMassKg += eroded;
            telemetry.TotalDepositedMassKg += deposited;

            if (cell.FlowVelocityMps > 0.05f && cell.FluidVolumeMeters3 > 0.01f)
            {
                activeFlows++;
                totalViscosity += cell.DynamicViscosityPaS;

                float phi = (cell.SuspendedSiltMassKg / QuartzSedimentDensityKgM3) /
                            (cell.FluidVolumeMeters3 + (cell.SuspendedSiltMassKg / QuartzSedimentDensityKgM3));
                if (phi > maxSuspension)
                {
                    maxSuspension = phi;
                }
            }

            // Detect alluvial fan formation: sudden deceleration into wide basin with active deposition
            if (i > 0 && reachCells[i - 1].FlowVelocityMps > 1.5f && cell.FlowVelocityMps < 0.6f && deposited > 0.0005f)
            {
                if (coneCount < outCones.Length)
                {
                    ref var cone = ref outCones[coneCount];
                    cone.ConeIdentifier = (uint)(i * 7919 + 1337);
                    cone.OriginVoxelX = (ushort)i;
                    cone.OriginVoxelZ = 0;
                    cone.ApexElevationMeters = cell.BedrockElevationMeters;
                    cone.FanRadiusMeters = Math.Max(2.0f, deposited * 0.15f);
                    cone.AccumulatedSiltVolume += deposited / QuartzSedimentDensityKgM3;
                    // Mineral-rich alluvial silt gives a 1.0 -> 3.2x crop fertility modifier
                    cone.SoilFertilityModifier = Math.Clamp(1.0f + cone.AccumulatedSiltVolume * 2.2f, 1.0f, 3.5f);
                    cone.DepositionSlopeDeg = 4.5f;
                    coneCount++;
                }
            }
        }

        telemetry.ActiveFlowCellCount = activeFlows;
        telemetry.DepositionFanCount = (ushort)coneCount;
        telemetry.MeanViscosityPaS = activeFlows > 0 ? totalViscosity / activeFlows : WaterBaseViscosityPaS;
        telemetry.PeakSuspensionRatio = maxSuspension;
    }
}
