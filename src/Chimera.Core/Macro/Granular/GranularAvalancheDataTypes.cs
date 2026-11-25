// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Granular
// File: GranularAvalancheDataTypes.cs
// Purpose: Unmanaged data types for 3D granular debris flow, angle of repose,
//          mass conservation, and talus apron slope descriptors.
// ============================================================================

using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Granular
{
    /// <summary>
    /// Unmanaged cellular state for discrete 3D granular column physics and angle of repose.
    /// Pack = 4, exactly 24 bytes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct GranularCellState
    {
        public float GranularVolumeM3;       // Volume of loose particulate media (m^3)
        public float SurfaceElevationMeters; // Top surface height = Bedrock + GranularVolume
        public float FlowVelocityMps;        // Sliding debris velocity (m/s)
        public float InternalFrictionDeg;    // Angle of repose phi (30 deg to 45 deg)
        public ushort MaterialId;            // Particulate material (Gravel, Sand, Rubble)
        public byte IsInMotion;              // 1 if active avalanching, 0 if static equilibrium
        public byte Reserved;                // Alignment padding
        public uint CellId;                  // Spatial identifier
    }

    /// <summary>
    /// Telemetry record emitted per granular cascade evaluation step.
    /// Pack = 4, exactly 16 bytes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct AvalancheTelemetry
    {
        public float TotalDisplacedVolumeM3; // Cumulative volume transported downhill
        public float PeakKineticImpactForceN;// Maximum dynamic impact force registered (N)
        public float MeanSlumpVelocityMps;   // Average sliding velocity across active cells
        public ushort ActiveAvalancheCells;  // Cells currently sliding
        public ushort TalusApronCount;       // Formed steady-state talus aprons
    }

    /// <summary>
    /// Physical descriptor of a stabilized talus slope apron at the foot of an excavation.
    /// Pack = 4, exactly 24 bytes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct TalusSlopeApronDescriptor
    {
        public float ToeElevationMeters;     // Lowest point where granular slide terminates
        public float ApronLengthMeters;      // Horizontal run of the deposited debris cone
        public float SettledReposeAngleDeg;  // Observed final slope angle
        public float TotalStoredVolumeM3;    // Total loose aggregate in apron
        public ushort ApexCellIndex;         // Origin cell where slide started
        public ushort ToeCellIndex;          // Termination cell
        public uint ApronIdentifier;         // Unique ID
    }
}
