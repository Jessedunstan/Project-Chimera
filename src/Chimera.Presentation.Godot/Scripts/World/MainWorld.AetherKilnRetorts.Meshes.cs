using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureAetherKilnVisualRoot()
    {
        if (_aetherKilnRoot == null)
        {
            _aetherKilnRoot = new Node3D { Name = "AetherKilnRetortsRoot" };
            AddChild(_aetherKilnRoot);
        }

        _kilnHeatWaveShader ??= ResourceLoader.Load<Shader>("res://Shaders/heat_wave_distortion.gdshader");
        _kilnDomeMesh ??= BuildAetherKilnClayDomeArrayMesh();
        _kilnBellowsMesh ??= BuildRunicBellowsArrayMesh();
        _kilnCrucibleMesh ??= BuildQuartzRetortCrucibleArrayMesh();
        _kilnEmberglowFlueMesh ??= BuildEmberglowFlueAndSpoutArrayMesh();
        _kilnPlumeMesh ??= BuildKilnConvectionPlumeArrayMesh();
        _kilnSlagStreamMesh ??= BuildVitrifiedSlagStreamArrayMesh();
        _kilnAnnealWaveMesh ??= BuildAnnealShockWaveRingArrayMesh(radius: 1.0f, thickness: 0.045f, segments: 24);
        _kilnHeatShimmerShellMesh ??= BuildKilnHeatShimmerShellArrayMesh();
    }

    private void EnsureAetherKilnVisual(int idx)
    {
        if (_kilnNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"AetherKilnRetort_{idx}" };
        _aetherKilnRoot!.AddChild(root);

        ShaderMaterial domeMat = CreateRefractoryClayBrickMaterial();
        ShaderMaterial bellowsMat = CreateRunicBellowsBronzeMaterial();
        ShaderMaterial crucibleMat = CreateMoltenQuartzCrucibleMaterial();
        ShaderMaterial flueMat = CreateEmberglowFlueMaterial();

        _kilnDomeMaterials[idx] = domeMat;
        _kilnBellowsMaterials[idx] = bellowsMat;
        _kilnCrucibleMaterials[idx] = crucibleMat;
        _kilnFlueMaterials[idx] = flueMat;

        var domeMesh = new MeshInstance3D
        {
            Name = "RefractoryClayBrickDome",
            Mesh = _kilnDomeMesh,
            MaterialOverride = domeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(domeMesh);

        var leftBellows = new MeshInstance3D
        {
            Name = "LeftRunicBellows",
            Mesh = _kilnBellowsMesh,
            MaterialOverride = bellowsMat,
            Position = new GVector3(-1.05f, 0.56f, -0.26f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(leftBellows);

        var rightBellows = new MeshInstance3D
        {
            Name = "RightRunicBellows",
            Mesh = _kilnBellowsMesh,
            MaterialOverride = bellowsMat,
            Position = new GVector3(-1.05f, 0.56f, 0.26f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(rightBellows);

        var crucibleMesh = new MeshInstance3D
        {
            Name = "MoltenQuartzRetortCrucible",
            Mesh = _kilnCrucibleMesh,
            MaterialOverride = crucibleMat,
            Position = new GVector3(0.0f, 1.12f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(crucibleMesh);

        var flueMesh = new MeshInstance3D
        {
            Name = "EmberglowDraftFlueAndSpout",
            Mesh = _kilnEmberglowFlueMesh,
            MaterialOverride = flueMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(flueMesh);

        if (_kilnHeatWaveShader != null)
        {
            var heatMat = new ShaderMaterial { Shader = _kilnHeatWaveShader };
            _kilnHeatWaveMaterials[idx] = heatMat;
            var heatMesh = new MeshInstance3D
            {
                Name = "KilnConvectionHeatShell",
                Mesh = _kilnHeatShimmerShellMesh,
                MaterialOverride = heatMat,
                Position = new GVector3(0.0f, 0.85f, 0.0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            root.AddChild(heatMesh);
            _kilnHeatWaveMeshes[idx] = heatMesh;
        }

        var light = new OmniLight3D
        {
            Name = "KilnEmberglowOmniLight",
            Position = new GVector3(0.0f, 1.45f, 0.25f),
            LightColor = new GColor(1.00f, 0.54f, 0.18f),
            LightEnergy = 0.0f,
            OmniRange = 8.0f,
            OmniAttenuation = 1.35f,
            ShadowEnabled = false,
            Visible = false
        };
        root.AddChild(light);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.45f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.78f, 0.46f)
        };
        root.AddChild(label);

        _kilnNodeRoots[idx] = root;
        _kilnDomeMeshes[idx] = domeMesh;
        _kilnLeftBellowsMeshes[idx] = leftBellows;
        _kilnRightBellowsMeshes[idx] = rightBellows;
        _kilnCrucibleMeshes[idx] = crucibleMesh;
        _kilnFlueMeshes[idx] = flueMesh;
        _kilnLights[idx] = light;
        _kilnLabels[idx] = label;
    }

    private void EnsureAetherKilnPlumeVisual(int plumeIdx)
    {
        if (_kilnPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateKilnConvectionPlumeMaterial();
        _kilnPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"KilnConvectionPlume_{plumeIdx}",
            Mesh = _kilnPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _aetherKilnRoot!.AddChild(plumeMesh);
        _kilnPlumeMeshes[plumeIdx] = plumeMesh;
    }

    private void EnsureAetherKilnSlagVisual(int slagIdx)
    {
        if (_kilnSlagMeshes[slagIdx] != null) return;

        ShaderMaterial slagMat = CreateVitrifiedSlagStreamMaterial();
        _kilnSlagMaterials[slagIdx] = slagMat;

        var slagMesh = new MeshInstance3D
        {
            Name = $"VitrifiedSlagStream_{slagIdx}",
            Mesh = _kilnSlagStreamMesh,
            MaterialOverride = slagMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _aetherKilnRoot!.AddChild(slagMesh);
        _kilnSlagMeshes[slagIdx] = slagMesh;
    }

    private void EnsureAetherKilnAnnealWaveVisual(int waveIdx)
    {
        if (_kilnAnnealWaveMeshes[waveIdx] != null) return;

        ShaderMaterial waveMat = CreateAnnealShockWaveMaterial();
        _kilnAnnealWaveMaterials[waveIdx] = waveMat;

        var waveMesh = new MeshInstance3D
        {
            Name = $"ThermalShockAnnealWave_{waveIdx}",
            Mesh = _kilnAnnealWaveMesh,
            MaterialOverride = waveMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _aetherKilnRoot!.AddChild(waveMesh);
        _kilnAnnealWaveMeshes[waveIdx] = waveMesh;
    }

    // =========================================================================
    // Procedural Multi-Octave Bump-Mapped Shaders (Law IV cull_back + Law X)
    // =========================================================================

    private static ShaderMaterial CreateRefractoryClayBrickMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_dome_glow01 = 0.5;
                    uniform float u_thermal_stress01 = 0.1;
                    uniform float u_lining_integrity01 = 1.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float clay_brick_h(vec3 p) {
                        float course_y = p.y * 5.2;
                        float stagger = step(0.5, fract(course_y * 0.5)) * 0.5;
                        float angle_u = (atan(p.z, p.x) / 6.2831853 + 0.5) * 14.0 + stagger;
                        float mortar_v = smoothstep(0.06, 0.14, fract(course_y)) * smoothstep(0.06, 0.14, 1.0 - fract(course_y));
                        float mortar_h = smoothstep(0.05, 0.12, fract(angle_u)) * smoothstep(0.05, 0.12, 1.0 - fract(angle_u));
                        float grain = 0.14 * sin(p.x * 28.0 + p.z * 21.0) * cos(p.y * 34.0)
                                    + 0.07 * cos(p.x * 61.0 - p.z * 53.0);
                        return (mortar_v * mortar_h) * 0.72 + grain;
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
                        float h0 = clay_brick_h(v_local_pos);
                        float hx = clay_brick_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = clay_brick_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 soot_mortar = vec3(0.11, 0.09, 0.085);
                        vec3 fireclay_ochre = vec3(0.62, 0.30, 0.17);
                        vec3 scorched_terracotta = vec3(0.42, 0.19, 0.12);
                        float m = smoothstep(0.08, 0.76, h0);
                        vec3 brick_col = mix(scorched_terracotta, fireclay_ochre, m);
                        vec3 col = mix(soot_mortar, brick_col, smoothstep(0.05, 0.35, h0));

                        float crack_band = smoothstep(0.28, 0.85, u_thermal_stress01) * (1.0 - smoothstep(0.0, 0.28, abs(sin(v_local_pos.x * 9.0 + v_local_pos.y * 7.0))));
                        col = mix(col, vec3(0.16, 0.13, 0.12), (1.0 - u_lining_integrity01) * 0.45);

                        ALBEDO = col;
                        ROUGHNESS = mix(0.84, 0.56, m);
                        SPECULAR = 0.28;
                        float ember_seam = (1.0 - smoothstep(0.05, 0.38, h0)) * smoothstep(0.45, 1.85, v_local_pos.y) * smoothstep(2.2, 0.9, v_local_pos.y);
                        float pulse = 0.86 + 0.14 * sin(u_sim_time * 5.2);
                        EMISSION = vec3(1.00, 0.34, 0.07) * (ember_seam * 1.15 + crack_band * 0.85) * u_dome_glow01 * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRunicBellowsBronzeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_airflow01 = 0.5;
                    uniform float u_hero_pump01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float bellows_pleat_h(vec3 p, vec2 uv) {
                        float pleat = 0.42 * sin(p.y * 34.0 + p.x * 8.0);
                        float grain = 0.18 * sin(p.z * 44.0) * cos(p.x * 38.0);
                        float rune_rib = exp(-abs(fract(uv.x * 3.0) - 0.5) * 14.0) * 0.35;
                        return pleat + grain + rune_rib;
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
                        float h0 = bellows_pleat_h(v_local_pos, v_uv);
                        float hx = bellows_pleat_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = bellows_pleat_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 cured_hide = vec3(0.22, 0.13, 0.085);
                        vec3 runic_brass = vec3(0.74, 0.52, 0.22);
                        float m = smoothstep(-0.25, 0.65, h0);
                        ALBEDO = mix(cured_hide, runic_brass, m * 0.68);
                        METALLIC = m * 0.62;
                        ROUGHNESS = mix(0.68, 0.28, m);

                        float rune_band = exp(-abs(fract(v_uv.x * 3.0) - 0.5) * 14.0);
                        float surge = 0.65 + 0.35 * sin(u_sim_time * 7.5);
                        EMISSION = vec3(1.00, 0.58, 0.18) * rune_band * (0.20 + 0.85 * max(u_airflow01, u_hero_pump01)) * surge;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoltenQuartzCrucibleMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_crucible_glow01 = 0.7;
                    uniform float u_melt_frac01 = 0.8;
                    uniform float u_anneal01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float quartz_melt_h(vec3 p) {
                        float swirl = 0.36 * sin(p.x * 22.0 + u_sim_time * 1.9) * cos(p.z * 22.0 - u_sim_time * 1.5);
                        float ripple = 0.22 * cos(p.y * 34.0 - u_sim_time * 2.8);
                        return swirl + ripple;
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
                        float h0 = quartz_melt_h(v_local_pos);
                        float hx = quartz_melt_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = quartz_melt_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 solid_quartz = vec3(0.58, 0.66, 0.72);
                        vec3 molten_amber = vec3(1.00, 0.44, 0.10);
                        vec3 molten_white = vec3(1.00, 0.92, 0.68);
                        vec3 anneal_cyan = vec3(0.54, 0.86, 1.00);

                        vec3 hot_col = mix(molten_amber, molten_white, smoothstep(0.4, 1.0, u_crucible_glow01));
                        vec3 col = mix(solid_quartz, hot_col, u_melt_frac01);
                        col = mix(col, anneal_cyan, u_anneal01 * 0.45);

                        ALBEDO = col;
                        METALLIC = 0.18;
                        ROUGHNESS = mix(0.42, 0.12, u_melt_frac01);
                        SPECULAR = 0.88;
                        EMISSION = mix(hot_col * u_crucible_glow01 * 1.95, anneal_cyan * 1.5, u_anneal01 * 0.5);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateEmberglowFlueMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_ember01 = 0.6;
                    uniform float u_slag_tap01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float emberglow_h(vec3 p) {
                        return 0.38 * sin(p.x * 26.0 + u_sim_time * 3.0) * cos(p.z * 26.0)
                             + 0.24 * cos(p.y * 32.0 - u_sim_time * 4.5);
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
                        float h0 = emberglow_h(v_local_pos);
                        float hx = emberglow_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = emberglow_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 charcoal = vec3(0.10, 0.08, 0.07);
                        vec3 ember = vec3(1.00, 0.38, 0.08);
                        float m = smoothstep(-0.25, 0.55, h0);
                        ALBEDO = mix(charcoal, ember, m * max(u_ember01, u_slag_tap01));
                        ROUGHNESS = 0.62;
                        EMISSION = ember * (0.35 + 1.85 * max(u_ember01, u_slag_tap01)) * (0.6 + 0.4 * m);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateKilnConvectionPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_ember01 = 0.6;
                    uniform float u_heat01 = 0.5;
                    uniform float u_is_anneal = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float plume_convect_h(vec3 p, vec2 uv) {
                        float swirl = 0.45 * (0.5 + 0.5 * sin(uv.y * 22.0 - u_sim_time * 6.8 + sin(uv.x * 18.85)));
                        float lobe = 0.32 * cos(p.x * 13.0 + u_sim_time * 3.2) * sin(p.z * 13.0 - u_sim_time * 2.8);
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
                        float h0 = plume_convect_h(v_local_pos, v_uv);
                        float hx = plume_convect_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = plume_convect_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 soot_haze = mix(vec3(0.32, 0.28, 0.26), vec3(0.76, 0.72, 0.68), smoothstep(0.15, 0.85, h0));
                        vec3 anneal_mist = mix(vec3(0.55, 0.78, 0.92), vec3(0.92, 0.97, 1.00), smoothstep(0.15, 0.85, h0));
                        ALBEDO = mix(soot_haze, anneal_mist, u_is_anneal) * (0.60 + 0.40 * u_ember01);
                        ROUGHNESS = 0.56;
                        float base_glow = smoothstep(0.65, 0.0, v_uv.y) * u_heat01;
                        EMISSION = mix(vec3(1.0, 0.42, 0.10), vec3(0.62, 0.90, 1.0), u_is_anneal) * base_glow * 1.15;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateVitrifiedSlagStreamMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_slag_heat01 = 0.7;
                    uniform float u_vitrified01 = 0.2;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float slag_glass_h(vec3 p) {
                        return 0.40 * sin(p.x * 26.0) * cos(p.z * 26.0) + 0.28 * sin(p.y * 34.0);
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
                        float h0 = slag_glass_h(v_local_pos);
                        float hx = slag_glass_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = slag_glass_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 obsidian_glaze = vec3(0.08, 0.14, 0.16);
                        vec3 molten_slag = vec3(1.00, 0.45, 0.08);
                        ALBEDO = mix(molten_slag, obsidian_glaze, u_vitrified01);
                        METALLIC = 0.25;
                        ROUGHNESS = mix(0.32, 0.10, u_vitrified01);
                        SPECULAR = 0.92;
                        EMISSION = vec3(1.00, 0.40, 0.08) * u_slag_heat01 * 1.85;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAnnealShockWaveMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_amp01 = 0.6;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float anneal_ripple_h(vec3 p, vec2 uv) {
                        return 0.42 * sin(uv.x * 31.4159 - u_sim_time * 9.5) + 0.28 * cos(p.y * 28.0);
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
                        float h0 = anneal_ripple_h(v_local_pos, v_uv);
                        float hx = anneal_ripple_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = anneal_ripple_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 wave_col = mix(vec3(0.95, 0.62, 0.24), vec3(0.56, 0.88, 1.00), smoothstep(-0.3, 0.6, h0));
                        ALBEDO = wave_col;
                        ROUGHNESS = 0.16;
                        EMISSION = wave_col * (0.45 + 1.65 * u_amp01);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-Wound Procedural ArrayMesh Builders (Law IV)
    // =========================================================================

    private static ArrayMesh BuildAetherKilnClayDomeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Refractory hearth octagonal plinth
        AddKilnCwOctagonalPrism(st, GVector3.Zero, 1.22f, 1.16f, 0.36f);
        // Lower brick firebox drum
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 0.36f, 0.0f), 1.06f, 0.98f, 0.92f);
        // Corbelled beehive kiln dome shoulders
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 1.28f, 0.0f), 0.98f, 0.68f, 0.88f);
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 2.16f, 0.0f), 0.68f, 0.38f, 0.56f);
        // Tall chimney updraft stack & corbelled cap collar
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 2.72f, 0.0f), 0.36f, 0.28f, 1.48f);
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 4.10f, 0.0f), 0.38f, 0.32f, 0.14f);
        // Twin runic bellows intake manifold box on -X flank
        AddKilnCwBox(st, new GVector3(-1.12f, 0.36f, -0.44f), new GVector3(-0.78f, 0.82f, 0.44f));
        // Slag tap spout stone cheek apron on +X flank
        AddKilnCwBox(st, new GVector3(0.76f, 0.36f, -0.22f), new GVector3(1.18f, 0.72f, 0.22f));

        return st.Commit();
    }

    private static ArrayMesh BuildRunicBellowsArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Hinged bronze-and-hide runic bellows chamber + forward tuyere nozzle
        AddKilnCwBox(st, new GVector3(-0.56f, -0.14f, -0.18f), new GVector3(0.04f, 0.22f, 0.18f));
        AddKilnCwBox(st, new GVector3(-0.66f, 0.14f, -0.20f), new GVector3(0.08f, 0.26f, 0.20f));
        AddKilnCwBox(st, new GVector3(0.04f, -0.06f, -0.07f), new GVector3(0.32f, 0.08f, 0.07f));

        return st.Commit();
    }

    private static ArrayMesh BuildQuartzRetortCrucibleArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Flared quartz-glass retort crucible bowl + tapered alembic neck & condenser spout
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 0.0f, 0.0f), 0.32f, 0.44f, 0.54f);
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, 0.54f, 0.0f), 0.44f, 0.18f, 0.36f);
        AddKilnCwBox(st, new GVector3(0.10f, 0.76f, -0.09f), new GVector3(0.68f, 0.94f, 0.09f));
        AddKilnCwBox(st, new GVector3(0.56f, 0.42f, -0.08f), new GVector3(0.72f, 0.80f, 0.08f));

        return st.Commit();
    }

    private static ArrayMesh BuildEmberglowFlueAndSpoutArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Glowing firebox mouth grill on +Z face & slag tap trough lip on +X
        AddKilnCwBox(st, new GVector3(-0.34f, 0.42f, 0.84f), new GVector3(0.34f, 0.92f, 1.08f));
        AddKilnCwBox(st, new GVector3(0.84f, 0.68f, -0.10f), new GVector3(1.24f, 0.82f, 0.10f));

        return st.Commit();
    }

    private static ArrayMesh BuildKilnConvectionPlumeArrayMesh()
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

            var b0 = new GVector3(MathF.Cos(a0) * 0.45f, 0.0f, MathF.Sin(a0) * 0.45f);
            var b1 = new GVector3(MathF.Cos(a1) * 0.45f, 0.0f, MathF.Sin(a1) * 0.45f);
            var t1 = new GVector3(MathF.Cos(a1) * 1.10f, 1.0f, MathF.Sin(a1) * 1.10f);
            var t0 = new GVector3(MathF.Cos(a0) * 1.10f, 1.0f, MathF.Sin(a0) * 1.10f);
            var outward = new GVector3(MathF.Cos(mid), 0.12f, MathF.Sin(mid)).Normalized();

            AddKilnCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddKilnCwTriangle(st, new GVector3(0.0f, 1.08f, 0.0f), new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildVitrifiedSlagStreamArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        AddKilnCwOctagonalPrism(st, new GVector3(0.0f, -0.45f, 0.0f), 0.48f, 0.36f, 0.90f);
        return st.Commit();
    }

    private static ArrayMesh BuildAnnealShockWaveRingArrayMesh(float radius, float thickness, int segments)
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

                AddKilnCwQuad(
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

    private static ArrayMesh BuildKilnHeatShimmerShellArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 10;
        const float h = 2.8f;
        const float r0 = 0.85f;
        const float r1 = 1.25f;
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

            AddKilnCwQuad(st, p00, new GVector2(u0, 0.0f), p10, new GVector2(u1, 0.0f), p11, new GVector2(u1, 1.0f), p01, new GVector2(u0, 1.0f), outward);
        }

        return st.Commit();
    }

    private static void AddKilnCwOctagonalPrism(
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

            AddKilnCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddKilnCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddKilnCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddKilnCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddKilnCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddKilnCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddKilnCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddKilnCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddKilnCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddKilnCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddKilnCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddKilnCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddKilnCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddKilnCwTriangle(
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
