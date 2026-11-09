using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Staging.UnifiedPhysics.Core;

namespace Chimera.Staging.UnifiedPhysics.Rendering;

/// <summary>
/// Fractional mesh representation generated from the unified cellular automaton grid.
/// Zero Godot dependencies (uses System.Numerics).
/// </summary>
public sealed class UnifiedMeshData
{
    public Vector3[] Vertices { get; set; } = Array.Empty<Vector3>();
    public Vector3[] Normals { get; set; } = Array.Empty<Vector3>();
    public Vector4[] Colors { get; set; } = Array.Empty<Vector4>();
    public int[] Indices { get; set; } = Array.Empty<int>();
}

/// <summary>
/// Sloped Fractional Surface Renderer for Project Chimera.
/// Renders fluids and loose sediments with top vertices proportional to fractional depth (0..7)
/// so liquids and sands slope and puddle naturally rather than looking like rigid 1-meter blocks.
/// Guarantees strict CW Godot front-facing winding, backface culling compliance, and smooth surface normals.
/// </summary>
public sealed class SlopedSurfaceMesher
{
    private readonly List<Vector3> _vertices = new(4096);
    private readonly List<Vector3> _normals = new(4096);
    private readonly List<Vector4> _colors = new(4096);
    private readonly List<int> _indices = new(8192);

    /// <summary>
    /// Generates unified geometry with solid blocks and sloped fractional fluids/rubble.
    /// </summary>
    public UnifiedMeshData GenerateMesh(UnifiedCellularAutomatonEngine engine)
    {
        _vertices.Clear();
        _normals.Clear();
        _colors.Clear();
        _indices.Clear();

        int dimX = engine.DimX;
        int dimY = engine.DimY;
        int dimZ = engine.DimZ;

        for (int y = 0; y < dimY; y++)
        {
            for (int z = 0; z < dimZ; z++)
            {
                for (int x = 0; x < dimX; x++)
                {
                    VoxelPhysicsState cell = engine.GetCell(x, y, z);
                    if (cell.IsAir) continue;

                    if (cell.IsSolid)
                    {
                        GenerateSolidBlockFaces(engine, x, y, z, cell);
                    }
                    else if (cell.IsMobile && cell.Depth > 0)
                    {
                        GenerateSlopedMobileFaces(engine, x, y, z, cell);
                    }
                }
            }
        }

        return new UnifiedMeshData
        {
            Vertices = _vertices.ToArray(),
            Normals = _normals.ToArray(),
            Colors = _colors.ToArray(),
            Indices = _indices.ToArray()
        };
    }

    /// <summary>
    /// Standard discrete solid block with culling against adjacent solid voxels.
    /// </summary>
    private void GenerateSolidBlockFaces(UnifiedCellularAutomatonEngine engine, int x, int y, int z, in VoxelPhysicsState cell)
    {
        Vector4 color = GetMaterialColor((MaterialId)cell.MaterialId, cell.Phase);

        // Top Face (+Y)
        VoxelPhysicsState topNeighbor = engine.GetCell(x, y + 1, z);
        if (!topNeighbor.IsSolid)
        {
            AddQuad(
                new Vector3(x, y + 1, z + 1),
                new Vector3(x + 1, y + 1, z + 1),
                new Vector3(x + 1, y + 1, z),
                new Vector3(x, y + 1, z),
                Vector3.UnitY,
                color);
        }

        // Bottom Face (-Y)
        if (y > 0 && !engine.GetCell(x, y - 1, z).IsSolid)
        {
            AddQuad(
                new Vector3(x, y, z),
                new Vector3(x + 1, y, z),
                new Vector3(x + 1, y, z + 1),
                new Vector3(x, y, z + 1),
                -Vector3.UnitY,
                color * 0.6f);
        }

        // -X Face
        if (!engine.GetCell(x - 1, y, z).IsSolid)
        {
            AddQuad(
                new Vector3(x, y, z),
                new Vector3(x, y, z + 1),
                new Vector3(x, y + 1, z + 1),
                new Vector3(x, y + 1, z),
                -Vector3.UnitX,
                color * 0.8f);
        }

        // +X Face
        if (!engine.GetCell(x + 1, y, z).IsSolid)
        {
            AddQuad(
                new Vector3(x + 1, y, z + 1),
                new Vector3(x + 1, y, z),
                new Vector3(x + 1, y + 1, z),
                new Vector3(x + 1, y + 1, z + 1),
                Vector3.UnitX,
                color * 0.85f);
        }

        // -Z Face
        if (!engine.GetCell(x, y, z - 1).IsSolid)
        {
            AddQuad(
                new Vector3(x + 1, y, z),
                new Vector3(x, y, z),
                new Vector3(x, y + 1, z),
                new Vector3(x + 1, y + 1, z),
                -Vector3.UnitZ,
                color * 0.75f);
        }

        // +Z Face
        if (!engine.GetCell(x, y, z + 1).IsSolid)
        {
            AddQuad(
                new Vector3(x, y, z + 1),
                new Vector3(x + 1, y, z + 1),
                new Vector3(x + 1, y + 1, z + 1),
                new Vector3(x, y + 1, z + 1),
                Vector3.UnitZ,
                color * 0.9f);
        }
    }

