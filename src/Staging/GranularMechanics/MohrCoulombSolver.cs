using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.GranularMechanics;

/// <summary>
/// High-performance unmanaged Mohr-Coulomb continuum solver for granular media.
/// Computes shear yield envelopes, apparent moisture cohesion, pore-water liquefaction,
/// and angle-of-repose slope equilibrium with zero heap allocations.
/// </summary>
public static class MohrCoulombSolver
{
    public const float Gravity = 9.81f;

    /// <summary>
    /// Computes the Mohr-Coulomb shear yield strength tau_y (kPa).
    /// Formula: tau_y = c + sigma'_n * tan(phi)
    /// </summary>
    /// <param name="cohesionKPa">Apparent cohesion c (kPa).</param>
    /// <param name="effectiveStressKPa">Effective normal stress sigma'_n (kPa).</param>
    /// <param name="frictionAngleDeg">Internal angle of friction phi (degrees).</param>
    /// <returns>Shear yield strength in kPa.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeShearYieldStrength(float cohesionKPa, float effectiveStressKPa, byte frictionAngleDeg)
    {
        float sigmaEffective = MathF.Max(0.0f, effectiveStressKPa);
        float phiRad = frictionAngleDeg * (MathF.PI / 180.0f);
        float tanPhi = MathF.Tan(phiRad);
        return cohesionKPa + (sigmaEffective * tanPhi);
    }

    /// <summary>
    /// Evaluates whether a given applied shear stress exceeds the Mohr-Coulomb failure envelope.
    /// </summary>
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

    /// <summary>
    /// Computes apparent capillary cohesion c(moisture, silt) as a function of continuous voxel sliders.
    /// Bone dry (0.0): c = 0.
    /// Damp pendular regime (0.15..0.45): High capillary bridge tension.
    /// Saturated slurry (> 0.85): Menisci merge into bulk liquid, capillary tension drops to 0.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeApparentCohesion(float moisture01, byte siltLevel03, float baseCohesionKPa = 12.0f)
    {
        float siltMultiplier = 1.0f + (siltLevel03 * 0.5f); // Clay/silt binds particles
        
        if (moisture01 <= 0.02f)
        {
            // Bone dry: negligible capillary cohesion
            return 0.1f * siltMultiplier;
        }
        else if (moisture01 < 0.35f)
        {
            // Pendular capillary regime: linear ramp up to peak meniscus tension
            float t = moisture01 / 0.35f;
            return baseCohesionKPa * t * siltMultiplier;
        }
        else if (moisture01 <= 0.65f)
        {
            // Funicular regime: peak capillary suction
            return baseCohesionKPa * siltMultiplier;
        }
        else
        {
            // Saturated slurry regime: water floods pore spaces, meniscus curvature flattens, cohesion collapses
            float t = MathF.Min(1.0f, (moisture01 - 0.65f) / 0.35f);
            return MathF.Max(0.05f, (baseCohesionKPa * (1.0f - (t * 0.95f))) * siltMultiplier);
        }
    }

    /// <summary>
    /// Evaluates seismic and pore-pressure liquefaction risk.
    /// When pore water pressure exceeds total normal stress, effective stress collapses (sigma'_n &lt;= 0).
    /// If combined with moisture &gt; 0.70, the talus completely liquefies into a frictionless debris slurry.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateLiquefaction(float normalStressKPa, float poreWaterPressureKPa, float moisture01)
    {
        float effectiveStress = normalStressKPa - poreWaterPressureKPa;
        return effectiveStress <= 0.05f && moisture01 >= 0.70f;
    }

    /// <summary>
    /// Evaluates slope stability against the natural angle of repose.
    /// </summary>
    /// <param name="heightDeltaMeters">Elevation difference between two adjacent rubble columns.</param>
    /// <param name="horizontalDistanceMeters">Horizontal spacing (e.g. 1.0m for 1 voxel).</param>
    /// <param name="reposeAngleDeg">Angle of repose theta_r in degrees.</param>
    /// <returns>True if the slope angle exceeds the angle of repose (unstable, must cascade).</returns>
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
