using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Sprints C &amp; D mathematical procedural shaders &amp; botanical meshes for Radial Hollow Earth:
/// alpha-cutout Tier 2 canopy card clusters, real 3D grass blades, ground detail/root mounds,
/// fractal gap ferns/palms with independent strand sway, peyote/barrel cacti, volcanic cushion rosettes,
/// extreme-depth mushroom gill &amp; cap bumps, glowing drop pods, and Voronoi magma crust bump mapping.
/// </summary>
public partial class MainWorld
{
    private static void EmitTriCwUv2(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector2 uv2)
    {
        GVector3 faceN = (nA + nB + nC) / 3.0f;
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        if (cross.Dot(faceN) > 0.0f)
        {
            (b, c) = (c, b);
            (nB, nC) = (nC, nB);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
        }
        st.SetColor(colA); st.SetNormal(nA.Normalized()); st.SetUV(uvA); st.SetUV2(uv2); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(nB.Normalized()); st.SetUV(uvB); st.SetUV2(uv2); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(nC.Normalized()); st.SetUV(uvC); st.SetUV2(uv2); st.AddVertex(c);
    }

    private static void EmitTaperedBranchTubeWithUv2Cw(
        SurfaceTool st,
        ReadOnlySpan<GVector3> spine,
        ReadOnlySpan<float> radii,
        int segs,
        GColor botCol,
        GColor topCol)
    {
        GVector2 barkUv2 = new(-1.0f, 0.0f);
        for (int sIdx = 0; sIdx < spine.Length - 1; sIdx++)
        {
            GVector3 p0 = spine[sIdx];
            GVector3 p1 = spine[sIdx + 1];
            GVector3 tang0 = (sIdx == 0 ? (p1 - p0) : (spine[sIdx + 1] - spine[sIdx - 1])).Normalized();
            GVector3 tang1 = (sIdx + 2 < spine.Length ? (spine[sIdx + 2] - p0) : (p1 - p0)).Normalized();

            GVector3 ref0 = MathF.Abs(tang0.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            GVector3 u0 = ref0.Cross(tang0).Normalized();
            GVector3 w0 = tang0.Cross(u0).Normalized();
            GVector3 ref1 = MathF.Abs(tang1.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            GVector3 u1 = ref1.Cross(tang1).Normalized();
            GVector3 w1 = tang1.Cross(u1).Normalized();

            float f0 = (float)sIdx / (spine.Length - 1);
            float f1 = (float)(sIdx + 1) / (spine.Length - 1);
            GColor c0 = botCol.Lerp(topCol, f0);
            GColor c1 = botCol.Lerp(topCol, f1);

            for (int i = 0; i < segs; i++)
            {
                float a0 = TwoPiTrees * i / segs;
                float a1 = TwoPiTrees * (i + 1) / segs;
                float ca0 = MathF.Cos(a0), sa0 = MathF.Sin(a0);
                float ca1 = MathF.Cos(a1), sa1 = MathF.Sin(a1);

                GVector3 n00 = (u0 * ca0 + w0 * sa0).Normalized();
                GVector3 n01 = (u0 * ca1 + w0 * sa1).Normalized();
                GVector3 n10 = (u1 * ca0 + w1 * sa0).Normalized();
                GVector3 n11 = (u1 * ca1 + w1 * sa1).Normalized();

                GVector3 v00 = p0 + n00 * radii[sIdx];
                GVector3 v01 = p0 + n01 * radii[sIdx];
                GVector3 v10 = p1 + n10 * radii[sIdx + 1];
                GVector3 v11 = p1 + n11 * radii[sIdx + 1];

                float uTex0 = (float)i / segs;
                float uTex1 = (float)(i + 1) / segs;
                EmitTriCwUv2(st, v00, v01, v11, n00, n01, n11, c0, c0, c1, new GVector2(uTex0, f0), new GVector2(uTex1, f0), new GVector2(uTex1, f1), barkUv2);
                EmitTriCwUv2(st, v00, v11, v10, n00, n11, n10, c0, c1, c1, new GVector2(uTex0, f0), new GVector2(uTex1, f1), new GVector2(uTex0, f1), barkUv2);

                if (sIdx == 0)
                {
                    GVector3 capN = -tang0;
                    EmitTriCwUv2(st, p0, v01, v00, capN, capN, capN, c0, c0, c0, new GVector2(0.5f, 0f), new GVector2(uTex1, 0f), new GVector2(uTex0, 0f), barkUv2);
                }
                if (sIdx == spine.Length - 2)
                {
                    GVector3 capN = tang1;
                    EmitTriCwUv2(st, p1, v10, v11, capN, capN, capN, c1, c1, c1, new GVector2(0.5f, 1f), new GVector2(uTex0, 1f), new GVector2(uTex1, 1f), barkUv2);
                }
            }
        }
    }

    private static void EmitCrossedCardQuadCw(
        SurfaceTool st,
        GVector3 center,
        GVector3 tangentU,
        GVector3 tangentV,
        GVector3 normalHint,
        GColor baseCol,
        GColor tipCol,
        float clusterSeed)
    {
        GVector3 p00 = center - tangentU - tangentV * 0.25f;
        GVector3 p10 = center + tangentU - tangentV * 0.25f;
        GVector3 p11 = center + tangentU + tangentV * 1.45f;
        GVector3 p01 = center - tangentU + tangentV * 1.45f;
        GVector3 n = normalHint.LengthSquared() > 1e-6f ? normalHint.Normalized() : GVector3.Up;
        GVector2 u00 = new(0f, 0f), u10 = new(1f, 0f), u11 = new(1f, 1f), u01 = new(0f, 1f);
        GVector2 uv2 = new(clusterSeed, 0f);

        EmitTriCwUv2(st, p00, p01, p11, n, n, n, baseCol, tipCol, tipCol, u00, u01, u11, uv2);
        EmitTriCwUv2(st, p00, p11, p10, n, n, n, baseCol, tipCol, baseCol, u00, u11, u10, uv2);
    }

    private static ArrayMesh BuildAlphaCutoutCanopyClusterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GColor barkBot = new(0.84f, 0.78f, 0.74f, 1.0f), barkTop = new(0.96f, 0.92f, 0.88f, 1.0f);
        Span<GVector3> branchSpine = stackalloc GVector3[4];
        Span<float> branchRadii = stackalloc float[4];
        Span<GVector3> twigSpine = stackalloc GVector3[3];
        Span<float> twigRadii = stackalloc float[3];
        for (int b = 0; b < 3; b++)
        {
            float yaw = 0.35f + b * (TwoPiTrees / 3.0f);
            GVector3 dirOut = new(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            GVector3 dirTan = new(dirOut.Z, 0f, -dirOut.X);
            branchSpine[0] = new GVector3(0f, -0.34f, 0f);
            branchSpine[1] = dirOut * 0.22f + dirTan * 0.04f + new GVector3(0f, -0.16f, 0f);
            branchSpine[2] = dirOut * 0.48f - dirTan * 0.03f + new GVector3(0f, 0.02f, 0f);
            branchSpine[3] = dirOut * 0.72f + new GVector3(0f, 0.16f, 0f);
            branchRadii[0] = 0.082f;
            branchRadii[1] = 0.062f;
            branchRadii[2] = 0.040f;
            branchRadii[3] = 0.018f;
            EmitTaperedBranchTubeWithUv2Cw(st, branchSpine, branchRadii, segs: 6, barkBot, barkTop);

            float forkSign = (b & 1) == 0 ? 1.0f : -1.0f;
            twigSpine[0] = branchSpine[1];
            twigSpine[1] = branchSpine[1] + dirOut * 0.20f + dirTan * (0.18f * forkSign) + new GVector3(0f, 0.15f, 0f);
            twigSpine[2] = branchSpine[1] + dirOut * 0.36f + dirTan * (0.30f * forkSign) + new GVector3(0f, 0.28f, 0f);
            twigRadii[0] = 0.048f;
            twigRadii[1] = 0.030f;
            twigRadii[2] = 0.014f;
            EmitTaperedBranchTubeWithUv2Cw(st, twigSpine, twigRadii, segs: 6, barkBot, barkTop);
        }

        // 34 crossed multi-tiered foliage card clusters (replaces solid boxes on Tier 2 trees)
        for (int i = 0; i < 34; i++)
        {
            float h0 = MathF.Sin(i * 12.9898f + 4.14f) * 43758.5453f; float r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(i * 78.233f + 1.97f) * 28411.317f; float r1 = h1 - MathF.Floor(h1);
            float angle, radial, yPos, scale;
            if (i < 15)
            {
                angle = (i / 15.0f) * TwoPiTrees + (r0 - 0.5f) * 0.34f;
                radial = 0.68f + r1 * 0.38f; yPos = -0.08f + (r0 - 0.4f) * 0.18f; scale = 0.56f + r1 * 0.16f;
            }
            else if (i < 27)
            {
                angle = ((i - 15) / 12.0f) * TwoPiTrees + 0.32f + (r0 - 0.5f) * 0.40f;
                radial = 0.34f + r1 * 0.30f; yPos = 0.14f + r0 * 0.16f; scale = 0.50f + r1 * 0.14f;
            }
            else
            {
                angle = ((i - 27) / 7.0f) * TwoPiTrees + 0.18f + (r0 - 0.5f) * 0.45f;
                radial = 0.06f + r1 * 0.22f; yPos = 0.34f + r0 * 0.16f; scale = 0.44f + r1 * 0.12f;
            }

            GVector3 cPos = new(MathF.Cos(angle) * radial, yPos, MathF.Sin(angle) * radial);
            GVector3 radDir = new GVector3(MathF.Cos(angle), 0.22f + r0 * 0.25f, MathF.Sin(angle)).Normalized();
            GVector3 side = new(-MathF.Sin(angle), 0f, MathF.Cos(angle));
            float hueJit = (r0 - 0.5f) * 0.14f;
            float shadeBase = 0.56f + hueJit * 0.25f;
            float shadeTip = 0.94f + r1 * 0.06f;
            GColor cBase = new(shadeBase, shadeBase, shadeBase, 1.0f);
            GColor cTip = new(shadeTip, shadeTip, shadeTip, 1.0f);
            GVector3 nUp = (radDir * 0.55f + GVector3.Up * 0.85f).Normalized();

            EmitCrossedCardQuadCw(st, cPos, side * (scale * 0.92f), (radDir * 0.86f + GVector3.Up * 0.38f).Normalized() * (scale * 0.92f), nUp, cBase, cTip, r0);
            EmitCrossedCardQuadCw(st, cPos, (radDir * 0.72f + side * 0.68f).Normalized() * (scale * 0.90f), GVector3.Up * (scale * 0.82f) + radDir * (scale * 0.28f), nUp, cBase * 0.92f, cTip, r1);
        }
        return st.Commit();
    }

    private ShaderMaterial CreateTier2CanopyCardShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec2 v_uv;
                    varying vec2 v_uv2;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;

                    void eval_serrated_leaflet(
                        vec2 p, vec2 root, float angle, float len, float wid, float leaf_seed,
                        inout float best_alpha, inout float out_lx, inout float out_t,
                        inout float out_tooth, inout float out_seed)
                    {
                        vec2 d = p - root;
                        float c = cos(angle), s = sin(angle);
                        float lx = d.x * c - d.y * s;
                        float ly = d.x * s + d.y * c;
                        float t = clamp(ly / len, 0.0, 1.0);
                        float in_len = step(0.0, ly) * step(ly, len);
                        float tooth_wave = max(0.0, sin(t * 34.0 + leaf_seed * 6.28318));
                        float tooth = 1.0 - 0.22 * pow(tooth_wave, 1.35) * smoothstep(0.08, 0.26, t) * (1.0 - smoothstep(0.82, 0.98, t));
                        float env = max(0.008, wid * pow(sin(t * 3.14159265), 0.68) * (1.08 - 0.24 * t) * tooth);
                        float cov = in_len * (1.0 - smoothstep(env * 0.72, env + 0.015, abs(lx)));
                        if (cov > best_alpha) {
                            best_alpha = cov;
                            out_lx = clamp(lx / env, -1.0, 1.0);
                            out_t = t;
                            out_tooth = tooth_wave;
                            out_seed = leaf_seed;
                        }
                    }

                    float eval_canopy_cluster(
                        vec2 uv, float seed,
                        out float out_lx, out float out_t, out float out_tooth,
                        out float out_is_twig, out float out_leaf_seed)
                    {
                        vec2 p = vec2((uv.x - 0.5) * 2.0, uv.y);
                        float tilt = (seed - 0.5) * 0.26;
                        p.x += sin(uv.y * 2.8 + seed * 6.28318) * 0.045;

                        // Branching central rachis + two lateral sub-twigs
                        float main_twig = (1.0 - smoothstep(0.013, 0.028, abs(p.x - tilt * uv.y * 0.35))) * step(0.01, uv.y) * step(uv.y, 0.90);
                        vec2 p_l = p - vec2(-0.02, 0.22);
                        float side_l = (1.0 - smoothstep(0.010, 0.022, abs(p_l.x * 0.80 + p_l.y * 0.60))) * step(0.0, p_l.y) * step(p_l.y, 0.36);
                        vec2 p_r = p - vec2(0.02, 0.28);
                        float side_r = (1.0 - smoothstep(0.010, 0.022, abs(p_r.x * 0.80 - p_r.y * 0.60))) * step(0.0, p_r.y) * step(p_r.y, 0.36);
                        float twig_m = max(main_twig, max(side_l, side_r));

                        float best_a = 0.0;
                        out_lx = 0.0;
                        out_t = clamp(uv.y, 0.0, 1.0);
                        out_tooth = 0.0;
                        out_leaf_seed = seed;

                        // Lower lateral shoot leaflets (left & right)
                        eval_serrated_leaflet(p, vec2(-0.18, 0.30),  1.12 + tilt, 0.34, 0.115, fract(seed + 0.11), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(-0.26, 0.39),  0.88 + tilt, 0.32, 0.105, fract(seed + 0.23), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(-0.14, 0.26),  1.42 + tilt, 0.28, 0.095, fract(seed + 0.37), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2( 0.18, 0.36), -1.10 + tilt, 0.34, 0.115, fract(seed + 0.43), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2( 0.26, 0.45), -0.86 + tilt, 0.32, 0.105, fract(seed + 0.57), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2( 0.14, 0.32), -1.40 + tilt, 0.28, 0.095, fract(seed + 0.61), best_a, out_lx, out_t, out_tooth, out_leaf_seed);

                        // Central spray: 4 staggered serrated pairs + terminal leaflet
                        eval_serrated_leaflet(p, vec2(0.00, 0.14),  0.96 + tilt, 0.38, 0.120, fract(seed + 0.17), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.00, 0.17), -0.98 + tilt, 0.37, 0.120, fract(seed + 0.29), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.01, 0.38),  0.76 + tilt, 0.41, 0.125, fract(seed + 0.47), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(-0.01, 0.41), -0.78 + tilt, 0.40, 0.125, fract(seed + 0.53), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.01, 0.58),  0.56 + tilt, 0.37, 0.115, fract(seed + 0.67), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(-0.01, 0.61), -0.58 + tilt, 0.36, 0.115, fract(seed + 0.73), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.00, 0.74),  0.34 + tilt, 0.28, 0.095, fract(seed + 0.81), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.00, 0.76), -0.36 + tilt, 0.28, 0.095, fract(seed + 0.89), best_a, out_lx, out_t, out_tooth, out_leaf_seed);
                        eval_serrated_leaflet(p, vec2(0.00, 0.78),  0.04 + tilt * 0.5, 0.26, 0.100, fract(seed + 0.95), best_a, out_lx, out_t, out_tooth, out_leaf_seed);

                        out_is_twig = step(best_a, twig_m * 0.95) * step(0.35, twig_m);
                        return max(twig_m, best_a);
                    }

                    float leaflet_vein_height(vec2 uv, float seed) {
                        float lx, lt, ltooth, is_twig, lseed;
                        eval_canopy_cluster(uv, seed, lx, lt, ltooth, is_twig, lseed);
                        float alx = abs(lx);
                        float midrib = -exp(-alx * 13.0) * 0.58 * (1.0 - smoothstep(0.86, 1.0, lt) * 0.45);
                        float lat_vein = pow(0.5 + 0.5 * cos((lt * 13.0 - alx * 4.8) * 3.14159265), 3.0)
                                       * smoothstep(0.08, 0.28, alx) * (1.0 - smoothstep(0.85, 1.0, alx)) * 0.46;
                        float cupped = (1.0 - lx * lx) * 0.26;
                        float serr_bevel = smoothstep(0.62, 0.98, alx) * (ltooth - 0.5) * 0.34;
                        float micro_cell = 0.09 * sin(uv.x * 78.0) * cos(uv.y * 84.0);
                        return midrib + lat_vein + cupped + serr_bevel + micro_cell;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_uv2 = UV2;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 r_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(r_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 t_a = normalize(cross(ref_ax, r_up));
                        float is_leaf = step(-0.5, UV2.x);
                        float flutter = sin(TIME * 2.1 + dot(wpos, vec3(0.25, 0.18, 0.29)) + UV2.x * 6.2831) * 0.055 * smoothstep(0.15, 1.0, UV.y) * is_leaf;
                        wpos += t_a * flutter;
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = r_up;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }

                    void fragment() {
                        float uv_fw = max(length(fwidth(v_uv)), 1e-4);
                        float dist_aa = smoothstep(0.012, 0.085, uv_fw);
                        if (v_uv2.x < -0.5) {
                            ALPHA = 1.0;
                            ALPHA_SCISSOR_THRESHOLD = 0.45;
                            float eps = 0.012;
                            float b_junction = max(1.0 - smoothstep(0.0, 0.30, v_uv.y), smoothstep(0.75, 1.0, v_uv.y) * 0.72);
                            float b_flow = sin(v_uv.y * 8.0 + v_uv.x * 6.28318) * 0.85 + v_uv.y * 1.4;
                            float b_knot = exp(-pow(length(fract(vec2(v_uv.x * 2.0, v_uv.y * 3.0)) - 0.5) * 3.2, 2.0));
                            float b0 = mix(pow(0.5 + 0.5 * cos(v_uv.x * 37.699 + b_flow + b_knot * 2.0), 1.4), 0.55, smoothstep(0.55, 0.82, sin(v_uv.y * 13.0)) * 0.45);
                            b0 = mix(b0, smoothstep(0.18, 0.84, b0) * 1.18, b_junction * 0.75);
                            float bx = pow(0.5 + 0.5 * cos((v_uv.x + eps) * 37.699 + b_flow + b_knot * 2.0), 1.4);
                            float by = pow(0.5 + 0.5 * cos(v_uv.x * 37.699 + sin((v_uv.y + eps) * 8.0 + v_uv.x * 6.28318) * 0.85 + (v_uv.y + eps) * 1.4 + b_knot * 2.0), 1.4);
                            float bump_fade = 1.0 - dist_aa * 0.72;
                            vec3 n_bark = normalize(NORMAL - normalize(v_tang_view) * ((bx - b0) * 1.9 * bump_fade) - normalize(v_bitang_view) * ((by - b0) * 1.2 * bump_fade));
                            NORMAL = FRONT_FACING ? n_bark : -n_bark;
                            ALBEDO = vec3(0.36, 0.24, 0.16) * mix(0.70, 1.20, clamp(b0, 0.0, 1.0));
                            ROUGHNESS = clamp(mix(0.86, 0.95, dist_aa), 0.78, 0.96);
                            SPECULAR = 0.11;
                        } else {
                            float lx, lt, ltooth, is_twig, lseed;
                            float alpha = eval_canopy_cluster(v_uv, v_uv2.x, lx, lt, ltooth, is_twig, lseed);
                            ALPHA = alpha;
                            ALPHA_SCISSOR_THRESHOLD = 0.46;

                            float eps = clamp(0.010 + uv_fw * 0.25, 0.010, 0.028);
                            float h0 = leaflet_vein_height(v_uv, v_uv2.x);
                            float hx = leaflet_vein_height(v_uv + vec2(eps, 0.0), v_uv2.x);
                            float hy = leaflet_vein_height(v_uv + vec2(0.0, eps), v_uv2.x);
                            float bump_scale = mix(2.35, 0.65, dist_aa) * (1.0 - is_twig * 0.7);
                            vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * bump_scale) - normalize(v_bitang_view) * ((hy - h0) * bump_scale));
                            NORMAL = FRONT_FACING ? n_pert : -n_pert;

                            float sun_dot = smoothstep(-0.38, 0.75, dot(normalize(v_world_n), normalize(v_radial_up)));
                            float vein_hi = smoothstep(0.15, 0.65, h0);
                            float is_green = step(COLOR.r * 0.98, COLOR.g) * step(COLOR.b * 0.98, COLOR.g);
                            vec3 shadow_mul = mix(vec3(0.46, 0.42, 0.66), vec3(0.36, 0.48, 0.54), is_green);
                            vec3 mid_mul = mix(vec3(0.92, 0.88, 1.08), vec3(0.84, 1.06, 0.74), is_green);
                            vec3 sun_mul = mix(vec3(1.18, 1.04, 1.28), vec3(1.20, 1.26, 0.60), is_green);
                            vec3 sun_add = mix(vec3(0.03, 0.01, 0.05), vec3(0.03, 0.05, 0.005), is_green);

                            float leaf_var = 0.86 + 0.26 * lseed;
                            vec3 shadow_col = COLOR.rgb * shadow_mul * (0.85 + 0.15 * lt);
                            vec3 mid_col = COLOR.rgb * mid_mul * leaf_var;
                            vec3 crown_col = COLOR.rgb * sun_mul * leaf_var + sun_add;
                            float grad_t = clamp(lt * 0.68 + v_uv.y * 0.32, 0.0, 1.0);
                            vec3 col = mix(shadow_col, mid_col, smoothstep(0.06, 0.55, grad_t + vein_hi * 0.16));
                            col = mix(col, crown_col, smoothstep(0.48, 0.96, grad_t) * (0.35 + 0.65 * sun_dot));
                            col = mix(col, COLOR.rgb * vec3(0.54, 0.44, 0.32), is_twig);

                            vec3 sun_view = normalize((VIEW_MATRIX * vec4(normalize(u_sphere_center - v_world_pos), 0.0)).xyz);
                            float rim = pow(1.0 - clamp(abs(dot(n_pert, normalize(VIEW))), 0.0, 1.0), 2.1);
                            float backlit = pow(clamp(dot(-normalize(VIEW), sun_view), 0.0, 1.0), 2.4);
                            float sss = (rim * 0.48 + backlit * 0.72) * (0.30 + 0.70 * lt) * (1.0 - is_twig);
                            float waxy = step(0.45, v_uv2.x) * (1.0 - is_twig);

                            ALBEDO = col;
                            BACKLIGHT = col * mix(vec3(0.94, 0.92, 1.18), vec3(1.04, 1.24, 0.56), is_green) * (0.62 * (1.0 - is_twig));
                            EMISSION = col * mix(vec3(0.68, 0.52, 1.05), vec3(0.36, 0.60, 0.18), is_green) * (sss * 0.24);
                            float base_rough = mix(mix(0.76, 0.58, lt), mix(0.50, 0.34, lt), waxy);
                            ROUGHNESS = clamp(mix(mix(base_rough, 0.88, is_twig), 0.86, dist_aa), 0.34, 0.90);
                            SPECULAR = mix(mix(0.16, 0.32, waxy) * (1.0 - is_twig * 0.5), 0.10, dist_aa);
                        }
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialCanopyMaterial = mat;
        return mat;
    }

    private static ArrayMesh BuildGrassBladeTuftMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int bladeCount = 7;
        const int segs = 3;

        for (int b = 0; b < bladeCount; b++)
        {
            float az = TwoPiTrees * b / bladeCount + (b % 2) * 0.25f;
            float lean = 0.24f + (b % 3) * 0.14f;
            GVector3 dir = new(MathF.Cos(az), 0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0f, dir.X);
            GVector3 origin = dir * (0.04f + (b % 3) * 0.06f);
            float hScale = 0.78f + (b % 3) * 0.18f;

            for (int s = 0; s < segs; s++)
            {
                float t0 = (float)s / segs;
                float t1 = (float)(s + 1) / segs;
                float w0 = 0.055f * (1.0f - t0 * 0.78f);
                float w1 = 0.055f * (1.0f - t1 * 0.88f);
                GVector3 c0 = origin + dir * (t0 * t0 * lean) + GVector3.Up * (t0 * hScale);
                GVector3 c1 = origin + dir * (t1 * t1 * lean) + GVector3.Up * (t1 * hScale);
                GVector3 l0 = c0 - side * w0, r0 = c0 + side * w0;
                GVector3 l1 = c1 - side * w1, r1 = c1 + side * w1;
                GVector3 n = (dir * 0.45f + GVector3.Up * 0.85f).Normalized();
                GColor col0 = new(0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 1f);
                GColor col1 = new(0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 1f);
                EmitTriCwUv(st, l0, l1, r1, n, n, n, col0, col1, col1, new GVector2(0f, t0), new GVector2(0f, t1), new GVector2(1f, t1));
                EmitTriCwUv(st, l0, r1, r0, n, n, n, col0, col1, col0, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
            }
        }
        return st.Commit();
    }

    private static ShaderMaterial CreateRadialGrassShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec2 v_uv;
                    varying vec4 v_inst;
                    varying vec3 v_world_pos;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    void vertex() {
                        v_uv = UV;
                        v_inst = INSTANCE_CUSTOM;
                        vec3 wroot = MODEL_MATRIX[3].xyz;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 r_up = normalize(u_sphere_center - wroot);
                        vec3 wind_dir = normalize(cross(r_up, vec3(0.37, 0.81, -0.45)));
                        vec3 cross_wind = normalize(cross(r_up, wind_dir));
                        float wave_coord = dot(wroot, wind_dir) * 0.19 + dot(wroot, cross_wind) * 0.07;
                        float rolling_wave = 0.5 + 0.5 * sin(wave_coord - TIME * 2.15 + sin(wave_coord * 0.35 + TIME * 0.65) * 1.4);
                        float gust_flutter = sin(TIME * 4.6 + v_inst.g * 6.2831 + UV.y * 2.5) * 0.12;
                        float bend_w = UV.y * UV.y;
                        float amp = mix(0.28, 0.44, v_inst.r);
                        wpos += (wind_dir * (rolling_wave * amp + gust_flutter) + cross_wind * (sin(wave_coord * 1.3 - TIME * 1.6) * 0.11)) * bend_w;
                        wpos -= r_up * (rolling_wave * 0.14 * amp * bend_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = r_up;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float uv_fw = max(length(fwidth(v_uv)), 1e-4);
                        float dist_aa = smoothstep(0.018, 0.11, uv_fw);
                        float crease = (v_uv.x - 0.5) * 2.0;
                        float bump_fade = 1.0 - dist_aa * 0.65;
                        vec3 n_pert = normalize(NORMAL + normalize(v_tang_view) * (-crease * 0.48 * bump_fade) + normalize(v_bitang_view) * (cos(v_uv.y * 38.0) * 0.04 * bump_fade));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        vec3 em_base = COLOR.rgb * vec3(0.38, 0.52, 0.28);
                        vec3 em_tip = COLOR.rgb * vec3(1.12, 1.34, 0.56) + vec3(0.03, 0.06, 0.01);
                        vec3 wheat_base = vec3(0.36, 0.28, 0.12);
                        vec3 wheat_tip = vec3(0.92, 0.80, 0.44);
                        vec3 blade_col = mix(mix(em_base, em_tip, smoothstep(0.10, 0.92, t)), mix(wheat_base, wheat_tip, smoothstep(0.15, 0.88, t)), v_inst.r);
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(v_radial_up, 0.0)).xyz);
                        float backlit = pow(clamp(dot(-normalize(VIEW), sun_view), 0.0, 1.0), 2.5);
                        float sheen = pow(clamp(dot(n_pert, normalize(VIEW + sun_view)), 0.0, 1.0), 10.0) * smoothstep(0.25, 0.95, t) * (1.0 - dist_aa * 0.75);
                        ALBEDO = blade_col + vec3(0.16, 0.18, 0.08) * sheen;
                        BACKLIGHT = blade_col * 0.72;
                        EMISSION = blade_col * (backlit * 0.28 * t);
                        ROUGHNESS = clamp(mix(mix(0.58, 0.28, smoothstep(0.25, 0.95, t)), 0.86, dist_aa), 0.28, 0.88);
                        SPECULAR = mix(0.42, 0.12, dist_aa);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ArrayMesh BuildGroundDetailAndRootMoundMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segs = 7;
        GVector3 apex = new(0f, 0.34f, 0f);
        GColor botCol = new(0.68f, 0.66f, 0.62f, 1f), topCol = new(1.0f, 0.98f, 0.95f, 1f);
        for (int s = 0; s < segs; s++)
        {
            float a0 = TwoPiTrees * s / segs, a1 = TwoPiTrees * (s + 1) / segs;
            float r0 = 0.85f + 0.18f * MathF.Sin(s * 2.1f), r1 = 0.85f + 0.18f * MathF.Sin((s + 1) * 2.1f);
            GVector3 p0 = new(MathF.Cos(a0) * r0, -0.08f, MathF.Sin(a0) * r0);
            GVector3 p1 = new(MathF.Cos(a1) * r1, -0.08f, MathF.Sin(a1) * r1);
            EmitFacetedTriCwUv(st, p0, apex, p1, botCol, topCol, botCol, new GVector2(0f, 0f), new GVector2(0.5f, 1f), new GVector2(1f, 0f), p0 + apex + p1);
        }
        return st.Commit();
    }

    private static ShaderMaterial CreateRadialGroundDetailShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    float gh3(vec3 p) { p = fract(p * 0.1031); p += dot(p, p.yzx + 33.33); return fract((p.x + p.y) * p.z); }
                    float gn3(vec3 p) {
                        vec3 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
                        return mix(mix(mix(gh3(i), gh3(i+vec3(1,0,0)), f.x), mix(gh3(i+vec3(0,1,0)), gh3(i+vec3(1,1,0)), f.x), f.y),
                                   mix(mix(gh3(i+vec3(0,0,1)), gh3(i+vec3(1,0,1)), f.x), mix(gh3(i+vec3(0,1,1)), gh3(i+vec3(1,1,1)), f.x), f.y), f.z);
                    }
                    float g_fbm4(vec3 p) {
                        return gn3(p) * 0.50 + gn3(p * 2.17) * 0.27 + gn3(p * 4.61) * 0.15 + gn3(p * 9.53) * 0.08;
                    }
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 p = v_world_pos * 2.8;
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0,1,0) : vec3(1,0,0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float h0 = g_fbm4(p), hx = g_fbm4(p + t * 0.06), hz = g_fbm4(p + b * 0.06);
                        NORMAL = normalize((VIEW_MATRIX * vec4(normalize(wn + t * (h0 - hx) * 2.2 + b * (h0 - hz) * 2.2), 0.0)).xyz);
                        ALBEDO = COLOR.rgb * mix(0.72, 1.18, h0);
                        ROUGHNESS = 0.90;
                        SPECULAR = 0.12;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ArrayMesh BuildPeyoteOrnateBarrelMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segs = 20, rings = 5;
        GColor botCol = new(0.56f, 0.62f, 0.48f, 1f), topCol = new(0.95f, 0.92f, 0.78f, 1f);
        for (int r = 0; r < rings; r++)
        {
            float v0 = (float)r / rings, v1 = (float)(r + 1) / rings;
            float l0 = v0 * MathF.PI * 0.52f, l1 = v1 * MathF.PI * 0.52f;
            for (int s = 0; s < segs; s++)
            {
                float a0 = TwoPiTrees * s / segs, a1 = TwoPiTrees * (s + 1) / segs;
                float r0 = MathF.Cos(l0) * (0.48f + 0.09f * MathF.Cos(a0 * 10f));
                float r1 = MathF.Cos(l1) * (0.48f + 0.09f * MathF.Cos(a0 * 10f));
                float r2 = MathF.Cos(l1) * (0.48f + 0.09f * MathF.Cos(a1 * 10f));
                float r3 = MathF.Cos(l0) * (0.48f + 0.09f * MathF.Cos(a1 * 10f));
                GVector3 p0 = new(MathF.Cos(a0) * r0, MathF.Sin(l0) * 0.42f, MathF.Sin(a0) * r0);
                GVector3 p1 = new(MathF.Cos(a0) * r1, MathF.Sin(l1) * 0.42f, MathF.Sin(a0) * r1);
                GVector3 p2 = new(MathF.Cos(a1) * r2, MathF.Sin(l1) * 0.42f, MathF.Sin(a1) * r2);
                GVector3 p3 = new(MathF.Cos(a1) * r3, MathF.Sin(l0) * 0.42f, MathF.Sin(a1) * r3);
                GColor c0 = botCol.Lerp(topCol, v0), c1 = botCol.Lerp(topCol, v1);
                EmitFacetedTriCwUv(st, p0, p1, p2, c0, c1, c1, new GVector2((float)s / segs, v0), new GVector2((float)s / segs, v1), new GVector2((float)(s + 1) / segs, v1), p0 + p1 + p2);
                EmitFacetedTriCwUv(st, p0, p2, p3, c0, c1, c0, new GVector2((float)s / segs, v0), new GVector2((float)(s + 1) / segs, v1), new GVector2((float)(s + 1) / segs, v0), p0 + p2 + p3);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildVolcanicCushionRosetteMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GColor baseCol = new(0.28f, 0.34f, 0.22f, 1f), tipCol = new(0.54f, 0.64f, 0.36f, 1f);
        for (int tier = 0; tier < 3; tier++)
        {
            int leaves = 8 + tier * 2;
            float lift = 0.08f + tier * 0.14f, rad = 0.56f - tier * 0.14f;
            for (int l = 0; l < leaves; l++)
            {
                float a = TwoPiTrees * l / leaves + tier * 0.31f;
                GVector3 dir = new(MathF.Cos(a), 0f, MathF.Sin(a)), side = new(-dir.Z, 0f, dir.X);
                GVector3 root = dir * 0.06f + GVector3.Up * (tier * 0.08f);
                GVector3 mid = dir * (rad * 0.55f) + GVector3.Up * (lift * 0.72f);
                GVector3 tip = dir * rad + GVector3.Up * lift;
                float hw = 0.11f - tier * 0.02f;
                GVector3 n = (GVector3.Up + dir * 0.3f).Normalized();
                EmitTriCwUv(st, root, mid - side * hw, tip, n, n, n, baseCol, baseCol.Lerp(tipCol, 0.5f), tipCol, new GVector2(0.5f, 0f), new GVector2(0f, 0.5f), new GVector2(0.5f, 1f));
                EmitTriCwUv(st, root, tip, mid + side * hw, n, n, n, baseCol, tipCol, baseCol.Lerp(tipCol, 0.5f), new GVector2(0.5f, 0f), new GVector2(0.5f, 1f), new GVector2(1f, 0.5f));
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildGlowingDropPodMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segs = 6, rings = 4;
        GColor stemCol = new(0.28f, 0.36f, 0.28f, 1f), bulbCol = new(1.0f, 1.0f, 1.0f, 1f);
        for (int r = 0; r < rings; r++)
        {
            float t0 = (float)r / rings, t1 = (float)(r + 1) / rings;
            float rad0 = MathF.Sin(t0 * MathF.PI) * 0.16f + (1f - t0) * 0.02f;
            float rad1 = MathF.Sin(t1 * MathF.PI) * 0.16f + (1f - t1) * 0.02f;
            float y0 = -t0 * 0.55f, y1 = -t1 * 0.55f;
            for (int s = 0; s < segs; s++)
            {
                float a0 = TwoPiTrees * s / segs, a1 = TwoPiTrees * (s + 1) / segs;
                GVector3 p0 = new(MathF.Cos(a0) * rad0, y0, MathF.Sin(a0) * rad0);
                GVector3 p1 = new(MathF.Cos(a0) * rad1, y1, MathF.Sin(a0) * rad1);
                GVector3 p2 = new(MathF.Cos(a1) * rad1, y1, MathF.Sin(a1) * rad1);
                GVector3 p3 = new(MathF.Cos(a1) * rad0, y0, MathF.Sin(a1) * rad0);
                GColor c0 = stemCol.Lerp(bulbCol, t0), c1 = stemCol.Lerp(bulbCol, t1);
                GVector3 outN = new GVector3(p0.X + p2.X, -0.05f, p0.Z + p2.Z);
                EmitFacetedTriCwUv(st, p0, p1, p2, c0, c1, c1, new GVector2(0f, t0), new GVector2(0f, t1), new GVector2(1f, t1), outN);
                EmitFacetedTriCwUv(st, p0, p2, p3, c0, c1, c0, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(1f, t0), outN);
            }
        }
        return st.Commit();
    }

    private static ShaderMaterial CreateRadialDropPodShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec2 v_uv;
                    varying float v_phase;
                    void vertex() {
                        v_uv = UV;
                        v_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.31, 0.23, 0.17));
                        float sway = sin(TIME * 1.9 + v_phase) * 0.08 * smoothstep(0.0, 1.0, UV.y);
                        VERTEX.x += sway;
                        VERTEX.z += cos(TIME * 1.5 + v_phase * 1.3) * 0.06 * smoothstep(0.0, 1.0, UV.y);
                    }
                    void fragment() {
                        float bulb = smoothstep(0.35, 0.88, v_uv.y);
                        float pulse = 0.62 + 0.38 * sin(TIME * 2.8 + v_phase);
                        ALBEDO = COLOR.rgb * mix(0.45, 1.10, bulb);
                        EMISSION = COLOR.rgb * (bulb * 1.35 * pulse);
                        ROUGHNESS = 0.35;
                        SPECULAR = 0.32;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreateUpgradedRadialFernShaderMaterialV2(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec2 v_uv;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float fern_vein_bump(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0, au = abs(u_s);
                        float midrib_trench = -exp(-au * 22.0) * 0.85 * (1.0 - smoothstep(0.84, 1.0, uv.y) * 0.5);
                        float phase_p = (uv.y * 16.0 - au * 4.4) * 3.14159265;
                        float pinna_ridge = pow(0.5 + 0.5 * cos(phase_p), 2.2) * smoothstep(0.06, 0.22, au) * (1.0 - smoothstep(0.88, 1.0, au));
                        float lat = pow(0.5 + 0.5 * cos((uv.y * 38.0 - au * 12.0) * 3.14159265), 2.8) * smoothstep(0.08, 0.24, au) * (1.0 - smoothstep(0.88, 1.0, au));
                        float serr_bevel = smoothstep(0.58, 0.95, au) * 0.24 * sin(uv.y * 74.0 - au * 22.0);
                        return midrib_trench + pinna_ridge * 0.44 + lat * 0.48 + serr_bevel;
                    }
                    float fern_cuticle_bump(vec2 uv) {
                        return 0.22 * sin(uv.x * 74.0 + sin(uv.y * 44.0)) * cos(uv.y * 92.0) + 0.12 * sin((uv.x + uv.y) * 116.0);
                    }
                    void vertex() {
                        v_uv = UV;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang_a = normalize(cross(ref_ax, radial_up));
                        vec3 tang_b = normalize(cross(radial_up, tang_a));
                        float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.23, 0.31, 0.19));
                        float u_s = (UV.x - 0.5) * 2.0;
                        float strand_phase = phase + UV.y * 24.0 + sign(u_s) * 1.65;
                        float sway_macro = smoothstep(0.06, 1.0, UV.y);
                        float strand_sway = sin(TIME * 3.8 + strand_phase) * smoothstep(0.18, 0.92, abs(u_s)) * 0.032;
                        wpos += (tang_a * (sin(TIME * 1.9 + phase + UV.y * 2.4) * 0.055 * sway_macro + strand_sway)
                               + tang_b * (cos(TIME * 1.5 + phase * 1.3) * 0.038 * sway_macro)) + radial_up * (cos(TIME * 4.1 + strand_phase) * 0.018 * abs(u_s));
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = radial_up;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float uv_fw = max(length(fwidth(v_uv)), 1e-4);
                        float dist_aa = smoothstep(0.012, 0.085, uv_fw);
                        float u_s = (v_uv.x - 0.5) * 2.0, au = abs(u_s);
                        // Crisp serrated pinnae + pinnule leaflet cluster cutout
                        float rachis = (1.0 - smoothstep(0.032, 0.095, au * (0.75 + 0.45 * v_uv.y))) * step(v_uv.y, 0.96);
                        float pinna = abs(sin((v_uv.y * 16.0 - au * 4.4) * 3.14159265));
                        float pinnule_tooth = 0.84 + 0.16 * sin((v_uv.y * 48.0 - au * 13.0) * 3.14159265);
                        float taper = max(0.16, 1.0 - v_uv.y * 0.70);
                        float blade_envelope = smoothstep(0.98, 0.34, au / (taper * pinnule_tooth));
                        float cutout = max(rachis, blade_envelope * smoothstep(0.28, 0.56, pinna));
                        ALPHA = cutout;
                        ALPHA_SCISSOR_THRESHOLD = 0.45;

                        float eps_v = clamp(0.010 + uv_fw * 0.25, 0.010, 0.025);
                        float v0 = fern_vein_bump(v_uv), vx = fern_vein_bump(v_uv + vec2(eps_v, 0)), vy = fern_vein_bump(v_uv + vec2(0, eps_v));
                        float c0 = fern_cuticle_bump(v_uv), cx = fern_cuticle_bump(v_uv + vec2(0.008, 0)), cy = fern_cuticle_bump(v_uv + vec2(0, 0.008));
                        float bump_fade = 1.0 - dist_aa * 0.72;
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * (((vx - v0) * 3.4 + (cx - c0) * 1.2) * bump_fade)
                                                       - normalize(v_bitang_view) * (((vy - v0) * 3.4 + (cy - c0) * 1.2) * bump_fade));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;

                        float sun_dot = smoothstep(-0.35, 0.72, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float tip_t = clamp(v_uv.y * 0.70 + au * 0.42, 0.0, 1.0);
                        float is_cool_bio = step(COLOR.g * 1.08, max(COLOR.b, COLOR.r * 0.95));
                        vec3 base_petiole = COLOR.rgb * mix(vec3(0.42, 0.46, 0.52), vec3(0.46, 0.40, 0.62), is_cool_bio);
                        vec3 em_mid = COLOR.rgb * mix(vec3(0.76, 1.08, 0.64), vec3(0.92, 0.90, 1.08), is_cool_bio);
                        vec3 lime_tip = COLOR.rgb * mix(vec3(1.18, 1.28, 0.54), vec3(1.14, 1.04, 1.24), is_cool_bio) + mix(vec3(0.03, 0.05, 0.005), vec3(0.02, 0.01, 0.04), is_cool_bio);
                        vec3 leaf_col = mix(base_petiole, em_mid, smoothstep(0.06, 0.48, v_uv.y + au * 0.25));
                        leaf_col = mix(leaf_col, lime_tip, smoothstep(0.50, 0.96, tip_t));

                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(normalize(u_sphere_center - v_world_pos), 0.0)).xyz);
                        vec3 view_dir = normalize(VIEW);
                        float rim = pow(1.0 - clamp(abs(dot(n_pert, view_dir)), 0.0, 1.0), 2.1);
                        float backlit = pow(clamp(dot(-view_dir, sun_view), 0.0, 1.0), 2.4);
                        float sss_rim = (rim * (0.42 + 0.58 * sun_dot) + backlit * 0.80) * (0.35 + 0.65 * tip_t);
                        float waxy_species = step(0.42, COLOR.g);
                        ALBEDO = mix(base_petiole, leaf_col, 0.38 + 0.62 * sun_dot);
                        BACKLIGHT = leaf_col * mix(vec3(1.04, 1.24, 0.54), vec3(0.94, 0.92, 1.16), is_cool_bio) * 0.64;
                        EMISSION = mix(leaf_col * vec3(0.32, 0.54, 0.14) * (sss_rim * 0.32), COLOR.rgb * 0.14, is_cool_bio * 0.55);
                        float base_rough = mix(mix(0.78, 0.60, tip_t), mix(0.52, 0.34, tip_t), waxy_species);
                        ROUGHNESS = clamp(mix(base_rough, 0.86, dist_aa), 0.34, 0.90);
                        SPECULAR = mix(mix(0.16, 0.34, waxy_species), 0.10, dist_aa);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreateUpgradedRadialCactusShaderMaterialV2(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec2 v_uv;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float cactus_rib_h(vec2 uv) {
                        float rib = 0.5 + 0.5 * cos(uv.x * 75.39822);
                        float crease = sin(uv.y * 64.0 + rib * 1.4) * 0.26;
                        float areole = pow(max(0.0, cos(uv.x * 75.39822)) * max(0.0, cos(uv.y * 42.0)), 6.0);
                        return rib * 0.66 + crease + areole * 0.54;
                    }
                    float cactus_pore_h(vec2 uv) {
                        return 0.18 * sin(uv.x * 160.0) * cos(uv.y * 140.0);
                    }
                    void vertex() {
                        v_uv = UV;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = normalize(u_sphere_center - wpos);
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float ch0 = cactus_rib_h(v_uv), chx = cactus_rib_h(v_uv + vec2(0.008, 0)), chy = cactus_rib_h(v_uv + vec2(0, 0.008));
                        float p0 = cactus_pore_h(v_uv), px = cactus_pore_h(v_uv + vec2(0.005, 0)), py = cactus_pore_h(v_uv + vec2(0, 0.005));
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((chx - ch0) * 4.2 + (px - p0) * 1.4)
                                                       - normalize(v_bitang_view) * ((chy - ch0) * 4.2 + (py - p0) * 1.4));
                        NORMAL = n_pert;
                        float sun_dot = smoothstep(-0.35, 0.72, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float rib_crest = smoothstep(0.28, 0.85, ch0);
                        float spine_dot = pow(max(0.0, cos(v_uv.x * 75.39822)) * max(0.0, cos(v_uv.y * 42.0)), 8.0);
                        vec3 deep_sage = COLOR.rgb * vec3(0.54, 0.64, 0.42);
                        vec3 sunlit_sage = COLOR.rgb * vec3(1.08, 1.18, 0.64);
                        vec3 col = mix(deep_sage, sunlit_sage, rib_crest * (0.45 + 0.55 * sun_dot));
                        col = mix(col, vec3(0.92, 0.86, 0.66), spine_dot * 0.72);
                        float rim = pow(1.0 - clamp(dot(n_pert, normalize(VIEW)), 0.0, 1.0), 2.5);
                        ALBEDO = col;
                        BACKLIGHT = col * vec3(0.85, 1.05, 0.48) * 0.42;
                        EMISSION = sunlit_sage * (rim * (0.12 + 0.14 * sun_dot));
                        ROUGHNESS = mix(0.76, 0.52, rib_crest);
                        SPECULAR = 0.24;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private ShaderMaterial CreateRadialMushroomShaderMaterialV2(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    varying vec3 v_local_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    void vertex() {
                        v_local_pos = VERTEX;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float pulse = 0.86 + 0.14 * sin(TIME * 2.2 + UV.x * 6.28318);
                        float is_gill_zone = smoothstep(0.72, 0.78, UV.y);
                        float cap_margin = smoothstep(0.42, 0.68, UV.y) * (1.0 - is_gill_zone);
                        float center_depth = smoothstep(0.06, 0.56, UV.y);

                        // Extreme-depth procedural gill lamellae & cross-anastomosing gill ribs underneath
                        float gill_x = UV.x * 48.0 * 6.2831853;
                        float gill_blade = pow(0.5 + 0.5 * cos(gill_x), 0.55);
                        float gill_sub = 0.5 + 0.5 * cos(gill_x * 2.0 + 0.5);
                        float gill_cross = 0.18 * sin(UV.y * 92.0 + sin(gill_x) * 0.4);
                        float gill_h = gill_blade * 0.78 + gill_sub * 0.22 + gill_cross;
                        float gill_dx = (-0.55 * pow(max(0.02, 0.5 + 0.5 * cos(gill_x)), -0.45) * 0.5 * sin(gill_x) * 48.0 * 6.2831853) * 0.015;
                        float gill_dy = cos(UV.y * 92.0 + sin(gill_x) * 0.4) * 0.18 * 92.0 * 0.008;

                        // Distinct cap-top procedural radial striation + raised bioluminescent wart/pustule bump
                        vec2 spot_p = v_local_pos.xz * 7.5;
                        vec2 sp_i = floor(spot_p), sp_f = fract(spot_p);
                        float spot_d = 1.0;
                        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
                            vec2 g = vec2(float(i), float(j));
                            vec2 h = fract(sin(vec2(dot(sp_i + g, vec2(127.1, 311.7)), dot(sp_i + g, vec2(269.5, 183.3)))) * 43758.5453);
                            vec2 diff = g + (0.2 + 0.6 * h) - sp_f;
                            spot_d = min(spot_d, dot(diff, diff));
                        }
                        float spot_mask = (1.0 - smoothstep(0.025, 0.11, spot_d)) * smoothstep(0.10, 0.42, UV.y) * (1.0 - is_gill_zone);
                        float cap_striation = 0.5 + 0.5 * sin(UV.x * 36.0 * 6.28318 + sin(UV.y * 16.0));
                        float cap_dx = cos(UV.x * 36.0 * 6.28318 + sin(UV.y * 16.0)) * 0.42;
                        float cap_dy = (smoothstep(0.01, 0.09, spot_d) - 0.5) * spot_mask * 1.4 + cos(UV.y * 28.0) * 0.18;

                        vec3 t_v = normalize(v_tang_view), b_v = normalize(v_bitang_view);
                        float dx = mix(cap_dx, gill_dx, is_gill_zone);
                        float dy = mix(cap_dy, gill_dy, is_gill_zone);
                        NORMAL = normalize(NORMAL - t_v * (dx * mix(1.4, 3.8, is_gill_zone)) - b_v * (dy * mix(1.2, 2.6, is_gill_zone)));

                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(normalize(u_sphere_center - v_world_pos), 0.0)).xyz);
                        float sss = pow(clamp(dot(normalize(-VIEW), sun_view), 0.0, 1.0), 2.6) * cap_margin;
                        vec3 base_cap = COLOR.rgb * mix(0.46, 0.88, center_depth) * mix(0.84, 1.10, cap_striation);
                        vec3 spot_tint = mix(COLOR.rgb, vec3(0.84, 0.22, 0.72), 0.35 * step(0.40, COLOR.r));
                        vec3 gill_tint = mix(spot_tint, vec3(0.76, 0.26, 0.62), 0.65);
                        vec3 gill_albedo = gill_tint * mix(0.28, 0.88, gill_h);
                        vec3 cap_albedo = mix(base_cap, spot_tint * 0.96, spot_mask * 0.58);
                        ALBEDO = mix(cap_albedo, gill_albedo, is_gill_zone);

                        float cap_emit = min(0.72, (0.04 + 0.10 * center_depth + 0.14 * cap_margin + spot_mask * 0.56 + sss * 0.06) * pulse);
                        float gill_emit = min(0.55, mix(0.16, 0.52, gill_h) * smoothstep(0.72, 0.96, UV.y) * pulse);
                        EMISSION = mix(spot_tint, gill_tint, is_gill_zone) * min(0.72, mix(cap_emit, gill_emit, is_gill_zone));
                        BACKLIGHT = spot_tint * (0.08 + 0.22 * cap_margin);
                        ROUGHNESS = mix(mix(0.68, 0.48, spot_mask), 0.56, is_gill_zone);
                        SPECULAR = mix(0.22, 0.28, is_gill_zone);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialMushroomMaterial = mat;
        return mat;
    }

    private static ShaderMaterial CreateRadialBasaltVentShaderMaterialV2()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    varying vec3 v_local_pos;
                    varying vec3 v_local_n;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    vec3 hash33_mv(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }
                    float noise3d_mv(vec3 p) {
                        vec3 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
                        return mix(mix(mix(hash33_mv(i).x, hash33_mv(i+vec3(1,0,0)).x, u.x), mix(hash33_mv(i+vec3(0,1,0)).x, hash33_mv(i+vec3(1,1,0)).x, u.x), u.y),
                                   mix(mix(hash33_mv(i+vec3(0,0,1)).x, hash33_mv(i+vec3(1,0,1)).x, u.x), mix(hash33_mv(i+vec3(0,1,1)).x, hash33_mv(i+vec3(1,1,1)).x, u.x), u.y), u.z);
                    }
                    vec2 voronoi_mv(vec3 x) {
                        vec3 n = floor(x), f = fract(x);
                        float f1 = 8.0, f2 = 8.0;
                        for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
                            vec3 g = vec3(float(i), float(j), float(k));
                            float d = dot(g + hash33_mv(n + g) - f, g + hash33_mv(n + g) - f);
                            if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) { f2 = d; }
                        }
                        return vec2(sqrt(f1), sqrt(f2));
                    }
                    float magma_crust_h(vec3 p, float is_pool) {
                        vec3 cp = p * mix(4.8, 5.8, is_pool) + vec3(0.0, is_pool * TIME * 0.24, 0.0);
                        vec2 v = voronoi_mv(cp);
                        float crack = smoothstep(0.02, 0.20, v.y - v.x);
                        float ropy = 0.5 + 0.5 * sin(length(p.xz) * 28.0 + noise3d_mv(p * 12.0) * 4.5);
                        float micro = noise3d_mv(p * 6.0) * 0.28 + noise3d_mv(p * 12.5) * 0.20 + noise3d_mv(p * 26.0) * 0.14 + noise3d_mv(p * 54.0) * 0.08;
                        return crack * 0.54 + ropy * 0.20 + micro;
                    }
                    vec3 blackbody_mv(float t) {
                        vec3 c = mix(vec3(0.05, 0.04, 0.05), vec3(0.62, 0.05, 0.01), smoothstep(0.0, 0.30, t));
                        c = mix(c, vec3(1.35, 0.18, 0.02), smoothstep(0.30, 0.65, t));
                        return mix(c, vec3(3.00, 2.05, 0.42), smoothstep(0.65, 1.0, t));
                    }
                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 n = normalize(NORMAL);
                        v_local_n = n;
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float is_pool = step(0.95, UV.y);
                        vec3 cell_coord = v_local_pos * mix(4.8, 5.8, is_pool) + vec3(0.0, is_pool * TIME * 0.24, 0.0);
                        vec2 vor = voronoi_mv(cell_coord);
                        float edge = vor.y - vor.x;
                        float radial_len = length(v_local_pos.xz);
                        float inward_face = smoothstep(0.25, -0.55, dot(normalize(v_local_pos.xz + vec2(1e-4)), normalize(v_local_n.xz + vec2(1e-4))));
                        float recess_zone = clamp(max(inward_face, smoothstep(0.62, 0.32, radial_len)) * smoothstep(0.08, 0.32, v_local_pos.y) * smoothstep(1.02, 0.56, v_local_pos.y), 0.0, 1.0);
                        float fissure_mask = (1.0 - smoothstep(0.015, 0.13, edge)) * recess_zone;
                        float pool_heat = mix(0.58, 1.0, 1.0 - smoothstep(0.04, 0.24, edge));
                        float pulse = 0.86 + 0.14 * sin(TIME * 2.4 + vor.x * 6.0);
                        float heat = clamp(max(fissure_mask * 0.94, is_pool * pool_heat) * pulse, 0.0, 1.0);

                        vec3 n_loc = normalize(v_local_n);
                        vec3 up_r = abs(n_loc.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n_loc));
                        vec3 bitang = normalize(cross(n_loc, tang));
                        float eps = 0.022;
                        float h0 = magma_crust_h(v_local_pos, is_pool);
                        float ht = magma_crust_h(v_local_pos + tang * eps, is_pool);
                        float hb = magma_crust_h(v_local_pos + bitang * eps, is_pool);
                        float bump_w = mix(0.28, 0.42, is_pool);
                        NORMAL = normalize(NORMAL - normalize(v_tang_view) * (((ht - h0) / eps) * bump_w)
                                                       - normalize(v_bitang_view) * (((hb - h0) / eps) * bump_w));

                        vec3 basalt_col = mix(vec3(0.08, 0.08, 0.09), vec3(0.18, 0.16, 0.15), clamp(h0 * 0.72 + smoothstep(0.03, 0.24, edge) * 0.28, 0.0, 1.0));
                        float ash_n = clamp(noise3d_mv(v_local_pos * 14.0) * 0.65 + (1.0 - smoothstep(0.02, 0.18, edge)) * 0.35, 0.0, 1.0);
                        vec3 magma_hdr = blackbody_mv(heat);
                        ALBEDO = mix(basalt_col, min(magma_hdr, vec3(1.0)), smoothstep(0.18, 0.55, heat));
                        EMISSION = magma_hdr * smoothstep(0.14, 0.28, heat);
                        ROUGHNESS = mix(mix(0.36, 0.86, ash_n), 0.24, smoothstep(0.18, 0.72, heat));
                        SPECULAR = mix(mix(0.32, 0.14, ash_n), 0.45, heat);
                    }
                    """
            }
        };
    }
}
