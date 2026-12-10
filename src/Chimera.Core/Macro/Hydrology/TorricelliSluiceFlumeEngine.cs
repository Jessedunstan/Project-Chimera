// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Hydrology
// File: TorricelliSluiceFlumeEngine.cs
// Purpose: Dwarf Fortress 0-7 Sluice Dam, Orifice Efflux & Dynamic Timber Flume Hydraulics.
//          Simulates Torricelli orifice discharge (v = sqrt(2*g*Delta_h)), volumetric flux (Q = Cd*A*v),
//          Manning open-channel chute flow, and downstream alluvial silt farm canal irrigation
//          with 0-byte steady-state GC allocation across 60Hz discrete ticks (Laws I, IV, V, VIII, IX & XI).
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Hydrology;

/// <summary>
/// Unmanaged blittable state tracking an individual discrete timber flume chute segment.
/// Pack = 4, 28 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct FlumeChuteSegmentState
{
    /// <summary>Discrete voxel world position of the flume water volume.</summary>
    public Vector3 Position;                   // 12 bytes

    /// <summary>Local water flow depth in meters (0.0m to 1.0m).</summary>
    public float WaterDepthMeters;              // 4 bytes

    /// <summary>Advective flow velocity down the chute in meters per second.</summary>
    public float FlowVelocityMetersPerSecond;   // 4 bytes

    /// <summary>Volumetric flow rate passing through this segment in cubic meters per second (m^3/s).</summary>
    public float VolumetricFlowM3S;             // 4 bytes

    /// <summary>Flag indicating whether water is currently actively flowing (1 = active, 0 = drained).</summary>
    public byte IsActive;                       // 1 byte

    /// <summary>Flag indicating whether this segment delivers fluid directly to the alluvial canal (1 = delivery, 0 = conduit).</summary>
    public byte IsAlluvialDelivery;             // 1 byte

    /// <summary>Discrete Dwarf Fortress 0-7 fluid level for voxel rendering.</summary>
    public byte FluidLevel0To7;                 // 1 byte

    /// <summary>Explicit alignment padding byte.</summary>
    public byte _pad0;                          // 1 byte
}

/// <summary>
/// Unmanaged blittable state tracking the Torricelli hydraulic sluice gate and flume system.
/// Pack = 4, 60 bytes exact.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TorricelliFlumeEngineState
{
    /// <summary>World position of the sluice gate throat.</summary>
    public Vector3 GatePosition;                // 12 bytes

    /// <summary>Hydrostatic water head height in the upstream reservoir in meters.</summary>
    public float ReservoirHeadMeters;           // 4 bytes

    /// <summary>Downstream tailwater head height in meters.</summary>
    public float DownstreamHeadMeters;          // 4 bytes

    /// <summary>Normalized gate aperture fraction [0.0 = sealed, 1.0 = fully open].</summary>
    public float ApertureFraction;              // 4 bytes

    /// <summary>Physical gate width in meters.</summary>
    public float GateWidthMeters;               // 4 bytes

    /// <summary>Physical gate height in meters.</summary>
    public float GateHeightMeters;              // 4 bytes

    /// <summary>Discharge coefficient Cd (typically 0.60 to 0.65 for sharp-crested sluices).</summary>
    public float DischargeCoefficient;          // 4 bytes

    /// <summary>Calculated Torricelli efflux jet velocity v = sqrt(2*g*Delta_h) in m/s.</summary>
    public float JetEffluxVelocity;             // 4 bytes

    /// <summary>Calculated volumetric discharge rate Q = Cd * A * v in m^3/s.</summary>
    public float VolumetricDischargeRateM3S;    // 4 bytes

    /// <summary>Cumulative volume discharged through the gate in cubic meters.</summary>
    public float TotalVolumeDischargedM3;       // 4 bytes

    /// <summary>Bed slope gradient of the timber flume chute (m/m).</summary>
    public float FlumeSlope;                    // 4 bytes

    /// <summary>Manning roughness coefficient n (nominal 0.012 for planed timber).</summary>
    public float ManningRoughness;              // 4 bytes

    /// <summary>Physical blade state (1 = lifted open, 0 = seated closed).</summary>
    public byte IsBladeLifted;                  // 1 byte

    /// <summary>Number of active flume chute segments.</summary>
    public byte SegmentCount;                   // 1 byte

    /// <summary>Explicit alignment padding bytes.</summary>
    public byte _pad0;                          // 1 byte
    public byte _pad1;                          // 1 byte
}

