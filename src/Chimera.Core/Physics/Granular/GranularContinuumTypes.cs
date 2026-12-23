using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics.Granular;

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

    public readonly bool IsAir => MaterialId == (ushort)Chimera.Core.Macro.Materials.MaterialId.None;
    public readonly bool IsYielded => (Flags & GranularCellFlags.Yielded) != 0;
    public readonly bool IsLiquefied => (Flags & GranularCellFlags.Liquefied) != 0;
    public readonly bool IsSettled => (Flags & GranularCellFlags.Settled) != 0;

    public readonly float PackingFraction01 => GrainPackingFraction / 255.0f;
    public readonly float FrictionAngleRad => InternalFrictionAngleDeg * (MathF.PI / 180.0f);

    public readonly bool Equals(GranularCellState other) =>
        MaterialId == other.MaterialId &&
        InternalFrictionAngleDeg == other.InternalFrictionAngleDeg &&
        GrainPackingFraction == other.GrainPackingFraction &&
        EffectiveStressKPa.Equals(other.EffectiveStressKPa) &&
        ShearStrainRate.Equals(other.ShearStrainRate) &&
        MeanGrainDiameterMm.Equals(other.MeanGrainDiameterMm) &&
        CohesionKPa.Equals(other.CohesionKPa) &&
        SegregationDisplacement == other.SegregationDisplacement &&
        Flags == other.Flags;

    public override readonly bool Equals(object? obj) => obj is GranularCellState other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(MaterialId, InternalFrictionAngleDeg, EffectiveStressKPa, MeanGrainDiameterMm);
}

/// <summary>
/// High-performance unmanaged Mohr-Coulomb continuum solver for granular media.
/// Computes shear yield envelopes, apparent moisture cohesion, pore-water liquefaction,
/// and angle-of-repose slope equilibrium with zero heap allocations.
/// </summary>
public static class MohrCoulombSolver
{
    public const float Gravity = 9.81f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeShearYieldStrength(float cohesionKPa, float effectiveStressKPa, byte frictionAngleDeg)
    {
        float sigmaEffective = MathF.Max(0.0f, effectiveStressKPa);
        float phiRad = frictionAngleDeg * (MathF.PI / 180.0f);
        float tanPhi = MathF.Tan(phiRad);
        return cohesionKPa + (sigmaEffective * tanPhi);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluatesShearFailure(
        float appliedShearKPa,
        float cohesionKPa,
        float normalStressKPa,
        float poreWaterPressureKPa,
        byte frictionAngleDeg,
        out float yieldDeficitKPa)
    {
        float effectiveStress = MathF.Max(0.0f, normalStressKPa - poreWaterPressureKPa);
        float yieldStrength = ComputeShearYieldStrength(cohesionKPa, effectiveStress, frictionAngleDeg);

        yieldDeficitKPa = appliedShearKPa - yieldStrength;
        return yieldDeficitKPa > 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeApparentCohesion(float moisture01, byte siltLevel03, float baseCohesionKPa = 12.0f)
    {
        float siltMultiplier = 1.0f + (siltLevel03 * 0.5f);

        if (moisture01 <= 0.02f)
        {
            return 0.1f * siltMultiplier;
        }
        if (moisture01 < 0.35f)
        {
            float t = moisture01 / 0.35f;
            return baseCohesionKPa * t * siltMultiplier;
        }
        if (moisture01 <= 0.65f)
        {
            return baseCohesionKPa * siltMultiplier;
        }

        float satT = MathF.Min(1.0f, (moisture01 - 0.65f) / 0.35f);
        return MathF.Max(0.05f, (baseCohesionKPa * (1.0f - (satT * 0.95f))) * siltMultiplier);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateLiquefaction(float normalStressKPa, float poreWaterPressureKPa, float moisture01)
    {
        float effectiveStress = normalStressKPa - poreWaterPressureKPa;
        return effectiveStress <= 0.05f && moisture01 >= 0.70f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSlopeUnstable(float heightDeltaMeters, float horizontalDistanceMeters, byte reposeAngleDeg)
    {
        if (horizontalDistanceMeters <= 0.0001f) return heightDeltaMeters > 0f;

        float slopeTan = MathF.Abs(heightDeltaMeters) / horizontalDistanceMeters;
        float reposeRad = reposeAngleDeg * (MathF.PI / 180.0f);
        float reposeTan = MathF.Tan(reposeRad);

        return slopeTan > reposeTan;
    }
}

/// <summary>
/// Unmanaged kinetic sieving and granular segregation kernel (The Brazil Nut Effect).
/// Zero heap allocations.
/// </summary>
public static class KineticSievingKernel
{
    public const float GravitationalAccel = 9.81f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeVerticalSegregationVelocity(
        float particleDiameterMm,
        float meanBedDiameterMm,
        float vibrationalAccelerationMs2,
        float bedPackingFraction01)
    {
        float dimensionlessAccelGamma = vibrationalAccelerationMs2 / GravitationalAccel;
        if (dimensionlessAccelGamma <= 1.05f)
        {
            return 0.0f;
        }

        float diameterRatio = particleDiameterMm / MathF.Max(0.1f, meanBedDiameterMm);
        float dilationMobility = MathF.Max(0.05f, 1.0f - bedPackingFraction01);

        if (diameterRatio > 1.0f)
        {
            float excessRatio = MathF.Min(10.0f, diameterRatio - 1.0f);
            float upwardDrift = 0.4f * excessRatio * (dimensionlessAccelGamma - 1.0f) * dilationMobility;
            return MathF.Min(5.0f, upwardDrift);
        }
        if (diameterRatio < 1.0f)
        {
            float deficitRatio = 1.0f - diameterRatio;
            float downwardPercolation = -0.4f * deficitRatio * (dimensionlessAccelGamma - 1.0f) * dilationMobility;
            return MathF.Max(-5.0f, downwardPercolation);
        }

        return 0.0f;
    }

    public static void StepColumnSegregation(
        Span<GranularCellState> columnCells,
        float vibrationalAccelMs2,
        float dtSeconds)
    {
        if (columnCells.Length <= 1) return;

        float totalDiameter = 0f;
        int activeCount = 0;
        for (int i = 0; i < columnCells.Length; i++)
        {
            if (!columnCells[i].IsAir)
            {
                totalDiameter += columnCells[i].MeanGrainDiameterMm;
                activeCount++;
            }
        }

        if (activeCount <= 1) return;
        float meanDiameter = totalDiameter / activeCount;

        for (int y = 0; y < columnCells.Length - 1; y++)
        {
            ref GranularCellState lower = ref columnCells[y];
            ref GranularCellState upper = ref columnCells[y + 1];

            if (lower.IsAir || upper.IsAir) continue;

            float lowerVel = ComputeVerticalSegregationVelocity(
                lower.MeanGrainDiameterMm, meanDiameter, vibrationalAccelMs2, lower.PackingFraction01);
            float upperVel = ComputeVerticalSegregationVelocity(
                upper.MeanGrainDiameterMm, meanDiameter, vibrationalAccelMs2, upper.PackingFraction01);

            if (lowerVel > upperVel)
            {
                GranularCellState temp = lower;
                lower = upper;
                upper = temp;

                upper.SegregationDisplacement = (byte)Math.Min(255, upper.SegregationDisplacement + 1);
            }
        }
    }
}
