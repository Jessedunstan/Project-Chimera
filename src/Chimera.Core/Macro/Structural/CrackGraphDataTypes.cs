// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Structural
// File: CrackGraphDataTypes.cs
// Purpose: Unmanaged data structures for discrete 60Hz micro-voxel structural
//          crack lattice propagation and acoustic micro-seismic emissions.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Structural;

/// <summary>
/// Unmanaged node in the micro-voxel structural crack lattice graph.
/// Pack = 4, exactly 32 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrackLatticeNode
{
    public Vector3 VoxelPosition;        // 12 bytes: spatial coordinates
    public float TensileStressPascals;   // 4 bytes: current local tensile stress
    public float DamageAccumulation;     // 4 bytes: 0.0 (pristine) -> 1.0 (severed)
    public float AcousticBurstEnergyJoules;// 4 bytes: energy released during fracture step
    public uint LastBurstTick;           // 4 bytes: discrete tick when last acoustic burst released
    public byte NeighborBitmask;         // 1 byte: 6-connected neighbor connectivity
    public byte CrackState;              // 1 byte: 0: Intact, 1: MicroCrack, 2: Bifurcated, 3: Cleaved
    public ushort Reserved;              // 2 bytes: alignment padding
}

/// <summary>
/// Telemetry record emitted per crack propagation evaluation step.
/// Pack = 4, exactly 20 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrackPropagationTelemetry
{
    public float PeakTensileStressPascals; // Maximum stress observed in graph
    public float TotalAcousticEnergyReleased;// Sum of acoustic impulse energy (J)
    public float MeanCrackVelocityMps;     // Dynamic crack extension speed
    public ushort ActiveCrackCount;        // Nodes with active crack extension
    public ushort CleavedNodeCount;        // Nodes that have completely fractured
    public uint EvaluatedNodeCount;        // Total nodes processed in step
}

/// <summary>
/// Descriptor of a propagating macro-fracture fault line across voxels.
/// Pack = 4, exactly 32 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MacroFractureFaultDescriptor
{
    public Vector3 OriginCentroid;       // 12 bytes: centroid of initiation
    public Vector3 PropagationVector;    // 12 bytes: primary shear/cleavage direction
    public float TotalFaultLengthMeters; // 4 bytes: cumulative crack tip path
    public float CriticalStressRatio;    // 4 bytes: sigma / sigma_c (> 1.0 triggers cleavage)
}
