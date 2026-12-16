using Chimera.Core.Macro.Atmosphere;
using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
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
/// Zero steady-state heap allocations.
/// </summary>
public sealed class DualContourMesher : IVoxelMesher
{
    private const int CellStride = VoxelChunk.SizeX + 1;    // 17 cells [0..16] per axis
    private const int CornerStride = VoxelChunk.SizeX + 2;  // 18 corners [0..17] per axis

    private readonly GeologicalStratigraphyGenerator? _stratigraphy;
    private DualContourVertex[] _vertexBuffer = new DualContourVertex[8192];
    private int[] _indexBuffer = new int[16384];
    private readonly int[] _cellVertexMap = new int[CellStride * CellStride * CellStride];
    private readonly float[] _cornerDensities = new float[CornerStride * CornerStride * CornerStride];
    private readonly float[] _columnSurfaceY = new float[CornerStride * CornerStride];
    private readonly GreedyVoxelMesher _fluidMesher = new();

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
    private static bool IsNaturalRockVoxel(in Voxel v)
    {
        if (!v.IsSolid || IsArchitecturalVoxel(in v)) return false;
        MaterialCategory cat = MaterialRegistry.GetCategory(v.Material);
        return IsRockCategory(cat) || cat == MaterialCategory.Ore || cat == MaterialCategory.Gem;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNaturalExposedRockCorner(IVoxelVolume volume, int cx, int cy, int cz, in Voxel centerVoxel)
    {
        if (IsNaturalRockVoxel(in centerVoxel)) return true;
        if (!centerVoxel.IsAir) return false;
        Voxel below = volume.GetVoxel(cx, cy - 1, cz);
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
    private Vector3 EvaluateTrilinearNormalLocal(int cellX, int cellY, int cellZ, Vector3 localPos)
    {
        float fx = Math.Clamp(localPos.X, 0f, 1f);
        float fy = Math.Clamp(localPos.Y, 0f, 1f);
        float fz = Math.Clamp(localPos.Z, 0f, 1f);

        float omx = 1f - fx;
        float omy = 1f - fy;
        float omz = 1f - fz;

        float d000 = _cornerDensities[CornerIdx(cellX, cellY, cellZ)];
        float d100 = _cornerDensities[CornerIdx(cellX + 1, cellY, cellZ)];
        float d010 = _cornerDensities[CornerIdx(cellX, cellY + 1, cellZ)];
        float d110 = _cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ)];
        float d001 = _cornerDensities[CornerIdx(cellX, cellY, cellZ + 1)];
        float d101 = _cornerDensities[CornerIdx(cellX + 1, cellY, cellZ + 1)];
        float d011 = _cornerDensities[CornerIdx(cellX, cellY + 1, cellZ + 1)];
        float d111 = _cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ + 1)];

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

        IVoxelVolume queryVolume = volume ?? chunk;
        int sizeX = VoxelChunk.SizeX;
        int sizeY = VoxelChunk.SizeY;
        int sizeZ = VoxelChunk.SizeZ;

        // Reset preallocated 17x17x17 spatial index table mapping (x, y, z) cell to dual vertex index (-1 if none)
        Array.Fill(_cellVertexMap, -1);

        int chunkWorldX = chunk.Coord.X * sizeX;
        int chunkWorldY = chunk.Coord.Y * sizeY;
        int chunkWorldZ = chunk.Coord.Z * sizeZ;
        bool useContinuousSdf = _stratigraphy != null;

        if (useContinuousSdf)
        {
            for (int cz = 0; cz <= sizeZ + 1; cz++)
            {
                float wz = chunkWorldZ + cz;
                for (int cx = 0; cx <= sizeX + 1; cx++)
                {
                    _columnSurfaceY[cx + (CornerStride * cz)] = _stratigraphy!.GetContinuousSurfaceElevation(chunkWorldX + cx, wz);
                }
            }
        }

        bool hasArchitectural = false;

        // Pre-compute corner grid densities (18 x 18 x 18 = 5,832 samples covering [0..17]^3).
        // Cell [16] evaluates corners [16..17], producing bit-for-bit identical vertices to Cell [0] of the +1 neighbor chunk.
        for (int cz = 0; cz <= sizeZ + 1; cz++)
        {
            for (int cy = 0; cy <= sizeY + 1; cy++)
            {
                int worldY = chunkWorldY + cy;
                for (int cx = 0; cx <= sizeX + 1; cx++)
                {
                    Voxel centerVoxel = queryVolume.GetVoxel(cx, cy, cz);
                    if (!hasArchitectural && cx < sizeX && cy < sizeY && cz < sizeZ && IsArchitecturalVoxel(in centerVoxel))
                    {
                        hasArchitectural = true;
                    }

                    if (useContinuousSdf)
                    {
                        float surfY = _columnSurfaceY[cx + (CornerStride * cz)];
                        if (MathF.Abs(worldY - surfY) <= 4.5f && IsIntactNaturalSurfaceCorner(queryVolume, cx, cy, cz, chunkWorldX, chunkWorldZ, worldY, surfY))
                        {
                            // Exact continuous floating-point terrain SDF: eliminates 1m hillside terrace ripples
                            // while keeping the zero-crossing anchored to solid terrain voxels.
                            float density = (surfY + 0.001f) - worldY;

                            // Exposed natural bedrock (non-soil, non-architectural): inject world-space 3D crag/strata
                            // micro-displacement (+/-0.22m) so rock outcrops and cliffs sculpt genuine angular rock geometry
                            // while staying bit-exact across 17x17x17 chunk seams and aligned with AABB physics.
                            if (MathF.Abs(density) < 1.15f && IsNaturalExposedRockCorner(queryVolume, cx, cy, cz, in centerVoxel))
                            {
                                float crag = ContinuousBiomeBlender.SampleRockCragFracture3D(
                                    _stratigraphy!.WorldSeed, chunkWorldX + cx, worldY, chunkWorldZ + cz);
                                density += crag * 0.22f;
                            }

                            _cornerDensities[CornerIdx(cx, cy, cz)] = Math.Clamp(density, -1.0f, 1.0f);
                            continue;
                        }
                    }

                    _cornerDensities[CornerIdx(cx, cy, cz)] = EvaluateDensity(queryVolume, cx, cy, cz, sizeX, sizeY, sizeZ);
                }
            }
        }

        int vertexCount = 0;
        int indexCount = 0;
        LastCollapsedOctants = 0;
        LastEliminatedTriangles = 0;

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
                    float c000 = _cornerDensities[CornerIdx(x, y, z)];
                    bool firstPositive = c000 > 0f;
                    bool hasSignChange =
                        (_cornerDensities[CornerIdx(x + 1, y, z)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x, y + 1, z)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x + 1, y + 1, z)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x, y, z + 1)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x + 1, y, z + 1)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x, y + 1, z + 1)] > 0f) != firstPositive ||
                        (_cornerDensities[CornerIdx(x + 1, y + 1, z + 1)] > 0f) != firstPositive;

                    if (!hasSignChange)
                    {
                        continue;
                    }

                    int crossingCount = 0;
                    Vector3 cellMin = new(x, y, z);

                    // Check 12 edges of this cell
                    // 4 X-edges:
                    CheckCellEdge(queryVolume, x, y, z, x, y, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x, y + 1, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x, y, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x, y + 1, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);

                    // 4 Y-edges:
                    CheckCellEdge(queryVolume, x, y, z, x, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x + 1, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x + 1, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);

                    // 4 Z-edges:
                    CheckCellEdge(queryVolume, x, y, z, x, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x + 1, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                    CheckCellEdge(queryVolume, x, y, z, x + 1, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);

                    if (crossingCount > 0)
                    {
                        // Select the topmost surface-exposed solid natural voxel inside the cell [x..x+1, y..y+1, z..z+1]
                        // (preferring cy=1 over cy=0, and solid voxels adjacent to air) so thin 2m soil slopes
                        // never accidentally sample subsurface bedrock 1m below the surface!
                        Voxel sampleVoxel = default;
                        bool foundExposed = false;
                        for (int cy = 1; cy >= 0 && !foundExposed; cy--)
                        {
                            for (int cz = 0; cz <= 1 && !foundExposed; cz++)
                            {
                                for (int cx = 0; cx <= 1; cx++)
                                {
                                    Voxel candidate = queryVolume.GetVoxel(x + cx, y + cy, z + cz);
                                    if (candidate.IsSolid && !IsArchitecturalVoxel(in candidate))
                                    {
                                        if (sampleVoxel.IsAir)
                                        {
                                            sampleVoxel = candidate;
                                        }
                                        Voxel above = queryVolume.GetVoxel(x + cx, y + cy + 1, z + cz);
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
                            // Belt-and-suspenders fallback: probe directly below cell if 27-tap blur lifted surface above solid row
                            Voxel belowCell = queryVolume.GetVoxel(x, y - 1, z);
                            if (belowCell.IsSolid && !IsArchitecturalVoxel(in belowCell))
                            {
                                sampleVoxel = belowCell;
                            }
                        }

                        if (sampleVoxel.IsAir || sampleVoxel.IsFluid || IsArchitecturalVoxel(in sampleVoxel))
                        {
                            // The continuous surface can cross a cell that holds no solid voxel. Without a material,
                            // the vertex kept default(Voxel) at 0 K, and the cryogenic tint drew blue dots on cliffs.
                            sampleVoxel = FindNearestNaturalSolid(queryVolume, x, y, z);
                        }

                        bool isArch = false; // Smooth pass exclusively meshes organic terrain and natural rock cliffs
                        // edgeIntersections are already in exact cell-local [0..1] coordinates so boundary cell x=16
                        // executes bit-for-bit identical floating-point math to neighbor chunk cell x=0 (0.0m seam error!)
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

                        Vector3 smoothNormal = EvaluateTrilinearNormalLocal(x, y, z, localOptimalPos);
                        // Faceted lighting cleavage on exposed natural rock crags; silky smooth normals on soil/meadows
                        Vector3 normal = isNaturalRock
                            ? Vector3.Normalize(Vector3.Lerp(smoothNormal, QuantizeToCleavageFacet(smoothNormal, mat), 0.42f))
                            : smoothNormal;

                        // Core-authoritative continuous material weights [0..1] in dedicated Dual Contouring UV band [-2001..-2000]
                        // (disjoint from Greedy [0..16], Greedy Grass [-1000..-984], and Architectural [5000..5016],
                        // while satisfying legacy grass UV < -10 contract and interpolating smoothly with zero seam lines!).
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

                        EnsureVertexCapacity(vertexCount + 1);
                        _vertexBuffer[vertexCount] = vertex;

                        _cellVertexMap[CellIdx(x, y, z)] = vertexCount;
                        vertexCount++;
                    }
                }
            }
        }

        // Pass 1.5 (Phase 13.4): Bottom-up interior 2x2x2 QEF octree collapse on smooth terrain waveforms.
        // Strictly excludes chunk boundary cells [0, 1, 15, 16] so 17x17x17 seam stitching remains 100% bit-exact.
        if (EnableAdaptiveOctreeCollapse && vertexCount > 0)
        {
            ApplyInteriorAdaptiveOctreeQefCollapse();
        }

        // Pass 2: Connect quads for crossing edges along X, Y, and Z axes.
        // Exact spatial partition of Z^3: every edge in the infinite world is emitted by EXACTLY ONE chunk
        // (including positive boundaries x=16, y=16, z=16 and 3D chunk corners), eliminating ALL chunk cracks.

        // 1. X-axis edge crossing: from (x, y, z) to (x+1, y, z), owned for x in [0..15], y in [1..16], z in [1..16]
        for (int z = 1; z <= sizeZ; z++)
        {
            for (int y = 1; y <= sizeY; y++)
            {
                for (int x = 0; x < sizeX; x++)
                {
                    float d0 = _cornerDensities[CornerIdx(x, y, z)];
                    float d1 = _cornerDensities[CornerIdx(x + 1, y, z)];

                    if ((d0 > 0f) != (d1 > 0f))
                    {
                        int c0 = _cellVertexMap[CellIdx(x, y, z)];
                        int c1 = _cellVertexMap[CellIdx(x, y - 1, z)];
                        int c2 = _cellVertexMap[CellIdx(x, y - 1, z - 1)];
                        int c3 = _cellVertexMap[CellIdx(x, y, z - 1)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            bool solidToAir = d0 > 0f;
                            EmitQuad(c0, c1, c2, c3, solidToAir, ref indexCount);
                        }
                    }
                }
            }
        }

        // 2. Y-axis edge crossing: from (x, y, z) to (x, y+1, z), owned for x in [1..16], y in [0..15], z in [1..16]
        for (int z = 1; z <= sizeZ; z++)
        {
            for (int y = 0; y < sizeY; y++)
            {
                for (int x = 1; x <= sizeX; x++)
                {
                    float dy0 = _cornerDensities[CornerIdx(x, y, z)];
                    float dy1 = _cornerDensities[CornerIdx(x, y + 1, z)];

                    if ((dy0 > 0f) != (dy1 > 0f))
                    {
                        int c0 = _cellVertexMap[CellIdx(x, y, z)];
                        int c1 = _cellVertexMap[CellIdx(x - 1, y, z)];
                        int c2 = _cellVertexMap[CellIdx(x - 1, y, z - 1)];
                        int c3 = _cellVertexMap[CellIdx(x, y, z - 1)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            bool solidToAir = dy0 > 0f;
                            EmitQuad(c0, c3, c2, c1, solidToAir, ref indexCount);
                        }
                    }
                }
            }
        }

        // 3. Z-axis edge crossing: from (x, y, z) to (x, y, z+1), owned for x in [1..16], y in [1..16], z in [0..15]
        for (int z = 0; z < sizeZ; z++)
        {
            for (int y = 1; y <= sizeY; y++)
            {
                for (int x = 1; x <= sizeX; x++)
                {
                    float dz0 = _cornerDensities[CornerIdx(x, y, z)];
                    float dz1 = _cornerDensities[CornerIdx(x, y, z + 1)];

                    if ((dz0 > 0f) != (dz1 > 0f))
                    {
                        int c0 = _cellVertexMap[CellIdx(x, y, z)];
                        int c1 = _cellVertexMap[CellIdx(x - 1, y, z)];
                        int c2 = _cellVertexMap[CellIdx(x - 1, y - 1, z)];
                        int c3 = _cellVertexMap[CellIdx(x, y - 1, z)];

                        if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                        {
                            bool solidToAir = dz0 > 0f;
                            EmitQuad(c0, c1, c2, c3, solidToAir, ref indexCount);
                        }
                    }
                }
            }
        }

        // Populate outputMesh (ChunkMeshData) with generated vertices and indices
        for (int i = 0; i < vertexCount; i++)
        {
            ref readonly DualContourVertex v = ref _vertexBuffer[i];
            MaterialId mat = (MaterialId)v.MaterialId;
            MaterialCategory matCat = MaterialRegistry.GetCategory(mat);

            bool isUpward = v.Normal.Y > 0.80f;
            Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                mat,
                v.TemperatureK,
                v.Bioluminescence,
                0, // MudSilt default
                isUpward);

            // Core-authoritative rock/ore indicator in UV2.Y for Dual Contouring:
            // 0.0 = Soil / Sand / Snow / Ice; 1.0 = Natural Bedrock (Rock*); 2.0 = Ore / Gem
            // Shoreline wetness smoothly boosts moisture near SeaLevelY.
            float coreRockOreW = (matCat == MaterialCategory.Ore || matCat == MaterialCategory.Gem)
                ? 2.0f
                : (IsRockCategory(matCat) ? 1.0f : 0.0f);
            float moisture = v.Moisture01;
            float frost = 0.0f;
            float vertexOpenSky = useContinuousSdf ? 0.0f : 1.0f; // no stratigraphy: no surface height, old default (open)
            if (useContinuousSdf)
            {
                float worldVertY = chunkWorldY + v.Position.Y;
                float shoreWet = 1.0f - SmoothStep(_stratigraphy!.SeaLevelY - 0.5f, _stratigraphy.SeaLevelY + 2.2f, worldVertY);
                moisture = MathF.Max(moisture, shoreWet * 0.82f);

                // Core-authoritative frost index (air temperature from climate and altitude) on open-sky terrain only:
                // caves and tunnels below the natural surface keep no frost. The shader derives dry alpine grass and
                // slope-coupled snow from it (zero flat altitude cutoffs).
                int colX = Math.Clamp((int)v.Position.X, 0, sizeX + 1);
                int colZ = Math.Clamp((int)v.Position.Z, 0, sizeZ + 1);
                float surfY = _columnSurfaceY[colX + (CornerStride * colZ)];
                float openSky = SmoothStep(surfY - 4.5f, surfY - 2.5f, worldVertY);
                // Ore: the lowest surface of the 3 x 3 columns around the vertex. A cliff face is below its own column top
                // but level with the foot of the next column, so cliff ore is open sky; ore in a cave is below them all.
                if (coreRockOreW >= 2.0f)
                {
                    float minSurfY = surfY;
                    for (int nz = Math.Max(0, colZ - 1); nz <= Math.Min(CornerStride - 1, colZ + 1); nz++)
                    {
                        for (int nx = Math.Max(0, colX - 1); nx <= Math.Min(CornerStride - 1, colX + 1); nx++)
                        {
                            minSurfY = MathF.Min(minSurfY, _columnSurfaceY[nx + (CornerStride * nz)]);
                        }
                    }
                    vertexOpenSky = SmoothStep(minSurfY - 4.5f, minSurfY - 2.5f, worldVertY);
                }
                if (openSky > 0.0f)
                {
                    float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(
                        _stratigraphy.WorldSeed, chunkWorldX + v.Position.X, worldVertY, chunkWorldZ + v.Position.Z, _stratigraphy.SeaLevelY, in _climate);
                    frost = AlpineSurfaceClimate.FrostIndex01(tempK, in _climate) * openSky * (1.0f - shoreWet);
                }
            }

            // Ore and gem: the closed-sky part goes into the free half band above 2.0 (2.0 under open sky, 2.5 in a
            // cave; 0.5 keeps the band below 3). A border vertex mixed with rock reads as open sky, the old default.
            // The shader weathers only exposed surface ore; cave ore keeps its crystal flecks.
            if (coreRockOreW >= 2.0f) coreRockOreW += 0.5f * (1.0f - vertexOpenSky);

            // UV2.X: moisture [0..1], or the frost index as a negative value [-1..0) on frosted ground.
            Vector2 uv2 = new(frost > 0.0f ? -frost : moisture, coreRockOreW);

            outputMesh.AddVertex(v.Position, v.Normal, color, v.UV, uv2);
        }

        for (int i = 0; i < indexCount; i++)
        {
            outputMesh.AddIndex(_indexBuffer[i]);
        }

        // Crisp 90-degree architectural buildings, walls, dams, timber, and metals
        // (completely separated from smooth organic terrain so buildings never melt into blobs)
        if (hasArchitectural)
        {
            _fluidMesher.GenerateArchitecturalMeshOnly(chunk, outputMesh, queryVolume);
        }

        // Subterranean & surface fluids (rivers, sluice flumes, magma channels)
        if (chunk.HasFluids)
        {
            _fluidMesher.GenerateFluidMeshOnly(chunk, outputMesh, queryVolume);
            if (useContinuousSdf && outputMesh.FluidVertexCount > 0)
            {
                // Seat natural sea/lake water surface at continuous SeaLevelY (instead of SeaLevelY + 1.0) so it meets
                // the Dual Contouring shore smoothly along the exact SeaLevelY contour with zero 1m stair-stepping.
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
                            if (!queryVolume.GetVoxel(vx, aboveLocalY, vz).IsFluid)
                            {
                                fVerts[i].Y = seaTopLocalY - 1.00f;
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Verifies that a surface corner represents intact, unmodified natural terrain (not a player-mined crater,
    /// cave breach, or building footprint). Uses strictly local 6-neighbor checks plus continuous elevation
    /// so neighboring chunks evaluate bit-for-bit identically across all chunk seams.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsIntactNaturalSurfaceCorner(IVoxelVolume volume, int cx, int cy, int cz, int chunkWorldX, int chunkWorldZ, int worldY, float surfY)
    {
        int floorSurf = (int)MathF.Floor(surfY);

        Voxel vHere = volume.GetVoxel(cx, cy, cz);
        if (IsArchitecturalVoxel(in vHere)) return false;
        if (vHere.IsSolid != (worldY <= floorSurf)) return false;

        Voxel vBelow = volume.GetVoxel(cx, cy - 1, cz);
        if (IsArchitecturalVoxel(in vBelow)) return false;
        if (vBelow.IsSolid != ((worldY - 1) <= floorSurf)) return false;

        Voxel vAbove = volume.GetVoxel(cx, cy + 1, cz);
        if (IsArchitecturalVoxel(in vAbove)) return false;
        if (vAbove.IsSolid != ((worldY + 1) <= floorSurf)) return false;

        // Check 4 cardinal neighbors for architectural footprints or freshly carved craters (bit-exact across chunk seams)
        if (IsArchitecturalOrCarvedNeighbor(volume, cx - 1, cy, cz, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighbor(volume, cx + 1, cy, cz, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighbor(volume, cx, cy, cz - 1, chunkWorldX, chunkWorldZ, worldY)) return false;
        if (IsArchitecturalOrCarvedNeighbor(volume, cx, cy, cz + 1, chunkWorldX, chunkWorldZ, worldY)) return false;

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsArchitecturalOrCarvedNeighbor(IVoxelVolume volume, int nx, int ny, int nz, int chunkWorldX, int chunkWorldZ, int worldY)
    {
        Voxel nb = volume.GetVoxel(nx, ny, nz);
        if (IsArchitecturalVoxel(in nb)) return true;

        int nbFloor = ((uint)nx < CornerStride && (uint)nz < CornerStride)
            ? (int)MathF.Floor(_columnSurfaceY[nx + (CornerStride * nz)])
            : _stratigraphy!.GetSurfaceElevation(chunkWorldX + nx, chunkWorldZ + nz);

        return nb.IsSolid != (worldY <= nbFloor);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CheckCellEdge(
        IVoxelVolume volume,
        int cellX, int cellY, int cellZ,
        int x, int y, int z,
        int dx, int dy, int dz,
        ref int count,
        Span<Vector3> intersections,
        Span<Vector3> normals)
    {
        if (count >= 12) return;

        float d0 = _cornerDensities[CornerIdx(x, y, z)];
        float d1 = _cornerDensities[CornerIdx(x + dx, y + dy, z + dz)];

        if ((d0 > 0f) != (d1 > 0f))
        {
            float denom = d1 - d0;
            float t = MathF.Abs(denom) > 1e-5f ? Math.Clamp(-d0 / denom, 0.05f, 0.95f) : 0.5f;

            // Compute directly in cell-local [0..1] space to eliminate 16.0f float mantissa drift across seams
            Vector3 localP0 = new(x - cellX, y - cellY, z - cellZ);
            Vector3 localIntersection = localP0 + t * new Vector3(dx, dy, dz);

            intersections[count] = localIntersection;
            Vector3 rawNormal = EvaluateTrilinearNormalLocal(cellX, cellY, cellZ, localIntersection);
            Voxel sampleVoxel = volume.GetVoxel(x, y, z);
            if (sampleVoxel.IsAir) sampleVoxel = volume.GetVoxel(x + dx, y + dy, z + dz);
            normals[count] = QuantizeToCleavageFacet(rawNormal, sampleVoxel.Material);
            count++;
        }
    }

    /// <summary>
    /// Phase 13.4: Unifies interior 2x2x2 smooth terrain octants whose additive QEF residual error
    /// falls below <see cref="AdaptiveCollapseResidualThreshold"/> and share a homogeneous material.
    /// Zero steady-state GC allocation; leaves boundary cells [0, 1, 15, 16] untouched for watertight seams.
    /// </summary>
    private void ApplyInteriorAdaptiveOctreeQefCollapse()
    {
        Span<QefOctreeCell> octantQefs = stackalloc QefOctreeCell[8];
        Span<int> activeVertIndices = stackalloc int[8];
        Span<int> activeCellIndices = stackalloc int[8];

        int collapsedOctants = 0;
        float threshold = AdaptiveCollapseResidualThreshold;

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
                                int vIdx = _cellVertexMap[cIdx];
                                if (vIdx < 0) continue;

                                ref readonly DualContourVertex v = ref _vertexBuffer[vIdx];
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

                    // Clamp collapsed vertex strictly within the 2x2x2 octant bounds to prevent needle/sliver spikes
                    collapsedPos = new Vector3(
                        Math.Clamp(collapsedPos.X, ox, ox + 2.0f),
                        Math.Clamp(collapsedPos.Y, oy, oy + 2.0f),
                        Math.Clamp(collapsedPos.Z, oz, oz + 2.0f));

                    // Average smooth normals & UVs across unified children so shading remains continuous
                    Vector3 normalSum = Vector3.Zero;
                    Vector2 uvSum = Vector2.Zero;
                    for (int k = 0; k < activeCount; k++)
                    {
                        ref readonly DualContourVertex v = ref _vertexBuffer[activeVertIndices[k]];
                        normalSum += v.Normal;
                        uvSum += v.UV;
                    }

                    float nLenSq = normalSum.LengthSquared();
                    Vector3 mergedNormal = nLenSq > 1e-6f ? normalSum / MathF.Sqrt(nLenSq) : Vector3.UnitY;
                    Vector2 mergedUv = uvSum / activeCount;

                    int keeperVertIdx = activeVertIndices[0];
                    ref readonly DualContourVertex first = ref _vertexBuffer[keeperVertIdx];
                    _vertexBuffer[keeperVertIdx] = new DualContourVertex(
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
                        _cellVertexMap[activeCellIndices[k]] = keeperVertIdx;
                    }

                    collapsedOctants++;
                }
            }
        }

        // Optional Level-2 (4x4x4) interior QEF collapse for distant LOD chunks (strictly interior 2..13)
        if (EnableDistantLevel2OctreeCollapse)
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
                                    int vIdx = _cellVertexMap[cIdx];
                                    if (vIdx < 0) continue;
                                    ref readonly DualContourVertex v = ref _vertexBuffer[vIdx];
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
                        ref readonly DualContourVertex f = ref _vertexBuffer[keeper];
                        _vertexBuffer[keeper] = new DualContourVertex(
                            l2Pos, firstNorm, f.UV, (MaterialId)f.MaterialId,
                            f.MoistureByte, f.GravelByte, f.TemperatureK, f.Bioluminescence);
                        for (int k = 1; k < count; k++)
                            _cellVertexMap[l2Cells[k]] = keeper;
                        collapsedOctants++;
                    }
                }
            }
        }

        LastCollapsedOctants = collapsedOctants;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitQuad(int c0, int c1, int c2, int c3, bool solidToAir, ref int indexCount)
    {
        // Watertight QEF Octree Collapse Triangle Reduction:
        // When interior 2x2x2 octants share a unified vertex index, degenerate triangles (2 identical indices)
        // are skipped cleanly while boundary-straddling quads emit 1 watertight fan triangle (0 T-junctions!).
        bool tri1Valid = c0 != c1 && c1 != c2 && c2 != c0;
        bool tri2Valid = c0 != c2 && c2 != c3 && c3 != c0;

        if (!tri1Valid && !tri2Valid)
        {
            LastEliminatedTriangles += 2;
            return;
        }

        ref readonly DualContourVertex v0 = ref _vertexBuffer[c0];
        ref readonly DualContourVertex v1 = ref _vertexBuffer[c1];
        ref readonly DualContourVertex v2 = ref _vertexBuffer[c2];
        ref readonly DualContourVertex v3 = ref _vertexBuffer[c3];

        // Anti-Sliver Sanity Guard (tightened to 2.6m for 2x2x2 and 4.6m for Level-2 4x4x4 to eliminate sky needle slivers)
        float maxEdge = EnableDistantLevel2OctreeCollapse ? 4.6f : (EnableAdaptiveOctreeCollapse ? 2.6f : 2.4f);
        float maxEdgeDistSq = maxEdge * maxEdge;
        if (Vector3.DistanceSquared(v0.Position, v1.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v1.Position, v2.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v2.Position, v3.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v3.Position, v0.Position) > maxEdgeDistSq)
        {
            return;
        }

        EnsureIndexCapacity(indexCount + 6);

        // Strict Godot CW front-facing winding for cull_back
        if (solidToAir)
        {
            if (tri1Valid)
            {
                _indexBuffer[indexCount++] = c0;
                _indexBuffer[indexCount++] = c2;
                _indexBuffer[indexCount++] = c1;
            }
            else
            {
                LastEliminatedTriangles++;
            }

            if (tri2Valid)
            {
                _indexBuffer[indexCount++] = c0;
                _indexBuffer[indexCount++] = c3;
                _indexBuffer[indexCount++] = c2;
            }
            else
            {
                LastEliminatedTriangles++;
            }
        }
        else
        {
            if (tri1Valid)
            {
                _indexBuffer[indexCount++] = c0;
                _indexBuffer[indexCount++] = c1;
                _indexBuffer[indexCount++] = c2;
            }
            else
            {
                LastEliminatedTriangles++;
            }

            if (tri2Valid)
            {
                _indexBuffer[indexCount++] = c0;
                _indexBuffer[indexCount++] = c2;
                _indexBuffer[indexCount++] = c3;
            }
            else
            {
                LastEliminatedTriangles++;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureVertexCapacity(int minCap)
    {
        if (_vertexBuffer.Length < minCap)
        {
            Array.Resize(ref _vertexBuffer, Math.Max(minCap, _vertexBuffer.Length * 2));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureIndexCapacity(int minCap)
    {
        if (_indexBuffer.Length < minCap)
        {
            Array.Resize(ref _indexBuffer, Math.Max(minCap, _indexBuffer.Length * 2));
        }
    }
}