/// <summary>
/// Pure C# Torricelli Orifice Efflux & Open-Channel Timber Flume Simulation Engine.
/// Governs high-speed fluid jet exit velocities, open-channel Manning advection,
/// reservoir mass conservation, and alluvial irrigation delivery with 0-byte steady-state GC allocation.
/// </summary>
public static class TorricelliSluiceFlumeEngine
{
    public const float Gravity = 9.80665f;
    public const float DefaultDischargeCoefficient = 0.62f;
    public const float PlanedTimberManningRoughness = 0.012f;
    public const float NominalFlumeBedSlope = 0.02f;
    public const float ReservoirSurfaceAreaM2 = 6.0f;

    /// <summary>
    /// Creates a default Torricelli sluice flume state initialized at the given gate position.
    /// </summary>
    public static TorricelliFlumeEngineState CreateDefault(Vector3 gatePosition)
    {
        return new TorricelliFlumeEngineState
        {
            GatePosition = gatePosition,
            ReservoirHeadMeters = 3.0f, // 3 blocks of upstream hydrostatic water
            DownstreamHeadMeters = 0.0f,
            ApertureFraction = 0.0f,   // initially closed
            GateWidthMeters = 1.0f,
            GateHeightMeters = 1.5f,
            DischargeCoefficient = DefaultDischargeCoefficient,
            JetEffluxVelocity = 0.0f,
            VolumetricDischargeRateM3S = 0.0f,
            TotalVolumeDischargedM3 = 0.0f,
            FlumeSlope = NominalFlumeBedSlope,
            ManningRoughness = PlanedTimberManningRoughness,
            IsBladeLifted = 0,
            SegmentCount = 3,
            _pad0 = 0,
            _pad1 = 0
        };
    }

    /// <summary>
    /// Computes Torricelli orifice efflux velocity via v = sqrt(2 * g * Delta_h).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateTorricelliEffluxVelocity(float deltaHeadMeters)
    {
        if (deltaHeadMeters <= 0.0001f)
            return 0.0f;

        return MathF.Sqrt(2.0f * Gravity * deltaHeadMeters);
    }

