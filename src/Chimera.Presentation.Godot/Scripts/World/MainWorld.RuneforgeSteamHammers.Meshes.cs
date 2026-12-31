using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureRuneforgeHammerVisualRoot()
    {
        if (_runeforgeHammerRoot == null)
        {
            _runeforgeHammerRoot = new Node3D { Name = "RuneforgeSteamHammersRoot" };
            AddChild(_runeforgeHammerRoot);
        }

        _runeforgeHeatWaveShader ??= ResourceLoader.Load<Shader>("res://Shaders/heat_wave_distortion.gdshader");
        _hammerFrameAnvilMesh ??= BuildSteamHammerFrameAndAnvilArrayMesh();
        _hammerBoilerCylinderMesh ??= BuildBoilerRuneCylinderArrayMesh();
        _hammerDropTupMesh ??= BuildDropTupRamArrayMesh();
        _hammerIngotMesh ??= BuildForgeIngotArrayMesh();
        _hammerShockHaloMesh ??= BuildAnvilShockHaloArrayMesh(radius: 1.15f, thickness: 0.048f, segments: 20);
        _hammerSteamPlumeMesh ??= BuildForgeSteamPlumeArrayMesh();
        _hammerSlagChipMesh ??= BuildSlagScaleChipArrayMesh();
        _hammerHeatShimmerShellMesh ??= BuildForgeHeatShimmerShellArrayMesh();
    }

    private void EnsureRuneforgeHammerVisual(int idx)
    {
        if (_hammerRoots[idx] != null) return;

        var root = new Node3D { Name = $"RuneforgeSteamHammer_{idx}" };
        _runeforgeHammerRoot!.AddChild(root);

        ShaderMaterial frameMat = CreateForgedIronFrameMaterial();
        ShaderMaterial boilerMat = CreateBoilerRuneCopperMaterial();
        ShaderMaterial ingotMat = CreateGlowingIngotMaterial();
        ShaderMaterial haloMat = CreateAnvilShockHaloMaterial();

        _hammerFrameMaterials[idx] = frameMat;
        _hammerBoilerMaterials[idx] = boilerMat;
        _hammerIngotMaterials[idx] = ingotMat;
        _hammerHaloMaterials[idx] = haloMat;

        var frameMesh = new MeshInstance3D
        {
            Name = "CastIronArchAndAnvil",
            Mesh = _hammerFrameAnvilMesh,
            MaterialOverride = frameMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(frameMesh);

        var boilerMesh = new MeshInstance3D
        {
            Name = "BoilerRuneSteamCylinder",
            Mesh = _hammerBoilerCylinderMesh,
            MaterialOverride = boilerMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(boilerMesh);

        var tupMesh = new MeshInstance3D
        {
            Name = "DropTupPistonRam",
            Mesh = _hammerDropTupMesh,
            MaterialOverride = frameMat,
            Position = new GVector3(0.0f, 1.35f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(tupMesh);

        var ingotMesh = new MeshInstance3D
        {
            Name = "ForgingGlowingIngot",
            Mesh = _hammerIngotMesh,
            MaterialOverride = ingotMat,
            Position = new GVector3(0.0f, 1.01f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(ingotMesh);

        var haloMesh = new MeshInstance3D
        {
            Name = "AnvilShockRingHalo",
            Mesh = _hammerShockHaloMesh,
            MaterialOverride = haloMat,
            Position = new GVector3(0.0f, 0.96f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            Visible = false
        };
        root.AddChild(haloMesh);

        if (_runeforgeHeatWaveShader != null)
        {
            var heatMat = new ShaderMaterial { Shader = _runeforgeHeatWaveShader };
            _hammerHeatWaveMaterials[idx] = heatMat;
            var heatMesh = new MeshInstance3D
            {
                Name = "AnvilHeatWaveConvectionShell",
                Mesh = _hammerHeatShimmerShellMesh,
                MaterialOverride = heatMat,
                Position = new GVector3(0.0f, 0.95f, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            root.AddChild(heatMesh);
            _hammerHeatWaveMeshes[idx] = heatMesh;
        }

        var ingotLight = new OmniLight3D
        {
            Name = "GlowingIngotOmniLight",
            Position = new GVector3(0.0f, 1.35f, 0.25f),
            LightColor = new GColor(1.00f, 0.56f, 0.20f),
            LightEnergy = 0.0f,
            OmniRange = 7.5f,
            OmniAttenuation = 1.4f,
            ShadowEnabled = false,
            Visible = false
        };
        root.AddChild(ingotLight);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.35f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.80f, 0.48f)
        };
        root.AddChild(label);

        _hammerRoots[idx] = root;
        _hammerFrameMeshes[idx] = frameMesh;
        _hammerBoilerMeshes[idx] = boilerMesh;
        _hammerTupMeshes[idx] = tupMesh;
        _hammerIngotMeshes[idx] = ingotMesh;
        _hammerHaloMeshes[idx] = haloMesh;
        _hammerIngotLights[idx] = ingotLight;
        _hammerLabels[idx] = label;
    }

    private void EnsureRuneforgePlumeVisual(int plumeIdx)
    {
        if (_hammerPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateForgeSteamPlumeMaterial();
        _hammerPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"RuneforgeSteamPlume_{plumeIdx}",
            Mesh = _hammerSteamPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _runeforgeHammerRoot!.AddChild(plumeMesh);
        _hammerPlumeMeshes[plumeIdx] = plumeMesh;
    }

    private void EnsureRuneforgeSlagVisual(int slagIdx)
    {
        if (_hammerSlagMeshes[slagIdx] != null) return;

        ShaderMaterial slagMat = CreateSlagScaleChipMaterial();
        _hammerSlagMaterials[slagIdx] = slagMat;

        var slagMesh = new MeshInstance3D
        {
            Name = $"QuenchedSlagScaleChip_{slagIdx}",
            Mesh = _hammerSlagChipMesh,
            MaterialOverride = slagMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _runeforgeHammerRoot!.AddChild(slagMesh);
        _hammerSlagMeshes[slagIdx] = slagMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue Ramps)
    // =========================================================================

    private static ShaderMaterial CreateForgedIronFrameMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_anvil_ring01 = 0.0;
                    uniform float u_quench01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float forged_iron_h(vec3 p, vec2 uv) {
                        float hammer_peen = 0.34 * sin(p.x * 36.0 + cos(p.z * 32.0) * 1.4) * cos(p.y * 30.0);
                        float seam_ridge = exp(-abs(fract(p.y * 1.4) - 0.5) * 18.0) * 0.28;
                        float rivet = exp(-length(fract(uv * 4.0) - vec2(0.5)) * 12.0) * 0.32;
                        return hammer_peen + seam_ridge + rivet;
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
                        float h0 = forged_iron_h(v_local_pos, v_uv);
                        float hx = forged_iron_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = forged_iron_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 soot_slate = vec3(0.08, 0.085, 0.11);
                        vec3 burnished_iron = vec3(0.36, 0.37, 0.43);
                        float m = smoothstep(-0.32, 0.68, h0);
                        vec3 col = mix(soot_slate, burnished_iron, m);
                        col = mix(col, vec3(0.32, 0.44, 0.56), u_quench01 * 0.25);

                        ALBEDO = col;
                        METALLIC = 0.82;
                        ROUGHNESS = mix(0.58, 0.24, m) - (0.10 * u_quench01);
                        SPECULAR = 0.72;
                        float ring_wave = 0.5 + 0.5 * sin(v_local_pos.y * 12.0 - u_sim_time * 16.0);
                        EMISSION = vec3(0.95, 0.54, 0.18) * (u_anvil_ring01 * (0.28 + 0.72 * ring_wave) * 0.65);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBoilerRuneCopperMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_pressure01 = 0.4;
                    uniform float u_boiler_heat01 = 0.5;
                    uniform float u_valve01 = 0.8;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float boiler_copper_h(vec3 p, vec2 uv) {
                        float stave_flute = 0.36 * sin(atan(p.z, p.x) * 12.0);
                        float hoop_band = exp(-abs(fract(p.y * 1.65) - 0.5) * 16.0) * 0.38;
                        float rune_groove = 0.22 * cos(uv.x * 37.699 + sin(uv.y * 12.566));
                        return stave_flute + hoop_band + rune_groove;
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
                        float h0 = boiler_copper_h(v_local_pos, v_uv);
                        float hx = boiler_copper_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = boiler_copper_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 verdigris_umber = vec3(0.16, 0.14, 0.11);
                        vec3 forged_bronze = vec3(0.76, 0.44, 0.20);
                        float m = smoothstep(-0.30, 0.72, h0);
                        ALBEDO = mix(verdigris_umber, forged_bronze, m);
                        METALLIC = 0.86;
                        ROUGHNESS = mix(0.46, 0.20, m);

                        float rune_belt = exp(-abs(fract(v_local_pos.y * 1.65) - 0.5) * 16.0);
                        float throb = 0.75 + 0.25 * sin(u_sim_time * (3.5 + 4.0 * u_pressure01));
                        vec3 rune_col = mix(vec3(1.00, 0.36, 0.08), vec3(1.00, 0.78, 0.28), u_pressure01);
                        EMISSION = rune_col * rune_belt * (0.25 + 1.45 * max(u_boiler_heat01, u_pressure01)) * throb * (0.45 + 0.55 * u_valve01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateGlowingIngotMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_ingot_heat01 = 0.8;
                    uniform float u_scale_crust01 = 0.4;
                    uniform float u_quench01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float ingot_scale_h(vec3 p) {
                        float flake = 0.42 * sin(p.x * 42.0) * cos(p.z * 38.0) + 0.24 * sin(p.y * 56.0);
                        float crack = 0.34 * cos((p.x + p.z) * 24.0 + sin(p.x * 16.0));
                        return flake + crack;
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = ingot_scale_h(v_local_pos);
                        float hx = ingot_scale_h(v_local_pos + vec3(0.004, 0.0, 0.0));
                        float hy = ingot_scale_h(v_local_pos + vec3(0.0, 0.004, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.4));

                        vec3 dark_scale = vec3(0.11, 0.10, 0.13);
                        vec3 cherry_red = vec3(0.92, 0.20, 0.04);
                        vec3 orange_gold = vec3(1.00, 0.62, 0.16);
                        vec3 white_hot = vec3(1.00, 0.94, 0.68);
                        vec3 glow_col = mix(cherry_red, orange_gold, smoothstep(0.15, 0.65, u_ingot_heat01));
                        glow_col = mix(glow_col, white_hot, smoothstep(0.65, 1.0, u_ingot_heat01));

                        float crack_gap = 1.0 - smoothstep(-0.15, 0.45, h0);
                        float crust_mask = clamp(u_scale_crust01 * (1.0 - crack_gap * 0.75), 0.0, 0.82);
                        ALBEDO = mix(glow_col * 0.65, dark_scale, crust_mask);
                        METALLIC = 0.74;
                        ROUGHNESS = mix(0.28, 0.72, crust_mask);
                        float pulse = 0.90 + 0.10 * sin(u_sim_time * 9.0);
                        EMISSION = glow_col * pow(u_ingot_heat01, 1.15) * (1.0 - crust_mask * 0.62) * 2.15 * pulse * (1.0 - u_quench01 * 0.35);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateForgeSteamPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_steam01 = 0.75;
                    uniform float u_heat01 = 0.50;
                    uniform float u_is_quench = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float steam_billow_h(vec3 p, vec2 uv) {
                        float swirl = 0.46 * (0.5 + 0.5 * sin(uv.y * 24.0 - u_sim_time * 7.2 + sin(uv.x * 18.85)));
                        float lobe = 0.34 * cos(p.x * 14.0 + u_sim_time * 3.4) * sin(p.z * 14.0 - u_sim_time * 3.0);
                        return swirl + lobe;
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
                        float h0 = steam_billow_h(v_local_pos, v_uv);
                        float hx = steam_billow_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = steam_billow_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 exhaust_steam = mix(vec3(0.46, 0.48, 0.54), vec3(0.86, 0.88, 0.92), smoothstep(0.18, 0.85, h0));
                        vec3 quench_steam = mix(vec3(0.56, 0.72, 0.86), vec3(0.95, 0.98, 1.00), smoothstep(0.18, 0.85, h0));
                        ALBEDO = mix(exhaust_steam, quench_steam, u_is_quench) * (0.65 + 0.35 * u_steam01);
                        ROUGHNESS = 0.52;
                        SPECULAR = 0.42;
                        float base_glow = smoothstep(0.50, 0.0, v_uv.y) * u_heat01;
                        EMISSION = mix(vec3(1.0, 0.48, 0.16), vec3(0.75, 0.92, 1.0), u_is_quench) * base_glow * 0.85;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAnvilShockHaloMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_ring_amp01 = 0.5;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float shock_ripple_h(vec3 p, vec2 uv) {
                        return 0.45 * sin(uv.x * 25.132 - u_sim_time * 8.0) + 0.30 * cos(p.y * 28.0);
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
                        float h0 = shock_ripple_h(v_local_pos, v_uv);
                        float hx = shock_ripple_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = shock_ripple_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 amber_ring = vec3(1.00, 0.68, 0.22);
                        ALBEDO = amber_ring;
                        ROUGHNESS = 0.18;
                        EMISSION = amber_ring * (0.45 + 1.55 * u_ring_amp01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateSlagScaleChipMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_slag_heat01 = 0.4;
                    uniform float u_quenched = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float slag_flake_h(vec3 p) {
                        return 0.45 * sin(p.x * 24.0) * cos(p.z * 24.0) + 0.25 * sin(p.y * 30.0);
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = slag_flake_h(v_local_pos);
                        float hx = slag_flake_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = slag_flake_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.5)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.5));

                        vec3 iron_oxide = mix(vec3(0.10, 0.09, 0.12), vec3(0.24, 0.25, 0.30), smoothstep(-0.3, 0.6, h0));
                        ALBEDO = mix(iron_oxide, vec3(0.20, 0.28, 0.38), u_quenched * 0.40);
                        METALLIC = 0.55;
                        ROUGHNESS = 0.48;
                        EMISSION = vec3(1.0, 0.42, 0.08) * u_slag_heat01 * 1.35;
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-Wound Procedural ArrayMesh Builders (Law IV)
    // =========================================================================

    private static ArrayMesh BuildSteamHammerFrameAndAnvilArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal basalt/iron plinth
        AddRuneforgeCwOctagonalPrism(st, GVector3.Zero, 1.05f, 0.96f, 0.34f);
        // Heavy anvil block & tapered dwarven anvil horn
        AddRuneforgeCwBox(st, new GVector3(-0.46f, 0.34f, -0.34f), new GVector3(0.46f, 0.96f, 0.34f));
        AddRuneforgeCwBox(st, new GVector3(0.46f, 0.66f, -0.16f), new GVector3(0.84f, 0.90f, 0.16f));
        // Recessed side quench trough on front-right edge
        AddRuneforgeCwBox(st, new GVector3(0.32f, 0.34f, 0.36f), new GVector3(0.88f, 0.62f, 0.78f));
        // Twin A-frame uprights & overhead steam-cylinder crosshead beam
        AddRuneforgeCwBox(st, new GVector3(-0.78f, 0.34f, -0.20f), new GVector3(-0.54f, 2.98f, 0.20f));
        AddRuneforgeCwBox(st, new GVector3(0.54f, 0.34f, -0.20f), new GVector3(0.78f, 2.98f, 0.20f));
        AddRuneforgeCwBox(st, new GVector3(-0.88f, 2.74f, -0.30f), new GVector3(0.88f, 3.12f, 0.30f));

        return st.Commit();
    }

    private static ArrayMesh BuildBoilerRuneCylinderArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Overhead steam piston cylinder + rear-left pressurized boiler-rune drum + exhaust stack
        AddRuneforgeCwOctagonalPrism(st, new GVector3(0.0f, 2.48f, 0.0f), 0.34f, 0.34f, 1.12f);
        AddRuneforgeCwOctagonalPrism(st, new GVector3(-0.82f, 0.34f, -0.38f), 0.44f, 0.40f, 2.38f);
        // Steam feed manifold bridging boiler drum to overhead cylinder
        AddRuneforgeCwBox(st, new GVector3(-0.74f, 2.52f, -0.44f), new GVector3(-0.14f, 2.76f, 0.08f));
        // Subterranean forge-exhaust stack pipe on rear-right
        AddRuneforgeCwOctagonalPrism(st, new GVector3(0.72f, 2.25f, -0.22f), 0.14f, 0.12f, 0.85f);

        return st.Commit();
    }

    private static ArrayMesh BuildDropTupRamArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Piston shaft rising up into overhead cylinder + heavy chamfered drop-tup ram head
        AddRuneforgeCwOctagonalPrism(st, new GVector3(0.0f, 0.36f, 0.0f), 0.11f, 0.11f, 1.55f);
        AddRuneforgeCwOctagonalPrism(st, new GVector3(0.0f, -0.16f, 0.0f), 0.34f, 0.28f, 0.56f);
        AddRuneforgeCwBox(st, new GVector3(-0.28f, -0.18f, -0.24f), new GVector3(0.28f, 0.14f, 0.24f));

        return st.Commit();
    }

    private static ArrayMesh BuildForgeIngotArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Tapered dwarven forge ingot bar resting on anvil die
        AddRuneforgeCwBox(st, new GVector3(-0.26f, -0.05f, -0.12f), new GVector3(0.26f, 0.09f, 0.12f));
        AddRuneforgeCwBox(st, new GVector3(-0.22f, 0.09f, -0.09f), new GVector3(0.22f, 0.14f, 0.09f));

        return st.Commit();
    }

    private static ArrayMesh BuildAnvilShockHaloArrayMesh(float radius, float thickness, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int ringSides = 6;
        for (int s = 0; s < segments; s++)
        {
            float u0 = s / (float)segments;
            float u1 = (s + 1) / (float)segments;
            float theta0 = u0 * MathF.Tau;
            float theta1 = u1 * MathF.Tau;

            var c0 = new GVector3(MathF.Cos(theta0) * radius, 0.0f, MathF.Sin(theta0) * radius);
            var c1 = new GVector3(MathF.Cos(theta1) * radius, 0.0f, MathF.Sin(theta1) * radius);
            var r0 = new GVector3(MathF.Cos(theta0), 0.0f, MathF.Sin(theta0));
            var r1 = new GVector3(MathF.Cos(theta1), 0.0f, MathF.Sin(theta1));

            for (int k = 0; k < ringSides; k++)
            {
                float v0Frac = k / (float)ringSides;
                float v1Frac = (k + 1) / (float)ringSides;
                float phi0 = v0Frac * MathF.Tau;
                float phi1 = v1Frac * MathF.Tau;

                GVector3 n0a = (r0 * MathF.Cos(phi0)) + (GVector3.Up * MathF.Sin(phi0));
                GVector3 n0b = (r0 * MathF.Cos(phi1)) + (GVector3.Up * MathF.Sin(phi1));
                GVector3 n1a = (r1 * MathF.Cos(phi0)) + (GVector3.Up * MathF.Sin(phi0));
                GVector3 n1b = (r1 * MathF.Cos(phi1)) + (GVector3.Up * MathF.Sin(phi1));

                AddRuneforgeCwQuad(
                    st,
                    c0 + (n0a * thickness), new GVector2(u0, v0Frac),
                    c1 + (n1a * thickness), new GVector2(u1, v0Frac),
                    c1 + (n1b * thickness), new GVector2(u1, v1Frac),
                    c0 + (n0b * thickness), new GVector2(u0, v1Frac),
                    (n0a + n0b + n1a + n1b).Normalized());
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildForgeSteamPlumeArrayMesh()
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

            var b0 = new GVector3(MathF.Cos(a0) * 0.55f, 0.0f, MathF.Sin(a0) * 0.55f);
            var b1 = new GVector3(MathF.Cos(a1) * 0.55f, 0.0f, MathF.Sin(a1) * 0.55f);
            var t1 = new GVector3(MathF.Cos(a1) * 1.15f, 1.0f, MathF.Sin(a1) * 1.15f);
            var t0 = new GVector3(MathF.Cos(a0) * 1.15f, 1.0f, MathF.Sin(a0) * 1.15f);
            var outward = new GVector3(MathF.Cos(mid), 0.12f, MathF.Sin(mid)).Normalized();

            AddRuneforgeCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddRuneforgeCwTriangle(st, new GVector3(0.0f, 1.08f, 0.0f), new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSlagScaleChipArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        AddRuneforgeCwBox(st, new GVector3(-0.5f, -0.35f, -0.4f), new GVector3(0.5f, 0.35f, 0.4f));
        return st.Commit();
    }

    private static ArrayMesh BuildForgeHeatShimmerShellArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 10;
        const float h = 2.4f;
        const float r0 = 0.72f;
        const float r1 = 1.18f;
        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p00 = new GVector3(MathF.Cos(a0) * r0, 0.0f, MathF.Sin(a0) * r0);
            var p10 = new GVector3(MathF.Cos(a1) * r0, 0.0f, MathF.Sin(a1) * r0);
            var p11 = new GVector3(MathF.Cos(a1) * r1, h, MathF.Sin(a1) * r1);
            var p01 = new GVector3(MathF.Cos(a0) * r1, h, MathF.Sin(a0) * r1);
            var outward = new GVector3(MathF.Cos(mid), 0.10f, MathF.Sin(mid)).Normalized();

            AddRuneforgeCwQuad(st, p00, new GVector2(u0, 0.0f), p10, new GVector2(u1, 0.0f), p11, new GVector2(u1, 1.0f), p01, new GVector2(u0, 1.0f), outward);
        }

        return st.Commit();
    }

    private static void AddRuneforgeCwOctagonalPrism(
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

            AddRuneforgeCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddRuneforgeCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddRuneforgeCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddRuneforgeCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddRuneforgeCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddRuneforgeCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddRuneforgeCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddRuneforgeCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddRuneforgeCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddRuneforgeCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddRuneforgeCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddRuneforgeCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddRuneforgeCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddRuneforgeCwTriangle(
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
