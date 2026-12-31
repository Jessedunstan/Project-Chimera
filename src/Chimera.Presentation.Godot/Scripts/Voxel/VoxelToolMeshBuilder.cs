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

    private static Shader? _proceduralRockBumpShader;

    public static StandardMaterial3D CreateMaterial()
    {
        return new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            Metallic = 0.15f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
    }

    /// <summary>
    /// Creates a procedural multi-octave 3D rock bump ShaderMaterial (cull_back, CW winding)
    /// with basalt/granite hue-shifted color ramps and tangent-space normal perturbation.
    /// </summary>
    public static ShaderMaterial CreateBoulderBumpShaderMaterial(Color? baseTint = null, bool useVertexColor = false)
    {
        _proceduralRockBumpShader ??= new Shader
        {
            Code = """
                shader_type spatial;
                render_mode cull_back, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;

                uniform vec4 u_base_tint : source_color = vec4(0.45, 0.44, 0.46, 1.0);
                uniform float u_use_vertex_color = 0.0;

                varying vec3 v_world_pos;
                varying vec3 v_world_n;
                varying vec4 v_vert_col;

                float hash31(vec3 p) {
                    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
                    p += dot(p, p.yxz + 33.33);
                    return fract((p.x + p.y) * p.z);
                }

                float rock_noise(vec3 p) {
                    vec3 i = floor(p);
                    vec3 f = fract(p);
                    f = f * f * (3.0 - 2.0 * f);
                    return mix(
                        mix(mix(hash31(i), hash31(i + vec3(1.0, 0.0, 0.0)), f.x),
                            mix(hash31(i + vec3(0.0, 1.0, 0.0)), hash31(i + vec3(1.0, 1.0, 0.0)), f.x), f.y),
                        mix(mix(hash31(i + vec3(0.0, 0.0, 1.0)), hash31(i + vec3(1.0, 0.0, 1.0)), f.x),
                            mix(hash31(i + vec3(0.0, 1.0, 1.0)), hash31(i + vec3(1.0, 1.0, 1.0)), f.x), f.y),
                        f.z);
                }

                // 3-octave FBM for macro rock fractures, medium clasts, and fine mineral grain
                float rock_fbm(vec3 p) {
                    float a = rock_noise(p) * 0.56;
                    float b = rock_noise(p * 2.17 + vec3(11.3, 5.7, 19.1)) * 0.29;
                    float c = rock_noise(p * 4.83 + vec3(23.7, 13.9, 7.3)) * 0.15;
                    return a + b + c;
                }

                void vertex() {
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_vert_col = COLOR;
                }

                void fragment() {
                    vec3 p = v_world_pos * 2.15;
                    vec3 wn = normalize(v_world_n);
                    vec3 ref_up = abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 t = normalize(cross(ref_up, wn));
                    vec3 b = normalize(cross(wn, t));

                    const float eps = 0.075;
                    float h0 = rock_fbm(p);
                    float ht = rock_fbm(p + t * eps);
                    float hb = rock_fbm(p + b * eps);

                    vec3 w_pert = normalize(wn + t * ((h0 - ht) * 2.35) + b * ((h0 - hb) * 2.35));
                    NORMAL = normalize((VIEW_MATRIX * vec4(w_pert, 0.0)).xyz);

                    // Hue-shifted basalt shadow crevices to granite ridge highlights
                    float strata = rock_noise(v_world_pos * vec3(1.4, 5.4, 1.4));
                    float ridge = smoothstep(0.28, 0.78, h0);
                    vec3 base_col = mix(u_base_tint.rgb, v_vert_col.rgb, step(0.5, u_use_vertex_color));
                    vec3 crevice_basalt = base_col * vec3(0.52, 0.54, 0.64);
                    vec3 ridge_granite = base_col * vec3(1.22, 1.18, 1.12);
                    vec3 rock_col = mix(crevice_basalt, ridge_granite, ridge) * (0.86 + 0.24 * strata);

                    ALBEDO = clamp(rock_col, vec3(0.02), vec3(1.0));
                    ROUGHNESS = mix(0.92, 0.72, ridge);
                    SPECULAR = 0.16;
                }
                """
        };

        var mat = new ShaderMaterial { Shader = _proceduralRockBumpShader };
        mat.SetShaderParameter("u_base_tint", baseTint ?? new Color(0.45f, 0.44f, 0.46f));
        mat.SetShaderParameter("u_use_vertex_color", useVertexColor ? 1.0f : 0.0f);
        return mat;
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
