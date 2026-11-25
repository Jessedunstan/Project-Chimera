// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Granular
// File: GranularAvalanchePhysicsEngine.cs
// Purpose: Discrete 60Hz physics engine for 3D granular debris flows,
//          Mohr-Coulomb angle of repose, mass conservation, and talus impact forces.
// ============================================================================

using System;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Macro.Granular
{
    /// <summary>
    /// Discrete 60Hz physics engine for 3D granular debris flows, Mohr-Coulomb angle of repose,
    /// mass-conserved cellular avalanching, and dynamic talus impact forces.
    /// Follows Law I (0-byte steady-state GC allocation) and Law V (deterministic derivations).
    /// </summary>
    public static class GranularAvalanchePhysicsEngine
    {
        public const float Gravity = 9.80665f;
        public const float BulkDensityGravelKgM3 = 1800.0f; // Bulk aggregate density
        public const float CellWidthMeters = 1.0f;          // Unit voxel spacing

        /// <summary>
        /// Calculates the critical elevation delta (m) across adjacent cells before Mohr-Coulomb shear slip occurs:
        /// deltaH_crit = deltaX * tan(phi_repose)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalculateCriticalReposeElevationDelta(float internalFrictionDeg, float cellSpacingMeters = CellWidthMeters)
        {
            float phiRad = internalFrictionDeg * (MathF.PI / 180.0f);
            return cellSpacingMeters * MathF.Tan(phiRad);
        }

        /// <summary>
        /// Evaluates dynamic kinetic impact force (N) delivered by sliding particulate mass against a barrier or pawn.
        /// F_impact = 0.5 * rho_bulk * v^2 * Area
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float CalculateKineticImpactForceNewtons(float flowVelocityMps, float contactAreaM2 = 0.8f)
        {
            if (flowVelocityMps <= 0.05f)
            {
                return 0.0f;
            }

            return 0.5f * BulkDensityGravelKgM3 * (flowVelocityMps * flowVelocityMps) * contactAreaM2;
        }

        /// <summary>
        /// Evaluates a single pairwise granular avalanche step between adjacent cells.
        /// Strictly conserves particulate volume: volume lost from source equals volume gained in target.
        /// </summary>
        public static void StepPairwiseAvalanche(
            ref GranularCellState sourceCell,
            ref GranularCellState targetCell,
            float cellSpacingMeters,
            float dtSeconds,
            out float volumeTransferredM3,
            out float impactForceN)
        {
            volumeTransferredM3 = 0.0f;
            impactForceN = 0.0f;

            if (sourceCell.GranularVolumeM3 <= 0.001f)
            {
                sourceCell.IsInMotion = 0;
                sourceCell.FlowVelocityMps = 0.0f;
                return;
            }

            float deltaH = sourceCell.SurfaceElevationMeters - targetCell.SurfaceElevationMeters;
            float critDelta = CalculateCriticalReposeElevationDelta(sourceCell.InternalFrictionDeg, cellSpacingMeters);

            if (deltaH > critDelta)
            {
                // Slope exceeds angle of repose: transfer excess particulate volume
                float excessHeight = deltaH - critDelta;
                float transferVolume = Math.Min(sourceCell.GranularVolumeM3, excessHeight * 0.5f);

                volumeTransferredM3 = transferVolume;
                sourceCell.GranularVolumeM3 -= transferVolume;
                sourceCell.SurfaceElevationMeters -= transferVolume;

                targetCell.GranularVolumeM3 += transferVolume;
                targetCell.SurfaceElevationMeters += transferVolume;

                // Compute sliding acceleration: a = g * (sin(theta) - tan(phi) * cos(theta))
                float slopeAngleRad = MathF.Atan2(deltaH, cellSpacingMeters);
                float phiRad = sourceCell.InternalFrictionDeg * (MathF.PI / 180.0f);
                float netAccel = Math.Max(0.1f, Gravity * (MathF.Sin(slopeAngleRad) - MathF.Tan(phiRad) * MathF.Cos(slopeAngleRad)));

                sourceCell.FlowVelocityMps = MathF.Sqrt(2.0f * netAccel * cellSpacingMeters);
                sourceCell.IsInMotion = 1;
                targetCell.FlowVelocityMps = sourceCell.FlowVelocityMps * 0.75f; // Frictional momentum transfer
                targetCell.IsInMotion = 1;

                impactForceN = CalculateKineticImpactForceNewtons(sourceCell.FlowVelocityMps);
            }
            else
            {
                sourceCell.FlowVelocityMps = Math.Max(0.0f, sourceCell.FlowVelocityMps - Gravity * 0.5f * dtSeconds);
                if (sourceCell.FlowVelocityMps <= 0.05f)
                {
                    sourceCell.IsInMotion = 0;
                }
            }
        }

        /// <summary>
        /// Simulates a 1D or 2D cascade of granular cells across a slope,
        /// tracking aggregate mass balance, talus aprons, and maximum impact forces with 0 GC alloc.
        /// </summary>
        public static void SimulateGranularCascade(
            Span<GranularCellState> slopeCells,
            float dtSeconds,
            Span<TalusSlopeApronDescriptor> outAprons,
            out int apronCount,
            out AvalancheTelemetry telemetry)
        {
            telemetry = default;
            apronCount = 0;

            float totalDisplaced = 0.0f;
            float peakImpact = 0.0f;
            float velocitySum = 0.0f;
            ushort inMotionCount = 0;

            // Downhill pairwise cascade sweep
            for (int i = 0; i < slopeCells.Length - 1; i++)
            {
                ref var current = ref slopeCells[i];
                ref var downhill = ref slopeCells[i + 1];

                StepPairwiseAvalanche(
                    ref current,
                    ref downhill,
                    CellWidthMeters,
                    dtSeconds,
                    out float vTransferred,
                    out float fImpact);

                totalDisplaced += vTransferred;
                if (fImpact > peakImpact)
                {
                    peakImpact = fImpact;
                }

                if (current.IsInMotion > 0)
                {
                    inMotionCount++;
                    velocitySum += current.FlowVelocityMps;
                }
            }

            // Profile formed talus aprons at base of slope
            if (slopeCells.Length >= 2)
            {
                ref var toeCell = ref slopeCells[slopeCells.Length - 1];
                if (toeCell.GranularVolumeM3 > 0.5f && apronCount < outAprons.Length)
                {
                    ref var apron = ref outAprons[apronCount];
                    apron.ApronIdentifier = 1337u;
                    apron.ApexCellIndex = 0;
                    apron.ToeCellIndex = (ushort)(slopeCells.Length - 1);
                    apron.ToeElevationMeters = toeCell.SurfaceElevationMeters;
                    apron.TotalStoredVolumeM3 = toeCell.GranularVolumeM3;
                    apron.ApronLengthMeters = (slopeCells.Length - 1) * CellWidthMeters;

                    float totalRise = slopeCells[0].SurfaceElevationMeters - toeCell.SurfaceElevationMeters;
                    apron.SettledReposeAngleDeg = MathF.Atan2(totalRise, apron.ApronLengthMeters) * (180.0f / MathF.PI);
                    apronCount++;
                }
            }

            telemetry.TotalDisplacedVolumeM3 = totalDisplaced;
            telemetry.PeakKineticImpactForceN = peakImpact;
            telemetry.ActiveAvalancheCells = inMotionCount;
            telemetry.TalusApronCount = (ushort)apronCount;
            telemetry.MeanSlumpVelocityMps = inMotionCount > 0 ? velocitySum / inMotionCount : 0.0f;
        }
    }
}
