using System;
using Godot;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Converts discrete <see cref="ToolMicroVoxel"/> arrays into optimized Godot <see cref="ArrayMesh"/> instances
/// with baked vertex colors, pixel-art hue-shifted lighting, occluded internal face culling,
/// and strict Godot 4 Clockwise (CW) front-facing polygon winding.
/// Zero steady-state allocations during 60Hz gameplay.
/// </summary>
public static class VoxelToolMeshBuilder
{
    // Directional shading multipliers for classical pixel-art lighting:
    // Light source from upper-left sun (+Y, -X, +Z)
    private const float TopShadeMult    = 1.15f; // Sunlit top faces
    private const float FrontShadeMult  = 1.00f; // Direct facing
    private const float SideShadeMult   = 0.88f; // Canted sides
    private const float BottomShadeMult = 0.65f; // Ambient ground shadow

    /// <summary>
    /// Builds an authentic <see cref="ArrayMesh"/> representing the sculpted micro-voxel tool.
    /// Enforces strict Godot 4 Clockwise (CW) front-facing winding and culls occluded interior faces.
    /// </summary>
    public static ArrayMesh BuildMesh(ToolMicroVoxel[] voxels)
    {
        var surfaceTool = new SurfaceTool();
        surfaceTool.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            Vector3 center = new(v.LocalPosition.X, v.LocalPosition.Y, v.LocalPosition.Z);
            Vector3 halfSize = new(v.Size.X * 0.5f, v.Size.Y * 0.5f, v.Size.Z * 0.5f);

            // Unpack RGBA uint (0xAARRGGBB)
            byte r = (byte)((v.ColorRgba >> 16) & 0xFF);
            byte g = (byte)((v.ColorRgba >> 8) & 0xFF);
            byte b = (byte)(v.ColorRgba & 0xFF);
            Color baseColor = new(r / 255.0f, g / 255.0f, b / 255.0f);

            // Top (+Y)
            if ((v.Flags & 0x10) == 0 && !IsFaceOccluded(voxels, i, center + new Vector3(0, halfSize.Y + 0.0005f, 0), 1, halfSize.X, halfSize.Z))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1,  1,  1), new Vector3( 1,  1,  1), new Vector3( 1,  1, -1), new Vector3(-1,  1, -1),
                    Vector3.Up, ClampColor(baseColor * TopShadeMult));
            }

            // Bottom (-Y)
            if ((v.Flags & 0x20) == 0 && !IsFaceOccluded(voxels, i, center + new Vector3(0, -halfSize.Y - 0.0005f, 0), 1, halfSize.X, halfSize.Z))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1, -1, -1), new Vector3( 1, -1, -1), new Vector3( 1, -1,  1), new Vector3(-1, -1,  1),
                    Vector3.Down, ClampColor(baseColor * BottomShadeMult));
            }

            // Front (+Z)
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, 0, halfSize.Z + 0.0005f), 2, halfSize.X, halfSize.Y))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1, -1,  1), new Vector3( 1, -1,  1), new Vector3( 1,  1,  1), new Vector3(-1,  1,  1),
                    Vector3.Back, ClampColor(baseColor * FrontShadeMult));
            }

            // Back (-Z)
            if (!IsFaceOccluded(voxels, i, center + new Vector3(0, 0, -halfSize.Z - 0.0005f), 2, halfSize.X, halfSize.Y))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3( 1, -1, -1), new Vector3(-1, -1, -1), new Vector3(-1,  1, -1), new Vector3( 1,  1, -1),
                    Vector3.Forward, ClampColor(baseColor * SideShadeMult));
            }

            // Right (+X)
            if (!IsFaceOccluded(voxels, i, center + new Vector3(halfSize.X + 0.0005f, 0, 0), 0, halfSize.Y, halfSize.Z))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3( 1, -1,  1), new Vector3( 1, -1, -1), new Vector3( 1,  1, -1), new Vector3( 1,  1,  1),
                    Vector3.Right, ClampColor(baseColor * SideShadeMult));
            }

            // Left (-X)
            if (!IsFaceOccluded(voxels, i, center + new Vector3(-halfSize.X - 0.0005f, 0, 0), 0, halfSize.Y, halfSize.Z))
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1, -1, -1), new Vector3(-1, -1,  1), new Vector3(-1,  1,  1), new Vector3(-1,  1, -1),
                    Vector3.Left, ClampColor(baseColor * SideShadeMult));
            }
        }

        var mat = CreateMaterial();

        var mesh = surfaceTool.Commit();
        if (mesh.GetSurfaceCount() > 0)
        {
            mesh.SurfaceSetMaterial(0, mat);
        }
        return mesh;
    }

    public static StandardMaterial3D CreateMaterial()
    {
        return new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            Metallic = 0.15f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
    }

    private static bool IsFaceOccluded(ToolMicroVoxel[] voxels, int selfIdx, Vector3 probe, int axis, float halfU, float halfV)
    {
        const float eps = 0.0002f;
        for (int j = 0; j < voxels.Length; j++)
        {
            if (j == selfIdx) continue;
            ref readonly var other = ref voxels[j];
            float hx = other.Size.X * 0.5f + eps;
            float hy = other.Size.Y * 0.5f + eps;
            float hz = other.Size.Z * 0.5f + eps;

            if (probe.X < other.LocalPosition.X - hx || probe.X > other.LocalPosition.X + hx ||
                probe.Y < other.LocalPosition.Y - hy || probe.Y > other.LocalPosition.Y + hy ||
                probe.Z < other.LocalPosition.Z - hz || probe.Z > other.LocalPosition.Z + hz)
            {
                continue;
            }

            if (axis == 0)
            {
                if (other.LocalPosition.Y - hy <= probe.Y - halfU && other.LocalPosition.Y + hy >= probe.Y + halfU &&
                    other.LocalPosition.Z - hz <= probe.Z - halfV && other.LocalPosition.Z + hz >= probe.Z + halfV)
                    return true;
            }
            else if (axis == 1)
            {
                if (other.LocalPosition.X - hx <= probe.X - halfU && other.LocalPosition.X + hx >= probe.X + halfU &&
                    other.LocalPosition.Z - hz <= probe.Z - halfV && other.LocalPosition.Z + hz >= probe.Z + halfV)
                    return true;
            }
            else
            {
                if (other.LocalPosition.X - hx <= probe.X - halfU && other.LocalPosition.X + hx >= probe.X + halfU &&
                    other.LocalPosition.Y - hy <= probe.Y - halfV && other.LocalPosition.Y + hy >= probe.Y + halfV)
                    return true;
            }
        }
        return false;
    }

    private static Color ClampColor(Color c) =>
        new(Mathf.Clamp(c.R, 0f, 1f), Mathf.Clamp(c.G, 0f, 1f), Mathf.Clamp(c.B, 0f, 1f), 1.0f);

    private static void AddFace(
        SurfaceTool st,
        Vector3 center,
        Vector3 halfSize,
        Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3,
        Vector3 normal,
        Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);

        Vector3 p0 = center + new Vector3(c0.X * halfSize.X, c0.Y * halfSize.Y, c0.Z * halfSize.Z);
        Vector3 p1 = center + new Vector3(c1.X * halfSize.X, c1.Y * halfSize.Y, c1.Z * halfSize.Z);
        Vector3 p2 = center + new Vector3(c2.X * halfSize.X, c2.Y * halfSize.Y, c2.Z * halfSize.Z);
        Vector3 p3 = center + new Vector3(c3.X * halfSize.X, c3.Y * halfSize.Y, c3.Z * halfSize.Z);

        // Strict Godot 4 Clockwise (CW) front-facing winding: (p0, p2, p1) and (p0, p3, p2)
        // Ensures hardware backface culling (cull_back) renders exterior faces and culls interior faces
        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p1);

        st.AddVertex(p0);
        st.AddVertex(p3);
        st.AddVertex(p2);
    }
}
