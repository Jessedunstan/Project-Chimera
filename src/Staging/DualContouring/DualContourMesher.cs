using System;
using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.DualContouring;

/// <summary>
/// High-performance unmanaged Dual Contouring mesher for Project Chimera.
/// Extracts smooth polygon surfaces directly from unmanaged 12-byte Voxel volumes
/// while preserving razor-sharp 90-degree architectural edges via QEF solving.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class DualContourMesher
{
    private DualContourVertex[] _vertexBuffer = new DualContourVertex[8192];
    private int[] _indexBuffer = new int[16384];

    /// <summary>
    /// Evaluates the continuous scalar density field at integer coordinate (x, y, z).
    /// Positive = Solid interior, Negative = Air/Void exterior.
    /// Incorporates continuous fluid volumes and structural micro-strain.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateDensity(IVoxelVolume volume, int x, int y, int z, int sizeX = 16, int sizeY = 16, int sizeZ = 16)
    {
        if (x < 0 || x >= sizeX || y < 0 || y >= sizeY || z < 0 || z >= sizeZ)
        {
            return -1.0f; // Outside bounds is void
        }

        Voxel v = volume.GetVoxel(x, y, z);
        if (v.IsAir)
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
            // Solid rock / soil: +1.0 modified slightly by plastic strain
            float strainPenalty = v.Sliders.StrainNormalized * 0.3f;
            return 1.0f - strainPenalty;
        }

        return -1.0f;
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

    public DualContourMesh GenerateMesh(VoxelChunk chunk, DualContourMesh? targetMesh = null)
    {
        return GenerateMesh(chunk, VoxelChunk.SizeX, VoxelChunk.SizeY, VoxelChunk.SizeZ, targetMesh);
    }

    /// <summary>
    /// Generates a Dual Contouring mesh from an unmanaged 12-byte voxel volume.
    /// </summary>
    public DualContourMesh GenerateMesh(IVoxelVolume volume, int sizeX, int sizeY, int sizeZ, DualContourMesh? targetMesh = null)
    {
        DualContourMesh mesh = targetMesh ?? new DualContourMesh();

        // Allocate spatial index table mapping (x, y, z) cell to dual vertex index (-1 if none)
        int cellCount = sizeX * sizeY * sizeZ;
        int[] cellVertexMap = ArrayPool<int>.Shared.Rent(cellCount);
        Array.Fill(cellVertexMap, -1, 0, cellCount);

        int vertexCount = 0;
        int indexCount = 0;

        Span<Vector3> edgeIntersections = stackalloc Vector3[12];
        Span<Vector3> edgeNormals = stackalloc Vector3[12];

        try
        {
            // Pass 1: For each cell, detect edge crossings, solve QEF, and emit dual vertex
            for (int z = 0; z < sizeZ - 1; z++)
            {
                for (int y = 0; y < sizeY - 1; y++)
                {
                    for (int x = 0; x < sizeX - 1; x++)
                    {
                        int crossingCount = 0;
                        Vector3 cellMin = new(x, y, z);

                        // Check 12 edges of this cell
                        // 4 X-edges: (x, y, z)->(x+1, y, z), (x, y+1, z)->(x+1, y+1, z), etc.
                        CheckCellEdge(volume, x, y, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x, y + 1, z, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x, y, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x, y + 1, z + 1, 1, 0, 0, ref crossingCount, edgeIntersections, edgeNormals);

                        // 4 Y-edges:
                        CheckCellEdge(volume, x, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x + 1, y, z, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x + 1, y, z + 1, 0, 1, 0, ref crossingCount, edgeIntersections, edgeNormals);

                        // 4 Z-edges:
                        CheckCellEdge(volume, x, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x + 1, y, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);
                        CheckCellEdge(volume, x + 1, y + 1, z, 0, 0, 1, ref crossingCount, edgeIntersections, edgeNormals);

                        if (crossingCount > 0)
                        {
                            Vector3 optimalPos = QefSolver.Solve(
                                edgeIntersections, edgeNormals, crossingCount, cellMin, cellSize: 1.0f);

                            Vector3 normal = EvaluateNormal(volume, optimalPos);

                            Voxel sampleVoxel = volume.GetVoxel(x, y, z);
                            if (sampleVoxel.IsAir)
                            {
                                for (int cz = 0; cz <= 1; cz++)
                                {
                                    for (int cy = 0; cy <= 1; cy++)
                                    {
                                        for (int cx = 0; cx <= 1; cx++)
                                        {
                                            Voxel candidate = volume.GetVoxel(x + cx, y + cy, z + cz);
                                            if (!candidate.IsAir)
                                            {
                                                sampleVoxel = candidate;
                                                goto FoundMaterial;
                                            }
                                        }
                                    }
                                }
                            }
                        FoundMaterial:

                            Vector2 uv = new(optimalPos.X, optimalPos.Z);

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

                            int cellIdx = x + sizeX * (y + sizeY * z);
                            cellVertexMap[cellIdx] = vertexCount;
                            vertexCount++;
                        }
                    }
                }
            }

            // Pass 2: Connect quads for crossing edges along X, Y, and Z axes
            for (int z = 1; z < sizeZ - 1; z++)
            {
                for (int y = 1; y < sizeY - 1; y++)
                {
                    for (int x = 1; x < sizeX - 1; x++)
                    {
                        // 1. X-axis edge crossing: from (x, y, z) to (x+1, y, z)
                        float d0 = EvaluateDensity(volume, x, y, z);
                        float d1 = EvaluateDensity(volume, x + 1, y, z);

                        if ((d0 > 0f) != (d1 > 0f))
                        {
                            int c0 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y, z);
                            int c1 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y - 1, z);
                            int c2 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y - 1, z - 1);
                            int c3 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y, z - 1);

                            if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                            {
                                bool solidToAir = d0 > 0f;
                                EmitQuad(c0, c1, c2, c3, solidToAir, ref indexCount);
                            }
                        }

                        // 2. Y-axis edge crossing: from (x, y, z) to (x, y+1, z)
                        float dy0 = EvaluateDensity(volume, x, y, z);
                        float dy1 = EvaluateDensity(volume, x, y + 1, z);

                        if ((dy0 > 0f) != (dy1 > 0f))
                        {
                            int c0 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y, z);
                            int c1 = GetCellVertex(cellVertexMap, sizeX, sizeY, x - 1, y, z);
                            int c2 = GetCellVertex(cellVertexMap, sizeX, sizeY, x - 1, y, z - 1);
                            int c3 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y, z - 1);

                            if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                            {
                                bool solidToAir = dy0 > 0f;
                                EmitQuad(c0, c3, c2, c1, solidToAir, ref indexCount);
                            }
                        }

                        // 3. Z-axis edge crossing: from (x, y, z) to (x, y, z+1)
                        float dz0 = EvaluateDensity(volume, x, y, z);
                        float dz1 = EvaluateDensity(volume, x, y, z + 1);

                        if ((dz0 > 0f) != (dz1 > 0f))
                        {
                            int c0 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y, z);
                            int c1 = GetCellVertex(cellVertexMap, sizeX, sizeY, x - 1, y, z);
                            int c2 = GetCellVertex(cellVertexMap, sizeX, sizeY, x - 1, y - 1, z);
                            int c3 = GetCellVertex(cellVertexMap, sizeX, sizeY, x, y - 1, z);

                            if (c0 >= 0 && c1 >= 0 && c2 >= 0 && c3 >= 0)
                            {
                                bool solidToAir = dz0 > 0f;
                                EmitQuad(c0, c1, c2, c3, solidToAir, ref indexCount);
                            }
                        }
                    }
                }
            }

            mesh.Vertices = _vertexBuffer;
            mesh.Indices = _indexBuffer;
            mesh.VertexCount = vertexCount;
            mesh.IndexCount = indexCount;

            return mesh;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(cellVertexMap);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetCellVertex(int[] map, int sizeX, int sizeY, int x, int y, int z)
    {
        return map[x + sizeX * (y + sizeY * z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CheckCellEdge(
        IVoxelVolume volume,
        int x, int y, int z,
        int dx, int dy, int dz,
        ref int count,
        Span<Vector3> intersections,
        Span<Vector3> normals)
    {
        if (count >= 12) return;

        float d0 = EvaluateDensity(volume, x, y, z);
        float d1 = EvaluateDensity(volume, x + dx, y + dy, z + dz);

        if ((d0 > 0f) != (d1 > 0f))
        {
            float denom = d1 - d0;
            float t = MathF.Abs(denom) > 1e-5f ? Math.Clamp(-d0 / denom, 0.0f, 1.0f) : 0.5f;

            Vector3 p0 = new(x, y, z);
            Vector3 p1 = new(x + dx, y + dy, z + dz);
            Vector3 intersection = p0 + t * (p1 - p0);

            intersections[count] = intersection;
            normals[count] = EvaluateNormal(volume, intersection);
            count++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitQuad(int c0, int c1, int c2, int c3, bool solidToAir, ref int indexCount)
    {
        EnsureIndexCapacity(indexCount + 6);

        if (solidToAir)
        {
            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c1;
            _indexBuffer[indexCount++] = c2;

            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c2;
            _indexBuffer[indexCount++] = c3;
        }
        else
        {
            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c2;
            _indexBuffer[indexCount++] = c1;

            _indexBuffer[indexCount++] = c0;
            _indexBuffer[indexCount++] = c3;
            _indexBuffer[indexCount++] = c2;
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
