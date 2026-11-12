using System;
using Godot;
using Chimera.Core.Voxels;
using GVector3 = Godot.Vector3;
using GVector2 = Godot.Vector2;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Godot 3D Node representing a single rendered voxel chunk.
/// Manages MeshInstance3D for opaque terrain, FluidMeshInstance for translucent fluids,
/// and StaticBody3D collision shape for physics queries.
/// </summary>
public partial class VoxelChunkNode : StaticBody3D
{
    public ChunkCoord Coord { get; private set; }
    public MeshInstance3D MeshInstance { get; private set; } = new MeshInstance3D();
    public MeshInstance3D FluidMeshInstance { get; private set; } = new MeshInstance3D();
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
        if (FluidMeshInstance.GetParent() == null)
        {
            AddChild(FluidMeshInstance);
        }
        if (CollisionShape.GetParent() == null)
        {
            AddChild(CollisionShape);
        }
    }

    /// <summary>
    /// Uploads CPU greedy mesh data into GPU ArrayMesh and builds the trimesh collision shape.
    /// Supports dual surface rendering: solid opaque terrain and translucent animated fluids.
    /// </summary>
    public void UpdateMesh(ChunkMeshData data, Material material, Material? fluidMaterial = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        Coord = data.Coord;

        EnsureChildrenAttached();

        // Position chunk at its discrete world origin (16m voxel grid)
        Position = new GVector3(data.Coord.X * VoxelChunk.SizeX, data.Coord.Y * VoxelChunk.SizeY, data.Coord.Z * VoxelChunk.SizeZ);

        bool hasSolid = data.VertexCount > 0 && data.IndexCount > 0;
        bool hasFluid = data.FluidVertexCount > 0 && data.FluidIndexCount > 0;

        if (!hasSolid && !hasFluid)
        {
            MeshInstance.Mesh = null;
            FluidMeshInstance.Mesh = null;
            CollisionShape.Shape = null;
            Visible = false;
            return;
        }

        Visible = true;

        // 1. Solid Terrain Mesh & Collision
        if (hasSolid)
        {
            int vertCount = data.VertexCount;
            int indexCount = data.IndexCount;

            var vertices = new GVector3[vertCount];
            var normals = new GVector3[vertCount];
            var colors = new GColor[vertCount];
            var uvs = new GVector2[vertCount];
            var uv2s = new GVector2[vertCount];

            var rawVerts = data.VerticesSpan;
            var rawNormals = data.NormalsSpan;
            var rawColors = data.ColorsSpan;
            var rawUVs = data.UVsSpan;
            var rawUV2s = data.UV2sSpan;

            for (int i = 0; i < vertCount; i++)
            {
                vertices[i] = new GVector3(rawVerts[i].X, rawVerts[i].Y, rawVerts[i].Z);
                normals[i] = new GVector3(rawNormals[i].X, rawNormals[i].Y, rawNormals[i].Z);
                colors[i] = new GColor(rawColors[i].X, rawColors[i].Y, rawColors[i].Z, rawColors[i].W);
                uvs[i] = new GVector2(rawUVs[i].X, rawUVs[i].Y);
                uv2s[i] = new GVector2(rawUV2s[i].X, rawUV2s[i].Y);
            }

            var indices = new int[indexCount];
            data.IndicesSpan.CopyTo(indices);

            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.Normal] = normals;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.TexUV2] = uv2s;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var arrayMesh = new ArrayMesh();
            arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            MeshInstance.Mesh = arrayMesh;
            MeshInstance.MaterialOverride = material;

            // Note: Concave trimesh physics shapes are completely skipped.
            // Authoritative hero/entity kinematics and swept AABB collisions are computed
            // directly against VoxelWorld in 60Hz pure C# (AabbVoxelCollider.cs), eliminating
            // thousands of expensive Godot Physics Trimesh allocations and frame-time stalls.
            CollisionShape.Shape = null;
        }
        else
        {
            MeshInstance.Mesh = null;
            CollisionShape.Shape = null;
        }

        // 2. Translucent Fluid Mesh (Water & Magma)
        if (hasFluid)
        {
            int fVertCount = data.FluidVertexCount;
            int fIndexCount = data.FluidIndexCount;

            var fVertices = new GVector3[fVertCount];
            var fNormals = new GVector3[fVertCount];
            var fColors = new GColor[fVertCount];
            var fUvs = new GVector2[fVertCount];

            var rawFVerts = data.FluidVerticesSpan;
            var rawFNormals = data.FluidNormalsSpan;
            var rawFColors = data.FluidColorsSpan;
            var rawFUVs = data.FluidUVsSpan;

            for (int i = 0; i < fVertCount; i++)
            {
                fVertices[i] = new GVector3(rawFVerts[i].X, rawFVerts[i].Y, rawFVerts[i].Z);
                fNormals[i] = new GVector3(rawFNormals[i].X, rawFNormals[i].Y, rawFNormals[i].Z);
                fColors[i] = new GColor(rawFColors[i].X, rawFColors[i].Y, rawFColors[i].Z, rawFColors[i].W);
                fUvs[i] = new GVector2(rawFUVs[i].X, rawFUVs[i].Y);
            }

            var fIndices = new int[fIndexCount];
            data.FluidIndicesSpan.CopyTo(fIndices);

            var fArrays = new global::Godot.Collections.Array();
            fArrays.Resize((int)Mesh.ArrayType.Max);
            fArrays[(int)Mesh.ArrayType.Vertex] = fVertices;
            fArrays[(int)Mesh.ArrayType.Normal] = fNormals;
            fArrays[(int)Mesh.ArrayType.Color] = fColors;
            fArrays[(int)Mesh.ArrayType.TexUV] = fUvs;
            fArrays[(int)Mesh.ArrayType.Index] = fIndices;

            var fArrayMesh = new ArrayMesh();
            fArrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, fArrays);

            FluidMeshInstance.Mesh = fArrayMesh;
            FluidMeshInstance.MaterialOverride = fluidMaterial ?? material;
        }
        else
        {
            FluidMeshInstance.Mesh = null;
        }
    }
}
