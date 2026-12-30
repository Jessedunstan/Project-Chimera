using System;
using Godot;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Procedural Law IV CW-wound <see cref="ArrayMesh"/> geometry and Law X multi-octave
/// bump-mapped <see cref="ShaderMaterial"/> builders for <see cref="MainWorld"/> star-iron astrolabes.
/// </summary>
public partial class MainWorld
{
    // =========================================================================
    // Procedural Bump-Mapped Shaders (Law IV cull_back + Law X Hue-Shifted Ramps)
    // =========================================================================

    private static ShaderMaterial CreateAstrolabePlinthMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform float u_pulse_energy = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float carved_slate_h(vec3 p, vec2 uv) {
                        float strata = 0.5 + 0.5 * sin(p.y * 22.0 + cos(p.x * 9.0 + p.z * 9.0) * 0.9);
                        float chisel = 0.26 * cos(p.x * 42.0 + p.z * 38.0) * sin(p.y * 16.0);
                        float micro_grain = 0.16 * sin(p.x * 96.0) * cos(p.y * 88.0) * sin(p.z * 94.0);
                        float rune_band = exp(-abs(fract(p.y * 2.2) - 0.5) * 26.0) * (0.5 + 0.5 * cos(uv.x * 37.699));
                        return strata * 0.42 + chisel + micro_grain + rune_band * 0.34;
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
                        float h0 = carved_slate_h(v_local_pos, v_uv);
                        float hx = carved_slate_h(v_local_pos + vec3(0.006, 0.0, 0.0), v_uv + vec2(0.006, 0.0));
                        float hy = carved_slate_h(v_local_pos + vec3(0.0, 0.006, 0.0), v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 4.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 4.2));

