using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading;

namespace Chimera.Core.Voxels;

/// <summary>
/// Thread-safe lock-free pool of reusable <see cref="ChunkMeshData"/> instances and their backing
/// vertex/normal/color/UV/index buffers, eliminating steady-state GC allocations during chunk streaming.
/// </summary>
public sealed class ChunkMeshDataPool
{
    public static readonly ChunkMeshDataPool Shared = new(maxCapacity: 2048);

    private readonly ConcurrentQueue<ChunkMeshData> _pool = new();
    private readonly int _maxCapacity;
    private int _approxCount;

    public ChunkMeshDataPool(int maxCapacity = 2048)
    {
        _maxCapacity = Math.Max(16, maxCapacity);
    }

    public int PooledCount => Volatile.Read(ref _approxCount);

    public ChunkMeshData Rent(ChunkCoord coord)
    {
        if (_pool.TryDequeue(out ChunkMeshData? mesh))
        {
            Interlocked.Decrement(ref _approxCount);
            mesh.Reset(coord);
            return mesh;
        }

        return new ChunkMeshData(initialVertexCapacity: 2048, initialIndexCapacity: 3072)
        {
            OwnerPool = this,
            Coord = coord
        };
    }

    public void Return(ChunkMeshData mesh)
    {
        if (mesh == null) return;
        mesh.Reset(default);

        if (Volatile.Read(ref _approxCount) >= _maxCapacity)
        {
            return;
        }

        mesh.OwnerPool = this;
        Interlocked.Increment(ref _approxCount);
        _pool.Enqueue(mesh);
    }
}

/// <summary>
/// Contiguous unmanaged mesh buffer representing the greedy-meshed geometry of a voxel chunk.
/// Suitable for zero-allocation transfer across threads and direct binding into Godot ArrayMesh.
/// </summary>
public sealed class ChunkMeshData
{
    internal ChunkMeshDataPool? OwnerPool { get; set; }

    public ChunkCoord Coord { get; set; }

    private Vector3[] _vertices;
    private Vector3[] _normals;
    private Vector4[] _colors;
    private Vector2[] _uvs;
    private Vector2[] _uv2s;
    private int[] _indices;

    public Vector3[] Vertices => _vertices;
    public Vector3[] Normals => _normals;
    public Vector4[] Colors => _colors;
    public Vector2[] UVs => _uvs;
    public Vector2[] UV2s => _uv2s;
    public int[] Indices => _indices;

    public int VertexCount { get; private set; }
    public int IndexCount { get; private set; }

    public int QuadCount => IndexCount / 6;
    public int TriangleCount => IndexCount / 3;

    // --- Subterranean Fluid Geometry Buffers (Water & Magma) ---
    private Vector3[] _fluidVertices;
    private Vector3[] _fluidNormals;
    private Vector4[] _fluidColors;
    private Vector2[] _fluidUVs;
    private int[] _fluidIndices;

    public Vector3[] FluidVertices => _fluidVertices;
    public Vector3[] FluidNormals => _fluidNormals;
    public Vector4[] FluidColors => _fluidColors;
    public Vector2[] FluidUVs => _fluidUVs;
    public int[] FluidIndices => _fluidIndices;

    public int FluidVertexCount { get; private set; }
    public int FluidIndexCount { get; private set; }
    public int FluidQuadCount => FluidIndexCount / 6;
    public int FluidTriangleCount => FluidIndexCount / 3;

    public ChunkMeshData(int initialVertexCapacity = 2048, int initialIndexCapacity = 3072)
    {
        _vertices = new Vector3[initialVertexCapacity];
        _normals = new Vector3[initialVertexCapacity];
        _colors = new Vector4[initialVertexCapacity];
        _uvs = new Vector2[initialVertexCapacity];
        _uv2s = new Vector2[initialVertexCapacity];
        _indices = new int[initialIndexCapacity];
        VertexCount = 0;
        IndexCount = 0;

        _fluidVertices = new Vector3[initialVertexCapacity / 4];
        _fluidNormals = new Vector3[initialVertexCapacity / 4];
        _fluidColors = new Vector4[initialVertexCapacity / 4];
        _fluidUVs = new Vector2[initialVertexCapacity / 4];
        _fluidIndices = new int[initialIndexCapacity / 4];
        FluidVertexCount = 0;
        FluidIndexCount = 0;
    }

