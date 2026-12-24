using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Pre-baked non-box Godot ArrayMesh library for all 17 canonical SingleVoxelBreakShape variants.
/// Zero BoxMesh cubes; used when a single detached voxel (count == 1) breaks off a smooth mesh or terrain cell.
/// </summary>
public static class SingleVoxelBreakShapeMeshLibrary
{
    private static readonly Dictionary<SingleVoxelBreakShape, ArrayMesh> Cache = new();

    public static ArrayMesh GetMesh(SingleVoxelBreakShape shape)
    {
        if (Cache.TryGetValue(shape, out var cached))
            return cached;

        var mesh = BuildShapeMesh(shape);
        Cache[shape] = mesh;
        return mesh;
    }

    private static ArrayMesh BuildShapeMesh(SingleVoxelBreakShape shape)
    {
        Vector3 scale = shape switch
        {
            SingleVoxelBreakShape.WoodChip => new Vector3(0.06f, 0.18f, 0.04f),
            SingleVoxelBreakShape.SlateFlake => new Vector3(0.16f, 0.03f, 0.14f),
            SingleVoxelBreakShape.ObsidianShard => new Vector3(0.07f, 0.19f, 0.06f),
            SingleVoxelBreakShape.CrystalSplinter => new Vector3(0.05f, 0.20f, 0.05f),
            SingleVoxelBreakShape.MetalShard => new Vector3(0.08f, 0.16f, 0.05f),
            SingleVoxelBreakShape.OreNugget => new Vector3(0.11f, 0.09f, 0.10f),
            SingleVoxelBreakShape.SoilClod => new Vector3(0.12f, 0.10f, 0.11f),
            SingleVoxelBreakShape.ClayLump => new Vector3(0.12f, 0.09f, 0.12f),
            SingleVoxelBreakShape.SandClump => new Vector3(0.11f, 0.07f, 0.11f),
            SingleVoxelBreakShape.BoneSplinter => new Vector3(0.04f, 0.19f, 0.04f),
            SingleVoxelBreakShape.FleshGib => new Vector3(0.10f, 0.08f, 0.11f),
            SingleVoxelBreakShape.LeafCluster => new Vector3(0.14f, 0.04f, 0.12f),
            SingleVoxelBreakShape.IceShard => new Vector3(0.06f, 0.18f, 0.06f),
            SingleVoxelBreakShape.CoalChunk => new Vector3(0.11f, 0.10f, 0.09f),
            SingleVoxelBreakShape.DropletSplash => new Vector3(0.08f, 0.12f, 0.08f),
            SingleVoxelBreakShape.WispPuff => new Vector3(0.14f, 0.14f, 0.14f),
            _ => new Vector3(0.11f, 0.10f, 0.10f) // StoneChunk
        };

        // Tapered asymmetric octahedron/bipyramid prism (never a square cube)
        Vector3 top = new(0.08f * scale.X, scale.Y, 0.05f * scale.Z);
        Vector3 bot = new(-0.06f * scale.X, -scale.Y, -0.04f * scale.Z);
        Vector3 v0 = new(scale.X, 0.12f * scale.Y, 0f);
        Vector3 v1 = new(0f, -0.10f * scale.Y, scale.Z);
        Vector3 v2 = new(-scale.X * 0.88f, 0.08f * scale.Y, 0f);
        Vector3 v3 = new(0f, -0.06f * scale.Y, -scale.Z * 0.92f);

        var verts = new List<Vector3>(24);
        var norms = new List<Vector3>(24);

        void AddTri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 n = (b - a).Cross(c - a).Normalized();
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
        }

        // CW winding for Godot Front Faces
        AddTri(top, v1, v0);
        AddTri(top, v2, v1);
        AddTri(top, v3, v2);
        AddTri(top, v0, v3);

        AddTri(bot, v0, v1);
        AddTri(bot, v1, v2);
        AddTri(bot, v2, v3);
        AddTri(bot, v3, v0);

        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arr[(int)Mesh.ArrayType.Normal] = norms.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }
}
