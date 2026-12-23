using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Authoritative, zero-allocation Core Smooth Signed Distance Field (SDF) evaluator shared by
/// <see cref="DualContouring.DualContourMesher"/> and <see cref="Physics.AabbVoxelCollider"/>.
/// <para>
/// Computes the exact smoothed scalar field:
/// <list type="number">
/// <item>Raw discrete density per voxel (air = -1, architectural = -1, fluid = -1 + FluidVolume/255, natural solid = 1 - 0.3 * strain).</item>
/// <item>Separable 27-tap [1, 2, 1]^3 / 64 Gaussian smoothing across integer grid corners.</item>
/// <item>Continuous stratigraphy SDF override within +/-4.5m on intact natural surface corners (with 3D rock crag fracture).</item>
/// <item>Continuous trilinear corner interpolation and analytical gradient normal at any world (x, y, z).</item>
/// </list>
/// Surface isosurface sits at <see cref="IsoLevel"/> (<c>0.0f</c>; &gt; 0 is solid, &lt;= 0 is air/exterior).
/// </para>
/// </summary>
public static class SmoothVoxelSdfEvaluator
{
    public const float IsoLevel = 0.0f;
    public const float ContinuousSurfaceBandMeters = 4.5f;
    public const float ContinuousSurfaceBias = 0.001f;
    public const float RockCragBandMeters = 1.45f;
    public const float RockCragFractureScale = 0.38f;
    public const float ExcavatedTroughMaxDensity = -0.12f;
    public const float SolidPeakMinDensity = 0.18f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ApplyPhase1DPeakTroughPreservation(float d27, float rawCenter)
    {
        if (rawCenter <= -0.99f)
        {
            return d27 > ExcavatedTroughMaxDensity ? ExcavatedTroughMaxDensity : d27;
        }
        if (rawCenter > 0.0f)
        {
            return d27 < SolidPeakMinDensity ? SolidPeakMinDensity : d27;
        }
        return d27;
    }

    private const int ChunkCellStride = VoxelChunk.SizeX + 1;   // 17
    private const int ChunkCornerStride = VoxelChunk.SizeX + 2; // 18
    private const int ChunkSlabStride = VoxelChunk.SizeX + 4;   // 20
    private const int MaxColumnSliceCells = 8;
    private const int MaxColumnSlabY = MaxColumnSliceCells + 3; // 11
    private const int MaxColumnSlabVoxels = 4 * MaxColumnSlabY * 4; // 176

    /// <summary>
    /// Evaluates the raw discrete scalar density of a single voxel for natural smooth terrain.
    /// Architectural voxels evaluate as <c>-1.0f</c> so smooth terrain never melts buildings into blobs.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateRawDensity(in Voxel v)
    {
        if (v.IsAir)
        {
            return -1.0f;
        }

        if (GreedyVoxelMesher.IsArchitecturalVoxel(in v))
        {
            return -1.0f;
        }

        if (v.IsFluid)
        {
            return -1.0f + (v.FluidVolume / 255.0f);
        }

        if (v.IsSolid)
        {
            return 1.0f - (v.Sliders.StrainNormalized * 0.3f);
        }

        return -1.0f;
    }

    /// <summary>
    /// Evaluates the raw discrete scalar density at integer voxel coordinate (x, y, z).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateRawDensity(IVoxelVolume volume, int x, int y, int z)
    {
        Voxel v = volume.GetVoxel(x, y, z);
        return EvaluateRawDensity(in v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsRockCategory(MaterialCategory cat) =>
        cat == MaterialCategory.SedimentaryRock ||
        cat == MaterialCategory.MetamorphicRock ||
        cat == MaterialCategory.IgneousExtrusiveRock ||
        cat == MaterialCategory.IgneousIntrusiveRock;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNaturalRockVoxel(in Voxel v)
    {
        if (!v.IsSolid || GreedyVoxelMesher.IsArchitecturalVoxel(in v)) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(v.Material);
        return IsRockCategory(cat) || cat == MaterialCategory.Ore || cat == MaterialCategory.Gem;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNaturalExposedRockCorner(in Voxel centerVoxel, in Voxel belowVoxel)
    {
        if (IsNaturalRockVoxel(in centerVoxel)) return true;
        if (!centerVoxel.IsAir) return false;
        return IsNaturalRockVoxel(in belowVoxel);
    }

    /// <summary>
    /// Evaluates the 27-tap [1, 2, 1]^3 / 64 smoothed density at integer corner (x, y, z).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Evaluate27TapCornerDensity(IVoxelVolume volume, int x, int y, int z)
    {
        float weightedSum = 0.0f;
        float rawCenter = 0.0f;
        for (int dz = -1; dz <= 1; dz++)
        {
            int az = dz == 0 ? 1 : 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                int ay = dy == 0 ? 1 : 0;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ax = dx == 0 ? 1 : 0;
                    float w = (float)(1 << (ax + ay + az));
                    float raw = EvaluateRawDensity(volume, x + dx, y + dy, z + dz);
                    if (dx == 0 && dy == 0 && dz == 0)
                    {
                        rawCenter = raw;
                    }
                    weightedSum += raw * w;
                }
            }
        }

        return ApplyPhase1DPeakTroughPreservation(weightedSum * (1.0f / 64.0f), rawCenter);
    }

    /// <summary>
    /// Evaluates the exact integer corner density (27-tap + intact natural surface override within +/-4.5m).
    /// </summary>
    public static float EvaluateCornerDensity(
        IVoxelVolume volume,
        GeologicalStratigraphyGenerator? stratigraphy,
        int wx, int wy, int wz)
    {
        if (stratigraphy != null)
        {
            float surfY = stratigraphy.GetContinuousSurfaceElevation(wx, wz);
            if (MathF.Abs(wy - surfY) <= ContinuousSurfaceBandMeters)
            {
                Voxel center = volume.GetVoxel(wx, wy, wz);
                Voxel below = volume.GetVoxel(wx, wy - 1, wz);
                Voxel above = volume.GetVoxel(wx, wy + 1, wz);
                Voxel nbNegX = volume.GetVoxel(wx - 1, wy, wz);
                Voxel nbPosX = volume.GetVoxel(wx + 1, wy, wz);
                Voxel nbNegZ = volume.GetVoxel(wx, wy, wz - 1);
                Voxel nbPosZ = volume.GetVoxel(wx, wy, wz + 1);

                int fNegX = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(wx - 1, wz));
                int fPosX = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(wx + 1, wz));
                int fNegZ = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(wx, wz - 1));
                int fPosZ = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(wx, wz + 1));

