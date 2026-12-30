using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    // ------------------------------------------------------------------------
    // Procedural Bump-Mapping Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // ------------------------------------------------------------------------

    private static ShaderMaterial CreateMoonstoneCisternStoneShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float cavern_basalt_h(vec2 uv) {
                        float ashlar_y = smoothstep(0.04, 0.14, abs(fract(uv.y * 5.0) - 0.5));
                        float ashlar_x = smoothstep(0.03, 0.12, abs(fract(uv.x * 4.0 + floor(uv.y * 5.0) * 0.5) - 0.5));
                        float damp_seam = 0.26 * sin(uv.x * 52.0 + cos(uv.y * 23.0)) * cos(uv.y * 48.0);
                        float grit = 0.14 * sin(uv.x * 138.0 + uv.y * 112.0);
                        return (ashlar_y * ashlar_x * 0.64) + damp_seam + grit;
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
                        float h0 = cavern_basalt_h(v_uv);
                        float hx = cavern_basalt_h(v_uv + vec2(0.008, 0.0));
                        float hy = cavern_basalt_h(v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.5)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.5));

                        vec3 shadow_col = COLOR.rgb * vec3(0.46, 0.54, 0.74);
                        vec3 highlight_col = COLOR.rgb * vec3(1.16, 1.12, 0.98);
                        ALBEDO = mix(shadow_col, highlight_col, smoothstep(0.14, 0.88, h0));
                        ROUGHNESS = mix(0.84, 0.50, smoothstep(0.20, 0.90, h0));
                        METALLIC = 0.10;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoonstonePlateShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_chill_01 = 0.78;
                    uniform float u_frost_01 = 0.0;
                    uniform float u_nucleation_01 = 0.35;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float moonstone_flute_h(vec2 uv) {
                        float flute = 0.42 * (0.5 + 0.5 * cos(uv.x * 38.0));
                        float opal_band = 0.30 * sin(uv.x * 76.0 + cos(uv.y * 34.0)) * cos(uv.y * 64.0);
                        float micro_crystal = 0.18 * sin(uv.x * 168.0) * sin(uv.y * 154.0);
                        return flute + opal_band + micro_crystal;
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
                        float h0 = moonstone_flute_h(v_uv);
                        float hx = moonstone_flute_h(v_uv + vec2(0.006, 0.0));
                        float hy = moonstone_flute_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 lunar_indigo = vec3(0.28, 0.36, 0.62);
                        vec3 pearl_cyan = vec3(0.84, 0.95, 1.00);
                        vec3 opal_col = mix(lunar_indigo, pearl_cyan, smoothstep(0.14, 0.88, h0));

                        vec3 rime_crust = vec3(0.92, 0.97, 1.00);
                        vec3 col = mix(opal_col, rime_crust, clamp(u_frost_01 * 0.72, 0.0, 0.72));

                        float shimmer = 0.5 + 0.5 * sin((v_uv.y * 24.0) - (u_sim_time * 2.2) + (v_uv.x * 14.0));
                        vec3 lunar_glow = vec3(0.46, 0.78, 0.98) * ((u_chill_01 * 0.24) + (u_nucleation_01 * 0.22 * shimmer));

                        ALBEDO = col;
                        ROUGHNESS = mix(0.14, 0.62, clamp((u_frost_01 * 0.75) + ((1.0 - u_nucleation_01) * 0.22), 0.0, 1.0));
                        METALLIC = 0.16;
                        EMISSION = lunar_glow;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoonstoneSilverWeaveShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_humidity_01 = 0.65;
                    uniform float u_fouling_01 = 0.0;
                    uniform float u_aperture_01 = 0.85;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float silver_filigree_h(vec2 uv) {
                        float warp = 0.44 * abs(sin(uv.x * 92.0));
                        float weft = 0.44 * abs(cos(uv.y * 92.0));
                        float twist = 0.16 * sin(uv.x * 184.0 + uv.y * 184.0);
                        return (warp * 0.5 + weft * 0.5) + twist;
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
                        float h0 = silver_filigree_h(v_uv);
                        float hx = silver_filigree_h(v_uv + vec2(0.005, 0.0));
                        float hy = silver_filigree_h(v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 pewter_shadow = vec3(0.42, 0.48, 0.60);
                        vec3 moon_silver = vec3(0.90, 0.95, 0.99);
                        vec3 spore_patina = vec3(0.48, 0.58, 0.42);
                        vec3 col = mix(pewter_shadow, moon_silver, smoothstep(0.16, 0.86, h0));
                        col = mix(col, spore_patina, clamp(u_fouling_01 * 0.68, 0.0, 0.68));

                        float dew_bead = smoothstep(0.70, 0.96, 0.5 + 0.5 * sin(v_uv.y * 42.0 - u_sim_time * 3.2 + v_uv.x * 28.0));
                        ALBEDO = col;
                        METALLIC = mix(0.88, 0.34, u_fouling_01 * 0.72);
                        ROUGHNESS = mix(0.20, 0.72, clamp((u_fouling_01 * 0.65) + ((1.0 - u_humidity_01) * 0.25), 0.0, 1.0));
                        EMISSION = vec3(0.60, 0.86, 1.00) * (dew_bead * u_humidity_01 * u_aperture_01 * 0.24);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateMoonstoneDewWaterShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_trickle_01 = 0.30;
                    uniform float u_overflow_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float dew_ripple_h(vec2 uv, float t, float drive) {
                        float flow = t * (1.4 + drive * 2.2);
                        float r1 = 0.45 * sin((uv.y * 28.0) - flow + cos(uv.x * 16.0));
                        float r2 = 0.32 * cos((uv.x * 44.0) + (uv.y * 36.0) - flow * 1.4);
                        float beads = 0.22 * sin(uv.x * 110.0) * cos(uv.y * 98.0 - flow * 2.0);
                        return r1 + r2 + beads;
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
                        float drive = max(u_trickle_01, u_overflow_01);
                        float h0 = dew_ripple_h(v_uv, u_sim_time, drive);
                        float hx = dew_ripple_h(v_uv + vec2(0.008, 0.0), u_sim_time, drive);
                        float hy = dew_ripple_h(v_uv + vec2(0.0, 0.008), u_sim_time, drive);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 deep_cistern = vec3(0.08, 0.42, 0.58);
                        vec3 moonlit_dew = vec3(0.54, 0.92, 1.00);
                        float crest = smoothstep(0.24, 0.88, h0 * 0.5 + 0.5);
                        ALBEDO = mix(deep_cistern, moonlit_dew, crest);
                        ROUGHNESS = mix(0.10, 0.34, crest);
                        METALLIC = 0.06;
                        EMISSION = moonlit_dew * (0.14 + (crest * 0.24) + (drive * 0.18));
                    }
                    """
            }
        };
    }

    // ------------------------------------------------------------------------
    // Strict Godot CW-Wound Procedural ArrayMesh Builders (Zero Primitives)
    // ------------------------------------------------------------------------

    private static void AddMoonstoneCwTriangle(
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

    private static void AddMoonstoneCwQuad(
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
        AddMoonstoneCwTriangle(st, v0, v1, v2, outwardNormal, color, uv0, uv1, uv2);
        AddMoonstoneCwTriangle(st, v0, v2, v3, outwardNormal, color, uv0, uv2, uv3);
    }

    private static void AddMoonstoneCwBox(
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

        AddMoonstoneCwQuad(st, p010, p110, p111, p011, GVector3.Up, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p000, p001, p101, p100, GVector3.Down, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p001, p011, p111, p101, GVector3.Back, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p100, p110, p010, p000, GVector3.Forward, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p000, p010, p011, p001, GVector3.Left, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p101, p111, p110, p100, GVector3.Right, color, u0, u1, u2, u3);
    }

    private static void AddMoonstoneCwTiltedPlate(
        SurfaceTool st,
        GVector3 center,
        float widthX,
        float lengthZ,
        float thickness,
        float tiltAngleRad,
        GColor color)
    {
        float hx = widthX * 0.5f;
        float hz = lengthZ * 0.5f;
        float ht = thickness * 0.5f;
        float c = MathF.Cos(tiltAngleRad);
        float s = MathF.Sin(tiltAngleRad);

        GVector3 Xform(float x, float y, float z) =>
            center + new GVector3(x, (y * c) - (z * s), (y * s) + (z * c));

        var p000 = Xform(-hx, -ht, -hz);
        var p100 = Xform(hx, -ht, -hz);
        var p110 = Xform(hx, ht, -hz);
        var p010 = Xform(-hx, ht, -hz);
        var p001 = Xform(-hx, -ht, hz);
        var p101 = Xform(hx, -ht, hz);
        var p111 = Xform(hx, ht, hz);
        var p011 = Xform(-hx, ht, hz);

        GVector3 upN = new GVector3(0.0f, c, s).Normalized();
        GVector3 backN = new GVector3(0.0f, -s, c).Normalized();
        GVector2 u0 = new(0.0f, 0.0f);
        GVector2 u1 = new(1.0f, 0.0f);
        GVector2 u2 = new(1.0f, 1.0f);
        GVector2 u3 = new(0.0f, 1.0f);

        AddMoonstoneCwQuad(st, p010, p110, p111, p011, upN, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p000, p001, p101, p100, -upN, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p001, p011, p111, p101, backN, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p100, p110, p010, p000, -backN, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p000, p010, p011, p001, GVector3.Left, color, u0, u1, u2, u3);
        AddMoonstoneCwQuad(st, p101, p111, p110, p100, GVector3.Right, color, u0, u1, u2, u3);
    }

    private static ArrayMesh BuildCwSubterraneanCisternMesh(float outerRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var stoneCol = new GColor(0.36f, 0.42f, 0.50f);
        var curbCol = new GColor(0.50f, 0.56f, 0.66f);

        float innerR = outerRadius * 0.78f;
        float floorY = -0.52f;
        float wallTopY = 0.28f;
        const int segs = 12;

        // Octagonal/dodecagonal carved stone subterranean cistern basin & rim
        for (int i = 0; i < segs; i++)
        {
            float u0 = i / (float)segs;
            float u1 = (i + 1) / (float)segs;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var oi0 = new GVector3(c0 * outerRadius, floorY, s0 * outerRadius);
            var oi1 = new GVector3(c1 * outerRadius, floorY, s1 * outerRadius);
            var ot0 = new GVector3(c0 * outerRadius, wallTopY, s0 * outerRadius);
            var ot1 = new GVector3(c1 * outerRadius, wallTopY, s1 * outerRadius);

            var ii0 = new GVector3(c0 * innerR, floorY + 0.08f, s0 * innerR);
            var ii1 = new GVector3(c1 * innerR, floorY + 0.08f, s1 * innerR);
            var it0 = new GVector3(c0 * innerR, wallTopY, s0 * innerR);
            var it1 = new GVector3(c1 * innerR, wallTopY, s1 * innerR);

            GVector3 outN = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            GVector3 inN = -outN;

            // Outer stone wall
            AddMoonstoneCwQuad(st, oi0, ot0, ot1, oi1, outN, stoneCol,
                new GVector2(u0, 0.0f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f), new GVector2(u1, 0.0f));
            // Inner stone wall
            AddMoonstoneCwQuad(st, ii1, it1, it0, ii0, inN, stoneCol,
                new GVector2(u1, 0.0f), new GVector2(u1, 1.0f), new GVector2(u0, 1.0f), new GVector2(u0, 0.0f));
            // Top curb ring
            AddMoonstoneCwQuad(st, it0, ot0, ot1, it1, GVector3.Up, curbCol,
                new GVector2(u0, 0.0f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f), new GVector2(u1, 0.0f));
            // Basin floor wedge
            AddMoonstoneCwTriangle(st, new GVector3(0.0f, floorY + 0.08f, 0.0f), ii0, ii1, GVector3.Up, stoneCol,
                new GVector2(0.5f, 0.5f), new GVector2(u0, 0.0f), new GVector2(u1, 0.0f));
        }

        // Carved runic overflow spout lip extending along +Z
        AddMoonstoneCwBox(st, new GVector3(0.0f, 0.14f, outerRadius + 0.35f), new GVector3(0.24f, 0.10f, 0.42f), curbCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwMoonstonePlateArrayMesh(float plateSpan, bool isTower)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var plateCol = new GColor(0.76f, 0.88f, 0.98f);
        float baseH = isTower ? 1.55f : 1.05f;

        // Canted chevron pair of lunar-chill moonstone radiator plates with drip-flute angle
        AddMoonstoneCwTiltedPlate(st, new GVector3(-plateSpan * 0.34f, baseH, 0.0f), plateSpan * 0.52f, plateSpan * 0.88f, 0.09f, 0.38f, plateCol);
        AddMoonstoneCwTiltedPlate(st, new GVector3(plateSpan * 0.34f, baseH, 0.0f), plateSpan * 0.52f, plateSpan * 0.88f, 0.09f, -0.38f, plateCol);

        if (isTower)
        {
            // Upper crescent moonstone condenser crown
            AddMoonstoneCwTiltedPlate(st, new GVector3(0.0f, baseH + 1.05f, 0.0f), plateSpan * 0.65f, plateSpan * 0.62f, 0.08f, 0.28f, plateCol);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwMistWeaveFrameMesh(float plateSpan, bool isTower)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var frameCol = new GColor(0.46f, 0.52f, 0.60f);
        float height = isTower ? 3.20f : 2.15f;
        float halfW = plateSpan * 0.68f;

        // Twin carved stone & silver-bound uprights
        AddMoonstoneCwBox(st, new GVector3(-halfW, height * 0.5f, 0.0f), new GVector3(0.11f, height * 0.5f, 0.11f), frameCol);
        AddMoonstoneCwBox(st, new GVector3(halfW, height * 0.5f, 0.0f), new GVector3(0.11f, height * 0.5f, 0.11f), frameCol);
        // Crossbar lintel
        AddMoonstoneCwBox(st, new GVector3(0.0f, height - 0.08f, 0.0f), new GVector3(halfW + 0.16f, 0.09f, 0.12f), frameCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwSilverMistWeaveCanopyMesh(float plateSpan, bool isTower)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var silverCol = new GColor(0.82f, 0.90f, 0.98f);
        float bottomY = isTower ? 0.68f : 0.54f;
        float topY = isTower ? 3.05f : 2.02f;
        float halfW = plateSpan * 0.60f;
        const int panels = 4;

        for (int p = 0; p < panels; p++)
        {
            float t0 = p / (float)panels;
            float t1 = (p + 1) / (float)panels;
            float x0 = -halfW + (t0 * halfW * 2.0f);
            float x1 = -halfW + (t1 * halfW * 2.0f);
            float bow0 = MathF.Sin(t0 * MathF.PI) * 0.22f;
            float bow1 = MathF.Sin(t1 * MathF.PI) * 0.22f;

            var b0 = new GVector3(x0, bottomY, bow0);
            var b1 = new GVector3(x1, bottomY, bow1);
            var t0v = new GVector3(x0, topY, bow0 * 0.5f);
            var t1v = new GVector3(x1, topY, bow1 * 0.5f);

            // Double-sided CW panels so the silver mist-weave sail is solid from both windward and leeward sides
            AddMoonstoneCwQuad(st, b0, t0v, t1v, b1, GVector3.Back, silverCol,
                new GVector2(t0, 0.0f), new GVector2(t0, 1.0f), new GVector2(t1, 1.0f), new GVector2(t1, 0.0f));
            AddMoonstoneCwQuad(st, b1, t1v, t0v, b0, GVector3.Forward, silverCol,
                new GVector2(t1, 0.0f), new GVector2(t1, 1.0f), new GVector2(t0, 1.0f), new GVector2(t0, 0.0f));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwCisternWaterSurfaceMesh(float radius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var waterCol = new GColor(0.30f, 0.78f, 0.94f);
        const int segs = 12;
        var center = GVector3.Zero;

        for (int i = 0; i < segs; i++)
        {
            float u0 = i / (float)segs;
            float u1 = (i + 1) / (float)segs;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            var p0 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var p1 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);

            AddMoonstoneCwTriangle(st, center, p0, p1, GVector3.Up, waterCol,
                new GVector2(0.5f, 0.5f), new GVector2(u0, 0.0f), new GVector2(u1, 1.0f));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwVaporDripCurtainMesh(float halfWidth, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var dewCol = new GColor(0.62f, 0.92f, 1.00f);
        float bottomY = 0.25f;
        float topY = bottomY + height;
        const int ribbons = 3;

        for (int r = 0; r < ribbons; r++)
        {
            float offsetX = (r - 1) * (halfWidth * 0.55f);
            float w = 0.08f;
            AddMoonstoneCwBox(st, new GVector3(offsetX, (bottomY + topY) * 0.5f, 0.14f), new GVector3(w, height * 0.45f, 0.04f), dewCol);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwCisternOverflowStreamMesh(float basinRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var streamCol = new GColor(0.36f, 0.84f, 0.98f);
        float startZ = basinRadius + 0.35f;
        AddMoonstoneCwBox(st, new GVector3(0.0f, -0.14f, startZ + 0.42f), new GVector3(0.14f, 0.30f, 0.45f), streamCol);

        return st.Commit();
    }
}
