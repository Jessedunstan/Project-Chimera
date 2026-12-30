using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private void EnsureQuicksilverClockVisualRoot()
    {
        if (_quicksilverClockRoot == null)
        {
            _quicksilverClockRoot = new Node3D { Name = "QuicksilverPendulumClocksRoot" };
            AddChild(_quicksilverClockRoot);
        }

        _clockTowerGraniteMesh ??= BuildCarvedGraniteClockTowerArrayMesh();
        _clockPendulumRodMesh ??= BuildClockPendulumRodArrayMesh(length: 1.62f, radius: 0.036f);
        _clockQuicksilverBobMesh ??= BuildQuicksilverBobArrayMesh(radius: 0.175f, height: 0.44f, facets: 10);
        _clockEscapementWheelMesh ??= BuildEscapementWheelArrayMesh(radius: 0.34f, thickness: 0.06f, teeth: 12);
        _clockTorsionDrumMesh ??= BuildTorsionDrumArrayMesh(radius: 0.19f, width: 0.24f, facets: 10);
        _clockCounterweightMesh ??= BuildCounterweightArrayMesh(radius: 0.125f, height: 0.34f, facets: 8);
        _clockDialHandMesh ??= BuildClockDialHandArrayMesh(length: 0.40f, width: 0.045f, thickness: 0.025f);
        _clockBronzeBellMesh ??= BuildBronzeChimeBellArrayMesh(baseRadius: 0.34f, height: 0.54f, facets: 12);
        _clockSyncArcMesh ??= BuildClockSyncArcArrayMesh(segments: 8);
    }

    private void EnsureQuicksilverClockVisual(int idx)
    {
        if (_clockTowerRoots[idx] != null) return;

        var towerRoot = new Node3D { Name = $"QuicksilverClockTower_{idx}" };
        _quicksilverClockRoot!.AddChild(towerRoot);

        ShaderMaterial graniteMat = CreateCarvedGraniteTowerMaterial();
        _clockGraniteMaterials[idx] = graniteMat;

        var towerCase = new MeshInstance3D
        {
            Name = "CarvedGraniteCase",
            Mesh = _clockTowerGraniteMesh,
            MaterialOverride = graniteMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(towerCase);

        ShaderMaterial bronzeMat = CreateBurnishedBronzeEscapementMaterial();
        _clockBronzeMaterials[idx] = bronzeMat;

        ShaderMaterial hgMat = CreateLiquidQuicksilverBobMaterial();
        _clockQuicksilverMaterials[idx] = hgMat;

        ShaderMaterial bellMat = CreateCastBronzeChimeBellMaterial();
        _clockBellMaterials[idx] = bellMat;

        // Articulated pendulum pivot inside open front stone chamber
        var pendulumPivot = new Node3D
        {
            Name = "PendulumPivot",
            Position = new GVector3(0.0f, 2.52f, 0.06f)
        };
        towerRoot.AddChild(pendulumPivot);

        var pendulumRod = new MeshInstance3D
        {
            Name = "PendulumSuspensionRod",
            Mesh = _clockPendulumRodMesh,
            MaterialOverride = bronzeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        pendulumPivot.AddChild(pendulumRod);

        var quicksilverBob = new MeshInstance3D
        {
            Name = "LiquidQuicksilverBob",
            Mesh = _clockQuicksilverBobMesh,
            MaterialOverride = hgMat,
            Position = new GVector3(0.0f, -1.62f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        pendulumPivot.AddChild(quicksilverBob);

        // Anchor-escapement gear wheel visible at upper chamber crown
        var escapementWheel = new MeshInstance3D
        {
            Name = "AnchorEscapementWheel",
            Mesh = _clockEscapementWheelMesh,
            MaterialOverride = bronzeMat,
            Position = new GVector3(0.0f, 2.66f, 0.34f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(escapementWheel);

        // Torsion-spring drum & descending counterweight
        var torsionDrum = new MeshInstance3D
        {
            Name = "TorsionSpringDrum",
            Mesh = _clockTorsionDrumMesh,
            MaterialOverride = bronzeMat,
            Position = new GVector3(0.46f, 2.38f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(torsionDrum);

        var counterweight = new MeshInstance3D
        {
            Name = "TorsionCounterweight",
            Mesh = _clockCounterweightMesh,
            MaterialOverride = bronzeMat,
            Position = new GVector3(0.46f, 1.65f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(counterweight);

        // Dwarven watch face hands mounted on the upper granite dial face
        var minuteHand = new MeshInstance3D
        {
            Name = "WatchMinuteHand",
            Mesh = _clockDialHandMesh,
            MaterialOverride = bronzeMat,
            Position = new GVector3(0.0f, 3.18f, 0.64f),
            Scale = new GVector3(0.85f, 1.0f, 1.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(minuteHand);

        var hourHand = new MeshInstance3D
        {
            Name = "WatchHourHand",
            Mesh = _clockDialHandMesh,
            MaterialOverride = bronzeMat,
            Position = new GVector3(0.0f, 3.18f, 0.67f),
            Scale = new GVector3(1.15f, 0.68f, 1.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(hourHand);

        // Cast bronze tower bell suspended inside the open belfry cupola
        var bronzeBell = new MeshInstance3D
        {
            Name = "BronzeChimeBell",
            Mesh = _clockBronzeBellMesh,
            MaterialOverride = bellMat,
            Position = new GVector3(0.0f, 4.18f, 0.0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        towerRoot.AddChild(bronzeBell);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 5.15f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 21,
            OutlineSize = 4,
            Modulate = new GColor(0.76f, 0.90f, 1.00f)
        };
        towerRoot.AddChild(label);

        _clockTowerRoots[idx] = towerRoot;
        _clockPendulumPivots[idx] = pendulumPivot;
        _clockPendulumRods[idx] = pendulumRod;
        _clockQuicksilverBobs[idx] = quicksilverBob;
        _clockEscapementWheels[idx] = escapementWheel;
        _clockTorsionDrums[idx] = torsionDrum;
        _clockCounterweights[idx] = counterweight;
        _clockMinuteHands[idx] = minuteHand;
        _clockHourHands[idx] = hourHand;
        _clockBronzeBells[idx] = bronzeBell;
        _clockLabels[idx] = label;
    }

    private void EnsureQuicksilverSyncLinkVisual(int linkIdx)
    {
        if (_clockSyncLinkMeshes[linkIdx] != null) return;

        ShaderMaterial arcMat = CreateRuneSyncArcMaterial();
        _clockSyncMaterials[linkIdx] = arcMat;

        var arcMesh = new MeshInstance3D
        {
            Name = $"RuneWatchSyncLink_{linkIdx}",
            Mesh = _clockSyncArcMesh,
            MaterialOverride = arcMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _quicksilverClockRoot!.AddChild(arcMesh);

        _clockSyncLinkMeshes[linkIdx] = arcMesh;
    }

    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateCarvedGraniteTowerMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_tremor01 = 0.0;
                    uniform float u_sync_glow01 = 0.35;
                    uniform vec4 u_rune_tint : source_color = vec4(0.76, 0.90, 1.0, 1.0);
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float carved_granite_h(vec3 p, vec2 uv) {
                        float ashlar_course = 0.38 * (0.5 + 0.5 * cos(p.y * 14.0));
                        float chisel_flute = 0.28 * sin(p.x * 26.0 + cos(p.z * 22.0) * 1.1);
                        float quartz_speckle = 0.22 * sin(p.x * 68.0) * cos(p.y * 74.0) * sin(p.z * 64.0);
                        float rune_carving = exp(-abs(fract(p.y * 1.65) - 0.5) * 20.0) * (0.5 + 0.5 * sin(uv.x * 31.415));
                        return ashlar_course + chisel_flute + quartz_speckle + rune_carving * 0.26;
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
                        float h0 = carved_granite_h(v_local_pos, v_uv);
                        float hx = carved_granite_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = carved_granite_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.4));

                        // Hue-shifted dwarven granite ramp: cool slate-indigo shadow -> warm quartz-ochre highlight
                        vec3 slate_shadow = vec3(0.11, 0.12, 0.17);
                        vec3 quartz_crest = vec3(0.42, 0.40, 0.37);
                        vec3 dial_gilt = vec3(0.72, 0.55, 0.26);
                        float dial_band = smoothstep(2.75, 2.95, v_local_pos.y) * smoothstep(3.60, 3.38, v_local_pos.y);
                        float rune_seam = exp(-abs(fract(v_local_pos.y * 1.65) - 0.5) * 20.0);

                        vec3 stone_col = mix(slate_shadow, quartz_crest, smoothstep(0.15, 0.90, h0));
                        ALBEDO = mix(stone_col, dial_gilt, dial_band * rune_seam * 0.65);
                        ROUGHNESS = mix(0.82, 0.44, dial_band * rune_seam);
                        METALLIC = dial_band * rune_seam * 0.45;
                        SPECULAR = 0.54;

                        float pulse = 0.72 + 0.28 * sin(u_sim_time * 3.8 + v_local_pos.y * 2.5);
                        vec3 tremor_amber = vec3(1.0, 0.38, 0.12);
                        vec3 emit_col = mix(u_rune_tint.rgb, tremor_amber, clamp(u_tremor01 * 1.5, 0.0, 1.0));
                        EMISSION = emit_col * rune_seam * (0.14 + 0.95 * u_sync_glow01 + 0.85 * u_tremor01) * pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBurnishedBronzeEscapementMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_wind01 = 0.80;
                    uniform float u_bell_ring01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float bronze_lathe_h(vec3 p, vec2 uv) {
                        float lathe_grooves = 0.40 * (0.5 + 0.5 * cos(length(p.xy) * 54.0 + p.y * 32.0));
                        float hammered = 0.28 * sin(p.x * 46.0) * cos(p.y * 42.0) * sin(p.z * 48.0);
                        float gear_grain = 0.20 * sin(uv.x * 48.0 + uv.y * 36.0);
                        return lathe_grooves + hammered + gear_grain;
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
                        float h0 = bronze_lathe_h(v_local_pos, v_uv);
                        float hx = bronze_lathe_h(v_local_pos + vec3(0.004, 0.0, 0.0), v_uv + vec2(0.004, 0.0));
                        float hy = bronze_lathe_h(v_local_pos + vec3(0.0, 0.004, 0.0), v_uv + vec2(0.0, 0.004));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        // Hue-shifted dwarven bronze ramp: deep umber-copper shadow -> gleaming warm gold-brass crest
                        vec3 umber_bronze = vec3(0.24, 0.14, 0.07);
                        vec3 burnished_gold = vec3(0.88, 0.64, 0.26);
                        ALBEDO = mix(umber_bronze, burnished_gold, smoothstep(0.18, 0.86, h0) * (0.70 + 0.30 * u_wind01));
                        ROUGHNESS = mix(0.40, 0.18, smoothstep(0.20, 0.90, h0));
                        METALLIC = 0.86;
                        SPECULAR = 0.78;
                        EMISSION = vec3(0.95, 0.68, 0.24) * u_bell_ring01 * 0.22;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateLiquidQuicksilverBobMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_hg_fill01 = 0.82;
                    uniform float u_hg_temp01 = 0.32;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float quicksilver_ripple_h(vec3 p, vec2 uv, float t) {
                        float meniscus = 0.44 * (0.5 + 0.5 * sin(p.y * 28.0 - t * 3.2));
                        float mercury_wave = 0.28 * cos(uv.x * 25.132 + sin(p.y * 16.0 + t * 2.4));
                        float vessel_seam = 0.18 * sin(p.x * 64.0) * cos(p.z * 64.0);
                        return meniscus + mercury_wave + vessel_seam;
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
                        float h0 = quicksilver_ripple_h(v_local_pos, v_uv, u_sim_time);
                        float hx = quicksilver_ripple_h(v_local_pos + vec3(0.004, 0.0, 0.0), v_uv + vec2(0.004, 0.0), u_sim_time);
                        float hy = quicksilver_ripple_h(v_local_pos + vec3(0.0, 0.004, 0.0), v_uv + vec2(0.0, 0.004), u_sim_time);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        // Hue-shifted liquid quicksilver ramp: cool violet-steel shadow -> silver-cyan mercury crest
                        vec3 shadow_mercury = vec3(0.26, 0.28, 0.36);
                        vec3 bright_quicksilver = vec3(0.86, 0.92, 0.98);
                        vec3 warm_mercury = vec3(0.95, 0.78, 0.62);
                        vec3 hg_col = mix(shadow_mercury, bright_quicksilver, smoothstep(0.15, 0.88, h0));
                        ALBEDO = mix(hg_col, warm_mercury, u_hg_temp01 * 0.35);
                        ROUGHNESS = mix(0.22, 0.06, smoothstep(0.20, 0.90, h0));
                        METALLIC = 0.94;
                        SPECULAR = 0.92;
                        float fill_band = smoothstep(u_hg_fill01 + 0.08, u_hg_fill01 - 0.08, v_uv.y);
                        EMISSION = bright_quicksilver * fill_band * (0.10 + 0.28 * u_hg_temp01);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCastBronzeChimeBellMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_bell_ring01 = 0.0;
                    uniform vec4 u_rune_tint : source_color = vec4(1.0, 0.82, 0.34, 1.0);
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float cast_bell_h(vec3 p, vec2 uv) {
                        float casting_band = 0.44 * (0.5 + 0.5 * cos(p.y * 44.0));
                        float rune_frieze = 0.30 * sin(uv.x * 50.265) * exp(-abs(uv.y - 0.28) * 14.0);
                        float sand_cast_grain = 0.20 * sin(p.x * 86.0) * cos(p.y * 82.0) * sin(p.z * 88.0);
                        return casting_band + rune_frieze + sand_cast_grain;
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
                        float h0 = cast_bell_h(v_local_pos, v_uv);
                        float hx = cast_bell_h(v_local_pos + vec3(0.004, 0.0, 0.0), v_uv + vec2(0.004, 0.0));
                        float hy = cast_bell_h(v_local_pos + vec3(0.0, 0.004, 0.0), v_uv + vec2(0.0, 0.004));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        // Hue-shifted bell-bronze ramp: patinated umber-teal shadow -> bright resonant gold-bronze lip
                        vec3 patina_shadow = vec3(0.22, 0.20, 0.14);
                        vec3 bell_gold = vec3(0.92, 0.70, 0.30);
                        ALBEDO = mix(patina_shadow, bell_gold, smoothstep(0.16, 0.86, h0));
                        ROUGHNESS = mix(0.46, 0.16, smoothstep(0.20, 0.88, h0));
                        METALLIC = 0.88;
                        SPECULAR = 0.84;

                        float lip_ring = exp(-abs(v_local_pos.y + 0.45) * 10.0);
                        float chime_pulse = 0.65 + 0.35 * sin(u_sim_time * 24.0 + v_uv.x * 12.0);
                        EMISSION = u_rune_tint.rgb * u_bell_ring01 * (0.45 + 1.45 * lip_ring) * chime_pulse;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRuneSyncArcMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_sync_tint : source_color = vec4(0.76, 0.90, 1.0, 1.0);
                    uniform float u_clarity = 0.90;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float sync_harmonic_h(vec3 p, vec2 uv) {
                        float beat = 0.5 + 0.5 * cos(uv.y * 37.699);
                        float spiral = 0.28 * sin(uv.x * 25.132 + uv.y * 20.0);
                        return beat * 0.60 + spiral;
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
                        float h0 = sync_harmonic_h(v_local_pos, v_uv);
                        float hx = sync_harmonic_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = sync_harmonic_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 deep_indigo = vec3(0.16, 0.22, 0.34);
                        vec3 bright_cadence = u_sync_tint.rgb * vec3(1.12, 1.08, 1.02);
                        float cadence_wave = 0.55 + 0.45 * sin(v_uv.y * 28.0 - u_sim_time * 4.8);
                        ALBEDO = mix(deep_indigo, bright_cadence, smoothstep(0.20, 0.88, h0));
                        ROUGHNESS = mix(0.42, 0.16, smoothstep(0.25, 0.90, h0));
                        SPECULAR = 0.74;
                        EMISSION = bright_cadence * u_clarity * cadence_wave * smoothstep(0.24, 0.90, h0);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildCarvedGraniteClockTowerArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped granite anchor plinth
        AddClockTowerCwBox(st, new GVector3(-0.96f, 0.00f, -0.96f), new GVector3(0.96f, 0.32f, 0.96f));
        AddClockTowerCwBox(st, new GVector3(-0.80f, 0.32f, -0.80f), new GVector3(0.80f, 0.56f, 0.80f));

        // Open-front pendulum chamber piers (left, right, back wall) so pendulum & counterweight remain visible
        AddClockTowerCwBox(st, new GVector3(-0.74f, 0.56f, -0.68f), new GVector3(-0.48f, 2.78f, 0.56f));
        AddClockTowerCwBox(st, new GVector3(0.56f, 0.56f, -0.68f), new GVector3(0.76f, 2.78f, 0.56f));
        AddClockTowerCwBox(st, new GVector3(-0.48f, 0.56f, -0.68f), new GVector3(0.56f, 2.78f, -0.34f));

        // Upper watch-dial housing & carved stone dial drum
        AddClockTowerCwBox(st, new GVector3(-0.82f, 2.78f, -0.74f), new GVector3(0.82f, 3.66f, 0.60f));
        AddClockTowerCwBox(st, new GVector3(-0.88f, 3.66f, -0.80f), new GVector3(0.88f, 3.82f, 0.72f));

        // 4 belfry cupola corner pillars surrounding the cast bronze chime bell
        AddClockTowerCwBox(st, new GVector3(-0.66f, 3.82f, -0.66f), new GVector3(-0.46f, 4.54f, -0.46f));
        AddClockTowerCwBox(st, new GVector3(0.46f, 3.82f, -0.66f), new GVector3(0.66f, 4.54f, -0.46f));
        AddClockTowerCwBox(st, new GVector3(-0.66f, 3.82f, 0.46f), new GVector3(-0.46f, 4.54f, 0.66f));
        AddClockTowerCwBox(st, new GVector3(0.46f, 3.82f, 0.46f), new GVector3(0.66f, 4.54f, 0.66f));

        // Stepped dwarven belfry spire cap
        AddClockTowerCwBox(st, new GVector3(-0.78f, 4.54f, -0.78f), new GVector3(0.78f, 4.72f, 0.78f));
        AddClockTowerCwBox(st, new GVector3(-0.52f, 4.72f, -0.52f), new GVector3(0.52f, 4.92f, 0.52f));
        AddClockTowerCwBox(st, new GVector3(-0.24f, 4.92f, -0.24f), new GVector3(0.24f, 5.12f, 0.24f));

        return st.Commit();
    }

    private static ArrayMesh BuildClockPendulumRodArrayMesh(float length, float radius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int facets = 6;
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var v0 = new GVector3(MathF.Cos(a0) * radius, -length, MathF.Sin(a0) * radius);
            var v1 = new GVector3(MathF.Cos(a1) * radius, -length, MathF.Sin(a1) * radius);
            var v2 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);
            var v3 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var outward = new GVector3(MathF.Cos(mid), 0.0f, MathF.Sin(mid)).Normalized();

            AddClockTowerCwQuad(
                st,
                v0, new GVector2(u0, 0.0f),
                v1, new GVector2(u1, 0.0f),
                v2, new GVector2(u1, 1.0f),
                v3, new GVector2(u0, 1.0f),
                outward);
        }

        // Top bronze pivot collar
        AddClockTowerCwBox(st, new GVector3(-0.08f, -0.07f, -0.08f), new GVector3(0.08f, 0.07f, 0.08f));
        return st.Commit();
    }

    private static ArrayMesh BuildQuicksilverBobArrayMesh(float radius, float height, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float halfH = height * 0.5f;
        ReadOnlySpan<float> ringY = stackalloc float[] { -halfH, -halfH * 0.65f, halfH * 0.65f, halfH };
        ReadOnlySpan<float> ringR = stackalloc float[] { radius * 0.72f, radius, radius, radius * 0.72f };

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
                var outward = new GVector3(MathF.Cos(mid), 0.0f, MathF.Sin(mid)).Normalized();

                AddClockTowerCwQuad(
                    st,
                    v0, new GVector2(u0, (y0 + halfH) / height),
                    v1, new GVector2(u1, (y0 + halfH) / height),
                    v2, new GVector2(u1, (y1 + halfH) / height),
                    v3, new GVector2(u0, (y1 + halfH) / height),
                    outward);
            }
        }

        // Top and bottom vessel endcaps
        var topCenter = new GVector3(0.0f, halfH, 0.0f);
        var botCenter = new GVector3(0.0f, -halfH, 0.0f);
        float capR = ringR[0];
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            var t0 = new GVector3(MathF.Cos(a0) * capR, halfH, MathF.Sin(a0) * capR);
            var t1 = new GVector3(MathF.Cos(a1) * capR, halfH, MathF.Sin(a1) * capR);
            AddClockTowerCwTriangle(st, topCenter, new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);

            var b0 = new GVector3(MathF.Cos(a0) * capR, -halfH, MathF.Sin(a0) * capR);
            var b1 = new GVector3(MathF.Cos(a1) * capR, -halfH, MathF.Sin(a1) * capR);
            AddClockTowerCwTriangle(st, botCenter, new GVector2(0.5f, 0.0f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildEscapementWheelArrayMesh(float radius, float thickness, int teeth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hz = thickness * 0.5f;
        float rimR = radius * 0.78f;

        // Toothed rim segments
        for (int i = 0; i < teeth; i++)
        {
            float a0 = (i / (float)teeth) * MathF.Tau;
            float a1 = ((i + 0.5f) / teeth) * MathF.Tau;
            float toothTipR = radius * 1.06f;

            float cx = MathF.Cos(a0) * rimR * 0.85f;
            float cy = MathF.Sin(a0) * rimR * 0.85f;
            float tx = MathF.Cos(a1) * toothTipR;
            float ty = MathF.Sin(a1) * toothTipR;

            AddClockTowerCwBox(
                st,
                new GVector3(MathF.Min(cx, tx) - 0.03f, MathF.Min(cy, ty) - 0.03f, -hz),
                new GVector3(MathF.Max(cx, tx) + 0.03f, MathF.Max(cy, ty) + 0.03f, hz));
        }

        // Hub & cross spokes
        AddClockTowerCwBox(st, new GVector3(-rimR, -0.045f, -hz * 0.8f), new GVector3(rimR, 0.045f, hz * 0.8f));
        AddClockTowerCwBox(st, new GVector3(-0.045f, -rimR, -hz * 0.8f), new GVector3(0.045f, rimR, hz * 0.8f));
        return st.Commit();
    }

    private static ArrayMesh BuildTorsionDrumArrayMesh(float radius, float width, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var v0 = new GVector3(-hw, MathF.Cos(a0) * radius, MathF.Sin(a0) * radius);
            var v1 = new GVector3(-hw, MathF.Cos(a1) * radius, MathF.Sin(a1) * radius);
            var v2 = new GVector3(hw, MathF.Cos(a1) * radius, MathF.Sin(a1) * radius);
            var v3 = new GVector3(hw, MathF.Cos(a0) * radius, MathF.Sin(a0) * radius);
            var outward = new GVector3(0.0f, MathF.Cos(mid), MathF.Sin(mid)).Normalized();

            AddClockTowerCwQuad(
                st,
                v0, new GVector2(u0, 0.0f),
                v1, new GVector2(u1, 0.0f),
                v2, new GVector2(u1, 1.0f),
                v3, new GVector2(u0, 1.0f),
                outward);
        }

        // End flanges
        AddClockTowerCwBox(st, new GVector3(-hw - 0.03f, -radius * 1.15f, -radius * 1.15f), new GVector3(-hw, radius * 1.15f, radius * 1.15f));
        AddClockTowerCwBox(st, new GVector3(hw, -radius * 1.15f, -radius * 1.15f), new GVector3(hw + 0.03f, radius * 1.15f, radius * 1.15f));
        return st.Commit();
    }

    private static ArrayMesh BuildCounterweightArrayMesh(float radius, float height, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hh = height * 0.5f;
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var v0 = new GVector3(MathF.Cos(a0) * radius, -hh, MathF.Sin(a0) * radius);
            var v1 = new GVector3(MathF.Cos(a1) * radius, -hh, MathF.Sin(a1) * radius);
            var v2 = new GVector3(MathF.Cos(a1) * radius, hh, MathF.Sin(a1) * radius);
            var v3 = new GVector3(MathF.Cos(a0) * radius, hh, MathF.Sin(a0) * radius);
            var outward = new GVector3(MathF.Cos(mid), 0.0f, MathF.Sin(mid)).Normalized();

            AddClockTowerCwQuad(
                st,
                v0, new GVector2(u0, 0.0f),
                v1, new GVector2(u1, 0.0f),
                v2, new GVector2(u1, 1.0f),
                v3, new GVector2(u0, 1.0f),
                outward);
        }

        // Top & bottom caps
        var topC = new GVector3(0.0f, hh, 0.0f);
        var botC = new GVector3(0.0f, -hh, 0.0f);
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            var t0 = new GVector3(MathF.Cos(a0) * radius, hh, MathF.Sin(a0) * radius);
            var t1 = new GVector3(MathF.Cos(a1) * radius, hh, MathF.Sin(a1) * radius);
            AddClockTowerCwTriangle(st, topC, new GVector2(0.5f, 1.0f), t0, new GVector2(u0, 1.0f), t1, new GVector2(u1, 1.0f), GVector3.Up);

            var b0 = new GVector3(MathF.Cos(a0) * radius, -hh, MathF.Sin(a0) * radius);
            var b1 = new GVector3(MathF.Cos(a1) * radius, -hh, MathF.Sin(a1) * radius);
            AddClockTowerCwTriangle(st, botC, new GVector2(0.5f, 0.0f), b1, new GVector2(u1, 0.0f), b0, new GVector2(u0, 0.0f), GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildClockDialHandArrayMesh(float length, float width, float thickness)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        float hz = thickness * 0.5f;
        AddClockTowerCwBox(st, new GVector3(-hw, -0.06f, -hz), new GVector3(hw, length * 0.72f, hz));
        AddClockTowerCwBox(st, new GVector3(-hw * 0.45f, length * 0.72f, -hz), new GVector3(hw * 0.45f, length, hz));
        return st.Commit();
    }

    private static ArrayMesh BuildBronzeChimeBellArrayMesh(float baseRadius, float height, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Bell hangs downward from pivot at y = 0 down to flared sound bow at y = -height
        ReadOnlySpan<float> ringY = stackalloc float[] { -height, -height * 0.78f, -height * 0.34f, -height * 0.08f, 0.0f };
        ReadOnlySpan<float> ringR = stackalloc float[] { baseRadius * 1.18f, baseRadius * 0.88f, baseRadius * 0.62f, baseRadius * 0.48f, baseRadius * 0.24f };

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
                var outward = new GVector3(MathF.Cos(mid), 0.22f, MathF.Sin(mid)).Normalized();

                AddClockTowerCwQuad(
                    st,
                    v0, new GVector2(u0, (y0 + height) / height),
                    v1, new GVector2(u1, (y0 + height) / height),
                    v2, new GVector2(u1, (y1 + height) / height),
                    v3, new GVector2(u0, (y1 + height) / height),
                    outward);
            }
        }

        // Bottom sound-bow cap & clapper
        var clapperCenter = new GVector3(0.0f, -height * 0.92f, 0.0f);
        float lipR = ringR[0];
        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            var p0 = new GVector3(MathF.Cos(a0) * lipR, -height, MathF.Sin(a0) * lipR);
            var p1 = new GVector3(MathF.Cos(a1) * lipR, -height, MathF.Sin(a1) * lipR);
            AddClockTowerCwTriangle(
                st,
                clapperCenter, new GVector2(0.5f, 0.0f),
                p1, new GVector2(u1, 0.0f),
                p0, new GVector2(u0, 0.0f),
                GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildClockSyncArcArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float r0 = 0.62f + (0.38f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.62f + (0.38f * MathF.Sin(t1 * MathF.PI));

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

                AddClockTowerCwQuad(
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

    private static void AddClockTowerCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddClockTowerCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddClockTowerCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddClockTowerCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddClockTowerCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddClockTowerCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddClockTowerCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddClockTowerCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddClockTowerCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddClockTowerCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddClockTowerCwTriangle(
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
