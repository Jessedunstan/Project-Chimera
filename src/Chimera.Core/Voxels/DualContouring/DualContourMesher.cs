using Chimera.Core.Macro.Atmosphere;
using System;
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
        public readonly byte[] VoxelIntactState = new byte[SlabVolume];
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
    private Func<Vector3, float>? _continuousSdfEvaluator;

    /// <summary>
    /// Optional continuous Signed Distance Field evaluator (<c>&gt; 0</c> air/exterior, <c>&lt;= 0</c> solid)
    /// evaluated directly on intact natural terrain corners (falling back to 27-tap <see cref="VoxelWorld"/> SDF
    /// whenever any neighbor voxel in the 3x3x3 cell neighborhood was modified/carved).
    /// </summary>
    public Func<Vector3, float>? ContinuousSdfEvaluator
    {
        get => _continuousSdfEvaluator;
        set => _continuousSdfEvaluator = value;
    }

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

    /// <summary>
    /// Enables 12.5 cm (<see cref="MicroVoxelBrick8x8x8"/>) micro-voxel detail meshing on foveal Level-0 chunks
    /// when <see cref="MicroBrickPool"/> is attached. Coarse peripheral chunks skip micro-voxel subdivision.
    /// </summary>
    public bool EnableMicroVoxelDetail { get; set; } = true;

    /// <summary>
    /// Optional sparse Copy-on-Write 12.5 cm micro-voxel pool used to emit fine micro-voxel faces on
    /// <see cref="VoxelFlags.MicroCarved"/> cells in foveal Level-0 chunks.
    /// </summary>
    public CopyOnWriteMicroBrickPool? MicroBrickPool { get; set; }

    /// <summary>Number of interior 2x2x2 smooth octants collapsed during the most recent <see cref="GenerateMesh"/> call.</summary>
    public int LastCollapsedOctants { get; private set; }

    /// <summary>Number of redundant triangles eliminated by QEF octree vertex unification during the most recent call.</summary>
    public int LastEliminatedTriangles { get; private set; }

    private readonly AlpineClimateSettings _climate;

    public DualContourMesher(
        GeologicalStratigraphyGenerator? stratigraphy = null,
        AlpineClimateSettings? climate = null,
        Func<Vector3, float>? continuousSdfEvaluator = null)
    {
        _stratigraphy = stratigraphy;
        _climate = climate ?? AlpineClimateSettings.Default;
        _continuousSdfEvaluator = continuousSdfEvaluator;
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
        => SmoothVoxelSdfEvaluator.EvaluateRawDensity(volume, x, y, z);

    /// <summary>
    /// Evaluates the continuous spatial density field via a 27-tap (3x3x3) Gaussian-weighted stencil
    /// for carved/modified voxel volumes, producing smooth curvature without harsh 1m voxel stepping.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateDensity(IVoxelVolume volume, int x, int y, int z, int sizeX = 16, int sizeY = 16, int sizeZ = 16)
        => SmoothVoxelSdfEvaluator.Evaluate27TapCornerDensity(volume, x, y, z);

    /// <summary>
    /// Enforces crisp crystallographic cleavage facets for exposed natural rock, ores, and gems
    /// while allowing soft soils and sediments to retain smooth organic curvature.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 QuantizeToCleavageFacet(Vector3 normal, MaterialId material)
    {
        // Igneous crystalline rock (Granite, Basalt, Gabbro, Diorite, Andesite, Dacite, Rhyolite, Slade):
        // Crisp joint snapping + finer 3-step angular cleavage fracture planes
        if (material == MaterialId.RockGranite || material == MaterialId.RockBasalt || material == MaterialId.RockGabbro ||
            material == MaterialId.RockDiorite || material == MaterialId.RockAndesite || material == MaterialId.RockDacite ||
            material == MaterialId.RockRhyolite || material == MaterialId.RockSlade)
        {
            float ax = MathF.Abs(normal.X);
            float ay = MathF.Abs(normal.Y);
            float az = MathF.Abs(normal.Z);

            if (ay > 0.90f) return new Vector3(0f, MathF.Sign(normal.Y), 0f);
            if (ax > 0.90f) return new Vector3(MathF.Sign(normal.X), 0f, 0f);
            if (az > 0.90f) return new Vector3(0f, 0f, MathF.Sign(normal.Z));

            Vector3 facet = new(
                MathF.Round(normal.X * 3.0f) / 3.0f,
                MathF.Round(normal.Y * 3.0f) / 3.0f,
                MathF.Round(normal.Z * 3.0f) / 3.0f);
            float facetLenSq = facet.LengthSquared();
            if (facetLenSq > 1e-4f)
            {
                facet /= MathF.Sqrt(facetLenSq);
                return Vector3.Normalize(Vector3.Lerp(normal, facet, 0.78f));
            }
            return normal;
        }

        // Obsidian: Ultra-crisp conchoidal fracture scalpel facet
        if (material == MaterialId.RockObsidian)
        {
            Vector3 conchoidal = new(
                MathF.Round(normal.X * 3.0f) / 3.0f,
                MathF.Round(normal.Y * 3.0f) / 3.0f,
                MathF.Round(normal.Z * 3.0f) / 3.0f);
            float lenSq = conchoidal.LengthSquared();
            return lenSq > 1e-4f ? (conchoidal / MathF.Sqrt(lenSq)) : normal;
        }

        // Sedimentary & evaporite rock (Limestone, Sandstone, Shale, Dolomite, Chalk, Mudstone, Chert, Coal, Salt):
        // Crisp horizontal bedding ledges + sharp faceted sub-vertical cliff risers
        if (material == MaterialId.RockLimestone || material == MaterialId.RockSandstone || material == MaterialId.RockShale ||
            material == MaterialId.RockDolomite || material == MaterialId.RockChalk || material == MaterialId.RockMudstone ||
            material == MaterialId.RockChert || material == MaterialId.RockBituminousCoal || material == MaterialId.RockLignite ||
            material == MaterialId.RockRockSalt)
        {
            float ay = MathF.Abs(normal.Y);
            if (ay > 0.80f)
            {
                return Vector3.Normalize(Vector3.Lerp(normal, new Vector3(0f, MathF.Sign(normal.Y), 0f), 0.74f));
            }
            if (ay < 0.60f)
            {
                Vector3 steepened = new(
                    MathF.Round(normal.X * 3.0f) / 3.0f,
                    normal.Y * 0.30f,
                    MathF.Round(normal.Z * 3.0f) / 3.0f);
                float lenSq = steepened.LengthSquared();
                if (lenSq > 1e-4f)
                {
                    return Vector3.Normalize(Vector3.Lerp(normal, steepened / MathF.Sqrt(lenSq), 0.68f));
                }
            }
            return normal;
        }

        // Metamorphic rock (Slate, Gneiss, Schist, Quartzite, Marble, Phyllite): crisp foliated cleavage facets
        if (material == MaterialId.RockSlate || material == MaterialId.RockGneiss || material == MaterialId.RockSchist ||
            material == MaterialId.RockQuartzite || material == MaterialId.RockMarble || material == MaterialId.RockPhyllite)
        {
            Vector3 foliated = new(
                MathF.Round(normal.X * 3.0f) / 3.0f,
                MathF.Round(normal.Y * 3.0f) / 3.0f,
                MathF.Round(normal.Z * 3.0f) / 3.0f);
            float lenSq = foliated.LengthSquared();
            if (lenSq > 1e-4f)
            {
                return Vector3.Normalize(Vector3.Lerp(normal, foliated / MathF.Sqrt(lenSq), 0.72f));
            }
            return normal;
        }

        // Exposed Ores & Crystal Gems: crisp angular crystal/cleavage planes
        MaterialCategory cat = MaterialRegistry.GetCategory(material);
        if (cat == MaterialCategory.Ore || cat == MaterialCategory.Gem)
        {
            Vector3 crystal = new(
                MathF.Round(normal.X * 3.0f) / 3.0f,
                MathF.Round(normal.Y * 3.0f) / 3.0f,
                MathF.Round(normal.Z * 3.0f) / 3.0f);
            float lenSq = crystal.LengthSquared();
            if (lenSq > 1e-4f)
            {
                return Vector3.Normalize(Vector3.Lerp(normal, crystal / MathF.Sqrt(lenSq), 0.76f));
            }
        }

        // Natural terrain soils (Loam, Clay, Sand, Silt, Peat, Humus) & Snow: Retain smooth continuous curvature
        return normal;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRockCategory(MaterialCategory cat) => SmoothVoxelSdfEvaluator.IsRockCategory(cat);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRockOrMineralMaterial(MaterialId mat) =>
        (GreedyVoxelMesher.GetMaterialFlags(mat) & (GreedyVoxelMesher.MatFlagRock | GreedyVoxelMesher.MatFlagOreOrGem)) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsRockMaterial(MaterialId mat) =>
        (GreedyVoxelMesher.GetMaterialFlags(mat) & GreedyVoxelMesher.MatFlagRock) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsOreOrGemMaterial(MaterialId mat) =>
        (GreedyVoxelMesher.GetMaterialFlags(mat) & GreedyVoxelMesher.MatFlagOreOrGem) != 0;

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
        Span<float> c = stackalloc float[8];
        c[0] = cornerDensities[CornerIdx(cellX, cellY, cellZ)];
        c[1] = cornerDensities[CornerIdx(cellX + 1, cellY, cellZ)];
        c[2] = cornerDensities[CornerIdx(cellX, cellY + 1, cellZ)];
        c[3] = cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ)];
        c[4] = cornerDensities[CornerIdx(cellX, cellY, cellZ + 1)];
        c[5] = cornerDensities[CornerIdx(cellX + 1, cellY, cellZ + 1)];
        c[6] = cornerDensities[CornerIdx(cellX, cellY + 1, cellZ + 1)];
        c[7] = cornerDensities[CornerIdx(cellX + 1, cellY + 1, cellZ + 1)];
        return SmoothVoxelSdfEvaluator.EvaluateTrilinearNormal(c, localPos.X, localPos.Y, localPos.Z);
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
            EnableDistantLevel2OctreeCollapse,
            EnableMicroVoxelDetail);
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
        GenerateMesh(
            chunk,
            outputMesh,
            volume,
            enableAdaptiveCollapse,
            adaptiveCollapseThreshold,
            enableDistantLevel2Collapse,
            EnableMicroVoxelDetail);
    }

    /// <summary>
    /// Thread-safe entry point accepting explicit collapse and 12.5 cm micro-voxel detail parameters on the stack
    /// (used by <see cref="FoveatedDetailMesher"/> so foveal chunks keep full QEF + 12.5 cm micro-voxel detail while
    /// peripheral chunks stay at coarse <see cref="AdaptiveOctreeQefCollapser"/> LODs).
    /// </summary>
    public void GenerateMesh(
        VoxelChunk chunk,
        ChunkMeshData outputMesh,
        IVoxelVolume? volume,
        bool enableAdaptiveCollapse,
        float adaptiveCollapseThreshold,
        bool enableDistantLevel2Collapse,
        bool enableMicroVoxelDetail)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(outputMesh);

        outputMesh.Reset(chunk.Coord);

        // Only skip empty chunks when no positive-boundary neighbor contains solid geometry to bridge
        if (volume is ChunkNeighborhood cn)
        {
            if (!cn.HasAnyNonEmptyPositiveOctant())
            {
                LastCollapsedOctants = 0;
                LastEliminatedTriangles = 0;
                return;
            }
        }
        else if (chunk.IsEmpty && (volume == null || ReferenceEquals(volume, chunk)))
        {
            LastCollapsedOctants = 0;
            LastEliminatedTriangles = 0;
            return;
        }

        MesherWorkspace ws = GetWorkspace();
        IVoxelVolume queryVolume = volume ?? chunk;
        const int sizeX = VoxelChunk.SizeX;
        const int sizeY = VoxelChunk.SizeY;
        const int sizeZ = VoxelChunk.SizeZ;

        int chunkWorldX = chunk.Coord.X * sizeX;
        int chunkWorldY = chunk.Coord.Y * sizeY;
        int chunkWorldZ = chunk.Coord.Z * sizeZ;
        bool useContinuousSdf = _stratigraphy != null;

        // Copy volume into a flat 20^3 slab covering [-1..18]^3 and convert to raw densities in one pass.
        Span<Voxel> slab = ws.VoxelSlab.AsSpan();
        Span<float> rawDensities = ws.RawDensities.AsSpan();
        bool decoupleMicroCarved = enableMicroVoxelDetail && MicroBrickPool != null;
        bool hasArchitectural = PopulateSlabAndRawDensities(
            queryVolume,
            slab,
            rawDensities,
            chunkWorldX,
            chunkWorldY,
            chunkWorldZ,
            MicroBrickPool,
            out bool hasArchitecturalMicroCarved,
            out bool hasAnyPositive,
            out bool hasAnyNegative);

        // Fast-path uniform chunks (all-air or all-solid-natural slab): guaranteed zero surface crossings,
        // skipping 324 surface elevation evals, 27-tap SIMD convolution, CellVertexMap clear, and Pass 1/2.
        if ((!hasAnyPositive || !hasAnyNegative) && !hasArchitectural && !hasArchitecturalMicroCarved && !chunk.HasFluids)
        {
            LastCollapsedOctants = 0;
            LastEliminatedTriangles = 0;
            return;
        }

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

        // Vectorized separable 27-tap [1, 2, 1]^3 / 64 density evaluation across all 18^3 corners (shared with SmoothVoxelSdfEvaluator).
        Span<float> cornerDensities = ws.CornerDensities.AsSpan();
        SmoothVoxelSdfEvaluator.Evaluate27TapDensitySimd(rawDensities, ws.TempX.AsSpan(), ws.TempXY.AsSpan(), cornerDensities);

        // Apply continuous stratigraphy SDF on intact natural surface corners within +/-4.5m of surface elevation.
        if (useContinuousSdf && (chunkWorldY + sizeY + 1) >= (minSurfY - SmoothVoxelSdfEvaluator.ContinuousSurfaceBandMeters) &&
            chunkWorldY <= (maxSurfY + SmoothVoxelSdfEvaluator.ContinuousSurfaceBandMeters))
        {
            ReadOnlySpan<float> colSurf = ws.ColumnSurfaceY;
            for (int cz = 0; cz <= sizeZ + 1; cz++)
            {
                int worldZ = chunkWorldZ + cz;
                for (int cy = 0; cy <= sizeY + 1; cy++)
                {
                    int worldY = chunkWorldY + cy;
                    if (worldY < (minSurfY - SmoothVoxelSdfEvaluator.ContinuousSurfaceBandMeters) ||
                        worldY > (maxSurfY + SmoothVoxelSdfEvaluator.ContinuousSurfaceBandMeters)) continue;

                    for (int cx = 0; cx <= sizeX + 1; cx++)
                    {
                        float surfY = colSurf[cx + (CornerStride * cz)];
                        if (MathF.Abs(worldY - surfY) > SmoothVoxelSdfEvaluator.ContinuousSurfaceBandMeters) continue;

                        int worldX = chunkWorldX + cx;
                        ref readonly Voxel center = ref slab[SlabIdx(cx, cy, cz)];
                        if (center.IsMicroCarved && !IsArchitecturalVoxel(in center)) continue;
                        ref readonly Voxel below = ref slab[SlabIdx(cx, cy - 1, cz)];
                        ref readonly Voxel above = ref slab[SlabIdx(cx, cy + 1, cz)];
                        ref readonly Voxel nbNegX = ref slab[SlabIdx(cx - 1, cy, cz)];
                        ref readonly Voxel nbPosX = ref slab[SlabIdx(cx + 1, cy, cz)];
                        ref readonly Voxel nbNegZ = ref slab[SlabIdx(cx, cy, cz - 1)];
                        ref readonly Voxel nbPosZ = ref slab[SlabIdx(cx, cy, cz + 1)];

                        int fNegX = GetColumnFloor(colSurf, cx - 1, cz, worldX - 1, worldZ);
                        int fPosX = GetColumnFloor(colSurf, cx + 1, cz, worldX + 1, worldZ);
                        int fNegZ = GetColumnFloor(colSurf, cx, cz - 1, worldX, worldZ - 1);
                        int fPosZ = GetColumnFloor(colSurf, cx, cz + 1, worldX, worldZ + 1);

                        if (SmoothVoxelSdfEvaluator.TryComputeIntactNaturalSurfaceCornerDensity(
                                _stratigraphy!.WorldSeed, worldX, worldY, worldZ, surfY,
                                in center, in below, in above,
                                in nbNegX, fNegX, in nbPosX, fPosX, in nbNegZ, fNegZ, in nbPosZ, fPosZ,
                                out float density))
                        {
                            cornerDensities[CornerIdx(cx, cy, cz)] = density;
                        }
                    }
                }
            }
        }

        // Apply continuous Hollow Earth / arbitrary SDF evaluator on intact natural 3x3x3 corner neighborhoods,
        // falling back to the 27-tap VoxelWorld SDF whenever any voxel in the 3x3x3 cell was modified/carved.
        Func<Vector3, float>? sdfEval = _continuousSdfEvaluator;
        if (sdfEval != null)
        {
            ApplyContinuousSdfCornerOverrides(sdfEval, slab, ws.VoxelIntactState, cornerDensities, chunkWorldX, chunkWorldY, chunkWorldZ, sizeX, sizeY, sizeZ);
        }

        int vertexCount = 0;
        int indexCount = 0;
        int collapsedOctants = 0;
        int eliminatedTriangles = 0;

        if (HasCornerSignChangeSimd(cornerDensities))
        {
            // Reset preallocated 17x17x17 spatial index table only when surface crossings exist
            Array.Fill(ws.CellVertexMap, -1);

            Span<Vector3> edgeIntersections = stackalloc Vector3[12];
            Span<Vector3> edgeNormals = stackalloc Vector3[12];
            Span<Vector3> rawEdgeNormals = stackalloc Vector3[12];
            Span<float> cellCorners = stackalloc float[8];

            // Pass 1: For each cell in [0..16]^3 (17x17x17), detect edge crossings, solve QEF, and emit dual vertex.
            // Cells at x=16, y=16, z=16 mirror cell 0 of the adjacent +X/+Y/+Z chunks so boundary quads stitch watertight.
            for (int z = 0; z <= sizeZ; z++)
            {
                for (int y = 0; y <= sizeY; y++)
                {
                    int rowBase = CornerStride * (y + (CornerStride * z));
                    for (int x = 0; x <= sizeX; x++)
                    {
                        int cBase = rowBase + x;
                        float c0 = cornerDensities[cBase];
                        float c1 = cornerDensities[cBase + 1];
                        float c2 = cornerDensities[cBase + CornerStride];
                        float c3 = cornerDensities[cBase + CornerStride + 1];
                        int zNext = cBase + (CornerStride * CornerStride);
                        float c4 = cornerDensities[zNext];
                        float c5 = cornerDensities[zNext + 1];
                        float c6 = cornerDensities[zNext + CornerStride];
                        float c7 = cornerDensities[zNext + CornerStride + 1];

                        // Quick 8-corner sign homogeneity rejection (skips ~92% of empty/solid interior cells in O(1))
                        bool p0 = c0 > 0f;
                        bool p1 = c1 > 0f;
                        bool p2 = c2 > 0f;
                        bool p3 = c3 > 0f;
                        bool p4 = c4 > 0f;
                        bool p5 = c5 > 0f;
                        bool p6 = c6 > 0f;
                        bool p7 = c7 > 0f;

                        if (p1 == p0 && p2 == p0 && p3 == p0 && p4 == p0 && p5 == p0 && p6 == p0 && p7 == p0)
                        {
                            continue;
                        }

                        cellCorners[0] = c0;
                        cellCorners[1] = c1;
                        cellCorners[2] = c2;
                        cellCorners[3] = c3;
                        cellCorners[4] = c4;
                        cellCorners[5] = c5;
                        cellCorners[6] = c6;
                        cellCorners[7] = c7;

                        int crossingCount = 0;
                        Vector3 cellMin = new(x, y, z);

                        // Check 12 edges of this cell using cached cellCorners
                        // 4 X-edges:
                        if (p0 != p1) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 0, 0, 1, 0, 0, c0, c1, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p2 != p3) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 1, 0, 1, 0, 0, c2, c3, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p4 != p5) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 0, 1, 1, 0, 0, c4, c5, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p6 != p7) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 1, 1, 1, 0, 0, c6, c7, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);

                        // 4 Y-edges:
                        if (p0 != p2) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 0, 0, 0, 1, 0, c0, c2, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p1 != p3) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 1, 0, 0, 0, 1, 0, c1, c3, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p4 != p6) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 0, 1, 0, 1, 0, c4, c6, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p5 != p7) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 1, 0, 1, 0, 1, 0, c5, c7, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);

                        // 4 Z-edges:
                        if (p0 != p4) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 0, 0, 0, 0, 1, c0, c4, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p1 != p5) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 1, 0, 0, 0, 0, 1, c1, c5, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p2 != p6) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 0, 1, 0, 0, 0, 1, c2, c6, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);
                        if (p3 != p7) CheckCellEdgeLocal(slab, cellCorners, x, y, z, 1, 1, 0, 0, 0, 1, c3, c7, ref crossingCount, edgeIntersections, edgeNormals, rawEdgeNormals);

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
                            MaterialId mat = sampleVoxel.Material;
                            bool isEarthSoil = (GreedyVoxelMesher.GetMaterialFlags(mat) & GreedyVoxelMesher.MatFlagGrassSoil) != 0;
                            bool isNaturalRock = IsRockOrMineralMaterial(mat);
                            float rockDampingScale = 0.35f;
                            float cleavageWeight = 0.80f;
                            if (isNaturalRock && crossingCount >= 2)
                            {
                                Vector3 nSum = Vector3.Zero;
                                for (int k = 0; k < crossingCount; k++)
                                {
                                    nSum += edgeNormals[k];
                                }
                                float meanNormLenSq = nSum.LengthSquared() / (crossingCount * crossingCount);
                                float meanNormLen = MathF.Sqrt(MathF.Max(0.0f, meanNormLenSq));
                                Vector3 meanDir = meanNormLen > 1e-4f ? (nSum / (crossingCount * meanNormLen)) : edgeNormals[0];

                                float minDot = 1.0f;
                                for (int k = 0; k < crossingCount; k++)
                                {
                                    float dot = Vector3.Dot(meanDir, edgeNormals[k]);
                                    if (dot < minDot) minDot = dot;
                                }

                                // Blend cleavage quantization down and raise QEF damping when edge normals diverge
                                // (e.g., steep multi-material cliffs), preventing jagged QEF pinching spikes.
                                float divergence01 = Math.Clamp(
                                    MathF.Max((0.90f - minDot) * 1.45f, (0.95f - meanNormLen) * 3.2f),
                                    0.0f,
                                    1.0f);
                                if (divergence01 > 0.001f)
                                {
                                    cleavageWeight = 0.80f * (1.0f - (0.78f * divergence01));
                                    rockDampingScale = Math.Clamp(0.35f + (divergence01 * 0.55f), 0.35f, 0.90f);

                                    float unquantizeBlend = divergence01 * 0.78f;
                                    for (int k = 0; k < crossingCount; k++)
                                    {
                                        Vector3 blended = Vector3.Lerp(edgeNormals[k], rawEdgeNormals[k], unquantizeBlend);
                                        float bLenSq = blended.LengthSquared();
                                        edgeNormals[k] = bLenSq > 1e-6f ? (blended / MathF.Sqrt(bLenSq)) : rawEdgeNormals[k];
                                    }
                                }

                                bool isUnderOrThinNeck = minDot < 0.25f || meanNormLenSq < 0.45f || (nSum.Y < -0.15f * crossingCount);
                                if (isUnderOrThinNeck)
                                {
                                    // Smoothly stabilize QEF near mass centroid on thin rock overhang necks & half-open rock undersides
                                    float spread01 = Math.Clamp(1.0f - meanNormLen, 0.0f, 1.0f);
                                    rockDampingScale = MathF.Max(rockDampingScale, Math.Clamp(0.45f + spread01 * 0.75f, 0.45f, 1.15f));
                                }
                            }

                            Vector3 localOptimalPos = QefSolver.Solve(
                                edgeIntersections,
                                edgeNormals,
                                crossingCount,
                                Vector3.Zero,
                                cellSize: 1.0f,
                                isArchitectural: isArch,
                                dampingScale: isNaturalRock ? rockDampingScale : 1.0f);
                            Vector3 optimalPos = cellMin + localOptimalPos;

                            Vector3 smoothNormal = SmoothVoxelSdfEvaluator.EvaluateTrilinearNormal(cellCorners, localOptimalPos.X, localOptimalPos.Y, localOptimalPos.Z);
                            Vector3 normal = isNaturalRock
                                ? Vector3.Normalize(Vector3.Lerp(smoothNormal, QuantizeToCleavageFacet(smoothNormal, mat), cleavageWeight))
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
        }

        LastCollapsedOctants = collapsedOctants;
        LastEliminatedTriangles = eliminatedTriangles;

        // Pre-reserve exact output capacity once instead of incremental doubling during AddVertex/AddIndex
        if (vertexCount > 0 || indexCount > 0)
        {
            outputMesh.EnsureCapacity(vertexCount, indexCount);
        }

        // Populate outputMesh (ChunkMeshData) with generated vertices and indices
        for (int i = 0; i < vertexCount; i++)
        {
            ref readonly DualContourVertex v = ref ws.VertexBuffer[i];
            MaterialId mat = (MaterialId)v.MaterialId;

            bool isUpward = v.Normal.Y > 0.80f;
            Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                mat,
                v.TemperatureK,
                v.Bioluminescence,
                0,
                isUpward);

            float coreRockOreW = IsOreOrGemMaterial(mat)
                ? 2.0f
                : (IsRockMaterial(mat) ? 1.0f : 0.0f);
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

        if (hasArchitecturalMicroCarved && decoupleMicroCarved && MicroBrickPool != null)
        {
            EmitMicroVoxelBricksMesh(chunk, outputMesh, MicroBrickPool);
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
                        if (fVerts[i].Y > seaTopLocalY - 0.99f && fVerts[i].Y < seaTopLocalY + 0.15f && fColors[i].Z > fColors[i].X)
                        {
                            int cx = Math.Clamp((int)MathF.Round(fVerts[i].X), 0, sizeX);
                            int cz = Math.Clamp((int)MathF.Round(fVerts[i].Z), 0, sizeZ);
                            bool cornerHasFluidAbove =
                                slab[SlabIdx(cx - 1, aboveLocalY, cz - 1)].IsFluid ||
                                slab[SlabIdx(cx, aboveLocalY, cz - 1)].IsFluid ||
                                slab[SlabIdx(cx - 1, aboveLocalY, cz)].IsFluid ||
                                slab[SlabIdx(cx, aboveLocalY, cz)].IsFluid;
                            if (!cornerHasFluidAbove)
                            {
                                fVerts[i].Y = Math.Max(seaTopLocalY - 1.00f, fVerts[i].Y - 1.00f);
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool PopulateSlabAndRawDensities(
        IVoxelVolume queryVolume,
        Span<Voxel> slab,
        Span<float> rawDensities,
        int chunkWorldX,
        int chunkWorldY,
        int chunkWorldZ,
        CopyOnWriteMicroBrickPool? microBrickPool,
        out bool hasArchitecturalMicroCarved,
        out bool hasAnyPositive,
        out bool hasAnyNegative)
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
        hasArchitecturalMicroCarved = false;
        hasAnyPositive = false;
        hasAnyNegative = false;
        const int SlabPlane = SlabStride * SlabStride;

        for (int i = 0; i < SlabVolume; i++)
        {
            ref readonly Voxel v = ref slab[i];
            if (v.IsAir)
            {
                rawDensities[i] = -1.0f;
                hasAnyNegative = true;
                continue;
            }

            if (IsArchitecturalVoxel(in v))
            {
                if (v.IsMicroCarved) hasArchitecturalMicroCarved = true;
                rawDensities[i] = -1.0f;
                hasArchitectural = true;
                hasAnyNegative = true;
                continue;
            }

            // Natural terrain MicroCarved / compacted rubble cells remain in the smooth SDF field
            // using their micro-brick fill fraction so settled rubble & carved slopes transition smoothly.
            if (v.IsMicroCarved && microBrickPool != null)
            {
                int sz = (i / SlabPlane) - 1;
                int rem = i - ((sz + 1) * SlabPlane);
                int sy = (rem / SlabStride) - 1;
                int sx = (rem % SlabStride) - 1;
                if (microBrickPool.TryGetBrick(chunkWorldX + sx, chunkWorldY + sy, chunkWorldZ + sz, out MicroVoxelBrick8x8x8 brick, out _))
                {
                    float fill = brick.MassFraction;
                    float microDensity = fill <= 0.0f
                        ? -1.0f
                        : Math.Clamp((fill * 2.0f) - 1.0f, -0.88f, SmoothVoxelSdfEvaluator.EvaluateRawDensity(in v));
                    rawDensities[i] = microDensity;
                    if (microDensity > 0f) hasAnyPositive = true;
                    else hasAnyNegative = true;
                    continue;
                }
            }

            float raw = SmoothVoxelSdfEvaluator.EvaluateRawDensity(in v);
            rawDensities[i] = raw;
            if (raw > 0f) hasAnyPositive = true;
            else hasAnyNegative = true;
        }

        return hasArchitectural;
    }

    private static bool HasCornerSignChangeSimd(ReadOnlySpan<float> cornerDensities)
    {
        int len = cornerDensities.Length;
        bool firstPos = cornerDensities[0] > 0f;
        if (Vector256.IsHardwareAccelerated)
        {
            Vector256<float> zero = Vector256<float>.Zero;
            uint expectedMask = firstPos ? 0xFFu : 0u;
            ref float ptr = ref MemoryMarshal.GetReference(cornerDensities);
            int i = 0;
            for (; i <= len - 8; i += 8)
            {
                var v = Vector256.LoadUnsafe(ref Unsafe.Add(ref ptr, i));
                if (Vector256.GreaterThan(v, zero).ExtractMostSignificantBits() != expectedMask)
                {
                    return true;
                }
            }
            for (; i < len; i++)
            {
                if ((cornerDensities[i] > 0f) != firstPos) return true;
            }
            return false;
        }

        for (int i = 1; i < len; i++)
        {
            if ((cornerDensities[i] > 0f) != firstPos) return true;
        }
        return false;
    }

    /// <summary>
    /// Emits true 12.5 cm (<see cref="MicroVoxelBrick8x8x8"/>) culled sub-voxel geometry directly into
    /// <paramref name="outputMesh"/> for architectural / timber <see cref="VoxelFlags.MicroCarved"/> cells
    /// in foveal Level-0 chunks with zero steady-state GC allocation. Natural terrain rubble &amp; carved earth
    /// mesh smoothly via the Dual Contouring SDF field.
    /// </summary>
    private static void EmitMicroVoxelBricksMesh(VoxelChunk chunk, ChunkMeshData outputMesh, CopyOnWriteMicroBrickPool pool)
    {
        const float s = MicroVoxelBrick8x8x8.SubVoxelSizeMeters;
        const float uvWidth = 5000.0f + s;
        int worldBaseX = chunk.Coord.X * VoxelChunk.SizeX;
        int worldBaseY = chunk.Coord.Y * VoxelChunk.SizeY;
        int worldBaseZ = chunk.Coord.Z * VoxelChunk.SizeZ;

        for (int y = 0; y < VoxelChunk.SizeY; y++)
        {
            for (int z = 0; z < VoxelChunk.SizeZ; z++)
            {
                for (int x = 0; x < VoxelChunk.SizeX; x++)
                {
                    Voxel v = chunk.GetVoxel(x, y, z);
                    if (!v.IsSolid || !v.IsMicroCarved || !IsArchitecturalVoxel(in v))
                    {
                        continue;
                    }

                    if (!pool.TryGetBrick(worldBaseX + x, worldBaseY + y, worldBaseZ + z, out MicroVoxelBrick8x8x8 brick, out MaterialId brickMat))
                    {
                        continue;
                    }

                    MaterialId mat = brickMat != MaterialId.None ? brickMat : v.Material;
                    Vector4 sideColor = VoxelColorPalette.GetVoxelVertexColor(mat, v.TemperatureK, v.Bioluminescence, 0, false);
                    Vector4 topColor = VoxelColorPalette.GetVoxelVertexColor(mat, v.TemperatureK, v.Bioluminescence, 0, true);
                    Vector2 uv2 = new(0f, 256.0f * VoxelSurfaceLookTable.CodeOf(mat, v.IsArchitectural));

                    for (int sy = 0; sy < MicroVoxelBrick8x8x8.SubDim; sy++)
                    {
                        float y0 = y + (sy * s);
                        float y1 = y0 + s;
                        for (int sz = 0; sz < MicroVoxelBrick8x8x8.SubDim; sz++)
                        {
                            float z0 = z + (sz * s);
                            float z1 = z0 + s;
                            for (int sx = 0; sx < MicroVoxelBrick8x8x8.SubDim; sx++)
                            {
                                if (!brick.GetSubVoxel(sx, sy, sz))
                                {
                                    continue;
                                }

                                float x0 = x + (sx * s);
                                float x1 = x0 + s;

                                if (!brick.GetSubVoxel(sx + 1, sy, sz))
                                {
                                    outputMesh.AddQuad(new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1), Vector3.UnitX, sideColor, uvWidth, s, uv2);
                                }
                                if (!brick.GetSubVoxel(sx - 1, sy, sz))
                                {
                                    outputMesh.AddQuad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), -Vector3.UnitX, sideColor, uvWidth, s, uv2);
                                }
                                if (!brick.GetSubVoxel(sx, sy + 1, sz))
                                {
                                    outputMesh.AddQuad(new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), Vector3.UnitY, topColor, uvWidth, s, uv2);
                                }
                                if (!brick.GetSubVoxel(sx, sy - 1, sz))
                                {
                                    outputMesh.AddQuad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), -Vector3.UnitY, sideColor, uvWidth, s, uv2);
                                }
                                if (!brick.GetSubVoxel(sx, sy, sz + 1))
                                {
                                    outputMesh.AddQuad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), Vector3.UnitZ, sideColor, uvWidth, s, uv2);
                                }
                                if (!brick.GetSubVoxel(sx, sy, sz - 1))
                                {
                                    outputMesh.AddQuad(new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), new(x1, y0, z0), -Vector3.UnitZ, sideColor, uvWidth, s, uv2);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetColumnFloor(ReadOnlySpan<float> columnSurfaceY, int nx, int nz, int worldX, int worldZ)
    {
        return ((uint)nx < CornerStride && (uint)nz < CornerStride)
            ? (int)MathF.Floor(columnSurfaceY[nx + (CornerStride * nz)])
            : (int)MathF.Floor(_stratigraphy!.GetContinuousSurfaceElevation(worldX, worldZ));
    }

    private static void ApplyContinuousSdfCornerOverrides(
        Func<Vector3, float> sdfEval,
        ReadOnlySpan<Voxel> slab,
        Span<byte> voxelIntactState,
        Span<float> cornerDensities,
        int chunkWorldX,
        int chunkWorldY,
        int chunkWorldZ,
        int sizeX,
        int sizeY,
        int sizeZ)
    {
        voxelIntactState.Clear();

        for (int cz = 0; cz <= sizeZ + 1; cz++)
        {
            int worldZ = chunkWorldZ + cz;
            for (int cy = 0; cy <= sizeY + 1; cy++)
            {
                int worldY = chunkWorldY + cy;
                for (int cx = 0; cx <= sizeX + 1; cx++)
                {
                    int worldX = chunkWorldX + cx;
                    int cIdx = CornerIdx(cx, cy, cz);
                    float d27 = cornerDensities[cIdx];
                    float cornerSdf = sdfEval(new Vector3(worldX, worldY, worldZ));

                    // Deep uniform air or deep uniform solid far from any isosurface cannot host a crossing.
                    if ((d27 <= -0.999f && cornerSdf > 3.5f) || (d27 >= 0.999f && cornerSdf < -3.5f))
                    {
                        continue;
                    }

                    bool allIntact = true;
                    for (int dz = -1; dz <= 1 && allIntact; dz++)
                    {
                        int vz = cz + dz;
                        for (int dy = -1; dy <= 1 && allIntact; dy++)
                        {
                            int vy = cy + dy;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int vx = cx + dx;
                                int sIdx = SlabIdx(vx, vy, vz);
                                byte state = voxelIntactState[sIdx];
                                if (state == 0)
                                {
                                    ref readonly Voxel v = ref slab[sIdx];
                                    if (IsArchitecturalVoxel(in v) || v.IsMicroCarved)
                                    {
                                        state = 2;
                                    }
                                    else
                                    {
                                        float vSdf = sdfEval(new Vector3(
                                            chunkWorldX + vx + 0.5f,
                                            chunkWorldY + vy + 0.5f,
                                            chunkWorldZ + vz + 0.5f));
                                        bool expectedSolid = vSdf <= 0.0f;
                                        state = v.IsSolid == expectedSolid ? (byte)1 : (byte)2;
                                    }
                                    voxelIntactState[sIdx] = state;
                                }

                                if (state == 2)
                                {
                                    allIntact = false;
                                    break;
                                }
                            }
                        }
                    }

                    if (allIntact)
                    {
                        cornerDensities[cIdx] = Math.Clamp(
                            -cornerSdf + SmoothVoxelSdfEvaluator.ContinuousSurfaceBias,
                            -4.0f,
                            4.0f);
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CheckCellEdgeLocal(
        ReadOnlySpan<Voxel> slab,
        ReadOnlySpan<float> cellCorners,
        int cellX, int cellY, int cellZ,
        int lx, int ly, int lz,
        int dx, int dy, int dz,
        float d0, float d1,
        ref int count,
        Span<Vector3> intersections,
        Span<Vector3> normals,
        Span<Vector3> rawNormals)
    {
        if (count >= 12) return;

        int sx = cellX + lx;
        int sy = cellY + ly;
        int sz = cellZ + lz;
        Voxel sampleVoxel = slab[SlabIdx(sx, sy, sz)];
        if (sampleVoxel.IsAir) sampleVoxel = slab[SlabIdx(sx + dx, sy + dy, sz + dz)];
        bool isRockEdge = IsRockOrMineralMaterial(sampleVoxel.Material);

        float denom = d1 - d0;
        float clampMin = isRockEdge ? 0.02f : 0.05f;
        float clampMax = isRockEdge ? 0.98f : 0.95f;
        float t = MathF.Abs(denom) > 1e-5f ? Math.Clamp(-d0 / denom, clampMin, clampMax) : 0.5f;

        Vector3 localIntersection = new(lx + (t * dx), ly + (t * dy), lz + (t * dz));

        intersections[count] = localIntersection;
        Vector3 rawNormal = SmoothVoxelSdfEvaluator.EvaluateTrilinearNormal(cellCorners, localIntersection.X, localIntersection.Y, localIntersection.Z);
        rawNormals[count] = rawNormal;
        normals[count] = QuantizeToCleavageFacet(rawNormal, sampleVoxel.Material);
        count++;
    }

    /// <summary>
    /// Phase 13.4: Unifies interior 2x2x2 smooth terrain octants whose additive QEF residual error
    /// falls below <paramref name="threshold"/> and share a homogeneous material.
    /// Zero steady-state GC allocation; leaves boundary cells [0, 1, 15, 16] untouched for watertight seams.
    /// </summary>
    private static int ApplyInteriorAdaptiveOctreeQefCollapse(MesherWorkspace ws, float threshold, bool enableLevel2)
    {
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
                    QefOctreeCell merged = default;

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
                                merged.AddPlane(in v.Position, in v.Normal, isArchitectural: false);
                                activeCount++;
                            }
                            if (!homogeneousMat) break;
                        }
                        if (!homogeneousMat) break;
                    }

                    if (!homogeneousMat || activeCount < 2) continue;

                    if (!AdaptiveOctreeQefCollapser.TryCollapseCell(
                            in merged,
                            threshold,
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
                        if (!AdaptiveOctreeQefCollapser.TryCollapseCell(in merged, threshold, out Vector3 l2Pos, out _)) continue;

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
        if (crossLenSq < 1e-9f)
        {
            return true;
        }
        float maxLenSq = MathF.Max(ab.LengthSquared(), MathF.Max(ac.LengthSquared(), Vector3.DistanceSquared(b, c)));
        // Reject only extreme needle-thin slivers (aspect ratio > ~500:1) so valid overhang/edge quads are preserved
        return crossLenSq < (maxLenSq * maxLenSq * 4.0e-6f);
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
        bool alt1Valid = c0 != c1 && c1 != c3 && c3 != c0;
        bool alt2Valid = c1 != c2 && c2 != c3 && c3 != c1;

        if (!tri1Valid && !tri2Valid && !alt1Valid && !alt2Valid)
        {
            eliminatedTriangles += 2;
            return;
        }

        ref readonly DualContourVertex v0 = ref ws.VertexBuffer[c0];
        ref readonly DualContourVertex v1 = ref ws.VertexBuffer[c1];
        ref readonly DualContourVertex v2 = ref ws.VertexBuffer[c2];
        ref readonly DualContourVertex v3 = ref ws.VertexBuffer[c3];

        // Bound check matches true adjacent cell/octant diagonals so valid overhang/collapsed quads are never dropped
        float maxEdge = enableLevel2 ? 10.2f : (enableAdaptiveCollapse ? 5.2f : 2.8f);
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

        // If primary diagonal (c0-c2) drops a triangle (e.g. collinear crease on half-open rock),
        // evaluate alternate diagonal (c1-c3) and prefer whichever diagonal yields more valid triangles.
        bool useAltDiagonal = false;
        int primaryCount = (tri1Valid ? 1 : 0) + (tri2Valid ? 1 : 0);
        if (primaryCount < 2)
        {
            if (alt1Valid && IsDegenerateSliver(in v0.Position, in v1.Position, in v3.Position))
            {
                alt1Valid = false;
            }
            if (alt2Valid && IsDegenerateSliver(in v1.Position, in v2.Position, in v3.Position))
            {
                alt2Valid = false;
            }
            int altCount = (alt1Valid ? 1 : 0) + (alt2Valid ? 1 : 0);
            if (altCount > primaryCount)
            {
                useAltDiagonal = true;
            }
        }

        if (!useAltDiagonal && primaryCount == 0)
        {
            eliminatedTriangles += 2;
            return;
        }

        ws.EnsureIndexCapacity(indexCount + 6);

        if (useAltDiagonal)
        {
            if (solidToAir)
            {
                if (alt1Valid)
                {
                    ws.IndexBuffer[indexCount++] = c0;
                    ws.IndexBuffer[indexCount++] = c3;
                    ws.IndexBuffer[indexCount++] = c1;
                }
                else
                {
                    eliminatedTriangles++;
                }

                if (alt2Valid)
                {
                    ws.IndexBuffer[indexCount++] = c1;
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
                if (alt1Valid)
                {
                    ws.IndexBuffer[indexCount++] = c0;
                    ws.IndexBuffer[indexCount++] = c1;
                    ws.IndexBuffer[indexCount++] = c3;
                }
                else
                {
                    eliminatedTriangles++;
                }

                if (alt2Valid)
                {
                    ws.IndexBuffer[indexCount++] = c1;
                    ws.IndexBuffer[indexCount++] = c2;
                    ws.IndexBuffer[indexCount++] = c3;
                }
                else
                {
                    eliminatedTriangles++;
                }
            }
            return;
        }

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
