using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureBrineSluiceVisualRoot()
    {
        if (!IsInsideTree()) return;

        if (_brineSluiceRoot == null || !IsInstanceValid(_brineSluiceRoot))
        {
            _brineSluiceRoot = new Node3D { Name = "GlacialBrineSluicesRoot" };
            AddChild(_brineSluiceRoot);
        }

        _brineSluiceFlumeMesh ??= BuildGlacialSluiceFlumeArrayMesh();
        _brineSluiceGateMesh ??= BuildGlacialSluiceGateLeafArrayMesh();
        _brineSluiceWeirRimeMesh ??= BuildGlacialWeirRimeCrustArrayMesh();
        _brineSluiceSlurryMesh ??= BuildGlacialSlurryStreamArrayMesh();
        _brineSluiceSpillwayIceMesh ??= BuildGlacialSpillwayIceSheetArrayMesh();
        _brineSluicePlumeMesh ??= BuildGlacialSpillwayPlumeArrayMesh();
    }

    private void EnsureBrineSluiceVisual(int idx)
    {
        if (_brineSluiceNodeRoots[idx] != null && IsInstanceValid(_brineSluiceNodeRoots[idx])) return;

        var root = new Node3D { Name = $"GlacialBrineSluice_{idx}" };
        _brineSluiceRoot!.AddChild(root);

        ShaderMaterial stoneMat = CreateBrineSluiceStoneMaterial();
        ShaderMaterial gateMat = CreateBrineSluiceGateMetalMaterial();
        ShaderMaterial rimeMat = CreateBrineSluiceRimeCrystalMaterial();
        ShaderMaterial slurryMat = CreateBrineSluiceSlurryStreamMaterial();
        ShaderMaterial spillIceMat = CreateBrineSluiceRimeCrystalMaterial();

        _brineSluiceStoneMaterials[idx] = stoneMat;
        _brineSluiceGateMaterials[idx] = gateMat;
        _brineSluiceRimeMaterials[idx] = rimeMat;
        _brineSluiceSlurryMaterials[idx] = slurryMat;
        _brineSluiceSpillIceMaterials[idx] = spillIceMat;

        var flumeMesh = new MeshInstance3D
        {
            Name = "DwarvenRockSaltSluiceFlume",
            Mesh = _brineSluiceFlumeMesh,
            MaterialOverride = stoneMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(flumeMesh);

        var gateMesh = new MeshInstance3D
        {
            Name = "BrineChilledSluiceGate",
            Mesh = _brineSluiceGateMesh,
            MaterialOverride = gateMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(gateMesh);

        var weirRimeMesh = new MeshInstance3D
        {
            Name = "RimeIceWeirCrust",
            Mesh = _brineSluiceWeirRimeMesh,
            MaterialOverride = rimeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(weirRimeMesh);

        var slurryMesh = new MeshInstance3D
        {
            Name = "OreSlurryFlumeStream",
            Mesh = _brineSluiceSlurryMesh,
            MaterialOverride = slurryMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(slurryMesh);

        var spillIceMesh = new MeshInstance3D
        {
            Name = "SubZeroSpillwayIceSheet",
            Mesh = _brineSluiceSpillwayIceMesh,
            MaterialOverride = spillIceMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(spillIceMesh);

        var label = new Label3D
        {
            Name = $"BrineSluiceTelemetry_{idx}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.94f, 1.00f)
        };
        root.AddChild(label);

        _brineSluiceNodeRoots[idx] = root;
        _brineSluiceFlumeMeshes[idx] = flumeMesh;
        _brineSluiceGateMeshes[idx] = gateMesh;
        _brineSluiceWeirRimeMeshes[idx] = weirRimeMesh;
        _brineSluiceSlurryMeshes[idx] = slurryMesh;
        _brineSluiceSpillIceMeshes[idx] = spillIceMesh;
        _brineSluiceLabels[idx] = label;
    }

    private void EnsureBrineSluicePlumeVisual(int plumeIdx)
    {
        if (_brineSluicePlumeMeshes[plumeIdx] != null && IsInstanceValid(_brineSluicePlumeMeshes[plumeIdx])) return;

        ShaderMaterial plumeMat = CreateBrineSluicePlumeMaterial();
        _brineSluicePlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"GlacialBrineSpillwayPlume_{plumeIdx}",
            Mesh = _brineSluicePlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _brineSluiceRoot!.AddChild(plumeMesh);
        _brineSluicePlumeMeshes[plumeIdx] = plumeMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (REQ-VIS-02, REQ-VIS-04, Law IV cull_back)
    // =========================================================================

    private static ShaderMaterial CreateBrineSluiceStoneMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_frost_chill01 = 0.55;
                    uniform float u_wetness01 = 0.72;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float sluice_masonry_h(vec3 p) {
                        float ashlar = 0.36 * (0.5 + 0.5 * sin(p.x * 11.0) * cos(p.z * 9.0));
                        float chisel = 0.24 * sin(p.y * 26.0 + cos(p.z * 17.0));
                        float salt_grain = 0.16 * sin(p.x * 64.0) * cos(p.y * 58.0) * sin(p.z * 62.0);
                        float frost_vein = 0.12 * abs(sin(p.z * 32.0 + p.x * 24.0));
                        return ashlar + chisel + salt_grain + frost_vein;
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
                        float h0 = sluice_masonry_h(v_local_pos);
                        float hx = sluice_masonry_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = sluice_masonry_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.4));

                        // Hue-shifted dwarven glacier-granite & rock-salt ramp
                        vec3 slate_shadow = vec3(0.12, 0.16, 0.24);
                        vec3 salt_granite = vec3(0.46, 0.50, 0.56);
                        vec3 brine_sheen = vec3(0.18, 0.36, 0.48);
                        vec3 hoarfrost = vec3(0.80, 0.92, 0.99);

                        vec3 col = mix(slate_shadow, salt_granite, smoothstep(0.14, 0.86, h0));
                        float wet_band = smoothstep(0.65, 0.05, v_local_pos.y) * u_wetness01;
                        col = mix(col, brine_sheen, wet_band * 0.48);
                        float frost_mask = smoothstep(0.45, 0.95, h0) * u_frost_chill01;
                        col = mix(col, hoarfrost, frost_mask * 0.58);

                        ALBEDO = col;
                        ROUGHNESS = mix(0.84, 0.22, clamp(wet_band * 0.7 + frost_mask * 0.3, 0.0, 1.0));
                        SPECULAR = mix(0.38, 0.82, clamp(wet_band + frost_mask, 0.0, 1.0));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineSluiceGateMetalMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_gate_frost01 = 0.15;
                    uniform float u_gate_open01 = 0.85;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float mithril_gate_h(vec3 p) {
                        float rib = 0.38 * smoothstep(0.68, 0.96, abs(sin(p.y * 22.0)));
                        float rivet = 0.24 * max(0.0, sin(p.x * 36.0) * cos(p.y * 36.0));
                        float micro = 0.14 * sin(p.x * 84.0) * cos(p.z * 80.0);
                        return rib + rivet + micro;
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
                        float h0 = mithril_gate_h(v_local_pos);
                        float hx = mithril_gate_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = mithril_gate_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 iron_dark = vec3(0.14, 0.17, 0.24);
                        vec3 mithril_plate = vec3(0.64, 0.80, 0.92);
                        vec3 seal_rime = vec3(0.84, 0.95, 1.00);

                        vec3 col = mix(iron_dark, mithril_plate, smoothstep(0.12, 0.78, h0));
                        col = mix(col, seal_rime, u_gate_frost01 * 0.65);

                        float rune_band = smoothstep(0.75, 0.98, abs(sin(v_local_pos.x * 16.0 + u_sim_time * 1.5)));
                        ALBEDO = col;
                        METALLIC = mix(0.82, 0.24, u_gate_frost01);
                        ROUGHNESS = mix(0.24, 0.56, u_gate_frost01);
                        EMISSION = vec3(0.24, 0.76, 0.98) * rune_band * (0.14 + 0.30 * u_gate_open01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineSluiceRimeCrystalMaterial()
    {
        // REQ-VIS-04: Reflective & semi-transparent rime-ice crystal response with procedural facet bump
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_rime01 = 0.35;
                    uniform float u_shear_pulse01 = 0.0;
                    uniform float u_salinity01 = 0.75;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float rime_facet_h(vec3 p) {
                        float needle_a = 0.42 * abs(sin(p.x * 38.0 + p.z * 26.0));
                        float needle_b = 0.32 * abs(cos(p.y * 44.0 - p.x * 22.0));
                        float salt_lace = 0.18 * sin(p.x * 96.0) * cos(p.y * 88.0) * sin(p.z * 92.0);
                        return needle_a + needle_b + salt_lace;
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
                        float h0 = rime_facet_h(v_local_pos);
                        float hx = rime_facet_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = rime_facet_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.8));

                        float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                        float fresnel = 0.08 + 0.92 * pow(1.0 - ndv, 3.2);

                        vec3 glacial_core = vec3(0.24, 0.58, 0.86);
                        vec3 brine_teal = vec3(0.42, 0.82, 0.94);
                        vec3 frost_glint = vec3(0.92, 0.98, 1.00);
                        vec3 shear_flash = vec3(0.82, 0.96, 1.00);

                        vec3 base_col = mix(glacial_core, brine_teal, clamp(u_salinity01 * 0.65, 0.0, 0.65));
                        vec3 col = mix(base_col, frost_glint, smoothstep(0.25, 0.88, h0) * 0.72);
                        col = mix(col, frost_glint, fresnel * 0.68);

                        float sparkle = smoothstep(0.80, 0.99, 0.5 + 0.5 * sin(v_local_pos.x * 54.0 + v_local_pos.z * 48.0 + u_sim_time * 2.4));

                        ALBEDO = col;
                        ALPHA = clamp(0.46 + (0.34 * u_rime01) + (fresnel * 0.28), 0.38, 0.92);
                        ROUGHNESS = mix(0.08, 0.28, smoothstep(0.20, 0.85, h0));
                        SPECULAR = 0.95;
                        METALLIC = 0.10;
                        EMISSION = (frost_glint * (0.14 + 0.22 * fresnel + 0.24 * sparkle)) +
                                   (shear_flash * u_shear_pulse01 * 0.85);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineSluiceSlurryStreamMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_flow01 = 0.65;
                    uniform float u_slurry_load01 = 0.35;
                    uniform float u_ore_grade = 3.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float slurry_ripple_h(vec3 p, vec2 uv) {
                        float speed = 4.5 + (8.5 * u_flow01);
                        float wave = 0.40 * sin(p.z * 16.0 - u_sim_time * speed + sin(p.x * 18.0));
                        float riffle = 0.26 * cos(p.z * 38.0 - u_sim_time * speed * 1.4);
                        float grit = 0.16 * sin(p.x * 74.0) * cos(p.z * 68.0 - u_sim_time * speed);
                        return wave + riffle + grit;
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
                        float h0 = slurry_ripple_h(v_local_pos, v_uv);
                        float hx = slurry_ripple_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv);
                        float hy = slurry_ripple_h(v_local_pos + vec3(0.0, 0.0, 0.006), v_uv);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 brine_clear = vec3(0.14, 0.48, 0.68);
                        vec3 ore_tint = vec3(0.46, 0.78, 0.94); // default MithrilWash
                        if (u_ore_grade < 0.5) {
                            ore_tint = vec3(0.42, 0.24, 0.16); // IronSilt
                        } else if (u_ore_grade < 1.5) {
                            ore_tint = vec3(0.24, 0.62, 0.48); // CopperTailings
                        } else if (u_ore_grade < 2.5) {
                            ore_tint = vec3(0.68, 0.72, 0.80); // SilverGalena
                        } else if (u_ore_grade > 3.5) {
                            ore_tint = vec3(0.95, 0.78, 0.24); // GoldPlacer
                        }

                        vec3 foam_crest = vec3(0.86, 0.96, 1.00);
                        float foam_mask = smoothstep(0.18, 0.82, h0);
                        vec3 col = mix(brine_clear, ore_tint, clamp(0.28 + u_slurry_load01 * 0.65, 0.0, 0.88));
                        col = mix(col, foam_crest, foam_mask * 0.52);

                        ALBEDO = col;
                        ALPHA = clamp(0.76 + (0.18 * u_slurry_load01), 0.70, 0.96);
                        ROUGHNESS = 0.14;
                        SPECULAR = 0.88;
                        EMISSION = ore_tint * (0.14 + 0.26 * u_flow01) + foam_crest * foam_mask * 0.18;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineSluicePlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_flow01 = 0.60;
                    uniform float u_turbidity01 = 0.25;
                    uniform float u_shard_burst01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float plume_cascade_h(vec3 p, vec2 uv) {
                        float fall = 0.45 * sin(uv.y * 26.0 - u_sim_time * (7.0 + 8.0 * u_flow01));
                        float shard = 0.28 * cos(p.x * 42.0 + sin(p.z * 36.0));
                        return fall + shard;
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
                        float h0 = plume_cascade_h(v_local_pos, v_uv);
                        float hx = plume_cascade_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv);
                        float hy = plume_cascade_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 brine_blue = vec3(0.16, 0.52, 0.76);
                        vec3 silt_tint = vec3(0.42, 0.48, 0.54);
                        vec3 rime_spark = vec3(0.90, 0.98, 1.00);

                        float foam = smoothstep(0.10, 0.78, h0 + u_shard_burst01 * 0.42);
                        vec3 col = mix(brine_blue, silt_tint, u_turbidity01 * 0.55);
                        col = mix(col, rime_spark, foam * 0.75);

                        ALBEDO = col;
                        ALPHA = clamp(0.62 + (foam * 0.28) + (u_shard_burst01 * 0.15), 0.55, 0.95);
                        ROUGHNESS = 0.12;
                        SPECULAR = 0.92;
                        EMISSION = rime_spark * (0.16 + 0.48 * u_flow01 + 0.65 * u_shard_burst01);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound ArrayMesh Builders (Zero BoxMesh/SphereMesh/CylinderMesh)
    // =========================================================================

    private static ArrayMesh BuildGlacialSluiceFlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float len = GlacialBrineSluiceEngine.DefaultChannelLengthMeters;
        float halfW = GlacialBrineSluiceEngine.DefaultChannelWidthMeters * 0.5f;
        float wallT = 0.22f;
        float wallH = 0.78f;
        float drop = MathF.Sin(GlacialBrineSluiceEngine.DefaultSluiceSlopeRad) * len;

        // Sloped rock-salt & glacier-granite flume segments + bottom density-sorting riffle bars
        const int segs = 9;
        for (int s = 0; s < segs; s++)
        {
            float t0 = s / (float)segs;
            float t1 = (s + 1) / (float)segs;
            float z0 = t0 * len;
            float z1 = t1 * len;
            float y0 = -t0 * drop;
            float y1 = -t1 * drop;
            float yMid = (y0 + y1) * 0.5f;

            // Flume bed slab
            AddSluiceCwBox(st, new GVector3(-halfW - wallT, yMid - 0.18f, z0), new GVector3(halfW + wallT, yMid + 0.04f, z1));
            // Left and right sluice cheek walls
            AddSluiceCwBox(st, new GVector3(-halfW - wallT, yMid + 0.04f, z0), new GVector3(-halfW, yMid + wallH, z1));
            AddSluiceCwBox(st, new GVector3(halfW, yMid + 0.04f, z0), new GVector3(halfW + wallT, yMid + wallH, z1));

            // Transverse riffle cleats inside the middle ore-sorting flume reach
            if (s >= 1 && s <= 5)
            {
                float rz = (z0 + z1) * 0.5f;
                AddSluiceCwBox(st, new GVector3(-halfW + 0.02f, yMid + 0.04f, rz - 0.06f), new GVector3(halfW - 0.02f, yMid + 0.17f, rz + 0.06f));
            }
        }

        // Elevated dwarven gate stanchions & crosshead beam near head gate (Z ~ 0.42)
        AddSluiceCwBox(st, new GVector3(-halfW - wallT, 0.04f, 0.28f), new GVector3(-halfW + 0.06f, 1.72f, 0.56f));
        AddSluiceCwBox(st, new GVector3(halfW - 0.06f, 0.04f, 0.28f), new GVector3(halfW + wallT, 1.72f, 0.56f));
        AddSluiceCwBox(st, new GVector3(-halfW - wallT - 0.06f, 1.56f, 0.26f), new GVector3(halfW + wallT + 0.06f, 1.78f, 0.58f));

        // Weir sill block at 68% channel length
        float weirZ = len * 0.68f;
        float weirY = -drop * 0.68f;
        AddSluiceCwBox(st, new GVector3(-halfW, weirY + 0.04f, weirZ - 0.12f), new GVector3(halfW, weirY + 0.34f, weirZ + 0.12f));

        return st.Commit();
    }

    private static ArrayMesh BuildGlacialSluiceGateLeafArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float halfW = GlacialBrineSluiceEngine.DefaultChannelWidthMeters * 0.5f;
        // Mithril-bound sluice gate leaf + central worm-screw stem & handwheel hub
        AddSluiceCwBox(st, new GVector3(-halfW + 0.02f, -0.22f, -0.06f), new GVector3(halfW - 0.02f, 0.68f, 0.06f));
        AddSluiceCwBox(st, new GVector3(-0.07f, 0.68f, -0.07f), new GVector3(0.07f, 1.48f, 0.07f));
        AddSluiceCwOctagonalFrustum(st, new GVector3(0.0f, 1.48f, 0.0f), 0.0f, 0.12f, 0.24f, 0.22f, 8, true);
        return st.Commit();
    }

    private static ArrayMesh BuildGlacialWeirRimeCrustArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted crystalline rime-ice weir collar & frost needle spires
        AddSluiceCwBox(st, new GVector3(-0.56f, -0.06f, -0.22f), new GVector3(0.56f, 0.24f, 0.22f));
        AddSluiceCwOctagonalFrustum(st, new GVector3(-0.34f, 0.22f, 0.0f), 0.0f, 0.42f, 0.18f, 0.03f, 6, true);
        AddSluiceCwOctagonalFrustum(st, new GVector3(0.0f, 0.22f, 0.04f), 0.0f, 0.50f, 0.21f, 0.03f, 6, true);
        AddSluiceCwOctagonalFrustum(st, new GVector3(0.34f, 0.22f, -0.03f), 0.0f, 0.40f, 0.18f, 0.03f, 6, true);
        return st.Commit();
    }

    private static ArrayMesh BuildGlacialSlurryStreamArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float len = GlacialBrineSluiceEngine.DefaultChannelLengthMeters;
        float halfW = GlacialBrineSluiceEngine.DefaultChannelWidthMeters * 0.46f;
        float drop = MathF.Sin(GlacialBrineSluiceEngine.DefaultSluiceSlopeRad) * len;

        const int segs = 8;
        for (int s = 0; s < segs; s++)
        {
            float t0 = s / (float)segs;
            float t1 = (s + 1) / (float)segs;
            float z0 = t0 * len;
            float z1 = t1 * len;
            float yMid = -((t0 + t1) * 0.5f) * drop;
            AddSluiceCwBox(st, new GVector3(-halfW, yMid - 0.12f, z0), new GVector3(halfW, yMid + 0.12f, z1));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildGlacialSpillwayIceSheetArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Sloped crystalline spillway ice apron
        AddSluiceCwBox(st, new GVector3(-0.62f, -0.08f, -1.10f), new GVector3(0.62f, 0.18f, 1.10f));
        AddSluiceCwOctagonalFrustum(st, new GVector3(-0.42f, 0.14f, 0.78f), 0.0f, 0.34f, 0.14f, 0.02f, 6, true);
        AddSluiceCwOctagonalFrustum(st, new GVector3(0.42f, 0.14f, 0.82f), 0.0f, 0.32f, 0.14f, 0.02f, 6, true);
        return st.Commit();
    }

    private static ArrayMesh BuildGlacialSpillwayPlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit parabolic brine spillway cascade + crystalline rime spray
        AddSluiceCwBox(st, new GVector3(-0.48f, -0.36f, 0.0f), new GVector3(0.48f, 0.10f, 0.46f));
        AddSluiceCwBox(st, new GVector3(-0.58f, -1.00f, 0.46f), new GVector3(0.58f, -0.24f, 1.00f));
        AddSluiceCwOctagonalFrustum(st, new GVector3(0.0f, -0.55f, 0.55f), 0.0f, 0.45f, 0.24f, 0.05f, 6, true);
        return st.Commit();
    }

    private static void AddSluiceCwOctagonalFrustum(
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

            AddSluiceCwQuad(
                st,
                v0, new GVector2(u0, y0),
                v1, new GVector2(u1, y0),
                v2, new GVector2(u1, y1),
                v3, new GVector2(u0, y1),
                outward);

            if (capTop)
            {
                var topCenter = center + new GVector3(0.0f, y1, 0.0f);
                AddSluiceCwTriangle(
                    st,
                    topCenter, new GVector2(0.5f, 0.5f),
                    v3, new GVector2(u0, 1.0f),
                    v2, new GVector2(u1, 1.0f),
                    GVector3.Up);
            }
        }
    }

    private static void AddSluiceCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddSluiceCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddSluiceCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddSluiceCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddSluiceCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddSluiceCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddSluiceCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddSluiceCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddSluiceCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddSluiceCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddSluiceCwTriangle(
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