                if (TryComputeIntactNaturalSurfaceCornerDensity(
                        stratigraphy.WorldSeed, wx, wy, wz, surfY,
                        in center, in below, in above,
                        in nbNegX, fNegX, in nbPosX, fPosX, in nbNegZ, fNegZ, in nbPosZ, fPosZ,
                        out float contDensity))
                {
                    return contDensity;
                }
            }
        }

        return Evaluate27TapCornerDensity(volume, wx, wy, wz);
    }

    /// <summary>
    /// Shared intact-natural-surface corner density evaluator used by both
    /// <see cref="DualContouring.DualContourMesher"/> and <see cref="Physics.AabbVoxelCollider"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryComputeIntactNaturalSurfaceCornerDensity(
        ulong worldSeed,
        int wx, int wy, int wz,
        float surfY,
        in Voxel center,
        in Voxel below,
        in Voxel above,
        in Voxel nbNegX, int nbNegXFloor,
        in Voxel nbPosX, int nbPosXFloor,
        in Voxel nbNegZ, int nbNegZFloor,
        in Voxel nbPosZ, int nbPosZFloor,
        out float density)
    {
        if (MathF.Abs(wy - surfY) > ContinuousSurfaceBandMeters)
        {
            density = 0f;
            return false;
        }

        int floorSurf = (int)MathF.Floor(surfY);
        if (GreedyVoxelMesher.IsArchitecturalVoxel(in center) || center.IsSolid != (wy <= floorSurf))
        {
            density = 0f;
            return false;
        }

        if (GreedyVoxelMesher.IsArchitecturalVoxel(in below) || below.IsSolid != ((wy - 1) <= floorSurf))
        {
            density = 0f;
            return false;
        }

        if (GreedyVoxelMesher.IsArchitecturalVoxel(in above) || above.IsSolid != ((wy + 1) <= floorSurf))
        {
            density = 0f;
            return false;
        }

        if (GreedyVoxelMesher.IsArchitecturalVoxel(in nbNegX) || nbNegX.IsSolid != (wy <= nbNegXFloor) ||
            GreedyVoxelMesher.IsArchitecturalVoxel(in nbPosX) || nbPosX.IsSolid != (wy <= nbPosXFloor) ||
            GreedyVoxelMesher.IsArchitecturalVoxel(in nbNegZ) || nbNegZ.IsSolid != (wy <= nbNegZFloor) ||
            GreedyVoxelMesher.IsArchitecturalVoxel(in nbPosZ) || nbPosZ.IsSolid != (wy <= nbPosZFloor))
        {
            density = 0f;
            return false;
        }

        density = (surfY + ContinuousSurfaceBias) - wy;
        if (MathF.Abs(density) < RockCragBandMeters && IsNaturalExposedRockCorner(in center, in below))
        {
            float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(worldSeed, wx, wy, wz);
            density += crag * RockCragFractureScale;
        }

        density = Math.Clamp(density, -1.0f, 1.0f);
        return true;
    }

    /// <summary>
    /// Evaluates the separable 27-tap [1, 2, 1]^3 / 64 Gaussian density stencil over a 20^3 raw density slab
    /// into an 18^3 corner grid using .NET 8 SIMD (<see cref="Vector256{T}"/> / <see cref="Vector128{T}"/>) with scalar fallback.
    /// Zero heap allocations.
    /// </summary>
    public static void Evaluate27TapDensitySimd(
        ReadOnlySpan<float> raw,
        Span<float> tempX,
        Span<float> tempXY,
        Span<float> cornerDensities)
    {
        const int xCount = ChunkCornerStride; // 18
        const int planeX = ChunkCornerStride * ChunkSlabStride; // 18 * 20 = 360
        const int planeXY = ChunkCornerStride * ChunkCornerStride; // 18 * 18 = 324
        const float inv64 = 1.0f / 64.0f;

        ref float rawRef = ref MemoryMarshal.GetReference(raw);
        ref float txRef = ref MemoryMarshal.GetReference(tempX);
        ref float txyRef = ref MemoryMarshal.GetReference(tempXY);
        ref float outRef = ref MemoryMarshal.GetReference(cornerDensities);

        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> two256 = Vector256.Create(2.0f);
            for (int row = 0; row < ChunkSlabStride * ChunkSlabStride; row++)
            {
                int srcBase = row * ChunkSlabStride;
                int dstBase = row * xCount;

                var a0 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase));
                var b0 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + 1));
                var c0 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + 2));
                (a0 + (b0 * two256) + c0).StoreUnsafe(ref Unsafe.Add(ref txRef, dstBase));

                var a1 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + 8));
                var b1 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + 9));
                var c1 = Vector256.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + 10));
                (a1 + (b1 * two256) + c1).StoreUnsafe(ref Unsafe.Add(ref txRef, dstBase + 8));

                tempX[dstBase + 16] = raw[srcBase + 16] + (2.0f * raw[srcBase + 17]) + raw[srcBase + 18];
                tempX[dstBase + 17] = raw[srcBase + 17] + (2.0f * raw[srcBase + 18]) + raw[srcBase + 19];
            }

            for (int z = 0; z < ChunkSlabStride; z++)
            {
                int srcZ = z * planeX;
                int dstZ = z * planeXY;
                for (int cy = 0; cy < ChunkCornerStride; cy++)
                {
                    int r0 = srcZ + (cy * xCount);
                    int r1 = r0 + xCount;
                    int r2 = r1 + xCount;
                    int dst = dstZ + (cy * xCount);

                    var y0a = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r0));
                    var y1a = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r1));
                    var y2a = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r2));
                    (y0a + (y1a * two256) + y2a).StoreUnsafe(ref Unsafe.Add(ref txyRef, dst));

                    var y0b = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r0 + 8));
                    var y1b = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r1 + 8));
                    var y2b = Vector256.LoadUnsafe(ref Unsafe.Add(ref txRef, r2 + 8));
                    (y0b + (y1b * two256) + y2b).StoreUnsafe(ref Unsafe.Add(ref txyRef, dst + 8));

                    tempXY[dst + 16] = tempX[r0 + 16] + (2.0f * tempX[r1 + 16]) + tempX[r2 + 16];
                    tempXY[dst + 17] = tempX[r0 + 17] + (2.0f * tempX[r1 + 17]) + tempX[r2 + 17];
                }
            }

            Vector256<float> scale256 = Vector256.Create(inv64);
            for (int cz = 0; cz < ChunkCornerStride; cz++)
            {
                int p0 = cz * planeXY;
                int p1 = p0 + planeXY;
                int p2 = p1 + planeXY;
                int k = 0;
                for (; k <= planeXY - 8; k += 8)
                {
                    var z0 = Vector256.LoadUnsafe(ref Unsafe.Add(ref txyRef, p0 + k));
                    var z1 = Vector256.LoadUnsafe(ref Unsafe.Add(ref txyRef, p1 + k));
                    var z2 = Vector256.LoadUnsafe(ref Unsafe.Add(ref txyRef, p2 + k));
                    ((z0 + (z1 * two256) + z2) * scale256).StoreUnsafe(ref Unsafe.Add(ref outRef, p0 + k));
                }
                for (; k < planeXY; k++)
                {
                    cornerDensities[p0 + k] = (tempXY[p0 + k] + (2.0f * tempXY[p1 + k]) + tempXY[p2 + k]) * inv64;
                }
            }
        }
        else if (Vector128.IsHardwareAccelerated)
        {
            Vector128<float> two128 = Vector128.Create(2.0f);
            for (int row = 0; row < ChunkSlabStride * ChunkSlabStride; row++)
            {
                int srcBase = row * ChunkSlabStride;
                int dstBase = row * xCount;
                for (int cx = 0; cx < 16; cx += 4)
                {
                    var a = Vector128.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + cx));
                    var b = Vector128.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + cx + 1));
                    var c = Vector128.LoadUnsafe(ref Unsafe.Add(ref rawRef, srcBase + cx + 2));
                    (a + (b * two128) + c).StoreUnsafe(ref Unsafe.Add(ref txRef, dstBase + cx));
                }
                tempX[dstBase + 16] = raw[srcBase + 16] + (2.0f * raw[srcBase + 17]) + raw[srcBase + 18];
                tempX[dstBase + 17] = raw[srcBase + 17] + (2.0f * raw[srcBase + 18]) + raw[srcBase + 19];
            }

            for (int z = 0; z < ChunkSlabStride; z++)
            {
                int srcZ = z * planeX;
                int dstZ = z * planeXY;
                for (int cy = 0; cy < ChunkCornerStride; cy++)
                {
                    int r0 = srcZ + (cy * xCount);
                    int r1 = r0 + xCount;
                    int r2 = r1 + xCount;
                    int dst = dstZ + (cy * xCount);
                    for (int cx = 0; cx < 16; cx += 4)
                    {
                        var y0 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txRef, r0 + cx));
                        var y1 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txRef, r1 + cx));
                        var y2 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txRef, r2 + cx));
                        (y0 + (y1 * two128) + y2).StoreUnsafe(ref Unsafe.Add(ref txyRef, dst + cx));
                    }
                    tempXY[dst + 16] = tempX[r0 + 16] + (2.0f * tempX[r1 + 16]) + tempX[r2 + 16];
                    tempXY[dst + 17] = tempX[r0 + 17] + (2.0f * tempX[r1 + 17]) + tempX[r2 + 17];
                }
            }

            Vector128<float> scale128 = Vector128.Create(inv64);
            for (int cz = 0; cz < ChunkCornerStride; cz++)
            {
                int p0 = cz * planeXY;
                int p1 = p0 + planeXY;
                int p2 = p1 + planeXY;
                for (int k = 0; k < planeXY; k += 4)
                {
                    var z0 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txyRef, p0 + k));
                    var z1 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txyRef, p1 + k));
                    var z2 = Vector128.LoadUnsafe(ref Unsafe.Add(ref txyRef, p2 + k));
                    ((z0 + (z1 * two128) + z2) * scale128).StoreUnsafe(ref Unsafe.Add(ref outRef, p0 + k));
                }
            }
        }
        else
        {
            for (int row = 0; row < ChunkSlabStride * ChunkSlabStride; row++)
            {
                int srcBase = row * ChunkSlabStride;
                int dstBase = row * xCount;
                for (int cx = 0; cx < ChunkCornerStride; cx++)
                {
                    tempX[dstBase + cx] = raw[srcBase + cx] + (2.0f * raw[srcBase + cx + 1]) + raw[srcBase + cx + 2];
                }
            }
            for (int z = 0; z < ChunkSlabStride; z++)
            {
                int srcZ = z * planeX;
                int dstZ = z * planeXY;
                for (int cy = 0; cy < ChunkCornerStride; cy++)
                {
                    int r0 = srcZ + (cy * xCount);
                    int r1 = r0 + xCount;
                    int r2 = r1 + xCount;
                    int dst = dstZ + (cy * xCount);
                    for (int cx = 0; cx < ChunkCornerStride; cx++)
                    {
                        tempXY[dst + cx] = tempX[r0 + cx] + (2.0f * tempX[r1 + cx]) + tempX[r2 + cx];
                    }
                }
            }
            for (int cz = 0; cz < ChunkCornerStride; cz++)
            {
                int p0 = cz * planeXY;
                int p1 = p0 + planeXY;
                int p2 = p1 + planeXY;
                for (int k = 0; k < planeXY; k++)
                {
                    cornerDensities[p0 + k] = (tempXY[p0 + k] + (2.0f * tempXY[p1 + k]) + tempXY[p2 + k]) * inv64;
                }
            }
        }

        // Phase 1D: Peak & trough preservation using exact center tap (x+1, y+1, z+1) in the 20^3 raw slab.
        for (int cz = 0; cz < ChunkCornerStride; cz++)
        {
            int rawZ = (cz + 1) * ChunkSlabStride * ChunkSlabStride;
            int outZ = cz * planeXY;
            for (int cy = 0; cy < ChunkCornerStride; cy++)
            {
                int rawRow = rawZ + ((cy + 1) * ChunkSlabStride) + 1;
                int outRow = outZ + (cy * xCount);
                for (int cx = 0; cx < ChunkCornerStride; cx++)
                {
                    ref float dst = ref Unsafe.Add(ref outRef, outRow + cx);
                    float rawCenter = Unsafe.Add(ref rawRef, rawRow + cx);
                    dst = ApplyPhase1DPeakTroughPreservation(dst, rawCenter);
                }
            }
        }
    }

    /// <summary>
    /// Populates the 8 corner densities of cell <c>[ix..ix+1] x [iy..iy+1] x [iz..iz+1]</c> into
    /// <paramref name="corners8"/> (indexed as <c>cx + 2 * cy + 4 * cz</c>). Zero heap allocations.
    /// </summary>
    public static void EvaluateCellCorners(
        IVoxelVolume volume,
        GeologicalStratigraphyGenerator? stratigraphy,
        int ix, int iy, int iz,
        Span<float> corners8)
    {
        Span<Voxel> voxelSlab = stackalloc Voxel[64];
        CopyRegion(volume, ix - 1, iy - 1, iz - 1, 4, 4, 4, voxelSlab, out bool hasNaturalNonAir);
        if (!hasNaturalNonAir)
        {
            corners8.Slice(0, 8).Fill(-1.0f);
            return;
        }

        Span<float> raw = stackalloc float[64];
        for (int i = 0; i < 64; i++)
        {
            raw[i] = EvaluateRawDensity(in voxelSlab[i]);
        }

        Span<float> tempX = stackalloc float[32];
        for (int dz = 0; dz < 4; dz++)
        {
            for (int dy = 0; dy < 4; dy++)
            {
                int src = 4 * (dy + (4 * dz));
                int dst = 2 * (dy + (4 * dz));
                tempX[dst]     = raw[src]     + (2.0f * raw[src + 1]) + raw[src + 2];
                tempX[dst + 1] = raw[src + 1] + (2.0f * raw[src + 2]) + raw[src + 3];
            }
        }

        Span<float> tempXY = stackalloc float[16];
        for (int dz = 0; dz < 4; dz++)
        {
            for (int cy = 0; cy < 2; cy++)
            {
                for (int cx = 0; cx < 2; cx++)
                {
                    int r0 = cx + 2 * (cy + (4 * dz));
                    int r1 = cx + 2 * (cy + 1 + (4 * dz));
                    int r2 = cx + 2 * (cy + 2 + (4 * dz));
                    tempXY[cx + 2 * (cy + (2 * dz))] = tempX[r0] + (2.0f * tempX[r1]) + tempX[r2];
                }
            }
        }

        const float inv64 = 1.0f / 64.0f;
        for (int cz = 0; cz < 2; cz++)
        {
            for (int cy = 0; cy < 2; cy++)
            {
                for (int cx = 0; cx < 2; cx++)
                {
                    int p0 = cx + 2 * (cy + (2 * cz));
                    int p1 = cx + 2 * (cy + (2 * (cz + 1)));
                    int p2 = cx + 2 * (cy + (2 * (cz + 2)));
                    float d27 = (tempXY[p0] + (2.0f * tempXY[p1]) + tempXY[p2]) * inv64;
                    float rawCenter = raw[(cx + 1) + 4 * ((cy + 1) + (4 * (cz + 1)))];
                    corners8[cx + (2 * cy) + (4 * cz)] = ApplyPhase1DPeakTroughPreservation(d27, rawCenter);
                }
            }
        }

        if (stratigraphy != null)
        {
            ApplyStratigraphyCornerOverrides(stratigraphy, voxelSlab, slabY: 4, sliceMinY: iy, sliceCountY: 1, ix, iz, corners8, cornerStrideY: 2);
        }
    }

    /// <summary>
    /// Evaluates trilinear density from 8 cell corners indexed as <c>cx + 2 * cy + 4 * cz</c> at local <c>[0..1]^3</c>.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateTrilinearDensity(ReadOnlySpan<float> corners8, float fx, float fy, float fz)
    {
        float omx = 1f - fx;
        float omy = 1f - fy;
        float omz = 1f - fz;

        float d00 = (corners8[0] * omx) + (corners8[1] * fx);
        float d10 = (corners8[2] * omx) + (corners8[3] * fx);
        float d01 = (corners8[4] * omx) + (corners8[5] * fx);
        float d11 = (corners8[6] * omx) + (corners8[7] * fx);

        float dy0 = (d00 * omy) + (d10 * fy);
        float dy1 = (d01 * omy) + (d11 * fy);
        return (dy0 * omz) + (dy1 * fz);
    }

    /// <summary>
    /// Computes the unit analytical outward normal from 8 cell corners indexed as <c>cx + 2 * cy + 4 * cz</c>.
    /// Matches <see cref="DualContouring.DualContourMesher"/> trilinear gradient normals bit-for-bit.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateTrilinearNormal(ReadOnlySpan<float> corners8, float fx, float fy, float fz)
    {
        fx = Math.Clamp(fx, 0f, 1f);
        fy = Math.Clamp(fy, 0f, 1f);
        fz = Math.Clamp(fz, 0f, 1f);

        float omx = 1f - fx;
        float omy = 1f - fy;
        float omz = 1f - fz;

        float d000 = corners8[0];
        float d100 = corners8[1];
        float d010 = corners8[2];
        float d110 = corners8[3];
        float d001 = corners8[4];
        float d101 = corners8[5];
        float d011 = corners8[6];
        float d111 = corners8[7];

        float dx =
            (d100 - d000) * omy * omz +
            (d110 - d010) * fy * omz +
            (d101 - d001) * omy * fz +
            (d111 - d011) * fy * fz;

        float dy =
            (d010 - d000) * omx * omz +
            (d110 - d100) * fx * omz +
            (d011 - d001) * omx * fz +
            (d111 - d101) * fx * fz;

        float dz =
            (d001 - d000) * omx * omy +
            (d101 - d100) * fx * omy +
            (d011 - d010) * omx * fy +
            (d111 - d110) * fx * fy;

        Vector3 grad = new(-dx, -dy, -dz);
        float lenSq = grad.LengthSquared();
        if (lenSq < 1e-6f)
        {
            return Vector3.UnitY;
        }

        return grad / MathF.Sqrt(lenSq);
    }

    /// <summary>
    /// Samples the continuous smooth SDF density at world coordinates (x, y, z). Zero heap allocations.
    /// </summary>
    public static float SampleDensity(
        IVoxelVolume volume,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x, float y, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iy = (int)MathF.Floor(y);
        int iz = (int)MathF.Floor(z);
        Span<float> corners8 = stackalloc float[8];
        EvaluateCellCorners(volume, stratigraphy, ix, iy, iz, corners8);
        return EvaluateTrilinearDensity(corners8, x - ix, y - iy, z - iz);
    }

    /// <summary>
    /// Samples both the continuous smooth SDF density and analytical unit outward normal at world (x, y, z).
    /// Zero heap allocations.
    /// </summary>
    public static void SampleDensityAndNormal(
        IVoxelVolume volume,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x, float y, float z,
        out float density,
        out Vector3 unitNormal)
    {
        int ix = (int)MathF.Floor(x);
        int iy = (int)MathF.Floor(y);
        int iz = (int)MathF.Floor(z);
        float fx = x - ix;
        float fy = y - iy;
        float fz = z - iz;
        Span<float> corners8 = stackalloc float[8];
        EvaluateCellCorners(volume, stratigraphy, ix, iy, iz, corners8);
        density = EvaluateTrilinearDensity(corners8, fx, fy, fz);
        unitNormal = EvaluateTrilinearNormal(corners8, fx, fy, fz);
    }

    /// <summary>
    /// Searches the vertical column at continuous world (<paramref name="x"/>, <paramref name="z"/>) over
    /// [<paramref name="minY"/>, <paramref name="maxY"/>] for a solid-to-air smooth SDF surface crossing
    /// (<c>density == IsoLevel</c>, solid below, air above).
    /// When <paramref name="preferredY"/> is supplied, selects the crossing closest to it; otherwise selects the highest crossing.
    /// Zero heap allocations.
    /// </summary>
    public static bool TryFindSurfaceInColumn(
        IVoxelVolume volume,
        GeologicalStratigraphyGenerator? stratigraphy,
        float x, float z,
        float minY, float maxY,
        float? preferredY,
        out float surfaceY,
        out Vector3 unitNormal)
    {
        surfaceY = 0f;
        unitNormal = Vector3.UnitY;

        if (maxY < minY) return false;

        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        float fx = x - ix;
        float fz = z - iz;
        float omx = 1f - fx;
        float omz = 1f - fz;

        int iyMin = (int)MathF.Floor(minY);
        int iyMax = (int)MathF.Floor(maxY);

        Span<Voxel> voxelSlab = stackalloc Voxel[MaxColumnSlabVoxels];
        Span<float> raw = stackalloc float[MaxColumnSlabVoxels];
        Span<float> tempX = stackalloc float[2 * MaxColumnSlabY * 4];
        Span<float> tempXY = stackalloc float[2 * (MaxColumnSliceCells + 1) * 4];
        Span<float> corners = stackalloc float[2 * (MaxColumnSliceCells + 1) * 2];
        Span<float> cellCorners = stackalloc float[8];

        bool found = false;
        float bestDist = float.MaxValue;

        for (int sliceMax = iyMax; sliceMax >= iyMin; sliceMax -= MaxColumnSliceCells)
        {
            int sliceMin = Math.Max(iyMin, sliceMax - MaxColumnSliceCells + 1);
            int sliceCount = sliceMax - sliceMin + 1; // 1..8
            int slabY = sliceCount + 3;               // 4..11
            int slabCount = 4 * slabY * 4;

            CopyRegion(volume, ix - 1, sliceMin - 1, iz - 1, 4, slabY, 4, voxelSlab, out bool hasNaturalNonAir);
            if (!hasNaturalNonAir)
            {
                continue;
            }

            for (int i = 0; i < slabCount; i++)
            {
                raw[i] = EvaluateRawDensity(in voxelSlab[i]);
            }

            for (int dz = 0; dz < 4; dz++)
            {
                for (int dy = 0; dy < slabY; dy++)
                {
                    int src = 4 * (dy + (slabY * dz));
                    int dst = 2 * (dy + (slabY * dz));
                    tempX[dst]     = raw[src]     + (2.0f * raw[src + 1]) + raw[src + 2];
                    tempX[dst + 1] = raw[src + 1] + (2.0f * raw[src + 2]) + raw[src + 3];
                }
            }

            int cornerStrideY = sliceCount + 1;
            for (int dz = 0; dz < 4; dz++)
            {
                for (int cy = 0; cy < cornerStrideY; cy++)
                {
                    for (int cx = 0; cx < 2; cx++)
                    {
                        int r0 = cx + 2 * (cy + (slabY * dz));
                        int r1 = cx + 2 * (cy + 1 + (slabY * dz));
                        int r2 = cx + 2 * (cy + 2 + (slabY * dz));
                        tempXY[cx + 2 * (cy + (cornerStrideY * dz))] = tempX[r0] + (2.0f * tempX[r1]) + tempX[r2];
                    }
                }
            }

            const float inv64 = 1.0f / 64.0f;
            for (int cz = 0; cz < 2; cz++)
            {
                for (int cy = 0; cy < cornerStrideY; cy++)
                {
                    for (int cx = 0; cx < 2; cx++)
                    {
                        int p0 = cx + 2 * (cy + (cornerStrideY * cz));
                        int p1 = cx + 2 * (cy + (cornerStrideY * (cz + 1)));
                        int p2 = cx + 2 * (cy + (cornerStrideY * (cz + 2)));
                        float d27 = (tempXY[p0] + (2.0f * tempXY[p1]) + tempXY[p2]) * inv64;
                        float rawCenter = raw[(cx + 1) + 4 * ((cy + 1) + (slabY * (cz + 1)))];
                        corners[cx + 2 * (cy + (cornerStrideY * cz))] = ApplyPhase1DPeakTroughPreservation(d27, rawCenter);
                    }
                }
            }

            if (stratigraphy != null)
            {
                ApplyStratigraphyCornerOverrides(stratigraphy, voxelSlab, slabY, sliceMin, sliceCount, ix, iz, corners, cornerStrideY);
            }

            for (int localIy = sliceCount - 1; localIy >= 0; localIy--)
            {
                int rowBot = 2 * localIy;
                int rowTop = 2 * (localIy + 1);
                int zStride = 2 * cornerStrideY;

                float d000 = corners[rowBot];
                float d100 = corners[rowBot + 1];
                float d010 = corners[rowTop];
                float d110 = corners[rowTop + 1];
                float d001 = corners[rowBot + zStride];
                float d101 = corners[rowBot + zStride + 1];
                float d011 = corners[rowTop + zStride];
                float d111 = corners[rowTop + zStride + 1];

                float dBot = (((d000 * omx) + (d100 * fx)) * omz) + (((d001 * omx) + (d101 * fx)) * fz);
                float dTop = (((d010 * omx) + (d110 * fx)) * omz) + (((d011 * omx) + (d111 * fx)) * fz);

                if (dBot > IsoLevel && dTop <= IsoLevel)
                {
                    float denom = dBot - dTop;
                    float fy = denom > 1e-6f ? Math.Clamp(dBot / denom, 0.0f, 1.0f) : 0.5f;
                    float candidateY = (sliceMin + localIy) + fy;
                    if (candidateY < minY - 0.05f || candidateY > maxY + 0.05f)
                    {
                        continue;
                    }

                    cellCorners[0] = d000;
                    cellCorners[1] = d100;
                    cellCorners[2] = d010;
                    cellCorners[3] = d110;
                    cellCorners[4] = d001;
                    cellCorners[5] = d101;
                    cellCorners[6] = d011;
                    cellCorners[7] = d111;

                    if (!preferredY.HasValue)
                    {
                        surfaceY = candidateY;
                        unitNormal = EvaluateTrilinearNormal(cellCorners, fx, fy, fz);
                        return true;
                    }

                    float dist = MathF.Abs(candidateY - preferredY.Value);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        surfaceY = candidateY;
                        unitNormal = EvaluateTrilinearNormal(cellCorners, fx, fy, fz);
                        found = true;
                    }
                }
            }

            if (found && !preferredY.HasValue)
            {
                return true;
            }
        }

        return found;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CopyRegion(
        IVoxelVolume volume,
        int minX, int minY, int minZ,
        int sizeX, int sizeY, int sizeZ,
        Span<Voxel> dest,
        out bool hasNaturalNonAir)
    {
        if (volume is VoxelWorld vw)
        {
            vw.CopyVoxelRegion(minX, minY, minZ, sizeX, sizeY, sizeZ, dest, out hasNaturalNonAir);
            return;
        }

        hasNaturalNonAir = false;
        for (int dz = 0; dz < sizeZ; dz++)
        {
            int wz = minZ + dz;
            int zBase = dz * sizeY * sizeX;
            for (int dy = 0; dy < sizeY; dy++)
            {
                int wy = minY + dy;
                int rowBase = zBase + (dy * sizeX);
                for (int dx = 0; dx < sizeX; dx++)
                {
                    Voxel v = volume.GetVoxel(minX + dx, wy, wz);
                    dest[rowBase + dx] = v;
                    if (!v.IsAir && !GreedyVoxelMesher.IsArchitecturalVoxel(in v))
                    {
                        hasNaturalNonAir = true;
                    }
                }
            }
        }
    }

    private static void ApplyStratigraphyCornerOverrides(
        GeologicalStratigraphyGenerator stratigraphy,
        ReadOnlySpan<Voxel> voxelSlab,
        int slabY,
        int sliceMinY,
        int sliceCountY,
        int ix,
        int iz,
        Span<float> corners,
        int cornerStrideY)
    {
        float s00 = stratigraphy.GetContinuousSurfaceElevation(ix, iz);
        float s10 = stratigraphy.GetContinuousSurfaceElevation(ix + 1, iz);
        float s01 = stratigraphy.GetContinuousSurfaceElevation(ix, iz + 1);
        float s11 = stratigraphy.GetContinuousSurfaceElevation(ix + 1, iz + 1);

        int f00 = (int)MathF.Floor(s00);
        int f10 = (int)MathF.Floor(s10);
        int f01 = (int)MathF.Floor(s01);
        int f11 = (int)MathF.Floor(s11);

        // Outer neighbor floors (-1 and +2) computed lazily only if any corner in the column lies within +/-4.5m.
        int fn10 = int.MinValue, fp20 = int.MinValue, fn11 = int.MinValue, fp21 = int.MinValue;
        int f0n1 = int.MinValue, f0p2 = int.MinValue, f1n1 = int.MinValue, f1p2 = int.MinValue;

        for (int cz = 0; cz < 2; cz++)
        {
            int wz = iz + cz;
            int sz = cz + 1;
            for (int cx = 0; cx < 2; cx++)
            {
                int wx = ix + cx;
                int sx = cx + 1;
                float surfY = cz == 0 ? (cx == 0 ? s00 : s10) : (cx == 0 ? s01 : s11);

                for (int cy = 0; cy <= sliceCountY; cy++)
                {
                    int wy = sliceMinY + cy;
                    if (MathF.Abs(wy - surfY) > ContinuousSurfaceBandMeters) continue;

                    int sy = cy + 1;
                    ref readonly Voxel center = ref voxelSlab[sx + 4 * (sy + slabY * sz)];
                    ref readonly Voxel below = ref voxelSlab[sx + 4 * (sy - 1 + slabY * sz)];
                    ref readonly Voxel above = ref voxelSlab[sx + 4 * (sy + 1 + slabY * sz)];
                    ref readonly Voxel nbNegX = ref voxelSlab[(sx - 1) + 4 * (sy + slabY * sz)];
                    ref readonly Voxel nbPosX = ref voxelSlab[(sx + 1) + 4 * (sy + slabY * sz)];
                    ref readonly Voxel nbNegZ = ref voxelSlab[sx + 4 * (sy + slabY * (sz - 1))];
                    ref readonly Voxel nbPosZ = ref voxelSlab[sx + 4 * (sy + slabY * (sz + 1))];

                    int fNegX = cx == 1 ? (cz == 0 ? f00 : f01) : (cz == 0 ? (fn10 != int.MinValue ? fn10 : (fn10 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix - 1, iz)))) : (fn11 != int.MinValue ? fn11 : (fn11 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix - 1, iz + 1)))));
                    int fPosX = cx == 0 ? (cz == 0 ? f10 : f11) : (cz == 0 ? (fp20 != int.MinValue ? fp20 : (fp20 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix + 2, iz)))) : (fp21 != int.MinValue ? fp21 : (fp21 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix + 2, iz + 1)))));
                    int fNegZ = cz == 1 ? (cx == 0 ? f00 : f10) : (cx == 0 ? (f0n1 != int.MinValue ? f0n1 : (f0n1 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix, iz - 1)))) : (f1n1 != int.MinValue ? f1n1 : (f1n1 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix + 1, iz - 1)))));
                    int fPosZ = cz == 0 ? (cx == 0 ? f01 : f11) : (cx == 0 ? (f0p2 != int.MinValue ? f0p2 : (f0p2 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix, iz + 2)))) : (f1p2 != int.MinValue ? f1p2 : (f1p2 = (int)MathF.Floor(stratigraphy.GetContinuousSurfaceElevation(ix + 1, iz + 2)))));

                    if (TryComputeIntactNaturalSurfaceCornerDensity(
                            stratigraphy.WorldSeed, wx, wy, wz, surfY,
                            in center, in below, in above,
                            in nbNegX, fNegX, in nbPosX, fPosX, in nbNegZ, fNegZ, in nbPosZ, fPosZ,
                            out float contDensity))
                    {
                        corners[cx + 2 * (cy + (cornerStrideY * cz))] = contDensity;
                    }
                }
            }
        }
    }
}
