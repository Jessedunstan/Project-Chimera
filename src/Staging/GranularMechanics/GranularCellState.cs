using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.GranularMechanics;

/// <summary>
/// Bitwise status flags for unmanaged granular continuum cells.
/// </summary>
[Flags]
public enum GranularCellFlags : byte
{
    None = 0,
    Active = 1 << 0,      // Non-zero shear rate or kinetic velocity
    Yielded = 1 << 1,     // Shear stress exceeds Mohr-Coulomb failure criterion
    Liquefied = 1 << 2,   // Effective stress <= 0 due to excess pore water pressure
    Settled = 1 << 3      // Mechanically stable below angle of repose
}

/// <summary>
/// Unmanaged 24-byte struct representing the granular continuum state of quarry rubble, gravel, and talus sediment.
/// Designed for 0 GC allocations, SIMD vectorization, and L1 cache efficiency.
/// Pack = 4, Size = 24.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 24)]
public struct GranularCellState : IEquatable<GranularCellState>
{
    public ushort MaterialId;              // 2 bytes: Dwarf Fortress material index
    public byte InternalFrictionAngleDeg;  // 1 byte: Internal angle of friction phi (e.g. 38 deg for angular granite)
    public byte GrainPackingFraction;      // 1 byte: Packing density 0..255 (0.0 = loose aerated, 1.0 = random close pack 0.64)
    public float EffectiveStressKPa;       // 4 bytes: Normal stress minus pore-water pressure: sigma'_n = sigma_n - u
    public float ShearStrainRate;          // 4 bytes: Flow shear rate gamma_dot (s^-1)
    public float MeanGrainDiameterMm;      // 4 bytes: Particle diameter d_p in mm (2mm sand up to 500mm boulders)
    public float CohesionKPa;              // 4 bytes: Apparent capillary cohesion c(moisture, silt)
    public byte SegregationDisplacement;   // 1 byte: Net vertical drift offset for Brazil Nut segregation
    public GranularCellFlags Flags;        // 1 byte: Active, Yielded, Liquefied, Settled
    public ushort Padding;                 // 2 bytes: Alignment to 24 bytes

    public static readonly GranularCellState Air = new()
    {
        MaterialId = (ushort)Chimera.Core.Macro.Materials.MaterialId.None,
        InternalFrictionAngleDeg = 0,
        GrainPackingFraction = 0,
        EffectiveStressKPa = 0f,
        ShearStrainRate = 0f,
        MeanGrainDiameterMm = 0f,
        CohesionKPa = 0f,
        SegregationDisplacement = 0,
        Flags = GranularCellFlags.None,
        Padding = 0
    };

    public bool IsAir => MaterialId == (ushort)Chimera.Core.Macro.Materials.MaterialId.None;
    public bool IsYielded => (Flags & GranularCellFlags.Yielded) != 0;
    public bool IsLiquefied => (Flags & GranularCellFlags.Liquefied) != 0;
    public bool IsSettled => (Flags & GranularCellFlags.Settled) != 0;

    public float PackingFraction01 => GrainPackingFraction / 255.0f;
    public float FrictionAngleRad => InternalFrictionAngleDeg * (MathF.PI / 180.0f);

    public bool Equals(GranularCellState other) =>
        MaterialId == other.MaterialId &&
        InternalFrictionAngleDeg == other.InternalFrictionAngleDeg &&
        GrainPackingFraction == other.GrainPackingFraction &&
        EffectiveStressKPa.Equals(other.EffectiveStressKPa) &&
        ShearStrainRate.Equals(other.ShearStrainRate) &&
        MeanGrainDiameterMm.Equals(other.MeanGrainDiameterMm) &&
        CohesionKPa.Equals(other.CohesionKPa) &&
        SegregationDisplacement == other.SegregationDisplacement &&
        Flags == other.Flags;

    public override bool Equals(object? obj) => obj is GranularCellState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MaterialId, InternalFrictionAngleDeg, EffectiveStressKPa, MeanGrainDiameterMm);
}
