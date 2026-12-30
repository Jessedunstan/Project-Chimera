using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureBasaltGranulatorVisualRoot()
    {
        if (_basaltGranulatorRoot == null)
        {
            _basaltGranulatorRoot = new Node3D { Name = "BasaltSlagGranulatorsRoot" };
            AddChild(_basaltGranulatorRoot);
        }

        _granulatorTroughFrameMesh ??= BuildQuenchTroughFrameArrayMesh();
        _granulatorSlagJetMesh ??= BuildSlagSluiceJetArrayMesh();
        _granulatorBronzeSieveMesh ??= BuildBronzeSieveDrumArrayMesh();
        _granulatorGritPileMesh ??= BuildGritHopperDepositArrayMesh();
        _granulatorSteamPlumeMesh ??= BuildBasaltSteamPlumeArrayMesh();
    }

    private void EnsureBasaltGranulatorVisual(int idx)
    {
        if (_granulatorNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"BasaltSlagGranulator_{idx}" };
        _basaltGranulatorRoot!.AddChild(root);

        ShaderMaterial troughMat = CreateBasaltQuenchTroughMaterial();
        _granulatorTroughMaterials[idx] = troughMat;

        var troughFrame = new MeshInstance3D
        {
            Name = "BasaltQuenchTroughFrame",
            Mesh = _granulatorTroughFrameMesh,
            MaterialOverride = troughMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(troughFrame);

        ShaderMaterial jetMat = CreateMoltenSlagJetMaterial();
        _granulatorSlagJetMaterials[idx] = jetMat;

        var slagJet = new MeshInstance3D
        {
            Name = "MoltenSlagSluiceJet",
            Mesh = _granulatorSlagJetMesh,
            MaterialOverride = jetMat,
            Position = new GVector3(-0.78f, 1.32f, -0.35f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(slagJet);

        ShaderMaterial sieveMat = CreateVerdigrisBronzeSieveMaterial();
        _granulatorSieveMaterials[idx] = sieveMat;

        var sieveDrum = new MeshInstance3D
        {
            Name = "VerdigrisBronzeSieveDrum",
            Mesh = _granulatorBronzeSieveMesh,
            MaterialOverride = sieveMat,
            Position = new GVector3(0.0f, 0.96f, 0.45f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(sieveDrum);

        ShaderMaterial gritMat = CreateObsidianGlassGritMaterial();
        _granulatorGritMaterials[idx] = gritMat;

        var gritPile = new MeshInstance3D
        {
            Name = "VolcanicGlassGritMound",
            Mesh = _granulatorGritPileMesh,
            MaterialOverride = gritMat,
            Position = new GVector3(0.86f, 0.24f, 0.42f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(gritPile);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 3.65f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(0.55f, 0.92f, 0.84f)
        };
        root.AddChild(label);

        _granulatorNodeRoots[idx] = root;
        _granulatorTroughMeshes[idx] = troughFrame;
        _granulatorSlagJetMeshes[idx] = slagJet;
        _granulatorSieveMeshes[idx] = sieveDrum;
        _granulatorGritMeshes[idx] = gritPile;
        _granulatorLabels[idx] = label;
    }

    private void EnsureBasaltSteamPlumeVisual(int plumeIdx)
    {
        if (_granulatorPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateBasaltSteamPlumeMaterial();
        _granulatorPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"BasaltSteamPlume_{plumeIdx}",
            Mesh = _granulatorSteamPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _basaltGranulatorRoot!.AddChild(plumeMesh);
        _granulatorPlumeMeshes[plumeIdx] = plumeMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateBasaltQuenchTroughMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_quench_jet01 = 0.72;
                    uniform float u_shock01 = 0.45;
                    uniform float u_clog01 = 0.05;
                    uniform float u_water_heat01 = 0.25;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float basalt_masonry_h(vec3 p) {
                        float hex_col = 0.36 * (0.5 + 0.5 * sin(p.x * 16.0 + cos(p.z * 14.0) * 1.4));
                        float chisel_strata = 0.26 * sin(p.y * 28.0 + p.x * 6.0);
                        float micro_grain = 0.16 * sin(p.x * 64.0) * cos(p.y * 58.0) * sin(p.z * 62.0);
                        float wet_ripple = 0.14 * sin(p.z * 26.0 - u_sim_time * (2.5 + 4.5 * u_quench_jet01));
                        return hex_col + chisel_strata + micro_grain + wet_ripple;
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
                        float h0 = basalt_masonry_h(v_local_pos);
                        float hx = basalt_masonry_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = basalt_masonry_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.8));

                        // Hue-shifted basalt ramp: cool indigo-slate crevice -> warm olive-charcoal ridge -> wet trough sheen
                        vec3 shadow_basalt = vec3(0.09, 0.10, 0.16);
                        vec3 ridge_basalt = vec3(0.32, 0.34, 0.30);
                        vec3 wet_trough = vec3(0.16, 0.28, 0.34);
                        vec3 clog_crust = vec3(0.24, 0.16, 0.12);

                        vec3 base_col = mix(shadow_basalt, ridge_basalt, smoothstep(0.18, 0.88, h0));
                        float trough_band = smoothstep(0.95, 0.35, abs(v_local_pos.y - 0.58)) * u_quench_jet01;
                        base_col = mix(base_col, wet_trough, trough_band * 0.65);
                        base_col = mix(base_col, clog_crust, u_clog01 * 0.72);

                        ALBEDO = base_col;
                        ROUGHNESS = mix(0.86, 0.18, trough_band * 0.85);
                        SPECULAR = mix(0.38, 0.82, trough_band);

                        float sluice_rim = smoothstep(0.85, 1.48, v_local_pos.y) * smoothstep(0.2, -0.8, v_local_pos.x);
                        EMISSION = vec3(0.98, 0.36, 0.08) * sluice_rim * (0.25 + 0.75 * u_shock01) * (0.5 + 0.5 * u_water_heat01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoltenSlagJetMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_slag_glow01 = 0.75;
                    uniform float u_jet_flow01 = 0.65;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float slag_stream_h(vec3 p, vec2 uv) {
                        float flow_rib = 0.44 * sin(uv.y * 26.0 + u_sim_time * (5.0 + 7.0 * u_jet_flow01));
                        float rope_fold = 0.28 * cos(p.x * 32.0 + sin(p.z * 28.0) * 1.2);
                        float crust_fleck = 0.16 * sin(p.x * 74.0) * cos(p.y * 68.0);
                        return flow_rib + rope_fold + crust_fleck;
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
                        float h0 = slag_stream_h(v_local_pos, v_uv);
                        float hx = slag_stream_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = slag_stream_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        // Hue-shifted slag stream ramp: dark violet-obsidian crust -> crimson-amber -> white-gold molten core
                        vec3 crust = vec3(0.18, 0.08, 0.12);
                        vec3 orange_slag = vec3(0.98, 0.34, 0.06);
                        vec3 gold_core = vec3(1.00, 0.86, 0.36);

                        float core_mask = smoothstep(-0.2, 0.72, h0);
                        vec3 col = mix(crust, orange_slag, core_mask);
                        col = mix(col, gold_core, smoothstep(0.55, 0.95, core_mask) * u_slag_glow01);

                        ALBEDO = col;
                        ROUGHNESS = mix(0.65, 0.18, core_mask);
                        SPECULAR = 0.76;
                        float pulse = 0.88 + 0.12 * sin(u_sim_time * 9.0 + v_local_pos.y * 8.0);
                        EMISSION = mix(orange_slag, gold_core, core_mask) * (0.45 + 1.95 * u_slag_glow01) * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateVerdigrisBronzeSieveMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_drum_speed01 = 0.65;
                    uniform float u_shock01 = 0.45;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float bronze_sieve_h(vec3 p, vec2 uv) {
                        float mesh_x = abs(sin(uv.x * 38.0));
                        float mesh_y = abs(sin(uv.y * 28.0));
                        float screen_cell = smoothstep(0.22, 0.78, mesh_x * mesh_y) * 0.52;
                        float hoop_rib = 0.32 * smoothstep(0.65, 0.96, cos(p.z * 16.0));
                        float hammer_peen = 0.14 * sin(p.x * 54.0 + cos(p.y * 52.0) * 1.4);
                        return screen_cell + hoop_rib + hammer_peen;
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
                        float h0 = bronze_sieve_h(v_local_pos, v_uv);
                        float hx = bronze_sieve_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = bronze_sieve_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.6));

                        // Hue-shifted verdigris bronze ramp: oxidized cyan-teal patina recesses -> warm hammered bronze ribs
                        vec3 verdigris_shadow = vec3(0.11, 0.32, 0.30);
                        vec3 aged_patina = vec3(0.24, 0.56, 0.48);
                        vec3 bright_bronze = vec3(0.76, 0.52, 0.22);

                        float ridge = smoothstep(0.25, 0.85, h0);
                        vec3 col = mix(verdigris_shadow, aged_patina, smoothstep(0.10, 0.48, h0));
                        col = mix(col, bright_bronze, ridge);

                        ALBEDO = col;
                        ROUGHNESS = mix(0.68, 0.24, ridge);
                        METALLIC = mix(0.32, 0.86, ridge);
                        SPECULAR = 0.78;
                        EMISSION = vec3(0.24, 0.82, 0.68) * u_drum_speed01 * u_shock01 * 0.22;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianGlassGritMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_grit_fill01 = 0.55;
                    uniform float u_pumice_mix01 = 0.35;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float glass_grit_h(vec3 p) {
                        float shard = 0.42 * abs(sin(p.x * 38.0 + p.z * 32.0) * cos(p.y * 44.0));
                        float sand_grain = 0.26 * sin(p.x * 92.0) * cos(p.z * 88.0) * sin(p.y * 78.0);
                        float ripple = 0.16 * sin(length(p.xz) * 24.0);
                        return shard + sand_grain + ripple;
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
                        float h0 = glass_grit_h(v_local_pos);
                        float hx = glass_grit_h(v_local_pos + vec3(0.004, 0.0, 0.0));
                        float hy = glass_grit_h(v_local_pos + vec3(0.0, 0.004, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 5.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 5.2));

                        // Hue-shifted obsidian-glass grit & pale pumice mortar sand ramp
                        vec3 obsidian_shadow = vec3(0.06, 0.05, 0.12);
                        vec3 emerald_shard = vec3(0.18, 0.42, 0.36);
                        vec3 pumice_sand = vec3(0.66, 0.62, 0.54);

                        float glint = smoothstep(0.45, 0.88, h0);
                        vec3 grit_col = mix(obsidian_shadow, emerald_shard, glint);
                        grit_col = mix(grit_col, pumice_sand, u_pumice_mix01 * smoothstep(0.2, 0.85, h0));

                        ALBEDO = grit_col;
                        ROUGHNESS = mix(0.62, 0.14, glint * (1.0 - 0.5 * u_pumice_mix01));
                        SPECULAR = mix(0.45, 0.96, glint);
                        float sparkle = pow(glint, 3.0) * (0.65 + 0.35 * sin(u_sim_time * 4.5 + v_local_pos.x * 20.0));
                        EMISSION = vec3(0.32, 0.78, 0.68) * sparkle * u_grit_fill01 * 0.35;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltSteamPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_steam01 = 0.55;
                    uniform float u_pumice_dust01 = 0.25;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float steam_billow_h(vec3 p, vec2 uv) {
                        float swirl = 0.46 * (0.5 + 0.5 * sin(uv.y * 24.0 - u_sim_time * 7.2 + sin(uv.x * 18.85)));
                        float curl = 0.32 * cos(p.x * 14.0 + u_sim_time * 3.6) * sin(p.z * 14.0 - u_sim_time * 3.1);
                        return swirl + curl;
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
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.0));

                        // Hue-shifted steam boil-off & fine pumice-ash mist
                        vec3 cool_vapor = vec3(0.42, 0.54, 0.66);
                        vec3 bright_steam = vec3(0.92, 0.96, 1.00);
                        vec3 pumice_haze = vec3(0.68, 0.64, 0.58);

                        vec3 col = mix(cool_vapor, bright_steam, smoothstep(0.18, 0.86, h0));
                        col = mix(col, pumice_haze, clamp(u_pumice_dust01 * 0.55, 0.0, 0.5));
                        ALBEDO = col;
                        ROUGHNESS = 0.52;
                        SPECULAR = 0.48;
                        float base_glow = smoothstep(0.45, 0.0, v_uv.y);
                        EMISSION = mix(vec3(0.62, 0.84, 0.96) * u_steam01 * 0.65,
                                       vec3(1.00, 0.52, 0.18) * base_glow * 0.85,
                                       base_glow * 0.45);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildQuenchTroughFrameArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped basalt plinth
        AddBasaltGranulatorCwBox(st, new GVector3(-1.35f, 0.0f, -1.05f), new GVector3(1.35f, 0.24f, 1.05f));

        // Quench-trough side walls & end bulkheads (open basin in center)
        AddBasaltGranulatorCwBox(st, new GVector3(-1.22f, 0.24f, -0.90f), new GVector3(-0.96f, 0.92f, 0.90f));
        AddBasaltGranulatorCwBox(st, new GVector3(0.42f, 0.24f, -0.90f), new GVector3(0.68f, 0.92f, 0.90f));
        AddBasaltGranulatorCwBox(st, new GVector3(-0.96f, 0.24f, -0.90f), new GVector3(0.42f, 0.84f, -0.66f));
        AddBasaltGranulatorCwBox(st, new GVector3(-0.96f, 0.24f, 0.66f), new GVector3(0.42f, 0.78f, 0.90f));

        // Elevated slag sluice pier & angled spillway lip
        AddBasaltGranulatorCwBox(st, new GVector3(-1.24f, 0.92f, -0.88f), new GVector3(-0.62f, 1.88f, -0.22f));
        AddBasaltGranulatorCwBox(st, new GVector3(-0.96f, 1.44f, -0.58f), new GVector3(-0.46f, 1.66f, -0.16f));

        // Mortar-sand hopper & volcanic-glass grit apron on right flank
        AddBasaltGranulatorCwBox(st, new GVector3(0.68f, 0.24f, -0.45f), new GVector3(1.24f, 0.72f, 0.88f));
        AddOctagonalGranulatorFrustumCw(st, center: new GVector3(0.96f, 0.72f, 0.20f), y0: 0.0f, y1: 0.44f, r0: 0.16f, r1: 0.34f, facets: 8, capTop: false);

        return st.Commit();
    }

    private static ArrayMesh BuildSlagSluiceJetArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Cascading molten basalt-slag ribbon descending from sluice lip into quench trough
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: -0.68f, y1: 0.0f, r0: 0.17f, r1: 0.09f, facets: 8, capTop: true);
        AddOctagonalGranulatorFrustumCw(st, center: new GVector3(0.10f, -0.12f, 0.08f), y0: -0.56f, y1: 0.14f, r0: 0.11f, r1: 0.07f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildBronzeSieveDrumArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Horizontal octagonal trommel drum aligned along Z (rotated around X in local build, then spun around Z)
        const int facets = 8;
        const float zBack = -0.52f;
        const float zFront = 0.52f;
        const float radius = 0.42f;

        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p0 = new GVector3(MathF.Cos(a0) * radius, MathF.Sin(a0) * radius, zBack);
            var p1 = new GVector3(MathF.Cos(a1) * radius, MathF.Sin(a1) * radius, zBack);
            var p2 = new GVector3(MathF.Cos(a1) * radius, MathF.Sin(a1) * radius, zFront);
            var p3 = new GVector3(MathF.Cos(a0) * radius, MathF.Sin(a0) * radius, zFront);
            var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

            AddBasaltGranulatorCwQuad(
                st,
                p0, new GVector2(u0, 0.0f),
                p1, new GVector2(u1, 0.0f),
                p2, new GVector2(u1, 1.0f),
                p3, new GVector2(u0, 1.0f),
                outward);

            // External bronze lifter vane every second facet so drum spin is unmistakably visible
            if ((i & 1) == 0)
            {
                float rOuter = radius + 0.06f;
                var v0 = new GVector3(MathF.Cos(mid - 0.08f) * rOuter, MathF.Sin(mid - 0.08f) * rOuter, zBack + 0.06f);
                var v1 = new GVector3(MathF.Cos(mid + 0.08f) * rOuter, MathF.Sin(mid + 0.08f) * rOuter, zBack + 0.06f);
                var v2 = new GVector3(MathF.Cos(mid + 0.08f) * rOuter, MathF.Sin(mid + 0.08f) * rOuter, zFront - 0.06f);
                var v3 = new GVector3(MathF.Cos(mid - 0.08f) * rOuter, MathF.Sin(mid - 0.08f) * rOuter, zFront - 0.06f);
                AddBasaltGranulatorCwQuad(
                    st,
                    v0, new GVector2(0.0f, 0.0f),
                    v1, new GVector2(1.0f, 0.0f),
                    v2, new GVector2(1.0f, 1.0f),
                    v3, new GVector2(0.0f, 1.0f),
                    outward);
            }
        }

        // Bronze drive rings at front and rear
        AddBasaltGranulatorCwBox(st, new GVector3(-0.46f, -0.46f, -0.54f), new GVector3(0.46f, 0.46f, -0.44f));
        AddBasaltGranulatorCwBox(st, new GVector3(-0.46f, -0.46f, 0.44f), new GVector3(0.46f, 0.46f, 0.54f));
        return st.Commit();
    }

    private static ArrayMesh BuildGritHopperDepositArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted cone-mound of quenched volcanic-glass grit and mortar-sand
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: 0.0f, y1: 0.34f, r0: 0.42f, r1: 0.22f, facets: 8, capTop: false);
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: 0.34f, y1: 0.56f, r0: 0.22f, r1: 0.04f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildBasaltSteamPlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit-height billowing boil-off steam plume
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: 0.0f, y1: 0.34f, r0: 0.42f, r1: 0.88f, facets: 8, capTop: false);
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: 0.34f, y1: 0.78f, r0: 0.88f, r1: 1.00f, facets: 8, capTop: false);
        AddOctagonalGranulatorFrustumCw(st, center: GVector3.Zero, y0: 0.78f, y1: 1.00f, r0: 1.00f, r1: 0.32f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static void AddOctagonalGranulatorFrustumCw(
        SurfaceTool st,
        GVector3 center,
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

            var v0 = center + new GVector3(MathF.Cos(a0) * r0, y0, MathF.Sin(a0) * r0);
            var v1 = center + new GVector3(MathF.Cos(a1) * r0, y0, MathF.Sin(a1) * r0);
            var v2 = center + new GVector3(MathF.Cos(a1) * r1, y1, MathF.Sin(a1) * r1);
            var v3 = center + new GVector3(MathF.Cos(a0) * r1, y1, MathF.Sin(a0) * r1);
            float slopeY = (r0 - r1) / MathF.Max(0.05f, y1 - y0);
            var outward = new GVector3(MathF.Cos(mid), slopeY, MathF.Sin(mid)).Normalized();

            AddBasaltGranulatorCwQuad(
                st,
                v0, new GVector2(u0, y0),
                v1, new GVector2(u1, y0),
                v2, new GVector2(u1, y1),
                v3, new GVector2(u0, y1),
                outward);

            if (capTop)
            {
                var topCenter = center + new GVector3(0.0f, y1, 0.0f);
                AddBasaltGranulatorCwTriangle(
                    st,
                    topCenter, new GVector2(0.5f, 0.5f),
                    v3, new GVector2(u0, 1.0f),
                    v2, new GVector2(u1, 1.0f),
                    GVector3.Up);
            }
        }
    }

    private static void AddBasaltGranulatorCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddBasaltGranulatorCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddBasaltGranulatorCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddBasaltGranulatorCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddBasaltGranulatorCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddBasaltGranulatorCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddBasaltGranulatorCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddBasaltGranulatorCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddBasaltGranulatorCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddBasaltGranulatorCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddBasaltGranulatorCwTriangle(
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