    /// <summary>
    /// Computes volumetric discharge flow rate through the sluice gate aperture via Torricelli orifice equation:
    /// Q = Cd * A_effective * sqrt(2 * g * Delta_h)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateVolumetricDischarge(
        float apertureFraction,
        float gateWidthMeters,
        float gateHeightMeters,
        float deltaHeadMeters,
        float dischargeCoefficient = DefaultDischargeCoefficient)
    {
        if (apertureFraction <= 0.001f || deltaHeadMeters <= 0.0001f)
            return 0.0f;

        float effectiveArea = gateWidthMeters * (gateHeightMeters * Math.Clamp(apertureFraction, 0.0f, 1.0f));
        float velocity = CalculateTorricelliEffluxVelocity(deltaHeadMeters);

        return dischargeCoefficient * effectiveArea * velocity;
    }

    /// <summary>
    /// Computes open-channel normal flow velocity down the timber flume chute using Manning's equation:
    /// v = (1 / n) * R_h^(2/3) * S^(1/2)
    /// where R_h = (W * y) / (W + 2*y).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateManningVelocity(
        float depthMeters,
        float widthMeters = 1.0f,
        float bedSlope = NominalFlumeBedSlope,
        float manningRoughness = PlanedTimberManningRoughness)
    {
        if (depthMeters <= 0.001f || widthMeters <= 0.001f || bedSlope <= 0.00001f)
            return 0.0f;

        float wettedArea = widthMeters * depthMeters;
        float wettedPerimeter = widthMeters + (2.0f * depthMeters);
        float hydraulicRadius = wettedArea / wettedPerimeter;

        float rhTwoThirds = MathF.Pow(hydraulicRadius, 2.0f / 3.0f);
        float slopeSquareRoot = MathF.Sqrt(bedSlope);

        return (1.0f / manningRoughness) * rhTwoThirds * slopeSquareRoot;
    }

    /// <summary>
    /// Steps the Torricelli hydraulic sluice flume discharge at 60Hz.
    /// Evaluates reservoir drawdown, orifice jet velocity, and cascades fluid packets down the timber flume chute.
    /// Follows Law I (0 steady-state allocations) and Law V (deterministic derivations).
    /// </summary>
    public static void StepFlumeHydraulics(
        ref TorricelliFlumeEngineState flume,
        Span<FlumeChuteSegmentState> segments,
        float dtSeconds = 1.0f / 60.0f)
    {
        float deltaH = MathF.Max(0.0f, flume.ReservoirHeadMeters - flume.DownstreamHeadMeters);

        if (flume.ApertureFraction > 0.001f && deltaH > 0.0001f)
        {
            flume.JetEffluxVelocity = CalculateTorricelliEffluxVelocity(deltaH);
            flume.VolumetricDischargeRateM3S = CalculateVolumetricDischarge(
                flume.ApertureFraction,
                flume.GateWidthMeters,
                flume.GateHeightMeters,
                deltaH,
                flume.DischargeCoefficient);

            // Upstream reservoir drawdown (mass conservation)
            float volumeDischargedThisTick = flume.VolumetricDischargeRateM3S * dtSeconds;
            float headDrop = volumeDischargedThisTick / ReservoirSurfaceAreaM2;
            flume.ReservoirHeadMeters = MathF.Max(0.0f, flume.ReservoirHeadMeters - headDrop);
            flume.TotalVolumeDischargedM3 += volumeDischargedThisTick;

            flume.IsBladeLifted = (byte)(flume.ApertureFraction >= 0.20f ? 1 : 0);
        }
        else
        {
            flume.JetEffluxVelocity = 0.0f;
            flume.VolumetricDischargeRateM3S = 0.0f;
            flume.IsBladeLifted = 0;
        }

        if (segments.IsEmpty)
            return;

        // Propagate water packets along the flume chute
        if (flume.VolumetricDischargeRateM3S > 0.001f)
        {
            // Inflow depth from continuity: y = Q / (W * v)
            float effectiveV = MathF.Max(1.0f, flume.JetEffluxVelocity * 0.5f);
            float targetInflowDepth = Math.Clamp(flume.VolumetricDischargeRateM3S / (flume.GateWidthMeters * effectiveV), 0.15f, 1.0f);

            // Segment 0 (inlet directly downstream of gate)
            ref var seg0 = ref segments[0];
            seg0.WaterDepthMeters = MathF.Min(1.0f, seg0.WaterDepthMeters + (targetInflowDepth - seg0.WaterDepthMeters) * MathF.Min(1.0f, 15.0f * dtSeconds));
            seg0.FlowVelocityMetersPerSecond = CalculateManningVelocity(seg0.WaterDepthMeters, flume.GateWidthMeters, flume.FlumeSlope, flume.ManningRoughness);
            seg0.VolumetricFlowM3S = seg0.WaterDepthMeters * flume.GateWidthMeters * seg0.FlowVelocityMetersPerSecond;
            seg0.IsActive = 1;
            seg0.FluidLevel0To7 = (byte)Math.Clamp((int)MathF.Round(seg0.WaterDepthMeters * 7.0f), 1, 7);

            // Successive chute segments
            for (int i = 1; i < segments.Length; i++)
            {
                ref var prev = ref segments[i - 1];
                ref var curr = ref segments[i];

                float targetDepth = prev.WaterDepthMeters * 0.96f; // slight frictional attenuation
                curr.WaterDepthMeters = MathF.Min(1.0f, curr.WaterDepthMeters + (targetDepth - curr.WaterDepthMeters) * MathF.Min(1.0f, 12.0f * dtSeconds));
                curr.FlowVelocityMetersPerSecond = CalculateManningVelocity(curr.WaterDepthMeters, flume.GateWidthMeters, flume.FlumeSlope, flume.ManningRoughness);
                curr.VolumetricFlowM3S = curr.WaterDepthMeters * flume.GateWidthMeters * curr.FlowVelocityMetersPerSecond;
                curr.IsActive = (byte)(curr.WaterDepthMeters > 0.02f ? 1 : 0);
                curr.FluidLevel0To7 = (byte)Math.Clamp((int)MathF.Round(curr.WaterDepthMeters * 7.0f), 1, 7);

                if (i == segments.Length - 1)
                {
                    curr.IsAlluvialDelivery = (byte)(curr.IsActive != 0 ? 1 : 0);
                }
            }
        }
        else
        {
            // Gate closed: water recedes and flume chute drains
            for (int i = 0; i < segments.Length; i++)
            {
                ref var seg = ref segments[i];
                seg.WaterDepthMeters = MathF.Max(0.0f, seg.WaterDepthMeters - 2.0f * dtSeconds);
                seg.FlowVelocityMetersPerSecond *= MathF.Max(0.0f, 1.0f - 4.0f * dtSeconds);
                seg.VolumetricFlowM3S = seg.WaterDepthMeters * flume.GateWidthMeters * seg.FlowVelocityMetersPerSecond;
                seg.IsActive = (byte)(seg.WaterDepthMeters > 0.02f ? 1 : 0);
                seg.FluidLevel0To7 = (byte)Math.Clamp((int)MathF.Round(seg.WaterDepthMeters * 7.0f), 0, 7);

                if (i == segments.Length - 1 && seg.WaterDepthMeters <= 0.02f)
                {
                    seg.IsAlluvialDelivery = 0;
                }
            }
        }
    }

    /// <summary>
    /// Applies in-world voxel synchronizations: updates bronze gate blade displacement,
    /// flume chute fluid levels, and downstream alluvial canal/silt bed irrigation.
    /// </summary>
    public static void ApplyFlumeVoxelUpdates(
        in TorricelliFlumeEngineState flume,
        ReadOnlySpan<FlumeChuteSegmentState> segments,
        VoxelWorld world,
        int damX,
        int surfaceY,
        int damZ,
        int farmX,
        int farmZ)
    {
        ArgumentNullException.ThrowIfNull(world);

        // 1. Sluice Gate Blade Vertical Actuation:
        // When lifted, bronze gate blade raises open allowing water jet to emerge
        if (flume.IsBladeLifted != 0)
        {
            world.SetVoxel(damX, surfaceY + 1, damZ, Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 293, fluidDepth: 7));
        }
        else
        {
            world.SetVoxel(damX, surfaceY + 1, damZ, Voxel.CreateSolid(MaterialId.MetalBronze));
        }

        // 2. Downstream Timber Flume Chute Voxels (damX - 1 to damX - 3)
        for (int i = 0; i < segments.Length; i++)
        {
            ref readonly var seg = ref segments[i];
            int chuteX = damX - (i + 1);

            if (seg.IsActive != 0 && seg.FluidLevel0To7 > 0)
            {
                world.SetVoxel(chuteX, surfaceY + 1, damZ, Voxel.CreateFluid(MaterialId.LiquidWater, 293, seg.FluidLevel0To7));
            }
            else
            {
                world.SetVoxel(chuteX, surfaceY + 1, damZ, Voxel.Air);
            }
        }

        // 3. Downstream Alluvial Irrigation Canal (farmX to farmX - 2) & Fertile Silt Beds
        if (!segments.IsEmpty && segments[^1].IsAlluvialDelivery != 0)
        {
            for (int dx = 0; dx <= 2; dx++)
            {
                int cx = farmX - dx;

                // Canal feeder maintains active flowing water
                world.SetVoxel(cx, surfaceY + 1, farmZ, Voxel.CreateFluid(MaterialId.LiquidWater, temperatureK: 293, fluidDepth: 7));

                // Adjacent alluvial beds receive continuous mineral silt irrigation
                for (int dz = -1; dz <= 1; dz += 2)
                {
                    int bz = farmZ + dz;
                    var bedVoxel = world.GetVoxel(cx, surfaceY, bz);
                    if (bedVoxel.Material == MaterialId.SoilSilt)
                    {
                        world.SetVoxel(cx, surfaceY, bz, bedVoxel.WithMudSilt(MudSiltDepth.ArableSporeSoil));
                    }
                }
            }
        }
    }
}
