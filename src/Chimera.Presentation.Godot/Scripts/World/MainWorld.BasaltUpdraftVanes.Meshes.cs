using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureBasaltVaneVisualRoot()
    {
        if (_basaltVaneRoot == null)
        {
            _basaltVaneRoot = new Node3D { Name = "BasaltUpdraftVanesRoot" };
            AddChild(_basaltVaneRoot);
        }

        _vaneChimneyCowlMesh ??= BuildBasaltChimneyCowlArrayMesh();
        _vaneRotorHubMesh ??= BuildRotorSpindleAndHubArrayMesh();
        _vaneSailBladeMesh ??= BuildBasaltSailVaneBladeArrayMesh();
        _vaneFlywheelGovernorMesh ??= BuildStoneFlywheelGovernorArrayMesh();
        _vaneRuneLoomMesh ??= BuildRuneLoomAndShaftArrayMesh();
        _vaneUpdraftPlumeMesh ??= BuildChimneyUpdraftPlumeArrayMesh();
    }

    private void EnsureBasaltVaneVisual(int idx)
    {
        if (_vaneNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"BasaltUpdraftVane_{idx}" };
        _basaltVaneRoot!.AddChild(root);

        ShaderMaterial chimneyMat = CreateBasaltCowlMasonryMaterial();
        ShaderMaterial sailMat = CreateBasaltSailVaneMaterial();
        ShaderMaterial flywheelMat = CreateStoneFlywheelGovernorMaterial();
        ShaderMaterial loomMat = CreateRuneLoomShaftMaterial();

        _vaneChimneyMaterials[idx] = chimneyMat;
        _vaneSailMaterials[idx] = sailMat;
        _vaneFlywheelMaterials[idx] = flywheelMat;
        _vaneLoomMaterials[idx] = loomMat;

        var chimneyMesh = new MeshInstance3D
        {
            Name = "GeothermalChimneyCowl",
            Mesh = _vaneChimneyCowlMesh,
            MaterialOverride = chimneyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(chimneyMesh);

        var rotorPivot = new Node3D
        {
            Name = "VerticalVaneRotorPivot",
            Position = GVector3.Zero
        };
        root.AddChild(rotorPivot);

        var hubMesh = new MeshInstance3D
        {
            Name = "RotorSpindleAndHub",
            Mesh = _vaneRotorHubMesh,
            MaterialOverride = chimneyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        rotorPivot.AddChild(hubMesh);

        for (int b = 0; b < VaneSailBladeCount; b++)
        {
            float armAzimuth = b * (MathF.Tau / VaneSailBladeCount);
            var bladeMesh = new MeshInstance3D
            {
                Name = $"BasaltSailVaneBlade_{b}",
                Mesh = _vaneSailBladeMesh,
                MaterialOverride = sailMat,
                Position = new GVector3(MathF.Cos(armAzimuth) * 1.05f, 2.02f, MathF.Sin(armAzimuth) * 1.05f),
                Rotation = new GVector3(0.0f, -armAzimuth, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            rotorPivot.AddChild(bladeMesh);
            _vaneSailBladeMeshes[idx, b] = bladeMesh;
        }

        var flywheelMesh = new MeshInstance3D
        {
            Name = "StoneFlywheelGovernor",
            Mesh = _vaneFlywheelGovernorMesh,
            MaterialOverride = flywheelMat,
            Position = new GVector3(0.0f, 0.96f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(flywheelMesh);

        var loomMesh = new MeshInstance3D
        {
            Name = "RunestoneFlywheelLoom",
            Mesh = _vaneRuneLoomMesh,
            MaterialOverride = loomMat,
            Position = new GVector3(1.55f, 0.0f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(loomMesh);

        var hearthLight = new OmniLight3D
        {
            Name = "GeothermalChimneyHearthLight",
            Position = new GVector3(0.0f, 0.85f, 0.0f),
            LightColor = new GColor(1.00f, 0.54f, 0.18f),
            LightEnergy = 0.0f,
            OmniRange = 7.0f,
            OmniAttenuation = 1.45f,
            ShadowEnabled = false,
            Visible = false
        };
        root.AddChild(hearthLight);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.45f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.92f, 0.84f)
        };
        root.AddChild(label);

        _vaneNodeRoots[idx] = root;
        _vaneChimneyMeshes[idx] = chimneyMesh;
        _vaneRotorPivots[idx] = rotorPivot;
        _vaneRotorHubMeshes[idx] = hubMesh;
        _vaneFlywheelMeshes[idx] = flywheelMesh;
        _vaneLoomMeshes[idx] = loomMesh;
        _vaneHearthLights[idx] = hearthLight;
        _vaneLabels[idx] = label;
    }

    private void EnsureBasaltPlumeVisual(int plumeIdx)
    {
        if (_vanePlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateChimneyUpdraftPlumeMaterial();
        _vanePlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"BasaltChimneyDraftPlume_{plumeIdx}",
            Mesh = _vaneUpdraftPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _basaltVaneRoot!.AddChild(plumeMesh);
        _vanePlumeMeshes[plumeIdx] = plumeMesh;
    }

    // =========================================================================
    // Procedural Multi-Octave Bump-Mapped Shaders (Law IV cull_back + Law X)
    // =========================================================================

    private static ShaderMaterial CreateBasaltCowlMasonryMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_heat01 = 0.45;
                    uniform float u_cowl01 = 0.85;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float basalt_column_h(vec3 p, vec2 uv) {
                        float hex_flute = 0.36 * sin(atan(p.z, p.x) * 8.0 + p.y * 0.6);
                        float chiseled = 0.28 * sin(p.x * 19.0 + cos(p.z * 17.0)) * cos(p.y * 14.0);
                        float mortar = exp(-abs(fract(p.y * 1.8) - 0.5) * 14.0) * 0.30;
                        float micro_grain = 0.14 * sin(uv.x * 48.0) * cos(uv.y * 44.0);
                        return hex_flute + chiseled - mortar + micro_grain;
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
                        float h0 = basalt_column_h(v_local_pos, v_uv);
                        float hx = basalt_column_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = basalt_column_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 deep_basalt = vec3(0.08, 0.09, 0.11);
                        vec3 volcanic_ash = vec3(0.29, 0.31, 0.36);
                        float m = smoothstep(-0.38, 0.64, h0);
                        ALBEDO = mix(deep_basalt, volcanic_ash, m);
                        METALLIC = 0.14;
                        ROUGHNESS = mix(0.84, 0.46, m);
                        SPECULAR = 0.42;

                        float throat_mask = smoothstep(1.15, 0.20, length(v_local_pos.xz)) * smoothstep(1.4, 0.15, v_local_pos.y);
                        float shimmer = 0.85 + 0.15 * sin(u_sim_time * 6.5 + v_local_pos.y * 4.0);
                        EMISSION = vec3(1.00, 0.40, 0.10) * throat_mask * u_heat01 * (0.35 + 0.65 * u_cowl01) * 1.45 * shimmer;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltSailVaneMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_feather01 = 0.0;
                    uniform float u_updraft01 = 0.4;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float sail_weave_h(vec3 p, vec2 uv) {
                        float warp = 0.28 * sin(uv.x * 54.0);
                        float weft = 0.28 * sin(uv.y * 54.0);
                        float billow = 0.38 * sin(uv.y * 9.42 + u_sim_time * (2.5 + 5.0 * u_updraft01)) * (0.25 + 0.75 * u_updraft01);
                        float rib = exp(-abs(fract(uv.y * 3.0) - 0.5) * 18.0) * 0.34;
                        return warp + weft + billow + rib;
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
                        float h0 = sail_weave_h(v_local_pos, v_uv);
                        float hx = sail_weave_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = sail_weave_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 frame_basalt = vec3(0.14, 0.14, 0.17);
                        vec3 woven_linen = vec3(0.74, 0.64, 0.48);
                        float edge_frame = step(0.12, abs(v_local_pos.x)) + step(0.68, abs(v_local_pos.y));
                        float is_frame = clamp(edge_frame, 0.0, 1.0);
                        float m = smoothstep(-0.35, 0.65, h0);
                        vec3 sail_col = mix(vec3(0.46, 0.39, 0.29), woven_linen, m);
                        ALBEDO = mix(sail_col, frame_basalt, is_frame * 0.72);
                        METALLIC = is_frame * 0.35;
                        ROUGHNESS = mix(0.76, 0.54, m);

                        float rune_trim = exp(-abs(v_uv.x - 0.5) * 14.0);
                        EMISSION = vec3(0.95, 0.64, 0.22) * rune_trim * (0.12 + 0.85 * u_feather01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateStoneFlywheelGovernorMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_brake01 = 0.0;
                    uniform float u_brake_heat01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float flywheel_stone_h(vec3 p, vec2 uv) {
                        float radial_chisel = 0.34 * sin(atan(p.z, p.x) * 16.0);
                        float rune_band = exp(-abs(length(p.xz) - 0.62) * 20.0) * 0.38;
                        float granite_pock = 0.22 * sin(p.x * 32.0) * cos(p.z * 32.0);
                        return radial_chisel + rune_band + granite_pock;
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
                        float h0 = flywheel_stone_h(v_local_pos, v_uv);
                        float hx = flywheel_stone_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = flywheel_stone_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 dark_granite = vec3(0.14, 0.15, 0.18);
                        vec3 polished_stone = vec3(0.46, 0.48, 0.52);
                        vec3 bronze_ring = vec3(0.76, 0.48, 0.20);
                        float m = smoothstep(-0.32, 0.65, h0);
                        float band = exp(-abs(length(v_local_pos.xz) - 0.62) * 20.0);
                        ALBEDO = mix(mix(dark_granite, polished_stone, m), bronze_ring, band * 0.78);
                        METALLIC = mix(0.18, 0.84, band);
                        ROUGHNESS = mix(0.62, 0.28, m);

                        float rim_glow = smoothstep(0.65, 0.86, length(v_local_pos.xz));
                        float brake_glow = max(u_brake01 * 0.45, u_brake_heat01);
                        EMISSION = vec3(1.00, 0.34, 0.08) * rim_glow * brake_glow * 1.65;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRuneLoomShaftMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_weave01 = 0.0;
                    uniform float u_grade_idx = 3.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float loom_timber_h(vec3 p, vec2 uv) {
                        float wood_grain = 0.32 * sin(p.y * 26.0 + sin(p.z * 14.0) * 1.8);
                        float warp_thread = 0.36 * sin(p.z * 64.0) * step(0.45, p.y);
                        float shaft_flute = 0.24 * cos(p.x * 28.0);
                        return wood_grain + warp_thread + shaft_flute;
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
                        float h0 = loom_timber_h(v_local_pos, v_uv);
                        float hx = loom_timber_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = loom_timber_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 bog_oak = vec3(0.16, 0.11, 0.08);
                        vec3 oiled_ash = vec3(0.44, 0.32, 0.20);
                        float m = smoothstep(-0.30, 0.65, h0);
                        vec3 warp_tint = u_grade_idx > 4.5
                            ? vec3(0.62, 0.88, 1.00)
                            : (u_grade_idx > 2.5 ? vec3(0.95, 0.72, 0.28) : vec3(0.76, 0.74, 0.68));
                        float cloth_zone = smoothstep(0.62, 1.15, v_local_pos.y) * smoothstep(0.55, 0.10, abs(v_local_pos.x));
                        ALBEDO = mix(mix(bog_oak, oiled_ash, m), warp_tint, cloth_zone * 0.78);
                        METALLIC = u_grade_idx > 4.5 ? 0.52 * cloth_zone : 0.18;
                        ROUGHNESS = mix(0.68, 0.36, m);

                        float pulse = 0.75 + 0.25 * sin(u_sim_time * 6.0);
                        EMISSION = warp_tint * cloth_zone * u_weave01 * 0.95 * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateChimneyUpdraftPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_draft01 = 0.75;
                    uniform float u_heat01 = 0.50;
                    uniform float u_is_surge = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float updraft_swirl_h(vec3 p, vec2 uv) {
                        float spiral = 0.44 * sin(uv.y * 20.0 - u_sim_time * 6.5 + atan(p.z, p.x) * 3.0);
                        float puff = 0.30 * cos(p.x * 12.0 + u_sim_time * 2.8) * sin(p.z * 12.0 - u_sim_time * 2.4);
                        return spiral + puff;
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
                        float h0 = updraft_swirl_h(v_local_pos, v_uv);
                        float hx = updraft_swirl_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = updraft_swirl_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 ash_vapor = mix(vec3(0.38, 0.40, 0.44), vec3(0.76, 0.78, 0.82), smoothstep(-0.2, 0.75, h0));
                        vec3 ember_vapor = mix(vec3(0.68, 0.38, 0.22), vec3(0.95, 0.74, 0.44), smoothstep(-0.2, 0.75, h0));
                        ALBEDO = mix(ash_vapor, ember_vapor, u_is_surge * 0.65) * (0.65 + 0.35 * u_draft01);
                        ROUGHNESS = 0.54;
                        float base_ember = smoothstep(0.55, 0.0, v_uv.y) * u_heat01;
                        EMISSION = vec3(1.00, 0.46, 0.14) * base_ember * (0.65 + 0.65 * u_is_surge);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-Wound Procedural ArrayMesh Builders (Law IV)
    // =========================================================================

    private static ArrayMesh BuildBasaltChimneyCowlArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal basalt chimney plinth & updraft throat collar
        AddBasaltVaneCwOctagonalPrism(st, GVector3.Zero, 1.12f, 1.02f, 0.48f);
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 0.48f, 0.0f), 0.96f, 0.82f, 0.44f);
        // 4 basalt buttress ribs & upper cowl ring shroud at Y=3.35m
        AddBasaltVaneCwBox(st, new GVector3(-1.22f, 0.0f, -0.14f), new GVector3(-0.96f, 3.45f, 0.14f));
        AddBasaltVaneCwBox(st, new GVector3(0.96f, 0.0f, -0.14f), new GVector3(1.22f, 3.45f, 0.14f));
        AddBasaltVaneCwBox(st, new GVector3(-0.14f, 0.0f, -1.22f), new GVector3(0.14f, 3.45f, -0.96f));
        AddBasaltVaneCwBox(st, new GVector3(-0.14f, 0.0f, 0.96f), new GVector3(0.14f, 3.45f, 1.22f));
        // Overhead basalt shroud crown & cowl cap
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 3.25f, 0.0f), 1.38f, 1.04f, 0.34f);

        return st.Commit();
    }

    private static ArrayMesh BuildRotorSpindleAndHubArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Central vertical basalt-bound spindle axle (Y=0.92m .. 3.35m)
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 0.92f, 0.0f), 0.15f, 0.13f, 2.45f);
        // Upper & lower spider hubs + 6 radial arms
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 1.32f, 0.0f), 0.28f, 0.28f, 0.14f);
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 2.66f, 0.0f), 0.28f, 0.28f, 0.14f);

        for (int b = 0; b < VaneSailBladeCount; b++)
        {
            float angle = b * (MathF.Tau / VaneSailBladeCount);
            float cx = MathF.Cos(angle);
            float cz = MathF.Sin(angle);
            GVector3 minL = new GVector3(MathF.Min(0.0f, cx * 1.06f) - 0.04f, 1.36f, MathF.Min(0.0f, cz * 1.06f) - 0.04f);
            GVector3 maxL = new GVector3(MathF.Max(0.0f, cx * 1.06f) + 0.04f, 1.44f, MathF.Max(0.0f, cz * 1.06f) + 0.04f);
            AddBasaltVaneCwBox(st, minL, maxL);

            GVector3 minU = new GVector3(minL.X, 2.68f, minL.Z);
            GVector3 maxU = new GVector3(maxL.X, 2.76f, maxL.Z);
            AddBasaltVaneCwBox(st, minU, maxU);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildBasaltSailVaneBladeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Basalt-framed vertical curved sail vane centered at local (0,0,0), height 1.44m, width 0.54m
        AddBasaltVaneCwBox(st, new GVector3(-0.04f, -0.72f, -0.26f), new GVector3(0.04f, 0.72f, 0.26f));
        // Outer basalt reinforcement spar + cambered wind scoop lip
        AddBasaltVaneCwBox(st, new GVector3(0.04f, -0.70f, 0.16f), new GVector3(0.14f, 0.70f, 0.28f));

        return st.Commit();
    }

    private static ArrayMesh BuildStoneFlywheelGovernorArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Thick carved octagonal basalt flywheel disc
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 0.0f, 0.0f), 0.86f, 0.86f, 0.22f);
        // Twin centrifugal flyball governor weights on upper collar
        AddBasaltVaneCwOctagonalPrism(st, new GVector3(0.0f, 0.22f, 0.0f), 0.26f, 0.22f, 0.18f);
        AddBasaltVaneCwBox(st, new GVector3(-0.68f, 0.04f, -0.10f), new GVector3(-0.46f, 0.28f, 0.10f));
        AddBasaltVaneCwBox(st, new GVector3(0.46f, 0.04f, -0.10f), new GVector3(0.68f, 0.28f, 0.10f));

        return st.Commit();
    }

    private static ArrayMesh BuildRuneLoomAndShaftArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Horizontal bevel-coupled shaft bridging from center (x=-1.55) to loom wheel (x=-0.35)
        AddBasaltVaneCwBox(st, new GVector3(-1.45f, 0.96f, -0.06f), new GVector3(-0.30f, 1.08f, 0.06f));
        // Dwarven rune-loom stone plinth & twin bog-oak uprights
        AddBasaltVaneCwBox(st, new GVector3(-0.48f, 0.0f, -0.58f), new GVector3(0.48f, 0.24f, 0.58f));
        AddBasaltVaneCwBox(st, new GVector3(-0.44f, 0.24f, -0.52f), new GVector3(-0.28f, 1.62f, -0.36f));
        AddBasaltVaneCwBox(st, new GVector3(-0.44f, 0.24f, 0.36f), new GVector3(-0.28f, 1.62f, 0.52f));
        AddBasaltVaneCwBox(st, new GVector3(0.28f, 0.24f, -0.52f), new GVector3(0.44f, 1.62f, -0.36f));
        AddBasaltVaneCwBox(st, new GVector3(0.28f, 0.24f, 0.36f), new GVector3(0.44f, 1.62f, 0.52f));
        // Top beam, warp roller, and woven cloth sheet
        AddBasaltVaneCwBox(st, new GVector3(-0.46f, 1.50f, -0.54f), new GVector3(0.46f, 1.68f, 0.54f));
        AddBasaltVaneCwBox(st, new GVector3(-0.18f, 0.58f, -0.38f), new GVector3(0.18f, 1.48f, 0.38f));

        return st.Commit();
    }

    private static ArrayMesh BuildChimneyUpdraftPlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 10;
        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(MathF.Cos(a0) * 0.58f, 0.0f, MathF.Sin(a0) * 0.58f);
            var b1 = new GVector3(MathF.Cos(a1) * 0.58f, 0.0f, MathF.Sin(a1) * 0.58f);
            var t1 = new GVector3(MathF.Cos(a1) * 1.12f, 1.0f, MathF.Sin(a1) * 1.12f);
            var t0 = new GVector3(MathF.Cos(a0) * 1.12f, 1.0f, MathF.Sin(a0) * 1.12f);
            var outward = new GVector3(MathF.Cos(mid), 0.14f, MathF.Sin(mid)).Normalized();

            AddBasaltVaneCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddBasaltVaneCwTriangle(st, new GVector3(0.0f, 1.06f, 0.0f), new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static void AddBasaltVaneCwOctagonalPrism(
        SurfaceTool st,
        GVector3 baseCenter,
        float bottomRadius,
        float topRadius,
        float height)
    {
        const int sides = 8;
        float y0 = baseCenter.Y;
        float y1 = baseCenter.Y + height;
        var topCenter = new GVector3(baseCenter.X, y1, baseCenter.Z);
        var botCenter = new GVector3(baseCenter.X, y0, baseCenter.Z);

        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * bottomRadius), y0, baseCenter.Z + (MathF.Sin(a0) * bottomRadius));
            var b1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * bottomRadius), y0, baseCenter.Z + (MathF.Sin(a1) * bottomRadius));
            var t1 = new GVector3(baseCenter.X + (MathF.Cos(a1) * topRadius), y1, baseCenter.Z + (MathF.Sin(a1) * topRadius));
            var t0 = new GVector3(baseCenter.X + (MathF.Cos(a0) * topRadius), y1, baseCenter.Z + (MathF.Sin(a0) * topRadius));
            var outward = new GVector3(MathF.Cos(mid), 0.12f, MathF.Sin(mid)).Normalized();

            AddBasaltVaneCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddBasaltVaneCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddBasaltVaneCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddBasaltVaneCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddBasaltVaneCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddBasaltVaneCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddBasaltVaneCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddBasaltVaneCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddBasaltVaneCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddBasaltVaneCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddBasaltVaneCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddBasaltVaneCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddBasaltVaneCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddBasaltVaneCwTriangle(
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
