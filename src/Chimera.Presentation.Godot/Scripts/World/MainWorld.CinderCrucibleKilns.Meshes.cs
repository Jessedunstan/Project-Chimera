using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureCinderKilnVisualRoot()
    {
        if (_cinderKilnRoot == null)
        {
            _cinderKilnRoot = new Node3D { Name = "CinderCrucibleKilnsRoot" };
            AddChild(_cinderKilnRoot);
        }

        _cinderDomeMesh ??= BuildCinderKilnDomeArrayMesh();
        _cinderShutterMesh ??= BuildTuyereShutterArrayMesh();
        _cinderCupelMesh ??= BuildSlagCupelArrayMesh();
        _cinderGlazeVesselMesh ??= BuildGlazeVesselArrayMesh();
        _cinderFluePlumeMesh ??= BuildFluePlumeArrayMesh();
    }

    private void EnsureCinderKilnVisual(int idx)
    {
        if (_cinderKilnRoots[idx] != null) return;

        var kilnRoot = new Node3D { Name = $"CinderCrucibleKiln_{idx}" };
        _cinderKilnRoot!.AddChild(kilnRoot);

        ShaderMaterial brickMat = CreateCinderFirebrickMaterial();
        _cinderBrickMaterials[idx] = brickMat;

        var dome = new MeshInstance3D
        {
            Name = "RefractoryFirebrickDome",
            Mesh = _cinderDomeMesh,
            MaterialOverride = brickMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        kilnRoot.AddChild(dome);

        ShaderMaterial shutterMat = CreateTuyereShutterMaterial();
        _cinderShutterMaterials[idx] = shutterMat;

        var shutter = new MeshInstance3D
        {
            Name = "TuyereDraftShutter",
            Mesh = _cinderShutterMesh,
            MaterialOverride = shutterMat,
            Position = new GVector3(0.0f, 0.50f, 0.94f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        kilnRoot.AddChild(shutter);

        ShaderMaterial cupelMat = CreateSlagCupelMaterial();
        _cinderCupelMaterials[idx] = cupelMat;

        var cupel = new MeshInstance3D
        {
            Name = "RunicSlagCupel",
            Mesh = _cinderCupelMesh,
            MaterialOverride = cupelMat,
            Position = new GVector3(-0.78f, 0.46f, 0.72f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        kilnRoot.AddChild(cupel);

        ShaderMaterial glazeMat = CreateCeramicGlazeMaterial();
        _cinderGlazeMaterials[idx] = glazeMat;

        for (int v = 0; v < 4; v++)
        {
            float vx = 0.78f + ((v % 2) * 0.34f);
            float vz = 0.25f + ((v / 2) * 0.38f);
            var vessel = new MeshInstance3D
            {
                Name = $"GlazeVessel_{v}",
                Mesh = _cinderGlazeVesselMesh,
                MaterialOverride = glazeMat,
                Position = new GVector3(vx, 0.34f, vz),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            kilnRoot.AddChild(vessel);
            _cinderVesselMeshes[idx, v] = vessel;
        }

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 3.85f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 22,
            OutlineSize = 4,
            Modulate = new GColor(1.00f, 0.74f, 0.42f)
        };
        kilnRoot.AddChild(label);

        _cinderKilnRoots[idx] = kilnRoot;
        _cinderDomeMeshes[idx] = dome;
        _cinderShutterMeshes[idx] = shutter;
        _cinderCupelMeshes[idx] = cupel;
        _cinderKilnLabels[idx] = label;
    }

    private void EnsureCinderPlumeVisual(int plumeIdx)
    {
        if (_cinderPlumeMeshes[plumeIdx] != null) return;

        ShaderMaterial plumeMat = CreateFluePlumeMaterial();
        _cinderPlumeMaterials[plumeIdx] = plumeMat;

        var plumeMesh = new MeshInstance3D
        {
            Name = $"CinderFluePlume_{plumeIdx}",
            Mesh = _cinderFluePlumeMesh,
            MaterialOverride = plumeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _cinderKilnRoot!.AddChild(plumeMesh);
        _cinderPlumeMeshes[plumeIdx] = plumeMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateCinderFirebrickMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_brick_heat01 = 0.45;
                    uniform float u_ash_clog01 = 0.08;
                    uniform float u_quench01 = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float refractory_brick_h(vec3 p) {
                        float row = floor(p.y * 6.5);
                        float stagger = mod(row, 2.0) * 0.5;
                        float fx = fract((p.x + p.z) * 2.4 + stagger);
                        float fy = fract(p.y * 6.5);
                        float mortar = smoothstep(0.0, 0.08, fx) * smoothstep(1.0, 0.92, fx) *
                                       smoothstep(0.0, 0.10, fy) * smoothstep(1.0, 0.90, fy);
                        float kiln_grain = 0.18 * sin(p.x * 58.0) * cos(p.y * 54.0) * sin(p.z * 62.0);
                        float spall_pit = 0.14 * cos(p.x * 24.0 + p.z * 21.0) * sin(p.y * 19.0);
                        return (mortar * 0.68) + kiln_grain + spall_pit;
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
                        float h0 = refractory_brick_h(v_local_pos);
                        float hx = refractory_brick_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = refractory_brick_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.6));

                        // Hue-shifted refractory brick ramp: cool slate-plum shadow -> warm burnt terracotta -> soot ash
                        vec3 shadow_brick = vec3(0.14, 0.08, 0.11);
                        vec3 terracotta_brick = vec3(0.56, 0.24, 0.13);
                        vec3 ash_dust = vec3(0.24, 0.23, 0.25);
                        vec3 brick_col = mix(shadow_brick, terracotta_brick, smoothstep(0.18, 0.85, h0));
                        float soot_zone = smoothstep(1.9, 3.1, v_local_pos.y) * (0.35 + 0.65 * u_ash_clog01);
                        brick_col = mix(brick_col, ash_dust, clamp(soot_zone, 0.0, 0.82));
                        brick_col = mix(brick_col, vec3(0.42, 0.48, 0.56), u_quench01 * 0.35);

                        ALBEDO = brick_col;
                        ROUGHNESS = mix(0.88, 0.58, smoothstep(0.25, 0.9, h0));
                        SPECULAR = 0.42;

                        // Incandescent firemouth & mortar joint heat glow
                        float mortar_seam = 1.0 - smoothstep(0.20, 0.52, h0);
                        float hearth_band = smoothstep(1.45, 0.22, v_local_pos.y);
                        float flicker = 0.84 + 0.16 * sin(u_sim_time * 6.2 + v_local_pos.x * 5.0);
                        vec3 ember_ramp = mix(vec3(0.88, 0.22, 0.04), vec3(1.00, 0.72, 0.24), u_brick_heat01);
                        float glow_mask = clamp((hearth_band * 0.75) + (mortar_seam * 0.45), 0.0, 1.0);
                        EMISSION = ember_ramp * glow_mask * pow(u_brick_heat01, 1.35) * 1.45 * flicker;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTuyereShutterMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_shutter_open01 = 0.75;
                    uniform float u_brick_heat01 = 0.45;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float shutter_iron_h(vec3 p, vec2 uv) {
                        float louver = 0.45 * (0.5 + 0.5 * cos(p.y * 28.0));
                        float forge_hammer = 0.26 * sin(p.x * 48.0 + cos(p.z * 42.0) * 1.3);
                        float rivet = exp(-length(fract(uv * 3.0) - vec2(0.5)) * 12.0) * 0.35;
                        return louver + forge_hammer + rivet;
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
                        float h0 = shutter_iron_h(v_local_pos, v_uv);
                        float hx = shutter_iron_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = shutter_iron_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 shadow_iron = vec3(0.09, 0.09, 0.12);
                        vec3 bronze_edge = vec3(0.58, 0.38, 0.18);
                        ALBEDO = mix(shadow_iron, bronze_edge, smoothstep(0.35, 0.92, h0));
                        ROUGHNESS = mix(0.62, 0.28, smoothstep(0.35, 0.92, h0));
                        METALLIC = 0.78;
                        SPECULAR = 0.70;
                        EMISSION = vec3(1.0, 0.38, 0.08) * u_brick_heat01 * (0.25 + 0.75 * u_shutter_open01) * 0.65;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateSlagCupelMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_brick_heat01 = 0.45;
                    uniform float u_molten01 = 0.35;
                    uniform float u_slag_sep01 = 0.25;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float cupel_vessel_h(vec3 p) {
                        float rib = 0.38 * (0.5 + 0.5 * sin(atan(p.z, p.x) * 8.0));
                        float slag_ripple = 0.26 * sin(length(p.xz) * 28.0 - u_sim_time * 2.2);
                        float grain = 0.18 * sin(p.x * 64.0) * cos(p.y * 58.0) * sin(p.z * 64.0);
                        return rib + slag_ripple + grain;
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
                        float h0 = cupel_vessel_h(v_local_pos);
                        float hx = cupel_vessel_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = cupel_vessel_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        // Outer cupel: dark cast bronze; inner pool: stratified runic metal + silicate slag
                        float pool_zone = smoothstep(0.24, 0.38, v_local_pos.y);
                        vec3 cast_bronze = mix(vec3(0.16, 0.12, 0.10), vec3(0.54, 0.36, 0.18), smoothstep(0.15, 0.85, h0));
                        vec3 metal_pool = vec3(1.00, 0.66, 0.18);
                        vec3 glassy_slag = vec3(0.32, 0.28, 0.24);
                        float slag_crust = smoothstep(0.30, 0.72, sin(v_local_pos.x * 14.0 + u_sim_time) * 0.5 + 0.5) * u_slag_sep01;
                        vec3 pool_col = mix(metal_pool, glassy_slag, slag_crust * 0.65);

                        ALBEDO = mix(cast_bronze, pool_col, pool_zone * (0.35 + 0.65 * u_molten01));
                        ROUGHNESS = mix(0.45, 0.18, pool_zone * u_molten01);
                        METALLIC = mix(0.75, 0.35, pool_zone);
                        SPECULAR = 0.72;
                        EMISSION = mix(vec3(0.95, 0.36, 0.08), vec3(1.0, 0.78, 0.30), 1.0 - slag_crust) *
                                   pool_zone * (0.15 + 1.55 * u_molten01) * (0.4 + 0.6 * u_brick_heat01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCeramicGlazeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_vitrify01 = 0.0;
                    uniform float u_luster01 = 0.0;
                    uniform float u_brick_heat01 = 0.45;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float glaze_ceramic_h(vec3 p) {
                        float wheel_ring = 0.42 * (0.5 + 0.5 * sin(p.y * 42.0));
                        float crackle = 0.22 * sin(p.x * 38.0 + p.z * 34.0) * cos(p.y * 32.0);
                        float clay_pore = 0.14 * sin(p.x * 92.0) * cos(p.z * 88.0);
                        return wheel_ring + crackle + clay_pore;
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
                        float h0 = glaze_ceramic_h(v_local_pos);
                        float hx = glaze_ceramic_h(v_local_pos + vec3(0.004, 0.0, 0.0));
                        float hy = glaze_ceramic_h(v_local_pos + vec3(0.0, 0.004, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        // Hue-shifted clay-to-celadon-ember vitrified glaze ramp
                        vec3 raw_clay = mix(vec3(0.32, 0.20, 0.16), vec3(0.56, 0.40, 0.30), smoothstep(0.15, 0.85, h0));
                        vec3 celadon_glaze = mix(vec3(0.14, 0.36, 0.38), vec3(0.42, 0.78, 0.68), smoothstep(0.15, 0.88, h0));
                        vec3 ember_glaze = vec3(0.95, 0.44, 0.18);
                        vec3 vit_col = mix(celadon_glaze, ember_glaze, smoothstep(0.55, 0.95, v_local_pos.y * 2.2));

                        ALBEDO = mix(raw_clay, vit_col, u_vitrify01);
                        ROUGHNESS = mix(0.86, 0.12, u_vitrify01 * (0.5 + 0.5 * u_luster01));
                        METALLIC = 0.24 * u_luster01;
                        SPECULAR = mix(0.35, 0.92, u_vitrify01);
                        float shimmer = 0.82 + 0.18 * sin(u_sim_time * 3.2 + v_local_pos.y * 12.0);
                        EMISSION = mix(vec3(0.90, 0.34, 0.08), vec3(0.38, 0.92, 0.80), u_luster01) *
                                   (u_brick_heat01 * 0.45 + u_vitrify01 * 0.55) * shimmer * 0.55;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateFluePlumeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_steam01 = 0.0;
                    uniform float u_ash01 = 0.35;
                    uniform float u_flue_heat01 = 0.45;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float plume_billow_h(vec3 p, vec2 uv) {
                        float swirl = 0.48 * (0.5 + 0.5 * sin(uv.y * 22.0 - u_sim_time * 6.5 + sin(uv.x * 18.85)));
                        float puff = 0.32 * cos(p.x * 12.0 + u_sim_time * 3.2) * sin(p.z * 12.0 - u_sim_time * 2.8);
                        return swirl + puff;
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
                        float h0 = plume_billow_h(v_local_pos, v_uv);
                        float hx = plume_billow_h(v_local_pos + vec3(0.01, 0.0, 0.0), v_uv + vec2(0.01, 0.0));
                        float hy = plume_billow_h(v_local_pos + vec3(0.0, 0.01, 0.0), v_uv + vec2(0.0, 0.01));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 soot_ash = mix(vec3(0.14, 0.12, 0.13), vec3(0.32, 0.28, 0.26), smoothstep(0.2, 0.85, h0));
                        vec3 quench_steam = mix(vec3(0.58, 0.68, 0.78), vec3(0.92, 0.95, 0.99), smoothstep(0.2, 0.85, h0));
                        ALBEDO = mix(soot_ash, quench_steam, clamp(u_steam01 * 1.15, 0.0, 1.0));
                        ROUGHNESS = mix(0.88, 0.42, u_steam01);
                        SPECULAR = 0.45;
                        float base_spark = smoothstep(0.55, 0.02, v_uv.y);
                        EMISSION = mix(vec3(0.95, 0.34, 0.08) * u_flue_heat01 * base_spark,
                                       vec3(0.68, 0.84, 0.96) * u_steam01 * 0.75,
                                       clamp(u_steam01, 0.0, 1.0));
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildCinderKilnDomeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal refractory firebrick plinth + beehive dome + ash-flue chimney
        AddOctagonalFrustumCw(st, y0: 0.0f, y1: 0.34f, r0: 1.24f, r1: 1.14f, facets: 8, capTop: true);
        AddOctagonalFrustumCw(st, y0: 0.34f, y1: 1.15f, r0: 1.02f, r1: 0.94f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 1.15f, y1: 1.88f, r0: 0.94f, r1: 0.56f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 1.88f, y1: 2.95f, r0: 0.40f, r1: 0.32f, facets: 8, capTop: true);

        // Front tuyere firemouth collar + glaze side-shelf buttress
        AddCinderKilnCwBox(st, new GVector3(-0.36f, 0.24f, 0.78f), new GVector3(0.36f, 0.88f, 1.04f));
        AddCinderKilnCwBox(st, new GVector3(0.62f, 0.0f, 0.08f), new GVector3(1.32f, 0.34f, 0.84f));
        AddCinderKilnCwBox(st, new GVector3(-1.12f, 0.0f, 0.38f), new GVector3(-0.46f, 0.44f, 1.02f));

        return st.Commit();
    }

    private static ArrayMesh BuildTuyereShutterArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Beveled forged-iron draft shutter gate with horizontal damper rib
        AddCinderKilnCwBox(st, new GVector3(-0.28f, -0.22f, -0.04f), new GVector3(0.28f, 0.22f, 0.04f));
        AddCinderKilnCwBox(st, new GVector3(-0.33f, 0.14f, -0.06f), new GVector3(0.33f, 0.24f, 0.06f));
        return st.Commit();
    }

    private static ArrayMesh BuildSlagCupelArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Flared runic cupel crucible bowl + raised molten slag/metal rim
        AddOctagonalFrustumCw(st, y0: 0.0f, y1: 0.22f, r0: 0.18f, r1: 0.29f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 0.22f, y1: 0.36f, r0: 0.29f, r1: 0.34f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildGlazeVesselArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Turned dwarven ceramic amphora profile (foot -> belly -> shoulder -> glazed neck)
        AddOctagonalFrustumCw(st, y0: 0.0f, y1: 0.14f, r0: 0.07f, r1: 0.12f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 0.14f, y1: 0.30f, r0: 0.12f, r1: 0.08f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 0.30f, y1: 0.40f, r0: 0.08f, r1: 0.10f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static ArrayMesh BuildFluePlumeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit-height billowing plume cone-column
        AddOctagonalFrustumCw(st, y0: 0.0f, y1: 0.35f, r0: 0.45f, r1: 0.85f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 0.35f, y1: 0.78f, r0: 0.85f, r1: 1.00f, facets: 8, capTop: false);
        AddOctagonalFrustumCw(st, y0: 0.78f, y1: 1.00f, r0: 1.00f, r1: 0.35f, facets: 8, capTop: true);
        return st.Commit();
    }

    private static void AddOctagonalFrustumCw(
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

            AddCinderKilnCwQuad(
                st,
                v0, new GVector2(u0, y0),
                v1, new GVector2(u1, y0),
                v2, new GVector2(u1, y1),
                v3, new GVector2(u0, y1),
                outward);

            if (capTop)
            {
                var topCenter = new GVector3(0.0f, y1, 0.0f);
                AddCinderKilnCwTriangle(
                    st,
                    topCenter, new GVector2(0.5f, 0.5f),
                    v3, new GVector2(u0, 1.0f),
                    v2, new GVector2(u1, 1.0f),
                    GVector3.Up);
            }
        }
    }

    private static void AddCinderKilnCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddCinderKilnCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddCinderKilnCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddCinderKilnCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddCinderKilnCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddCinderKilnCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddCinderKilnCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddCinderKilnCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddCinderKilnCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddCinderKilnCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddCinderKilnCwTriangle(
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
