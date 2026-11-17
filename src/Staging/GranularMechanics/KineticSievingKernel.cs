using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.GranularMechanics;

/// <summary>
/// Unmanaged kinetic sieving and granular segregation kernel (The Brazil Nut Effect).
/// Solves vertical particle sorting under seismic and vibrational accelerations.
/// Finer particles (small aggregate gravel) percolate downward through transient voids;
/// massive quarry boulders migrate upward toward the surface of the rubble pile.
/// Zero heap allocations.
/// </summary>
public static class KineticSievingKernel
{
    public const float GravitationalAccel = 9.81f;

    /// <summary>
    /// Computes the net vertical segregation drift rate (m/s) of a particle in an agitated granular bed.
    /// Positive velocity means the particle migrates UPWARD (Brazil nut effect).
    /// Negative velocity means the particle percolates DOWNWARD (void sifting).
    /// </summary>
    /// <param name="particleDiameterMm">Diameter of this particle/boulder (mm).</param>
    /// <param name="meanBedDiameterMm">Average grain size of the surrounding matrix (mm).</param>
    /// <param name="vibrationalAccelerationMs2">Peak vibration acceleration (e.g. from mining strikes or seismic tremors).</param>
    /// <param name="bedPackingFraction01">Packing fraction of the granular bed [0.0..1.0].</param>
    /// <returns>Net vertical drift velocity in m/s.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ComputeVerticalSegregationVelocity(
        float particleDiameterMm,
        float meanBedDiameterMm,
        float vibrationalAccelerationMs2,
        float bedPackingFraction01)
    {
        // Segregation requires vibrational acceleration exceeding gravity (Gamma = a / g > 1.0)
        float dimensionlessAccelGamma = vibrationalAccelerationMs2 / GravitationalAccel;
        if (dimensionlessAccelGamma <= 1.05f)
        {
            return 0.0f; // Below threshold: granular bed remains locked in place
        }

        float diameterRatio = particleDiameterMm / MathF.Max(0.1f, meanBedDiameterMm);

        // Agitation dilation factor: looser packing allows faster percolation
        float dilationMobility = MathF.Max(0.05f, 1.0f - bedPackingFraction01);

        if (diameterRatio > 1.0f)
        {
            // Brazil Nut Effect: Large boulder pushed upward by granular percolation beneath it
            // Upward drift scales non-linearly with diameter contrast and vibration intensity
            float excessRatio = MathF.Min(10.0f, diameterRatio - 1.0f);
            float upwardDrift = 0.4f * excessRatio * (dimensionlessAccelGamma - 1.0f) * dilationMobility;
            return MathF.Min(5.0f, upwardDrift);
        }
        else if (diameterRatio < 1.0f)
        {
            // Void percolation: Small fines filter downward into gaps opened during expansion
            float deficitRatio = 1.0f - diameterRatio;
            float downwardPercolation = -0.4f * deficitRatio * (dimensionlessAccelGamma - 1.0f) * dilationMobility;
            return MathF.Max(-5.0f, downwardPercolation);
        }
        else
        {
            // Neutral buoyancy with the surrounding matrix
            return 0.0f;
        }
    }

    /// <summary>
    /// Applies vertical segregation displacement to a column of granular cells over delta time.
    /// Swaps or shifts boulder content toward top surface and fines toward bottom bedrock.
    /// </summary>
    public static void StepColumnSegregation(
        Span<GranularCellState> columnCells,
        float vibrationalAccelMs2,
        float dtSeconds)
    {
        if (columnCells.Length <= 1) return;

        // Compute column average diameter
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

        // Bubble sort-like discrete exchange along vertical axis proportional to segregation velocity
        for (int y = 0; y < columnCells.Length - 1; y++)
        {
            ref GranularCellState lower = ref columnCells[y];
            ref GranularCellState upper = ref columnCells[y + 1];

            if (lower.IsAir || upper.IsAir) continue;

            float lowerVel = ComputeVerticalSegregationVelocity(
                lower.MeanGrainDiameterMm, meanDiameter, vibrationalAccelMs2, lower.PackingFraction01);
            float upperVel = ComputeVerticalSegregationVelocity(
                upper.MeanGrainDiameterMm, meanDiameter, vibrationalAccelMs2, upper.PackingFraction01);

            // If lower wants to rise faster than upper, or upper wants to sink faster than lower: exchange
            if (lowerVel > upperVel)
            {
                // Swap cells to reflect kinetic sieving segregation
                GranularCellState temp = lower;
                lower = upper;
                upper = temp;

                // Update displacement telemetry
                upper.SegregationDisplacement = (byte)Math.Min(255, upper.SegregationDisplacement + 1);
            }
        }
    }
}
