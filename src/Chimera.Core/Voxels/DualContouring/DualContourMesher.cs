using Chimera.Core.Macro.Atmosphere;
using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Voxels.DualContouring;

/// <summary>
/// High-performance unmanaged Hybrid Dual Contouring mesher for Project Chimera.
/// Implements <see cref="IVoxelMesher"/> to extract watertight, seamless smooth polygon surfaces
/// directly from unmanaged 12-byte voxel volumes + continuous stratigraphy SDF (eliminating 1m
/// hillside terrace ripples while preserving mountain peak character), while cleanly decoupling
/// crisp 90-degree architectural buildings (<see cref="VoxelFlags.Architectural"/>, timber, metals)
/// via a separate zero-allocation greedy architectural pass.
/// Thread-safe via per-thread preallocated workspaces; zero steady-state heap allocations.
/// </summary>
public sealed class DualContourMesher : IVoxelMesher
{
    private const int CellStride = VoxelChunk.SizeX + 1;    // 17 cells [0..16] per axis
    private const int CornerStride = VoxelChunk.SizeX + 2;  // 18 corners [0..17] per axis
    private const int SlabStride = VoxelChunk.SizeX + 4;    // 20 voxels [-1..18] per axis
    private const int SlabVolume = SlabStride * SlabStride * SlabStride; // 8,000 voxels

