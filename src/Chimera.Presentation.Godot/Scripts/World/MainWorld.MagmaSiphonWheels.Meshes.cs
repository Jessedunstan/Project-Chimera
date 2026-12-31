using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureMagmaSiphonVisualRoot()
    {
        if (_magmaSiphonRoot == null)
        {
            _magmaSiphonRoot = new Node3D { Name = "MagmaSiphonWheelsRoot" };
            AddChild(_magmaSiphonRoot);
        }

        _siphonChannelWeirMesh ??= BuildSiphonChannelWeirArrayMesh();
        _siphonMagmaStreamMesh ??= BuildSiphonMagmaStreamArrayMesh();
        _siphonPaddleWheelMesh ??= BuildStonePaddleWheelArrayMesh();
        _siphonHeatExchangerMesh ??= BuildBasaltHeatExchangerArrayMesh();
        _siphonSlagFlumeMesh ??= BuildObsidianSlagFlumeArrayMesh();
        _siphonSlagShardMesh ??= BuildObsidianSlagShardArrayMesh();
        _siphonExchangerPlumeMesh ??= BuildBasaltExchangerPlumeArrayMesh();
    }

    private void EnsureMagmaSiphonVisual(int idx)
    {
        if (_siphonNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"MagmaSiphonWheel_{idx}" };
        _magmaSiphonRoot!.AddChild(root);

        ShaderMaterial channelMat = CreateBasaltSiphonChannelMaterial();
        ShaderMaterial magmaMat = CreateMoltenMagmaSiphonMaterial();
        ShaderMaterial wheelMat = CreateStonePaddleWheelMaterial();
        ShaderMaterial exchangerMat = CreateBasaltHeatExchangerMaterial();
        ShaderMaterial flumeMat = CreateObsidianSlagFlumeMaterial();

        _siphonChannelMaterials[idx] = channelMat;
        _siphonMagmaMaterials[idx] = magmaMat;
        _siphonWheelMaterials[idx] = wheelMat;
        _siphonExchangerMaterials[idx] = exchangerMat;
        _siphonFlumeMaterials[idx] = flumeMat;

        var channelMesh = new MeshInstance3D
        {
            Name = "BasaltSiphonChannelWeir",
            Mesh = _siphonChannelWeirMesh,
            MaterialOverride = channelMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(channelMesh);

        var magmaMesh = new MeshInstance3D
        {
            Name = "MoltenMagmaSiphonStream",
            Mesh = _siphonMagmaStreamMesh,
            MaterialOverride = magmaMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(magmaMesh);

        var wheelMesh = new MeshInstance3D
        {
            Name = "StonePaddleWheelRotor",
            Mesh = _siphonPaddleWheelMesh,
            MaterialOverride = wheelMat,
            Position = new GVector3(0.0f, 1.95f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(wheelMesh);

        var exchangerMesh = new MeshInstance3D
        {
            Name = "BasaltHeatExchangerManifold",
            Mesh = _siphonHeatExchangerMesh,
            MaterialOverride = exchangerMat,
            Position = new GVector3(-1.25f, 0.0f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(exchangerMesh);

        var flumeMesh = new MeshInstance3D
        {
            Name = "ObsidianSlagSheddingFlume",
            Mesh = _siphonSlagFlumeMesh,
            MaterialOverride = flumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(flumeMesh);

        var magmaLight = new OmniLight3D
        {
            Name = "MagmaSiphonWeirLight",
            Position = new GVector3(0.0f, 1.35f, 0.0f),
            LightColor = new GColor(1.00f, 0.44f, 0.10f),
            LightEnergy = 0.0f,
            OmniRange = 8.0f,
            OmniAttenuation = 1.40f,
            ShadowEnabled = false,
            Visible = false
        };
        root.AddChild(magmaLight);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 4.35f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.78f, 0.46f)
        };
        root.AddChild(label);

        _siphonNodeRoots[idx] = root;
        _siphonChannelMeshes[idx] = channelMesh;
        _siphonMagmaMeshes[idx] = magmaMesh;
        _siphonWheelMeshes[idx] = wheelMesh;
        _siphonExchangerMeshes[idx] = exchangerMesh;
        _siphonFlumeMeshes[idx] = flumeMesh;
        _siphonMagmaLights[idx] = magmaLight;
        _siphonLabels[idx] = label;
    }

    private void EnsureMagmaSiphonPlumeVisual(int plumeIdx)
    {
        if (_siphonPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateBasaltExchangerPlumeMaterial();
        _siphonPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"BasaltExchangerPlume_{plumeIdx}",
            Mesh = _siphonExchangerPlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _magmaSiphonRoot!.AddChild(plumeMesh);
        _siphonPlumeMeshes[plumeIdx] = plumeMesh;
    }

    private void EnsureObsidianSlagShardVisual(int shardIdx)
    {
        if (_siphonShardMeshes[shardIdx] != null) return;

        ShaderMaterial shardMat = CreateObsidianSlagShardMaterial();
        _siphonShardMaterials[shardIdx] = shardMat;

        var shardMesh = new MeshInstance3D
        {
            Name = $"ObsidianSlagShard_{shardIdx}",
            Mesh = _siphonSlagShardMesh,
            MaterialOverride = shardMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _magmaSiphonRoot!.AddChild(shardMesh);
        _siphonShardMeshes[shardIdx] = shardMesh;
    }

    // =========================================================================
    // Procedural Multi-Octave Bump-Mapped Shaders (Law IV cull_back + Law X)
    // =========================================================================

    private static ShaderMaterial CreateBasaltSiphonChannelMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_flow01 = 0.6;
                    uniform float u_heat01 = 0.6;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float siphon_basalt_h(vec3 p, vec2 uv) {
                        float masonry = 0.34 * sin(p.x * 16.0 + cos(p.z * 14.0)) * cos(p.y * 12.0);
                        float hex_flute = 0.28 * sin(atan(p.z, p.x + 0.001) * 8.0 + p.y * 1.4);
                        float mortar = exp(-abs(fract(p.y * 2.2) - 0.5) * 16.0) * 0.30;
                        float grain = 0.14 * sin(uv.x * 52.0) * cos(uv.y * 48.0);
                        return masonry + hex_flute - mortar + grain;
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
                        float h0 = siphon_basalt_h(v_local_pos, v_uv);
                        float hx = siphon_basalt_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = siphon_basalt_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 dark_basalt = vec3(0.07, 0.08, 0.10);
                        vec3 ash_stone = vec3(0.28, 0.30, 0.34);
                        float m = smoothstep(-0.35, 0.65, h0);
                        ALBEDO = mix(dark_basalt, ash_stone, m);
                        METALLIC = 0.16;
                        ROUGHNESS = mix(0.84, 0.44, m);

                        float rune_seam = exp(-abs(fract(v_local_pos.y * 1.4) - 0.5) * 20.0) * smoothstep(1.3, 0.2, abs(v_local_pos.z));
                        float pulse = 0.80 + 0.20 * sin(u_sim_time * 5.2 - v_local_pos.x * 3.0);
                        EMISSION = vec3(1.00, 0.36, 0.08) * rune_seam * u_heat01 * (0.25 + 0.75 * u_flow01) * 1.25 * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoltenMagmaSiphonMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_flow01 = 0.6;
                    uniform float u_viscosity01 = 0.3;
                    uniform float u_heat01 = 0.7;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float magma_ripple_h(vec3 p, vec2 uv) {
                        float spd = 1.5 + 4.5 * u_flow01 * (1.0 - 0.5 * u_viscosity01);
                        float wave1 = 0.42 * sin(p.x * 8.0 - u_sim_time * spd + cos(p.z * 11.0));
                        float wave2 = 0.28 * cos(p.y * 12.0 + u_sim_time * spd * 0.7);
                        float crust_fold = 0.22 * sin(uv.x * 34.0 - u_sim_time * 2.2) * cos(uv.y * 28.0);
                        return wave1 + wave2 + crust_fold;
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
                        float h0 = magma_ripple_h(v_local_pos, v_uv);
                        float hx = magma_ripple_h(v_local_pos + vec3(0.008, 0.0, 0.0), v_uv + vec2(0.008, 0.0));
                        float hy = magma_ripple_h(v_local_pos + vec3(0.0, 0.008, 0.0), v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 cooled_crust = vec3(0.14, 0.07, 0.06);
                        vec3 molten_core = vec3(1.00, 0.48, 0.08);
                        float m = smoothstep(-0.32, 0.58, h0);
                        ALBEDO = mix(cooled_crust, molten_core, m * (0.55 + 0.45 * u_heat01));
                        ROUGHNESS = mix(0.68, 0.24, m);
                        EMISSION = mix(vec3(0.55, 0.12, 0.02), vec3(1.00, 0.62, 0.14), m) * (0.75 + 1.45 * u_heat01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateStonePaddleWheelMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_slag01 = 0.2;
                    uniform float u_heat01 = 0.6;
                    uniform float u_brake01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float wheel_stone_slag_h(vec3 p, vec2 uv) {
                        float radial_rib = 0.34 * sin(atan(p.y, p.x + 0.001) * 16.0);
                        float granite = 0.24 * sin(p.x * 26.0) * cos(p.y * 26.0);
                        float slag_crackle = 0.36 * u_slag01 * sin(p.x * 38.0 + p.z * 24.0) * cos(p.y * 36.0);
                        return radial_rib + granite + slag_crackle;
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
                        float h0 = wheel_stone_slag_h(v_local_pos, v_uv);
                        float hx = wheel_stone_slag_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = wheel_stone_slag_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 granite = mix(vec3(0.20, 0.21, 0.24), vec3(0.46, 0.48, 0.52), smoothstep(-0.3, 0.6, h0));
                        vec3 obsidian_slag = vec3(0.06, 0.04, 0.11);
                        float outer_mask = smoothstep(0.45, 1.05, length(v_local_pos.xy));
                        float crust_mix = clamp(u_slag01 * outer_mask * 1.15, 0.0, 0.92);
                        ALBEDO = mix(granite, obsidian_slag, crust_mix);
                        METALLIC = mix(0.24, 0.45, crust_mix);
                        ROUGHNESS = mix(0.64, 0.18, crust_mix);

                        float crack_seam = exp(-abs(fract(h0 * 3.0) - 0.5) * 14.0) * crust_mix;
                        float brake_rim = smoothstep(0.82, 1.12, length(v_local_pos.xy)) * u_brake01;
                        EMISSION = vec3(1.00, 0.36, 0.08) * (crack_seam * u_heat01 * 1.45 + brake_rim * 1.65);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltHeatExchangerMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_exchange01 = 0.5;
                    uniform float u_heat01 = 0.6;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float exchanger_fin_h(vec3 p, vec2 uv) {
                        float fin = 0.42 * sin(p.y * 28.0);
                        float basalt_grain = 0.24 * cos(p.x * 24.0) * sin(p.z * 24.0);
                        float micro = 0.12 * sin(uv.x * 48.0);
                        return fin + basalt_grain + micro;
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
                        float h0 = exchanger_fin_h(v_local_pos, v_uv);
                        float hx = exchanger_fin_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = exchanger_fin_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 dark_basalt = vec3(0.10, 0.11, 0.14);
                        vec3 bronze_fin = vec3(0.66, 0.44, 0.22);
                        float m = smoothstep(-0.32, 0.65, h0);
                        ALBEDO = mix(dark_basalt, bronze_fin, m * 0.58);
                        METALLIC = mix(0.20, 0.72, m);
                        ROUGHNESS = mix(0.76, 0.34, m);

                        float fin_glow = smoothstep(0.1, 0.85, m) * smoothstep(3.5, 0.4, v_local_pos.y);
                        EMISSION = vec3(1.00, 0.44, 0.12) * fin_glow * u_heat01 * (0.25 + 0.75 * u_exchange01) * 1.15;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianSlagFlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_slag_flow01 = 0.3;
                    uniform float u_heat01 = 0.5;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float flume_chute_h(vec3 p, vec2 uv) {
                        float streak = 0.34 * sin(p.z * 28.0 + sin(p.x * 10.0 - u_sim_time * 3.0));
                        float basalt = 0.26 * cos(p.x * 22.0) * sin(p.y * 18.0);
                        return streak + basalt;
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
                        float h0 = flume_chute_h(v_local_pos, v_uv);
                        float hx = flume_chute_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = flume_chute_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 chute_basalt = vec3(0.11, 0.11, 0.14);
                        vec3 obsidian_sheen = vec3(0.16, 0.12, 0.26);
                        float m = smoothstep(-0.3, 0.65, h0);
                        ALBEDO = mix(chute_basalt, obsidian_sheen, m * (0.45 + 0.55 * u_slag_flow01));
                        METALLIC = 0.28;
                        ROUGHNESS = mix(0.68, 0.20, m);
                        EMISSION = vec3(0.95, 0.34, 0.12) * u_slag_flow01 * u_heat01 * 0.75 * m;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateObsidianSlagShardMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_glow01 = 0.6;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float obsidian_facet_h(vec3 p, vec2 uv) {
                        float conchoidal = 0.42 * sin(length(p.xy) * 32.0 + p.z * 18.0);
                        float fracture = 0.28 * cos(p.x * 26.0 - p.y * 22.0);
                        return conchoidal + fracture;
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
                        float h0 = obsidian_facet_h(v_local_pos, v_uv);
                        float hx = obsidian_facet_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = obsidian_facet_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 deep_obsidian = vec3(0.04, 0.03, 0.08);
                        vec3 violet_glass = vec3(0.22, 0.14, 0.34);
                        float m = smoothstep(-0.35, 0.65, h0);
                        ALBEDO = mix(deep_obsidian, violet_glass, m);
                        METALLIC = 0.42;
                        ROUGHNESS = mix(0.26, 0.10, m);

                        float seam = exp(-abs(fract(h0 * 2.5) - 0.5) * 14.0);
                        EMISSION = vec3(1.00, 0.38, 0.08) * seam * u_glow01 * 1.45;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBasaltExchangerPlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_draft01 = 0.75;
                    uniform float u_heat01 = 0.60;
                    uniform float u_is_surge = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float exchanger_plume_h(vec3 p, vec2 uv) {
                        float spiral = 0.44 * sin(uv.y * 22.0 - u_sim_time * 6.8 + atan(p.z, p.x + 0.001) * 3.0);
                        float billow = 0.30 * cos(p.x * 12.0 + u_sim_time * 2.6) * sin(p.z * 12.0 - u_sim_time * 2.2);
                        return spiral + billow;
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
                        float h0 = exchanger_plume_h(v_local_pos, v_uv);
                        float hx = exchanger_plume_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = exchanger_plume_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 ash_vapor = mix(vec3(0.36, 0.37, 0.41), vec3(0.74, 0.72, 0.70), smoothstep(-0.2, 0.75, h0));
                        vec3 ember_vapor = mix(vec3(0.74, 0.36, 0.16), vec3(1.00, 0.72, 0.38), smoothstep(-0.2, 0.75, h0));
                        ALBEDO = mix(ash_vapor, ember_vapor, u_is_surge * 0.65) * (0.65 + 0.35 * u_draft01);
                        ROUGHNESS = 0.52;
                        float base_ember = smoothstep(0.62, 0.0, v_uv.y) * u_heat01;
                        EMISSION = vec3(1.00, 0.46, 0.12) * base_ember * (0.65 + 0.65 * u_is_surge);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Strict CW-Wound Procedural ArrayMesh Builders (Law IV)
    // =========================================================================

    private static ArrayMesh BuildSiphonChannelWeirArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Basalt plinth apron & siphon sump basin
        AddSiphonCwBox(st, new GVector3(-1.55f, 0.0f, -1.12f), new GVector3(1.55f, 0.48f, 1.12f));
        AddSiphonCwBox(st, new GVector3(-1.35f, 0.48f, -0.92f), new GVector3(1.35f, 0.88f, 0.92f));
        // Twin basalt siphon riser walls & arched weir spout feeding top of paddlewheel
        AddSiphonCwBox(st, new GVector3(-1.30f, 0.88f, -0.58f), new GVector3(-0.72f, 3.25f, -0.34f));
        AddSiphonCwBox(st, new GVector3(-1.30f, 0.88f, 0.34f), new GVector3(-0.72f, 3.25f, 0.58f));
        AddSiphonCwBox(st, new GVector3(-1.28f, 2.95f, -0.56f), new GVector3(-0.08f, 3.32f, 0.56f));
        // Twin axle bearing piers supporting paddlewheel hub at Y=1.95
        AddSiphonCwBox(st, new GVector3(-0.22f, 0.88f, -0.78f), new GVector3(0.22f, 2.15f, -0.54f));
        AddSiphonCwBox(st, new GVector3(-0.22f, 0.88f, 0.54f), new GVector3(0.22f, 2.15f, 0.78f));

        return st.Commit();
    }

    private static ArrayMesh BuildSiphonMagmaStreamArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Magma sump ribbon, siphon riser core, and overshot weir cascade pouring onto stone paddles
        AddSiphonCwBox(st, new GVector3(-1.12f, 0.88f, -0.32f), new GVector3(-0.78f, 2.98f, 0.32f));
        AddSiphonCwBox(st, new GVector3(-1.10f, 2.86f, -0.30f), new GVector3(-0.02f, 3.06f, 0.30f));
        AddSiphonCwBox(st, new GVector3(-0.08f, 1.35f, -0.28f), new GVector3(0.22f, 2.96f, 0.28f));

        return st.Commit();
    }

    private static ArrayMesh BuildStonePaddleWheelArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Central horizontal stone-bound axle along Z
        AddSiphonCwOctagonalZPrism(st, GVector3.Zero, 0.24f, 0.24f, 1.24f);
        // Twin carved granite rim rings at z = -0.36 and z = +0.36
        AddSiphonCwOctagonalZPrism(st, new GVector3(0.0f, 0.0f, -0.36f), 1.02f, 1.02f, 0.14f);
        AddSiphonCwOctagonalZPrism(st, new GVector3(0.0f, 0.0f, 0.36f), 1.02f, 1.02f, 0.14f);

        // 8 radial stone paddles & cantilevered obsidian-catching scoops
        for (int p = 0; p < MagmaWheelPaddleCount; p++)
        {
            float a = p * (MathF.Tau / MagmaWheelPaddleCount);
            float cx = MathF.Cos(a);
            float cy = MathF.Sin(a);
            float tx = -cy;
            float ty = cx;

            GVector3 pMin = new GVector3(
                MathF.Min(cx * 0.28f, cx * 1.18f) - (MathF.Abs(tx) * 0.06f),
                MathF.Min(cy * 0.28f, cy * 1.18f) - (MathF.Abs(ty) * 0.06f),
                -0.38f);
            GVector3 pMax = new GVector3(
                MathF.Max(cx * 0.28f, cx * 1.18f) + (MathF.Abs(tx) * 0.06f),
                MathF.Max(cy * 0.28f, cy * 1.18f) + (MathF.Abs(ty) * 0.06f),
                0.38f);
            AddSiphonCwBox(st, pMin, pMax);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildBasaltHeatExchangerArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Hexagonal/octagonal basalt heat-exchanger tower & ribbed bronze-basalt radiator fins
        AddSiphonCwOctagonalYPrism(st, new GVector3(0.0f, 0.45f, 0.0f), 0.68f, 0.56f, 2.85f);
        for (int f = 0; f < 5; f++)
        {
            float fy = 1.05f + (f * 0.44f);
            AddSiphonCwOctagonalYPrism(st, new GVector3(0.0f, fy, 0.0f), 0.80f, 0.80f, 0.10f);
        }
        AddSiphonCwOctagonalYPrism(st, new GVector3(0.0f, 3.30f, 0.0f), 0.64f, 0.48f, 0.26f);

        return st.Commit();
    }

    private static ArrayMesh BuildObsidianSlagFlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Slag chisel striker block & stepped angled obsidian slag flume descending from (+0.65, 1.15) to (+2.45, 0.25)
        AddSiphonCwBox(st, new GVector3(0.55f, 0.88f, -0.42f), new GVector3(1.15f, 1.16f, 0.42f));
        AddSiphonCwBox(st, new GVector3(1.05f, 0.62f, -0.40f), new GVector3(1.75f, 0.90f, 0.40f));
        AddSiphonCwBox(st, new GVector3(1.65f, 0.34f, -0.40f), new GVector3(2.35f, 0.62f, 0.40f));
        // Obsidian slag collection trough at flume foot
        AddSiphonCwBox(st, new GVector3(2.20f, 0.0f, -0.58f), new GVector3(2.95f, 0.42f, 0.58f));

        return st.Commit();
    }

    private static ArrayMesh BuildObsidianSlagShardArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted angular obsidian slag crust chunk
        AddSiphonCwOctagonalYPrism(st, new GVector3(0.0f, -0.09f, 0.0f), 0.14f, 0.09f, 0.18f);
        AddSiphonCwBox(st, new GVector3(-0.11f, -0.06f, -0.08f), new GVector3(0.12f, 0.07f, 0.09f));

        return st.Commit();
    }

    private static ArrayMesh BuildBasaltExchangerPlumeArrayMesh()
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

            var b0 = new GVector3(MathF.Cos(a0) * 0.52f, 0.0f, MathF.Sin(a0) * 0.52f);
            var b1 = new GVector3(MathF.Cos(a1) * 0.52f, 0.0f, MathF.Sin(a1) * 0.52f);
            var t1 = new GVector3(MathF.Cos(a1) * 1.06f, 1.0f, MathF.Sin(a1) * 1.06f);
            var t0 = new GVector3(MathF.Cos(a0) * 1.06f, 1.0f, MathF.Sin(a0) * 1.06f);
            var outward = new GVector3(MathF.Cos(mid), 0.14f, MathF.Sin(mid)).Normalized();

            AddSiphonCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddSiphonCwTriangle(st, new GVector3(0.0f, 1.05f, 0.0f), new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
        }

        return st.Commit();
    }

    private static void AddSiphonCwOctagonalYPrism(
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
            var outward = new GVector3(MathF.Cos(mid), 0.10f, MathF.Sin(mid)).Normalized();

            AddSiphonCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), t1, new GVector2(u1, 1.0f), t0, new GVector2(u0, 1.0f), outward);
            AddSiphonCwTriangle(st, topCenter, new GVector2(0.5f, 0.5f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);
            AddSiphonCwTriangle(st, botCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }
    }

    private static void AddSiphonCwOctagonalZPrism(
        SurfaceTool st,
        GVector3 center,
        float radiusA,
        float radiusB,
        float thicknessZ)
    {
        const int sides = 8;
        float z0 = center.Z - (thicknessZ * 0.5f);
        float z1 = center.Z + (thicknessZ * 0.5f);
        var backCenter = new GVector3(center.X, center.Y, z0);
        var frontCenter = new GVector3(center.X, center.Y, z1);

        for (int i = 0; i < sides; i++)
        {
            float u0 = i / (float)sides;
            float u1 = (i + 1) / (float)sides;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(center.X + (MathF.Cos(a0) * radiusA), center.Y + (MathF.Sin(a0) * radiusA), z0);
            var b1 = new GVector3(center.X + (MathF.Cos(a1) * radiusA), center.Y + (MathF.Sin(a1) * radiusA), z0);
            var f1 = new GVector3(center.X + (MathF.Cos(a1) * radiusB), center.Y + (MathF.Sin(a1) * radiusB), z1);
            var f0 = new GVector3(center.X + (MathF.Cos(a0) * radiusB), center.Y + (MathF.Sin(a0) * radiusB), z1);
            var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

            AddSiphonCwQuad(st, b0, new GVector2(u0, 0.0f), b1, new GVector2(u1, 0.0f), f1, new GVector2(u1, 1.0f), f0, new GVector2(u0, 1.0f), outward);
            AddSiphonCwTriangle(st, frontCenter, new GVector2(0.5f, 0.5f), f0, new GVector2(u0, 1.0f), f1, new GVector2(u1, 1.0f), GVector3.Back);
            AddSiphonCwTriangle(st, backCenter, new GVector2(0.5f, 0.5f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Forward);
        }
    }

    private static void AddSiphonCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddSiphonCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddSiphonCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddSiphonCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddSiphonCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddSiphonCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddSiphonCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddSiphonCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddSiphonCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddSiphonCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddSiphonCwTriangle(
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