    public void Reset(ChunkCoord coord)
    {
        Coord = coord;
        VertexCount = 0;
        IndexCount = 0;
        FluidVertexCount = 0;
        FluidIndexCount = 0;
    }

    /// <summary>
    /// Returns this <see cref="ChunkMeshData"/> and its backing arrays to its owning <see cref="ChunkMeshDataPool"/> (if pooled).
    /// </summary>
    public void ReturnToPool()
    {
        OwnerPool?.Return(this);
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
            Array.Resize(ref _uv2s, newCap);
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
        float uvHeight,
        in Vector2 uv2 = default)
    {
        EnsureCapacity(4, 6);

        int baseIndex = VertexCount;
        float u0;
        float u1;
        if (uvWidth < 0f)
        {
            u0 = -1000f;
            u1 = -1000f + MathF.Abs(uvWidth);
        }
        else if (uvWidth >= 4000f)
        {
            // Architectural crisp-masonry UV band (>= 5000.0): preserves exact 0..width fract(uv) while signaling shader
            u0 = 5000f;
            u1 = 5000f + (uvWidth - 5000f);
        }
        else
        {
            u0 = 0f;
            u1 = uvWidth;
        }

        _vertices[VertexCount] = v0;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(u0, 0f);
        _uv2s[VertexCount] = uv2;
        VertexCount++;

        _vertices[VertexCount] = v1;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(u1, 0f);
        _uv2s[VertexCount] = uv2;
        VertexCount++;

        _vertices[VertexCount] = v2;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(u1, uvHeight);
        _uv2s[VertexCount] = uv2;
        VertexCount++;

        _vertices[VertexCount] = v3;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = new Vector2(u0, uvHeight);
        _uv2s[VertexCount] = uv2;
        VertexCount++;

        // Two triangles matching Godot ArrayMesh CW front-facing winding: (0, 2, 1) and (0, 3, 2)
        // Ensures hardware backface culling (cull_back) renders exterior faces and culls interior faces
        _indices[IndexCount++] = baseIndex + 0;
        _indices[IndexCount++] = baseIndex + 2;
        _indices[IndexCount++] = baseIndex + 1;

        _indices[IndexCount++] = baseIndex + 0;
        _indices[IndexCount++] = baseIndex + 3;
        _indices[IndexCount++] = baseIndex + 2;
    }

    /// <summary>
    /// Adds a single vertex to the mesh and returns its allocated index.
    /// Used by Dual Contouring and procedural surface extractors.
    /// </summary>
    public int AddVertex(
        in Vector3 position,
        in Vector3 normal,
        in Vector4 color,
        in Vector2 uv,
        in Vector2 uv2 = default)
    {
        EnsureCapacity(1, 0);
        int idx = VertexCount;
        _vertices[idx] = position;
        _normals[idx] = normal;
        _colors[idx] = color;
        _uvs[idx] = uv;
        _uv2s[idx] = uv2;
        VertexCount++;
        return idx;
    }

    /// <summary>
    /// Adds a single triangle index.
    /// </summary>
    public void AddIndex(int index)
    {
        EnsureCapacity(0, 1);
        _indices[IndexCount++] = index;
    }

    /// <summary>
    /// Adds an indexed triangle (3 indices) with specified winding.
    /// </summary>
    public void AddTriangleIndices(int i0, int i1, int i2)
    {
        EnsureCapacity(0, 3);
        _indices[IndexCount++] = i0;
        _indices[IndexCount++] = i1;
        _indices[IndexCount++] = i2;
    }

    /// <summary>
    /// Adds an unshared triangle with direct vertex coordinates.
    /// </summary>
    public void AddTriangle(
        in Vector3 v0,
        in Vector3 v1,
        in Vector3 v2,
        in Vector3 normal,
        in Vector4 color,
        in Vector2 uv0,
        in Vector2 uv1,
        in Vector2 uv2,
        in Vector2 uv2_0 = default,
        in Vector2 uv2_1 = default,
        in Vector2 uv2_2 = default)
    {
        EnsureCapacity(3, 3);
        int baseIndex = VertexCount;

        _vertices[VertexCount] = v0;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = uv0;
        _uv2s[VertexCount] = uv2_0;
        VertexCount++;

        _vertices[VertexCount] = v1;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = uv1;
        _uv2s[VertexCount] = uv2_1;
        VertexCount++;

        _vertices[VertexCount] = v2;
        _normals[VertexCount] = normal;
        _colors[VertexCount] = color;
        _uvs[VertexCount] = uv2;
        _uv2s[VertexCount] = uv2_2;
        VertexCount++;

        _indices[IndexCount++] = baseIndex + 0;
        _indices[IndexCount++] = baseIndex + 2;
        _indices[IndexCount++] = baseIndex + 1;
    }

