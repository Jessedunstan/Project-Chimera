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

    private static ShaderMaterial CreateBrineWheelSluiceStoneShaderMaterial()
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

                    float glacial_granite_h(vec2 uv) {
                        float block_y = smoothstep(0.04, 0.14, abs(fract(uv.y * 5.0) - 0.5));
                        float block_x = smoothstep(0.03, 0.12, abs(fract(uv.x * 4.0 + floor(uv.y * 5.0) * 0.5) - 0.5));
                        float frost_vein = 0.24 * sin(uv.x * 58.0 + sin(uv.y * 21.0)) * cos(uv.y * 46.0);
                        float grain = 0.14 * sin(uv.x * 135.0 + uv.y * 105.0);
                        return (block_y * block_x * 0.66) + frost_vein + grain;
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
                        float h0 = glacial_granite_h(v_uv);
                        float hx = glacial_granite_h(v_uv + vec2(0.008, 0.0));
                        float hy = glacial_granite_h(v_uv + vec2(0.0, 0.008));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.5)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.5));

                        vec3 shadow_col = COLOR.rgb * vec3(0.48, 0.58, 0.78);
                        vec3 highlight_col = COLOR.rgb * vec3(1.12, 1.08, 0.96);
                        ALBEDO = mix(shadow_col, highlight_col, smoothstep(0.12, 0.88, h0));
                        ROUGHNESS = mix(0.86, 0.54, smoothstep(0.20, 0.90, h0));
                        METALLIC = 0.08;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineWheelBronzeShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_rime_01 = 0.15;
                    uniform float u_torque_01 = 0.25;
                    uniform float u_integrity_01 = 1.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float hammered_bronze_h(vec2 uv) {
                        float flute = 0.45 * (0.5 + 0.5 * cos(uv.x * 44.0));
                        float peen = 0.34 * sin(uv.x * 86.0 + cos(uv.y * 32.0)) * cos(uv.y * 74.0);
                        float micro = 0.14 * sin(uv.x * 180.0) * sin(uv.y * 165.0);
                        return flute + peen + micro;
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
                        float h0 = hammered_bronze_h(v_uv);
                        float hx = hammered_bronze_h(v_uv + vec2(0.006, 0.0));
                        float hy = hammered_bronze_h(v_uv + vec2(0.0, 0.006));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.2)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.2));

                        vec3 bronze_shadow = COLOR.rgb * vec3(0.54, 0.44, 0.38);
                        vec3 bronze_lit = COLOR.rgb * vec3(1.20, 1.08, 0.88);
                        vec3 bronze_col = mix(bronze_shadow, bronze_lit, smoothstep(0.15, 0.85, h0));

                        vec3 frost_patina = vec3(0.68, 0.84, 0.94);
                        vec3 col = mix(bronze_col, frost_patina, clamp(u_rime_01 * 0.55, 0.0, 0.55));
                        vec3 strain_col = vec3(0.92, 0.32, 0.16);
                        col = mix(strain_col, col, smoothstep(0.25, 0.65, u_integrity_01));

                        float rune_wave = 0.5 + 0.5 * sin((v_uv.x * 20.0) - (u_sim_time * 3.0));
                        vec3 rune_col = vec3(0.24, 0.78, 0.98);
                        float glow = u_torque_01 * 0.32 * smoothstep(0.68, 0.98, rune_wave);

                        ALBEDO = col;
                        METALLIC = mix(0.86, 0.36, u_rime_01 * 0.65);
                        ROUGHNESS = mix(0.28, 0.68, clamp((u_rime_01 * 0.65) + ((1.0 - u_integrity_01) * 0.35), 0.0, 1.0));
                        EMISSION = rune_col * glow;
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineWheelRimeIceShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_rime_01 = 0.30;
                    uniform float u_slush_01 = 0.0;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float rime_crystal_h(vec2 uv) {
                        float needle = 0.46 * abs(sin(uv.x * 74.0 + uv.y * 19.0));
                        float crust = 0.34 * cos(uv.y * 62.0 - sin(uv.x * 26.0));
                        float frost = 0.20 * sin(uv.x * 160.0) * cos(uv.y * 145.0);
                        return needle + crust + frost;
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
                        float h0 = rime_crystal_h(v_uv);
                        float hx = rime_crystal_h(v_uv + vec2(0.007, 0.0));
                        float hy = rime_crystal_h(v_uv + vec2(0.0, 0.007));
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.8)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.8));

                        vec3 deep_glacier = vec3(0.36, 0.64, 0.88);
                        vec3 rime_highlight = vec3(0.90, 0.97, 1.00);
                        vec3 slush_tint = vec3(0.56, 0.68, 0.76);
                        vec3 col = mix(deep_glacier, rime_highlight, smoothstep(0.18, 0.88, h0));
                        col = mix(col, slush_tint, clamp(u_slush_01 * 0.55, 0.0, 0.55));

                        float glint = smoothstep(0.75, 0.98, 0.5 + 0.5 * sin(v_uv.x * 48.0 + u_sim_time * 2.0));
                        ALBEDO = col;
                        ROUGHNESS = mix(0.22, 0.52, smoothstep(0.2, 0.9, h0));
                        METALLIC = 0.05;
                        EMISSION = rime_highlight * (0.12 + (u_rime_01 * 0.18) + (glint * 0.12));
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateBrineWheelStreamShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_flow_speed = 1.8;
                    uniform float u_slush_01 = 0.0;
                    uniform float u_salinity_01 = 0.7;

                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    float brine_ripple_h(vec2 uv, float t, float speed) {
                        float flow = t * speed * 1.5;
                        float w1 = 0.45 * sin((uv.x * 26.0) - flow + sin(uv.y * 14.0));
                        float w2 = 0.30 * cos((uv.x * 54.0) - (flow * 1.7) - (uv.y * 24.0));
                        float ice_frazil = 0.20 * sin(uv.x * 115.0 - flow * 2.3) * cos(uv.y * 96.0);
                        return w1 + w2 + ice_frazil;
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
                        float h0 = brine_ripple_h(v_uv, u_sim_time, u_flow_speed);
                        float hx = brine_ripple_h(v_uv + vec2(0.008, 0.0), u_sim_time, u_flow_speed);
                        float hy = brine_ripple_h(v_uv + vec2(0.0, 0.008), u_sim_time, u_flow_speed);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 3.6)
                                                  - normalize(v_bitang_view) * ((hy - h0) * 3.6));

                        vec3 deep_brine = vec3(0.08, 0.38, 0.56);
                        vec3 salt_sheen = vec3(0.42, 0.78, 0.92);
                        vec3 frazil_slush = vec3(0.84, 0.94, 1.00);
                        vec3 base_col = mix(deep_brine, salt_sheen, clamp(u_salinity_01 * 0.65, 0.0, 0.65));
                        float foam = smoothstep(0.28, 0.86, (h0 * 0.5 + 0.5) + (u_slush_01 * 0.55));
                        ALBEDO = mix(base_col, frazil_slush, foam);
                        ROUGHNESS = mix(0.14, 0.48, foam);
                        METALLIC = 0.06;
                        EMISSION = frazil_slush * (0.16 + (foam * 0.28) + (u_slush_01 * 0.22));
                    }
                    """
            }
        };
    }

    // ------------------------------------------------------------------------
    // Strict Godot CW-Wound Procedural ArrayMesh Builders (Zero Primitives)
    // ------------------------------------------------------------------------

    private static void AddBrineWheelCwTriangle(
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

    private static void AddBrineWheelCwQuad(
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
        AddBrineWheelCwTriangle(st, v0, v1, v2, outwardNormal, color, uv0, uv1, uv2);
        AddBrineWheelCwTriangle(st, v0, v2, v3, outwardNormal, color, uv0, uv2, uv3);
    }

    private static void AddBrineWheelCwBox(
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

        AddBrineWheelCwQuad(st, p010, p110, p111, p011, GVector3.Up, color, u0, u1, u2, u3);
        AddBrineWheelCwQuad(st, p000, p001, p101, p100, GVector3.Down, color, u0, u1, u2, u3);
        AddBrineWheelCwQuad(st, p001, p011, p111, p101, GVector3.Back, color, u0, u1, u2, u3);
        AddBrineWheelCwQuad(st, p100, p110, p010, p000, GVector3.Forward, color, u0, u1, u2, u3);
        AddBrineWheelCwQuad(st, p000, p010, p011, p001, GVector3.Left, color, u0, u1, u2, u3);
        AddBrineWheelCwQuad(st, p101, p111, p110, p100, GVector3.Right, color, u0, u1, u2, u3);
    }

    private static void AddBrineWheelCwCylinderX(
        SurfaceTool st,
        GVector3 center,
        float radius,
        float lengthX,
        int segments,
        GColor color)
    {
        float hx = lengthX * 0.5f;
        var leftCenter = center + new GVector3(-hx, 0.0f, 0.0f);
        var rightCenter = center + new GVector3(hx, 0.0f, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float u0 = i / (float)segments;
            float u1 = (i + 1) / (float)segments;
            float a0 = u0 * MathF.Tau;
            float a1 = u1 * MathF.Tau;
            float y0 = MathF.Cos(a0) * radius;
            float z0 = MathF.Sin(a0) * radius;
            float y1 = MathF.Cos(a1) * radius;
            float z1 = MathF.Sin(a1) * radius;

            var l0 = leftCenter + new GVector3(0.0f, y0, z0);
            var l1 = leftCenter + new GVector3(0.0f, y1, z1);
            var r0 = rightCenter + new GVector3(0.0f, y0, z0);
            var r1 = rightCenter + new GVector3(0.0f, y1, z1);

            GVector3 radialN = new GVector3(0.0f, y0 + y1, z0 + z1).Normalized();
            AddBrineWheelCwQuad(st, l0, r0, r1, l1, radialN, color,
                new GVector2(0.0f, u0), new GVector2(1.0f, u0), new GVector2(1.0f, u1), new GVector2(0.0f, u1));
            AddBrineWheelCwTriangle(st, leftCenter, l1, l0, GVector3.Left, color,
                new GVector2(0.5f, 0.5f), new GVector2(u1, 0.0f), new GVector2(u0, 0.0f));
            AddBrineWheelCwTriangle(st, rightCenter, r0, r1, GVector3.Right, color,
                new GVector2(0.5f, 0.5f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f));
        }
    }

    private static ArrayMesh BuildCwGlacialSluiceTroughMesh(
        float paddleWidth,
        float sluiceLength,
        float sluiceDrop,
        float wheelRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var stoneCol = new GColor(0.36f, 0.42f, 0.50f);
        var iceTrimCol = new GColor(0.56f, 0.72f, 0.88f);

        float innerHalfW = (paddleWidth * 0.5f) + 0.16f;
        float wallThick = 0.24f;
        float wallHeight = 0.82f;
        float floorThick = 0.22f;

        // Sloping sluice trough segments along +Z
        const int segs = 8;
        for (int s = 0; s < segs; s++)
        {
            float t0 = s / (float)segs;
            float t1 = (s + 1) / (float)segs;
            float z0 = t0 * sluiceLength;
            float z1 = t1 * sluiceLength;
            float y0 = -t0 * sluiceDrop;
            float y1 = -t1 * sluiceDrop;
            float zMid = (z0 + z1) * 0.5f;
            float yMid = (y0 + y1) * 0.5f;
            float segLen = (z1 - z0) * 0.52f;

            // Sluice bed slab
            AddBrineWheelCwBox(st, new GVector3(0.0f, yMid - floorThick * 0.5f, zMid),
                new GVector3(innerHalfW + wallThick, floorThick * 0.5f, segLen), stoneCol);
            // Left & right cheek walls
            AddBrineWheelCwBox(st, new GVector3(-innerHalfW - (wallThick * 0.5f), yMid + (wallHeight * 0.4f), zMid),
                new GVector3(wallThick * 0.5f, wallHeight * 0.5f, segLen), s % 2 == 0 ? stoneCol : iceTrimCol);
            AddBrineWheelCwBox(st, new GVector3(innerHalfW + (wallThick * 0.5f), yMid + (wallHeight * 0.4f), zMid),
                new GVector3(wallThick * 0.5f, wallHeight * 0.5f, segLen), s % 2 == 0 ? stoneCol : iceTrimCol);
        }

        // Twin stone bearing pedestals supporting the bronze axle
        float axleZ = sluiceLength * 0.45f;
        float midY = -(sluiceDrop * 0.45f);
        float axleY = midY + wheelRadius;
        float pedestalH = MathF.Max(0.8f, axleY - midY + 0.35f);
        float pedX = innerHalfW + wallThick + 0.22f;

        AddBrineWheelCwBox(st, new GVector3(-pedX, midY + (pedestalH * 0.5f) - 0.15f, axleZ),
            new GVector3(0.24f, pedestalH * 0.5f, 0.34f), stoneCol);
        AddBrineWheelCwBox(st, new GVector3(pedX, midY + (pedestalH * 0.5f) - 0.15f, axleZ),
            new GVector3(0.24f, pedestalH * 0.5f, 0.34f), stoneCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwBronzeSpokedWaterwheelMesh(float wheelRadius, float paddleWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bronzeCol = new GColor(0.76f, 0.56f, 0.32f);
        var darkBronzeCol = new GColor(0.56f, 0.40f, 0.24f);
        var paddleCol = new GColor(0.64f, 0.46f, 0.26f);

        float halfW = paddleWidth * 0.5f;
        float rimInnerR = wheelRadius * 0.78f;
        float rimOuterR = wheelRadius * 0.90f;
        float spokeLen = rimInnerR;

        // Cast-bronze central axle hub
        AddBrineWheelCwCylinderX(st, GVector3.Zero, 0.24f, paddleWidth + 0.42f, 10, darkBronzeCol);

        // 8 radial bronze spokes on both wheel cheeks
        const int spokeCount = 8;
        for (int s = 0; s < spokeCount; s++)
        {
            float angle = (s / (float)spokeCount) * MathF.Tau;
            float cy = MathF.Cos(angle);
            float cz = MathF.Sin(angle);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (halfW - 0.06f);
                GVector3 inner = new(x, cy * 0.18f, cz * 0.18f);
                GVector3 outer = new(x, cy * spokeLen, cz * spokeLen);
                GVector3 tang = new(0.0f, -cz * 0.06f, cy * 0.06f);
                GVector3 thickX = new(0.045f, 0.0f, 0.0f);

                var a0 = inner - tang - thickX;
                var a1 = inner + tang - thickX;
                var a2 = inner + tang + thickX;
                var a3 = inner - tang + thickX;

                var b0 = outer - tang - thickX;
                var b1 = outer + tang - thickX;
                var b2 = outer + tang + thickX;
                var b3 = outer - tang + thickX;

                GVector2 u00 = new(0.0f, 0.0f);
                GVector2 u10 = new(1.0f, 0.0f);
                GVector2 u11 = new(1.0f, 1.0f);
                GVector2 u01 = new(0.0f, 1.0f);

                AddBrineWheelCwQuad(st, a0, b0, b1, a1, GVector3.Left, bronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, a2, b2, b3, a3, GVector3.Right, bronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, a1, b1, b2, a2, new GVector3(0.0f, -cz, cy), bronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, a3, b3, b0, a0, new GVector3(0.0f, cz, -cy), bronzeCol, u00, u10, u11, u01);
            }
        }

        // Dual bronze shroud rims (16 segments around circumference)
        const int rimSegs = 16;
        for (int r = 0; r < rimSegs; r++)
        {
            float t0 = r / (float)rimSegs;
            float t1 = (r + 1) / (float)rimSegs;
            float a0 = t0 * MathF.Tau;
            float a1 = t1 * MathF.Tau;

            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            for (int side = -1; side <= 1; side += 2)
            {
                float xIn = side * (halfW - 0.11f);
                float xOut = side * (halfW + 0.02f);
                float xMin = MathF.Min(xIn, xOut);
                float xMax = MathF.Max(xIn, xOut);

                var i0L = new GVector3(xMin, c0 * rimInnerR, s0 * rimInnerR);
                var i1L = new GVector3(xMin, c1 * rimInnerR, s1 * rimInnerR);
                var o0L = new GVector3(xMin, c0 * rimOuterR, s0 * rimOuterR);
                var o1L = new GVector3(xMin, c1 * rimOuterR, s1 * rimOuterR);

                var i0R = new GVector3(xMax, c0 * rimInnerR, s0 * rimInnerR);
                var i1R = new GVector3(xMax, c1 * rimInnerR, s1 * rimInnerR);
                var o0R = new GVector3(xMax, c0 * rimOuterR, s0 * rimOuterR);
                var o1R = new GVector3(xMax, c1 * rimOuterR, s1 * rimOuterR);

                GVector3 outRad = new GVector3(0.0f, c0 + c1, s0 + s1).Normalized();
                GVector2 u00 = new(t0, 0.0f);
                GVector2 u10 = new(t1, 0.0f);
                GVector2 u11 = new(t1, 1.0f);
                GVector2 u01 = new(t0, 1.0f);

                AddBrineWheelCwQuad(st, o0L, o1L, o1R, o0R, outRad, bronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, i0R, i1R, i1L, i0L, -outRad, bronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, i0L, i1L, o1L, o0L, GVector3.Left, darkBronzeCol, u00, u10, u11, u01);
                AddBrineWheelCwQuad(st, o0R, o1R, i1R, i0R, GVector3.Right, darkBronzeCol, u00, u10, u11, u01);
            }
        }

        // 12 undershot bronze-shod paddles spanning between the dual rims
        const int paddleCount = 12;
        float paddleInnerR = rimInnerR + 0.04f;
        float paddleOuterR = wheelRadius;
        float paddleHalfX = halfW - 0.04f;

        for (int p = 0; p < paddleCount; p++)
        {
            float angle = (p / (float)paddleCount) * MathF.Tau;
            float cy = MathF.Cos(angle);
            float cz = MathF.Sin(angle);
            GVector3 radDir = new(0.0f, cy, cz);
            GVector3 tangDir = new(0.0f, -cz, cy);

            GVector3 innerCenter = radDir * paddleInnerR;
            GVector3 outerCenter = (radDir * paddleOuterR) + (tangDir * 0.08f);
            GVector3 thick = tangDir * 0.035f;

            var p00L = innerCenter - thick + new GVector3(-paddleHalfX, 0.0f, 0.0f);
            var p01L = outerCenter - thick + new GVector3(-paddleHalfX, 0.0f, 0.0f);
            var p10L = innerCenter + thick + new GVector3(-paddleHalfX, 0.0f, 0.0f);
            var p11L = outerCenter + thick + new GVector3(-paddleHalfX, 0.0f, 0.0f);

            var p00R = innerCenter - thick + new GVector3(paddleHalfX, 0.0f, 0.0f);
            var p01R = outerCenter - thick + new GVector3(paddleHalfX, 0.0f, 0.0f);
            var p10R = innerCenter + thick + new GVector3(paddleHalfX, 0.0f, 0.0f);
            var p11R = outerCenter + thick + new GVector3(paddleHalfX, 0.0f, 0.0f);

            GVector2 u0 = new(0.0f, 0.0f);
            GVector2 u1 = new(1.0f, 0.0f);
            GVector2 u2 = new(1.0f, 1.0f);
            GVector2 u3 = new(0.0f, 1.0f);

            AddBrineWheelCwQuad(st, p00L, p01L, p01R, p00R, -tangDir, paddleCol, u0, u1, u2, u3);
            AddBrineWheelCwQuad(st, p10R, p11R, p11L, p10L, tangDir, paddleCol, u0, u1, u2, u3);
            AddBrineWheelCwQuad(st, p01L, p11L, p11R, p01R, radDir, paddleCol, u0, u1, u2, u3);
            AddBrineWheelCwQuad(st, p10L, p00L, p00R, p10R, -radDir, paddleCol, u0, u1, u2, u3);
            AddBrineWheelCwQuad(st, p00L, p10L, p11L, p01L, GVector3.Left, darkBronzeCol, u0, u1, u2, u3);
            AddBrineWheelCwQuad(st, p01R, p11R, p10R, p00R, GVector3.Right, darkBronzeCol, u0, u1, u2, u3);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwRimeIceRimMesh(float wheelRadius, float paddleWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var rimeCol = new GColor(0.84f, 0.94f, 1.00f);
        float halfW = (paddleWidth * 0.5f) + 0.06f;
        float rInner = wheelRadius * 0.87f;
        float rOuter = wheelRadius * 1.05f;

        const int segs = 16;
        for (int i = 0; i < segs; i++)
        {
            float t0 = i / (float)segs;
            float t1 = (i + 1) / (float)segs;
            float a0 = t0 * MathF.Tau;
            float a1 = t1 * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            float jag0 = (i % 2 == 0) ? 0.05f : 0.0f;
            float jag1 = ((i + 1) % 2 == 0) ? 0.05f : 0.0f;

            var i0L = new GVector3(-halfW, c0 * rInner, s0 * rInner);
            var i1L = new GVector3(-halfW, c1 * rInner, s1 * rInner);
            var o0L = new GVector3(-halfW, c0 * (rOuter + jag0), s0 * (rOuter + jag0));
            var o1L = new GVector3(-halfW, c1 * (rOuter + jag1), s1 * (rOuter + jag1));

            var i0R = new GVector3(halfW, c0 * rInner, s0 * rInner);
            var i1R = new GVector3(halfW, c1 * rInner, s1 * rInner);
            var o0R = new GVector3(halfW, c0 * (rOuter + jag0), s0 * (rOuter + jag0));
            var o1R = new GVector3(halfW, c1 * (rOuter + jag1), s1 * (rOuter + jag1));

            GVector3 outN = new GVector3(0.0f, c0 + c1, s0 + s1).Normalized();
            GVector2 u00 = new(t0, 0.0f);
            GVector2 u10 = new(t1, 0.0f);
            GVector2 u11 = new(t1, 1.0f);
            GVector2 u01 = new(t0, 1.0f);

            AddBrineWheelCwQuad(st, o0L, o1L, o1R, o0R, outN, rimeCol, u00, u10, u11, u01);
            AddBrineWheelCwQuad(st, i0R, i1R, i1L, i0L, -outN, rimeCol, u00, u10, u11, u01);
            AddBrineWheelCwQuad(st, i0L, i1L, o1L, o0L, GVector3.Left, rimeCol, u00, u10, u11, u01);
            AddBrineWheelCwQuad(st, o0R, o1R, i1R, i0R, GVector3.Right, rimeCol, u00, u10, u11, u01);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwFrostMillTorqueShaftMesh(float paddleWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bronzeCol = new GColor(0.74f, 0.54f, 0.30f);
        var crownCol = new GColor(0.84f, 0.66f, 0.38f);

        float shaftStart = (paddleWidth * 0.5f) + 0.16f;
        float shaftLen = 1.10f;
        AddBrineWheelCwCylinderX(st, new GVector3(shaftStart + (shaftLen * 0.5f), 0.0f, 0.0f), 0.11f, shaftLen, 8, bronzeCol);

        // Keyed frost-mill crown gear at the end of the shaft
        float gearX = shaftStart + shaftLen - 0.14f;
        AddBrineWheelCwCylinderX(st, new GVector3(gearX, 0.0f, 0.0f), 0.34f, 0.16f, 10, crownCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwDeIcerScraperBladeMesh(float paddleWidth)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var ironCol = new GColor(0.42f, 0.46f, 0.52f);
        var bronzeBracketCol = new GColor(0.66f, 0.50f, 0.30f);

        // Chisel-edge scraper bar spanning across wheel rim width
        AddBrineWheelCwBox(st, GVector3.Zero, new GVector3((paddleWidth * 0.5f) + 0.08f, 0.06f, 0.14f), ironCol);
        // Side mounting arms
        AddBrineWheelCwBox(st, new GVector3(-(paddleWidth * 0.5f) - 0.08f, -0.18f, 0.12f), new GVector3(0.05f, 0.22f, 0.06f), bronzeBracketCol);
        AddBrineWheelCwBox(st, new GVector3((paddleWidth * 0.5f) + 0.08f, -0.18f, 0.12f), new GVector3(0.05f, 0.22f, 0.06f), bronzeBracketCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwFrostMillHousingMesh(float halfHeight)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var stoneCol = new GColor(0.38f, 0.44f, 0.52f);
        var capCol = new GColor(0.56f, 0.66f, 0.78f);

        float h = MathF.Max(0.65f, halfHeight);
        AddBrineWheelCwBox(st, new GVector3(0.0f, -h * 0.45f, 0.0f), new GVector3(0.48f, h * 0.55f, 0.52f), stoneCol);
        AddBrineWheelCwBox(st, new GVector3(0.0f, h * 0.16f, 0.0f), new GVector3(0.54f, 0.12f, 0.58f), capCol);

        return st.Commit();
    }

    private static ArrayMesh BuildCwBrineSluiceStreamMesh(
        float paddleWidth,
        float sluiceLength,
        float sluiceDrop)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var brineCol = new GColor(0.32f, 0.76f, 0.94f);
        float halfW = (paddleWidth * 0.5f) + 0.08f;

        const int segs = 8;
        for (int s = 0; s < segs; s++)
        {
            float t0 = s / (float)segs;
            float t1 = (s + 1) / (float)segs;
            float z0 = t0 * sluiceLength;
            float z1 = t1 * sluiceLength;
            float y0 = (-t0 * sluiceDrop) + 0.24f;
            float y1 = (-t1 * sluiceDrop) + 0.24f;

            AddBrineWheelCwQuad(
                st,
                new GVector3(-halfW, y0, z0),
                new GVector3(halfW, y0, z0),
                new GVector3(halfW, y1, z1),
                new GVector3(-halfW, y1, z1),
                GVector3.Up,
                brineCol,
                new GVector2(t0, 0.0f),
                new GVector2(t0, 1.0f),
                new GVector2(t1, 1.0f),
                new GVector2(t1, 0.0f));
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwDeIceCrystalSprayMesh(float baseRadius, float height)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var iceSprayCol = new GColor(0.84f, 0.96f, 1.00f);
        var baseCenter = GVector3.Zero;
        var tipCenter = new GVector3(0.0f, height, 0.0f);
        const int segs = 8;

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

            var b0 = new GVector3(c0 * baseRadius * 0.45f, 0.0f, s0 * baseRadius * 0.45f);
            var b1 = new GVector3(c1 * baseRadius * 0.45f, 0.0f, s1 * baseRadius * 0.45f);
            var t0 = new GVector3(c0 * baseRadius, height, s0 * baseRadius);
            var t1 = new GVector3(c1 * baseRadius, height, s1 * baseRadius);

            GVector3 outN = new GVector3(c0 + c1, 0.2f, s0 + s1).Normalized();
            AddBrineWheelCwQuad(st, b0, t0, t1, b1, outN, iceSprayCol,
                new GVector2(u0, 0.0f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f), new GVector2(u1, 0.0f));
            AddBrineWheelCwTriangle(st, tipCenter, t0, t1, GVector3.Up, iceSprayCol,
                new GVector2(0.5f, 0.5f), new GVector2(u0, 1.0f), new GVector2(u1, 1.0f));
            AddBrineWheelCwTriangle(st, baseCenter, b1, b0, GVector3.Down, iceSprayCol,
                new GVector2(0.5f, 0.5f), new GVector2(u1, 0.0f), new GVector2(u0, 0.0f));
        }

        return st.Commit();
    }
}
