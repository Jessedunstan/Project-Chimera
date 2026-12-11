// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Granular
// File: GranularAvalanchePhysicsEngine.cs
// Purpose: Discrete 60Hz physics engine for 3D granular debris flows,
//          Mohr-Coulomb angle of repose, mass conservation, and talus impact forces.
// ============================================================================

using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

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

        private static readonly sbyte[] s_dx = new sbyte[8] { 1, -1, 0, 0, 1, -1, 1, -1 };
        private static readonly sbyte[] s_dz = new sbyte[8] { 0, 0, 1, -1, 1, 1, -1, -1 };
        private static readonly float[] s_distStep = new float[8] { 1.0f, 1.0f, 1.0f, 1.0f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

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
        /// Derives the Mohr-Coulomb angle of repose / internal friction angle (degrees)
        /// directly from material physical properties.
        /// Hard igneous rocks (Granite, Basalt) exhibit steeper interlocking repose angles (38-39 deg).
        /// Soils and clay exhibit lower friction angles (30-32 deg).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float GetMaterialReposeAngleDeg(MaterialId material)
        {
            return material switch
            {
                MaterialId.RockGranite => 38.0f,
                MaterialId.RockBasalt => 39.0f,
                MaterialId.RockDiorite => 38.5f,
                MaterialId.RockGabbro => 39.0f,
                MaterialId.RockObsidian => 42.0f,
                MaterialId.RockLimestone => 35.0f,
                MaterialId.RockSandstone => 34.0f,
                MaterialId.RockShale => 33.0f,
                MaterialId.RockMarble => 37.0f,
                MaterialId.RockSlate => 36.0f,
                MaterialId.RockQuartzite => 40.0f,
                MaterialId.SoilLoam => 32.0f,
                MaterialId.SoilClay => 31.0f,
                MaterialId.SoilSand => 33.0f,
                MaterialId.SoilSilt => 30.5f,
                MaterialId.SoilPeat or MaterialId.SoilHumus => 30.0f,
                _ => 36.5f
            };
        }

        /// <summary>
        /// Evaluates a 3D slope-aware multi-directional granular cascade around an excavated voxel (originX, originY, originZ).
        /// Scans all 4 cardinal directions (+X, -X, +Z, -Z) and 4 diagonals to identify over-steepened slopes exceeding
        /// the Mohr-Coulomb angle of repose (deltaH / L > tan(phi)), as well as unsupported vertical overhang columns.
        /// Displaces unstable solid voxels downward and along the steepest gradient vector into lower resting air cells
        /// with STRICT VOXEL MASS CONSERVATION (total voxels in world is constant).
        /// Populates telemetry and talus apron descriptors with 0-byte GC allocation.
        /// </summary>
        public static bool StepSlopeAwareMultiDirectionalVoxelCascade(
            VoxelWorld world,
            int originX,
            int originY,
            int originZ,
            MaterialId minedMaterial,
            Span<GranularCellState> outProfileCells,
            Span<TalusSlopeApronDescriptor> outAprons,
            out int apronCount,
            out AvalancheTelemetry telemetry,
            out int voxelsDisplacedCount)
        {
            telemetry = default;
            apronCount = 0;
            voxelsDisplacedCount = 0;
            if (world == null) return false;
            // A leaf hangs in a tree crown, not on a granular slope: the tree felling rule moves tree mass, not a slump.
            if (MaterialRegistry.IsLeaf(minedMaterial)) return false;

            float frictionDeg = GetMaterialReposeAngleDeg(minedMaterial);
            float tanPhi = MathF.Tan(frictionDeg * (MathF.PI / 180.0f));

            // Direction offsets: 4 cardinal followed by 4 diagonal
            // Cardinal L = 1.0, Diagonal L = 1.41421356f
            ReadOnlySpan<sbyte> dx = s_dx;
            ReadOnlySpan<sbyte> dz = s_dz;
            ReadOnlySpan<float> distStep = s_distStep;

            int bestDirIdx = -1;
            float maxOverSteep = 0.0f;
            int maxTopY = originY;

            // 1. Multi-direction slope gradient analysis: find steepest over-steepened cliff face
            for (int d = 0; d < 8; d++)
            {
                int sampleX = originX + dx[d];
                int sampleZ = originZ + dz[d];

                // Find highest solid block in this column within elevation range
                int topSolidY = originY - 1;
                for (int sy = originY + 6; sy >= originY - 3; sy--)
                {
                    if (world.GetVoxel(sampleX, sy, sampleZ).IsSolid)
                    {
                        topSolidY = sy;
                        break;
                    }
                }

                float deltaH = topSolidY - originY;
                float criticalDelta = distStep[d] * tanPhi;
                float overSteep = deltaH - criticalDelta;

                if (overSteep > maxOverSteep)
                {
                    maxOverSteep = overSteep;
                    bestDirIdx = d;
                    maxTopY = topSolidY;
                }
            }

            // 2. Vertical Overburden Collapse directly above the excavated cavity:
            // If the voxel at (originX, originY, originZ) is air, any solid voxel column directly above
            // that is unsupported will slump downward into the cavity.
            if (world.GetVoxel(originX, originY, originZ).IsAir)
            {
                // Trace up to 6 voxels upward
                for (int sy = originY + 1; sy <= originY + 6; sy++)
                {
                    var aboveVoxel = world.GetVoxel(originX, sy, originZ);
                    if (aboveVoxel.IsSolid && !aboveVoxel.IsAir)
                    {
                        // Find lowest air cell in the column to rest this solid voxel
                        int targetY = sy - 1;
                        while (targetY >= originY && world.GetVoxel(originX, targetY, originZ).IsAir)
                        {
                            targetY--;
                        }
                        targetY++; // first air position

                        if (targetY < sy)
                        {
                            world.SetVoxel(originX, sy, originZ, Voxel.Air);
                            world.SetVoxel(originX, targetY, originZ, aboveVoxel);
                            voxelsDisplacedCount++;
                        }
                    }
                    else
                    {
                        // Hit air above, stop vertical column scan
                        break;
                    }
                }
            }

            // 3. Slope-Aware Lateral Cliff Slump along the steepest over-steepened direction:
            if (bestDirIdx >= 0 && maxOverSteep > 0.05f)
            {
                int cliffX = originX + dx[bestDirIdx];
                int cliffZ = originZ + dz[bestDirIdx];

                // Examine blocks at the crest of the unstable cliff
                for (int cy = maxTopY; cy >= originY; cy--)
                {
                    var cliffVoxel = world.GetVoxel(cliffX, cy, cliffZ);
                    if (!cliffVoxel.IsSolid || cliffVoxel.IsAir) continue;

                    // Check if this block exceeds repose angle relative to origin or lower slope
                    float deltaH = cy - originY;
                    if (deltaH > distStep[bestDirIdx] * tanPhi)
                    {
                        // Seek resting air cell in the excavation or adjacent downhill apron
                        int targetX = originX;
                        int targetZ = originZ;
                        int targetY = originY;

                        // Check if origin is already filled; if so, seek next lowest air cell in column
                        if (!world.GetVoxel(targetX, targetY, targetZ).IsAir)
                        {
                            targetY = originY + 1;
                            while (targetY <= originY + 4 && !world.GetVoxel(targetX, targetY, targetZ).IsAir)
                            {
                                targetY++;
                            }
                        }

                        // If resting cell is available and lower than source
                        if (targetY < cy && world.GetVoxel(targetX, targetY, targetZ).IsAir)
                        {
                            world.SetVoxel(cliffX, cy, cliffZ, Voxel.Air);
                            world.SetVoxel(targetX, targetY, targetZ, cliffVoxel);
                            voxelsDisplacedCount++;
                        }
                    }
                }
            }

            // 4. Populate 1D cellular profile along primary slide axis for telemetry & apron evaluation
            int primaryDx = bestDirIdx >= 0 ? dx[bestDirIdx] : 1;
            int primaryDz = bestDirIdx >= 0 ? dz[bestDirIdx] : 0;

            int profileLen = Math.Min(outProfileCells.Length, 5);
            for (int i = 0; i < profileLen; i++)
            {
                // Profile runs from upstream crest (i=0) to downstream apron/cavity (i=profileLen-1)
                int px = originX + (1 - i) * primaryDx;
                int pz = originZ + (1 - i) * primaryDz;

                int surfY = originY;
                for (int sy = originY + 6; sy >= originY - 4; sy--)
                {
                    if (world.GetVoxel(px, sy, pz).IsSolid)
                    {
                        surfY = sy;
                        break;
                    }
                }

                float volume = (surfY >= originY) ? (surfY - originY + 1) * 0.8f : 0.0f;
                outProfileCells[i] = new GranularCellState
                {
                    SurfaceElevationMeters = surfY,
                    GranularVolumeM3 = volume,
                    InternalFrictionDeg = frictionDeg,
                    FlowVelocityMps = voxelsDisplacedCount > 0 ? 1.5f + (voxelsDisplacedCount * 0.35f) : 0.0f,
                    IsInMotion = (byte)(voxelsDisplacedCount > 0 ? 1 : 0),
                    CellId = (uint)i
                };
            }

            // Step 60Hz granular cascade
            SimulateGranularCascade(
                outProfileCells.Slice(0, profileLen),
                1.0f / 60.0f,
                outAprons,
                out apronCount,
                out telemetry);

            return voxelsDisplacedCount > 0 || telemetry.TotalDisplacedVolumeM3 > 0.05f;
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
