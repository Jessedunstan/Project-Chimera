using System;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Procedural spatial shaders for Radial Hollow Earth flora, rock props, amethyst crystals/geodes,
/// valley clouds, Dragon Sun heat-wave distortion, and creature/understory shader upgrades.
/// Split from FloraFx and Planetoids to keep all partials strictly under 1,500 lines.
/// </summary>
public partial class MainWorld
{
    private static readonly StringName UniformSimTime = new("u_sim_time");
    private static readonly StringName UniformCyanEmeraldOnly = new("u_cyan_emerald_only");
    private static readonly StringName UniformEmissionEnergy = new("u_emission_energy");
    private static readonly StringName UniformSeasonShed = new("u_season_shed");

    private ShaderMaterial CreateRadialBarkShaderMaterial()
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    #include "res://Shaders/bump_lod.gdshaderinc"
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
                    varying vec4 v_uv12;
                    varying vec3 v_local_pos;
                    varying vec3 v_world_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying vec4 v_bark_params;

                    vec2 bark_hash2(vec2 p) {
                        vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
                        p3 += dot(p3, p3.yzx + 33.33);
                        return fract((p3.xx + p3.yz) * p3.zy);
                    }

                    float bark_vnoise(vec2 p) {
                        vec2 i = floor(p), f = fract(p);
                        vec2 u = f * f * (3.0 - 2.0 * f);
                        float a = bark_hash2(i).x;
                        float b = bark_hash2(i + vec2(1.0, 0.0)).x;
                        float c = bark_hash2(i + vec2(0.0, 1.0)).x;
                        float d = bark_hash2(i + vec2(1.0, 1.0)).x;
                        return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
                    }

                    float bark_fbm2(vec2 p) {
                        return bark_vnoise(p) * 0.62 + bark_vnoise(p * 2.13 + vec2(4.7, 1.9)) * 0.38;
                    }

                    float eval_bark_height(vec2 uv, vec2 uv2, vec3 local_pos, float style, float seed, out float lenticel_dark, out float palm_crevice, out float palm_lip) {
                        float u = uv.x;
                        float v = uv.y;
                        float ph = seed * 6.28318;
                        float u_ang = u * 6.2831853;

                        float w_fissure = 1.0 - smoothstep(0.0, 0.22, style);
                        float w_birch = (1.0 - smoothstep(0.22, 0.45, abs(style - 0.33))) * (1.0 - w_fissure);
                        float w_conifer = (1.0 - smoothstep(0.22, 0.45, abs(style - 0.67))) * (1.0 - w_birch);
                        float w_palm = clamp(1.0 - w_fissure - w_birch - w_conifer, 0.0, 1.0);
                        float dicot_mask = clamp(1.0 - w_palm, 0.0, 1.0);

                        // Branch junction thickening: bough bases/forks (uv2.x >= 0.5) + trunk bough whorl & buttress flare
                        float bough_collar = step(0.45, uv2.x) * max(1.0 - smoothstep(0.0, 0.34, uv2.y), smoothstep(0.76, 1.0, uv2.y) * 0.62);
                        float trunk_whorl = step(uv2.x, 0.45) * max(
                            smoothstep(0.54, 0.66, v) * (1.0 - smoothstep(0.74, 0.88, v)),
                            pow(max(0.0, sin(v * 14.0 + ph)), 6.0) * smoothstep(0.24, 0.72, v) * 0.76);
                        float root_flare = 1.0 - smoothstep(-0.08, 0.22, v);
                        float junction = clamp(max(uv2.y * (1.0 - step(0.45, uv2.x)) * dicot_mask, max(bough_collar, max(trunk_whorl * dicot_mask, root_flare * 0.82))), 0.0, 1.0);

                        // Smooth healed-cambium patches & swirling bark knots/burls (dicot trees only; never palm trunks)
                        float smooth_patch = smoothstep(0.56, 0.80, bark_fbm2(vec2(u_ang * 0.85 + 4.1, v * 3.4 + seed * 3.7))) * dicot_mask;
                        vec2 knot_grid = vec2(u_ang * 1.15, v * 4.2 + seed * 5.3);
                        vec2 knot_cell = floor(knot_grid);
                        vec2 knot_rnd = bark_hash2(knot_cell + vec2(seed * 7.1, 3.7));
                        float knot_dist = length(fract(knot_grid) - (0.25 + 0.50 * knot_rnd));
                        float knot_swirl = exp(-knot_dist * knot_dist * 16.0) * step(0.66, knot_rnd.x) * dicot_mask;
                        float knot_rings = (0.5 + 0.5 * cos(knot_dist * 24.0)) * knot_swirl;

                        // Thick vertical upward-flowing bark ribs (shared across all trees & plants)
                        float upward_flow = bark_fbm2(vec2(u_ang * 1.35, v * 2.8 + ph)) * 2.4 + v * 1.85 + knot_swirl * 2.2;
                        float thick_rib = pow(0.5 + 0.5 * cos(u_ang * 7.0 + upward_flow), 1.42);
                        float sub_rib = pow(0.5 + 0.5 * cos(u_ang * 14.0 + upward_flow * 1.35 + 1.1), 1.60) * 0.26;

                        // 0.00: Deep upward-flowing vertical-ribbed Oak / Redwood / Giant Canopy bark
                        float h_fissure = clamp(0.18 + thick_rib * 0.68 + sub_rib + 0.08 * sin(v * 38.0 + u_ang), 0.0, 1.0);

                        // 0.33: Horizontal lenticel-banded Birch / Silverwood bark with peeling paper-bark curls, fine fissures & upward cambium seams
                        float band_w = 0.5 + 0.5 * cos(v * 34.0 + sin(u_ang * 2.0 + ph) * 0.75);
                        float lent_wave = sin(v * 82.0 + cos(u_ang * 3.0 + ph * 1.7) * 1.45);
                        float lent_slit = pow(max(0.0, lent_wave), 5.0) * (0.45 + 0.55 * sin(u_ang * 4.0 + v * 14.0 + ph));
                        float paper_curl = bark_fbm2(vec2(u_ang * 9.5 + ph, v * 46.0)) * 0.24 + bark_vnoise(vec2(u_ang * 26.0, v * 110.0)) * 0.14;
                        float h_birch = clamp(0.42 + 0.18 * band_w + (thick_rib - 0.5) * 0.28 + paper_curl - 0.42 * lent_slit, 0.0, 1.0);

                        // 0.67: Plated Conifer / Pine bark overlaid with thick upward-flowing ribs
                        float su = u_ang * 5.0 + upward_flow * 0.45;
                        float sv = v * 28.0 + ph;
                        float plate = smoothstep(-0.32, 0.52, sin(su + sv) * sin(su - sv));
                        float h_conifer = clamp(0.16 + 0.48 * plate + 0.28 * thick_rib + 0.10 * sin(v * 64.0 + u_ang * 6.0), 0.0, 1.0);

                        // 1.00: NZ Nikau Palm layered fibrous leaf-sheath collars (stepped ring-scar ledges, coarse vascular bundles, pithy collar crevices, micro-pitting)
                        float ring_coord = (v - 0.04) * 12.0 + ph * 0.18 + 0.10 * sin(u_ang + ph) + 0.05 * bark_fbm2(vec2(u_ang * 2.0, v * 8.0));
                        float r_frac = fract(ring_coord);
                        float sheath_slope = pow(smoothstep(0.0, 0.76, r_frac), 0.72);
                        float collar_lip = exp(-pow((r_frac - 0.79) / 0.055, 2.0));
                        float pith_crevice = max(exp(-pow((r_frac - 0.89) / 0.050, 2.0)), uv2.y * (1.0 - step(0.45, uv2.x)) * w_palm * 0.85);
                        float sub_scar = exp(-pow((r_frac - 0.40) / 0.042, 2.0)) * 0.34;
                        float fiber_warp = bark_fbm2(vec2(u_ang * 2.6 + ph, v * 14.0)) * 0.95;
                        float coarse_bundle = pow(0.5 + 0.5 * cos(u_ang * 22.0 + fiber_warp * 1.8), 1.40);
                        float fine_bundle = pow(0.5 + 0.5 * cos(u_ang * 48.0 - fiber_warp * 2.4 + v * 6.0), 1.80);
                        float micro_pit = bark_vnoise(vec2(u_ang * 38.0 + ph * 3.1, v * 165.0)) * 0.55 + bark_vnoise(vec2(u_ang * 76.0, v * 310.0)) * 0.45;
                        float frayed_fiber = mix(0.65, 1.25, collar_lip + pith_crevice * 0.4) * (coarse_bundle * 0.24 + fine_bundle * 0.14);
                        float h_palm = clamp(0.14 + 0.38 * sheath_slope + 0.34 * collar_lip - 0.32 * pith_crevice * (0.65 + 0.35 * micro_pit) + 0.16 * sub_scar + frayed_fiber - 0.11 * (1.0 - micro_pit), 0.0, 1.18);

                        lenticel_dark = clamp(lent_slit * w_birch, 0.0, 1.0);
                        palm_crevice = clamp(pith_crevice * w_palm, 0.0, 1.0);
                        palm_lip = clamp(collar_lip * w_palm, 0.0, 1.0);
                        float base_h = h_fissure * w_fissure + h_birch * w_birch + h_conifer * w_conifer + h_palm * w_palm;

                        // Smooth healed cambium, swirl knots, and thicken ribs strongly near branch junctions (palm keeps full crisp collar relief)
                        float smoothed = mix(base_h, 0.50 + (base_h - 0.50) * 0.62, smooth_patch * (1.0 - junction * 0.78));
                        float thickened = mix(smoothed, smoothstep(0.16, 0.86, smoothed) * 1.18 + 0.08 * thick_rib, junction * 0.82 * dicot_mask);
                        return clamp(mix(thickened, 0.60 + knot_rings * 0.40, knot_swirl * 0.76), 0.0, 1.25);
                    }