    private sealed class MesherWorkspace
    {
        public readonly Voxel[] VoxelSlab = new Voxel[SlabVolume];
        public readonly float[] RawDensities = new float[SlabVolume];
        public readonly float[] TempX = new float[CornerStride * SlabStride * SlabStride];
        public readonly float[] TempXY = new float[CornerStride * CornerStride * SlabStride];
        public readonly float[] CornerDensities = new float[CornerStride * CornerStride * CornerStride];
        public readonly float[] ColumnSurfaceY = new float[CornerStride * CornerStride];
        public readonly int[] CellVertexMap = new int[CellStride * CellStride * CellStride];
        public DualContourVertex[] VertexBuffer = new DualContourVertex[8192];
        public int[] IndexBuffer = new int[16384];
        public readonly GreedyVoxelMesher FluidMesher = new();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EnsureVertexCapacity(int minCap)
        {
            if (VertexBuffer.Length < minCap)
            {
                Array.Resize(ref VertexBuffer, Math.Max(minCap, VertexBuffer.Length * 2));
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EnsureIndexCapacity(int minCap)
        {
            if (IndexBuffer.Length < minCap)
            {
                Array.Resize(ref IndexBuffer, Math.Max(minCap, IndexBuffer.Length * 2));
            }
        }
    }

    [ThreadStatic]
    private static MesherWorkspace? t_workspace;

    private static MesherWorkspace GetWorkspace() => t_workspace ??= new MesherWorkspace();

    private readonly GeologicalStratigraphyGenerator? _stratigraphy;

    /// <summary>
    /// Enables Phase 13.4 bottom-up 2x2x2 interior QEF octree simplification on smooth untouched terrain waveforms
    /// while preserving bit-exact 17x17x17 chunk seams, sharp cliffs, and crisp 90-degree architectural buildings.
    /// </summary>
    public bool EnableAdaptiveOctreeCollapse { get; set; } = true;

    /// <summary>Maximum normalized QEF plane residual error eligible for 2x2x2 octant collapse.</summary>
    public float AdaptiveCollapseResidualThreshold { get; set; } = 0.0045f;

    /// <summary>
    /// Enables a second bottom-up 4x4x4 interior QEF octree collapse pass for distant LOD chunks,
    /// further reducing smooth hillside polygon density while keeping 17x17x17 seams bit-exact.
    /// </summary>
    public bool EnableDistantLevel2OctreeCollapse { get; set; } = false;

    /// <summary>Number of interior 2x2x2 smooth octants collapsed during the most recent <see cref="GenerateMesh"/> call.</summary>
    public int LastCollapsedOctants { get; private set; }

    /// <summary>Number of redundant triangles eliminated by QEF octree vertex unification during the most recent call.</summary>
    public int LastEliminatedTriangles { get; private set; }

    private readonly AlpineClimateSettings _climate;

    public DualContourMesher(GeologicalStratigraphyGenerator? stratigraphy = null, AlpineClimateSettings? climate = null)
    {
        _stratigraphy = stratigraphy;
        _climate = climate ?? AlpineClimateSettings.Default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CornerIdx(int x, int y, int z) => x + CornerStride * (y + CornerStride * z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CellIdx(int x, int y, int z) => x + CellStride * (y + CellStride * z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int SlabIdx(int x, int y, int z) => (x + 1) + SlabStride * ((y + 1) + SlabStride * (z + 1));

    /// <summary>
    /// Identifies whether a material is architectural (worked stone, masonry, timber, metals)
    /// which requires razor-sharp 90-degree corners and zero smoothing penalty.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsArchitectural(MaterialId mat)
    {
        if (mat == MaterialId.None) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(mat);
        return cat == MaterialCategory.Organic || cat == MaterialCategory.Metal ||
               mat == MaterialId.RockGranite || mat == MaterialId.RockBasalt || mat == MaterialId.RockLimestone ||
               mat == MaterialId.WoodOak || mat == MaterialId.WoodPine || mat == MaterialId.WoodTowerCap;
    }

    /// <summary>
    /// Identifies whether a specific voxel instance is crisp 90-degree architectural geometry
    /// that must be decoupled from smooth organic Dual Contouring terrain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsArchitecturalVoxel(in Voxel v) => GreedyVoxelMesher.IsArchitecturalVoxel(in v);

    /// <summary>
    /// Evaluates the raw discrete scalar density field at integer coordinate (x, y, z) for natural terrain.
    /// Architectural voxels (buildings, walls, foundations, timber, metals) evaluate as -1.0f here so
    /// smooth terrain never melts buildings into blobs and never pulls clay up along building walls.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateRawDensity(IVoxelVolume volume, int x, int y, int z, int sizeX = 16, int sizeY = 16, int sizeZ = 16)
    {
        Voxel v = volume.GetVoxel(x, y, z);
        if (v.IsAir)
        {
            return -1.0f;
        }

        if (IsArchitecturalVoxel(in v))
        {
            return -1.0f;
        }

        if (v.IsFluid)
        {
            // Fractional fluid volume: -1.0 (empty) to 0.0 (full 1m fluid surface)
            return -1.0f + (v.FluidVolume / 255.0f);
        }

        if (v.IsSolid)
        {
            float strainPenalty = v.Sliders.StrainNormalized * 0.3f;
            return 1.0f - strainPenalty;
        }

        return -1.0f;
    }

    /// <summary>
    /// Evaluates the continuous spatial density field via a 27-tap (3x3x3) Gaussian-weighted stencil
    /// for carved/modified voxel volumes, producing smooth curvature without harsh 1m voxel stepping.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateDensity(IVoxelVolume volume, int x, int y, int z, int sizeX = 16, int sizeY = 16, int sizeZ = 16)
    {
        float weightedSum = 0.0f;
        for (int dz = -1; dz <= 1; dz++)
        {
            int az = dz == 0 ? 1 : 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                int ay = dy == 0 ? 1 : 0;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int ax = dx == 0 ? 1 : 0;
                    // Separable 3D binomial weights [1, 2, 1]^3: center=8, face=4, edge=2, corner=1 (sum=64)
                    float w = (float)(1 << (ax + ay + az));
                    weightedSum += EvaluateRawDensity(volume, x + dx, y + dy, z + dz, sizeX, sizeY, sizeZ) * w;
                }
            }
        }

        return weightedSum * (1.0f / 64.0f);
    }

    /// <summary>
    /// Enforces crystallographic cleavage facets for exposed natural rock (igneous, sedimentary, metamorphic)
    /// while allowing soft soils and sediments to retain smooth organic curvature.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 QuantizeToCleavageFacet(Vector3 normal, MaterialId material)
    {
        // Igneous crystalline rock (Granite, Basalt, Gabbro, Diorite, Andesite, Dacite, Rhyolite):
        // Orthogonal joint snapping on steep/flat axes + angular faceted fracture planes on slanted crags
        if (material == MaterialId.RockGranite || material == MaterialId.RockBasalt || material == MaterialId.RockGabbro ||
            material == MaterialId.RockDiorite || material == MaterialId.RockAndesite || material == MaterialId.RockDacite ||
            material == MaterialId.RockRhyolite)
        {
            float ax = MathF.Abs(normal.X);
            float ay = MathF.Abs(normal.Y);
            float az = MathF.Abs(normal.Z);

            if (ay > 0.95f) return new Vector3(0f, MathF.Sign(normal.Y), 0f);
            if (ax > 0.95f) return new Vector3(MathF.Sign(normal.X), 0f, 0f);
            if (az > 0.95f) return new Vector3(0f, 0f, MathF.Sign(normal.Z));

            Vector3 facet = new(
                MathF.Round(normal.X * 2.0f) * 0.5f,
                MathF.Round(normal.Y * 2.0f) * 0.5f,
                MathF.Round(normal.Z * 2.0f) * 0.5f);
            float facetLenSq = facet.LengthSquared();
            if (facetLenSq > 1e-4f)
            {
                facet /= MathF.Sqrt(facetLenSq);
                return Vector3.Normalize(Vector3.Lerp(normal, facet, 0.48f));
            }
            return normal;
        }

        // Obsidian: Conchoidal fracture scalpel facet
        if (material == MaterialId.RockObsidian)
        {
            Vector3 conchoidal = new(
                MathF.Round(normal.X * 2.0f) * 0.5f,
                MathF.Round(normal.Y * 2.0f) * 0.5f,
                MathF.Round(normal.Z * 2.0f) * 0.5f);
            float lenSq = conchoidal.LengthSquared();
            return lenSq > 1e-4f ? (conchoidal / MathF.Sqrt(lenSq)) : normal;
        }

        // Sedimentary rock (Limestone, Sandstone, Shale, Dolomite, Chalk, Mudstone, Chert):
        // Flatter horizontal bedding ledges + sharper sub-vertical cliff risers
        if (material == MaterialId.RockLimestone || material == MaterialId.RockSandstone || material == MaterialId.RockShale ||
            material == MaterialId.RockDolomite || material == MaterialId.RockChalk || material == MaterialId.RockMudstone ||
            material == MaterialId.RockChert)
        {
            float ay = MathF.Abs(normal.Y);
            if (ay > 0.86f)
            {
                return Vector3.Normalize(Vector3.Lerp(normal, new Vector3(0f, MathF.Sign(normal.Y), 0f), 0.52f));
            }
            if (ay < 0.55f)
            {
                Vector3 steepened = new(normal.X, normal.Y * 0.45f, normal.Z);
                float lenSq = steepened.LengthSquared();
                if (lenSq > 1e-4f)
                {
                    return Vector3.Normalize(Vector3.Lerp(normal, steepened / MathF.Sqrt(lenSq), 0.42f));
                }
            }
            return normal;
        }

        // Metamorphic rock (Slate, Gneiss, Schist, Quartzite, Marble, Phyllite): foliated cleavage facets
        if (material == MaterialId.RockSlate || material == MaterialId.RockGneiss || material == MaterialId.RockSchist ||
            material == MaterialId.RockQuartzite || material == MaterialId.RockMarble || material == MaterialId.RockPhyllite)
        {
            Vector3 foliated = new(
                MathF.Round(normal.X * 2.5f) * 0.4f,
                MathF.Round(normal.Y * 2.5f) * 0.4f,
                MathF.Round(normal.Z * 2.5f) * 0.4f);
            float lenSq = foliated.LengthSquared();
            if (lenSq > 1e-4f)
            {
                return Vector3.Normalize(Vector3.Lerp(normal, foliated / MathF.Sqrt(lenSq), 0.36f));
            }
            return normal;
        }

        // Natural terrain soils (Loam, Clay, Sand, Silt, Peat, Humus) & Snow: Retain smooth continuous curvature
        return normal;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRockCategory(MaterialCategory cat) =>
        cat == MaterialCategory.SedimentaryRock ||
        cat == MaterialCategory.MetamorphicRock ||
        cat == MaterialCategory.IgneousExtrusiveRock ||
        cat == MaterialCategory.IgneousIntrusiveRock;

    // Search order of FindNearestNaturalSolid: the cell's own layer, then the floor below, then the layers above;
    // in each layer the cell corners (0, +1) before the outer ring (-1, +2).
    private static readonly int[] NearestDy = { 0, -1, 1, 2 };
    private static readonly int[] NearestDxz = { 0, 1, -1, 2 };

    /// <summary>
    /// Finds a solid natural voxel around cell (x, y, z) in the 4 x 4 x 4 block from -1 to +2 on each axis. The nearest
    /// layer wins and the floor below comes before the layers above, so an overhang or a trunk 2 voxels above does
    /// not give the ground vertex its material. Returns <see cref="Voxel.Air"/> if the block has no solid natural voxel.
    /// </summary>
    public static Voxel FindNearestNaturalSolid(IVoxelVolume volume, int x, int y, int z)
    {
        for (int iy = 0; iy < NearestDy.Length; iy++)
        {
            for (int iz = 0; iz < NearestDxz.Length; iz++)
            {
                for (int ix = 0; ix < NearestDxz.Length; ix++)
                {
                    Voxel candidate = volume.GetVoxel(x + NearestDxz[ix], y + NearestDy[iy], z + NearestDxz[iz]);
                    if (candidate.IsSolid && !IsArchitecturalVoxel(in candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return Voxel.Air;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Voxel FindNearestNaturalSolidSlab(ReadOnlySpan<Voxel> slab, int x, int y, int z)
    {
        for (int iy = 0; iy < NearestDy.Length; iy++)
        {
            int sy = y + NearestDy[iy];
            for (int iz = 0; iz < NearestDxz.Length; iz++)
            {
                int sz = z + NearestDxz[iz];
                for (int ix = 0; ix < NearestDxz.Length; ix++)
                {
                    Voxel candidate = slab[SlabIdx(x + NearestDxz[ix], sy, sz)];
                    if (candidate.IsSolid && !IsArchitecturalVoxel(in candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return Voxel.Air;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNaturalRockVoxel(in Voxel v)
    {
        if (!v.IsSolid || IsArchitecturalVoxel(in v)) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(v.Material);
        return IsRockCategory(cat) || cat == MaterialCategory.Ore || cat == MaterialCategory.Gem;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNaturalExposedRockCornerSlab(ReadOnlySpan<Voxel> slab, int cx, int cy, int cz, in Voxel centerVoxel)
    {
        if (IsNaturalRockVoxel(in centerVoxel)) return true;
        if (!centerVoxel.IsAir) return false;
        Voxel below = slab[SlabIdx(cx, cy - 1, cz)];
        return IsNaturalRockVoxel(in below);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    /// <summary>
    /// Computes the normalized gradient (surface normal) at world point p via central difference.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 EvaluateNormal(IVoxelVolume volume, Vector3 p, int sizeX = 16, int sizeY = 16, int sizeZ = 16)
    {
        int x = (int)MathF.Round(p.X);
        int y = (int)MathF.Round(p.Y);
        int z = (int)MathF.Round(p.Z);

        float dx = EvaluateDensity(volume, x + 1, y, z, sizeX, sizeY, sizeZ) - EvaluateDensity(volume, x - 1, y, z, sizeX, sizeY, sizeZ);
        float dy = EvaluateDensity(volume, x, y + 1, z, sizeX, sizeY, sizeZ) - EvaluateDensity(volume, x, y - 1, z, sizeX, sizeY, sizeZ);
        float dz = EvaluateDensity(volume, x, y, z + 1, sizeX, sizeY, sizeZ) - EvaluateDensity(volume, x, y, z - 1, sizeX, sizeY, sizeZ);

        Vector3 grad = new(-dx, -dy, -dz);
        float lenSq = grad.LengthSquared();
        if (lenSq < 1e-6f)
        {
            return Vector3.UnitY;
        }

        return grad / MathF.Sqrt(lenSq);
    }

    /// <summary>
    /// Computes the continuous analytical trilinear gradient normal directly from cached corner densities
    /// using exact cell-local [0..1] coordinates for bit-for-bit identical seam normals across chunk borders.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 EvaluateTrilinearNormalLocal(ReadOnlySpan<float> cornerDensities, int cellX, int cellY, int cellZ, Vector3 localPos)
    {
        float fx = Math.Clamp(localPos.X, 0f, 1f);
        float fy = Math.Clamp(localPos.Y, 0f, 1f);
        float fz = Math.Clamp(localPos.Z, 0f, 1f);

        float omx = 1f - fx;
        float omy = 1f - fy;
        float omz = 1f - fz;

        float d000 = cornerDensities[CornerIdx(cellX, cellY, cellZ)];
        float d100 = cornerDensities[CornerIdx(cellX + 1, cellY, cellZ)];
        float d010 = cornerDensities[CornerIdx(cellX, cellY + 1, cellZ)];
        float d110 = cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ)];
        float d001 = cornerDensities[CornerIdx(cellX, cellY, cellZ + 1)];
        float d101 = cornerDensities[CornerIdx(cellX + 1, cellY, cellZ + 1)];
        float d011 = cornerDensities[CornerIdx(cellX, cellY + 1, cellZ + 1)];
        float d111 = cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ + 1)];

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
    /// Primary entry point fulfilling <see cref="IVoxelMesher"/>.
    /// Generates watertight, seam-free smooth geometry directly into <paramref name="outputMesh"/>.
    /// </summary>
    public void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        GenerateMesh(
            chunk,
            outputMesh,
            volume,
            EnableAdaptiveOctreeCollapse,
            AdaptiveCollapseResidualThreshold,
            EnableDistantLevel2OctreeCollapse);
    }

    /// <summary>
    /// Thread-safe entry point accepting explicit collapse parameters on the stack (used by <see cref="FoveatedDetailMesher"/>).
    /// </summary>
    public void GenerateMesh(
        VoxelChunk chunk,
        ChunkMeshData outputMesh,
        IVoxelVolume? volume,
        bool enableAdaptiveCollapse,
        float adaptiveCollapseThreshold,
        bool enableDistantLevel2Collapse)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(outputMesh);

        outputMesh.Reset(chunk.Coord);

        // Only skip empty chunks when no positive-boundary neighbor contains solid geometry to bridge
        if (volume is ChunkNeighborhood cn)
        {
            if (!cn.HasAnyNonEmptyPositiveOctant())
            {
                return;
            }
        }
        else if (chunk.IsEmpty && volume == null)
        {
            return;
        }

        MesherWorkspace ws = GetWorkspace();
        IVoxelVolume queryVolume = volume ?? chunk;
        const int sizeX = VoxelChunk.SizeX;
        const int sizeY = VoxelChunk.SizeY;
        const int sizeZ = VoxelChunk.SizeZ;

        // Reset preallocated 17x17x17 spatial index table mapping (x, y, z) cell to dual vertex index (-1 if none)
        Array.Fill(ws.CellVertexMap, -1);

        int chunkWorldX = chunk.Coord.X * sizeX;
        int chunkWorldY = chunk.Coord.Y * sizeY;
        int chunkWorldZ = chunk.Coord.Z * sizeZ;
        bool useContinuousSdf = _stratigraphy != null;

        float minSurfY = float.MaxValue;
        float maxSurfY = float.MinValue;
        if (useContinuousSdf)
        {
            for (int cz = 0; cz <= sizeZ + 1; cz++)
            {
                float wz = chunkWorldZ + cz;
                for (int cx = 0; cx <= sizeX + 1; cx++)
                {
                    float sy = _stratigraphy!.GetContinuousSurfaceElevation(chunkWorldX + cx, wz);
                    ws.ColumnSurfaceY[cx + (CornerStride * cz)] = sy;
                    if (sy < minSurfY) minSurfY = sy;
                    if (sy > maxSurfY) maxSurfY = sy;
                }
            }
        }

        // Copy volume into a flat 20^3 slab covering [-1..18]^3 and convert to raw densities in one pass.
        Span<Voxel> slab = ws.VoxelSlab.AsSpan();
        Span<float> rawDensities = ws.RawDensities.AsSpan();
        bool hasArchitectural = PopulateSlabAndRawDensities(queryVolume, slab, rawDensities);

        // Vectorized separable 27-tap [1, 2, 1]^3 / 64 density evaluation across all 18^3 corners (Vector256/Vector128 + scalar fallback).
        Span<float> cornerDensities = ws.CornerDensities.AsSpan();
        Evaluate27TapDensitySimd(rawDensities, ws.TempX.AsSpan(), ws.TempXY.AsSpan(), cornerDensities);

        // Apply continuous stratigraphy SDF on intact natural surface corners within +/-4.5m of surface elevation.
        if (useContinuousSdf && (chunkWorldY + sizeY + 1) >= (minSurfY - 4.5f) && chunkWorldY <= (maxSurfY + 4.5f))
        {
            ReadOnlySpan<float> colSurf = ws.ColumnSurfaceY;
            for (int cz = 0; cz <= sizeZ + 1; cz++)
            {
                for (int cy = 0; cy <= sizeY + 1; cy++)
                {
                    int worldY = chunkWorldY + cy;
                    if (worldY < (minSurfY - 4.5f) || worldY > (maxSurfY + 4.5f)) continue;

                    for (int cx = 0; cx <= sizeX + 1; cx++)
                    {
                        float surfY = colSurf[cx + (CornerStride * cz)];
                        if (MathF.Abs(worldY - surfY) <= 4.5f &&
                            IsIntactNaturalSurfaceCornerSlab(slab, colSurf, cx, cy, cz, chunkWorldX, chunkWorldZ, worldY, surfY))
                        {
                            float density = (surfY + 0.001f) - worldY;
                            if (MathF.Abs(density) < 1.15f)
                            {
                                Voxel centerVoxel = slab[SlabIdx(cx, cy, cz)];
                                if (IsNaturalExposedRockCornerSlab(slab, cx, cy, cz, in centerVoxel))
                                {
                                    float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(
                                        _stratigraphy!.WorldSeed, chunkWorldX + cx, worldY, chunkWorldZ + cz);
                                    density += crag * 0.22f;
                                }
                            }
                            cornerDensities[CornerIdx(cx, cy, cz)] = Math.Clamp(density, -1.0f, 1.0f);
                        }
                    }
                }
            }
        }

        int vertexCount = 0;
        int indexCount = 0;
        int collapsedOctants = 0;
        int eliminatedTriangles = 0;

        Span<Vector3> edgeIntersections = stackalloc Vector3[12];
        Span<Vector3> edgeNormals = stackalloc Vector3[12];

        // Pass 1: For each cell in [0..16]^3 (17x17x17), detect edge crossings, solve QEF, and emit dual vertex.
        // Cells at x=16, y=16, z=16 mirror cell 0 of the adjacent +X/+Y/+Z chunks so boundary quads stitch watertight.
        for (int z = 0; z <= sizeZ; z++)
        {
            for (int y = 0; y <= sizeY; y++)
            {
                for (int x = 0; x <= sizeX; x++)
                {
                    // Quick 8-corner sign homogeneity rejection (skips ~92% of empty/solid interior cells in O(1))
                    float c000 = cornerDensities[CornerIdx(x, y, z)];
                    bool firstPositive = c000 > 0f;
                    bool hasSignChange =
                        (cornerDensities[CornerIdx(x + 1, y, z)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x, y + 1, z)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x + 1, y + 1, z)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x, y, z + 1)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x + 1, y, z + 1)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x, y + 1, z + 1)] > 0f) != firstPositive ||
                        (cornerDensities[CornerIdx(x + 1, y + 1, z + 1)] > 0f) != firstPositive;

                    if (!hasSignChange)
                    {
                        continue;
                    }

                    int crossingCount = 0;
                    Vector3 cellMin = new(x, y, z);

                    // Check 12 edges of this cell
                    // 4 X-edges:
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y + 1, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y + 1, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);

                    // 4 Y-edges:
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x + 1, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x + 1, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);

                    // 4 Z-edges:
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x + 1, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdgeSlab(slab, cornerDensities, x, y, z, x + 1, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);

                    if (crossingCount > 0)
                    {
                        Voxel sampleVoxel = default;
                        bool foundExposed = false;
                        for (int cy = 1; cy >= 0 && !foundExposed; cy--)
                        {
                            for (int cz = 0; cz <= 1 && !foundExposed; cz++)
                            {
                                for (int cx = 0; cx <= 1; cx++)
                                {
                                    Voxel candidate = slab[SlabIdx(x + cx, y + cy, z + cz)];
                                    if (candidate.IsSolid && !IsArchitecturalVoxel(in candidate))
                                    {
                                        if (sampleVoxel.IsAir)
                                        {
                                            sampleVoxel = candidate;
                                        }
                                        Voxel above = slab[SlabIdx(x + cx, y + cy + 1, z + cz)];
                                        if (above.IsAir || above.IsFluid || IsArchitecturalVoxel(in above))
                                        {
                                            sampleVoxel = candidate;
                                            foundExposed = true;
                                            break;
                                        }
                                    }
                                }
                            }
                        }

                        if (sampleVoxel.IsAir || sampleVoxel.IsFluid || IsArchitecturalVoxel(in sampleVoxel))
                        {
                            Voxel belowCell = slab[SlabIdx(x, y - 1, z)];
                            if (belowCell.IsSolid && !IsArchitecturalVoxel(in belowCell))
                            {
                                sampleVoxel = belowCell;
                            }
                        }

                        if (sampleVoxel.IsAir || sampleVoxel.IsFluid || IsArchitecturalVoxel(in sampleVoxel))
                        {
                            sampleVoxel = FindNearestNaturalSolidSlab(slab, x, y, z);
                        }

                        bool isArch = false;
                        Vector3 localOptimalPos = QefSolver.Solve(
                            edgeIntersections, edgeNormals, crossingCount, Vector3.Zero, cellSize: 1.0f, isArchitectural: isArch);
                        Vector3 optimalPos = cellMin + localOptimalPos;

                        MaterialId mat = sampleVoxel.Material;
                        MaterialCategory matCat = MaterialRegistry.GetCategory(mat);
                        bool isEarthSoil = mat == MaterialId.SoilLoam ||
                                           mat == MaterialId.SoilClay ||
                                           mat == MaterialId.SoilSilt ||
                                           mat == MaterialId.SoilPeat ||
                                           mat == MaterialId.SoilHumus;
                        bool isNaturalRock = IsRockCategory(matCat);

                        Vector3 smoothNormal = EvaluateTrilinearNormalLocal(cornerDensities, x, y, z, localOptimalPos);
                        Vector3 normal = isNaturalRock
                            ? Vector3.Normalize(Vector3.Lerp(smoothNormal, QuantizeToCleavageFacet(smoothNormal, mat), 0.42f))
                            : smoothNormal;

                        float aboveShore = useContinuousSdf
                            ? SmoothStep(_stratigraphy!.SeaLevelY + 0.5f, _stratigraphy.SeaLevelY + 2.5f, chunkWorldY + optimalPos.Y)
                            : 1.0f;
                        float coreSoilW = isEarthSoil ? 1.0f : 0.0f;
                        float coreTurfW = isEarthSoil ? (SmoothStep(0.68f, 0.88f, normal.Y) * aboveShore) : 0.0f;
                        Vector2 uv = new(-2000.0f - coreSoilW, -2000.0f - coreTurfW);

                        DualContourVertex vertex = new(
                            optimalPos,
                            normal,
                            uv,
                            mat,
                            sampleVoxel.Sliders.MoistureByte,
                            sampleVoxel.Sliders.AggregateGravelByte,
                            sampleVoxel.TemperatureK,
                            sampleVoxel.Bioluminescence);

                        ws.EnsureVertexCapacity(vertexCount + 1);
                        ws.VertexBuffer[vertexCount] = vertex;

                        ws.CellVertexMap[CellIdx(x, y, z)] = vertexCount;
                        vertexCount++;
                    }
                }
            }
        }

        // Pass 1.5 (Phase 13.4): Bottom-up interior 2x2x2 QEF octree collapse on smooth terrain waveforms.
        if (enableAdaptiveCollapse && vertexCount > 0)
        {
            collapsedOctants = ApplyInteriorAdaptiveOctreeQefCollapse(ws, adaptiveCollapseThreshold, enableDistantLevel2Collapse);
        }

        // Pass 2: Connect quads for crossing edges along X, Y, and Z axes.
        for (int z = 1; z <= sizeZ; z++)
        {
            for (int y = 1; y <= sizeY; y++)
            {
                for (int x = 0; x < sizeX; x++)
                {
                    float d0 = cornerDensities[CornerIdx(x, y, z)];
                    float d1 = cornerDensities[CornerIdx(x + 1, y, z)];

                    if ((d0 > 0f) != (d1 > 0f))
                    {
                        int c0 = ws.CellVertexMap[CellIdx(x, y, z)];
                        int c1 = ws.CellVertexMap[CellIdx(x, y - 1, z)];
                        int c2 = ws.CellVertexMap[CellIdx(x, y - 1, z - 1)];
                        int c3 = ws.CellVertexMap[CellIdx(x, y, z - 1)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            EmitQuad(ws, c0, c1, c2, c3, d0 > 0f, enableAdaptiveCollapse, enableDistantLevel2Collapse, ref indexCount, ref eliminatedTriangles);
                        }
                    }
                }
            }
        }

        for (int z = 1; z <= sizeZ; z++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                for (int x = 1; x <= sizeX; x++)
                {
                    float dy0 = cornerDensities[CornerIdx(x, y, z)];
                    float dy1 = cornerDensities[CornerIdx(x, y + 1, z)];

                    if ((dy0 > 0f) != (dy1 > 0f))
                    {
                        int c0 = ws.CellVertexMap[CellIdx(x, y, z)];
                        int c1 = ws.CellVertexMap[CellIdx(x - 1, y, z)];
                        int c2 = ws.CellVertexMap[CellIdx(x - 1, y, z - 1)];
                        int c3 = ws.CellVertexMap[CellIdx(x, y, z - 1)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            EmitQuad(ws, c0, c3, c2, c1, dy0 > 0f, enableAdaptiveCollapse, enableDistantLevel2Collapse, ref indexCount, ref eliminatedTriangles);
                        }
                    }
                }
            }
        }

        for (int z = 0; z < sizeZ; z++)
        {
            for (int y = 1; y <= sizeY; y++)
            {
                for (int x = 1; x <= sizeX; x++)
                {
                    float dz0 = cornerDensities[CornerIdx(x, y, z)];
                    float dz1 = cornerDensities[CornerIdx(x, y, z + 1)];

                    if ((dz0 > 0f) != (dz1 > 0f))
                    {
                        int c0 = ws.CellVertexMap[CellIdx(x, y, z)];
                        int c1 = ws.CellVertexMap[CellIdx(x - 1, y, z)];
                        int c2 = ws.CellVertexMap[CellIdx(x - 1, y - 1, z)];
                        int c3 = ws.CellVertexMap[CellIdx(x, y - 1, z)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            EmitQuad(ws, c0, c1, c2, c3, dz0 > 0f, enableAdaptiveCollapse, enableDistantLevel2Collapse, ref indexCount, ref eliminatedTriangles);
                        }
                    }
                }
            }
        }

        LastCollapsedOctants = collapsedOctants;
        LastEliminatedTriangles = eliminatedTriangles;

        // Populate outputMesh (ChunkMeshData) with generated vertices and indices
        for (int i = 0; i < vertexCount; i++)
        {
            ref readonly DualContourVertex v = ref ws.VertexBuffer[i];
            MaterialId mat = (MaterialId)v.MaterialId;
            MaterialCategory matCat = MaterialRegistry.GetCategory(mat);

            bool isUpward = v.Normal.Y > 0.80f;
            Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                mat,
                v.TemperatureK,
                v.Bioluminescence,
                0,
                isUpward);

            float coreRockOreW = (matCat == MaterialCategory.Ore || matCat == MaterialCategory.Gem)
                ? 2.0f
                : (IsRockCategory(matCat) ? 1.0f : 0.0f);
            float moisture = v.Moisture01;
            float frost = 0.0f;
            float vertexOpenSky = useContinuousSdf ? 0.0f : 1.0f;
            if (useContinuousSdf)
            {
                float worldVertY = chunkWorldY + v.Position.Y;
                float shoreWet = 1.0f - SmoothStep(_stratigraphy!.SeaLevelY - 0.5f, _stratigraphy.SeaLevelY + 2.2f, worldVertY);
                moisture = MathF.Max(moisture, shoreWet * 0.82f);

                int colX = Math.Clamp((int)v.Position.X, 0, sizeX + 1);
                int colZ = Math.Clamp((int)v.Position.Z, 0, sizeZ + 1);
                float surfY = ws.ColumnSurfaceY[colX + (CornerStride * colZ)];
                float openSky = SmoothStep(surfY - 4.5f, surfY - 2.5f, worldVertY);
                if (coreRockOreW >= 2.0f)
                {
                    float localMinSurfY = surfY;
                    for (int nz = Math.Max(0, colZ - 1); nz <= Math.Min(CornerStride - 1, colZ + 1); nz++)
                    {
                        for (int nx = Math.Max(0, colX - 1); nx <= Math.Min(CornerStride - 1, colX + 1); nx++)
                        {
                            localMinSurfY = MathF.Min(localMinSurfY, ws.ColumnSurfaceY[nx + (CornerStride * nz)]);
                        }
                    }
                    vertexOpenSky = SmoothStep(localMinSurfY - 4.5f, localMinSurfY - 2.5f, worldVertY);
                }
                if (openSky > 0.0f)
                {
                    float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(
                        _stratigraphy.WorldSeed, chunkWorldX + v.Position.X, worldVertY, chunkWorldZ + v.Position.Z, _stratigraphy.SeaLevelY, in _climate);
                    frost = AlpineSurfaceClimate.FrostIndex01(tempK, in _climate) * openSky * (1.0f - shoreWet);
                }
            }

            if (coreRockOreW >= 2.0f) coreRockOreW += 0.5f * (1.0f - vertexOpenSky);

            Vector2 uv2 = new(frost > 0.0f ? -frost : moisture, coreRockOreW);

            outputMesh.AddVertex(v.Position, v.Normal, color, v.UV, uv2);
        }

        for (int i = 0; i < indexCount; i++)
        {
            outputMesh.AddIndex(ws.IndexBuffer[i]);
        }

        if (hasArchitectural)
        {
            ws.FluidMesher.GenerateArchitecturalMeshOnly(chunk, outputMesh, queryVolume);
        }

        if (chunk.HasFluids)
        {
            ws.FluidMesher.GenerateFluidMeshOnly(chunk, outputMesh, queryVolume);
            if (useContinuousSdf && outputMesh.FluidVertexCount > 0)
            {
                int seaTopWorldY = _stratigraphy!.SeaLevelY + 1;
                float seaTopLocalY = seaTopWorldY - chunkWorldY;
                if (seaTopLocalY >= 0f && seaTopLocalY <= sizeY)
                {
                    int aboveLocalY = seaTopWorldY - chunkWorldY;
                    Vector3[] fVerts = outputMesh.FluidVertices;
                    Vector4[] fColors = outputMesh.FluidColors;
                    int fCount = outputMesh.FluidVertexCount;
                    for (int i = 0; i < fCount; i++)
                    {
                        if (MathF.Abs(fVerts[i].Y - seaTopLocalY) < 0.005f && fColors[i].Z > fColors[i].X)
                        {
                            int vx = Math.Clamp((int)MathF.Floor(fVerts[i].X), 0, sizeX - 1);
                            int vz = Math.Clamp((int)MathF.Floor(fVerts[i].Z), 0, sizeZ - 1);
                            if (!slab[SlabIdx(vx, aboveLocalY, vz)].IsFluid)
                            {
                                fVerts[i].Y = seaTopLocalY - 1.00f;
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool PopulateSlabAndRawDensities(IVoxelVolume queryVolume, Span<Voxel> slab, Span<float> rawDensities)
    {
        if (queryVolume is ChunkNeighborhood cn)
        {
            cn.CopySlab20(slab);
        }
        else if (queryVolume is VoxelChunk singleChunk)
        {
            slab.Fill(Voxel.Air);
            ReadOnlySpan<Voxel> src = singleChunk.AsSpan();
            for (int y = 0; y < VoxelChunk.SizeY; y++)
            {
                for (int z = 0; z < VoxelChunk.SizeZ; z++)
                {
                    int srcIdx = VoxelChunk.GetIndex(0, y, z);
                    int dstIdx = SlabIdx(0, y, z);
                    src.Slice(srcIdx, VoxelChunk.SizeX).CopyTo(slab.Slice(dstIdx, VoxelChunk.SizeX));
                }
            }
        }
        else
        {
            for (int z = -1; z <= VoxelChunk.SizeZ + 2; z++)
            {
                for (int y = -1; y <= VoxelChunk.SizeY + 2; y++)
                {
                    int baseIdx = SlabIdx(-1, y, z);
                    for (int x = -1; x <= VoxelChunk.SizeX + 2; x++)
                    {
                        slab[baseIdx + (x + 1)] = queryVolume.GetVoxel(x, y, z);
                    }
                }
            }
        }

        bool hasArchitectural = false;
        for (int i = 0; i < SlabVolume; i++)
        {
            ref readonly Voxel v = ref slab[i];
            if (v.IsAir)
            {
                rawDensities[i] = -1.0f;
            }
            else if (IsArchitecturalVoxel(in v))
            {
                rawDensities[i] = -1.0f;
                hasArchitectural = true;
            }
            else if (v.IsFluid)
            {
                rawDensities[i] = -1.0f + (v.FluidVolume / 255.0f);
            }
            else if (v.IsSolid)
            {
                rawDensities[i] = 1.0f - (v.Sliders.StrainNormalized * 0.3f);
            }
            else
            {
                rawDensities[i] = -1.0f;
            }
        }

        return hasArchitectural;
    }

    /// <summary>
    /// Evaluates the separable 27-tap [1, 2, 1]^3 / 64 Gaussian density stencil over the 20^3 raw density slab
    /// into the 18^3 corner grid using .NET 8 SIMD (<see cref="Vector256{T}"/> / <see cref="Vector128{T}"/>) with scalar fallback.
    /// Zero heap allocations.
    /// </summary>
    private static void Evaluate27TapDensitySimd(
        ReadOnlySpan<float> raw,
        Span<float> tempX,
        Span<float> tempXY,
        Span<float> cornerDensities)
    {
        const int xCount = CornerStride; // 18
        const int planeX = CornerStride * SlabStride; // 18 * 20 = 360
        const int planeXY = CornerStride * CornerStride; // 18 * 18 = 324
        const float inv64 = 1.0f / 64.0f;

        ref float rawRef = ref MemoryMarshal.GetReference(raw);
        ref float txRef = ref MemoryMarshal.GetReference(tempX);
        ref float txyRef = ref MemoryMarshal.GetReference(tempXY);
        ref float outRef = ref MemoryMarshal.GetReference(cornerDensities);

        // Pass 1 (X): 20 * 20 rows of 18 elements -> tempX[cx, y, z] = raw[cx] + 2*raw[cx+1] + raw[cx+2]
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> two256 = Vector256.Create(2.0f);
            for (int row = 0; row < SlabStride * SlabStride; row++)
            {
                int srcBase = row * SlabStride;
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

            // Pass 2 (Y): z in [0..19], cy in [0..17], 18 elements per row
            for (int z = 0; z < SlabStride; z++)
            {
                int srcZ = z * planeX;
                int dstZ = z * planeXY;
                for (int cy = 0; cy < CornerStride; cy++)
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

            // Pass 3 (Z): cz in [0..17], 324 contiguous floats per plane
            Vector256<float> scale256 = Vector256.Create(inv64);
            for (int cz = 0; cz < CornerStride; cz++)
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
            return;
        }

        if (Vector128.IsHardwareAccelerated)
        {
            Vector128<float> two128 = Vector128.Create(2.0f);
            for (int row = 0; row < SlabStride * SlabStride; row++)
            {
                int srcBase = row * SlabStride;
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

            for (int z = 0; z < SlabStride; z++)
            {
                int srcZ = z * planeX;
                int dstZ = z * planeXY;
                for (int cy = 0; cy < CornerStride; cy++)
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
            for (int cz = 0; cz < CornerStride; cz++)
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
            return;
        }

        // Scalar fallback
        for (int row = 0; row < SlabStride * SlabStride; row++)
        {
            int srcBase = row * SlabStride;
            int dstBase = row * xCount;
            for (int cx = 0; cx < CornerStride; cx++)
            {
                tempX[dstBase + cx] = raw[srcBase + cx] + (2.0f * raw[srcBase + cx + 1]) + raw[srcBase + cx + 2];
            }
        }
        for (int z = 0; z < SlabStride; z++)
        {
            int srcZ = z * planeX;
            int dstZ = z * planeXY;
            for (int cy = 0; cy < CornerStride; cy++)
            {
                int r0 = srcZ + (cy * xCount);
                int r1 = r0 + xCount;
                int r2 = r1 + xCount;
                int dst = dstZ + (cy * xCount);
                for (int cx = 0; cx < CornerStride; cx++)
                {
                    tempXY[dst + cx] = tempX[r0 + cx] + (2.0f * tempX[r1 + cx]) + tempX[r2 + cx];
                }
            }
        }
        for (int cz = 0; cz < CornerStride; cz++)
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

    /// <summary>
    /// Verifies that a surface corner represents intact, unmodified natural terrain (not a player-mined crater,
    /// cave breach, or building footprint). Uses strictly local 6-neighbor checks plus continuous elevation
    /// so neighboring chunks evaluate bit-for-bit identically across all chunk seams.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsIntactNaturalSurfaceCornerSlab(
        ReadOnlySpan<Voxel> slab,
        ReadOnlySpan<float> columnSurfaceY,
        int cx, int cy, int cz,
        int chunkWorldX, int chunkWorldZ, int worldY, float surfY)
    {
        int floorSurf = (int)MathF.Floor(surfY);

        Voxel vHere = slab[SlabIdx(cx, cy, cz)];
        if (IsArchitecturalVoxel(in vHere)) return false;
        if (vHere.IsSolid != (worldY <= floorSurf)) return false;

        Voxel vBelow = slab[SlabIdx(cx, cy - 1, cz)];
        if (IsArchitecturalVoxel(in vBelow)) return false;
        if (vBelow.IsSolid != ((worldY - 1) <= floorSurf)) return false;

        Voxel vAbove = slab[SlabIdx(cx, cy + 1, cz)];
        if (IsArchitecturalVoxel(in vAbove)) return false;
        if (vAbove.IsSolid != ((worldY + 1) <= floorSurf)) return false;

        if (IsArchitecturalOrCarvedNeighborSlab(slab, columnSurfaceY, cx - 1, cy, cz, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighborSlab(slab, columnSurfaceY, cx + 1, cy, cz, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighborSlab(slab, columnSurfaceY, cx, cy, cz - 1, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighborSlab(slab, columnSurfaceY, cx, cy, cz + 1, chunkWorldX, chunkWorldZ, worldY)) return false;

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsArchitecturalOrCarvedNeighborSlab(
        ReadOnlySpan<Voxel> slab,
        ReadOnlySpan<float> columnSurfaceY,
        int nx, int ny, int nz,
        int chunkWorldX, int chunkWorldZ, int worldY)
    {
        Voxel nb = slab[SlabIdx(nx, ny, nz)];
        if (IsArchitecturalVoxel(in nb)) return true;

        int nbFloor = ((uint)nx < CornerStride && (uint)nz < CornerStride)
            ? (int)MathF.Floor(columnSurfaceY[nx + (CornerStride * nz)])
            : _stratigraphy!.GetSurfaceElevation(chunkWorldX + nx, chunkWorldZ + nz);

        return nb.IsSolid != (worldY <= nbFloor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CheckCellEdgeSlab(
        ReadOnlySpan<Voxel> slab,
        ReadOnlySpan<float> cornerDensities,
        int cellX, int cellY, int cellZ,
        int x, int y, int z,
        int dx, int dy, int dz,
        ref int count,
        Span<Vector3> intersections,
        Span<Vector3> normals)
    {
        if (count >= 12) return;

        float d0 = cornerDensities[CornerIdx(x, y, z)];
        float d1 = cornerDensities[CornerIdx(x + dx, y + dy, z + dz)];

        if ((d0 > 0f) != (d1 > 0f))
        {
            float denom = d1 - d0;
            float t = MathF.Abs(denom) > 1e-5f ? Math.Clamp(-d0 / denom, 0.05f, 0.95f) : 0.5f;

            Vector3 localP0 = new(x - cellX, y - cellY, z - cellZ);
            Vector3 localIntersection = localP0 + t * new Vector3(dx, dy, dz);

            intersections[count] = localIntersection;
            Vector3 rawNormal = EvaluateTrilinearNormalLocal(cornerDensities, cellX, cellY, cellZ, localIntersection);
            Voxel sampleVoxel = slab[SlabIdx(x, y, z)];
            if (sampleVoxel.IsAir) sampleVoxel = slab[SlabIdx(x + dx, y + dy, z + dz)];
            normals[count] = QuantizeToCleavageFacet(rawNormal, sampleVoxel.Material);
            count++;
        }
    }

    /// <summary>
    /// Phase 13.4: Unifies interior 2x2x2 smooth terrain octants whose additive QEF residual error
    /// falls below <paramref name="threshold"/> and share a homogeneous material.
    /// Zero steady-state GC allocation; leaves boundary cells [0, 1, 15, 16] untouched for watertight seams.
    /// </summary>
    private static int ApplyInteriorAdaptiveOctreeQefCollapse(MesherWorkspace ws, float threshold, bool enableLevel2)
    {
        Span<QefOctreeCell> octantQefs = stackalloc QefOctreeCell[8];
        Span<int> activeVertIndices = stackalloc int[8];
        Span<int> activeCellIndices = stackalloc int[8];

        int collapsedOctants = 0;

        for (int oz = 2; oz <= 12; oz += 2)
        {
            for (int oy = 2; oy <= 12; oy += 2)
            {
                for (int ox = 2; ox <= 12; ox += 2)
                {
                    int activeCount = 0;
                    ushort sharedMat = 0;
                    bool homogeneousMat = true;
                    Vector3 firstNormal = Vector3.Zero;
                    octantQefs.Clear();

                    for (int dz = 0; dz < 2; dz++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            for (int dx = 0; dx < 2; dx++)
                            {
                                int cIdx = CellIdx(ox + dx, oy + dy, oz + dz);
                                int vIdx = ws.CellVertexMap[cIdx];
                                if (vIdx < 0) continue;

                                ref readonly DualContourVertex v = ref ws.VertexBuffer[vIdx];
                                if (activeCount == 0)
                                {
                                    sharedMat = v.MaterialId;
                                    firstNormal = v.Normal;
                                }
                                else if (v.MaterialId != sharedMat || Vector3.Dot(v.Normal, firstNormal) < 0.92f)
                                {
                                    homogeneousMat = false;
                                    break;
                                }

                                activeVertIndices[activeCount] = vIdx;
                                activeCellIndices[activeCount] = cIdx;
                                octantQefs[activeCount].AddPlane(in v.Position, in v.Normal, isArchitectural: false);
                                activeCount++;
                            }
                            if (!homogeneousMat) break;
                        }
                        if (!homogeneousMat) break;
                    }

                    if (!homogeneousMat || activeCount < 2) continue;

                    if (!AdaptiveOctreeQefCollapser.TryCollapseOctant(
                            octantQefs.Slice(0, activeCount),
                            threshold,
                            out _,
                            out Vector3 collapsedPos,
                            out _))
                    {
                        continue;
                    }

                    collapsedPos = new Vector3(
                        Math.Clamp(collapsedPos.X, ox, ox + 2.0f),
                        Math.Clamp(collapsedPos.Y, oy, oy + 2.0f),
                        Math.Clamp(collapsedPos.Z, oz, oz + 2.0f));

                    Vector3 normalSum = Vector3.Zero;
                    Vector2 uvSum = Vector2.Zero;
                    for (int k = 0; k < activeCount; k++)
                    {
                        ref readonly DualContourVertex v = ref ws.VertexBuffer[activeVertIndices[k]];
                        normalSum += v.Normal;
                        uvSum += v.UV;
                    }

                    float nLenSq = normalSum.LengthSquared();
                    Vector3 mergedNormal = nLenSq > 1e-6f ? normalSum / MathF.Sqrt(nLenSq) : Vector3.UnitY;
                    Vector2 mergedUv = uvSum / activeCount;

                    int keeperVertIdx = activeVertIndices[0];
                    ref readonly DualContourVertex first = ref ws.VertexBuffer[keeperVertIdx];
                    ws.VertexBuffer[keeperVertIdx] = new DualContourVertex(
                        collapsedPos,
                        mergedNormal,
                        mergedUv,
                        (MaterialId)first.MaterialId,
                        first.MoistureByte,
                        first.GravelByte,
                        first.TemperatureK,
                        first.Bioluminescence);

                    for (int k = 1; k < activeCount; k++)
                    {
                        ws.CellVertexMap[activeCellIndices[k]] = keeperVertIdx;
                    }

                    collapsedOctants++;
                }
            }
        }

        if (enableLevel2)
        {
            Span<int> l2Verts = stackalloc int[64];
            Span<int> l2Cells = stackalloc int[64];
            for (int oz = 2; oz <= 10; oz += 4)
            {
                for (int oy = 2; oy <= 10; oy += 4)
                {
                    for (int ox = 2; ox <= 10; ox += 4)
                    {
                        int count = 0;
                        ushort sharedMat = 0;
                        Vector3 firstNorm = Vector3.Zero;
                        bool ok = true;
                        QefOctreeCell merged = default;

                        for (int dz = 0; dz < 4 && ok; dz++)
                        {
                            for (int dy = 0; dy < 4 && ok; dy++)
                            {
                                for (int dx = 0; dx < 4; dx++)
                                {
                                    int cIdx = CellIdx(ox + dx, oy + dy, oz + dz);
                                    int vIdx = ws.CellVertexMap[cIdx];
                                    if (vIdx < 0) continue;
                                    ref readonly DualContourVertex v = ref ws.VertexBuffer[vIdx];
                                    if (count == 0)
                                    {
                                        sharedMat = v.MaterialId;
                                        firstNorm = v.Normal;
                                    }
                                    else if (v.MaterialId != sharedMat || Vector3.Dot(v.Normal, firstNorm) < 0.94f)
                                    {
                                        ok = false;
                                        break;
                                    }
                                    l2Verts[count] = vIdx;
                                    l2Cells[count] = cIdx;
                                    merged.AddPlane(in v.Position, in v.Normal, isArchitectural: false);
                                    count++;
                                }
                            }
                        }

                        if (!ok || count < 3) continue;
                        Vector3 l2Pos = merged.MassPoint;
                        float residual = merged.EvaluateResidualError(in l2Pos) / merged.SampleCount;
                        if (residual > threshold) continue;

                        l2Pos = new Vector3(
                            Math.Clamp(l2Pos.X, ox, ox + 4.0f),
                            Math.Clamp(l2Pos.Y, oy, oy + 4.0f),
                            Math.Clamp(l2Pos.Z, oz, oz + 4.0f));

                        int keeper = l2Verts[0];
                        ref readonly DualContourVertex f = ref ws.VertexBuffer[keeper];
                        ws.VertexBuffer[keeper] = new DualContourVertex(
                            l2Pos, firstNorm, f.UV, (MaterialId)f.MaterialId,
                            f.MoistureByte, f.GravelByte, f.TemperatureK, f.Bioluminescence);
                        for (int k = 1; k < count; k++)
                            ws.CellVertexMap[l2Cells[k]] = keeper;
                        collapsedOctants++;
                    }
                }
            }
        }

        return collapsedOctants;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDegenerateSliver(in Vector3 a, in Vector3 b, in Vector3 c)
    {
        Vector3 ab = b - a;
        Vector3 ac = c - a;
        float crossLenSq = Vector3.Cross(ab, ac).LengthSquared();
        if (crossLenSq < 1e-7f)
        {
            return true;
        }
        float maxLenSq = MathF.Max(ab.LengthSquared(), MathF.Max(ac.LengthSquared(), Vector3.DistanceSquared(b, c)));
        // Reject needle-thin slivers (aspect ratio > ~200:1) that cause dark grazing artifacts
        return crossLenSq < (maxLenSq * maxLenSq * 2.5e-5f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EmitQuad(
        MesherWorkspace ws,
        int c0, int c1, int c2, int c3,
        bool solidToAir,
        bool enableAdaptiveCollapse,
        bool enableLevel2,
        ref int indexCount,
        ref int eliminatedTriangles)
    {
        bool tri1Valid = c0 != c1 && c1 != c2 && c2 != c0;
        bool tri2Valid = c0 != c2 && c2 != c3 && c3 != c0;

        if (!tri1Valid && !tri2Valid)
        {
            eliminatedTriangles += 2;
            return;
        }

        ref readonly DualContourVertex v0 = ref ws.VertexBuffer[c0];
        ref readonly DualContourVertex v1 = ref ws.VertexBuffer[c1];
        ref readonly DualContourVertex v2 = ref ws.VertexBuffer[c2];
        ref readonly DualContourVertex v3 = ref ws.VertexBuffer[c3];

        float maxEdge = enableLevel2 ? 4.6f : (enableAdaptiveCollapse ? 2.6f : 2.4f);
        float maxEdgeDistSq = maxEdge * maxEdge;
        if (Vector3.DistanceSquared(v0.Position, v1.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v1.Position, v2.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v2.Position, v3.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v3.Position, v0.Position) > maxEdgeDistSq)
        {
            return;
        }

        if (tri1Valid && IsDegenerateSliver(in v0.Position, in v1.Position, in v2.Position))
        {
            tri1Valid = false;
        }
        if (tri2Valid && IsDegenerateSliver(in v0.Position, in v2.Position, in v3.Position))
        {
            tri2Valid = false;
        }
        if (!tri1Valid && !tri2Valid)
        {
            eliminatedTriangles += 2;
            return;
        }

        ws.EnsureIndexCapacity(indexCount + 6);

        if (solidToAir)
        {
            if (tri1Valid)
            {
                ws.IndexBuffer[indexCount++] = c0;
                ws.IndexBuffer[indexCount++] = c2;
                ws.IndexBuffer[indexCount++] = c1;
            }
            else
            {
                eliminatedTriangles++;
            }

            if (tri2Valid)
            {
                ws.IndexBuffer[indexCount++] = c0;
                ws.IndexBuffer[indexCount++] = c3;
                ws.IndexBuffer[indexCount++] = c2;
            }
            else
            {
                eliminatedTriangles++;
            }
        }
        else
        {
            if (tri1Valid)
            {
                ws.IndexBuffer[indexCount++] = c0;
                ws.IndexBuffer[indexCount++] = c1;
                ws.IndexBuffer[indexCount++] = c2;
            }
            else
            {
                eliminatedTriangles++;
            }

            if (tri2Valid)
            {
                ws.IndexBuffer[indexCount++] = c0;
                ws.IndexBuffer[indexCount++] = c2;
                ws.IndexBuffer[indexCount++] = c3;
            }
            else
            {
                eliminatedTriangles++;
            }
        }
    }
}
