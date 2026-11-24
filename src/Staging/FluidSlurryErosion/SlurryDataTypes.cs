using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.FluidSlurryErosion;

/// <summary>
/// Unmanaged cellular state for multi-phase fluid-sediment transport.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SlurryCellState
{
    public float FluidVolumeMeters3;    // Liquid water volume in cell (m^3)
    public float SuspendedSiltMassKg;   // Suspended sediment mass (kg)
    public float BedrockElevationMeters;// Local solid bed height (m)
    public float FlowVelocityMps;       // Horizontal fluid speed (m/s)
    public float DynamicViscosityPaS;   // Slurry viscosity (Pa*s)
    public byte SedimentCategory;       // 0: Clay, 1: Silt, 2: Sand, 3: Gravel
    public byte IsSaturated;            // 1 if submerged
    public ushort Reserved;             // Alignment padding to 24 bytes
}

/// <summary>
/// Telemetry record emitted per simulation step for audio/visual presentation feedback.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SlurryTelemetry
{
    public float TotalErodedMassKg;     // Cumulative mass detached from solid bed
    public float TotalDepositedMassKg;  // Cumulative mass precipitated as alluvium
    public float PeakSuspensionRatio;   // Maximum volumetric sediment fraction phi
    public float MeanViscosityPaS;      // Average fluid viscosity across active cells
    public ushort ActiveFlowCellCount;  // Cells with moving slurry
    public ushort DepositionFanCount;   // Identified active alluvial cones
}

/// <summary>
/// Descriptor of an alluvial sediment fan/cone formed at subterranean river mouths.
/// Pack = 4, exactly 28 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AlluvialFanConeDescriptor
{
    public float ApexElevationMeters;   // Elevation where canyon meets wide basin
    public float FanRadiusMeters;       // Radial extent of sediment spread
    public float AccumulatedSiltVolume; // Total fertile farming substrate volume (m^3)
    public float SoilFertilityModifier; // Nutrient modifier for subterranean crops (1.0 -> 3.5)
    public float DepositionSlopeDeg;    // Characteristic cone slope angle (typically 2-8 deg)
    public ushort OriginVoxelX;         // Voxel coordinate X
    public ushort OriginVoxelZ;         // Voxel coordinate Z
    public uint ConeIdentifier;         // Unique 32-bit ID
}