                    void vertex() {
                        v_uv12 = vec4(UV, UV2);
                        v_local_pos = VERTEX;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        float uv2_palm = step(0.18, UV2.x) * step(UV2.x, 0.35);
                        v_bark_params = vec4(
                            max(INSTANCE_CUSTOM.r, uv2_palm),
                            INSTANCE_CUSTOM.g,
                            clamp(max(u_season_shed, INSTANCE_CUSTOM.b), 0.0, 1.0),
                            INSTANCE_CUSTOM.a);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }

                    void fragment() {
                        vec2 uv = v_uv12.xy;
                        vec2 uv2 = v_uv12.zw;
                        float bark_style = v_bark_params.x;
                        float bark_seed = v_bark_params.y;
                        float season_brown = v_bark_params.z;
                        float is_bio_flag = v_bark_params.w;

                        float is_bio_stalk = max(step(0.5, is_bio_flag), smoothstep(0.45, 0.70, COLOR.b) * step(0.85, bark_style));
                        float w_palm_trunk = step(0.80, bark_style) * (1.0 - is_bio_stalk);
                        float lenticel_dark = 0.0;
                        float palm_crevice = 0.0;
                        float palm_lip = 0.0;
                        float h0 = 0.5;
                        float dist = length(v_world_pos - CAMERA_POSITION_WORLD);
                        float ndotv = abs(dot(NORMAL, VIEW));
                        if (dist < 56.0 && ndotv > 0.06) {
                            h0 = eval_bark_height(uv, uv2, v_local_pos, bark_style, bark_seed, lenticel_dark, palm_crevice, palm_lip);
                            float dHdx = dFdx(h0);
                            float dHdy = dFdy(h0);
                            vec3 dPdx = dFdx(VERTEX);
                            vec3 dPdy = dFdy(VERTEX);
                            if (dist < 18.0) {
                                float eps = mix(0.004, 0.0022, w_palm_trunk);
                                float d1 = 0.0, d2 = 0.0, pc1 = 0.0, pc2 = 0.0, pl1 = 0.0, pl2 = 0.0;
                                float hu = eval_bark_height(uv + vec2(eps, 0.0), uv2, v_local_pos, bark_style, bark_seed, d1, pc1, pl1);
                                float hv = eval_bark_height(uv + vec2(0.0, eps), uv2, v_local_pos, bark_style, bark_seed, d2, pc2, pl2);

                                float dh_du = (hu - h0) / eps;
                                float dh_dv = (hv - h0) / eps;
                                float bump_amp = mix(mix(0.018, 0.028, w_palm_trunk), 0.0055, is_bio_stalk);
                                vec3 t_v = normalize(v_tang_view);
                                vec3 b_v = normalize(v_bitang_view);
                                NORMAL = normalize(NORMAL - t_v * (dh_du * bump_amp) - b_v * (dh_dv * bump_amp * mix(0.85, 1.15, w_palm_trunk)));
                            } else {
                                vec3 n_base = normalize(NORMAL);
                                vec3 r1 = cross(dPdy, n_base);
                                vec3 r2 = cross(n_base, dPdx);
                                float det = dot(dPdx, r1);
                                float det_abs = abs(det);
                                float bump_fade = (1.0 - smoothstep(46.0, 56.0, dist)) * smoothstep(0.06, 0.12, ndotv);
                                if (det_abs > 1e-8) {
                                    vec3 surf_grad = sign(det) * (dHdx * r1 + dHdy * r2);
                                    float ss_amp = mix(mix(0.042, 0.065, w_palm_trunk), 0.012, is_bio_stalk) * bump_fade;
                                    NORMAL = normalize(det_abs * n_base - surf_grad * ss_amp);
                                }
                            }
                        }

                        float furrow01 = clamp(h0, 0.0, 1.0);
                        float cavity_shade = mix(mix(0.68, 1.22, furrow01), mix(0.84, 1.10, furrow01), is_bio_stalk);
                        vec3 bark_col = COLOR.rgb * cavity_shade;
                        bark_col = mix(bark_col, bark_col * vec3(0.28, 0.24, 0.22), lenticel_dark * 0.82);
                        // NZ Nikau palm weathered fibrous collar highlights & pithy dark collar crevices + seasonal dry sheath tint
                        bark_col = mix(bark_col, bark_col * vec3(1.18, 1.12, 1.02) + vec3(0.04, 0.03, 0.02), palm_lip * (1.0 - is_bio_stalk) * 0.52);
                        bark_col = mix(bark_col, bark_col * vec3(0.42, 0.34, 0.25), palm_crevice * (1.0 - is_bio_stalk) * 0.78);
                        float brown_w = season_brown * mix(0.45, 0.85, w_palm_trunk) * (1.0 - is_bio_stalk);
                        bark_col = mix(bark_col, vec3(0.46, 0.33, 0.18) * cavity_shade, brown_w);
                        vec3 bark_to_sun = u_sphere_center - v_world_pos;
                        vec3 bark_sun_dir = dot(bark_to_sun, bark_to_sun) > 1.0 ? normalize(bark_to_sun) : vec3(0.40, 0.84, 0.36);
                        float bark_dapple = eval_canopy_light_glyph(v_world_pos, bark_sun_dir, 0.85 * (1.0 - is_bio_stalk * 0.65));
                        bark_col *= mix(1.0, bark_dapple, 0.72);
                        ALBEDO = bark_col;
                        EMISSION = COLOR.rgb * (0.14 * is_bio_stalk * (0.65 + 0.35 * furrow01));
                        ROUGHNESS = mix(mix(0.95, 0.78, furrow01), 0.48, is_bio_stalk);
                        ROUGHNESS = mix(ROUGHNESS, 0.96, palm_crevice * (1.0 - is_bio_stalk));
                        SPECULAR = mix(0.12, 0.34, is_bio_stalk);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, new GVector3(
            _radialHollowConfig.SphereCenter.X,
            _radialHollowConfig.SphereCenter.Y,
            _radialHollowConfig.SphereCenter.Z));
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        return mat;
    }

    private ShaderMaterial CreateRadialCanopyShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    #include "res://Shaders/bump_lod.gdshaderinc"
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
                    varying vec3 v_local_pos;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_inst_phase;
                    varying float v_inst_brown;

                    vec3 hash33_c(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }
                    float voronoi_leaf_f1(vec3 x) {
                        vec3 n = floor(x);
                        vec3 f = fract(x);
                        float md = 4.0;
                        for (int k = -1; k <= 1; k++) {
                            for (int j = -1; j <= 1; j++) {
                                for (int i = -1; i <= 1; i++) {
                                    vec3 g = vec3(float(i), float(j), float(k));
                                    vec3 o = hash33_c(n + g);
                                    vec3 r = g + o - f;
                                    float d = dot(r, r);
                                    if (d < md) md = d;
                                }
                            }
                        }
                        return sqrt(md);
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_inst_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.17, 0.23, 0.19));
                        v_inst_brown = clamp(INSTANCE_CUSTOM.b, 0.0, 1.0);
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(v_radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 ta = normalize(cross(ref_ax, v_radial_up));
                        vec3 tb = normalize(cross(v_radial_up, ta));
                        float edge_w = smoothstep(0.15, 0.95, length(VERTEX.xz));
                        wpos += (ta * sin(TIME * 1.45 + v_inst_phase + VERTEX.x * 0.9) + tb * cos(TIME * 1.15 + v_inst_phase * 1.3 + VERTEX.z * 0.9)) * (0.045 * edge_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }

                    void fragment() {
                        vec3 vp = v_local_pos * 5.2;
                        float f1 = voronoi_leaf_f1(vp);
                        float fx = voronoi_leaf_f1(vp + vec3(0.08, 0.0, 0.0));
                        float fz = voronoi_leaf_f1(vp + vec3(0.0, 0.0, 0.08));
                        float bump_dx = (fx - f1) * 4.5;
                        float bump_dz = (fz - f1) * 4.5;
                        NORMAL = normalize(NORMAL + normalize(v_tang_view) * bump_dx + normalize(v_bitang_view) * bump_dz);

                        float cavity_ao = mix(0.62, 1.08, smoothstep(0.05, 0.72, 1.0 - f1 * 0.85));
                        float under_mask = smoothstep(0.25, -0.45, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float pulse = 0.85 + 0.15 * sin(TIME * 1.8 + v_inst_phase + v_local_pos.x * 3.1 + v_local_pos.z * 2.7);
                        vec3 bio_glow_tint = mix(vec3(0.10, 0.82, 0.88), vec3(0.72, 0.24, 0.96), smoothstep(0.18, 0.46, COLOR.r));

                        // Browning bottom palm fronds & seasonal leaf tinting
                        float bottom_frond = smoothstep(0.18, -0.52, v_local_pos.y) * smoothstep(0.32, -0.42, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float brown_t = clamp(max(u_season_shed * (0.42 + 0.72 * bottom_frond), v_inst_brown * (0.45 + 0.65 * bottom_frond)), 0.0, 1.0);
                        vec3 dry_frond_col = mix(vec3(0.56, 0.42, 0.20), vec3(0.38, 0.26, 0.13), 1.0 - f1 * 0.75);
                        vec3 base_albedo = mix(COLOR.rgb * cavity_ao * 0.96, dry_frond_col * cavity_ao, brown_t);
                        vec3 canopy_to_sun = u_sphere_center - v_world_pos;
                        vec3 canopy_sun_dir = dot(canopy_to_sun, canopy_to_sun) > 1.0 ? normalize(canopy_to_sun) : normalize(v_radial_up);
                        float canopy_glyph = eval_canopy_light_glyph(v_world_pos, canopy_sun_dir, 0.90);
                        float canopy_beam01 = clamp((canopy_glyph - 0.28) / 0.84, 0.0, 1.0);

                        ALBEDO = base_albedo * mix(0.76, 1.12, canopy_beam01);
                        BACKLIGHT = base_albedo * vec3(1.04, 1.24, 0.56) * mix(0.28, 0.86, canopy_beam01) * (1.0 - brown_t * 0.85);
                        EMISSION = ((COLOR.rgb * 0.05 * mix(0.65, 1.22, canopy_beam01)) + bio_glow_tint * (under_mask * (0.38 + 0.42 * (1.0 - f1)) * pulse)) * (1.0 - brown_t * 0.85);
                        ROUGHNESS = mix(mix(0.86, 0.68, 1.0 - f1), 0.92, brown_t);
                        SPECULAR = mix(0.16, 0.08, brown_t);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialCanopyMaterial = mat;
        PatchRadialGrassShaderOnce();
        return mat;
    }

    private static ShaderMaterial CreateRadialCrystalShaderMaterial(bool allCrystal = false)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_always, cull_back, diffuse_burley, specular_schlick_ggx;

                    uniform float u_sim_time = 0.0;
                    uniform float u_all_crystal = 0.0;
                    uniform float u_alpha : hint_range(0.25, 0.98) = 0.78;
                    uniform float u_refraction_strength : hint_range(0.0, 0.10) = 0.032;
                    uniform float u_facet_bump_strength : hint_range(0.0, 1.5) = 0.62;
                    uniform float u_glow_energy : hint_range(0.0, 4.0) = 0.72;
                    uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

                    varying vec3 v_local_pos;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_normal;
                    varying float v_inst_phase;

                    vec3 crystal_hash3_r(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)),
                                 dot(p, vec3(269.5, 183.3, 246.1)),
                                 dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }

                    float rock_fbm_r(vec3 p) {
                        float v = 0.0;
                        float a = 0.52;
                        for (int o = 0; o < 4; o++) {
                            vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                            float n000 = crystal_hash3_r(i).x; float n100 = crystal_hash3_r(i + vec3(1,0,0)).x;
                            float n010 = crystal_hash3_r(i + vec3(0,1,0)).x; float n110 = crystal_hash3_r(i + vec3(1,1,0)).x;
                            float n001 = crystal_hash3_r(i + vec3(0,0,1)).x; float n101 = crystal_hash3_r(i + vec3(1,0,1)).x;
                            float n011 = crystal_hash3_r(i + vec3(0,1,1)).x; float n111 = crystal_hash3_r(i + vec3(1,1,1)).x;
                            float n = mix(mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
                                          mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y), f.z);
                            v += a * n;
                            p = p * 2.17 + vec3(3.1, 5.7, 1.9);
                            a *= 0.5;
                        }
                        return v;
                    }

                    // Unique 3D octahedral/hexagonal facet cleavage + stepped growth striae heightfield
                    float crystal_facet_height_r(vec3 p, out float cleavage_edge) {
                        vec3 q = p * 3.4;
                        vec3 ip = floor(q);
                        vec3 fp = fract(q);
                        float f1 = 8.0, f2 = 8.0, facet_id = 0.0;
                        for (int z = -1; z <= 1; z++) {
                            for (int y = -1; y <= 1; y++) {
                                for (int x = -1; x <= 1; x++) {
                                    vec3 cell = vec3(float(x), float(y), float(z));
                                    vec3 rnd = crystal_hash3_r(ip + cell);
                                    vec3 diff = cell + 0.15 + 0.70 * rnd - fp;
                                    float d = mix(length(diff), abs(diff.x) + abs(diff.y) * 0.85 + abs(diff.z), 0.42);
                                    if (d < f1) { f2 = f1; f1 = d; facet_id = rnd.x; }
                                    else if (d < f2) { f2 = d; }
                                }
                            }
                        }
                        cleavage_edge = clamp((f2 - f1) * 3.2, 0.0, 1.0);
                        float striae = sin(p.y * 28.0 + facet_id * 6.28318) * 0.16 + sin(p.y * 62.0) * 0.06;
                        float micro_step = abs(fract(dot(p, vec3(0.577)) * 4.5 + facet_id) - 0.5) * 0.30;
                        return (1.0 - f1) * 0.55 + facet_id * 0.25 + striae + micro_step;
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
                        v_inst_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.23, 0.17, 0.29));
                    }

                    void fragment() {
                        float is_crystal = max(u_all_crystal, smoothstep(0.18, 0.24, UV.y));
                        float edge_dist = 1.0;
                        float h0 = crystal_facet_height_r(v_local_pos, edge_dist);
                        float eps = 0.025;
                        float dummy = 0.0;
                        vec3 c_grad = vec3(
                            crystal_facet_height_r(v_local_pos + vec3(eps, 0.0, 0.0), dummy) - h0,
                            crystal_facet_height_r(v_local_pos + vec3(0.0, eps, 0.0), dummy) - h0,
                            crystal_facet_height_r(v_local_pos + vec3(0.0, 0.0, eps), dummy) - h0
                        ) / eps;

                        float r0 = rock_fbm_r(v_world_pos * 2.2);
                        vec3 r_grad = vec3(
                            rock_fbm_r(v_world_pos * 2.2 + vec3(0.06, 0.0, 0.0)) - r0,
                            rock_fbm_r(v_world_pos * 2.2 + vec3(0.0, 0.06, 0.0)) - r0,
                            rock_fbm_r(v_world_pos * 2.2 + vec3(0.0, 0.0, 0.06)) - r0
                        ) / 0.06;

                        vec3 base_wn = normalize(v_world_normal);
                        vec3 world_grad = mix(r_grad * 0.42, mat3(MODEL_MATRIX) * c_grad * u_facet_bump_strength, is_crystal);
                        vec3 tang_grad = world_grad - base_wn * dot(world_grad, base_wn);
                        vec3 facet_wn = normalize(base_wn - tang_grad);
                        vec3 view_n = normalize((VIEW_MATRIX * vec4(facet_wn, 0.0)).xyz);
                        NORMAL = view_n;

                        vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
                        float n_dot_v = clamp(dot(facet_wn, view_dir), 0.0, 1.0);
                        float fresnel = 0.055 + 0.945 * pow(1.0 - n_dot_v, 4.5);

                        vec2 refr_offset = view_n.xy * u_refraction_strength * (0.65 + 0.35 * (1.0 - n_dot_v));
                        float refr_r = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 1.12, vec2(0.002), vec2(0.998))).r;
                        float refr_g = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 1.00, vec2(0.002), vec2(0.998))).g;
                        float refr_b = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 0.88, vec2(0.002), vec2(0.998))).b;
                        vec3 refracted_bg = vec3(refr_r, refr_g, refr_b);

                        vec3 tint_in = mix(vec3(0.36, 0.12, 0.58), COLOR.rgb, 0.48);
                        vec3 absorbed = refracted_bg * exp(-vec3(0.65, 1.35, 0.28) * (1.1 - n_dot_v * 0.5)) * tint_in * 1.65;
                        float edge_ridge = 1.0 - smoothstep(0.0, 0.24, edge_dist);
                        vec3 crystal_col = mix(absorbed, mix(tint_in, vec3(0.84, 0.54, 1.0), fresnel * 0.72 + edge_ridge * 0.42), 0.56 + fresnel * 0.28);

                        float pulse = 0.78 + 0.22 * sin(u_sim_time * 2.1 + v_inst_phase + v_world_pos.x * 0.45 + v_world_pos.z * 0.55);
                        float inner_vein = smoothstep(0.35, 0.88, h0) * (0.45 + 0.55 * (1.0 - n_dot_v));

                        vec3 basalt_col = COLOR.rgb * (0.62 + 0.44 * r0);
                        vec3 crystal_emit = vec3(0.66, 0.24, 0.96) * u_glow_energy * pulse * (0.28 + inner_vein * 0.55 + edge_ridge * 0.35 + fresnel * 0.30);

                        ALBEDO = mix(basalt_col, clamp(crystal_col, vec3(0.02), vec3(1.15)), is_crystal);
                        ROUGHNESS = mix(0.90, mix(0.04, 0.17, edge_ridge * 0.5 + (1.0 - h0) * 0.25), is_crystal);
                        METALLIC = mix(0.04, 0.08, is_crystal);
                        SPECULAR = mix(0.14, 0.94, is_crystal);
                        CLEARCOAT = mix(0.0, 0.88, is_crystal);
                        CLEARCOAT_ROUGHNESS = 0.06;
                        EMISSION = crystal_emit * is_crystal;
                        float glass_alpha = clamp(mix(u_alpha * 0.74, 0.97, fresnel * 0.82 + edge_ridge * 0.18), 0.34, 0.97);
                        ALPHA = mix(1.0, glass_alpha, is_crystal);
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_all_crystal", allCrystal ? 1.0f : 0.0f);
        return mat;
    }

    private static ShaderMaterial CreateRadialAmethystGeodeShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform float u_sim_time = 0.0;
                    varying vec3 v_world_pos;
                    varying vec3 v_local_pos;
                    varying vec3 v_world_normal;
                    float g_hash31(vec3 p) {
                        p = fract(p * 0.1031);
                        p += dot(p, p.yzx + 33.33);
                        return fract((p.x + p.y) * p.z);
                    }
                    float g_noise3(vec3 p) {
                        vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                        return mix(mix(mix(g_hash31(i), g_hash31(i + vec3(1,0,0)), f.x), mix(g_hash31(i + vec3(0,1,0)), g_hash31(i + vec3(1,1,0)), f.x), f.y),
                                   mix(mix(g_hash31(i + vec3(0,0,1)), g_hash31(i + vec3(1,0,1)), f.x), mix(g_hash31(i + vec3(0,1,1)), g_hash31(i + vec3(1,1,1)), f.x), f.y), f.z);
                    }
                    float g_fbm4(vec3 p) {
                        return g_noise3(p) * 0.50 + g_noise3(p * 2.13) * 0.27 + g_noise3(p * 4.51) * 0.15 + g_noise3(p * 9.37) * 0.08;
                    }
                    void vertex() {
                        v_local_pos = VERTEX;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
                    }
                    void fragment() {
                        float is_druzy = smoothstep(0.42, 0.56, UV.y);
                        vec3 wp = v_world_pos * 2.4;
                        float h0 = g_fbm4(wp);
                        float eps = 0.05;
                        vec3 grad = vec3(g_fbm4(wp + vec3(eps, 0, 0)) - h0, g_fbm4(wp + vec3(0, eps, 0)) - h0, g_fbm4(wp + vec3(0, 0, eps)) - h0) / eps;
                        float facet_sharp = abs(fract(dot(v_local_pos, vec3(3.4, 5.1, 2.9))) - 0.5);
                        vec3 wn = normalize(v_world_normal);
                        vec3 tgrad = grad - wn * dot(grad, wn);
                        vec3 pwn = normalize(wn - tgrad * mix(0.48, 0.72, is_druzy));
                        NORMAL = normalize((VIEW_MATRIX * vec4(pwn, 0.0)).xyz);

                        float vein_crack = pow(1.0 - clamp(abs(g_noise3(wp * 1.45) * 2.0 - 1.0), 0.0, 1.0), 4.0);
                        float pulse = 0.76 + 0.24 * sin(u_sim_time * 2.2 + v_world_pos.x * 0.8 + v_world_pos.z * 0.6);
                        vec3 rock_col = COLOR.rgb * (0.64 + 0.48 * h0);
                        vec3 vein_col = vec3(0.62, 0.22, 0.96);
                        vec3 druzy_col = mix(vec3(0.44, 0.14, 0.72), vec3(0.86, 0.52, 1.0), facet_sharp * 0.8 + 0.2);

                        ALBEDO = mix(mix(rock_col, vein_col, vein_crack * 0.75), druzy_col, is_druzy);
                        EMISSION = vein_col * (vein_crack * 0.75 + is_druzy * (0.48 + 0.45 * facet_sharp)) * pulse;
                        ROUGHNESS = mix(0.88, 0.12, is_druzy);
                        SPECULAR = mix(0.18, 0.92, is_druzy);
                    }
                    """
            }
        };
    }

    private ShaderMaterial CreateRadialLeafCardShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    #include "res://Shaders/bump_lod.gdshaderinc"
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
                    varying vec3 v_sphere_view_n;
                    varying vec3 v_sphere_world_n;
                    varying vec3 v_world_pos;
                    varying vec3 v_radial_up;
                    varying float v_phase;
                    varying float v_inst_brown;

                    vec2 hash22_l(vec2 p) {
                        p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
                        return fract(sin(p) * 43758.5453123);
                    }

                    vec2 voronoi2d_leaves(vec2 x) {
                        vec2 n = floor(x);
                        vec2 f = fract(x);
                        float f1 = 8.0, f2 = 8.0;
                        for (int j = -1; j <= 1; j++) {
                            for (int i = -1; i <= 1; i++) {
                                vec2 g = vec2(float(i), float(j));
                                vec2 r = g + hash22_l(n + g) - f;
                                float d = dot(r, r);
                                if (d < f1) { f2 = f1; f1 = d; }
                                else if (d < f2) { f2 = d; }
                            }
                        }
                        return vec2(sqrt(f1), sqrt(f2));
                    }

                    void vertex() {
                        vec3 sphere_n = normalize(INSTANCE_CUSTOM.rgb * 2.0 - 1.0);
                        v_phase = INSTANCE_CUSTOM.a * 6.28318;
                        v_inst_brown = clamp(max(u_season_shed, max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8), 0.0, 1.0);
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang_a = normalize(cross(ref_ax, radial_up));
                        vec3 tang_b = normalize(cross(radial_up, tang_a));
                        float edge_w = clamp(length(UV - 0.5) * 2.0, 0.0, 1.0);
                        float gust = sin(TIME * 2.3 + v_phase + dot(wpos, vec3(0.27, 0.19, 0.31)));
                        float flutter = cos(TIME * 4.1 + v_phase * 2.0 + UV.x * 5.0) * 0.45;
                        wpos += (tang_a * gust + tang_b * flutter) * (0.095 * edge_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = radial_up;
                        v_sphere_world_n = sphere_n;
                        v_sphere_view_n = normalize((VIEW_MATRIX * vec4(sphere_n, 0.0)).xyz);
                    }

                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float oct_dist = max(max(abs(p.x), abs(p.y)), (abs(p.x) + abs(p.y)) * 0.70710678);
                        float oct_mask = 1.0 - smoothstep(0.92, 1.0, oct_dist);
                        vec2 vor = voronoi2d_leaves(p * 2.85 + vec2(v_phase * 1.37, v_phase * 0.89));
                        float leaf_cell = 1.0 - smoothstep(0.18, 0.56, vor.x);
                        float leaf_vein_gap = smoothstep(0.03, 0.14, vor.y - vor.x);
                        ALPHA = oct_mask * clamp(leaf_cell * (0.65 + 0.35 * leaf_vein_gap), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.48;
                        NORMAL = normalize(v_sphere_view_n);
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(normalize(u_sphere_center - v_world_pos), 0.0)).xyz);
                        float sss = pow(clamp(dot(normalize(-VIEW), sun_view), 0.0, 1.0), 2.8) * (0.55 + 0.45 * (1.0 - vor.x));
                        float under_bio = smoothstep(0.25, -0.45, dot(normalize(v_sphere_world_n), normalize(v_radial_up)));
                        vec3 bio_tint = mix(vec3(0.10, 0.80, 0.86), vec3(0.72, 0.24, 0.96), smoothstep(0.18, 0.46, COLOR.r));
                        vec3 lc_to_sun = u_sphere_center - v_world_pos;
                        vec3 lc_sun_dir = dot(lc_to_sun, lc_to_sun) > 1.0 ? normalize(lc_to_sun) : normalize(v_radial_up);
                        float lc_glyph = eval_canopy_light_glyph(v_world_pos, lc_sun_dir, 0.88);
                        float lc_beam01 = clamp((lc_glyph - 0.28) / 0.84, 0.0, 1.0);
                        ALBEDO = COLOR.rgb * mix(0.84, 1.14, 1.0 - vor.x) * mix(0.78, 1.10, lc_beam01);
                        BACKLIGHT = COLOR.rgb * vec3(1.10, 1.35, 0.62) * mix(0.32, 0.92, lc_beam01);
                        EMISSION = COLOR.rgb * vec3(0.45, 0.74, 0.26) * (sss * 0.78 * mix(0.55, 1.25, lc_beam01)) + bio_tint * (under_bio * 0.38);
                        ROUGHNESS = 0.68;
                        SPECULAR = 0.20;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        return mat;
    }

    private ShaderMaterial CreateUpgradedRadialLeafCardShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    #include "res://Shaders/bump_lod.gdshaderinc"
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
                    varying vec3 v_sphere_view_n;
                    varying vec3 v_sphere_world_n;
                    varying vec3 v_world_pos;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_phase;
                    varying float v_inst_brown;
                    float leaf_card_vein_h(vec2 lp, float phase) {
                        float lr = length(lp);
                        float la = atan(lp.y, lp.x);
                        float lobe_phase = fract((la + phase) * (7.0 / 6.2831853) + 0.5) - 0.5;
                        float midrib = exp(-abs(lobe_phase) * 14.0) * smoothstep(0.08, 0.24, lr) * (1.0 - smoothstep(0.84, 0.98, lr));
                        float lat_vein = pow(0.5 + 0.5 * cos((lr * 24.0 - abs(lobe_phase) * 14.0) * 3.14159265), 3.0)
                                       * smoothstep(0.16, 0.34, lr) * (1.0 - smoothstep(0.80, 0.96, lr));
                        return midrib * 0.68 + lat_vein * 0.44;
                    }
                    void vertex() {
                        vec3 sphere_n = normalize(INSTANCE_CUSTOM.rgb * 2.0 - 1.0);
                        v_phase = INSTANCE_CUSTOM.a * 6.28318;
                        v_inst_brown = clamp(max(u_season_shed, max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8), 0.0, 1.0);
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang_a = normalize(cross(ref_ax, radial_up));
                        vec3 tang_b = normalize(cross(radial_up, tang_a));
                        float edge_w = clamp(length(UV - 0.5) * 2.0, 0.0, 1.0);
                        float gust = sin(TIME * 2.2 + v_phase + dot(wpos, vec3(0.25, 0.19, 0.29)));
                        float flutter = cos(TIME * 4.0 + v_phase * 2.0 + UV.x * 5.0) * 0.42;
                        wpos += (tang_a * gust + tang_b * flutter) * (0.085 * edge_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = radial_up;
                        v_sphere_world_n = sphere_n;
                        v_sphere_view_n = normalize((VIEW_MATRIX * vec4(sphere_n, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }
                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float r = length(p);
                        float ang = atan(p.y, p.x);
                        float lobe_a = sin(ang * 7.0 + v_phase);
                        float lobe_b = cos(ang * 11.0 - v_phase * 1.7);
                        float serr = 0.085 * sin(ang * 28.0 + r * 14.0);
                        float outer_env = 0.80 + 0.16 * lobe_a + 0.08 * lobe_b + serr;
                        float stem_gap = smoothstep(0.06, 0.22, abs(sin(ang * 3.5 + v_phase * 0.5)) + r * 0.52);
                        float outer_leaf = (1.0 - smoothstep(outer_env - 0.10, outer_env + 0.02, r)) * stem_gap;
                        float inner_leaf = 1.0 - smoothstep(0.45 + 0.10 * lobe_b + serr * 0.7, 0.55 + 0.10 * lobe_b, r);
                        ALPHA = clamp(max(outer_leaf, inner_leaf * 0.92), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.44;
                        float vh0 = leaf_card_vein_h(p, v_phase);
                        float vhx = leaf_card_vein_h(p + vec2(0.014, 0.0), v_phase);
                        float vhy = leaf_card_vein_h(p + vec2(0.0, 0.014), v_phase);
                        vec3 n_pert = normalize(v_sphere_view_n - normalize(v_tang_view) * (((vhx - vh0) / 0.014) * 0.055) - normalize(v_bitang_view) * (((vhy - vh0) / 0.014) * 0.055));
                        NORMAL = n_pert;
                        float tip_t = clamp((r - 0.18) / 0.74, 0.0, 1.0) * (0.64 + 0.36 * max(0.0, lobe_a));
                        float vein = clamp(vh0, 0.0, 1.0);
                        float is_cool_bio = step(COLOR.g * 1.12, COLOR.b);
                        vec3 olive_shadow = COLOR.rgb * vec3(0.54, 0.62, 0.36);
                        vec3 deep_emerald = COLOR.rgb * vec3(0.76, 1.06, 0.66);
                        vec3 sunlit_lime = COLOR.rgb * vec3(1.22, 1.32, 0.54) + vec3(0.05, 0.08, 0.01);
                        vec3 leaf_col = mix(olive_shadow, deep_emerald, smoothstep(0.14, 0.60, tip_t + vein * 0.24));
                        leaf_col = mix(leaf_col, sunlit_lime, smoothstep(0.52, 0.96, tip_t + vein * 0.16) * (1.0 - is_cool_bio * 0.75));
                        float up_sun = smoothstep(-0.35, 0.65, dot(normalize(v_sphere_world_n), normalize(v_radial_up)));
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(normalize(u_sphere_center - v_world_pos), 0.0)).xyz);
                        vec3 view_dir = normalize(VIEW);
                        float rim = pow(1.0 - clamp(dot(n_pert, view_dir), 0.0, 1.0), 2.2);
                        float sss = pow(clamp(dot(-view_dir, sun_view), 0.0, 1.0), 2.5) * (0.45 + 0.55 * tip_t);
                        float rim_glow = (rim * (0.38 + 0.62 * up_sun) + sss * 0.85) * (0.40 + 0.60 * tip_t + 0.25 * vein);
                        float brown_frond = clamp(v_inst_brown * mix(1.0, 0.38, up_sun) * (0.55 + 0.45 * tip_t), 0.0, 1.0);
                        vec3 dry_frond_col = mix(vec3(0.42, 0.30, 0.15), vec3(0.62, 0.47, 0.22), tip_t + vein * 0.20);
                        vec3 final_leaf_col = mix(mix(olive_shadow, leaf_col, 0.35 + 0.65 * up_sun), dry_frond_col, brown_frond);
                        vec3 lc_to_sun = u_sphere_center - v_world_pos;
                        vec3 lc_sun_dir = dot(lc_to_sun, lc_to_sun) > 1.0 ? normalize(lc_to_sun) : normalize(v_radial_up);
                        float lc_glyph = eval_canopy_light_glyph(v_world_pos, lc_sun_dir, 0.88 * (1.0 - brown_frond * 0.45));
                        float lc_beam01 = clamp((lc_glyph - 0.28) / 0.84, 0.0, 1.0);
                        ALBEDO = final_leaf_col * mix(0.78, 1.10, lc_beam01);
                        BACKLIGHT = mix(leaf_col * vec3(1.06, 1.28, 0.56) * mix(0.32, 0.88, lc_beam01), dry_frond_col * 0.35, brown_frond);
                        EMISSION = mix(leaf_col * vec3(0.36, 0.58, 0.14) * (rim_glow * 0.45 * mix(0.55, 1.25, lc_beam01)), COLOR.rgb * 0.18, is_cool_bio * 0.5) * (1.0 - brown_frond * 0.85);
                        ROUGHNESS = mix(mix(0.74, 0.50, clamp(tip_t * 0.8 + vein * 0.2, 0.0, 1.0)), 0.90, brown_frond);
                        SPECULAR = mix(0.20, 0.08, brown_frond);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        return mat;
    }

    private static ShaderMaterial CreateAmethystMistShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_never, unshaded, cull_disabled;
                    uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
                    varying vec3 v_world_pos;
                    varying vec3 v_local_n;
                    varying vec4 v_inst_data;

                    float mist_hash3(vec3 p) {
                        p = fract(p * vec3(0.1031, 0.1030, 0.0973));
                        p += dot(p, p.yxz + 33.33);
                        return fract((p.x + p.y) * p.z);
                    }

                    float mist_c2_noise(vec3 x) {
                        vec3 i = floor(x), f = fract(x);
                        vec3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                        float n000 = mist_hash3(i); float n100 = mist_hash3(i + vec3(1,0,0));
                        float n010 = mist_hash3(i + vec3(0,1,0)); float n110 = mist_hash3(i + vec3(1,1,0));
                        float n001 = mist_hash3(i + vec3(0,0,1)); float n101 = mist_hash3(i + vec3(1,0,1));
                        float n011 = mist_hash3(i + vec3(0,1,1)); float n111 = mist_hash3(i + vec3(1,1,1));
                        return mix(mix(mix(n000, n100, u.x), mix(n010, n110, u.x), u.y),
                                   mix(mix(n001, n101, u.x), mix(n011, n111, u.x), u.y), u.z);
                    }

                    void vertex() {
                        v_inst_data = INSTANCE_CUSTOM;
                        v_local_n = NORMAL;
                        float phase = INSTANCE_CUSTOM.g * 6.28318;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        float drift = sin(TIME * 0.42 + phase + dot(wpos, vec3(0.13, 0.09, 0.11))) * 0.16;
                        float lift = cos(TIME * 0.34 + phase * 1.7 + dot(wpos, vec3(0.07, 0.15, 0.09))) * 0.08;
                        wpos += vec3(drift, lift, -drift * 0.6);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                    }

                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float radial_fade = smoothstep(1.0, 0.16, length(p));
                        float is_horiz = step(0.5, abs(v_local_n.y));
                        float vert_fade = mix(smoothstep(0.0, 0.24, UV.y) * smoothstep(1.0, 0.18, UV.y), 1.0, is_horiz);
                        float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                        float angle_fade = smoothstep(0.08, 0.36, ndv);
                        vec3 np = v_world_pos * 0.24 + vec3(TIME * 0.10, -TIME * 0.03, TIME * 0.08) + vec3(v_inst_data.g * 19.7);
                        float n1 = mist_c2_noise(np);
                        float n2 = mist_c2_noise(np * 2.15 - vec3(TIME * 0.06, 0.0, TIME * 0.05));
                        float wisp = smoothstep(0.24, 0.78, n1 * 0.64 + n2 * 0.36);
                        vec3 mist_col = mix(vec3(0.28, 0.09, 0.52), vec3(0.48, 0.16, 0.72), clamp(n2 * 0.72 + v_inst_data.r * 0.35, 0.0, 1.0));
                        mist_col = mix(mist_col, COLOR.rgb, 0.32);
                        float raw_depth = texture(depth_tex, SCREEN_UV).x;
                        float ground_fade = 1.0;
                        if (raw_depth > 0.00001) {
                            vec4 sp = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
                            if (abs(sp.w) > 1e-6) ground_fade = smoothstep(0.0, 0.72, max(0.0, -(sp.z / sp.w) - (-VERTEX.z)));
                        }
                        float alpha = radial_fade * vert_fade * angle_fade * wisp * v_inst_data.b * v_inst_data.a * COLOR.a * ground_fade;
                        ALBEDO = mist_col;
                        ALPHA = clamp(alpha, 0.0, 0.16);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateCraggyRockMaterial(bool cyanEmeraldOnly, float emissionEnergy)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode cull_back, depth_draw_opaque, diffuse_burley;
                    uniform float u_cyan_emerald_only = 0.0;
                    uniform float u_emission_energy = 0.65;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec2 v_uv;
                    float cr_hash31(vec3 p) {
                        p = fract(p * 0.1031);
                        p += dot(p, p.yzx + 33.33);
                        return fract((p.x + p.y) * p.z);
                    }
                    float cr_noise(vec3 p) {
                        vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                        return mix(mix(mix(cr_hash31(i), cr_hash31(i + vec3(1,0,0)), f.x), mix(cr_hash31(i + vec3(0,1,0)), cr_hash31(i + vec3(1,1,0)), f.x), f.y),
                                   mix(mix(cr_hash31(i + vec3(0,0,1)), cr_hash31(i + vec3(1,0,1)), f.x), mix(cr_hash31(i + vec3(0,1,1)), cr_hash31(i + vec3(1,1,1)), f.x), f.y), f.z);
                    }
                    float cr_rock_fbm4(vec3 p) {
                        return cr_noise(p) * 0.50 + cr_noise(p * 2.13) * 0.27 + cr_noise(p * 4.61) * 0.15 + cr_noise(p * 9.47) * 0.08;
                    }
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_uv = UV;
                    }
                    void fragment() {
                        vec3 p = v_world_pos * 0.35;
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float h0 = cr_rock_fbm4(p);
                        float hx = cr_rock_fbm4(p + t * 0.08);
                        float hz = cr_rock_fbm4(p + b * 0.08);
                        vec3 w_pert = normalize(wn + t * ((h0 - hx) * 2.15) + b * ((h0 - hz) * 2.15));
                        NORMAL = normalize((VIEW_MATRIX * vec4(w_pert, 0.0)).xyz);

                        float vein_mask = smoothstep(0.46, 0.96, v_uv.x);
                        vec3 hue_a = mix(vec3(0.14, 0.92, 1.0), vec3(0.12, 0.94, 1.0), u_cyan_emerald_only);
                        vec3 hue_b = mix(vec3(0.68, 0.28, 1.0), vec3(0.16, 0.96, 0.62), u_cyan_emerald_only);
                        vec3 vein_col = mix(hue_a, hue_b, step(0.5, v_uv.y));

                        ALBEDO = COLOR.rgb * vec3(0.76, 0.80, 0.86) * (0.76 + 0.44 * h0);
                        EMISSION = vein_col * (vein_mask * u_emission_energy);
                        ROUGHNESS = mix(0.94, 0.38, vein_mask);
                        METALLIC = 0.04;
                        SPECULAR = 0.16;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformCyanEmeraldOnly, cyanEmeraldOnly ? 1.0f : 0.0f);
        mat.SetShaderParameter(UniformEmissionEnergy, emissionEnergy);
        return mat;
    }

    private static ShaderMaterial CreatePlanetoidAtmosphereRockMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                varying vec3 v_world_pos;
                varying vec3 v_world_n;
                float pa_hash31(vec3 p) {
                    p = fract(p * 0.1031);
                    p += dot(p, p.yzx + 33.33);
                    return fract((p.x + p.y) * p.z);
                }
                float pa_noise(vec3 p) {
                    vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                    return mix(mix(mix(pa_hash31(i), pa_hash31(i + vec3(1,0,0)), f.x), mix(pa_hash31(i + vec3(0,1,0)), pa_hash31(i + vec3(1,1,0)), f.x), f.y),
                               mix(mix(pa_hash31(i + vec3(0,0,1)), pa_hash31(i + vec3(1,0,1)), f.x), mix(pa_hash31(i + vec3(0,1,1)), pa_hash31(i + vec3(1,1,1)), f.x), f.y), f.z);
                }
                float pa_fbm4(vec3 p) {
                    return pa_noise(p) * 0.50 + pa_noise(p * 2.19) * 0.27 + pa_noise(p * 4.53) * 0.15 + pa_noise(p * 9.41) * 0.08;
                }
                void vertex() {
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                }
                void fragment() {
                    vec3 p = v_world_pos * 0.22;
                    vec3 wn = normalize(v_world_n);
                    vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                    vec3 b = normalize(cross(wn, t));
                    float h0 = pa_fbm4(p);
                    float hx = pa_fbm4(p + t * 0.09);
                    float hz = pa_fbm4(p + b * 0.09);
                    vec3 w_pert = normalize(wn + t * ((h0 - hx) * 2.1) + b * ((h0 - hz) * 2.1));
                    NORMAL = normalize((VIEW_MATRIX * vec4(w_pert, 0.0)).xyz);
                    float ndv = clamp(dot(NORMAL, normalize(VIEW)), 0.0, 1.0);
                    float rim = pow(1.0 - ndv, 2.8);
                    float vein = smoothstep(0.45, 0.95, UV.x);
                    vec3 atmo = vec3(0.22, 0.82, 0.96) * rim * 0.58;
                    ALBEDO = mix(COLOR.rgb * (0.78 + 0.42 * h0), vec3(0.18, 0.72, 0.88), rim * 0.32);
                    EMISSION = COLOR.rgb * vein * 0.45 + atmo;
                    ROUGHNESS = mix(0.88, 0.36, vein);
                }
                """
        }
    };

    private static ShaderMaterial CreateRadialDragonSunCoreShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, depth_draw_opaque, cull_back, fog_disabled;
                varying vec3 v_local_dir;
                void vertex() { v_local_dir = normalize(VERTEX); }
                float sunSwirl(vec3 p, float t) {
                    vec3 q = p * 4.5 + vec3(sin(p.y * 3.0 + t * 0.25), cos(p.z * 3.0 - t * 0.20), sin(p.x * 3.0 + t * 0.22));
                    float f1 = sin(q.x * 2.3 + cos(q.y * 2.7 + t * 0.35)) * cos(q.z * 2.5 - sin(q.x * 1.9 - t * 0.28));
                    vec3 q2 = p * 9.5 + vec3(f1 * 1.4, -f1 * 1.1, f1 * 0.9);
                    float f2 = sin(q2.y * 3.1 + cos(q2.z * 2.9 - t * 0.42)) * cos(q2.x * 3.3 + t * 0.30);
                    return clamp(0.5 + 0.32 * f1 + 0.22 * f2, 0.0, 1.0);
                }
                void fragment() {
                    float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                    vec3 d = normalize(v_local_dir);
                    float filament = sunSwirl(d, TIME);
                    float detail = sunSwirl(d * 1.85 + vec3(0.4, -0.7, 0.2), TIME * 1.3);
                    float plasma = clamp(filament * 0.65 + detail * 0.35, 0.0, 1.0);
                    float ridge = pow(1.0 - abs(filament * 2.0 - 1.0), 2.2);
                    vec3 col = mix(vec3(0.76, 0.30, 0.05), vec3(0.96, 0.58, 0.12), plasma);
                    col = mix(col, vec3(1.00, 0.78, 0.30), ridge * 0.72 + smoothstep(0.45, 0.95, ndv) * 0.28);
                    float intensity = mix(0.85, 1.25, clamp(plasma * 0.55 + ridge * 0.45, 0.0, 1.0));
                    ALBEDO = col * intensity * mix(0.88, 1.0, smoothstep(0.0, 0.45, ndv));
                }
                """
        }
    };

    private static ShaderMaterial CreateRadialDragonSunCoronaShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_add, depth_draw_never, cull_back, unshaded, fog_disabled;
                varying vec3 v_local_pos;
                void vertex() { v_local_pos = VERTEX; }
                void fragment() {
                    float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                    float b_norm = sqrt(max(0.0, 1.0 - ndv * ndv));
                    float outer_t = clamp((b_norm - 0.263) / 0.737, 0.0, 1.0);
                    vec3 d = normalize(v_local_pos);
                    float az = atan(d.z, d.x), el = asin(clamp(d.y, -1.0, 1.0));
                    float r1 = 0.5 + 0.5 * sin(az * 13.0 + TIME * 0.38 + sin(el * 6.0 - TIME * 0.24));
                    float r2 = 0.5 + 0.5 * cos(el * 11.0 - TIME * 0.30 + az * 4.0);
                    float rays = mix(0.78, 1.22, pow(r1 * 0.6 + r2 * 0.4, 1.3));
                    float inner_amber = exp(-outer_t * 4.2) * (1.0 - outer_t);
                    float outer_mie = pow(clamp(1.0 - outer_t, 0.0, 1.0), 1.85) * smoothstep(0.0, 0.32, outer_t + 0.08);
                    float disc_suppress = mix(0.14, 1.0, smoothstep(0.18, 0.28, b_norm));
                    float edge_fade = pow(clamp((ndv - 0.12) / 0.88, 0.0, 1.0), 2.8);
                    ALBEDO = (vec3(1.00, 0.68, 0.20) * (inner_amber * 0.68) + vec3(0.16, 0.78, 0.90) * (outer_mie * 0.42)) * rays * disc_suppress * edge_fade;
                    ALPHA = clamp((inner_amber * 0.58 + outer_mie * 0.38) * rays * disc_suppress, 0.0, 0.72) * edge_fade;
                }
                """
        }
    };

    private static ShaderMaterial CreateRadialHeatWaveShaderMaterial(
        float fadeStartM,
        float fadeEndM,
        float heatIntensity,
        float distortionPx,
        float convectionSpeed)
    {
        var shader = ResourceLoader.Load<Shader>("res://Shaders/heat_wave_distortion.gdshader");
        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("u_fade_start_m", fadeStartM);
        mat.SetShaderParameter("u_fade_end_m", fadeEndM);
        mat.SetShaderParameter("u_heat_intensity", heatIntensity);
        mat.SetShaderParameter("u_distortion_px", distortionPx);
        mat.SetShaderParameter("u_convection_speed", convectionSpeed);
        return mat;
    }

    private static ShaderMaterial CreateRadialCloudStrataShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_back, unshaded, fog_disabled;
                varying vec3 v_world_pos;
                {{RadialGlslNoise}}
                {{RadialWaterDepthAndAaGlsl}}
                void vertex() {
                    float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.031, 0.047, 0.059));
                    VERTEX.x += sin(TIME * 0.18 + phase) * 0.05;
                    VERTEX.z += cos(TIME * 0.14 + phase * 1.31) * 0.05;
                    VERTEX.y += sin(TIME * 0.22 + phase * 0.87) * 0.020;
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                }
                void fragment() {
                    float ndotv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                    float limbFade = pow(smoothstep(0.08, 0.74, ndotv), 1.4);
                    float d = fbm3(v_world_pos * 0.012 + vec3(TIME * 0.022, 0.0, -TIME * 0.016));
                    float d_detail = fbm3(v_world_pos * 0.032 - vec3(TIME * 0.014, TIME * 0.008, 0.0));
                    float wisp = smoothstep(0.32, 0.76, d * 0.65 + d_detail * 0.35);
                    float camDist = length(VERTEX);
                    float nearFade = smoothstep(14.0, 56.0, camDist);
                    float depthDiff = eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 96.0);
                    float terrainFade = smoothstep(0.0, 22.0, depthDiff);
                    ALPHA = clamp(limbFade * wisp * 0.24, 0.0, 0.24) * nearFade * terrainFade;
                    vec3 sunCloud = mix(COLOR.rgb, vec3(0.92, 0.96, 0.99), 0.56 + 0.26 * wisp);
                    ALBEDO = mix(sunCloud, vec3(0.24, 0.44, 0.52), smoothstep(1400.0, 5200.0, camDist) * 0.35);
                }
                """
        }
    };

    private ulong _upgradedGrassShaderId;
    private ulong _upgradedTier2CanopyShaderId;

    private void PatchRadialGrassShaderOnce()
    {
        ShaderMaterial? gm = _radialGrassLod0Mat ?? _radialGrassLod1Mat ?? _radialGrassLod2Mat;
        if (gm?.Shader == null) return;
        ulong sid = gm.Shader.GetInstanceId();
        if (sid == _upgradedGrassShaderId) return;
        _upgradedGrassShaderId = sid;

        string code = gm.Shader.Code.Replace("\r\n", "\n");
        if (code.Contains("eval_grass_mid_self_shadow", StringComparison.Ordinal)) return;

        const string renderModeAnchor = "render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;";
        const string shadingTarget =
            "    ALBEDO = blade_col * root_ao * gust_bright;\n" +
            "    AO = root_ao;\n" +
            "    BACKLIGHT = blade_col * mix(0.82, 0.36, aa_dist) * (0.42 + 0.58 * t);";
        if (!code.Contains(renderModeAnchor, StringComparison.Ordinal) ||
            !code.Contains(shadingTarget, StringComparison.Ordinal))
        {
            return;
        }

        code = code.Replace(
            renderModeAnchor,
            renderModeAnchor + "\n#include \"res://Shaders/bump_lod.gdshaderinc\"",
            StringComparison.Ordinal);
        code = code.Replace(
            shadingTarget,
            """
                vec3 grass_sun_to = u_sphere_center - v_world_pos;
                vec3 grass_sun_dir = (u_is_radial > 0.5 && dot(grass_sun_to, grass_sun_to) > 1.0)
                    ? normalize(grass_sun_to)
                    : (dot(u_sun_dir, u_sun_dir) > 1e-6 ? normalize(u_sun_dir) : vec3(0.40, 0.84, 0.36));
                float mid_grass_w = smoothstep(14.0, 18.0, cam_dist) * (1.0 - smoothstep(52.0, 60.0, cam_dist));
                float mid_self_shadow = (mid_grass_w > 0.005)
                    ? mix(1.0, eval_grass_mid_self_shadow(v_world_pos, grass_sun_dir, t), mid_grass_w)
                    : 1.0;
                float forest_density_grass = clamp(mix(0.88, 0.32, clamp(v_inst.r, 0.0, 1.0)) * (1.0 - smoothstep(85.0, 145.0, cam_dist) * 0.45), 0.0, 1.0);
                float canopy_glyph = eval_canopy_light_glyph(v_world_pos, grass_sun_dir, forest_density_grass);
                float total_grass_shade = mid_self_shadow * canopy_glyph;
                ALBEDO = blade_col * root_ao * gust_bright * total_grass_shade;
                AO = clamp(root_ao * mid_self_shadow, 0.28, 1.0);
                BACKLIGHT = blade_col * mix(0.82, 0.36, aa_dist) * (0.42 + 0.58 * t) * canopy_glyph;
            """.Replace("\r\n", "\n"),
            StringComparison.Ordinal);
        gm.Shader.Code = code;
    }

    private void PatchRadialCanopyTier2ShaderOnce()
    {
        if (_radialCanopyMaterial?.Shader == null) return;
        ulong sid = _radialCanopyMaterial.Shader.GetInstanceId();
        if (sid == _upgradedTier2CanopyShaderId) return;
        _upgradedTier2CanopyShaderId = sid;

        string code = _radialCanopyMaterial.Shader.Code.Replace("\r\n", "\n");
        if (code.Contains("eval_canopy_light_glyph", StringComparison.Ordinal)) return;

        const string renderModeAnchor = "render_mode depth_draw_opaque, cull_disabled, diffuse_burley;";
        const string shadingTarget =
            "        ALBEDO = col;\n" +
            "        BACKLIGHT = col * mix(vec3(0.94, 0.92, 1.18), vec3(1.04, 1.24, 0.56), is_green) * (0.62 * (1.0 - is_twig));\n" +
            "        EMISSION = col * mix(vec3(0.68, 0.52, 1.05), vec3(0.36, 0.60, 0.18), is_green) * (sss * 0.24);";
        if (!code.Contains(renderModeAnchor, StringComparison.Ordinal) ||
            !code.Contains(shadingTarget, StringComparison.Ordinal))
        {
            return;
        }

        code = code.Replace(
            renderModeAnchor,
            renderModeAnchor + "\n#include \"res://Shaders/bump_lod.gdshaderinc\"",
            StringComparison.Ordinal);
        code = code.Replace(
            shadingTarget,
            """
                    vec3 canopy_to_sun = u_sphere_center - v_world_pos;
                    vec3 canopy_sun_dir = dot(canopy_to_sun, canopy_to_sun) > 1.0 ? normalize(canopy_to_sun) : normalize(v_radial_up);
                    float canopy_glyph = eval_canopy_light_glyph(v_world_pos, canopy_sun_dir, 0.90);
                    float canopy_beam01 = clamp((canopy_glyph - 0.28) / 0.84, 0.0, 1.0);
                    ALBEDO = col * mix(0.78, 1.10, canopy_beam01);
                    BACKLIGHT = col * mix(vec3(0.94, 0.92, 1.18), vec3(1.04, 1.24, 0.56), is_green) * (mix(0.28, 0.88, canopy_beam01) * (1.0 - is_twig));
                    EMISSION = col * mix(vec3(0.68, 0.52, 1.05), vec3(0.36, 0.60, 0.18), is_green) * (sss * 0.24 * mix(0.65, 1.22, canopy_beam01));
            """.Replace("\r\n", "\n"),
            StringComparison.Ordinal);
        _radialCanopyMaterial.Shader.Code = code;
    }

    private void UpgradeRadialCreatureShaderOnce(MultiMeshInstance3D? inst, ref ulong upgradedId)
    {
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        if (inst == null || !IsInstanceValid(inst) || inst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == upgradedId) return;
        upgradedId = id;
        sm.Shader.Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
            void vertex() {
                float phase = INSTANCE_CUSTOM.r, move_amp = INSTANCE_CUSTOM.g, grazing = INSTANCE_CUSTOM.b, is_serpent = INSTANCE_CUSTOM.a;
                float w_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.19, 0.23, 0.29)) + phase * 0.31;
                if (is_serpent > 0.5) {
                    float tail_w = smoothstep(0.10, -0.65, VERTEX.z);
                    VERTEX.x += sin(phase * 1.4 - VERTEX.z * 3.4) * 0.22 * (0.35 + move_amp) + sin(TIME * 2.1 + w_phase - VERTEX.z * 4.2) * 0.045 * tail_w;
                    VERTEX.y += cos(phase * 1.4 - VERTEX.z * 2.6) * 0.06 * (0.35 + move_amp) + sin(TIME * 3.0 + w_phase * 1.3) * 0.018;
                } else {
                    float limb_w = (1.0 - smoothstep(0.08, 0.22, VERTEX.y)) * smoothstep(0.06, 0.14, abs(VERTEX.x));
                    float diag = (VERTEX.x >= 0.0 ? 1.0 : -1.0) * (VERTEX.z >= 0.0 ? 1.0 : -1.0);
                    VERTEX.z += sin(phase + diag * 1.5707963) * 0.085 * (0.15 + move_amp) * limb_w;
                    VERTEX.y += max(0.0, cos(phase + diag * 1.5707963)) * 0.055 * (0.15 + move_amp) * limb_w;
                    float tail_w = smoothstep(-0.15, -0.55, VERTEX.z), head_w = smoothstep(0.15, 0.50, VERTEX.z);
                    VERTEX.x += sin(phase * 1.2 + VERTEX.z * 3.2) * 0.075 * (0.25 + move_amp) * tail_w + sin(TIME * 1.55 + w_phase) * 0.024 * (head_w * 0.65 + tail_w);
                    VERTEX.y -= grazing * 0.08 * smoothstep(0.15, 0.40, VERTEX.z);
                    float breathe = sin(TIME * 2.6 + w_phase);
                    VERTEX.y += breathe * 0.015 * (1.0 - limb_w) + cos(TIME * 1.9 + w_phase) * 0.012 * head_w;
                    VERTEX.x *= 1.0 + breathe * 0.022 * (1.0 - limb_w);
                }
            }
            void fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.52; METALLIC = 0.12; SPECULAR = 0.45; }
            """;
    }

    private void UpgradeRadialSkyMantaShaderOnce()
    {
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        if (_radialSkyMantaInst == null || !IsInstanceValid(_radialSkyMantaInst) || _radialSkyMantaInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == _upgradedMantaMatId) return;
        _upgradedMantaMatId = id;
        sm.Shader.Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
            varying vec4 v_custom; varying float v_wphase;
            void vertex() {
                v_custom = INSTANCE_CUSTOM; v_wphase = dot(MODEL_MATRIX[3].xyz, vec3(0.07, 0.11, 0.09));
                float wingSpan = abs(VERTEX.x), tailW = smoothstep(-0.15, -0.90, VERTEX.z);
                VERTEX.y += sin(INSTANCE_CUSTOM.x - wingSpan * 1.65) * 0.28 * wingSpan + sin(TIME * 1.35 + v_wphase) * 0.055 + cos(TIME * 2.4 + v_wphase - VERTEX.z * 3.0) * 0.045 * tailW;
                VERTEX.x += sin(TIME * 1.85 + v_wphase - VERTEX.z * 2.5) * 0.055 * tailW;
            }
            void fragment() {
                ALBEDO = COLOR.rgb; ROUGHNESS = 0.42;
                EMISSION = COLOR.rgb * (0.28 + 0.45 * v_custom.y) * (0.84 + 0.16 * sin(TIME * 2.3 + v_wphase));
            }
            """;
    }

    private void UpgradeRadialSporeMoteShaderOnce(GVector3 sphereCenter)
    {
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        if (_radialSporeMoteInst == null || !IsInstanceValid(_radialSporeMoteInst) || _radialSporeMoteInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id != _upgradedSporeMoteMatId)
        {
            _upgradedSporeMoteMatId = id;
            sm.Shader.Code = """
                shader_type spatial;
                render_mode blend_add, depth_draw_never, cull_back, unshaded;
                uniform vec3 u_sphere_center = vec3(0.0);
                varying float v_wphase;
                void vertex() {
                    vec3 ip = MODEL_MATRIX[3].xyz; v_wphase = dot(ip, vec3(0.29, 0.37, 0.41));
                    vec3 ru = normalize(u_sphere_center - ip);
                    vec3 ta = normalize(cross(abs(ru.y) < 0.9 ? vec3(0,1,0) : vec3(1,0,0), ru)), tb = normalize(cross(ru, ta));
                    vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz + ta * (sin(TIME * 0.85 + v_wphase) * 0.24) + tb * (cos(TIME * 0.72 + v_wphase * 1.3) * 0.24) + ru * (sin(TIME * 1.15 + v_wphase * 0.7) * 0.16);
                    VERTEX = (inverse(MODEL_MATRIX) * vec4(wp, 1.0)).xyz;
                }
                void fragment() {
                    float rim = pow(clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0), 2.5);
                    float pulse = 0.68 + 0.32 * sin(TIME * 2.4 + v_wphase + UV.x * 6.0);
                    float camFade = smoothstep(6.0, 12.0, length(VERTEX));
                    ALBEDO = COLOR.rgb * rim * 0.95 * pulse * camFade; ALPHA = rim * camFade * 0.28;
                }
                """;
            sm.SetShaderParameter(UniformSphereCenter, sphereCenter);
        }
    }

    private void PatchRadialVineShaderOnce()
    {
        PatchRadialGrassShaderOnce();
        PatchRadialCanopyTier2ShaderOnce();
        if (_radialHangingVineMultiMeshInst == null || !IsInstanceValid(_radialHangingVineMultiMeshInst) || _radialHangingVineMultiMeshInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == _upgradedVineMatId) return;
        _upgradedVineMatId = id;
        string code = sm.Shader.Code;
        if (!code.Contains("v_vine_phase", StringComparison.Ordinal))
        {
            code = code.Replace("v_hang_t = tipWeight;", "v_hang_t = tipWeight;\nfloat v_vine_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.37, 0.29, 0.41));", StringComparison.Ordinal)
                .Replace("VERTEX.x += sin(TIME * 1.65 + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.08 * tipWeight;", "VERTEX.x += sin(TIME * 1.65 + v_vine_phase + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.095 * tipWeight;\nVERTEX.y += sin(TIME * 0.95 + v_vine_phase * 1.4 + tipWeight * 3.0) * 0.025 * tipWeight;", StringComparison.Ordinal)
                .Replace("VERTEX.z += cos(TIME * 1.25 + tipWeight * 4.0) * 0.05 * tipWeight;", "VERTEX.z += cos(TIME * 1.25 + v_vine_phase * 1.2 + tipWeight * 4.0) * 0.065 * tipWeight;", StringComparison.Ordinal);
            sm.Shader.Code = code;
        }
    }

    private static void PatchRadialMushroomShaderOnce(ShaderMaterial? sm, ref ulong upgradedId)
    {
        if (sm == null || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == upgradedId) return;
        upgradedId = id;
        string code = sm.Shader.Code;
        if (!code.Contains("v_mush_phase", StringComparison.Ordinal))
        {
            code = code.Replace("varying vec3 v_bitang_view;", "varying vec3 v_bitang_view;\nvarying float v_mush_phase;", StringComparison.Ordinal)
                .Replace("v_local_pos = VERTEX;", "v_local_pos = VERTEX;\nv_mush_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.27, 0.31, 0.23));\nfloat m_sway_w = smoothstep(-0.08, 0.40, VERTEX.y);\nVERTEX.x += sin(TIME * 1.35 + v_mush_phase) * 0.032 * m_sway_w;\nVERTEX.z += cos(TIME * 1.05 + v_mush_phase * 1.3) * 0.028 * m_sway_w;\nVERTEX.y += sin(TIME * 2.1 + v_mush_phase * 0.7) * 0.016 * m_sway_w;", StringComparison.Ordinal)
                .Replace("sin(TIME * 2.2 + UV.x * 6.28318)", "sin(TIME * 2.2 + v_mush_phase + UV.x * 6.28318)", StringComparison.Ordinal);
            sm.Shader.Code = code;
        }
    }
}