                        vec3 shadow_slate = vec3(0.08, 0.09, 0.14);
                        vec3 highlight_slate = vec3(0.32, 0.36, 0.44);
                        float rune_inlay = exp(-abs(fract(v_local_pos.y * 2.2) - 0.5) * 26.0) * smoothstep(0.54, 0.94, h0);
                        float shimmer = 0.75 + 0.25 * sin(u_sim_time * 3.0 + v_local_pos.x * 6.0);
                        ALBEDO = mix(shadow_slate, highlight_slate, smoothstep(0.18, 0.90, h0));
                        ROUGHNESS = mix(0.84, 0.48, smoothstep(0.20, 0.90, h0));
                        SPECULAR = 0.36;
                        EMISSION = vec3(0.26, 0.58, 0.88) * rune_inlay * (0.28 + u_pulse_energy * 0.95) * shimmer;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAstrolabeVernierMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_vernier_tint : source_color = vec4(0.92, 0.74, 0.32, 1.0);
                    uniform float u_calibration = 0.88;
                    uniform float u_drift_warning = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float gilded_brass_h(vec3 p, vec2 uv) {
                        float lathe_grooves = 0.5 + 0.5 * sin(uv.y * 62.8318);
                        float vernier_ticks = 0.40 * exp(-abs(fract(uv.x * 36.0) - 0.5) * 18.0);
                        float hammered_sheen = 0.16 * sin(p.x * 74.0) * cos(p.z * 78.0) * sin(p.y * 64.0);
                        return lathe_grooves * 0.38 + vernier_ticks + hammered_sheen;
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
                        float h0 = gilded_brass_h(v_local_pos, v_uv);
                        float hx = gilded_brass_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = gilded_brass_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 bronze_shadow = vec3(0.26, 0.15, 0.06);
                        vec3 gilded_gold = u_vernier_tint.rgb * vec3(1.02, 0.96, 0.84);
                        float tick_glow = exp(-abs(fract(v_uv.x * 36.0) - 0.5) * 20.0);
                        float warn_pulse = 0.5 + 0.5 * sin(u_sim_time * 6.5);
                        vec3 warn_col = vec3(0.98, 0.34, 0.18) * u_drift_warning * warn_pulse;

                        ALBEDO = mix(bronze_shadow, gilded_gold, smoothstep(0.16, 0.88, h0));
                        METALLIC = 0.84;
                        ROUGHNESS = mix(0.42, 0.18, smoothstep(0.20, 0.90, h0));
                        SPECULAR = 0.78;
                        EMISSION = (vec3(0.42, 0.74, 0.96) * tick_glow * 0.40 * u_calibration) + warn_col;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAstrolabeNeedleMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_needle_tint : source_color = vec4(0.54, 0.76, 1.0, 1.0);
                    uniform float u_vein_richness = 0.0;
                    uniform float u_pulse_energy = 0.0;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float star_iron_h(vec3 p, vec2 uv) {
                        float meteoric_fold = 0.5 + 0.5 * sin((p.x * 36.0 + p.z * 28.0) + cos(p.y * 44.0) * 1.6);
                        float central_fuller = exp(-abs(p.x) * 28.0) * 0.35;
                        float crystal_grain = 0.20 * sin(p.x * 110.0) * cos(p.z * 102.0) * sin(p.y * 92.0);
                        return meteoric_fold * 0.46 + central_fuller + crystal_grain;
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
                        float h0 = star_iron_h(v_local_pos, v_uv);
                        float hx = star_iron_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = star_iron_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 nocturnal_iron = vec3(0.09, 0.10, 0.20);
                        vec3 meteor_edge = vec3(0.52, 0.64, 0.84);
                        float fuller_glow = exp(-abs(v_local_pos.x) * 26.0);
                        float shimmer = 0.72 + 0.28 * sin(u_sim_time * 4.4 - v_local_pos.z * 14.0);

                        ALBEDO = mix(nocturnal_iron, meteor_edge, smoothstep(0.18, 0.90, h0));
                        METALLIC = 0.90;
                        ROUGHNESS = mix(0.36, 0.12, smoothstep(0.20, 0.90, h0));
                        SPECULAR = 0.86;
                        EMISSION = u_needle_tint.rgb * fuller_glow * (0.35 + 1.15 * u_vein_richness + 0.95 * u_pulse_energy) * shimmer;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateAstrolabeChordMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec4 u_chord_tint : source_color = vec4(0.42, 0.86, 1.0, 1.0);
                    uniform float u_confidence = 0.85;
                    uniform float u_sim_time = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float survey_chord_h(vec3 p, vec2 uv) {
                        float braid = 0.5 + 0.5 * cos(uv.x * 25.1327 + uv.y * 18.0);
                        float facet = 0.26 * sin(uv.y * 72.0) * cos(uv.x * 42.0);
                        return braid * 0.56 + facet;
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
                        float h0 = survey_chord_h(v_local_pos, v_uv);
                        float hx = survey_chord_h(v_local_pos + vec3(0.005, 0.0, 0.0), v_uv + vec2(0.005, 0.0));
                        float hy = survey_chord_h(v_local_pos + vec3(0.0, 0.005, 0.0), v_uv + vec2(0.0, 0.005));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 deep_ley = vec3(0.10, 0.14, 0.26);
                        vec3 bright_thread = u_chord_tint.rgb * vec3(1.12, 1.06, 1.00);
                        float pulse = 0.58 + 0.42 * sin(v_uv.y * 20.0 - u_sim_time * 4.8);
                        ALBEDO = mix(deep_ley, bright_thread, smoothstep(0.22, 0.88, h0));
                        ROUGHNESS = mix(0.36, 0.14, smoothstep(0.24, 0.90, h0));
                        SPECULAR = 0.72;
                        EMISSION = bright_thread * u_confidence * pulse * smoothstep(0.24, 0.90, h0);
                    }
                    """
            }
        };
    }

    // =========================================================================
    // Procedural CW-Wound Geometry Builders (Law IV Strict Godot CW Winding)
    // =========================================================================

    private static ArrayMesh BuildAstrolabePlinthArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Stepped octagonal carved slate plinth base + pedestal + twin trunnion yoke arms
        AddAstrolabePrismRing(st, 0.00f, 0.22f, 0.62f, 0.54f, 8);
        AddAstrolabePrismRing(st, 0.22f, 0.82f, 0.34f, 0.28f, 8);
        AddAstrolabePrismRing(st, 0.82f, 0.96f, 0.42f, 0.42f, 8);

        // Twin carved slate/bronze gimbal cradle stanchions holding the outer vernier ring
        AddAstrolabeCwBox(st, new GVector3(-0.56f, 0.96f, -0.06f), new GVector3(-0.46f, 1.38f, 0.06f));
        AddAstrolabeCwBox(st, new GVector3(0.46f, 0.96f, -0.06f), new GVector3(0.56f, 1.38f, 0.06f));
        AddAstrolabeCwBox(st, new GVector3(-0.54f, 0.94f, -0.07f), new GVector3(0.54f, 1.02f, 0.07f));

        return st.Commit();
    }

    private static ArrayMesh BuildAstrolabeRingArrayMesh(float majorRadius, float tubeHalfW, float tubeHalfH, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float rInner = MathF.Max(0.08f, majorRadius - tubeHalfW);
        float rOuter = majorRadius + tubeHalfW;

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);
            float cm = MathF.Cos(mid);
            float sm = MathF.Sin(mid);

            var i0B = new GVector3(c0 * rInner, -tubeHalfH, s0 * rInner);
            var i1B = new GVector3(c1 * rInner, -tubeHalfH, s1 * rInner);
            var o0B = new GVector3(c0 * rOuter, -tubeHalfH, s0 * rOuter);
            var o1B = new GVector3(c1 * rOuter, -tubeHalfH, s1 * rOuter);

            var i0T = new GVector3(c0 * rInner, tubeHalfH, s0 * rInner);
            var i1T = new GVector3(c1 * rInner, tubeHalfH, s1 * rInner);
            var o0T = new GVector3(c0 * rOuter, tubeHalfH, s0 * rOuter);
            var o1T = new GVector3(c1 * rOuter, tubeHalfH, s1 * rOuter);

            var nOut = new GVector3(cm, 0.0f, sm).Normalized();
            var nIn = new GVector3(-cm, 0.0f, -sm).Normalized();

            // Top face
            AddAstrolabeCwQuad(st, i0T, new GVector2(u0, 0.0f), o0T, new GVector2(u0, 1.0f), o1T, new GVector2(u1, 1.0f), i1T, new GVector2(u1, 0.0f), GVector3.Up);
            // Bottom face
            AddAstrolabeCwQuad(st, o0B, new GVector2(u0, 1.0f), i0B, new GVector2(u0, 0.0f), i1B, new GVector2(u1, 0.0f), o1B, new GVector2(u1, 1.0f), GVector3.Down);
            // Outer rim
            AddAstrolabeCwQuad(st, o0B, new GVector2(u0, 0.0f), o0T, new GVector2(u0, 1.0f), o1T, new GVector2(u1, 1.0f), o1B, new GVector2(u1, 0.0f), nOut);
            // Inner rim
            AddAstrolabeCwQuad(st, i1B, new GVector2(u1, 0.0f), i1T, new GVector2(u1, 1.0f), i0T, new GVector2(u0, 1.0f), i0B, new GVector2(u0, 0.0f), nIn);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildAstrolabeNeedleArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Faceted double-ended diamond star-iron spear needle aligned along +Z (forward bearing)
        var tipForward = new GVector3(0.0f, 0.0f, 0.42f);
        var tipTail = new GVector3(0.0f, 0.0f, -0.32f);
        var leftWing = new GVector3(-0.075f, 0.0f, 0.04f);
        var rightWing = new GVector3(0.075f, 0.0f, 0.04f);
        var topSpine = new GVector3(0.0f, 0.048f, 0.04f);
        var botSpine = new GVector3(0.0f, -0.042f, 0.04f);

        AddAstrolabeFacetTriangle(st, topSpine, rightWing, tipForward);
        AddAstrolabeFacetTriangle(st, topSpine, tipForward, leftWing);
        AddAstrolabeFacetTriangle(st, topSpine, leftWing, tipTail);
        AddAstrolabeFacetTriangle(st, topSpine, tipTail, rightWing);

        AddAstrolabeFacetTriangle(st, botSpine, tipForward, rightWing);
        AddAstrolabeFacetTriangle(st, botSpine, leftWing, tipForward);
        AddAstrolabeFacetTriangle(st, botSpine, tipTail, leftWing);
        AddAstrolabeFacetTriangle(st, botSpine, rightWing, tipTail);

        // Central star-iron pivot finial cap
        AddAstrolabePrismRing(st, -0.055f, 0.068f, 0.055f, 0.045f, 6);

        return st.Commit();
    }

    private static ArrayMesh BuildAstrolabeChordArrayMesh(int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int s = 0; s < segments; s++)
        {
            float t0 = s / (float)segments;
            float t1 = (s + 1) / (float)segments;

            float r0 = 0.68f + (0.32f * MathF.Sin(t0 * MathF.PI));
            float r1 = 0.68f + (0.32f * MathF.Sin(t1 * MathF.PI));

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

                AddAstrolabeCwQuad(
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

    private static void AddAstrolabePrismRing(
        SurfaceTool st,
        float yBottom,
        float yTop,
        float radiusBottom,
        float radiusTop,
        int facets)
    {
        var topCenter = new GVector3(0.0f, yTop, 0.0f);
        var botCenter = new GVector3(0.0f, yBottom, 0.0f);

        for (int i = 0; i < facets; i++)
        {
            float u0 = i / (float)facets;
            float u1 = (i + 1) / (float)facets;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(MathF.Cos(a0) * radiusBottom, yBottom, MathF.Sin(a0) * radiusBottom);
            var b1 = new GVector3(MathF.Cos(a1) * radiusBottom, yBottom, MathF.Sin(a1) * radiusBottom);
            var t0 = new GVector3(MathF.Cos(a0) * radiusTop, yTop, MathF.Sin(a0) * radiusTop);
            var t1 = new GVector3(MathF.Cos(a1) * radiusTop, yTop, MathF.Sin(a1) * radiusTop);

            float dy = MathF.Max(0.001f, yTop - yBottom);
            float slope = (radiusBottom - radiusTop) / dy;
            var sideNormal = new GVector3(MathF.Cos(mid), slope, MathF.Sin(mid)).Normalized();

            AddAstrolabeCwQuad(
                st,
                b0, new GVector2(u0, 0.0f),
                t0, new GVector2(u0, 1.0f),
                t1, new GVector2(u1, 1.0f),
                b1, new GVector2(u1, 0.0f),
                sideNormal);

            AddAstrolabeCwTriangle(
                st,
                topCenter, new GVector2(0.5f, 0.5f),
                t1, new GVector2(u1, 1.0f),
                t0, new GVector2(u0, 1.0f),
                GVector3.Up);

            AddAstrolabeCwTriangle(
                st,
                botCenter, new GVector2(0.5f, 0.5f),
                b0, new GVector2(u0, 0.0f),
                b1, new GVector2(u1, 0.0f),
                GVector3.Down);
        }
    }

    private static void AddAstrolabeCwBox(SurfaceTool st, GVector3 min, GVector3 max)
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

        AddAstrolabeCwQuad(st, p000, uv00, p010, uv01, p110, uv11, p100, uv10, GVector3.Forward);
        AddAstrolabeCwQuad(st, p101, uv00, p111, uv01, p011, uv11, p001, uv10, GVector3.Back);
        AddAstrolabeCwQuad(st, p001, uv00, p011, uv01, p010, uv11, p000, uv10, GVector3.Left);
        AddAstrolabeCwQuad(st, p100, uv00, p110, uv01, p111, uv11, p101, uv10, GVector3.Right);
        AddAstrolabeCwQuad(st, p010, uv00, p011, uv01, p111, uv11, p110, uv10, GVector3.Up);
        AddAstrolabeCwQuad(st, p001, uv00, p000, uv01, p100, uv11, p101, uv10, GVector3.Down);
    }

    private static void AddAstrolabeFacetTriangle(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c)
    {
        GVector3 cross = (b - a).Cross(c - a);
        GVector3 centroid = (a + b + c) / 3.0f;
        GVector3 normal = cross.LengthSquared() > 1e-8f ? -cross.Normalized() : centroid.Normalized();
        if (normal.Dot(centroid) < 0.0f) normal = -normal;

        AddAstrolabeCwTriangle(
            st,
            a, new GVector2(0.0f, 0.0f),
            b, new GVector2(0.5f, 1.0f),
            c, new GVector2(1.0f, 0.0f),
            normal);
    }

    private static void AddAstrolabeCwQuad(
        SurfaceTool st,
        GVector3 v0, GVector2 uv0,
        GVector3 v1, GVector2 uv1,
        GVector3 v2, GVector2 uv2,
        GVector3 v3, GVector2 uv3,
        GVector3 outwardNormal)
    {
        AddAstrolabeCwTriangle(st, v0, uv0, v1, uv1, v2, uv2, outwardNormal);
        AddAstrolabeCwTriangle(st, v0, uv0, v2, uv2, v3, uv3, outwardNormal);
    }

    private static void AddAstrolabeCwTriangle(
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
