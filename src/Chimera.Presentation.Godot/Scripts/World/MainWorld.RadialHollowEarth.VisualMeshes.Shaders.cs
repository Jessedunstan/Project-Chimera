using System;
using System.Threading.Tasks;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Terrain, fluid, water shell, and chunk water shader material builders for Radial Hollow Earth.
/// </summary>
public partial class MainWorld
{
    private static ShaderMaterial CreateRadialTerrainShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        float waterRadius = config.InnerRadius + 0.35f;
        float snowStartH = MathF.Max(48.0f, config.ReliefAmplitude * 0.88f);
        var terrainShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                uniform vec3 u_sphere_center = vec3(0.0);
                uniform float u_water_radius = 422.25;
                uniform float u_inner_radius = 5000.0;
                uniform float u_snow_start_h = 280.0;
                uniform vec3 u_biome_tint = vec3(0.14, 0.38, 0.16);
                uniform float u_biome_tint_strength = 0.0;
                uniform float u_amethyst_mist = 0.0;
                varying vec3 v_world_pos;
                varying vec3 v_world_normal;
                varying vec2 v_uv2;
                varying float v_bio;
                vec4 permute289(vec4 x) {
                    return mod(((x * 34.0) + 10.0) * x, 289.0);
                }
                vec4 snoise_grad_core(vec3 v_local, vec3 off_289) {
                    vec3 i_local = floor(v_local + dot(v_local, vec3(1.0 / 3.0)));
                    vec3 x0 = v_local - i_local + dot(i_local, vec3(1.0 / 6.0));
                    vec3 g = step(x0.yzx, x0.xyz);
                    vec3 l = 1.0 - g;
                    vec3 i1 = min(g.xyz, l.zxy);
                    vec3 i2 = max(g.xyz, l.zxy);
                    vec3 x1 = x0 - i1 + vec3(1.0 / 6.0);
                    vec3 x2 = x0 - i2 + vec3(1.0 / 3.0);
                    vec3 x3 = x0 - vec3(0.5);
                    vec3 i = mod(off_289 + i_local, 289.0);
                    vec4 ix = mod(i.x + vec4(0.0, i1.x, i2.x, 1.0), 289.0);
                    vec4 iy = mod(i.y + vec4(0.0, i1.y, i2.y, 1.0), 289.0);
                    vec4 iz = mod(i.z + vec4(0.0, i1.z, i2.z, 1.0), 289.0);
                    vec4 p = permute289(permute289(permute289(iz) + iy) + ix);
                    vec4 j = p - 49.0 * floor(p * (1.0 / 49.0));
                    vec4 x_ = floor(j * (1.0 / 7.0));
                    vec4 y_ = floor(j - 7.0 * x_);
                    vec4 x = x_ * (2.0 / 7.0) - (6.0 / 7.0);
                    vec4 y = y_ * (2.0 / 7.0) - (6.0 / 7.0);
                    vec4 h = 1.0 - abs(x) - abs(y);
                    vec4 b0 = vec4(x.xy, y.xy);
                    vec4 b1 = vec4(x.zw, y.zw);
                    vec4 s0 = floor(b0) * 2.0 + 1.0;
                    vec4 s1 = floor(b1) * 2.0 + 1.0;
                    vec4 sh = -step(h, vec4(0.0));
                    vec4 a0 = b0.xzyw + s0.xzyw * sh.xxyy;
                    vec4 a1 = b1.xzyw + s1.xzyw * sh.zzww;
                    vec3 p0 = normalize(vec3(a0.xy, h.x));
                    vec3 p1 = normalize(vec3(a0.zw, h.y));
                    vec3 p2 = normalize(vec3(a1.xy, h.z));
                    vec3 p3 = normalize(vec3(a1.zw, h.w));
                    vec4 m = max(0.6 - vec4(dot(x0, x0), dot(x1, x1), dot(x2, x2), dot(x3, x3)), 0.0);
                    vec4 m2 = m * m;
                    vec4 m3 = m2 * m;
                    vec4 m4 = m2 * m2;
                    vec4 px = vec4(dot(p0, x0), dot(p1, x1), dot(p2, x2), dot(p3, x3));
                    vec4 temp = 8.0 * m3 * px;
                    vec3 grad = 42.0 * (m4.x * p0 + m4.y * p1 + m4.z * p2 + m4.w * p3
                                      - (temp.x * x0 + temp.y * x1 + temp.z * x2 + temp.w * x3));
                    return vec4(42.0 * dot(m4, px), grad);
                }
                vec4 snoise_grad_rot(vec3 p_local, vec3 c_mod, float freq, mat3 rot_int) {
                    vec3 v_local = (rot_int * p_local) * (freq / 3.0);
                    vec3 offset_mod = rot_int * (c_mod * freq);
                    float k_skew = (c_mod.x + c_mod.y + c_mod.z) * freq;
                    vec3 off_289 = mod(offset_mod + vec3(k_skew), 289.0);
                    vec4 res = snoise_grad_core(v_local, off_289);
                    res.yzw = (res.yzw * rot_int) * (freq / 3.0);
                    return res;
                }
                void vertex() {
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    v_uv2 = UV2;
                    v_bio = COLOR.a;
                }
                void fragment() {
                    vec3 to_center = u_sphere_center - v_world_pos;
                    float radial_dist = length(to_center);
                    vec3 radial_up = to_center / max(radial_dist, 0.001);
                    vec3 world_n = normalize(v_world_normal);
                    float raw_up_dot = clamp(dot(world_n, radial_up), 0.0, 1.0);
                    if (u_amethyst_mist > 0.01) {
                        float rock_or_gem_hint = smoothstep(0.15, 0.85, v_uv2.y);
                        float am_normal_smooth = clamp(u_amethyst_mist, 0.0, 1.0) * smoothstep(0.28, 0.76, raw_up_dot) * mix(0.35, 0.74, rock_or_gem_hint);
                        world_n = normalize(mix(world_n, radial_up, am_normal_smooth));
                    }
                    float up_dot = clamp(dot(world_n, radial_up), 0.0, 1.0);
                    float slope = 1.0 - up_dot;
                    float inward_h = u_inner_radius - radial_dist;

                    float cam_dist = length(VERTEX);
                    float pixel_footprint = max(length(fwidth(v_world_pos)), 0.0005);
                    float aa0 = 1.0 - smoothstep(0.11, 0.34, pixel_footprint);
                    float aa1 = 1.0 - smoothstep(0.028, 0.085, pixel_footprint);
                    float aa2 = 1.0 - smoothstep(0.007, 0.020, pixel_footprint);
                    float aa3 = 1.0 - smoothstep(0.002, 0.006, pixel_footprint);
                    float lod_macro = smoothstep(240.0, 95.0, cam_dist);
                    float lod0 = smoothstep(155.0, 52.0, cam_dist) * aa0;
                    float lod1 = smoothstep(55.0, 12.0, cam_dist) * aa1;
                    float lod2 = smoothstep(18.0, 3.0, cam_dist) * aa2;
                    float lod3 = smoothstep(6.0, 0.8, cam_dist) * aa3;

                    vec3 wind_seed = abs(radial_up.y) < 0.9 ? vec3(0.35, 0.90, -0.25) : vec3(0.90, -0.25, 0.35);
                    vec3 wind_dir = normalize(cross(radial_up, wind_seed));

                    // Precision-safe local coordinate decomposition (sub-micrometer float32 precision even at r=10km)
                    vec3 cam_world = INV_VIEW_MATRIX[3].xyz;
                    vec3 rel_world = (INV_VIEW_MATRIX * vec4(VERTEX, 0.0)).xyz;
                    vec3 c6 = 6.0 * floor(cam_world / 18.0);
                    vec3 p_local18 = (cam_world - 3.0 * c6) + rel_world;
                    vec3 c6_mod = mod(c6, 289.0);
                    vec3 c12 = 12.0 * floor(cam_world / 36.0);
                    vec3 p_local36 = (cam_world - 3.0 * c12) + rel_world;

                    mat3 rot0 = mat3(vec3(2.0, 2.0, -1.0), vec3(-1.0, 2.0, 2.0), vec3(2.0, -1.0, 2.0));
                    mat3 rot1 = mat3(vec3(2.0, -1.0, 2.0), vec3(2.0, 2.0, -1.0), vec3(-1.0, 2.0, 2.0));
                    mat3 rot2 = mat3(vec3(-1.0, 2.0, 2.0), vec3(2.0, -1.0, 2.0), vec3(2.0, 2.0, -1.0));
                    mat3 rot3 = mat3(vec3(2.0, -1.0, 2.0), vec3(-1.0, 2.0, 2.0), vec3(2.0, 2.0, -1.0));

                    // C3-continuous multi-scale 3D simplex analytical gradient noise (0.22m^-1 macro + 2.5, 11.0, 42.0, 140.0)
                    vec4 s_macro = lod_macro > 0.005 ? snoise_grad_core(v_world_pos * 0.22, vec3(0.0)) : vec4(0.0);
                    s_macro.yzw *= 0.22 * lod_macro;
                    vec4 s0 = lod0 > 0.005 ? snoise_grad_rot(p_local36, c12, 2.5, rot0) : vec4(0.0);
                    vec4 s1 = lod1 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 11.0, rot1) : vec4(0.0);
                    vec4 s2 = lod2 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 42.0, rot2) : vec4(0.0);
                    vec4 s3 = lod3 > 0.005 ? snoise_grad_rot(p_local18, c6_mod, 140.0, rot3) : vec4(0.0);

                    float n_macro_s = s_macro.x * lod_macro;
                    float n_macro = clamp(0.5 + 0.5 * n_macro_s, 0.0, 1.0);
                    vec3 g_macro = 0.5 * s_macro.yzw;

                    float n0_s = s0.x * lod0;
                    float n0 = clamp(0.5 + 0.5 * n0_s, 0.0, 1.0);
                    vec3 g0 = 0.5 * s0.yzw * lod0;

                    float n1_s = s1.x;
                    float n1 = clamp(0.5 + 0.5 * n1_s * lod1, 0.0, 1.0);
                    vec3 g1 = 0.5 * s1.yzw * lod1;

                    float n2_s = s2.x;
                    float n2 = clamp(0.5 + 0.5 * n2_s * lod2, 0.0, 1.0);
                    vec3 g2 = 0.5 * s2.yzw * lod2;

                    float n3_s = s3.x;
                    float n3 = clamp(0.5 + 0.5 * n3_s * lod3, 0.0, 1.0);
                    vec3 g3 = 0.5 * s3.yzw * lod3;

                    float n_micro = clamp(n0 * 0.30 + n1 * 0.34 + n2 * 0.22 + n3 * 0.14, 0.0, 1.0);
                    vec3 fbm_micro_grad = g0 * 0.050 + g1 * 0.013 + g2 * 0.0034 + g3 * 0.0008;

                    float shore_jitter = n_macro_s * 0.35 + n0_s * 0.18;
                    float wave_lap = 0.18 * sin(TIME * 1.6 + n_macro_s * 5.0);
                    float wet_band = smoothstep(u_water_radius - 1.85 + shore_jitter + wave_lap, u_water_radius + 0.15 + shore_jitter, radial_dist);
                    float wet_mask = wet_band * (1.0 - smoothstep(u_water_radius + 6.0, u_water_radius + 16.0, radial_dist));

                    float crevice = smoothstep(0.08, 0.68, n_macro * 0.42 + n0 * 0.32 + n1 * 0.18 + n2 * 0.08);
                    float ao_factor = mix(0.58, 1.0, crevice) * mix(0.74, 1.0, smoothstep(0.18, 0.75, up_dot));

                    // Smooth material weights from UV2.y (0=soil/water/snow/flora, 1=rock, 2+=ore/gem) + COLOR.rgb + COLOR.a
                    vec3 raw_col = COLOR.rgb;
                    float max_c = max(raw_col.r, max(raw_col.g, raw_col.b));
                    float min_c = min(raw_col.r, min(raw_col.g, raw_col.b));
                    float sat = max_c > 0.001 ? (max_c - min_c) / max_c : 0.0;
                    float mat_warp = n_macro_s * 0.22 + n0_s * 0.12;
                    float rock_or_gem_w = smoothstep(0.12, 0.88, v_uv2.y + mat_warp);
                    float ore_or_gem_w = smoothstep(1.12, 1.88, v_uv2.y + mat_warp);
                    float rock_w = clamp(rock_or_gem_w - ore_or_gem_w, 0.0, 1.0);
                    float non_rock_w = 1.0 - rock_or_gem_w;

                    float warm_sand_match = smoothstep(0.80, 0.88, raw_col.r) * smoothstep(0.77, 0.85, raw_col.g) * smoothstep(0.72, 0.80, raw_col.b) * smoothstep(0.015, 0.045, raw_col.r - raw_col.b);
                    float snow_col_match = max(
                        smoothstep(0.78, 0.86, raw_col.r) * smoothstep(0.80, 0.88, raw_col.g) * smoothstep(0.83, 0.90, raw_col.b) * smoothstep(-0.025, 0.015, raw_col.b - raw_col.r),
                        smoothstep(1.06, 1.16, raw_col.b / max(raw_col.r, 0.01)) * smoothstep(0.66, 0.76, raw_col.b));
                    float snow_or_ice_w = non_rock_w * (1.0 - warm_sand_match) * snow_col_match;
                    float water_w = non_rock_w * smoothstep(1.10, 1.22, raw_col.b / max(raw_col.r, 0.01)) * smoothstep(1.02, 1.12, raw_col.b / max(raw_col.g, 0.01)) * smoothstep(0.40, 0.52, raw_col.b);
                    float bio_gem_w = smoothstep(0.08, 0.30, v_bio);
                    float sat_gem_w = smoothstep(0.38, 0.52, sat) * smoothstep(0.58, 0.72, max_c) * (1.0 - smoothstep(0.68, 0.76, raw_col.r) * smoothstep(0.60, 0.68, raw_col.g) * (1.0 - smoothstep(0.30, 0.42, raw_col.b)));
                    float gem_crystal_w = ore_or_gem_w * max(bio_gem_w, max(smoothstep(0.82, 0.90, min_c), sat_gem_w));
                    float ore_w = ore_or_gem_w * (1.0 - gem_crystal_w);

                    float warm_white_sand_w = non_rock_w * (1.0 - snow_or_ice_w) * (1.0 - water_w)
                        * (smoothstep(0.80, 0.90, raw_col.r) * smoothstep(0.77, 0.87, raw_col.g) * smoothstep(0.02, 0.055, raw_col.r - raw_col.b));
                    float coastal_white_band = non_rock_w * (1.0 - snow_or_ice_w) * (1.0 - water_w)
                        * (smoothstep(u_water_radius - 4.0, u_water_radius - 2.6, radial_dist)
                           * (1.0 - smoothstep(u_water_radius + 4.5, u_water_radius + 6.0, radial_dist))
                           * (1.0 - smoothstep(0.24, 0.42, slope))
                           * smoothstep(0.68, 0.82, raw_col.r)
                           * smoothstep(0.03, 0.09, raw_col.r - raw_col.b));
                    float white_sand_w = clamp(max(warm_white_sand_w, coastal_white_band), 0.0, 1.0);

                    float bio_surface = (1.0 - snow_or_ice_w) * (1.0 - water_w) * (1.0 - ore_or_gem_w);
                    float amethyst_w = clamp(u_amethyst_mist, 0.0, 1.0) * bio_surface * mix(1.0, 0.72, rock_w);
                    float non_amethyst = clamp(bio_surface - amethyst_w, 0.0, 1.0);
                    float mesa_w = non_amethyst
                        * smoothstep(0.48, 0.64, raw_col.r) * smoothstep(1.04, 1.14, raw_col.r / max(raw_col.g, 0.01)) * smoothstep(1.08, 1.22, raw_col.g / max(raw_col.b, 0.01));
                    float volcanic_w = non_amethyst
                        * (1.0 - smoothstep(0.26, 0.36, max_c)) * smoothstep(0.90, 1.02, raw_col.b / max(raw_col.r, 0.01));
                    float obsidian_w = volcanic_w * (1.0 - smoothstep(0.12, 0.20, max_c));
                    float emerald_w = clamp(non_amethyst - mesa_w - volcanic_w, 0.0, 1.0);

                    // 1. Sandstone / Mesa: horizontal sedimentary strata + wind-carved micro-ridges + warm ochre/terracotta/rust
                    float strata_coord = inward_h * 1.85 + n_macro_s * 1.45 + n0_s * 0.45;
                    vec3 strata_coord_grad = 1.85 * radial_up + 1.45 * g_macro + 0.45 * g0;
                    float st_p1 = strata_coord * 2.2;
                    float st_p2 = strata_coord * 5.7 + 1.1;
                    float st_p3 = strata_coord * 13.5 + n1_s * 1.4;
                    float strata_wave = 0.50 * sin(st_p1) + 0.30 * sin(st_p2) + 0.20 * sin(st_p3);
                    float strata_band = smoothstep(-0.65, 0.75, strata_wave);
                    vec3 strata_grad = (0.50 * 2.2 * cos(st_p1) + 0.30 * 5.7 * cos(st_p2)) * strata_coord_grad
                                     + (0.20 * cos(st_p3)) * (13.5 * strata_coord_grad + 1.4 * g1) * lod1;

                    float flat_w = 1.0 - smoothstep(0.08, 0.46, slope);
                    float rip_phase = dot(v_world_pos, wind_dir) * 5.2 + n0_s * 3.1 + n1_s * 0.85;
                    float r_sin = sin(rip_phase);
                    float r_denom = sqrt(r_sin * r_sin + 0.025);
                    float r_ridge = clamp(1.0 - r_denom, 0.0, 1.0);
                    float r_deriv = -(r_sin * cos(rip_phase)) / r_denom;
                    vec3 rip_grad = r_deriv * (5.2 * wind_dir + 3.1 * g0 + 0.85 * g1) * flat_w;

                    float elev_t = clamp(inward_h / 56.0, 0.0, 1.0);
                    vec3 rust_col = vec3(0.58, 0.21, 0.09);
                    vec3 terra_col = vec3(0.78, 0.36, 0.16);
                    vec3 ochre_col = vec3(0.89, 0.64, 0.32);
                    vec3 dune_col = vec3(0.93, 0.79, 0.54);
                    vec3 mesa_strata_col = mix(rust_col, terra_col, smoothstep(0.15, 0.65, strata_band));
                    mesa_strata_col = mix(mesa_strata_col, ochre_col, clamp(elev_t * 0.65 + smoothstep(0.62, 0.96, strata_band) * 0.45, 0.0, 1.0));
                    vec3 mesa_col = mix(mesa_strata_col, dune_col, clamp(flat_w * (0.40 + 0.42 * r_ridge), 0.0, 0.88));
                    mesa_col = mix(raw_col, mesa_col, 0.74) * mix(0.68, 1.08, crevice * 0.75 + n2 * 0.25);
                    vec3 mesa_grad = strata_grad * 0.055 * (0.35 + 0.65 * slope) + rip_grad * 0.042 + fbm_micro_grad;

                    // 2. Volcanic / Basalt: rugged matte ash, cooled scoria, fractured dark basalt, and sparse crystal-vein obsidian pockets
                    float flow_phase = dot(v_world_pos, wind_dir) * 2.8 + n_macro_s * 4.5 + n0_s * 1.8;
                    float p_sin = sin(flow_phase);
                    float p_cos = cos(flow_phase);
                    float p_denom = sqrt(p_sin * p_sin + 0.03);
                    float rope_crest = clamp(1.0 - p_denom, 0.0, 1.0);
                    float flow_mask = 1.0 - smoothstep(0.35, 0.85, slope);
                    vec3 rope_grad = -(p_sin * p_cos / p_denom) * (2.8 * wind_dir + 4.5 * g_macro + 1.8 * g0) * flow_mask;

                    float crack_dist = abs(n0_s);
                    float fissure_mask = 1.0 - smoothstep(0.0, 0.18, crack_dist);
                    float s_crack = n0_s / sqrt(n0_s * n0_s + 0.008);
                    vec3 fracture_grad = s_crack * s0.yzw * 0.048;

                    float obs_vein_dist = abs(n1_s + n2_s * 0.35);
                    float vein_band = 1.0 - smoothstep(0.025, 0.085, obs_vein_dist);
                    float pocket_gate = smoothstep(mix(0.56, 0.44, obsidian_w), mix(0.78, 0.68, obsidian_w), n_macro * 0.55 + n0 * 0.45);
                    float glass_w = clamp(vein_band * pocket_gate * (1.0 - fissure_mask * 0.70), 0.0, 1.0);

                    float flat_ash_w = 1.0 - smoothstep(0.14, 0.52, slope);
                    float ridge_elev_w = smoothstep(4.0, 34.0, inward_h);
                    float slope_basalt_w = smoothstep(0.22, 0.62, slope);
                    float ash_mask = clamp(
                        (1.0 - smoothstep(0.04, 0.34, crack_dist)) * (0.45 + 0.55 * n1) * 0.72
                        + (1.0 - rope_crest) * 0.32 * flow_mask
                        + flat_ash_w * (0.28 + 0.30 * n_macro) * (0.55 + 0.45 * ridge_elev_w),
                        0.0, 1.0) * (1.0 - glass_w * 0.85);
                    float pock = smoothstep(0.62, 0.88, n1 * 0.55 + n2 * 0.45) * (1.0 - glass_w);

                    vec3 dark_basalt = vec3(0.10, 0.10, 0.115);
                    vec3 warm_charcoal = vec3(0.22, 0.20, 0.185);
                    vec3 ash_grey = vec3(0.32, 0.30, 0.275);
                    vec3 scoria_col = vec3(0.19, 0.135, 0.12);
                    vec3 obsidian_vein_col = vec3(0.035, 0.042, 0.068);

                    vec3 basalt_col = mix(warm_charcoal, dark_basalt, clamp(slope_basalt_w * 0.82 + (1.0 - ridge_elev_w) * 0.32, 0.0, 1.0));
                    basalt_col = mix(basalt_col, ash_grey, ash_mask * (0.52 + 0.24 * flat_ash_w));
                    basalt_col = mix(basalt_col, scoria_col, pock * 0.48);
                    basalt_col = mix(basalt_col, obsidian_vein_col, glass_w * 0.85);
                    vec3 volc_col = mix(raw_col, basalt_col * mix(0.48, 1.08, 1.0 - fissure_mask * 0.68), 0.78);
                    float ember_crust = 0.5 + 0.5 * sin(n1_s * 18.0 + n2_s * 9.0 + TIME * 1.4);
                    vec3 magma_fissure_grad = (s1.yzw * 0.036 + s2.yzw * 0.022) * (0.45 + 0.55 * ember_crust);
                    float low_fissure = (1.0 - smoothstep(1.5, 16.0, max(0.0, inward_h))) * fissure_mask * smoothstep(0.35, 0.82, n1);
                    float ember_w = low_fissure * (0.76 + 0.24 * sin(TIME * 1.8 + n_macro_s * 6.28318)) * (1.0 - wet_mask);
                    vec3 volc_grad = fracture_grad + rope_grad * 0.048 + magma_fissure_grad * clamp(fissure_mask * 1.4, 0.0, 1.0) + fbm_micro_grad * mix(1.12, 0.45, glass_w);
                    float matte_rough = clamp(0.76 + ash_mask * 0.11 + pock * 0.04 - slope_basalt_w * 0.03 + (n2 - 0.5) * 0.05, 0.75, 0.87);
                    float volc_rough = mix(matte_rough, 0.16 + (n_micro - 0.5) * 0.06, glass_w);
                    float volc_spec = mix(0.16, 0.78, glass_w);

                    // 3. Jungle / Moss / Soil: humus-to-moss gradient on flatter slopes + exposed root/slate striations on cliffs + micro-pebble grain
                    float slate_phase = inward_h * 2.1 + n_macro_s * 3.8 + n0_s * 1.4;
                    float slate_rib = 0.5 + 0.5 * sin(slate_phase);
                    float rock_height = 0.50 * n0 + 0.32 * slate_rib + 0.18 * n1;
                    float soil_height = 0.58 * n1 + 0.42 * (1.0 - n0);
                    float slope_bias = smoothstep(0.24, 0.52, slope);
                    float cliff_w = clamp((slope_bias * 1.35 + rock_height * 0.45 - soil_height * 0.45 - 0.30) * 6.0, 0.0, 1.0);

                    float moist_patch = smoothstep(0.22, 0.78, n_macro * 0.55 + n0 * 0.25 + (1.0 - slope) * 0.20);
                    float dirt_patch_field = moist_patch + n1 * 0.16 + (n2 - 0.5) * 0.08 * lod2;
                    float grass_cover = smoothstep(0.32, 0.52, dirt_patch_field);
                    float core_brown_dirt = smoothstep(1.04, 1.16, raw_col.r / max(raw_col.g, 0.01))
                                          * smoothstep(1.12, 1.30, raw_col.r / max(raw_col.b, 0.01))
                                          * (1.0 - smoothstep(0.45, 0.65, slope));
                    float dirt_patch_w = clamp(max(1.0 - grass_cover, core_brown_dirt), 0.0, 1.0) * (1.0 - cliff_w);
                    float grass_turf_w = clamp((1.0 - dirt_patch_w) * (1.0 - cliff_w), 0.0, 1.0);
                    float patch_delta = dirt_patch_field - 0.42;
                    float patch_rim = exp(-(patch_delta * patch_delta) * 165.0) * (1.0 - core_brown_dirt) * (1.0 - cliff_w);
                    vec3 grad_patch = 0.55 * g_macro + 0.25 * g0 + 0.16 * g1 + 0.08 * g2;
                    vec3 patch_rim_grad = -patch_delta * 16.0 * patch_rim * grad_patch;

                    vec3 humus_col = mix(vec3(0.14, 0.09, 0.055), vec3(0.25, 0.16, 0.095), n0 * 0.60 + n1 * 0.40);
                    vec3 moss_col = mix(vec3(0.10, 0.28, 0.10), vec3(0.22, 0.45, 0.15), moist_patch);
                    vec3 humus_moss = mix(humus_col, moss_col, grass_cover) * mix(1.0, 0.72, patch_rim * 0.85);
                    vec3 soil_clod = mix(raw_col, humus_moss, smoothstep(0.44, 0.06, slope) * (1.0 - cliff_w) * 0.82);

                    float root_coord = dot(v_world_pos, wind_dir) * 2.4 + n_macro_s * 4.0 + inward_h * 0.35;
                    float root_sin = sin(root_coord);
                    float root_band = (1.0 - smoothstep(0.0, 0.12, abs(root_sin))) * smoothstep(0.18, 0.55, slope) * (1.0 - smoothstep(0.65, 0.90, slope)) * smoothstep(0.32, 0.74, n0);
                    vec3 root_grad = -(root_sin * cos(root_coord) / sqrt(root_sin * root_sin + 0.01)) * (2.4 * wind_dir + 4.0 * g_macro + 0.35 * radial_up) * root_band;

                    vec3 cliff_slate = mix(vec3(0.23, 0.25, 0.29), vec3(0.45, 0.46, 0.43), slate_rib);
                    cliff_slate = mix(cliff_slate, vec3(0.24, 0.15, 0.09), root_band * 0.85);
                    float pebble = smoothstep(0.56, 0.88, n2 * 0.62 + n3 * 0.38);
                    vec3 emerald_col = mix(soil_clod, cliff_slate, cliff_w) * mix(0.72, 1.12, n_micro * 0.65 + pebble * 0.35);
                    vec3 cliff_grad = cos(slate_phase) * (2.1 * radial_up + 3.8 * g_macro + 1.4 * g0) * 0.032 + root_grad * 0.038;
                    float swale_phase = dot(p_local36, wind_dir) * 1.45 + n_macro_s * 2.2;
                    vec3 grass_macro_med_grad = g_macro * 0.044 + (cos(swale_phase) * (1.45 * wind_dir + 2.2 * g_macro)) * 0.012 + g0 * 0.036;
                    float clod_s = n0_s / sqrt(n0_s * n0_s + 0.018);
                    float rill_s = n_macro_s / sqrt(n_macro_s * n_macro_s + 0.025);
                    vec3 dirt_macro_med_grad = g_macro * 0.072 + rill_s * g_macro * 0.042 + g0 * 0.048 + clod_s * g0 * 0.046;
                    vec3 soil_macro_med_grad = grass_macro_med_grad * grass_turf_w + dirt_macro_med_grad * dirt_patch_w + patch_rim_grad;
                    vec3 soil_fine_grad = mix(fbm_micro_grad * 0.78, fbm_micro_grad * 1.24 + g2 * 0.0045 + g3 * 0.0014, dirt_patch_w);
                    vec3 emerald_grad = mix(soil_macro_med_grad + soil_fine_grad, cliff_grad + fbm_micro_grad * 1.10, cliff_w) + (g2 * 0.0022 + g3 * 0.0008);

                    // 4. Amethyst / Indigo: dark crystalline slate with subtle specular facets + bioluminescent mineral veins
                    float facet_spec = smoothstep(0.42, 0.82, n1 * 0.65 + n2 * 0.35);
                    vec3 am_slate = mix(vec3(0.08, 0.06, 0.16), vec3(0.16, 0.12, 0.28), facet_spec);
                    am_slate = mix(am_slate, vec3(0.11, 0.17, 0.18), smoothstep(0.42, 0.78, n_macro) * (1.0 - slope) * 0.38);

                    float vein_dist = abs(n0_s + n1_s * 0.26);
                    float vein_core = 1.0 - smoothstep(0.0, 0.055, vein_dist);
                    float vein_halo = (1.0 - smoothstep(0.02, 0.16, vein_dist)) * 0.42;
                    float vein_mask = (vein_core + vein_halo) * smoothstep(0.28, 0.74, n_macro);
                    float vein_pulse = 0.80 + 0.20 * sin(TIME * 1.35 + n_macro_s * 5.0 + inward_h * 0.4);
                    vec3 vein_col = mix(vec3(0.56, 0.22, 0.96), vec3(0.34, 0.72, 1.00), vein_core);

                    vec3 am_ground = mix(raw_col * 0.36, am_slate * mix(0.76, 1.08, n_micro), 0.84);
                    am_ground = mix(am_ground, vein_col, vein_mask * 0.22);
                    vec3 am_grad = g0 * 0.048 + g1 * 0.018 + g2 * 0.0042 + g3 * 0.0009;

                    // 5. Full 54-material geological rock, ore, gem, and clay/peat/sand soil refinement
                    float coal_w = rock_w * (1.0 - smoothstep(0.22, 0.28, max_c)) * smoothstep(raw_col.r - 0.01, raw_col.r + 0.025, raw_col.b);
                    float pale_rock_w = rock_w * smoothstep(0.62, 0.74, min_c) * (1.0 - smoothstep(0.12, 0.20, raw_col.r - raw_col.b));
                    float foliation = 0.5 + 0.5 * sin(strata_coord * 3.8 + n0_s * 2.0);
                    float marble_vein = 1.0 - smoothstep(0.0, 0.09, abs(n0_s + n1_s * 0.35));
                    float mineral_fleck = mix(0.80, 1.14, smoothstep(0.28, 0.78, n1 * 0.45 + n2 * 0.40 + n3 * 0.15));
                    vec3 rock_shaded = raw_col * mineral_fleck * mix(0.84, 1.08, strata_band * 0.55 + foliation * 0.45);
                    rock_shaded = mix(rock_shaded, vec3(0.54, 0.52, 0.48), pale_rock_w * marble_vein * 0.32);
                    rock_shaded = mix(rock_shaded, raw_col * mix(0.72, 1.14, n2), coal_w);
                    rock_shaded = mix(rock_shaded, am_slate * 1.18, clamp(u_amethyst_mist, 0.0, 1.0) * 0.72);

                    float ore_vein_mask = smoothstep(0.34, 0.76, n1 * 0.55 + n2 * 0.45);
                    vec3 ore_host = mix(vec3(0.28, 0.27, 0.26), raw_col * 0.62, 0.45) * mix(0.72, 1.08, n0);
                    vec3 ore_col = mix(ore_host, raw_col * (0.94 + 0.26 * n3), ore_vein_mask);
                    vec3 gem_col = raw_col * (0.92 + 0.32 * smoothstep(0.35, 0.85, n2 * 0.6 + n3 * 0.4));

                    float is_clay = non_rock_w * (1.0 - snow_or_ice_w) * (1.0 - water_w)
                        * smoothstep(0.52, 0.66, raw_col.r) * smoothstep(1.35, 1.65, raw_col.r / max(raw_col.g, 0.01)) * smoothstep(0.45, 0.62, sat);

                    vec3 biome_albedo = mesa_col * mesa_w + volc_col * volcanic_w + emerald_col * emerald_w + am_ground * amethyst_w;
                    biome_albedo = mix(biome_albedo, rock_shaded, rock_w * mix(0.72, 0.92, max(pale_rock_w, coal_w)) * (1.0 - amethyst_w * 0.55));
                    biome_albedo = mix(biome_albedo, raw_col * mix(0.76, 1.12, n_micro), is_clay * 0.78);

                    vec3 base_albedo = mix(biome_albedo, ore_col, ore_w);
                    base_albedo = mix(base_albedo, gem_col, gem_crystal_w);
                    base_albedo = mix(base_albedo, raw_col * (1.0 + (n_micro - 0.5) * 0.24), clamp(snow_or_ice_w + water_w, 0.0, 1.0));

                    // Warm-white coral/quartz sand (SoilWhiteSand): multi-octave wind-swept dune ripples + fine quartz grain
                    vec3 cross_wind = normalize(cross(radial_up, wind_dir));
                    float ws_warp = n_macro_s * 2.4 + n0_s * 0.85;
                    float ws_p1 = dot(p_local36, wind_dir) * 5.6 + ws_warp * 1.9 + dot(p_local36, cross_wind) * 0.9;
                    vec3 ws_p1_grad = 5.6 * wind_dir + 0.9 * cross_wind + 1.9 * (2.4 * g_macro + 0.85 * g0);
                    float ws_r1 = sin(ws_p1) + 0.30 * sin(2.0 * ws_p1 - 0.55);
                    vec3 ws_r1_grad = (cos(ws_p1) + 0.60 * cos(2.0 * ws_p1 - 0.55)) * ws_p1_grad;

                    vec3 ws_dir2 = normalize(wind_dir * 0.88 + cross_wind * 0.47);
                    float ws_p2 = dot(p_local18, ws_dir2) * 18.5 - n1_s * 1.6;
                    vec3 ws_p2_grad = (18.5 * ws_dir2 - 1.6 * g1) * lod1;
                    float ws_r2 = sin(ws_p2) * 0.45 * lod1;
                    vec3 ws_r2_grad = cos(ws_p2) * 0.45 * ws_p2_grad;

                    float ws_grain = (n2 - 0.5) * 0.32 * lod2 + (n3 - 0.5) * 0.48 * lod3;
                    float ws_wave = clamp(ws_r1 * 0.055 + ws_r2 * 0.035 + ws_grain * 0.045, -0.09, 0.11);
                    vec3 white_sand_col = vec3(0.95, 0.92, 0.86) * (0.94 + ws_wave);
                    vec3 white_sand_grad = (ws_r1_grad * 0.048 + ws_r2_grad * 0.022 + g2 * 0.008 + g3 * 0.003) * (1.0 - smoothstep(0.32, 0.65, slope));
                    base_albedo = mix(base_albedo, white_sand_col, white_sand_w);

                    if (u_biome_tint_strength > 0.01) {
                        float tint_w = mix(u_biome_tint_strength, u_biome_tint_strength * 0.42, rock_w) * (1.0 - white_sand_w) * (1.0 - snow_or_ice_w) * (1.0 - ore_or_gem_w) * (1.0 - water_w);
                        base_albedo = mix(base_albedo, u_biome_tint, tint_w);
                    }

                    // Alpine-only snow: active strictly when Core COLOR.rgb matches true snow/ice
                    float alpine_w = snow_or_ice_w * smoothstep(0.78, 0.84, raw_col.r) * smoothstep(0.80, 0.86, raw_col.g) * smoothstep(0.83, 0.89, raw_col.b)
                        * smoothstep(u_snow_start_h, u_snow_start_h + 24.0, inward_h) * smoothstep(0.48, 0.74, up_dot + n0_s * 0.07);
                    float tuft = smoothstep(0.24, 0.80, n1 * 0.45 + n2 * 0.35 + n3 * 0.20);
                    base_albedo = mix(base_albedo, mix(vec3(0.80, 0.86, 0.94), vec3(0.92, 0.96, 1.00), tuft), alpine_w * 0.55);

                    // Analytical tangent-plane normal perturbation + band-limited rock-fracture cleavage detail
                    float rock_frac_s1 = (n1_s * lod1) / sqrt((n1_s * lod1) * (n1_s * lod1) + 0.012);
                    float rock_frac_s2 = (n2_s * lod2) / sqrt((n2_s * lod2) * (n2_s * lod2) + 0.018);
                    vec3 rock_frac_grad = (rock_frac_s1 * g1 * 0.028 + rock_frac_s2 * g2 * 0.008) * mix(clamp(cliff_w + mesa_w * 0.8 + volcanic_w * 0.8, 0.0, 1.0), 1.0, rock_w) * mix(1.0, 0.45, amethyst_w);
                    vec3 terrain_grad = mix(mesa_grad * mesa_w + volc_grad * volcanic_w + emerald_grad * emerald_w + am_grad * amethyst_w + rock_frac_grad, white_sand_grad, white_sand_w);
                    vec3 combined_grad = mix(terrain_grad, fbm_micro_grad * 1.15 + g1 * 0.030 + rock_frac_grad * 0.65, ore_w);
                    combined_grad = mix(combined_grad, g1 * 0.055 + g2 * 0.022, gem_crystal_w);
                    combined_grad = mix(combined_grad, fbm_micro_grad * 0.75, clamp(snow_or_ice_w + water_w, 0.0, 1.0));
                    vec3 tang_grad = combined_grad - world_n * dot(combined_grad, world_n);
                    float grad_len = length(tang_grad);
                    if (grad_len > 0.0001) {
                        tang_grad *= (min(grad_len, 0.88) / grad_len);
                    }
                    float bump_atten = (1.0 - alpine_w * 0.65) * mix(1.0, 0.08, water_w) * mix(1.0, 1.0 - wet_mask * 0.55, white_sand_w);
                    vec3 n_world_pert = normalize(world_n - tang_grad * bump_atten);
                    NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

                    // Fine sparkling quartz grain glint on sunlit dry SoilWhiteSand
                    vec3 q_cell = floor(p_local18 * 24.0);
                    vec3 q_hash_vec = fract(sin(vec3(
                        dot(q_cell, vec3(127.1, 311.7, 74.7)),
                        dot(q_cell, vec3(269.5, 183.3, 246.1)),
                        dot(q_cell, vec3(113.5, 271.9, 124.6)))) * 43758.5453);
                    vec3 q_view_dir = normalize(cam_world - v_world_pos);
                    vec3 q_half = normalize(q_view_dir + radial_up);
                    vec3 q_facet = normalize(n_world_pert + (q_hash_vec - 0.5) * 0.42);
                    float q_glint = pow(max(dot(q_facet, q_half), 0.0), 72.0) * step(0.84, q_hash_vec.x);
                    float dist_fade = clamp(max(smoothstep(45.0, 260.0, cam_dist), smoothstep(0.25, 2.5, pixel_footprint)), 0.0, 1.0);
                    float fwidth_n = length(fwidth(NORMAL));
                    float quartz_sparkle = q_glint * white_sand_w * lod2 * (1.0 - wet_mask * 0.78) * smoothstep(0.0, 0.25, up_dot) * (1.0 - dist_fade);

                    vec3 final_albedo = base_albedo * mix(1.0, 0.54, wet_mask);
                    float bio_emit_w = smoothstep(0.10, 0.35, v_bio) * (1.0 - rock_or_gem_w) * (1.0 - snow_or_ice_w) * (1.0 - water_w);
                    vec3 final_emission = mix(raw_col * (0.16 * v_bio) * bio_emit_w, raw_col * (0.04 + 0.28 * v_bio), gem_crystal_w);
                    final_emission += vec3(1.0, 0.28, 0.04) * (ember_w * volcanic_w * 0.55);
                    final_emission += vein_col * (vein_mask * amethyst_w * 0.18 * vein_pulse);
                    final_emission += vec3(1.0, 0.97, 0.90) * (quartz_sparkle * 0.16);

                    if (u_amethyst_mist > 0.01) {
                        float mist_mask = (1.0 - snow_or_ice_w) * (1.0 - water_w);
                        float inward_h_local = inward_h - 2.0;
                        float height_att = exp(-max(0.0, inward_h_local) * 0.22);
                        float crevice_hug = mix(1.0, 0.35, crevice);
                        float drift = 0.65 + 0.35 * sin(n0 * 6.28318 + TIME * 0.45);
                        float mist_w = clamp(u_amethyst_mist * mist_mask * height_att * crevice_hug * smoothstep(0.66, 0.06, slope) * drift, 0.0, 1.0);
                        vec3 mist_col = vec3(0.45, 0.14, 0.78);
                        float mist_scatter = mix(0.10, 0.18, n1);
                        final_albedo = mix(final_albedo, mist_col, mist_w * 0.14);
                        final_emission += mist_col * mist_w * mist_scatter;
                    }

                    float mesa_rough = mix(0.95, 0.84, flat_w * r_ridge);
                    float emerald_rough = mix(mix(0.95, 0.80, dirt_patch_w * 0.85), 0.84, cliff_w) - pebble * 0.03;
                    float am_rough = mix(0.88, 0.38, facet_spec * 0.55);
                    float mat_rough = mesa_rough * mesa_w + mix(0.86, volc_rough, glass_w) * volcanic_w + emerald_rough * emerald_w + am_rough * amethyst_w;
                    float mat_spec = 0.14 * mesa_w + mix(0.14, volc_spec, glass_w) * volcanic_w + mix(mix(0.10, 0.20, dirt_patch_w), 0.22, cliff_w) * emerald_w + mix(0.18, 0.50, facet_spec) * amethyst_w;
                    mat_rough = mix(mat_rough, 0.82, white_sand_w);
                    mat_spec = mix(mat_spec, 0.28, white_sand_w) + quartz_sparkle * 0.62;
                    mat_rough = mix(mat_rough, mix(0.88, 0.44, smoothstep(0.82, 0.92, min_c)), rock_w * max(pale_rock_w * 0.55, coal_w * 0.80) * (1.0 - amethyst_w * 0.65));
                    mat_spec = mix(mat_spec, 0.36, rock_w * max(pale_rock_w * 0.45, coal_w * 0.65) * (1.0 - amethyst_w * 0.65));
                    mat_rough = mix(mat_rough, mix(0.82, 0.32, ore_vein_mask), ore_w);
                    mat_spec = mix(mat_spec, mix(0.18, 0.68, ore_vein_mask), ore_w);
                    mat_rough = mix(mat_rough, 0.12, gem_crystal_w);
                    mat_spec = mix(mat_spec, 0.84, gem_crystal_w);
                    mat_rough = mix(mat_rough, 0.48, snow_or_ice_w);
                    mat_spec = mix(mat_spec, 0.46, snow_or_ice_w);

                    ALBEDO = clamp(final_albedo, 0.0, 1.0);
                    EMISSION = clamp(final_emission, 0.0, 1.0);
                    AO = ao_factor;
                    float base_rough = mix(clamp(mix(mat_rough - (n_micro - 0.5) * 0.04, 0.30, wet_mask * 0.85), 0.06, 0.96), 0.06, water_w);
                    ROUGHNESS = max(base_rough, clamp(fwidth_n * 0.75 + grad_len * 0.22 + dist_fade * 0.35, 0.16, 0.94));
                    METALLIC = 0.32 * ore_vein_mask * ore_w;
                    float base_spec = mix(mix(mat_spec, 0.46, wet_mask * 0.75), 0.78, water_w);
                    SPECULAR = base_spec * mix(1.0, 0.22, dist_fade) * (1.0 - clamp(fwidth_n * 0.50, 0.0, 0.48));
                }
                """
        };
        var mat = new ShaderMaterial { Shader = terrainShader };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        mat.SetShaderParameter("u_water_radius", waterRadius);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
        mat.SetShaderParameter("u_snow_start_h", snowStartH);
        return mat;
    }

    private const string RadialWaterCrossFadeGlsl = """
        const float WATER_CROSS_FADE_HALF_BAND_M = 3.5;
        float eval_cam_tangent_dist(vec3 world_pos, vec3 sphere_center, vec3 cam_pos) {
            vec3 frag_off = world_pos - sphere_center;
            vec3 cam_off = cam_pos - sphere_center;
            float frag_r = length(frag_off);
            float cam_r = length(cam_off);
            return (frag_r > 1e-4 && cam_r > 1e-4)
                ? length((frag_off / frag_r) - (cam_off / cam_r)) * frag_r
                : distance(world_pos, cam_pos);
        }
        """;

    private static ShaderMaterial CreateRadialFluidShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var fluidMat = new ShaderMaterial
        {
            RenderPriority = 1,
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_outer_fade_radius = {{RadialFarShellHoleRadiusMeters.ToString(System.Globalization.CultureInfo.InvariantCulture)}};
                    varying vec3 v_world_pos;
                    varying vec3 v_world_normal;
                    {{RadialGlslNoise}}
                    {{RadialWaterDepthAndAaGlsl}}
                    {{RadialWaterCrossFadeGlsl}}
                    void vertex() {
                        vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        float ripple = sin(wp.x * 3.1 + TIME * 2.4) * cos(wp.z * 2.7 - TIME * 1.9) * 0.025;
                        // Subtle upward depth-bias offset keeps fluid meniscus cleanly above chunk water & shell.
                        VERTEX.y += 0.022 + ripple * clamp(NORMAL.y, 0.0, 1.0);
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        float cam_tangent_dist = eval_cam_tangent_dist(v_world_pos, u_sphere_center, CAMERA_POSITION_WORLD);
                        float fade_lo = max(0.0, u_outer_fade_radius - WATER_CROSS_FADE_HALF_BAND_M);
                        float fade_hi = u_outer_fade_radius + WATER_CROSS_FADE_HALF_BAND_M;
                        if (cam_tangent_dist > fade_hi) discard;
                        float fluid_fade = 1.0 - smoothstep(fade_lo, fade_hi, cam_tangent_dist);
                        vec3 up_dir = normalize(u_sphere_center - v_world_pos);
                        vec2 flow_uv = v_world_pos.xz * 0.85 + vec2(v_world_pos.y * 0.37);
                        float r1 = n3(v_world_pos * 2.2 + vec3(TIME * 0.65, -TIME * 0.40, TIME * 0.52));
                        float r2 = n3(v_world_pos * 4.6 - vec3(TIME * 0.90, TIME * 0.35, -TIME * 0.70));
                        vec3 ripple_n = normalize(vec3((r1 - 0.5) * 0.38, 1.0, (r2 - 0.5) * 0.38));
                        vec3 n_view = normalize(NORMAL + (VIEW_MATRIX * vec4(ripple_n - vec3(0.0, 1.0, 0.0), 0.0)).xyz * 0.32);
                        NORMAL = n_view;
                        float ndv = clamp(dot(n_view, normalize(VIEW)), 0.0, 1.0);
                        float fresnel = pow(1.0 - ndv, 4.0);
                        float c1 = abs(sin((flow_uv.x * 3.4 + r1 * 2.4) + TIME * 1.4));
                        float c2 = abs(cos((flow_uv.y * 3.7 - r2 * 2.2) - TIME * 1.1));
                        float caustic = pow(1.0 - min(c1, c2), 5.0);
                        vec3 sun_dir_view = normalize((VIEW_MATRIX * vec4(up_dir, 0.0)).xyz);
                        vec3 half_v = normalize(sun_dir_view + normalize(VIEW));
                        float sun_glint = pow(max(dot(n_view, half_v), 0.0), 96.0);
                        float cam_dist = length(VERTEX);
                        float depth_diff = cam_dist < 250.0 ? eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 16.0) : 16.0;
                        float edge_fade = smoothstep(0.0, 0.34, depth_diff);
                        vec2 foam_wet = eval_dual_wave_shore_foam(depth_diff, r1, r2, n3(v_world_pos * 5.5 + TIME * 0.3), TIME, 1.35, 1.35);
                        float foam = foam_wet.x;
                        float wet_shore = foam_wet.y;
                        vec3 deep_col = vec3(0.03, 0.24, 0.44);
                        vec3 shallow_col = vec3(0.10, 0.54, 0.76);
                        vec3 refl_col = vec3(0.36, 0.88, 0.98);
                        vec3 base_col = mix(deep_col, shallow_col, clamp(r1 * 0.5 + 0.35, 0.0, 1.0));
                        base_col = mix(base_col, vec3(0.03, 0.16, 0.24), wet_shore * 0.45);
                        vec3 lit_water = mix(base_col, refl_col, fresnel * 0.65) + vec3(0.18, 0.58, 0.66) * caustic * 0.45 * (1.0 - wet_shore * 0.5);
                        float fwidth_n = length(fwidth(NORMAL));
                        float fwidth_p = length(fwidth(v_world_pos));
                        float dist_fade = clamp(max(smoothstep(35.0, 220.0, cam_dist), smoothstep(0.20, 2.0, fwidth_p)), 0.0, 1.0);
                        float glint_atten = mix(1.0, 0.12, dist_fade) * (1.0 - clamp(fwidth_n * 1.2, 0.0, 0.85));
                        ALBEDO = mix(lit_water, vec3(0.90, 0.97, 0.99), foam * 0.80);
                        EMISSION = (vec3(0.04, 0.22, 0.34) + vec3(0.22, 0.72, 0.82) * caustic * 0.38) * (1.0 - foam * 0.5)
                                 + vec3(1.0, 0.90, 0.68) * (sun_glint * 0.95 * glint_atten);
                        ROUGHNESS = max(mix(0.05, 0.42, foam * 0.75), clamp(fwidth_n * 0.6 + dist_fade * 0.35, 0.15, 0.94));
                        METALLIC = 0.08 * (1.0 - foam * 0.75);
                        SPECULAR = mix(0.92, 0.32, foam * 0.65) * mix(1.0, 0.22, dist_fade);
                        ALPHA = clamp(max(mix(0.76, 0.94, fresnel), foam * 0.88), 0.35, 0.94) * edge_fade * fluid_fade;
                    }
                    """
            }
        };
        fluidMat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return fluidMat;
    }

    private ShaderMaterial CreateRadialWaterShellShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var mat = new ShaderMaterial
        {
            RenderPriority = -1,
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0, 0.0, 0.0);
                    uniform vec3 u_player_pos = vec3(0.0, 0.0, 0.0);
                    uniform float u_inner_hole_radius = {{RadialFarShellHoleRadiusMeters.ToString(System.Globalization.CultureInfo.InvariantCulture)}};
                    varying vec3 v_world_pos;
                    varying vec2 v_uv;
                    {{RadialGlslNoise}}
                    {{RadialWaterDepthAndAaGlsl}}
                    {{RadialWaterCrossFadeGlsl}}
                    void vertex() {
                        vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_out = normalize(wp - u_sphere_center);
                        // Subtle outward radial depth-bias offset eliminates Z-fighting with chunk water in the 100.5..107.5m band.
                        VERTEX += radial_out * 0.035;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_uv = UV;
                    }
                    void fragment() {
                        float cam_tangent_dist = eval_cam_tangent_dist(v_world_pos, u_sphere_center, CAMERA_POSITION_WORLD);
                        float fade_lo = max(0.0, u_inner_hole_radius - WATER_CROSS_FADE_HALF_BAND_M);
                        float fade_hi = u_inner_hole_radius + WATER_CROSS_FADE_HALF_BAND_M;
                        if (cam_tangent_dist < fade_lo) discard;
                        float shell_fade = smoothstep(fade_lo, fade_hi, cam_tangent_dist);
                        float view_dist = distance(v_world_pos, u_player_pos);
                        float cam_dist = length(VERTEX);
                        float sub_depth = v_uv.x;
                        if (sub_depth < -0.75) discard;
                        vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                        vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 t1 = normalize(cross(up_ref, radial_up));
                        vec3 t2 = cross(radial_up, t1);
                        vec3 p_wave = v_world_pos * 0.065 + vec3(TIME * 0.18, 0.0, TIME * 0.12);
                        float w0 = cam_dist < 600.0 ? fbm3(p_wave) : n3(p_wave);
                        float wx = cam_dist < 420.0 ? fbm3(p_wave + t1 * 0.25) : w0;
                        float wz = cam_dist < 420.0 ? fbm3(p_wave + t2 * 0.25) : w0;
                        float far_damp = smoothstep(180.0, 1400.0, view_dist);
                        vec3 wave_n = normalize(radial_up + (t1 * (w0 - wx) + t2 * (w0 - wz)) * mix(1.45, 0.25, far_damp));
                        NORMAL = normalize((VIEW_MATRIX * vec4(wave_n, 0.0)).xyz);
                        vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
                        float fres = pow(1.0 - max(dot(wave_n, view_dir), 0.0), 4.0);
                        float fallback_d = max(0.5, sub_depth + 4.0);
                        float depth_diff = cam_dist < 250.0 ? eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, fallback_d) : fallback_d;
                        float shore_dist = min(depth_diff, max(0.0, sub_depth + 0.18));
                        float foam_detail = cam_dist < 280.0 ? fbm3(p_wave * 2.1) : 0.5;
                        vec2 foam_wet = eval_dual_wave_shore_foam(shore_dist, w0, wx, foam_detail, TIME, 1.0, 2.6);
                        float foam = foam_wet.x * mix(1.0, 0.45, far_damp);
                        float wet_shore = foam_wet.y;
                        float fade_span = mix(0.26, 0.70, far_damp);
                        float edge_depth_fade = smoothstep(0.0, fade_span, depth_diff);
                        float radial_edge_fade = smoothstep(-0.32, 0.28, sub_depth + (w0 - 0.5) * 0.22);
                        float shore_alpha_fade = edge_depth_fade * radial_edge_fade;
                        vec3 water_col = mix(COLOR.rgb, vec3(0.52, 0.84, 0.92), fres * 0.65);
                        water_col = mix(water_col, vec3(0.05, 0.20, 0.26), wet_shore * 0.42);
                        water_col = mix(water_col, vec3(0.90, 0.97, 0.99), foam * 0.82);
                        float fwidth_n = length(fwidth(NORMAL));
                        float fwidth_p = length(fwidth(v_world_pos));
                        float dist_fade = clamp(max(smoothstep(90.0, 850.0, view_dist), smoothstep(0.35, 3.5, fwidth_p)), 0.0, 1.0);
                        float base_rough = mix(mix(mix(0.14, 0.04, fres), 0.55, foam * 0.65), 0.58, far_damp);
                        ALBEDO = water_col;
                        ROUGHNESS = max(base_rough, clamp(fwidth_n * 0.6 + dist_fade * 0.35, 0.15, 0.94));
                        METALLIC = 0.08 * (1.0 - foam * 0.75);
                        SPECULAR = mix(0.75, 0.18, max(far_damp, dist_fade)) * (1.0 - foam * 0.55);
                        ALPHA = clamp(max(mix(COLOR.a, 0.92, fres), foam * 0.88), 0.32, 0.94) * shore_alpha_fade * shell_fade;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return mat;
    }

    private ShaderMaterial CreateRadialChunkWaterShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        var mat = new ShaderMaterial
        {
            RenderPriority = 0,
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_sphere_center = vec3(0.0, 0.0, 0.0);
                    uniform float u_outer_fade_radius = {{RadialFarShellHoleRadiusMeters.ToString(System.Globalization.CultureInfo.InvariantCulture)}};
                    varying vec3 v_world_pos;
                    {{RadialGlslNoise}}
                    {{RadialWaterDepthAndAaGlsl}}
                    {{RadialWaterCrossFadeGlsl}}
                    void vertex() {
                        vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wp);
                        // Subtle inward radial depth-bias offset pairs with WaterShell (-0.035m) for 4.7cm Z-buffer separation.
                        VERTEX += radial_up * 0.012;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        float cam_tangent_dist = eval_cam_tangent_dist(v_world_pos, u_sphere_center, CAMERA_POSITION_WORLD);
                        float fade_lo = max(0.0, u_outer_fade_radius - WATER_CROSS_FADE_HALF_BAND_M);
                        float fade_hi = u_outer_fade_radius + WATER_CROSS_FADE_HALF_BAND_M;
                        if (cam_tangent_dist > fade_hi) discard;
                        float chunk_fade = 1.0 - smoothstep(fade_lo, fade_hi, cam_tangent_dist);
                        vec3 radial_up = normalize(u_sphere_center - v_world_pos);
                        vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 t1 = normalize(cross(up_ref, radial_up));
                        vec3 t2 = cross(radial_up, t1);
                        vec3 p_wave = v_world_pos * 0.22 + vec3(TIME * 0.35, 0.0, TIME * 0.24);
                        float w0 = fbm3(p_wave);
                        float wx = fbm3(p_wave + t1 * 0.25);
                        float wz = fbm3(p_wave + t2 * 0.25);
                        vec3 wave_n = normalize(radial_up + (t1 * (w0 - wx) + t2 * (w0 - wz)) * 1.65);
                        NORMAL = normalize((VIEW_MATRIX * vec4(wave_n, 0.0)).xyz);
                        vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
                        float fres = pow(1.0 - max(dot(wave_n, view_dir), 0.0), 4.0);
                        float cam_dist = length(VERTEX);
                        float depth_diff = cam_dist < 250.0 ? eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 16.0) : 16.0;
                        float edge_fade = smoothstep(0.0, 0.34, depth_diff);
                        vec2 foam_wet = eval_dual_wave_shore_foam(depth_diff, w0, wx, fbm3(p_wave * 2.0), TIME, 1.2, 1.6);
                        float foam = foam_wet.x;
                        float wet_shore = foam_wet.y;
                        vec3 base_water = mix(vec3(0.08, 0.42, 0.56), vec3(0.46, 0.80, 0.90), fres * 0.62);
                        base_water = mix(base_water, vec3(0.04, 0.18, 0.25), wet_shore * 0.42);
                        base_water = mix(base_water, vec3(0.90, 0.97, 0.99), foam * 0.80);
                        float fwidth_n = length(fwidth(NORMAL));
                        float fwidth_p = length(fwidth(v_world_pos));
                        float dist_fade = clamp(max(smoothstep(45.0, 260.0, cam_dist), smoothstep(0.25, 2.5, fwidth_p)), 0.0, 1.0);
                        ALBEDO = base_water;
                        ROUGHNESS = max(mix(mix(0.12, 0.04, fres), 0.52, foam * 0.65), clamp(fwidth_n * 0.6 + dist_fade * 0.35, 0.15, 0.94));
                        METALLIC = 0.06 * (1.0 - foam * 0.75);
                        SPECULAR = mix(0.90, 0.22, dist_fade) * (1.0 - foam * 0.55);
                        ALPHA = clamp(max(mix(0.72, 0.92, fres), foam * 0.88), 0.35, 0.94) * edge_fade * chunk_fade;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        return mat;
    }

    private static ShaderMaterial CreateRadialDragonSunPhotosphereShaderMaterial(float seedPhaseRad)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode unshaded, depth_draw_opaque, cull_back, fog_disabled;
                    uniform float u_sun_time_sec = 0.0;
                    uniform float u_sun_pulse = 0.5;
                    uniform float u_sun_seed_phase = 0.0;
                    uniform float u_sunspot_drift = 0.0;
                    uniform float u_player_proximity = 0.0;
                    uniform float u_flare_activity = 0.5;
                    varying vec3 v_local_dir;
                    {{RadialGlslNoise}}
                    void vertex() {
                        v_local_dir = normalize(VERTEX);
                    }
                    vec3 rotate_solar_y(vec3 p, float ang) {
                        float c = cos(ang);
                        float s = sin(ang);
                        return vec3(p.x * c - p.z * s, p.y, p.x * s + p.z * c);
                    }
                    float sun_swirl(vec3 p, float t) {
                        vec3 q = p * 4.6 + vec3(sin(p.y * 3.1 + t * 0.24), cos(p.z * 3.1 - t * 0.19), sin(p.x * 3.1 + t * 0.21));
                        float f1 = sin(q.x * 2.3 + cos(q.y * 2.7 + t * 0.34)) * cos(q.z * 2.5 - sin(q.x * 1.9 - t * 0.27));
                        vec3 q2 = p * 9.8 + vec3(f1 * 1.35, -f1 * 1.05, f1 * 0.90);
                        float f2 = sin(q2.y * 3.2 + cos(q2.z * 2.8 - t * 0.40)) * cos(q2.x * 3.4 + t * 0.29);
                        return clamp(0.5 + 0.32 * f1 + 0.22 * f2, 0.0, 1.0);
                    }
                    float eval_sunspot_cluster(vec3 d_rot, float t, float seed_p, float gran_warp) {
                        vec3 d_w = normalize(d_rot + vec3(gran_warp - 0.5, (gran_warp - 0.5) * 0.55, 0.5 - gran_warp) * 0.16);
                        float belt_mask = smoothstep(0.84, 0.18, abs(d_w.y));
                        float max_spot = 0.0;
                        // 6 differentially drifting solar active sunspot centers
                        for (int i = 0; i < 6; i++) {
                            float fi = float(i);
                            float lon = seed_p * (1.1 + 0.37 * fi) + fi * 1.0471975 + t * (0.045 + 0.022 * sin(fi * 2.13));
                            float lat = 0.42 * sin(fi * 1.87 + seed_p * 0.7 + t * 0.018 * (1.0 + 0.25 * fi));
                            float clat = sqrt(max(0.05, 1.0 - lat * lat));
                            vec3 s_center = normalize(vec3(cos(lon) * clat, lat, sin(lon) * clat));
                            float ang_dot = dot(d_w, s_center);
                            float spot_thresh = mix(0.955, 0.978, fract(fi * 0.618034));
                            float spot_s = smoothstep(spot_thresh, min(0.999, spot_thresh + 0.032), ang_dot);
                            max_spot = max(max_spot, spot_s);
                        }
                        // Secondary migrating micro-pores driven by 3D convective noise
                        float pore_noise = fbm3(d_w * 5.4 + vec3(t * 0.05, -t * 0.03, t * 0.04));
                        float pores = smoothstep(0.68, 0.86, pore_noise) * belt_mask * 0.68;
                        return clamp(max(max_spot, pores), 0.0, 1.0);
                    }
                    void fragment() {
                        float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                        vec3 d = normalize(v_local_dir);
                        // Differential solar rotation: equatorial belt spins faster than high latitudes
                        float diff_rot = u_sunspot_drift * (0.95 + 0.36 * (1.0 - d.y * d.y)) + u_sun_seed_phase;
                        vec3 d_rot = rotate_solar_y(d, diff_rot);
                        float t = u_sun_time_sec;

                        float filament = sun_swirl(d_rot, t);
                        float detail = sun_swirl(d_rot * 1.95 + vec3(0.4, -0.7, 0.2), t * 1.25);
                        float fine_gran = n3(d_rot * 14.0 + vec3(t * 0.16));
                        float fire_field = clamp(filament * 0.56 + detail * 0.28 + fine_gran * 0.16, 0.0, 1.0);
                        float ridge = pow(1.0 - abs(filament * 2.0 - 1.0), 2.1);

                        float spot_val = eval_sunspot_cluster(d_rot, t, u_sun_seed_phase, fine_gran);
                        float umbra = smoothstep(0.72, 0.90, spot_val);
                        float penumbra_fibril = 0.72 + 0.28 * sin(fine_gran * 18.0 + detail * 9.0 + t * 0.8);
                        float penumbra = smoothstep(0.44, 0.74, spot_val) * (1.0 - umbra) * penumbra_fibril;
                        float facula = smoothstep(0.28, 0.46, spot_val) * (1.0 - smoothstep(0.46, 0.64, spot_val));

                        vec3 base_col = mix(vec3(0.78, 0.28, 0.04), vec3(0.98, 0.60, 0.12), fire_field);
                        base_col = mix(base_col, vec3(1.00, 0.84, 0.36), ridge * 0.68 + smoothstep(0.45, 0.95, ndv) * 0.24);
                        // Facular flare roots brighten around spot rims, scaled by DragonSunLighting pulse & proximity
                        float facula_boost = (0.45 + 0.40 * u_sun_pulse + 0.35 * u_player_proximity) * clamp(u_flare_activity, 0.3, 1.4);
                        base_col += vec3(1.00, 0.93, 0.62) * (facula * 0.55 * facula_boost);
                        // Warm burnt-amber penumbra & deep obsidian-ember umbra
                        base_col = mix(base_col, vec3(0.56, 0.16, 0.03), penumbra * 0.82);
                        base_col = mix(base_col, vec3(0.11, 0.025, 0.008), umbra * 0.94);

                        float intensity = mix(0.86, 1.28 + 0.22 * u_player_proximity, clamp(fire_field * 0.55 + ridge * 0.45, 0.0, 1.0));
                        intensity *= mix(1.0, 0.24, umbra * 0.90) * mix(1.0, 0.68, penumbra * 0.65);
                        float limb = mix(0.82, 1.04, smoothstep(0.0, 0.52, ndv));
                        ALBEDO = base_col * intensity * limb;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sun_seed_phase", seedPhaseRad);
        return mat;
    }

    private static ShaderMaterial CreateRadialDragonSunSolarFlareShaderMaterial(float sunCoreRadius)
    {
        var mat = new ShaderMaterial
        {
            RenderPriority = 2,
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_add, depth_draw_never, cull_disabled, unshaded, fog_disabled;
                    uniform float u_sun_time_sec = 0.0;
                    uniform float u_sun_pulse = 0.5;
                    uniform float u_sun_seed_phase = 0.0;
                    uniform float u_player_proximity = 0.0;
                    uniform float u_flare_reach = 1.0;
                    uniform float u_flare_activity = 0.5;
                    uniform float u_sun_core_radius = 1000.0;
                    varying vec4 v_flare_data;
                    varying vec2 v_uv;
                    varying float v_cycle;
                    varying vec3 v_world_pos;
                    {{RadialGlslNoise}}
                    void vertex() {
                        v_flare_data = COLOR;
                        v_uv = UV;
                        float loop_seed = COLOR.r;
                        float speed_norm = COLOR.g;
                        float elev_norm = COLOR.b;
                        float is_detached = COLOR.a;
                        float t = u_sun_time_sec;
                        float cycle = fract(t * (0.09 + 0.13 * speed_norm) + loop_seed + u_sun_seed_phase * 0.1591549);
                        v_cycle = cycle;

                        vec3 radial_out = length(NORMAL) > 1e-4 ? normalize(NORMAL) : normalize(VERTEX);
                        vec3 tangent_ref = abs(radial_out.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tan_a = normalize(cross(tangent_ref, radial_out));
                        vec3 tan_b = normalize(cross(radial_out, tan_a));

                        float arc_sin = sin(UV.x * 3.14159265);
                        float reach = max(0.35, u_flare_reach) * (0.85 + 0.35 * u_sun_pulse);
                        float radius_unit = max(1.0, u_sun_core_radius) * 0.36;

                        if (is_detached < 0.5) {
                            // Looping prominence arc: surges outward, warps laterally, and pinches at peak eruption
                            float surge = sin(cycle * 3.14159265);
                            float pinch = smoothstep(0.58, 0.95, cycle);
                            float outward_disp = arc_sin * (0.14 + 0.52 * surge + 0.28 * pinch) * (0.65 + 0.65 * elev_norm) * reach * radius_unit;
                            float sway_a = sin(t * 1.45 + loop_seed * 25.13 + UV.x * 4.5) * arc_sin * (0.09 + 0.12 * u_player_proximity) * radius_unit;
                            float sway_b = cos(t * 1.18 + loop_seed * 18.85 + UV.x * 3.8) * arc_sin * (0.08 + 0.10 * u_player_proximity) * radius_unit;
                            VERTEX += radial_out * outward_disp + tan_a * sway_a + tan_b * sway_b;
                        } else {
                            // Detached luminous wisps: pinch off the prominence apex and drift outward across the hollow sky
                            float drift_t = fract(cycle + 0.32);
                            float radial_drift = (0.18 + drift_t * (0.95 + 0.85 * elev_norm)) * reach * radius_unit;
                            float curl_ang = drift_t * 3.8 + loop_seed * 19.0 + UV.x * 3.2;
                            float curl_amp = (0.08 + 0.24 * drift_t) * (1.0 + 0.6 * u_player_proximity) * radius_unit;
                            VERTEX += radial_out * radial_drift + (tan_a * cos(curl_ang) + tan_b * sin(curl_ang)) * curl_amp;
                        }
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        float loop_seed = v_flare_data.r;
                        float is_detached = v_flare_data.a;
                        float ribbon_dist = abs(v_uv.y - 0.5) * 2.0;
                        float cross_falloff = pow(clamp(1.0 - ribbon_dist, 0.0, 1.0), 1.85);
                        if (cross_falloff <= 0.004) discard;

                        float t = u_sun_time_sec;
                        float flow_u = v_uv.x * 5.2 - t * (1.15 + 0.45 * v_flare_data.g) + loop_seed * 11.0;
                        float f_a = n3(vec3(flow_u, v_uv.y * 3.4, t * 0.45 + loop_seed * 7.0));
                        float f_b = n3(vec3(flow_u * 2.1 - t * 0.6, v_uv.y * 6.5, loop_seed * 13.0));
                        float filament = clamp(f_a * 0.62 + f_b * 0.38, 0.0, 1.0);

                        float cycle_env = is_detached < 0.5
                            ? mix(0.32, 1.0, sin(v_cycle * 3.14159265))
                            : smoothstep(0.02, 0.16, fract(v_cycle + 0.32)) * (1.0 - smoothstep(0.48, 0.98, fract(v_cycle + 0.32)));

                        float end_fade = is_detached < 0.5
                            ? smoothstep(0.0, 0.12, v_uv.x) * smoothstep(1.0, 0.88, v_uv.x)
                            : smoothstep(0.0, 0.22, v_uv.x) * smoothstep(1.0, 0.64, v_uv.x);

                        float wisp_breakup = is_detached < 0.5
                            ? smoothstep(0.22, 0.78, filament)
                            : smoothstep(0.36, 0.88, filament * 0.75 + cross_falloff * 0.25);

                        float cam_dist = length(VERTEX);
                        float near_fade = smoothstep(u_sun_core_radius * 0.06, u_sun_core_radius * 0.26, cam_dist);
                        float proximity_glow = 1.0 + u_player_proximity * 0.95;
                        float activity = clamp(u_flare_activity, 0.35, 1.5) * (0.85 + 0.30 * u_sun_pulse);

                        vec3 gold_core = vec3(1.00, 0.92, 0.56);
                        vec3 amber_fire = vec3(1.00, 0.42, 0.08);
                        vec3 crimson_rim = vec3(0.86, 0.14, 0.04);
                        vec3 aether_tip = vec3(0.26, 0.86, 0.98);

                        vec3 col = mix(crimson_rim, amber_fire, clamp(filament * 1.1, 0.0, 1.0));
                        col = mix(col, gold_core, pow(cross_falloff, 1.4) * (0.45 + 0.55 * filament));
                        if (is_detached >= 0.5) {
                            col = mix(col, aether_tip, smoothstep(0.35, 0.95, v_uv.x) * (0.28 + 0.36 * u_player_proximity));
                        }

                        float alpha = clamp(cross_falloff * end_fade * wisp_breakup * cycle_env * (0.58 + 0.34 * u_player_proximity) * near_fade, 0.0, 0.88);
                        ALBEDO = col * (1.25 * activity * proximity_glow);
                        ALPHA = alpha;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sun_core_radius", sunCoreRadius);
        return mat;
    }

    private static ShaderMaterial CreateRadialLowlandMistBlanketShaderMaterial(in HollowSphereConfig config)
    {
        SVector3 sc = config.SphereCenter;
        float waterRadius = config.InnerRadius + 0.35f;
        bool isLargeScale = config.InnerRadius >= 1500.0f;
        float farOccludeStart = isLargeScale ? 48.0f : 24.0f;
        float farOccludeFull = isLargeScale ? 185.0f : 88.0f;
        float clearInner = isLargeScale ? 16.0f : 10.0f;
        float clearOuter = isLargeScale ? 58.0f : 34.0f;
        var mat = new ShaderMaterial
        {
            RenderPriority = 2,
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform vec3 u_player_pos = vec3(0.0);
                    uniform float u_water_radius = 5000.35;
                    uniform float u_inner_radius = 5000.0;
                    uniform float u_sun_pulse = 0.5;
                    uniform float u_mist_time_sec = 0.0;
                    uniform float u_approach_clear_inner = 16.0;
                    uniform float u_approach_clear_outer = 58.0;
                    uniform float u_far_occlude_start = 48.0;
                    uniform float u_far_occlude_full = 185.0;
                    uniform vec4 u_shockwave_ring0 = vec4(0.0, 0.0, 0.0, -1.0);
                    uniform vec4 u_shockwave_ring1 = vec4(0.0, 0.0, 0.0, -1.0);
                    uniform vec4 u_shockwave_ring2 = vec4(0.0, 0.0, 0.0, -1.0);
                    uniform vec4 u_shockwave_ring3 = vec4(0.0, 0.0, 0.0, -1.0);
                    uniform vec4 u_shockwave_meta0 = vec4(0.0);
                    uniform vec4 u_shockwave_meta1 = vec4(0.0);
                    uniform vec4 u_shockwave_meta2 = vec4(0.0);
                    uniform vec4 u_shockwave_meta3 = vec4(0.0);
                    varying vec3 v_world_pos;
                    varying vec4 v_mist_color;
                    varying vec2 v_uv;
                    varying float v_shock_lift;
                    {{RadialGlslNoise}}
                    {{RadialWaterDepthAndAaGlsl}}
                    vec2 eval_mist_shockwave_ring(vec3 wp, vec4 ring, vec4 meta) {
                        if (ring.w <= 0.0 || meta.x <= 0.001) return vec2(0.0);
                        float d = distance(wp, ring.xyz);
                        float r_cur = ring.w;
                        float band_w = max(2.8, meta.y);
                        float strength = meta.x;
                        float delta = (d - r_cur) / band_w;
                        float wave_band = exp(-(delta * delta));
                        float wake = (1.0 - smoothstep(max(0.0, r_cur - band_w * 0.45), r_cur + band_w * 0.35, d)) * smoothstep(0.0, 3.5, r_cur);
                        float wake_decay = exp(-max(0.0, r_cur - d) * 0.028);
                        float clear_w = clamp((wake * wake_decay * 0.88 + wave_band * 0.94) * strength, 0.0, 0.96);
                        return vec2(clear_w, wave_band * strength);
                    }
                    void vertex() {
                        vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wp);
                        float t = u_mist_time_sec;
                        float swell = sin(wp.x * 0.036 + t * 0.48) * cos(wp.z * 0.031 - t * 0.39) * 0.65
                                    + sin((wp.y + wp.x) * 0.055 + t * 0.32) * 0.35;
                        vec2 r0 = eval_mist_shockwave_ring(wp, u_shockwave_ring0, u_shockwave_meta0);
                        vec2 r1 = eval_mist_shockwave_ring(wp, u_shockwave_ring1, u_shockwave_meta1);
                        vec2 r2 = eval_mist_shockwave_ring(wp, u_shockwave_ring2, u_shockwave_meta2);
                        vec2 r3 = eval_mist_shockwave_ring(wp, u_shockwave_ring3, u_shockwave_meta3);
                        float crest_lift = clamp(r0.y + r1.y + r2.y + r3.y, 0.0, 1.25);
                        VERTEX += radial_up * (swell + crest_lift * 1.85);
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_mist_color = COLOR;
                        v_uv = UV;
                        v_shock_lift = crest_lift;
                    }
                    void fragment() {
                        float swamp_density = v_mist_color.a;
                        if (swamp_density <= 0.01) discard;

                        float t = u_mist_time_sec;
                        vec3 wind = vec3(t * 0.032, t * 0.012, -t * 0.025);
                        float f1 = fbm3(v_world_pos * 0.018 + wind);
                        float f2 = fbm3(v_world_pos * 0.048 - wind * 1.45 + vec3(f1 * 1.45));
                        float f3 = n3(v_world_pos * 0.125 + wind * 2.1 - vec3(f2 * 0.85));
                        float f4 = n3(v_world_pos * 0.28 - wind * 2.7 + vec3(f3 * 0.6));
                        float mist_fbm = clamp(f1 * 0.44 + f2 * 0.30 + f3 * 0.16 + f4 * 0.10, 0.0, 1.0);

                        float view_dist = distance(v_world_pos, u_player_pos);
                        float cam_dist = length(VERTEX);
                        float distant_dense = smoothstep(u_far_occlude_start, u_far_occlude_full, view_dist);
                        float approach_clear = smoothstep(
                            u_approach_clear_inner,
                            u_approach_clear_outer,
                            view_dist + (mist_fbm - 0.5) * 16.0);

                        vec2 s0 = eval_mist_shockwave_ring(v_world_pos, u_shockwave_ring0, u_shockwave_meta0);
                        vec2 s1 = eval_mist_shockwave_ring(v_world_pos, u_shockwave_ring1, u_shockwave_meta1);
                        vec2 s2 = eval_mist_shockwave_ring(v_world_pos, u_shockwave_ring2, u_shockwave_meta2);
                        vec2 s3 = eval_mist_shockwave_ring(v_world_pos, u_shockwave_ring3, u_shockwave_meta3);
                        float shock_clear = clamp(max(max(s0.x, s1.x), max(s2.x, s3.x)), 0.0, 0.96);
                        float shock_crest = clamp(max(v_shock_lift, s0.y + s1.y + s2.y + s3.y), 0.0, 1.25);

                        float depth_diff = cam_dist < 250.0
                            ? eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 48.0)
                            : 48.0;
                        float terrain_soft = smoothstep(0.0, 3.8, depth_diff);

                        float layer_weight = mix(1.0, 0.64, v_uv.y);
                        float billow = smoothstep(0.18, 0.78, mist_fbm + distant_dense * 0.24 - shock_clear * 0.48);
                        float base_opacity = mix(0.42, 0.93, distant_dense) * swamp_density * layer_weight * billow;
                        float final_alpha = clamp(base_opacity * approach_clear * (1.0 - shock_clear) * terrain_soft, 0.0, 0.94);
                        if (final_alpha <= 0.004) discard;

                        vec3 sun_scatter = vec3(0.94, 0.89, 0.74) * (0.76 + 0.24 * u_sun_pulse);
                        vec3 mist_base = mix(v_mist_color.rgb, sun_scatter, clamp(0.28 + mist_fbm * 0.42 + v_uv.y * 0.24, 0.0, 0.86));
                        // Distant terrain-obscuring mist picks up rich humid valley aerial depth
                        mist_base = mix(mist_base, vec3(0.62, 0.78, 0.76), distant_dense * 0.34);
                        // Outward shockwave ring wavefront adds bright parted-vapour highlights
                        mist_base += vec3(0.84, 0.96, 1.00) * (shock_crest * 0.32 * (1.0 - shock_clear * 0.5));

                        ALBEDO = clamp(mist_base, 0.0, 1.0);
                        ALPHA = final_alpha;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", new GVector3(sc.X, sc.Y, sc.Z));
        mat.SetShaderParameter("u_water_radius", waterRadius);
        mat.SetShaderParameter("u_inner_radius", config.InnerRadius);
        mat.SetShaderParameter("u_approach_clear_inner", clearInner);
        mat.SetShaderParameter("u_approach_clear_outer", clearOuter);
        mat.SetShaderParameter("u_far_occlude_start", farOccludeStart);
        mat.SetShaderParameter("u_far_occlude_full", farOccludeFull);
        return mat;
    }
}
