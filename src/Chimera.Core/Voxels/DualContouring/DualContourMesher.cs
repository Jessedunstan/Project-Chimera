using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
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

    public DualContourMesher(GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        _stratigraphy = stratigraphy;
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
    /// Enforces crystallographic cleavage facets for hard rock (granite, basalt, obsidian)
    /// while allowing soft soils and sediments to retain smooth organic curvature.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 QuantizeToCleavageFacet(Vector3 normal, MaterialId material)
    {
        // Granite & Basalt: Brittle orthogonal joint sets for extreme sub-vertical cleavage faces
        if (material == MaterialId.RockGranite || material == MaterialId.RockBasalt || material == MaterialId.RockGabbro)
        {
            float ax = MathF.Abs(normal.X);
            float ay = MathF.Abs(normal.Y);
            float az = MathF.Abs(normal.Z);

            if (ay > 0.95f) return new Vector3(0f, MathF.Sign(normal.Y), 0f);
            if (ax > 0.95f) return new Vector3(MathF.Sign(normal.X), 0f, 0f);
            if (az > 0.95f) return new Vector3(0f, 0f, MathF.Sign(normal.Z));
        }

        // Obsidian: Conchoidal fracture scalpel facet
        if (material == MaterialId.RockObsidian)
        {
            return Vector3.Normalize(new Vector3(
                MathF.Round(normal.X * 2.0f) * 0.5f,
                MathF.Round(normal.Y * 2.0f) * 0.5f,
                MathF.Round(normal.Z * 2.0f) * 0.5f));
        }

        // Natural terrain rock and soils (Loam, Clay, Sand): Retain continuous curvature
        return normal;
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
    /// Computes the continuous analytical trilinear gradient normal directly from cached corner densities.
    /// Produces bit-for-bit identical smooth normals across chunk seams with zero extra volume lookups.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Vector3 EvaluateTrilinearNormal(int cellX, int cellY, int cellZ, Vector3 p)
    {
        float fx = Math.Clamp(p.X - cellX, 0f, 1f);
        float fy = Math.Clamp(p.Y - cellY, 0f, 1f);
        float fz = Math.Clamp(p.Z - cellZ, 0f, 1f);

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
                        if (MathF.Abs(worldY - surfY) <= 2.5f && IsIntactNaturalSurfaceCorner(queryVolume, cx, cy, cz, chunkWorldX, chunkWorldZ, worldY, surfY))
                        {
                            // Exact continuous floating-point terrain SDF: eliminates 1m hillside terrace ripples
                            // while keeping the zero-crossing strictly inside cell y = floor(surfY) so bottom
                            // corner voxels are ALWAYS solid (zero MaterialId.None grey contour bands!).
                            _cornerDensities[CornerIdx(cx, cy, cz)] = Math.Clamp((surfY + 0.001f) - worldY, -1.0f, 1.0f);
                            continue;
                        }
                    }

                    _cornerDensities[CornerIdx(cx, cy, cz)] = EvaluateDensity(queryVolume, cx, cy, cz, sizeX, sizeY, sizeZ);
                }
            }
        }

        int vertexCount = 0;
        int indexCount = 0;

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
                        Voxel sampleVoxel = queryVolume.GetVoxel(x, y, z);
                        if (sampleVoxel.IsAir || sampleVoxel.IsFluid || IsArchitecturalVoxel(in sampleVoxel))
                        {
                            for (int cz = 0; cz <= 1; cz++)
                            {
                                for (int cy = 0; cy <= 1; cy++)
                                {
                                    for (int cx = 0; cx <= 1; cx++)
                                    {
                                        Voxel candidate = queryVolume.GetVoxel(x + cx, y + cy, z + cz);
                                        if (candidate.IsSolid && !IsArchitecturalVoxel(in candidate))
                                        {
                                            sampleVoxel = candidate;
                                            goto FoundMaterial;
                                        }
                                    }
                                }
                            }
                            // Belt-and-suspenders fallback: probe directly below cell if 27-tap blur lifted surface above solid row
                            Voxel belowCell = queryVolume.GetVoxel(x, y - 1, z);
                            if (belowCell.IsSolid && !IsArchitecturalVoxel(in belowCell))
                            {
                                sampleVoxel = belowCell;
                            }
                        }
                    FoundMaterial:

                        bool isArch = false; // Smooth pass exclusively meshes organic terrain and natural rock cliffs
                        Vector3 optimalPos = QefSolver.Solve(
                            edgeIntersections, edgeNormals, crossingCount, cellMin, cellSize: 1.0f, isArchitectural: isArch);

                        Vector3 normal = EvaluateTrilinearNormal(x, y, z, optimalPos);
                        bool isSoil = sampleVoxel.Material == MaterialId.SoilLoam ||
                                      sampleVoxel.Material == MaterialId.SoilClay ||
                                      sampleVoxel.Material == MaterialId.SoilSilt ||
                                      sampleVoxel.Material == MaterialId.SoilPeat ||
                                      sampleVoxel.Material == MaterialId.SoilHumus;
                        bool hasGrassTurf = isSoil && normal.Y > 0.56f;
                        float uvX = hasGrassTurf ? -1000.0f + optimalPos.X : optimalPos.X;
                        Vector2 uv = new(uvX, optimalPos.Z);

                        DualContourVertex vertex = new(
                            optimalPos,
                            normal,
                            uv,
                            sampleVoxel.Material,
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

            bool isUpward = v.Normal.Y > 0.80f;
            Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                mat,
                v.TemperatureK,
                v.Bioluminescence,
                0, // MudSilt default
                isUpward);

            Vector2 uv2 = new(v.Moisture01, v.Gravel01);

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

            Vector3 p0 = new(x, y, z);
            Vector3 p1 = new(x + dx, y + dy, z + dz);
            Vector3 intersection = p0 + t * (p1 - p0);

            intersections[count] = intersection;
            Vector3 rawNormal = EvaluateTrilinearNormal(cellX, cellY, cellZ, intersection);
            Voxel sampleVoxel = volume.GetVoxel(x, y, z);
            if (sampleVoxel.IsAir) sampleVoxel = volume.GetVoxel(x + dx, y + dy, z + dz);
            normals[count] = QuantizeToCleavageFacet(rawNormal, sampleVoxel.Material);
            count++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitQuad(int c0, int c1, int c2, int c3, bool solidToAir, ref int indexCount)
    {
        ref readonly DualContourVertex v0 = ref _vertexBuffer[c0];
        ref readonly DualContourVertex v1 = ref _vertexBuffer[c1];
        ref readonly DualContourVertex v2 = ref _vertexBuffer[c2];
        ref readonly DualContourVertex v3 = ref _vertexBuffer[c3];

        // Anti-Sliver Sanity Guard:
        // In a 1m voxel grid, adjacent dual contour vertices cannot legitimately exceed diagonal distance (~1.73m).
        // Discard degenerate cross-cell jump quads that create stretched polygon ribbons into the sky.
        const float maxEdgeDistSq = 2.4f * 2.4f; // 5.76
        if (Vector3.DistanceSquared(v0.Position, v1.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v1.Position, v2.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v2.Position, v3.Position) > maxEdgeDistSq ||
            Vector3.DistanceSquared(v3.Position, v0.Position) > maxEdgeDistSq)
        {
            return;
        }

        EnsureIndexCapacity(indexCount + 6);

        // Strict Godot CW front-facing winding for cull_back
        // solidToAir: Outward normal must point from solid towards air
        if (solidToAir)
        {
            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c2;
            _indexBuffer[indexCount++] = c1;

            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c3;
            _indexBuffer[indexCount++] = c2;
        }
        else
        {
            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c1;
            _indexBuffer[indexCount++] = c2;

            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c2;
            _indexBuffer[indexCount++] = c3;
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
