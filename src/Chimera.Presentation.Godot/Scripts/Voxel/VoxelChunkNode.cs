using System;
using Godot;
using Chimera.Core.Voxels;
using GVector3 = Godot.Vector3;
using GVector2 = Godot.Vector2;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Godot 3D Node representing a single rendered voxel chunk.
/// Manages the MeshInstance3D for GPU rendering and StaticBody3D collision shape for physics queries.
/// </summary>
public partial class VoxelChunkNode : StaticBody3D
{
    public ChunkCoord Coord { get; private set; }
    public MeshInstance3D MeshInstance { get; private set; } = new MeshInstance3D();
    public CollisionShape3D CollisionShape { get; private set; } = new CollisionShape3D();

    public override void _Ready()
    {
        EnsureChildrenAttached();
    }

    private void EnsureChildrenAttached()
    {
        if (MeshInstance.GetParent() == null)
        {
            AddChild(MeshInstance);
        }
        if (CollisionShape.GetParent() == null)
        {
            AddChild(CollisionShape);
        }
    }

    /// <summary>
    /// Uploads CPU greedy mesh data into GPU ArrayMesh and builds the trimesh collision shape.
    /// </summary>
    public void UpdateMesh(ChunkMeshData data, Material material)
    {
        ArgumentNullException.ThrowIfNull(data);
        Coord = data.Coord;

        EnsureChildrenAttached();

        // Position chunk at its discrete world origin (16m voxel grid)
        Position = new GVector3(data.Coord.X * VoxelChunk.SizeX, data.Coord.Y * VoxelChunk.SizeY, data.Coord.Z * VoxelChunk.SizeZ);

        if (data.VertexCount == 0 || data.IndexCount == 0)
        {
            MeshInstance.Mesh = null;
            CollisionShape.Shape = null;
            Visible = false;
            return;
        }

        Visible = true;

        int vertCount = data.VertexCount;
        int indexCount = data.IndexCount;

        var vertices = new GVector3[vertCount];
        var normals = new GVector3[vertCount];
        var colors = new GColor[vertCount];
        var uvs = new GVector2[vertCount];

        var rawVerts = data.VerticesSpan;
        var rawNormals = data.NormalsSpan;
        var rawColors = data.ColorsSpan;
        var rawUVs = data.UVsSpan;

        for (int i = 0; i < vertCount; i++)
        {
            vertices[i] = new GVector3(rawVerts[i].X, rawVerts[i].Y, rawVerts[i].Z);
            normals[i] = new GVector3(rawNormals[i].X, rawNormals[i].Y, rawNormals[i].Z);
            colors[i] = new GColor(rawColors[i].X, rawColors[i].Y, rawColors[i].Z, rawColors[i].W);
            uvs[i] = new GVector2(rawUVs[i].X, rawUVs[i].Y);
        }

        var indices = new int[indexCount];
        data.IndicesSpan.CopyTo(indices);

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var arrayMesh = new ArrayMesh();
        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        MeshInstance.Mesh = arrayMesh;
        MeshInstance.MaterialOverride = material;

        // Generate concave collision shape for hero physics interactions
        CollisionShape.Shape = arrayMesh.CreateTrimeshShape();
    }
}
