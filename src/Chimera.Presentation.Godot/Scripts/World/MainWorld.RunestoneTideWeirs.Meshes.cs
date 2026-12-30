using System;
using Godot;
using Chimera.Core.Physics;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    // ------------------------------------------------------------------------
    // Procedural Bump-Mapping Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // ------------------------------------------------------------------------

    private static ShaderMaterial CreateTideWeirBasaltWeirShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_strain_01 = 0.0;
                    uniform float u_silt_01 = 0.12;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float notched_basalt_h(vec2 uv) {
                        float course_y = smoothstep(0.03, 0.13, abs(fract(uv.y * 4.5) - 0.5));
                        float course_x = smoothstep(0.03, 0.11, abs(fract(uv.x * 3.5 + floor(uv.y * 4.5) * 0.5) - 0.5));
                        float columnar_rib = 0.24 * sin(uv.x * 36.0 + cos(uv.y * 18.0));
                        float chisel_grain = 0.14 * sin(uv.x * 124.0) * cos(uv.y * 116.0);
                        return (course_y * course_x * 0.62) + columnar_rib + chisel_grain;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = notched_basalt_h(v_uv);
                        float hx = notched_basalt_h(v_uv + vec2(0.007, 0.0));
                        float hy = notched_basalt_h(v_uv + vec2(0.0, 0.007));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 abyss_indigo = COLOR.rgb * vec3(0.40, 0.48, 0.68);
                        vec3 basalt_warm = COLOR.rgb * vec3(1.14, 1.08, 0.96);
                        vec3 col = mix(abyss_indigo, basalt_warm, smoothstep(0.14, 0.88, h0));

                        vec3 silt_tint = vec3(0.42, 0.38, 0.28);
                        col = mix(col, silt_tint, clamp(u_silt_01 * 0.55, 0.0, 0.55));

                        float hairline = smoothstep(0.84, 0.98, abs(sin(v_uv.x * 28.0 + v_uv.y * 22.0)));
                        vec3 strain_amber = vec3(0.96, 0.46, 0.16) * (hairline * clamp(u_strain_01, 0.0, 1.0) * 0.42);

                        ALBEDO = col;
                        ROUGHNESS = mix(0.86, 0.48, smoothstep(0.18, 0.90, h0));
                        METALLIC = 0.08;
                        EMISSION = strain_amber;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTideWeirRunestoneGlyphShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_rune_glow_01 = 0.45;
                    uniform float u_surge_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float carved_runestone_h(vec2 uv) {
                        float tablet = smoothstep(0.05, 0.16, abs(fract(uv.y * 3.0) - 0.5));
                        float sigil_ring = 0.38 * cos(uv.x * 26.0) * sin(uv.y * 34.0);
                        float micro_etch = 0.18 * sin(uv.x * 112.0 + uv.y * 96.0);
                        return (tablet * 0.50) + sigil_ring + micro_etch;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = carved_runestone_h(v_uv);
                        float hx = carved_runestone_h(v_uv + vec2(0.006, 0.0));
                        float hy = carved_runestone_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 slate_shadow = vec3(0.20, 0.28, 0.44);
                        vec3 aqua_highlight = vec3(0.58, 0.88, 0.96);
                        float glyph_mask = smoothstep(0.52, 0.90, h0);
                        float pulse = 0.5 + 0.5 * sin((u_sim_time * 3.0) - (v_uv.y * 12.0));
                        float drive = clamp(u_rune_glow_01 + (u_surge_01 * 0.55), 0.12, 1.25);

                        ALBEDO = mix(slate_shadow, aqua_highlight, glyph_mask);
                        ROUGHNESS = mix(0.72, 0.22, glyph_mask);
                        METALLIC = 0.18;
                        EMISSION = vec3(0.28, 0.82, 0.98) * (glyph_mask * drive * (0.45 + 0.55 * pulse));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTideWeirCounterweightBronzeShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_surge_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float dwarven_bronze_h(vec2 uv) {
                        float rivet_grid = 0.36 * sin(uv.x * 48.0) * sin(uv.y * 48.0);
                        float hammer_dent = 0.28 * cos(uv.x * 84.0 + sin(uv.y * 32.0));
                        float brushed = 0.14 * sin(uv.y * 180.0);
                        return rivet_grid + hammer_dent + brushed;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = dwarven_bronze_h(v_uv);
                        float hx = dwarven_bronze_h(v_uv + vec2(0.006, 0.0));
                        float hy = dwarven_bronze_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 verdigris_shadow = COLOR.rgb * vec3(0.42, 0.62, 0.56);
                        vec3 burnished_gold = COLOR.rgb * vec3(1.24, 1.06, 0.72);
                        float ridge = smoothstep(0.16, 0.88, h0 * 0.5 + 0.5);

                        ALBEDO = mix(verdigris_shadow, burnished_gold, ridge);
                        METALLIC = 0.84;
                        ROUGHNESS = mix(0.56, 0.24, ridge);
                        EMISSION = vec3(0.92, 0.64, 0.24) * (clamp(u_surge_01, 0.0, 1.0) * 0.22);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTideWeirSpillwayWaterShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_discharge_01 = 0.25;
                    uniform float u_surge_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float spillway_foam_h(vec2 uv, float t, float speedDrive) {
                        float travel = t * (1.8 + speedDrive * 3.4);
                        float cascade = 0.44 * sin((uv.y * 26.0) - travel + cos(uv.x * 18.0));
                        float churn = 0.30 * cos((uv.x * 48.0) + (uv.y * 34.0) - travel * 1.45);
                        float spray = 0.22 * sin(uv.x * 116.0) * cos(uv.y * 96.0 - travel * 2.1);
                        return cascade + churn + spray;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float drive = clamp(u_discharge_01 + u_surge_01 * 0.75, 0.05, 1.40);
                        float h0 = spillway_foam_h(v_uv, u_sim_time, drive);
                        float hx = spillway_foam_h(v_uv + vec2(0.008, 0.0), u_sim_time, drive);
                        float hy = spillway_foam_h(v_uv + vec2(0.0, 0.008), u_sim_time, drive);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 abyssal_teal = vec3(0.06, 0.34, 0.50);
                        vec3 torrent_cyan = vec3(0.32, 0.76, 0.88);
                        vec3 whitewater_foam = vec3(0.86, 0.96, 1.00);
                        float crest = smoothstep(0.18, 0.86, h0 * 0.5 + 0.5);
                        float foam_band = smoothstep(0.58, 0.94, crest + (drive * 0.24));

                        vec3 water_col = mix(abyssal_teal, torrent_cyan, crest);
                        ALBEDO = mix(water_col, whitewater_foam, foam_band);
                        ROUGHNESS = mix(0.10, 0.42, foam_band);
                        METALLIC = 0.05;
                        EMISSION = whitewater_foam * (foam_band * (0.12 + drive * 0.20));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateTideWeirSiltBedShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_silt_01 = 0.12;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float river_silt_h(vec2 uv) {
                        float ripple = 0.42 * sin(uv.x * 24.0 + sin(uv.y * 14.0));
                        float pebble = 0.28 * cos(uv.x * 78.0) * sin(uv.y * 74.0);
                        float grit = 0.16 * sin(uv.x * 160.0 + uv.y * 148.0);
                        return ripple + pebble + grit;
                    }

                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float h0 = river_silt_h(v_uv);
                        float hx = river_silt_h(v_uv + vec2(0.008, 0.0));
                        float hy = river_silt_h(v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.4)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.4));

                        vec3 wet_umber = vec3(0.18, 0.15, 0.12);
                        vec3 ochre_silt = vec3(0.52, 0.44, 0.30);
                        float bank = smoothstep(0.16, 0.88, h0 * 0.5 + 0.5);
                        ALBEDO = mix(wet_umber, ochre_silt, bank);
                        ROUGHNESS = mix(0.45, 0.82, clamp(1.0 - u_silt_01 * 0.35, 0.35, 0.90));
                        METALLIC = 0.04;
                    }
                    """
            }
        };
    }

    // ------------------------------------------------------------------------
    // Strict Godot CW-Wound Procedural ArrayMesh Builders (Zero Primitives)
    // ------------------------------------------------------------------------

    private static void AddTideWeirCwTriangle(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 outwardNormal,
        GColor color,
        GVector2 uv0,
        GVector2 uv1,
        GVector2 uv2)
    {
        GVector3 n = outwardNormal.LengthSquared() > 1e-6f ? outwardNormal.Normalized() : GVector3.Up;
        if ((v1 - v0).Cross(v2 - v0).Dot(n) < 0.0f)
        {
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv0); st.AddVertex(v0);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv1); st.AddVertex(v1);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv2); st.AddVertex(v2);
        }
        else
        {
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv0); st.AddVertex(v0);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv2); st.AddVertex(v2);
            st.SetNormal(n); st.SetColor(color); st.SetUV(uv1); st.AddVertex(v1);
        }
    }

    private static void AddTideWeirCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal,
        GColor color,
        GVector2 uv0,
        GVector2 uv1,
        GVector2 uv2,
        GVector2 uv3)
    {
        AddTideWeirCwTriangle(st, v0, v1, v2, outwardNormal, color, uv0, uv1, uv2);
        AddTideWeirCwTriangle(st, v0, v2, v3, outwardNormal, color, uv0, uv2, uv3);
    }

    private static void AddTideWeirCwBox(
        SurfaceTool st,
        GVector3 center,
        GVector3 halfExtents,
        GColor color,
        float uvScale = 1.0f)
    {
        float hx = halfExtents.X;
        float hy = halfExtents.Y;
        float hz = halfExtents.Z;

        var p000 = center + new GVector3(-hx, -hy, -hz);
        var p100 = center + new GVector3(hx, -hy, -hz);
        var p110 = center + new GVector3(hx, hy, -hz);
        var p010 = center + new GVector3(-hx, hy, -hz);
        var p001 = center + new GVector3(-hx, -hy, hz);
        var p101 = center + new GVector3(hx, -hy, hz);
        var p111 = center + new GVector3(hx, hy, hz);
        var p011 = center + new GVector3(-hx, hy, hz);

        GVector2 u0 = new(0.0f, 0.0f);
        GVector2 u1 = new(uvScale, 0.0f);
        GVector2 u2 = new(uvScale, uvScale);
        GVector2 u3 = new(0.0f, uvScale);

        AddTideWeirCwQuad(st, p010, p110, p111, p011, GVector3.Up, color, u0, u1, u2, u3);
        AddTideWeirCwQuad(st, p000, p001, p101, p100, GVector3.Down, color, u0, u1, u2, u3);
        AddTideWeirCwQuad(st, p001, p011, p111, p101, GVector3.Back, color, u0, u1, u2, u3);
        AddTideWeirCwQuad(st, p100, p110, p010, p000, GVector3.Forward, color, u0, u1, u2, u3);
        AddTideWeirCwQuad(st, p000, p010, p011, p001, GVector3.Left, color, u0, u1, u2, u3);
        AddTideWeirCwQuad(st, p101, p111, p110, p100, GVector3.Right, color, u0, u1, u2, u3);
    }

    private static ArrayMesh BuildCwNotchedBasaltWeirMesh(
        float crestWidth,
        float notchWidth,
        float crestElevation,
        RunestoneWeirKind kind)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var basaltCol = new GColor(0.32f, 0.35f, 0.42f);
        var buttressCol = new GColor(0.40f, 0.43f, 0.50f);

        float halfW = crestWidth * 0.5f;
        float halfNotch = MathF.Min(notchWidth * 0.5f, halfW * 0.80f);
        float shoulderW = MathF.Max(0.28f, halfW - halfNotch);
        float wallHeight = crestElevation + 0.55f;

        // Foundation apron slab spanning upstream to downstream plunge
        AddTideWeirCwBox(st, new GVector3(0.0f, -0.18f, 0.25f), new GVector3(halfW + 0.35f, 0.18f, 2.35f), basaltCol, 2.0f);

        // Left & right stepped basalt weir shoulders flanking the notched spillway crest
        float leftCenterX = -(halfNotch + (shoulderW * 0.5f));
        float rightCenterX = halfNotch + (shoulderW * 0.5f);
        AddTideWeirCwBox(st, new GVector3(leftCenterX, wallHeight * 0.5f, 0.0f), new GVector3(shoulderW * 0.5f, wallHeight * 0.5f, 0.44f), basaltCol, 1.5f);
        AddTideWeirCwBox(st, new GVector3(rightCenterX, wallHeight * 0.5f, 0.0f), new GVector3(shoulderW * 0.5f, wallHeight * 0.5f, 0.44f), basaltCol, 1.5f);

        // Lower notched weir sill (Torricelli overflow crest)
        float sillH = MathF.Max(0.35f, crestElevation * 0.72f);
        AddTideWeirCwBox(st, new GVector3(0.0f, sillH * 0.5f, 0.0f), new GVector3(halfNotch + 0.05f, sillH * 0.5f, 0.36f), buttressCol, 1.2f);

        // Outer dwarven abutment piers & downstream chute guide walls
        float pierH = wallHeight + (kind == RunestoneWeirKind.AbyssalFloodGate ? 0.85f : 0.45f);
        AddTideWeirCwBox(st, new GVector3(-(halfW + 0.18f), pierH * 0.5f, 0.0f), new GVector3(0.24f, pierH * 0.5f, 0.68f), buttressCol, 1.4f);
        AddTideWeirCwBox(st, new GVector3(halfW + 0.18f, pierH * 0.5f, 0.0f), new GVector3(0.24f, pierH * 0.5f, 0.68f), buttressCol, 1.4f);

        // Downstream spillway side-training walls
        AddTideWeirCwBox(st, new GVector3(-(halfNotch + 0.16f), 0.42f, 1.35f), new GVector3(0.14f, 0.42f, 1.15f), basaltCol, 1.2f);
        AddTideWeirCwBox(st, new GVector3(halfNotch + 0.16f, 0.42f, 1.35f), new GVector3(0.14f, 0.42f, 1.15f), basaltCol, 1.2f);

        if (kind == RunestoneWeirKind.AbyssalFloodGate)
        {
            // Overhead gantry lintel beam supporting the counterweight axle
            AddTideWeirCwBox(st, new GVector3(0.0f, pierH - 0.14f, 0.0f), new GVector3(halfW + 0.34f, 0.14f, 0.28f), buttressCol, 1.5f);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwRunestonePillarGlyphsMesh(float crestWidth, float crestElevation)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var glyphCol = new GColor(0.46f, 0.86f, 0.98f);
        float halfW = crestWidth * 0.5f;
        float glyphY = crestElevation * 0.70f;

        AddTideWeirCwBox(st, new GVector3(-(halfW + 0.18f), glyphY, 0.70f), new GVector3(0.14f, 0.52f, 0.06f), glyphCol);
        AddTideWeirCwBox(st, new GVector3(halfW + 0.18f, glyphY, 0.70f), new GVector3(0.14f, 0.52f, 0.06f), glyphCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwFloodGateLeafMesh(float notchWidth, float crestElevation)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bronzeCol = new GColor(0.76f, 0.58f, 0.34f);
        var darkPlateCol = new GColor(0.32f, 0.36f, 0.40f);

        float gateHalfW = MathF.Max(0.35f, notchWidth * 0.50f);
        float gateHalfH = MathF.Max(0.40f, crestElevation * 0.42f);

        // Bronze-reinforced sluice-gate leaf
        AddTideWeirCwBox(st, new GVector3(0.0f, gateHalfH, 0.08f), new GVector3(gateHalfW, gateHalfH, 0.08f), darkPlateCol);
        // Cross ribs
        AddTideWeirCwBox(st, new GVector3(0.0f, gateHalfH * 1.65f, 0.14f), new GVector3(gateHalfW + 0.04f, 0.06f, 0.06f), bronzeCol);
        AddTideWeirCwBox(st, new GVector3(0.0f, gateHalfH * 0.45f, 0.14f), new GVector3(gateHalfW + 0.04f, 0.06f, 0.06f), bronzeCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwCounterweightArmMesh(float crestWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bronzeCol = new GColor(0.84f, 0.64f, 0.32f);
        float beamLen = Math.Clamp(crestWidth * 0.42f, 1.0f, 2.6f);

        // Pivoting counterweight lever arm centered at origin
        AddTideWeirCwBox(st, new GVector3(0.0f, 0.0f, 0.0f), new GVector3(0.09f, 0.09f, beamLen * 0.55f), bronzeCol);
        // Heavy cast-bronze counterweight block on the upstream tail end
        AddTideWeirCwBox(st, new GVector3(0.0f, -0.06f, -beamLen * 0.52f), new GVector3(0.24f, 0.24f, 0.26f), bronzeCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwSluiceHammerWheelMesh(float notchWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bronzeCol = new GColor(0.82f, 0.60f, 0.30f);
        float r = 0.52f;
        float halfAxle = MathF.Max(0.32f, notchWidth * 0.36f);
        const int paddles = 6;

        // Horizontal axle hub
        AddTideWeirCwBox(st, GVector3.Zero, new GVector3(halfAxle, 0.09f, 0.09f), bronzeCol);

        // Radial overshot waterwheel blades + sluice-hammer trip cam
        for (int p = 0; p < paddles; p++)
        {
            float a = (p / (float)paddles) * MathF.Tau;
            float py = MathF.Sin(a) * r * 0.65f;
            float pz = MathF.Cos(a) * r * 0.65f;
            AddTideWeirCwBox(st, new GVector3(0.0f, py, pz), new GVector3(halfAxle * 0.85f, 0.06f, 0.16f), bronzeCol);
        }

        // Trip-hammer striker head protruding radially
        AddTideWeirCwBox(st, new GVector3(0.0f, r * 0.95f, 0.0f), new GVector3(0.18f, 0.22f, 0.22f), bronzeCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwUpstreamPoolMesh(float crestWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var poolCol = new GColor(0.20f, 0.68f, 0.86f);
        float hw = crestWidth * 0.48f;
        AddTideWeirCwQuad(
            st,
            new GVector3(-hw, 0.0f, -2.05f),
            new GVector3(hw, 0.0f, -2.05f),
            new GVector3(hw, 0.0f, -0.38f),
            new GVector3(-hw, 0.0f, -0.38f),
            GVector3.Up,
            poolCol,
            new GVector2(0.0f, 0.0f),
            new GVector2(1.0f, 0.0f),
            new GVector2(1.0f, 1.0f),
            new GVector2(0.0f, 1.0f));

        return st.Commit();
    }

    private static ArrayMesh BuildCwSpillwayWaterfallMesh(float notchWidth, float crestElevation)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var foamCol = new GColor(0.56f, 0.92f, 1.00f);
        float hw = MathF.Max(0.25f, notchWidth * 0.46f);
        float topY = MathF.Max(0.35f, crestElevation * 0.72f) + 0.08f;

        // Sloped spillway chute curtain from notched crest down into plunge apron
        var t0 = new GVector3(-hw, topY, 0.28f);
        var t1 = new GVector3(hw, topY, 0.28f);
        var b0 = new GVector3(-hw, 0.04f, 1.65f);
        var b1 = new GVector3(hw, 0.04f, 1.65f);
        var p0 = new GVector3(-hw * 1.15f, 0.04f, 2.55f);
        var p1 = new GVector3(hw * 1.15f, 0.04f, 2.55f);

        GVector3 chuteN = new GVector3(0.0f, 1.37f, topY - 0.04f).Normalized();
        AddTideWeirCwQuad(st, t0, t1, b1, b0, chuteN, foamCol,
            new GVector2(0.0f, 0.0f), new GVector2(1.0f, 0.0f), new GVector2(1.0f, 1.0f), new GVector2(0.0f, 1.0f));
        AddTideWeirCwQuad(st, b0, b1, p1, p0, GVector3.Up, foamCol,
            new GVector2(0.0f, 0.0f), new GVector2(1.0f, 0.0f), new GVector2(1.0f, 1.0f), new GVector2(0.0f, 1.0f));

        return st.Commit();
    }

    private static ArrayMesh BuildCwSiltBedMesh(float crestWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var siltCol = new GColor(0.42f, 0.36f, 0.26f);
        float hw = crestWidth * 0.44f;
        AddTideWeirCwBox(st, new GVector3(0.0f, 0.14f, -0.78f), new GVector3(hw, 0.14f, 0.42f), siltCol);

        return st.Commit();
    }
}
