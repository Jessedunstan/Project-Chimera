using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureAmberAlembicVisualRoot()
    {
        if (_amberAlembicRoot == null)
        {
            _amberAlembicRoot = new Node3D { Name = "AmberFumeAlembicsRoot" };
            AddChild(_amberAlembicRoot);
        }

        _amberHearthPlinthMesh ??= BuildAmberHearthPlinthArrayMesh();
        _amberGlassRetortMesh ??= BuildAmberGlassRetortArrayMesh();
        _amberCopperCoilMesh ??= BuildCopperSerpentineCoilArrayMesh();
        _amberPressureSealMesh ??= BuildPressureSealCapArrayMesh();
        _amberPhialMesh ??= BuildTincturePhialArrayMesh();
        _amberVaporPlumeMesh ??= BuildAmberVaporPlumeArrayMesh();
    }

    private void EnsureAmberAlembicVisual(int idx)
    {
        if (_amberAlembicRoots[idx] != null) return;

        var alembicRoot = new Node3D { Name = $"AmberFumeAlembic_{idx}" };
        _amberAlembicRoot!.AddChild(alembicRoot);

        ShaderMaterial hearthMat = CreateAmberHearthStoneMaterial();
        _amberHearthMaterials[idx] = hearthMat;

        var hearth = new MeshInstance3D
        {
            Name = "HearthStonePlinth",
            Mesh = _amberHearthPlinthMesh,
            MaterialOverride = hearthMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        alembicRoot.AddChild(hearth);

        ShaderMaterial retortMat = CreateAmberGlassRetortMaterial();
        _amberRetortMaterials[idx] = retortMat;

        var retort = new MeshInstance3D
        {
            Name = "AmberGlassRetort",
            Mesh = _amberGlassRetortMesh,
            MaterialOverride = retortMat,
            Position = new GVector3(0.0f, 0.52f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        alembicRoot.AddChild(retort);

        ShaderMaterial coilMat = CreateCopperSerpentineMaterial();
        _amberCoilMaterials[idx] = coilMat;

        var coil = new MeshInstance3D
        {
            Name = "CopperSerpentineCondenser",
            Mesh = _amberCopperCoilMesh,
            MaterialOverride = coilMat,
            Position = new GVector3(0.66f, 0.44f, 0.06f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        alembicRoot.AddChild(coil);

        ShaderMaterial sealMat = CreatePressureSealMaterial();
        _amberSealMaterials[idx] = sealMat;

        var sealCap = new MeshInstance3D
        {
            Name = "AlembicPressureSealCap",
            Mesh = _amberPressureSealMesh,
            MaterialOverride = sealMat,
            Position = new GVector3(0.0f, 1.98f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        alembicRoot.AddChild(sealCap);

        ShaderMaterial phialMat = CreateTincturePhialMaterial();
        _amberPhialMaterials[idx] = phialMat;

        for (int p = 0; p < 3; p++)
        {
            float px = 0.58f + (p * 0.20f);
            var phial = new MeshInstance3D
            {
                Name = $"SporeTincturePhial_{p}",
                Mesh = _amberPhialMesh,
                MaterialOverride = phialMat,
                Position = new GVector3(px, 0.28f, 0.46f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            alembicRoot.AddChild(phial);
            _amberPhialMeshes[idx, p] = phial;
        }

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 3.25f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.82f, 0.44f)
        };
        alembicRoot.AddChild(label);

        _amberAlembicRoots[idx] = alembicRoot;
        _amberHearthMeshes[idx] = hearth;
        _amberRetortMeshes[idx] = retort;
        _amberCoilMeshes[idx] = coil;
        _amberSealMeshes[idx] = sealCap;
        _amberAlembicLabels[idx] = label;
    }

    private void EnsureAmberPlumeVisual(int plumeIdx)
    {
        if (_amberPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateAmberVaporPlumeMaterial();
        _amberPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"AmberVaporPlume_{plumeIdx}",
            Mesh = _amberVaporPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _amberAlembicRoot!.AddChild(plumeMesh);
        _amberPlumeMeshes[plumeIdx] = plumeMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateAmberHearthStoneMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_hearth_heat01 = 0.45;
                    uniform float u_relief01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float hearth_stone_h(vec3 p) {
                        float course = floor(p.y * 5.5);
                        float stagger = mod(course, 2.0) * 0.5;
                        float fx = fract((p.x + p.z) * 2.2 + stagger);
                        float fy = fract(p.y * 5.5);
                        float mortar = smoothstep(0.0, 0.09, fx) * smoothstep(1.0, 0.91, fx) *
                                       smoothstep(0.0, 0.11, fy) * smoothstep(1.0, 0.89, fy);
                        float chisel = 0.20 * sin(p.x * 46.0) * cos(p.y * 42.0) * sin(p.z * 48.0);
                        float grain = 0.12 * cos(p.x * 96.0 + p.z * 84.0);
                        return (mortar * 0.65) + chisel + grain;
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
                        float h0 = hearth_stone_h(v_local_pos);
                        float hx = hearth_stone_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = hearth_stone_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.4));

                        // Hue-shifted basalt-to-warm-sandstone hearth ramp
                        vec3 deep_basalt = vec3(0.11, 0.12, 0.17);
                        vec3 warm_hearth = vec3(0.38, 0.31, 0.27);
                        vec3 relief_soot = vec3(0.18, 0.14, 0.15);
                        vec3 stone_col = mix(deep_basalt, warm_hearth, smoothstep(0.15, 0.86, h0));
                        stone_col = mix(stone_col, relief_soot, smoothstep(0.45, 0.95, -v_local_pos.z) * 0.45);

                        ALBEDO = stone_col;
                        ROUGHNESS = mix(0.90, 0.62, smoothstep(0.25, 0.9, h0));
                        SPECULAR = 0.38;

                        float firemouth = smoothstep(0.46, 0.18, v_local_pos.y) * smoothstep(0.25, 0.65, v_local_pos.z);
                        float relief_flue = smoothstep(-0.35, -0.78, v_local_pos.z) * u_relief01;
                        float flicker = 0.86 + 0.14 * sin(u_sim_time * 5.8 + v_local_pos.x * 6.0);
                        EMISSION = vec3(0.98, 0.42, 0.08) * clamp(firemouth + relief_flue, 0.0, 1.0) *
                                   (0.28 + 0.92 * u_hearth_heat01) * flicker;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAmberGlassRetortMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_boil01 = 0.45;
                    uniform float u_heat01 = 0.50;
                    uniform float u_resin_fill01 = 0.65;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float amber_glass_h(vec3 p) {
                        float blown_wave = 0.30 * sin(p.y * 18.0 + sin(p.x * 12.0)) * cos(p.z * 14.0);
                        float boil_ripple = 0.24 * sin(p.y * 32.0 - u_sim_time * 7.5 + p.x * 18.0) * (0.2 + 0.8 * u_boil01);
                        float seed_bubble = 0.12 * sin(p.x * 72.0) * cos(p.y * 68.0) * sin(p.z * 72.0);
                        return blown_wave + boil_ripple + seed_bubble;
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
                        float h0 = amber_glass_h(v_local_pos);
                        float hx = amber_glass_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = amber_glass_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        // Hue-shifted translucent amber-glass ramp: deep plum-amber -> glowing honey gold -> sunlit topaz
                        float resin_line = 0.15 + (0.72 * u_resin_fill01) + (0.04 * sin(u_sim_time * 6.5 + v_local_pos.x * 12.0) * u_boil01);
                        float inside_resin = 1.0 - smoothstep(resin_line - 0.06, resin_line + 0.06, v_local_pos.y);
                        float fresnel = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 2.2);

                        vec3 glass_plum_shadow = vec3(0.24, 0.10, 0.08);
                        vec3 honey_amber = vec3(0.88, 0.46, 0.09);
                        vec3 topaz_rim = vec3(1.00, 0.80, 0.34);

                        vec3 glass_col = mix(glass_plum_shadow, honey_amber, smoothstep(-0.2, 0.65, h0) * 0.75 + 0.25);
                        glass_col = mix(glass_col, topaz_rim, fresnel * 0.70);
                        vec3 boiling_resin = mix(vec3(0.76, 0.28, 0.05), vec3(1.00, 0.72, 0.18), 0.5 + 0.5 * sin(v_local_pos.y * 24.0 - u_sim_time * 8.0));

                        ALBEDO = mix(glass_col, boiling_resin, inside_resin * 0.78);
                        ROUGHNESS = mix(0.14, 0.28, inside_resin * 0.4);
                        SPECULAR = 0.94;

                        float fume_swirl = 0.5 + 0.5 * sin(v_local_pos.y * 16.0 - u_sim_time * 5.2 + v_local_pos.x * 9.0);
                        EMISSION = mix(vec3(0.95, 0.42, 0.08), topaz_rim, fresnel * 0.5 + fume_swirl * 0.3) *
                                   ((inside_resin * (0.45 + 0.95 * u_boil01)) + (fresnel * 0.42 * u_heat01));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCopperSerpentineMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_verdigris01 = 0.12;
                    uniform float u_coil_flow01 = 0.75;
                    uniform float u_coil_heat01 = 0.25;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float copper_coil_h(vec3 p, vec2 uv) {
                        float hammer = 0.28 * sin(p.x * 64.0 + cos(p.z * 58.0)) * cos(p.y * 52.0);
                        float seam = 0.35 * (0.5 + 0.5 * sin(uv.x * 36.0));
                        float patina_pit = 0.22 * sin(p.x * 28.0 + p.y * 24.0) * cos(p.z * 31.0);
                        return hammer + seam + patina_pit;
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
                        float h0 = copper_coil_h(v_local_pos, v_uv);
                        float hx = copper_coil_h(v_local_pos + vec3(0.004, 0.0, 0.0), v_uv + vec2(0.004, 0.0));
                        float hy = copper_coil_h(v_local_pos + vec3(0.0, 0.004, 0.0), v_uv + vec2(0.0, 0.004));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.1)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.1));

                        // Hue-shifted shadow-plum copper -> rose burnished copper -> verdigris turquoise patina
                        vec3 copper_shadow = vec3(0.28, 0.12, 0.11);
                        vec3 rose_copper = vec3(0.84, 0.44, 0.25);
                        vec3 verdigris = vec3(0.20, 0.64, 0.56);

                        vec3 metal_col = mix(copper_shadow, rose_copper, smoothstep(0.12, 0.88, h0));
                        float patina_mask = clamp(smoothstep(0.25, 0.78, h0) * (0.20 + 0.85 * u_verdigris01), 0.0, 0.88);
                        ALBEDO = mix(metal_col, verdigris, patina_mask);
                        ROUGHNESS = mix(0.24, 0.74, patina_mask);
                        METALLIC = mix(0.86, 0.22, patina_mask);
                        SPECULAR = 0.82;

                        float coolant_pulse = 0.5 + 0.5 * sin(v_local_pos.y * 18.0 + u_sim_time * (2.5 + 5.0 * u_coil_flow01));
                        EMISSION = mix(vec3(0.85, 0.36, 0.10) * u_coil_heat01 * 0.35,
                                       vec3(0.22, 0.78, 0.70) * u_coil_flow01 * coolant_pulse * 0.22,
                                       u_coil_flow01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreatePressureSealMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_seal_lift01 = 0.0;
                    uniform float u_pressure01 = 0.25;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float seal_brass_h(vec3 p) {
                        float rune_ring = 0.40 * (0.5 + 0.5 * sin(atan(p.z, p.x) * 10.0));
                        float wax_drip = 0.25 * sin(p.y * 34.0 + p.x * 20.0);
                        return rune_ring + wax_drip;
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
                        float h0 = seal_brass_h(v_local_pos);
                        float hx = seal_brass_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = seal_brass_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        float wax_collar = 1.0 - smoothstep(0.05, 0.14, v_local_pos.y);
                        vec3 brass = mix(vec3(0.28, 0.20, 0.09), vec3(0.86, 0.68, 0.28), smoothstep(0.2, 0.85, h0));
                        vec3 crimson_wax = vec3(0.64, 0.11, 0.14);
                        ALBEDO = mix(brass, crimson_wax, wax_collar);
                        ROUGHNESS = mix(0.28, 0.48, wax_collar);
                        METALLIC = mix(0.84, 0.05, wax_collar);
                        SPECULAR = 0.78;
                        EMISSION = vec3(1.0, 0.56, 0.16) * (u_pressure01 * 0.35 + u_seal_lift01 * 0.75);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTincturePhialMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_fill01 = 0.45;
                    uniform float u_potency01 = 0.75;
                    uniform float u_drip01 = 1.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float phial_facet_h(vec3 p) {
                        float facet = 0.35 * (0.5 + 0.5 * cos(atan(p.z, p.x) * 8.0));
                        float ripple = 0.18 * sin(p.y * 44.0 - u_sim_time * 4.0);
                        return facet + ripple;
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
                        float h0 = phial_facet_h(v_local_pos);
                        float hx = phial_facet_h(v_local_pos + vec3(0.004, 0.0, 0.0));
                        float hy = phial_facet_h(v_local_pos + vec3(0.0, 0.004, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.0));

                        float fill_height = 0.03 + (0.24 * clamp(u_fill01, 0.05, 1.0));
                        float liquid_mask = 1.0 - smoothstep(fill_height - 0.02, fill_height + 0.02, v_local_pos.y);

                        vec3 clear_glass = vec3(0.24, 0.30, 0.34);
                        vec3 spore_tincture = mix(vec3(0.84, 0.56, 0.12), vec3(0.42, 0.94, 0.62), u_potency01);
                        ALBEDO = mix(clear_glass, spore_tincture, liquid_mask * 0.85);
                        ROUGHNESS = 0.12;
                        SPECULAR = 0.92;
                        float pulse = 0.82 + 0.18 * sin(u_sim_time * 4.5);
                        EMISSION = spore_tincture * liquid_mask * (0.35 + 0.85 * u_potency01) * (0.65 + 0.35 * u_drip01) * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAmberVaporPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_fume01 = 0.45;
                    uniform float u_spore01 = 0.40;
                    uniform float u_relief01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float vapor_wisp_h(vec3 p, vec2 uv) {
                        float helix = 0.46 * (0.5 + 0.5 * sin(uv.y * 20.0 - u_sim_time * 5.2 + sin(uv.x * 18.85)));
                        float curl = 0.30 * cos(p.x * 11.0 + u_sim_time * 2.6) * sin(p.z * 11.0 - u_sim_time * 2.4);
                        return helix + curl;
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
                        float h0 = vapor_wisp_h(v_local_pos, v_uv);
                        float hx = vapor_wisp_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = vapor_wisp_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.0));

                        vec3 amber_vapor = mix(vec3(0.56, 0.30, 0.09), vec3(0.98, 0.72, 0.28), smoothstep(0.2, 0.85, h0));
                        vec3 spore_mist = mix(vec3(0.26, 0.58, 0.48), vec3(0.64, 0.96, 0.74), smoothstep(0.2, 0.85, h0));
                        ALBEDO = mix(amber_vapor, spore_mist, clamp(u_spore01 * 0.85, 0.0, 0.78));
                        ROUGHNESS = 0.56;
                        SPECULAR = 0.48;
                        float base_glow = smoothstep(0.75, 0.05, v_uv.y);
                        EMISSION = ALBEDO * (0.25 + 0.65 * u_fume01 + 0.45 * u_relief01) * base_glow;
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildAmberHearthPlinthArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal hearth-stone pedestal + firemouth cradle + side serpentine basin + rear relief flue
        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 0.26f, r0: 0.92f, r1: 0.84f, facets: 8, capTop: true);
        AddAmberOctagonalFrustumCw(st, y0: 0.26f, y1: 0.54f, r0: 0.74f, r1: 0.66f, facets: 8, capTop: true);

        // Front ember grate surround
        AddAmberAlembicCwBox(st, new GVector3(-0.30f, 0.08f, 0.52f), new GVector3(0.30f, 0.48f, 0.80f));
        // Right-side drip collection shelf for copper serpentine & tincture phials
        AddAmberAlembicCwBox(st, new GVector3(0.38f, 0.0f, -0.26f), new GVector3(1.10f, 0.28f, 0.64f));
        // Rear hearth overheating relief bypass stack
        AddAmberAlembicCwBox(st, new GVector3(-0.22f, 0.24f, -0.82f), new GVector3(0.22f, 1.38f, -0.44f));

        return st.Commit();
    }

    private static ArrayMesh BuildAmberGlassRetortArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted alchemical alembic glass belly -> shoulder -> tall vapor neck
        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 0.24f, r0: 0.34f, r1: 0.54f, facets: 10, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.24f, y1: 0.62f, r0: 0.54f, r1: 0.48f, facets: 10, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.62f, y1: 0.96f, r0: 0.48f, r1: 0.21f, facets: 10, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.96f, y1: 1.46f, r0: 0.21f, r1: 0.17f, facets: 10, capTop: true);

        // Angled swan-neck vapor bridge reaching over to the copper serpentine condenser coil
        AddSweptCopperTubeSegmentCw(
            st,
            new GVector3(0.14f, 1.28f, 0.02f),
            new GVector3(0.66f, 1.18f, 0.06f),
            radius: 0.065f,
            radialSides: 8);

        return st.Commit();
    }

    private static ArrayMesh BuildCopperSerpentineCoilArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Central cold-water copper standpipe
        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 1.26f, r0: 0.075f, r1: 0.068f, facets: 8, capTop: true);

        // True 3D helical copper serpentine condenser tube (4.5 turns descending from top vapor inlet to drip spout)
        const int totalSteps = 72;
        const float turns = 4.5f;
        const float helixRadius = 0.21f;
        const float tubeRadius = 0.042f;
        const float yTop = 1.16f;
        const float yBottom = 0.16f;

        GVector3 prevPt = EvaluateHelixPoint(0, totalSteps, turns, helixRadius, yTop, yBottom);
        for (int s = 1; s <= totalSteps; s++)
        {
            GVector3 nextPt = EvaluateHelixPoint(s, totalSteps, turns, helixRadius, yTop, yBottom);
            AddSweptCopperTubeSegmentCw(st, prevPt, nextPt, tubeRadius, radialSides: 6);
            prevPt = nextPt;
        }

        // Bottom distillate drip spout aimed over the spore-tincture phials
        AddSweptCopperTubeSegmentCw(
            st,
            prevPt,
            new GVector3(0.02f, -0.02f, 0.36f),
            radius: 0.030f,
            radialSides: 6);

        return st.Commit();
    }

    private static ArrayMesh BuildPressureSealCapArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Crimson wax gasket collar + flared brass dome + weighted pressure counterweight finial
        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 0.10f, r0: 0.22f, r1: 0.20f, facets: 10, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.10f, y1: 0.26f, r0: 0.20f, r1: 0.12f, facets: 10, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.26f, y1: 0.38f, r0: 0.07f, r1: 0.09f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildTincturePhialArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted apothecary spore-tincture phial
        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 0.20f, r0: 0.065f, r1: 0.072f, facets: 8, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.20f, y1: 0.28f, r0: 0.072f, r1: 0.034f, facets: 8, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.28f, y1: 0.34f, r0: 0.034f, r1: 0.044f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildAmberVaporPlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        AddAmberOctagonalFrustumCw(st, y0: 0.0f, y1: 0.35f, r0: 0.36f, r1: 0.78f, facets: 8, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.35f, y1: 0.78f, r0: 0.78f, r1: 1.00f, facets: 8, capTop: false);
        AddAmberOctagonalFrustumCw(st, y0: 0.78f, y1: 1.00f, r0: 1.00f, r1: 0.32f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static GVector3 EvaluateHelixPoint(
        int step,
        int totalSteps,
        float turns,
        float radius,
        float yTop,
        float yBottom)
    {
        float t = step / (float)totalSteps;
        float angle = t * turns * MathF.Tau;
        float y = yTop + ((yBottom - yTop) * t);
        return new GVector3(MathF.Cos(angle) * radius, y, MathF.Sin(angle) * radius);
    }

    private static void AddSweptCopperTubeSegmentCw(
        SurfaceTool st,
        GVector3 p0,
        GVector3 p1,
        float radius,
        int radialSides)
    {
        GVector3 axis = p1 - p0;
        float len = axis.Length();
        if (len < 1e-4f) return;

        GVector3 forward = axis / len;
        GVector3 upRef = MathF.Abs(forward.Y) < 0.90f ? GVector3.Up : GVector3.Right;
        GVector3 sideA = upRef.Cross(forward).Normalized();
        GVector3 sideB = forward.Cross(sideA).Normalized();

        for (int i = 0; i < radialSides; i++)
        {
            float u0 = i / (float)radialSides;
            float u1 = (i + 1) / (float)radialSides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            GVector3 r0 = (sideA * MathF.Cos(a0) + sideB * MathF.Sin(a0)) * radius;
            GVector3 r1 = (sideA * MathF.Cos(a1) + sideB * MathF.Sin(a1)) * radius;
            GVector3 outward = (sideA * MathF.Cos(mid) + sideB * MathF.Sin(mid)).Normalized();

            AddAmberAlembicCwQuad(
                st,
                p0 + r0, new GVector2(u0, 0.0f),
                p0 + r1, new GVector2(u1, 0.0f),
                p1 + r1, new GVector2(u1, 1.0f),
                p1 + r0, new GVector2(u0, 1.0f),
                outward);
        }
    }

    private static void AddAmberOctagonalFrustumCw(
        SurfaceTool st,
        float y0,
        float y1,
        float r0,
        float r1,
        int facets,
        bool capTop)
    {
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
            float slopeY = (r0 - r1) / MathF.Max(0.05f, y1 - y0);
            var outward = new GVector3(MathF.Cos(mid), slopeY, MathF.Sin(mid)).Normalized();

            AddAmberAlembicCwQuad(
                st,
                v0, new GVector2(u0, y0),
                v1, new GVector2(u1, y0),
                v2, new GVector2(u1, y1),
                v3, new GVector2(u0, y1),
                outward);

            if (capTop)
            {
                var topCenter = new GVector3(0.0f, y1, 0.0f);
                AddAmberAlembicCwTriangle(
                    st,
                    topCenter, new GVector2(0.5f, 0.5f),
                    v3, new GVector2(u0, 1.0f),
                    v2, new GVector2(u1, 1.0f),
                    GVector3.Up);
            }
        }
    }

    private static void AddAmberAlembicCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddAmberAlembicCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddAmberAlembicCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddAmberAlembicCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddAmberAlembicCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddAmberAlembicCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddAmberAlembicCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddAmberAlembicCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddAmberAlembicCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddAmberAlembicCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddAmberAlembicCwTriangle(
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
