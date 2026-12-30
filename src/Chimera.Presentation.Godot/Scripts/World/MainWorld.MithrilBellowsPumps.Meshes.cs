using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureBellowsPumpVisualRoot()
    {
        if (_bellowsPumpRoot == null)
        {
            _bellowsPumpRoot = new Node3D { Name = "MithrilBellowsPumpsRoot" };
            AddChild(_bellowsPumpRoot);
        }

        _bellowsFrameMesh ??= BuildBellowsPumpFrameArrayMesh();
        _bellowsWalkingBeamMesh ??= BuildBellowsWalkingBeamArrayMesh();
        _bellowsChamberMesh ??= BuildBellowsAccordionChamberArrayMesh();
        _bellowsClackFlapMesh ??= BuildBellowsClackFlapArrayMesh();
        _bellowsAirVesselMesh ??= BuildBellowsAirVesselDomeArrayMesh();
        _bellowsDischargeJetMesh ??= BuildBellowsDischargeJetArrayMesh();
    }

    private void EnsureBellowsPumpVisual(int idx)
    {
        if (_bellowsNodeRoots[idx] != null) return;

        var root = new Node3D { Name = $"MithrilBellowsPump_{idx}" };
        _bellowsPumpRoot!.AddChild(root);

        ShaderMaterial frameMat = CreateBellowsBasaltCollarMaterial();
        _bellowsFrameMaterials[idx] = frameMat;

        var frameMesh = new MeshInstance3D
        {
            Name = "DwarvenBasaltShaftCollar",
            Mesh = _bellowsFrameMesh,
            MaterialOverride = frameMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(frameMesh);

        ShaderMaterial beamMat = CreateBellowsWalkingBeamMaterial();
        _bellowsBeamMaterials[idx] = beamMat;

        var beamMesh = new MeshInstance3D
        {
            Name = "CounterweightWalkingBeam",
            Mesh = _bellowsWalkingBeamMesh,
            MaterialOverride = beamMat,
            Position = new GVector3(0.0f, 1.88f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(beamMesh);

        ShaderMaterial chamberMat = CreateBellowsLeatherMithrilMaterial();
        _bellowsChamberMaterials[idx] = chamberMat;

        var upperChamber = new MeshInstance3D
        {
            Name = "UpperMithrilLeatherBellows",
            Mesh = _bellowsChamberMesh,
            MaterialOverride = chamberMat,
            Position = new GVector3(-0.34f, 0.56f, 0.46f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(upperChamber);

        var lowerChamber = new MeshInstance3D
        {
            Name = "LowerMithrilLeatherBellows",
            Mesh = _bellowsChamberMesh,
            MaterialOverride = chamberMat,
            Position = new GVector3(0.34f, 0.56f, 0.46f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(lowerChamber);

        var suctUpperFlap = new MeshInstance3D
        {
            Name = "SuctionUpperClackFlap",
            Mesh = _bellowsClackFlapMesh,
            MaterialOverride = beamMat,
            Position = new GVector3(-0.34f, 0.44f, 0.12f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(suctUpperFlap);

        var discUpperFlap = new MeshInstance3D
        {
            Name = "DischargeUpperClackFlap",
            Mesh = _bellowsClackFlapMesh,
            MaterialOverride = beamMat,
            Position = new GVector3(-0.34f, 0.68f, 0.78f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(discUpperFlap);

        var suctLowerFlap = new MeshInstance3D
        {
            Name = "SuctionLowerClackFlap",
            Mesh = _bellowsClackFlapMesh,
            MaterialOverride = beamMat,
            Position = new GVector3(0.34f, 0.44f, 0.12f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(suctLowerFlap);

        var discLowerFlap = new MeshInstance3D
        {
            Name = "DischargeLowerClackFlap",
            Mesh = _bellowsClackFlapMesh,
            MaterialOverride = beamMat,
            Position = new GVector3(0.34f, 0.68f, 0.78f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(discLowerFlap);

        ShaderMaterial vesselMat = CreateBellowsAirVesselDomeMaterial();
        _bellowsAirVesselMaterials[idx] = vesselMat;

        var airVessel = new MeshInstance3D
        {
            Name = "MithrilAirVesselSurgeDome",
            Mesh = _bellowsAirVesselMesh,
            MaterialOverride = vesselMat,
            Position = new GVector3(0.0f, 0.88f, 1.02f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(airVessel);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 3.25f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 20,
            OutlineSize = 4,
            Modulate = new GColor(0.62f, 0.88f, 1.00f)
        };
        root.AddChild(label);

        _bellowsNodeRoots[idx] = root;
        _bellowsFrameMeshes[idx] = frameMesh;
        _bellowsBeamMeshes[idx] = beamMesh;
        _bellowsUpperMeshes[idx] = upperChamber;
        _bellowsLowerMeshes[idx] = lowerChamber;
        _bellowsSuctionUpperFlaps[idx] = suctUpperFlap;
        _bellowsDischargeUpperFlaps[idx] = discUpperFlap;
        _bellowsSuctionLowerFlaps[idx] = suctLowerFlap;
        _bellowsDischargeLowerFlaps[idx] = discLowerFlap;
        _bellowsAirVesselMeshes[idx] = airVessel;
        _bellowsLabels[idx] = label;
    }

    private void EnsureBellowsDischargeJetVisual(int plumeIdx)
    {
        if (_bellowsJetMeshes[plumeIdx] != null) return;

        ShaderMaterial jetMat = CreateBellowsDischargeJetMaterial();
        _bellowsJetMaterials[plumeIdx] = jetMat;

        var jetMesh = new MeshInstance3D
        {
            Name = $"BellowsDischargeJet_{plumeIdx}",
            Mesh = _bellowsDischargeJetMesh,
            MaterialOverride = jetMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _bellowsPumpRoot!.AddChild(jetMesh);
        _bellowsJetMeshes[plumeIdx] = jetMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateBellowsBasaltCollarMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_silt_fouling01 = 0.05;
                    uniform float u_wetness01 = 0.75;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float collar_stone_h(vec3 p) {
                        float ashlar = 0.34 * (0.5 + 0.5 * sin(p.x * 14.0) * cos(p.z * 14.0));
                        float strata = 0.28 * sin(p.y * 22.0 + p.x * 5.0);
                        float grain = 0.16 * sin(p.x * 58.0) * cos(p.y * 54.0) * sin(p.z * 56.0);
                        float sump_ripple = 0.10 * sin(p.y * 18.0 - u_sim_time * 3.2);
                        return ashlar + strata + grain + sump_ripple;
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
                        float h0 = collar_stone_h(v_local_pos);
                        float hx = collar_stone_h(v_local_pos + vec3(0.006, 0.0, 0.0));
                        float hy = collar_stone_h(v_local_pos + vec3(0.0, 0.006, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.6));

                        // Hue-shifted masonry ramp: deep slate-violet crevice -> warm granite ridge -> wet sump sheen -> ochre silt crust
                        vec3 crevice_col = vec3(0.10, 0.11, 0.18);
                        vec3 ridge_col = vec3(0.35, 0.36, 0.33);
                        vec3 wet_col = vec3(0.16, 0.25, 0.30);
                        vec3 silt_col = vec3(0.34, 0.24, 0.14);

                        vec3 base_col = mix(crevice_col, ridge_col, smoothstep(0.15, 0.88, h0));
                        float wet_mask = smoothstep(0.85, 0.15, v_local_pos.y) * u_wetness01;
                        base_col = mix(base_col, wet_col, wet_mask * 0.55);
                        base_col = mix(base_col, silt_col, u_silt_fouling01 * 0.78);

                        ALBEDO = base_col;
                        ROUGHNESS = mix(0.88, 0.22, wet_mask * 0.80);
                        SPECULAR = mix(0.36, 0.78, wet_mask);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBellowsWalkingBeamMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_drive_power01 = 0.80;
                    uniform float u_hammer01 = 0.05;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float wrought_mithril_h(vec3 p) {
                        float rivet_grid = 0.30 * max(0.0, sin(p.z * 28.0) * cos(p.y * 28.0));
                        float forge_hammer = 0.26 * sin(p.x * 42.0 + cos(p.z * 36.0) * 1.3);
                        float micro_grain = 0.15 * sin(p.x * 76.0) * cos(p.y * 72.0);
                        return rivet_grid + forge_hammer + micro_grain;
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
                        float h0 = wrought_mithril_h(v_local_pos);
                        float hx = wrought_mithril_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = wrought_mithril_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 iron_shadow = vec3(0.14, 0.15, 0.22);
                        vec3 mithril_highlight = vec3(0.66, 0.78, 0.86);
                        vec3 bronze_trim = vec3(0.68, 0.50, 0.24);

                        float edge_mask = smoothstep(0.15, 0.82, h0);
                        vec3 col = mix(iron_shadow, mithril_highlight, edge_mask);
                        float trim_band = smoothstep(0.6, 1.1, abs(v_local_pos.z));
                        col = mix(col, bronze_trim, trim_band * 0.45);

                        ALBEDO = col;
                        METALLIC = 0.74;
                        ROUGHNESS = mix(0.46, 0.22, edge_mask);
                        EMISSION = vec3(0.32, 0.72, 0.96) * (0.08 + 0.35 * u_drive_power01) +
                                   vec3(0.95, 0.42, 0.15) * (u_hammer01 * 0.65);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBellowsLeatherMithrilMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_compression01 = 0.50;
                    uniform float u_seal_integrity01 = 1.00;
                    uniform float u_silt_fouling01 = 0.05;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float leather_pleat_h(vec3 p) {
                        float pleat = 0.52 * sin(p.y * 34.0);
                        float hide_pore = 0.18 * sin(p.x * 66.0 + sin(p.z * 58.0)) * cos(p.y * 44.0);
                        float hoop_rib = 0.24 * smoothstep(0.75, 0.98, abs(sin(p.y * 17.0)));
                        return pleat + hide_pore + hoop_rib;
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
                        float h0 = leather_pleat_h(v_local_pos);
                        float hx = leather_pleat_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = leather_pleat_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.5)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.5));

                        // Hue-shifted oiled leather & silver-mithril hoop ramp
                        vec3 hide_crease = vec3(0.16, 0.08, 0.06);
                        vec3 hide_oiled = vec3(0.46, 0.26, 0.14);
                        vec3 mithril_hoop = vec3(0.72, 0.84, 0.94);
                        vec3 silt_stain = vec3(0.32, 0.25, 0.16);

                        float hoop_mask = smoothstep(0.76, 0.96, abs(sin(v_local_pos.y * 17.0)));
                        vec3 col = mix(hide_crease, hide_oiled, smoothstep(-0.4, 0.65, h0));
                        col = mix(col, mithril_hoop, hoop_mask * u_seal_integrity01);
                        col = mix(col, silt_stain, u_silt_fouling01 * 0.55);

                        ALBEDO = col;
                        METALLIC = mix(0.08, 0.82, hoop_mask);
                        ROUGHNESS = mix(0.58, 0.20, hoop_mask);
                        EMISSION = vec3(0.12, 0.35, 0.55) * hoop_mask * (0.15 + 0.35 * u_compression01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBellowsAirVesselDomeMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_pressure01 = 0.45;
                    uniform float u_damping01 = 0.80;
                    uniform float u_hammer01 = 0.05;
                    uniform float u_sim_time = 0.0;

                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float vessel_dome_h(vec3 p) {
                        float seam = 0.32 * smoothstep(0.80, 0.98, abs(sin(p.y * 20.0)) + abs(sin(atan(p.z, p.x) * 6.0)) * 0.5);
                        float hammered = 0.22 * sin(p.x * 48.0) * cos(p.y * 44.0) * sin(p.z * 48.0);
                        return seam + hammered;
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
                        float h0 = vessel_dome_h(v_local_pos);
                        float hx = vessel_dome_h(v_local_pos + vec3(0.005, 0.0, 0.0));
                        float hy = vessel_dome_h(v_local_pos + vec3(0.0, 0.005, 0.0));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.0)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.0));

                        vec3 deep_mithril = vec3(0.24, 0.34, 0.44);
                        vec3 bright_mithril = vec3(0.76, 0.90, 0.98);
                        vec3 rune_band = mix(vec3(0.25, 0.85, 0.95), vec3(0.98, 0.38, 0.14), u_hammer01);

                        vec3 col = mix(deep_mithril, bright_mithril, smoothstep(-0.15, 0.72, h0));
                        float band_mask = smoothstep(0.65, 0.95, abs(sin(v_local_pos.y * 14.0)));

                        ALBEDO = col;
                        METALLIC = 0.86;
                        ROUGHNESS = mix(0.32, 0.14, u_pressure01);
                        float pulse = 0.75 + 0.25 * sin(u_sim_time * 6.0);
                        EMISSION = rune_band * band_mask * (0.25 + 1.15 * u_pressure01 + 0.85 * u_hammer01) * pulse * (0.5 + 0.5 * u_damping01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBellowsDischargeJetMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_flow01 = 0.65;
                    uniform float u_silt_turbidity01 = 0.15;
                    uniform float u_mist01 = 0.10;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float water_jet_h(vec3 p, vec2 uv) {
                        float stream = 0.44 * sin(uv.y * 28.0 - u_sim_time * (6.0 + 9.0 * u_flow01));
                        float curl = 0.24 * cos(p.x * 36.0 + sin(p.z * 32.0));
                        return stream + curl;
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
                        float h0 = water_jet_h(v_local_pos, v_uv);
                        float hx = water_jet_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = water_jet_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 deep_water = vec3(0.10, 0.34, 0.56);
                        vec3 foam_crest = vec3(0.84, 0.95, 1.00);
                        vec3 silt_water = vec3(0.36, 0.28, 0.16);

                        float foam_mask = smoothstep(0.10, 0.78, h0 + (u_mist01 * 0.35));
                        vec3 water_col = mix(deep_water, silt_water, u_silt_turbidity01 * 0.75);
                        ALBEDO = mix(water_col, foam_crest, foam_mask * 0.68);
                        ROUGHNESS = 0.14;
                        SPECULAR = 0.85;
                        EMISSION = foam_crest * foam_mask * (0.20 + 0.55 * u_flow01);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound ArrayMesh Builders (Zero BoxMesh/SphereMesh/CylinderMesh)
    // =========================================================================

    private static ArrayMesh BuildBellowsPumpFrameArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Basalt shaft collar plinth & deep-shaft suction sump standpipe
        AddBellowsCwBox(st, new GVector3(-1.15f, 0.0f, -1.25f), new GVector3(1.15f, 0.42f, 1.35f));
        AddBellowsCwBox(st, new GVector3(-0.92f, 0.42f, -0.22f), new GVector3(-0.68f, 1.98f, 0.22f));
        AddBellowsCwBox(st, new GVector3(0.68f, 0.42f, -0.22f), new GVector3(0.92f, 1.98f, 0.22f));

        // Vertical shaft riser pipe dropping into deep sump & discharge spout manifold
        AddOctagonalBellowsFrustumCw(st, new GVector3(0.0f, -1.20f, -0.82f), 0.0f, 1.95f, 0.24f, 0.22f, 8, true);
        AddBellowsCwBox(st, new GVector3(-0.52f, 1.28f, 0.92f), new GVector3(0.52f, 1.62f, 1.48f));
        return st.Commit();
    }

    private static ArrayMesh BuildBellowsWalkingBeamArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Trunnion hub, main walking beam spar, counterweight block (aft), and bellows crosshead yoke (fore)
        AddBellowsCwBox(st, new GVector3(-0.74f, -0.14f, -0.16f), new GVector3(0.74f, 0.14f, 0.16f));
        AddBellowsCwBox(st, new GVector3(-0.18f, -0.12f, -1.45f), new GVector3(0.18f, 0.16f, 1.05f));
        AddBellowsCwBox(st, new GVector3(-0.46f, -0.46f, -1.58f), new GVector3(0.46f, 0.22f, -0.96f));
        AddBellowsCwBox(st, new GVector3(-0.54f, -0.28f, 0.34f), new GVector3(0.54f, 0.08f, 0.62f));
        return st.Commit();
    }

    private static ArrayMesh BuildBellowsAccordionChamberArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit-height pleated leather-and-mithril bellows cylinder (3 accordion tiers)
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.00f, 0.18f, 0.30f, 0.36f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.18f, 0.34f, 0.36f, 0.28f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.34f, 0.52f, 0.28f, 0.36f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.52f, 0.68f, 0.36f, 0.28f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.68f, 0.86f, 0.28f, 0.36f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.86f, 1.00f, 0.36f, 0.26f, 8, true);
        return st.Commit();
    }

    private static ArrayMesh BuildBellowsClackFlapArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Hinged bronze-and-leather clack-valve check flap leaf (pivots around local X axis at Z=0)
        AddBellowsCwBox(st, new GVector3(-0.16f, -0.04f, 0.0f), new GVector3(0.16f, 0.04f, 0.24f));
        return st.Commit();
    }

    private static ArrayMesh BuildBellowsAirVesselDomeArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Riveted mithril air-vessel surge dome
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.0f, 0.55f, 0.36f, 0.36f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.55f, 0.86f, 0.36f, 0.24f, 8, false);
        AddOctagonalBellowsFrustumCw(st, GVector3.Zero, 0.86f, 1.04f, 0.24f, 0.07f, 8, true);
        return st.Commit();
    }

    private static ArrayMesh BuildBellowsDischargeJetArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Unit parabolic spout discharge water stream
        AddBellowsCwBox(st, new GVector3(-0.42f, -0.35f, 0.0f), new GVector3(0.42f, 0.12f, 0.45f));
        AddBellowsCwBox(st, new GVector3(-0.52f, -1.00f, 0.45f), new GVector3(0.52f, -0.25f, 1.00f));
        return st.Commit();
    }

    private static void AddOctagonalBellowsFrustumCw(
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

            AddBellowsCwQuad(
                st,
                v0, new GVector2(u0, y0),
                v1, new GVector2(u1, y0),
                v2, new GVector2(u1, y1),
                v3, new GVector2(u0, y1),
                outward);

            if (capTop)
            {
                var topCenter = center + new GVector3(0.0f, y1, 0.0f);
                AddBellowsCwTriangle(
                    st,
                    topCenter, new GVector2(0.5f, 0.5f),
                    v3, new GVector2(u0, 1.0f),
                    v2, new GVector2(u1, 1.0f),
                    GVector3.Up);
            }
        }
    }

    private static void AddBellowsCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddBellowsCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddBellowsCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddBellowsCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddBellowsCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddBellowsCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddBellowsCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddBellowsCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddBellowsCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddBellowsCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddBellowsCwTriangle(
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