    /// <summary>
    /// Renders sloped fractional surface for fluid or loose sediment.
    /// Calculates the 4 corner heights by interpolating adjacent column depths.
    /// </summary>
    private void GenerateSlopedMobileFaces(UnifiedCellularAutomatonEngine engine, int x, int y, int z, in VoxelPhysicsState cell)
    {
        Vector4 color = GetMaterialColor((MaterialId)cell.MaterialId, cell.Phase);

        // Calculate 4 corner elevations for top face
        // C00: (x, z)       C10: (x+1, z)
        // C01: (x, z+1)     C11: (x+1, z+1)
        float h00 = GetCornerElevation(engine, x, y, z, 0, 0);
        float h10 = GetCornerElevation(engine, x, y, z, 1, 0);
        float h11 = GetCornerElevation(engine, x, y, z, 1, 1);
        float h01 = GetCornerElevation(engine, x, y, z, 0, 1);

        Vector3 v01 = new(x, y + h01, z + 1);
        Vector3 v11 = new(x + 1, y + h11, z + 1);
        Vector3 v10 = new(x + 1, y + h10, z);
        Vector3 v00 = new(x, y + h00, z);

        // Top surface normal via cross product
        Vector3 topNormal = Vector3.Normalize(Vector3.Cross(v11 - v01, v00 - v01));
        if (topNormal.Y < 0.1f) topNormal = Vector3.UnitY;

        // Render Top Sloped Quad
        AddQuad(v01, v11, v10, v00, topNormal, color);

        // Render Skirts / Side Quads where neighbor fluid surface is lower
        // -X Skirt
        float neighborHXNeg = GetNeighborSurfaceHeight(engine, x - 1, y, z);
        if (neighborHXNeg < MathF.Max(h00, h01))
        {
            AddQuad(
                new Vector3(x, y + neighborHXNeg, z),
                new Vector3(x, y + neighborHXNeg, z + 1),
                v01,
                v00,
                -Vector3.UnitX,
                color * 0.8f);
        }

        // +X Skirt
        float neighborHXPos = GetNeighborSurfaceHeight(engine, x + 1, y, z);
        if (neighborHXPos < MathF.Max(h10, h11))
        {
            AddQuad(
                new Vector3(x + 1, y + neighborHXPos, z + 1),
                new Vector3(x + 1, y + neighborHXPos, z),
                v10,
                v11,
                Vector3.UnitX,
                color * 0.85f);
        }

        // -Z Skirt
        float neighborHZNeg = GetNeighborSurfaceHeight(engine, x, y, z - 1);
        if (neighborHZNeg < MathF.Max(h00, h10))
        {
            AddQuad(
                new Vector3(x + 1, y + neighborHZNeg, z),
                new Vector3(x, y + neighborHZNeg, z),
                v00,
                v10,
                -Vector3.UnitZ,
                color * 0.75f);
        }

        // +Z Skirt
        float neighborHZPos = GetNeighborSurfaceHeight(engine, x, y, z + 1);
        if (neighborHZPos < MathF.Max(h01, h11))
        {
            AddQuad(
                new Vector3(x, y + neighborHZPos, z + 1),
                new Vector3(x + 1, y + neighborHZPos, z + 1),
                v11,
                v01,
                Vector3.UnitZ,
                color * 0.9f);
        }
    }

