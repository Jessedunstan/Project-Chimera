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

        // Multi-voxel neighborhood offsets spanning 1..3 cell radius (28 neighbors, closest-first, 0-byte GC)
        private static readonly sbyte[] s_radDx = new sbyte[28]
        {
            // Radius 1 (4 cardinal + 4 diagonal)
            1, -1, 0, 0, 1, -1, 1, -1,
            // Radius 2 (cardinal + knight + diagonal)
            2, -2, 0, 0, 2, -2, 2, -2, 1, -1, 1, -1,
            // Radius 3 (cardinal + near-diagonal)
            3, -3, 0, 0, 2, -2, 2, -2
        };

        private static readonly sbyte[] s_radDz = new sbyte[28]
        {
            // Radius 1
            0, 0, 1, -1, 1, 1, -1, -1,
            // Radius 2
            0, 0, 2, -2, 1, 1, -1, -1, 2, 2, -2, -2,
            // Radius 3
            0, 0, 3, -3, 2, 2, -2, -2
        };

        private static readonly float[] s_radDist = new float[28]
        {
            1.0f, 1.0f, 1.0f, 1.0f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f,
            2.0f, 2.0f, 2.0f, 2.0f, 2.23606798f, 2.23606798f, 2.23606798f, 2.23606798f, 2.23606798f, 2.23606798f, 2.23606798f, 2.23606798f,
            3.0f, 3.0f, 3.0f, 3.0f, 2.82842712f, 2.82842712f, 2.82842712f, 2.82842712f
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsDisplaceableSpace(in Voxel v) => v.IsAir || v.IsFluid;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool HasSolidSupportBelow(VoxelWorld world, int x, int y, int z) =>
            world.GetVoxel(x, y - 1, z).IsSolid;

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
                MaterialId.RockMarble => 38.0f,
                MaterialId.RockSlate => 36.5f,
                MaterialId.RockQuartzite => 41.0f,
                MaterialId.RockGneiss => 41.0f,
                MaterialId.RockSchist => 38.0f,
                MaterialId.RockAndesite => 40.0f,
                MaterialId.RockDacite => 41.0f,
                MaterialId.RockDolomite => 38.0f,
                MaterialId.RockChert => 42.0f,
                MaterialId.SoilLoam => 32.0f,
                MaterialId.SoilClay => 31.0f,
                MaterialId.SoilSand => 33.0f,
                MaterialId.SoilWhiteSand => 32.0f,
                MaterialId.SoilSilt => 30.5f,
                MaterialId.SoilPeat or MaterialId.SoilHumus => 30.0f,
                _ => 36.5f
            };
        }

        /// <summary>
        /// Evaluates a 3D slope-aware multi-directional granular cascade around an excavated or shoreline voxel
        /// (originX, originY, originZ). Scans a 2-3 cell radius neighborhood (28 columns) to evaluate material-specific
        /// Mohr-Coulomb repose stability (soil ~30-33 deg slumping into smooth beaches vs strong rock ~38-45 deg holding
        /// sheer cliffs) and allows overburden and lateral slumping into both Air and LiquidWater (IsFluid) with
        /// STRICT SOLID VOXEL MASS CONSERVATION and 0-byte GC allocation.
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

            const float degToRad = MathF.PI / 180.0f;
            float frictionDeg = GetMaterialReposeAngleDeg(minedMaterial);

            ReadOnlySpan<sbyte> radDx = s_radDx;
            ReadOnlySpan<sbyte> radDz = s_radDz;
            ReadOnlySpan<float> radDist = s_radDist;

            // Determine resting base elevation at (originX, originY, originZ)
            int originRestingY = originY;
            var originVoxel = world.GetVoxel(originX, originY, originZ);
            if (IsDisplaceableSpace(in originVoxel))
            {
                int scanY = originY - 1;
                while (scanY >= originY - 4 && IsDisplaceableSpace(world.GetVoxel(originX, scanY, originZ)))
                {
                    scanY--;
                }
                originRestingY = scanY + 1;
            }

            int bestDirIdx = -1;
            float maxOverSteep = 0.0f;
            int maxTopY = originY;

            // 1. Multi-voxel 2-3 cell radius neighborhood slope analysis:
            //    Find steepest over-steepened cliff/bank relative to its actual material repose angle.
            for (int d = 0; d < radDx.Length; d++)
            {
                int sampleX = originX + radDx[d];
                int sampleZ = originZ + radDz[d];

                int topSolidY = originY - 1;
                MaterialId topMat = minedMaterial;
                for (int sy = originY + 7; sy >= originY - 4; sy--)
                {
                    var sv = world.GetVoxel(sampleX, sy, sampleZ);
                    if (sv.IsSolid)
                    {
                        topSolidY = sy;
                        topMat = sv.Material;
                        break;
                    }
                }

                if (topSolidY < originRestingY) continue;

                float colTanPhi = MathF.Tan(GetMaterialReposeAngleDeg(topMat) * degToRad);
                float deltaH = topSolidY - originRestingY;
                float criticalDelta = radDist[d] * colTanPhi;
                float overSteep = deltaH - criticalDelta;

                if (overSteep > maxOverSteep)
                {
                    maxOverSteep = overSteep;
                    bestDirIdx = d;
                    maxTopY = topSolidY;
                }
            }

            // 2. Vertical Overburden Collapse directly above the excavated or water-undercut cavity (Air OR LiquidWater):
            if (IsDisplaceableSpace(world.GetVoxel(originX, originY, originZ)))
            {
                for (int sy = originY + 1; sy <= originY + 6; sy++)
                {
                    var aboveVoxel = world.GetVoxel(originX, sy, originZ);
                    if (aboveVoxel.IsSolid && !aboveVoxel.IsAir)
                    {
                        int targetY = sy - 1;
                        while (targetY >= originY - 4 && IsDisplaceableSpace(world.GetVoxel(originX, targetY, originZ)))
                        {
                            targetY--;
                        }
                        targetY++; // first open air/fluid cell above solid support

                        if (targetY < sy && HasSolidSupportBelow(world, originX, targetY, originZ))
                        {
                            var targetExisting = world.GetVoxel(originX, targetY, originZ);
                            bool sourceSubmerged = world.GetVoxel(originX, sy + 1, originZ).IsFluid;
                            world.SetVoxel(originX, sy, originZ, (targetExisting.IsFluid && sourceSubmerged) ? targetExisting : Voxel.Air);
                            world.SetVoxel(originX, targetY, originZ, aboveVoxel);
                            voxelsDisplacedCount++;
                        }
                    }
                    else
                    {
                        break;
                    }
                }
            }

            // 3. Multi-voxel 2-3 cell lateral slump from over-steepened cliffs/banks into Air OR LiquidWater:
            //    Check the steepest unstable columns across the 2-3 cell radius (up to 4 passes for smooth beach grading).
            for (int d = 0; d < radDx.Length; d++)
            {
                // Always prioritize bestDirIdx first, then remaining unstable columns in radius 1..3
                int dirIdx = d == 0 && bestDirIdx >= 0 ? bestDirIdx : (d == bestDirIdx ? 0 : d);
                int cliffX = originX + radDx[dirIdx];
                int cliffZ = originZ + radDz[dirIdx];
                float dist = radDist[dirIdx];

                int colTopY = originY - 1;
                for (int sy = originY + 7; sy >= originY; sy--)
                {
                    if (world.GetVoxel(cliffX, sy, cliffZ).IsSolid)
                    {
                        colTopY = sy;
                        break;
                    }
                }
                if (colTopY <= originRestingY) continue;

                // Walk down from crest of this neighbor column
                for (int cy = colTopY; cy >= originY; cy--)
                {
                    var cliffVoxel = world.GetVoxel(cliffX, cy, cliffZ);
                    if (!cliffVoxel.IsSolid || cliffVoxel.IsAir) continue;

                    float blockTanPhi = MathF.Tan(GetMaterialReposeAngleDeg(cliffVoxel.Material) * degToRad);

                    // Find lowest supported Air or LiquidWater landing cell along the downhill line toward origin
                    int bestTargetX = originX;
                    int bestTargetZ = originZ;
                    int bestTargetY = int.MaxValue;

                    // Candidate 0: origin column itself (must have solid support below)
                    int tyOrigin = FindLowestSupportedOpenY(world, originX, originZ, originRestingY - 2, cy - 1);
                    if (tyOrigin != int.MinValue)
                    {
                        bestTargetY = tyOrigin;
                    }

                    // Candidate 1: intermediate step along (cliff -> origin) for radius >= 2 columns so slumps build smooth aprons
                    if (dist > 1.5f)
                    {
                        int midX = originX + Math.Sign(radDx[dirIdx]);
                        int midZ = originZ + Math.Sign(radDz[dirIdx]);
                        int tyMid = FindLowestSupportedOpenY(world, midX, midZ, originRestingY - 2, cy - 1);
                        if (tyMid != int.MinValue && tyMid < bestTargetY)
                        {
                            bestTargetX = midX;
                            bestTargetZ = midZ;
                            bestTargetY = tyMid;
                        }
                    }

                    if (bestTargetY >= cy) continue;

                    float targetDist = MathF.Sqrt(((cliffX - bestTargetX) * (cliffX - bestTargetX)) + ((cliffZ - bestTargetZ) * (cliffZ - bestTargetZ)));
                    if (targetDist < 0.5f) targetDist = dist;

                    float deltaH = cy - bestTargetY;
                    if (deltaH > (targetDist * blockTanPhi) + 0.05f && HasSolidSupportBelow(world, bestTargetX, bestTargetY, bestTargetZ))
                    {
                        var targetExisting = world.GetVoxel(bestTargetX, bestTargetY, bestTargetZ);
                        bool sourceSubmerged = world.GetVoxel(cliffX, cy + 1, cliffZ).IsFluid;
                        world.SetVoxel(cliffX, cy, cliffZ, (targetExisting.IsFluid && sourceSubmerged) ? targetExisting : Voxel.Air);
                        world.SetVoxel(bestTargetX, bestTargetY, bestTargetZ, cliffVoxel);
                        voxelsDisplacedCount++;
                    }
                    else
                    {
                        break; // Stable below this elevation
                    }
                }
            }

            // 4. Shoreline Bank-to-Water Collapse: if (originX, originY, originZ) sits on an over-steepened soil bank
            //    above adjacent supported LiquidWater / lower ground within radius 1..3, slump downhill into water!
            var centerTopVoxel = world.GetVoxel(originX, originY, originZ);
            if (centerTopVoxel.IsSolid && !centerTopVoxel.IsAir)
            {
                int centerCrestY = originY;
                while (centerCrestY < originY + 5 && world.GetVoxel(originX, centerCrestY + 1, originZ).IsSolid)
                {
                    centerCrestY++;
                }

                for (int cy = centerCrestY; cy >= originY; cy--)
                {
                    var bankVoxel = world.GetVoxel(originX, cy, originZ);
                    if (!bankVoxel.IsSolid || bankVoxel.IsAir) continue;

                    float bankTanPhi = MathF.Tan(GetMaterialReposeAngleDeg(bankVoxel.Material) * degToRad);
                    int slumpX = 0, slumpZ = 0, slumpY = int.MaxValue;
                    float bestScore = 0.0f;

                    for (int d = 0; d < radDx.Length; d++)
                    {
                        int nx = originX + radDx[d];
                        int nz = originZ + radDz[d];
                        int ty = FindLowestSupportedOpenY(world, nx, nz, originY - 4, cy - 1);
                        if (ty == int.MinValue) continue;

                        // Prefer slumping into LiquidWater or lowest supported basin when exceeding repose angle
                        var destVoxel = world.GetVoxel(nx, ty, nz);
                        if (!destVoxel.IsFluid && !destVoxel.IsAir) continue;

                        float deltaH = cy - ty;
                        float over = deltaH - (radDist[d] * bankTanPhi);
                        if (over > 0.05f)
                        {
                            float score = over + (destVoxel.IsFluid ? 0.25f : 0.0f);
                            if (score > bestScore)
                            {
                                bestScore = score;
                                slumpX = nx;
                                slumpZ = nz;
                                slumpY = ty;
                            }
                        }
                    }

                    if (bestScore > 0.05f && HasSolidSupportBelow(world, slumpX, slumpY, slumpZ))
                    {
                        var destExisting = world.GetVoxel(slumpX, slumpY, slumpZ);
                        bool sourceSubmerged = world.GetVoxel(originX, cy + 1, originZ).IsFluid;
                        world.SetVoxel(originX, cy, originZ, (destExisting.IsFluid && sourceSubmerged) ? destExisting : Voxel.Air);
                        world.SetVoxel(slumpX, slumpY, slumpZ, bankVoxel);
                        voxelsDisplacedCount++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            // 5. Populate 1D cellular profile along primary slide axis for telemetry & apron evaluation
            int primaryDx = bestDirIdx >= 0 ? Math.Sign(radDx[bestDirIdx]) : 1;
            int primaryDz = bestDirIdx >= 0 ? Math.Sign(radDz[bestDirIdx]) : 0;
            if (primaryDx == 0 && primaryDz == 0) primaryDx = 1;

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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int FindLowestSupportedOpenY(VoxelWorld world, int x, int z, int minY, int maxY)
        {
            for (int y = minY; y <= maxY; y++)
            {
                if (IsDisplaceableSpace(world.GetVoxel(x, y, z)) && HasSolidSupportBelow(world, x, y, z))
                {
                    return y;
                }
            }
            return int.MinValue;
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
