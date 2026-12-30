using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureBasaltOrganVisualRoot()
    {
        if (_basaltOrganRoot == null)
        {
            _basaltOrganRoot = new Node3D { Name = "BasaltBellowsOrgansRoot" };
            AddChild(_basaltOrganRoot);
        }

        _basaltWindchestMesh ??= BuildBasaltWindchestArrayMesh(width: 2.35f, height: 0.92f, depth: 1.08f);
        _basaltBellowsMesh ??= BuildPleatedBellowsArrayMesh(width: 0.68f, height: 0.64f, depth: 0.82f, pleats: 5);
        _basaltReedPipeMesh ??= BuildBasaltReedPipeArrayMesh(baseRadius: 0.145f, facets: 6);
        _basaltChorusArcMesh ??= BuildBasaltChorusArcArrayMesh(segments: 8);
    }

    private void EnsureBasaltOrganVisual(int idx)
    {
        if (_basaltOrganRoots[idx] != null) return;

        var organRoot = new Node3D { Name = $"BasaltBellowsOrgan_{idx}" };
        _basaltOrganRoot!.AddChild(organRoot);

        ShaderMaterial chestMat = CreateBasaltWindchestMaterial();
        _basaltWindchestMaterials[idx] = chestMat;

        var windchest = new MeshInstance3D
        {
            Name = "BasaltWindchest",
            Mesh = _basaltWindchestMesh,
            MaterialOverride = chestMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        organRoot.AddChild(windchest);

        ShaderMaterial bellowsMat = CreateBasaltBellowsMaterial();
        _basaltBellowsMaterials[idx] = bellowsMat;

        var leftBellows = new MeshInstance3D
        {
            Name = "LeftPleatedBellows",
            Mesh = _basaltBellowsMesh,
            MaterialOverride = bellowsMat,
            Position = new GVector3(-1.48f, 0.12f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        organRoot.AddChild(leftBellows);

        var rightBellows = new MeshInstance3D
        {
            Name = "RightPleatedBellows",
            Mesh = _basaltBellowsMesh,
            MaterialOverride = bellowsMat,
            Position = new GVector3(1.48f, 0.12f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        organRoot.AddChild(rightBellows);

        ShaderMaterial pipeMat = CreateBasaltReedPipeMaterial();
        _basaltPipeMaterials[idx] = pipeMat;

        for (int p = 0; p < BasaltBellowsOrganEngine.PipesPerOrgan; p++)
        {
            float offsetX = (p - 3) * 0.30f;
            float offsetZ = (p % 2 == 0) ? -0.10f : 0.10f;
            var pipe = new MeshInstance3D
            {
                Name = $"BasaltReedPipe_{p}",
                Mesh = _basaltReedPipeMesh,
                MaterialOverride = pipeMat,
                Position = new GVector3(offsetX, 0.90f, offsetZ),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            organRoot.AddChild(pipe);
            _basaltPipeMeshes[idx, p] = pipe;
        }

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.15f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.78f, 0.46f)
        };
        organRoot.AddChild(label);

        _basaltOrganRoots[idx] = organRoot;
        _basaltWindchestMeshes[idx] = windchest;
        _basaltLeftBellowsMeshes[idx] = leftBellows;
        _basaltRightBellowsMeshes[idx] = rightBellows;
        _basaltOrganLabels[idx] = label;
    }

    private void EnsureBasaltChorusLinkVisual(int linkIdx)
    {
        if (_basaltChorusLinkMeshes[linkIdx] != null) return;

        ShaderMaterial arcMat = CreateBasaltChorusArcMaterial();
        _basaltChorusMaterials[linkIdx] = arcMat;

        var arcMesh = new MeshInstance3D
        {
            Name = $"BasaltSignalChorusLink_{linkIdx}",
            Mesh = _basaltChorusArcMesh,
            MaterialOverride = arcMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _basaltOrganRoot!.AddChild(arcMesh);

        _basaltChorusLinkMeshes[linkIdx] = arcMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateBasaltWindchestMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_magma_heat01 = 0.35;
                    uniform float u_pressure01 = 0.45;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float basalt_chest_h(vec3 p, vec2 uv) {
                        float columnar = 0.44 * (0.5 + 0.5 * sin(p.x * 16.0 + cos(p.z * 14.0) * 1.2));
                        float chisel_flute = 0.30 * cos(p.y * 22.0 + sin(uv.x * 18.85));
                        float stone_grain = 0.18 * sin(p.x * 78.0) * cos(p.y * 74.0) * sin(p.z * 82.0);
                        float rune_seam = exp(-abs(fract(p.y * 2.2) - 0.5) * 18.0) * (0.5 + 0.5 * sin(p.x * 26.0));
                        return columnar + chisel_flute + stone_grain + rune_seam * 0.25;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = basalt_chest_h(v_local_pos, v_uv);
                        float hx = basalt_chest_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = basalt_chest_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.5)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.5));

                        // Hue-shifted basalt ramp: cool indigo-charcoal shadow -> warm iron-ash crest
                        vec3 shadow_basalt = vec3(0.07, 0.06, 0.09);
                        vec3 crest_basalt = vec3(0.25, 0.23, 0.27);
                        vec3 bronze_trim = vec3(0.56, 0.36, 0.16);
                        float trim_band = smoothstep(0.76, 0.94, fract(v_local_pos.y * 2.2));
                        vec3 base_col = mix(shadow_basalt, crest_basalt, smoothstep(0.18, 0.92, h0));
                        ALBEDO = mix(base_col, bronze_trim, trim_band * 0.65);
                        ROUGHNESS = mix(0.78, 0.34, trim_band);
                        METALLIC = trim_band * 0.55;
                        SPECULAR = 0.58;

                        float intake_glow = smoothstep(0.45, 0.02, v_local_pos.y);
                        float ember_flicker = 0.80 + 0.20 * sin(u_sim_time * 4.5 + v_local_pos.x * 6.0);
                        vec3 magma_ember = vec3(1.0, 0.34, 0.08);
                        EMISSION = magma_ember * intake_glow * (0.18 + 1.35 * u_magma_heat01) * (0.7 + 0.3 * u_pressure01) * ember_flicker;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltBellowsMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_compression01 = 0.5;
                    uniform float u_heat01 = 0.35;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float bellows_hide_h(vec3 p, vec2 uv) {
                        float fold_rib = 0.48 * (0.5 + 0.5 * cos(p.y * 38.0));
                        float leather_pore = 0.24 * sin(uv.x * 68.0) * cos(uv.y * 64.0);
                        float stitch_seam = 0.20 * sin(p.x * 46.0 + p.z * 42.0);
                        return fold_rib + leather_pore + stitch_seam;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = bellows_hide_h(v_local_pos, v_uv);
                        float hx = bellows_hide_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = bellows_hide_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        // Hue-shifted wyrmhide & bronze-ribbed ramp
                        vec3 deep_hide = vec3(0.14, 0.08, 0.07);
                        vec3 warm_leather = vec3(0.40, 0.22, 0.14);
                        vec3 iron_rib = vec3(0.32, 0.28, 0.26);
                        float rib_mask = smoothstep(0.68, 0.92, h0);
                        vec3 hide_col = mix(deep_hide, warm_leather, smoothstep(0.15, 0.80, h0) * (0.75 + 0.25 * u_compression01));
                        ALBEDO = mix(hide_col, iron_rib, rib_mask * 0.45);
                        ROUGHNESS = mix(0.84, 0.42, rib_mask);
                        SPECULAR = 0.44;
                        EMISSION = vec3(0.75, 0.24, 0.05) * u_heat01 * 0.16;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltReedPipeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_reed_amp01 = 0.45;
                    uniform float u_heat01 = 0.35;
                    uniform vec4 u_chord_tint : source_color = vec4(0.96, 0.60, 0.24, 1.0);
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float basalt_pipe_h(vec3 p, vec2 uv) {
                        float flute = 0.42 * (0.5 + 0.5 * cos(uv.x * 37.699));
                        float hammered = 0.28 * sin(p.y * 42.0 + cos(uv.x * 24.0) * 1.4);
                        float micro_pit = 0.16 * sin(p.x * 96.0) * cos(p.y * 88.0) * sin(p.z * 92.0);
                        return flute + hammered + micro_pit;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = basalt_pipe_h(v_local_pos, v_uv);
                        float hx = basalt_pipe_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = basalt_pipe_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        // Lower flue: dark carved basalt; upper flared crown: hammered dwarven bronze
                        float crown_blend = smoothstep(0.68, 0.92, v_local_pos.y);
                        vec3 shadow_stone = vec3(0.08, 0.08, 0.12);
                        vec3 crest_stone = vec3(0.28, 0.27, 0.32);
                        vec3 shadow_bronze = vec3(0.32, 0.20, 0.10);
                        vec3 bright_bronze = vec3(0.84, 0.56, 0.24);
                        vec3 basalt_col = mix(shadow_stone, crest_stone, smoothstep(0.18, 0.88, h0));
                        vec3 bronze_col = mix(shadow_bronze, bright_bronze, smoothstep(0.18, 0.88, h0));
                        ALBEDO = mix(basalt_col, bronze_col, crown_blend);
                        ROUGHNESS = mix(0.64, 0.24, crown_blend);
                        METALLIC = mix(0.08, 0.78, crown_blend);
                        SPECULAR = 0.68;

                        // Labial reed mouth & crown heat-shimmer glow when sounding
                        float labial_band = exp(-abs(v_local_pos.y - 0.18) * 26.0);
                        float crown_rim = smoothstep(0.88, 1.0, v_local_pos.y);
                        float pulse = 0.76 + 0.24 * sin(u_sim_time * 9.0 + v_local_pos.y * 8.0);
                        EMISSION = u_chord_tint.rgb * (labial_band * 1.45 + crown_rim * 0.65) * (0.12 + 1.35 * u_reed_amp01) * (0.75 + 0.45 * u_heat01) * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltChorusArcMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_chorus_tint : source_color = vec4(1.0, 0.68, 0.28, 1.0);
                    uniform float u_clarity = 0.90;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float chorus_wave_h(vec3 p, vec2 uv) {
                        float standing = 0.5 + 0.5 * cos(uv.y * 31.4159);
                        float spiral = 0.28 * sin(uv.x * 25.1327 + uv.y * 18.0);
                        return standing * 0.58 + spiral;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = chorus_wave_h(v_local_pos, v_uv);
                        float hx = chorus_wave_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = chorus_wave_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 deep_ember = vec3(0.28, 0.12, 0.08);
                        vec3 bright_chord = u_chorus_tint.rgb * vec3(1.16, 1.08, 0.96);
                        float ring_pulse = 0.52 + 0.48 * sin(v_uv.y * 26.0 - u_sim_time * 5.2);
                        ALBEDO = mix(deep_ember, bright_chord, smoothstep(0.22, 0.88, h0));
                        ROUGHNESS = mix(0.42, 0.16, smoothstep(0.25, 0.9, h0));
                        SPECULAR = 0.72;
                        EMISSION = bright_chord * u_clarity * ring_pulse * smoothstep(0.26, 0.90, h0);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildBasaltWindchestArrayMesh(float width, float height, float depth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        float hd = depth * 0.5f;

        // Stepped basalt magma-intake plinth
        AddBasaltOrganCwBox(st, new GVector3(-hw * 1.12f, 0.0f, -hd * 1.16f), new GVector3(hw * 1.12f, 0.28f, hd * 1.16f));
        // Primary pressurized windchest manifold
        AddBasaltOrganCwBox(st, new GVector3(-hw, 0.28f, -hd), new GVector3(hw, height - 0.14f, hd));
        // Upper reed-foot socket deck
        AddBasaltOrganCwBox(st, new GVector3(-hw * 1.06f, height - 0.14f, -hd * 1.06f), new GVector3(hw * 1.06f, height, hd * 1.06f));

        return st.Commit();
    }

    private static ArrayMesh BuildPleatedBellowsArrayMesh(float width, float height, float depth, int pleats)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        float hd = depth * 0.5f;
        float stepY = height / Math.Max(1, pleats);

        for (int i = 0; i < pleats; i++)
        {
            float y0 = i * stepY;
            float y1 = (i + 1) * stepY;
            float expand = (i % 2 == 0) ? 1.06f : 0.88f;
            AddBasaltOrganCwBox(
                st,
                new GVector3(-hw * expand, y0, -hd * expand),
                new GVector3(hw * expand, y1, hd * expand));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildBasaltReedPipeArrayMesh(float baseRadius, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit-height (0..1) hexagonal basalt reed pipe with flared resonator bell crown
        ReadOnlySpan<float> ringY = stackalloc float[] { 0.0f, 0.16f, 0.78f, 0.90f, 1.0f };
        ReadOnlySpan<float> ringR = stackalloc float[] { baseRadius * 0.82f, baseRadius * 1.0f, baseRadius * 0.96f, baseRadius * 1.24f, baseRadius * 1.32f };

        for (int seg = 0; seg < ringY.Length - 1; seg++)
        {
            float y0 = ringY[seg];
            float y1 = ringY[seg + 1];
            float r0 = ringR[seg];
            float r1 = ringR[seg + 1];

            for (int i = 0; i < facets; i++)
            {
                float u0 = i / (float)facets;
                float u1 = (i + 1) / (float)facets;
                float a0 = u0 * MathF.Tau;
                float a1 = u1 * MathF.Tau;
                float mid = (a0 + a1) * 0.5f;

                var v0 = new GVector3(MathF.Cos(a0) * r0, y0, MathF.Sin(a0) * r0);
                var v1 = new GVector3(MathF.Cos(a1) * r0, y0, MathF.Sin(a1) * r0);
                var v2 = new GVector3(MathF.Cos(a1) * r1, y1, MathF.Sin(a1) * r1);
                var v3 = new GVector3(MathF.Cos(a0) * r1, y1, MathF.Sin(a0) * r1);
                var outward = new GVector3(MathF.Cos(mid), 0.12f, MathF.Sin(mid)).Normalized();

                AddBasaltOrganCwQuad(
                    st,
                    v0, new GVector2(u0, y0),
                    v1, new GVector2(u1, y0),
                    v2, new GVector2(u1, y1),
                    v3, new GVector2(u0, y1),
                    outward);
            }
        }

        // Top bronze acoustic rim cap (annular/solid cap)
        var topCenter = new GVector3(0.0f, 0.94f, 0.0f);
        float topR = ringR[^1];
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            var p0 = new GVector3(MathF.Cos(a0) * topR, 1.0f, MathF.Sin(a0) * topR);
            var p1 = new GVector3(MathF.Cos(a1) * topR, 1.0f, MathF.Sin(a1) * topR);
            AddBasaltOrganCwTriangle(
                st,
                topCenter, new GVector2(0.5f, 0.5f),
                p0, new GVector2(u0, 1.0f),
                p1, new GVector2(u1, 1.0f),
                GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildBasaltChorusArcArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float r0 = 0.65f + (0.35f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.65f + (0.35f * MathF.Sin(t1 * MathF.PI));

            for (int i = 0; i < sides; i++)
            {
                float u0 = i / (float)sides;
                float u1 = (i + 1) / (float)sides;
                float a0 = u0 * MathF.Tau + (MathF.PI * 0.25f);
                float a1 = u1 * MathF.Tau + (MathF.PI * 0.25f);
                float mid = (a0 + a1) * 0.5f;

                var v0 = new GVector3(MathF.Cos(a0) * r0, MathF.Sin(a0) * r0, t0);
                var v1 = new GVector3(MathF.Cos(a1) * r0, MathF.Sin(a1) * r0, t0);
                var v2 = new GVector3(MathF.Cos(a1) * r1, MathF.Sin(a1) * r1, t1);
                var v3 = new GVector3(MathF.Cos(a0) * r1, MathF.Sin(a0) * r1, t1);
                var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

                AddBasaltOrganCwQuad(
                    st,
                    v0, new GVector2(u0, t0),
                    v1, new GVector2(u1, t0),
                    v2, new GVector2(u1, t1),
                    v3, new GVector2(u0, t1),
                    outward);
            }
        }

        return st.Commit();
    }

    private static void AddBasaltOrganCwBox(SurfaceTool st, GVector3 min, GVector3 max)
    {
        var p000 = new GVector3(min.X, min.Y, min.Z);
        var p100 = new GVector3(max.X, min.Y, min.Z);
        var p110 = new GVector3(max.X, max.Y, min.Z);
        var p010 = new GVector3(min.X, max.Y, min.Z);
        var p001 = new GVector3(min.X, min.Y, max.Z);
        var p101 = new GVector3(max.X, min.Y, max.Z);
        var p111 = new GVector3(max.X, max.Y, max.Z);
        var p011 = new GVector3(min.X, max.Y, max.Z);

        var uv00 = new GVector2(0.0f, 0.0f);
        var uv10 = new GVector2(1.0f, 0.0f);
        var uv11 = new GVector2(1.0f, 1.0f);
        var uv01 = new GVector2(0.0f, 1.0f);

        AddBasaltOrganCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddBasaltOrganCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddBasaltOrganCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddBasaltOrganCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddBasaltOrganCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddBasaltOrganCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddBasaltOrganCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddBasaltOrganCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddBasaltOrganCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddBasaltOrganCwTriangle(
        SurfaceTool st,
        GVector3 a, GVector2 uva,
        GVector3 b, GVector2 uvb,
        GVector3 c, GVector2 uvc,
        GVector3 outwardNormal)
    {
        // Strict Godot CW front-face winding: (b - a).Cross(c - a).Dot(outwardNormal) < 0
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal);
        st.SetUV(uva);
        st.AddVertex(a);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvb : uvc);
        st.AddVertex(isCw ? b : c);

        st.SetNormal(outwardNormal);
        st.SetUV(isCw ? uvc : uvb);
        st.AddVertex(isCw ? c : b);
    }
}