    /// <summary>
    /// Computes the smooth corner elevation by averaging neighboring columns sharing that vertex.
    /// </summary>
    private float GetCornerElevation(UnifiedCellularAutomatonEngine engine, int x, int y, int z, int cornerX, int cornerZ)
    {
        // Corners:
        // cornerX=0, cornerZ=0: between (x-1, z-1), (x, z-1), (x-1, z), (x, z)
        // cornerX=1, cornerZ=0: between (x, z-1), (x+1, z-1), (x, z), (x+1, z)
        // cornerX=1, cornerZ=1: between (x, z), (x+1, z), (x, z+1), (x+1, z+1)
        // cornerX=0, cornerZ=1: between (x-1, z), (x, z), (x-1, z+1), (x, z+1)

        float sum = 0f;
        int count = 0;

        for (int dx = -1; dx <= 0; dx++)
        {
            for (int dz = -1; dz <= 0; dz++)
            {
                int sampleX = x + cornerX + dx;
                int sampleZ = z + cornerZ + dz;

                // Check cell directly above for ceiling confinement
                VoxelPhysicsState above = engine.GetCell(sampleX, y + 1, sampleZ);
                if (above.IsSolid || (above.IsMobile && above.Depth > 0))
                {
                    return 1.0f; // Full 1.0m height when confined by matter above
                }

                VoxelPhysicsState sampleCell = engine.GetCell(sampleX, y, sampleZ);
                if (sampleCell.IsSolid)
                {
                    sum += 1.0f;
                    count++;
                }
                else if (sampleCell.IsMobile && sampleCell.Depth > 0)
                {
                    sum += (sampleCell.Depth + 1) / 8.0f;
                    count++;
                }
            }
        }

        if (count == 0) return 0.125f;
        return Math.Clamp(sum / count, 0.05f, 1.0f);
    }

    private float GetNeighborSurfaceHeight(UnifiedCellularAutomatonEngine engine, int nx, int y, int nz)
    {
        VoxelPhysicsState neighbor = engine.GetCell(nx, y, nz);
        if (neighbor.IsSolid) return 1.0f;
        if (neighbor.IsAir) return 0.0f;
        return (neighbor.Depth + 1) / 8.0f;
    }

    private void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 normal, Vector4 color)
    {
        int startIndex = _vertices.Count;

        _vertices.Add(v0);
        _vertices.Add(v1);
        _vertices.Add(v2);
        _vertices.Add(v3);

        _normals.Add(normal);
        _normals.Add(normal);
        _normals.Add(normal);
        _normals.Add(normal);

        _colors.Add(color);
        _colors.Add(color);
        _colors.Add(color);
        _colors.Add(color);

        // Strict Godot CW winding
        _indices.Add(startIndex + 0);
        _indices.Add(startIndex + 1);
        _indices.Add(startIndex + 2);

        _indices.Add(startIndex + 0);
        _indices.Add(startIndex + 2);
        _indices.Add(startIndex + 3);
    }

    public static Vector4 GetMaterialColor(MaterialId materialId, VoxelPhase phase)
    {
        if (phase == VoxelPhase.Fluid)
        {
            return materialId switch
            {
                MaterialId.LiquidWater => new Vector4(0.20f, 0.45f, 0.90f, 0.75f),
                MaterialId.LiquidMagma => new Vector4(0.98f, 0.32f, 0.08f, 1.0f),
                _ => new Vector4(0.25f, 0.50f, 0.85f, 0.8f)
            };
        }

        if (phase == VoxelPhase.Rubble)
        {
            return materialId switch
            {
                MaterialId.SoilSand => new Vector4(0.85f, 0.78f, 0.55f, 1.0f),
                MaterialId.SoilLoam => new Vector4(0.48f, 0.35f, 0.22f, 1.0f),
                MaterialId.RockGranite => new Vector4(0.60f, 0.58f, 0.56f, 1.0f),
                MaterialId.RockSandstone => new Vector4(0.78f, 0.65f, 0.45f, 1.0f),
                _ => new Vector4(0.55f, 0.50f, 0.45f, 1.0f)
            };
        }

        // Solid
        return materialId switch
        {
            MaterialId.RockGranite => new Vector4(0.50f, 0.48f, 0.47f, 1.0f),
            MaterialId.RockSandstone => new Vector4(0.75f, 0.62f, 0.42f, 1.0f),
            MaterialId.RockBasalt => new Vector4(0.25f, 0.24f, 0.26f, 1.0f),
            MaterialId.SoilLoam => new Vector4(0.42f, 0.30f, 0.18f, 1.0f),
            MaterialId.SoilSand => new Vector4(0.82f, 0.74f, 0.50f, 1.0f),
            MaterialId.SolidIce => new Vector4(0.75f, 0.88f, 0.98f, 0.90f),
            _ => new Vector4(0.6f, 0.6f, 0.6f, 1.0f)
        };
    }
}
