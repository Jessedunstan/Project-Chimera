using System;
using System.Numerics;

namespace Chimera.Core.Voxels;

/// <summary>
/// Contiguous unmanaged mesh buffer representing the greedy-meshed geometry of a voxel chunk.
/// Suitable for zero-allocation transfer across threads and direct binding into Godot ArrayMesh.
/// </summary>
public sealed class ChunkMeshData
{
    public ChunkCoord Coord { get; set; }

    private Vector3[] _vertices;
    private Vector3[] _normals;
    private Vector4[] _colors;
    private Vector2[] _uvs;
    private int[] _indices;

    public Vector3[] Vertices => _vertices;
    public Vector3[] Normals => _normals;
    public Vector4[] Colors => _colors;
    public Vector2[] UVs => _uvs;
    public int[] Indices => _indices;

    public int VertexCount { get; private set; }
    public int IndexCount { get; private set; }

    public int QuadCount => IndexCount / 6;
    public int TriangleCount => IndexCount / 3;

    public ChunkMeshData(int initialVertexCapacity = 1024, int initialIndexCapacity = 1536)
    {
        _vertices = new Vector3[initialVertexCapacity];
        _normals = new Vector3[initialVertexCapacity];
        _colors = new Vector4[initialVertexCapacity];
        _uvs = new Vector2[initialVertexCapacity];
        _indices = new int[initialIndexCapacity];
        VertexCount = 0;
        IndexCount = 0;
    }

    public void Reset(ChunkCoord coord)
    {
        Coord = coord;
        VertexCount = 0;
        IndexCount = 0;
    }

    public void EnsureCapacity(int additionalVertices, int additionalIndices)
    {
        int requiredVertices = VertexCount + additionalVertices;
        if (requiredVertices > _vertices.Length)
        {
            int newCap = Math.Max(_vertices.Length * 2, requiredVertices);
            Array.Resize(ref _vertices, newCap);
            Array.Resize(ref _normals, newCap);
            Array.Resize(ref _colors, newCap);
            Array.Resize(ref _uvs, newCap);
        }

        int requiredIndices = IndexCount + additionalIndices;
        if (requiredIndices > _indices.Length)
        {
            int newCap = Math.Max(_indices.Length * 2, requiredIndices);
            Array.Resize(ref _indices, newCap);
        }
    }

    /// <summary>
    /// Adds a greedy-merged quad (4 vertices, 6 indices).
    /// </summary>
    public void AddQuad(
        in Vector3 v0,
        in Vector3 v1,
        in Vector3 v2,
        in Vector3 v3,
        in Vector3 normal,
        in Vector4 color,
        float uvWidth,
        float uvHeight)
    {
        EnsureCapacity(4, 6);

        int baseIndex = VertexCount;

        _vertices[VertexCount] = v0;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(0f, 0f);
        VertexCount++;

        _vertices[VertexCount] = v1;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(uvWidth, 0f);
        VertexCount++;

        _vertices[VertexCount] = v2;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(uvWidth, uvHeight);
        VertexCount++;

        _vertices[VertexCount] = v3;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(0f, uvHeight);
        VertexCount++;

        // Two triangles: (0, 1, 2) and (0, 2, 3)
        _indices[IndexCount++] = baseIndex + 0;
        _indices[IndexCount++] = baseIndex + 1;
        _indices[IndexCount++] = baseIndex + 2;

        _indices[IndexCount++] = baseIndex + 0;
        _indices[IndexCount++] = baseIndex + 2;
        _indices[IndexCount++] = baseIndex + 3;
    }

    public ReadOnlySpan<Vector3> VerticesSpan => _vertices.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector3> NormalsSpan => _normals.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector4> ColorsSpan => _colors.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector2> UVsSpan => _uvs.AsSpan(0, VertexCount);
    public ReadOnlySpan<int> IndicesSpan => _indices.AsSpan(0, IndexCount);
}
