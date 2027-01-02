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
    private static readonly global::Godot.Collections.Array SharedSolidArrays = CreateMeshArrayBuffer();
    private static readonly global::Godot.Collections.Array SharedFluidArrays = CreateMeshArrayBuffer();

    private Rid _solidMeshRid;
    private Rid _fluidMeshRid;

    public ChunkCoord Coord { get; private set; }
    public MeshInstance3D MeshInstance { get; private set; } = new MeshInstance3D();
    public MeshInstance3D FluidMeshInstance { get; private set; } = new MeshInstance3D();
    public CollisionShape3D CollisionShape { get; private set; } = new CollisionShape3D();

    private static global::Godot.Collections.Array CreateMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    public override void _Ready()
    {
        EnsureChildrenAttached();
    }

    public override void _ExitTree()
    {
        FreeMeshRids();
        base._ExitTree();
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
    /// Clears solid and fluid surfaces from this node without freeing its pooled <see cref="RenderingServer"/> mesh RIDs.
    /// </summary>
    public void ClearMeshes()
    {
        if (IsInstanceValid(MeshInstance))
        {
            RenderingServer.InstanceSetBase(MeshInstance.GetInstance(), default);
        }
        if (_solidMeshRid.IsValid)
        {
            RenderingServer.MeshClear(_solidMeshRid);
        }
        if (IsInstanceValid(FluidMeshInstance))
        {
            RenderingServer.InstanceSetBase(FluidMeshInstance.GetInstance(), default);
        }
        if (_fluidMeshRid.IsValid)
        {
            RenderingServer.MeshClear(_fluidMeshRid);
        }
    }

    private void FreeMeshRids()
    {
        if (OS.GetThreadCallerId() != OS.GetMainThreadId())
        {
            Callable.From(FreeMeshRids).CallDeferred();
            return;
        }
        if (_solidMeshRid.IsValid)
        {
            if (IsInstanceValid(MeshInstance))
            {
                RenderingServer.InstanceSetBase(MeshInstance.GetInstance(), default);
            }
            SafeFreeRenderingServerRid(_solidMeshRid);
            _solidMeshRid = default;
        }
        if (_fluidMeshRid.IsValid)
        {
            if (IsInstanceValid(FluidMeshInstance))
            {
                RenderingServer.InstanceSetBase(FluidMeshInstance.GetInstance(), default);
            }
            SafeFreeRenderingServerRid(_fluidMeshRid);
            _fluidMeshRid = default;
        }
    }

    private static void SafeFreeRenderingServerRid(Rid rid)
    {
        if (!rid.IsValid) return;
        if (DisplayServer.GetName() == "headless" ||
            RenderingServer.IsOnRenderThread() ||
            OS.GetThreadCallerId() == OS.GetMainThreadId())
        {
            RenderingServer.FreeRid(rid);
            return;
        }
        Callable.From(() => SafeFreeRenderingServerRid(rid)).CallDeferred();
    }

    /// <summary>
    /// Uploads CPU mesh data into reused <see cref="RenderingServer"/> mesh RIDs (zero ArrayMesh/Array allocations per rebuild).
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
            ClearMeshes();
            CollisionShape.Shape = null;
            Visible = false;
            return;
        }

        Visible = true;

        // 1. Solid Terrain Mesh & Collision
        if (hasSolid)
        {
            if (!_solidMeshRid.IsValid)
            {
                _solidMeshRid = RenderingServer.MeshCreate();
            }
            else
            {
                RenderingServer.MeshClear(_solidMeshRid);
            }

            // The Core spans go straight into the Godot packed arrays: no managed Array/ArrayMesh allocation per rebuild.
            SharedSolidArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.VerticesSpan));
            SharedSolidArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.NormalsSpan));
            SharedSolidArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodot<System.Numerics.Vector4, GColor>(data.ColorsSpan));
            SharedSolidArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.UVsSpan));
            SharedSolidArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.UV2sSpan));
            SharedSolidArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodot<int, int>(data.IndicesSpan));

            RenderingServer.MeshAddSurfaceFromArrays(_solidMeshRid, RenderingServer.PrimitiveType.Triangles, SharedSolidArrays);
            ClearArraySlots(SharedSolidArrays);

            RenderingServer.InstanceSetBase(MeshInstance.GetInstance(), _solidMeshRid);
            MeshInstance.MaterialOverride = material;

            // Note: Concave trimesh physics shapes are completely skipped.
            // Authoritative hero/entity kinematics and swept AABB collisions are computed
            // directly against VoxelWorld in 60Hz pure C# (AabbVoxelCollider.cs), eliminating
            // thousands of expensive Godot Physics Trimesh allocations and frame-time stalls.
            CollisionShape.Shape = null;
        }
        else
        {
            RenderingServer.InstanceSetBase(MeshInstance.GetInstance(), default);
            if (_solidMeshRid.IsValid) RenderingServer.MeshClear(_solidMeshRid);
            CollisionShape.Shape = null;
        }

        // 2. Translucent Fluid Mesh (Water & Magma)
        if (hasFluid)
        {
            if (!_fluidMeshRid.IsValid)
            {
                _fluidMeshRid = RenderingServer.MeshCreate();
            }
            else
            {
                RenderingServer.MeshClear(_fluidMeshRid);
            }

            SharedFluidArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.FluidVerticesSpan));
            SharedFluidArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(AsGodot<System.Numerics.Vector3, GVector3>(data.FluidNormalsSpan));
            SharedFluidArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(AsGodot<System.Numerics.Vector4, GColor>(data.FluidColorsSpan));
            SharedFluidArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(AsGodot<System.Numerics.Vector2, GVector2>(data.FluidUVsSpan));
            SharedFluidArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(AsGodot<int, int>(data.FluidIndicesSpan));

            RenderingServer.MeshAddSurfaceFromArrays(_fluidMeshRid, RenderingServer.PrimitiveType.Triangles, SharedFluidArrays);
            ClearArraySlots(SharedFluidArrays);

            RenderingServer.InstanceSetBase(FluidMeshInstance.GetInstance(), _fluidMeshRid);
            FluidMeshInstance.MaterialOverride = fluidMaterial ?? material;
        }
        else
        {
            RenderingServer.InstanceSetBase(FluidMeshInstance.GetInstance(), default);
            if (_fluidMeshRid.IsValid) RenderingServer.MeshClear(_fluidMeshRid);
        }
    }

    private static void ClearArraySlots(global::Godot.Collections.Array arrays)
    {
        arrays[(int)Mesh.ArrayType.Vertex] = default;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Color] = default;
        arrays[(int)Mesh.ArrayType.TexUV] = default;
        arrays[(int)Mesh.ArrayType.TexUV2] = default;
        arrays[(int)Mesh.ArrayType.Index] = default;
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
