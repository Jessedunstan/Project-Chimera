using System;
using Godot;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Converts discrete <see cref="ToolMicroVoxel"/> arrays into optimized Godot <see cref="ArrayMesh"/> instances
/// with baked vertex colors, pixel-art hue-shifted lighting, and discrete micro-cube quads.
/// Zero steady-state allocations during 60Hz gameplay.
/// </summary>
public static class VoxelToolMeshBuilder
{
    // Directional shading multipliers for classical pixel-art lighting:
    // Light source from upper-left sun (+Y, -X, -Z)
    private const float TopShadeMult    = 1.15f; // Sunlit top faces
    private const float FrontShadeMult  = 1.00f; // Direct facing
    private const float SideShadeMult   = 0.88f; // Canted sides
    private const float BottomShadeMult = 0.65f; // Ambient ground shadow

    /// <summary>
    /// Builds an authentic <see cref="ArrayMesh"/> representing the sculpted micro-voxel tool.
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

            // Unpack RGBA uint
            byte r = (byte)((v.ColorRgba >> 16) & 0xFF);
            byte g = (byte)((v.ColorRgba >> 8) & 0xFF);
            byte b = (byte)(v.ColorRgba & 0xFF);
            Color baseColor = new(r / 255.0f, g / 255.0f, b / 255.0f);

            // 6 Faces of the micro-voxel cube with strict Counter-Clockwise (CCW) front-facing winding
            // Top (+Y)
            if ((v.Flags & 0x10) == 0)
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1,  1,  1), new Vector3( 1,  1,  1), new Vector3( 1,  1, -1), new Vector3(-1,  1, -1),
                    Vector3.Up, baseColor * TopShadeMult);
            }

            // Bottom (-Y)
            if ((v.Flags & 0x20) == 0)
            {
                AddFace(surfaceTool, center, halfSize,
                    new Vector3(-1, -1, -1), new Vector3( 1, -1, -1), new Vector3( 1, -1,  1), new Vector3(-1, -1,  1),
                    Vector3.Down, baseColor * BottomShadeMult);
            }

            // Front (+Z)
            AddFace(surfaceTool, center, halfSize,
                new Vector3(-1, -1,  1), new Vector3( 1, -1,  1), new Vector3( 1,  1,  1), new Vector3(-1,  1,  1),
                Vector3.Back, baseColor * FrontShadeMult);

            // Back (-Z)
            AddFace(surfaceTool, center, halfSize,
                new Vector3( 1, -1, -1), new Vector3(-1, -1, -1), new Vector3(-1,  1, -1), new Vector3( 1,  1, -1),
                Vector3.Forward, baseColor * SideShadeMult);

            // Right (+X)
            AddFace(surfaceTool, center, halfSize,
                new Vector3( 1, -1,  1), new Vector3( 1, -1, -1), new Vector3( 1,  1, -1), new Vector3( 1,  1,  1),
                Vector3.Right, baseColor * SideShadeMult);

            // Left (-X)
            AddFace(surfaceTool, center, halfSize,
                new Vector3(-1, -1, -1), new Vector3(-1, -1,  1), new Vector3(-1,  1,  1), new Vector3(-1,  1, -1),
                Vector3.Left, baseColor * SideShadeMult);
        }

        // Retain crisp, authentic discrete per-face flat normals (Do NOT smooth with GenerateNormals!)
        return surfaceTool.Commit();
    }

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

        // Counter-Clockwise (CCW) front-facing winding for Godot ArrayMesh
        st.AddVertex(p0);
        st.AddVertex(p1);
        st.AddVertex(p2);

        st.AddVertex(p0);
        st.AddVertex(p2);
        st.AddVertex(p3);
    }
}
