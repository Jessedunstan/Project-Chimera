using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
            // The Core spans go straight into the Godot packed arrays: no managed copy (was 5 arrays per chunk, often on the large object heap).
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.VerticesSpan));
            arrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.NormalsSpan));
            arrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodot<System.Numerics.Vector4, GColor>(data.ColorsSpan));
            arrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.UVsSpan));
            arrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.UV2sSpan));
            arrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodot<int, int>(data.IndicesSpan));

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
            var fArrays = new global::Godot.Collections.Array();
            fArrays.Resize((int)Mesh.ArrayType.Max);
            fArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.FluidVerticesSpan));
            fArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.FluidNormalsSpan));
            fArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodot<System.Numerics.Vector4, GColor>(data.FluidColorsSpan));
            fArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.FluidUVsSpan));
            fArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodot<int, int>(data.FluidIndicesSpan));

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

    /// <summary>
    /// Views a Core vertex span as the Godot type with the same float layout (Vector3 = 3 floats, Vector4 = Color = 4 floats,
    /// Vector2 = 2 floats). Godot copies the span into its packed array; nothing writes through the view.
    /// </summary>
    private static Span<TTo> AsGodot<TFrom, TTo>(ReadOnlySpan<TFrom> raw) where TFrom : struct where TTo : struct
    {
        if (Unsafe.SizeOf<TFrom>() != Unsafe.SizeOf<TTo>())
        {
            throw new InvalidOperationException($"{typeof(TFrom).Name} and {typeof(TTo).Name} differ in size: a double-precision Godot build needs the per-element copy back.");
        }
        return MemoryMarshal.Cast<TFrom, TTo>(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(raw), raw.Length));
    }
}