    public ReadOnlySpan<Vector3> VerticesSpan => _vertices.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector3> NormalsSpan => _normals.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector4> ColorsSpan => _colors.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector2> UVsSpan => _uvs.AsSpan(0, VertexCount);
    public ReadOnlySpan<Vector2> UV2sSpan => _uv2s.AsSpan(0, VertexCount);
    public ReadOnlySpan<int> IndicesSpan => _indices.AsSpan(0, IndexCount);

    public void EnsureFluidCapacity(int additionalVertices, int additionalIndices)
    {
        int requiredVertices = FluidVertexCount + additionalVertices;
        if (requiredVertices > _fluidVertices.Length)
        {
            int newCap = Math.Max(_fluidVertices.Length * 2, requiredVertices);
            Array.Resize(ref _fluidVertices, newCap);
            Array.Resize(ref _fluidNormals, newCap);
            Array.Resize(ref _fluidColors, newCap);
            Array.Resize(ref _fluidUVs, newCap);
        }

        int requiredIndices = FluidIndexCount + additionalIndices;
        if (requiredIndices > _fluidIndices.Length)
        {
            int newCap = Math.Max(_fluidIndices.Length * 2, requiredIndices);
            Array.Resize(ref _fluidIndices, newCap);
        }
    }

    /// <summary>
    /// Adds a greedy-merged fluid quad for water or magma (4 vertices, 6 indices).
    /// </summary>
    public void AddFluidQuad(
        in Vector3 v0,
        in Vector3 v1,
        in Vector3 v2,
        in Vector3 v3,
        in Vector3 normal,
        in Vector4 color,
        float uvWidth,
        float uvHeight)
    {
        EnsureFluidCapacity(4, 6);

        int baseIndex = FluidVertexCount;

        _fluidVertices[FluidVertexCount] = v0;
        _fluidNormals[FluidVertexCount] = normal;
        _fluidColors[FluidVertexCount] = color;
        _fluidUVs[FluidVertexCount] = new Vector2(0f, 0f);
        FluidVertexCount++;

        _fluidVertices[FluidVertexCount] = v1;
        _fluidNormals[FluidVertexCount] = normal;
        _fluidColors[FluidVertexCount] = color;
        _fluidUVs[FluidVertexCount] = new Vector2(uvWidth, 0f);
        FluidVertexCount++;

        _fluidVertices[FluidVertexCount] = v2;
        _fluidNormals[FluidVertexCount] = normal;
        _fluidColors[FluidVertexCount] = color;
        _fluidUVs[FluidVertexCount] = new Vector2(uvWidth, uvHeight);
        FluidVertexCount++;

        _fluidVertices[FluidVertexCount] = v3;
        _fluidNormals[FluidVertexCount] = normal;
        _fluidColors[FluidVertexCount] = color;
        _fluidUVs[FluidVertexCount] = new Vector2(0f, uvHeight);
        FluidVertexCount++;

        _fluidIndices[FluidIndexCount++] = baseIndex + 0;
        _fluidIndices[FluidIndexCount++] = baseIndex + 2;
        _fluidIndices[FluidIndexCount++] = baseIndex + 1;

        _fluidIndices[FluidIndexCount++] = baseIndex + 0;
        _fluidIndices[FluidIndexCount++] = baseIndex + 3;
        _fluidIndices[FluidIndexCount++] = baseIndex + 2;
    }

    public ReadOnlySpan<Vector3> FluidVerticesSpan => _fluidVertices.AsSpan(0, FluidVertexCount);
    public ReadOnlySpan<Vector3> FluidNormalsSpan => _fluidNormals.AsSpan(0, FluidVertexCount);
    public ReadOnlySpan<Vector4> FluidColorsSpan => _fluidColors.AsSpan(0, FluidVertexCount);
    public ReadOnlySpan<Vector2> FluidUVsSpan => _fluidUVs.AsSpan(0, FluidVertexCount);
    public ReadOnlySpan<int> FluidIndicesSpan => _fluidIndices.AsSpan(0, FluidIndexCount);
}
