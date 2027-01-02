shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - AAA Subterranean & Surface Translucent Fluid & Magma Voxel Shader
// Simulates subterranean/ocean water (MaterialId.LiquidWater) and molten magma (MaterialId.LiquidMagma)
// Features:
// - Physical RGB Beer-Lambert exponential depth absorption & volumetric in-scattering
// - Edge-guarded screen-space refraction with foreground occlusion rejection
// - Analytical Fourier/wave caustics Light-Glyphs + dual-layer Voronoi caustics projected onto submerged beds
// - Volumetric underwater light shafts when looking through shallow/clear water
// - Shoreline meniscus contact darkening & wet-rock capillary sheen along shallow solid intersections
// - Flow-aligned dual-octave capillary normal ripples & non-orthogonal wave trains
// - Schlick Fresnel sky/cloud/sun-glitter reflections & crisp cellular shoreline/crest foam
// - Viscous convective molten magma with drifting cooling basalt crust plates and incandescent blackbody core
// - GPU Z-Level Slicing and Bayer-dithered roof/front-wall cutaway

// --- Textures for Depth & Screen Refraction ---
uniform sampler2D depth_texture : hint_depth_texture, filter_linear_mipmap;
uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

// --- Water Parameters ---
uniform vec4 water_deep_color : source_color = vec4(0.04, 0.22, 0.36, 0.94);
uniform vec4 water_shallow_color : source_color = vec4(0.10, 0.42, 0.58, 0.72);
// Fresnel sky reflection (Core SurfaceLookSettings slider 694); the sky colours come from the environment sky.
uniform float u_sky_reflection_strength : hint_range(0.0, 2.0) = 1.0;
uniform vec4 u_sky_top_color : source_color = vec4(0.20, 0.42, 0.80, 1.0);
uniform vec4 u_sky_horizon_color : source_color = vec4(0.58, 0.73, 0.92, 1.0);
uniform float u_sky_visibility : hint_range(0.0, 1.0) = 1.0; // open-sky share at the eye (0 underground)
uniform float depth_absorption_distance : hint_range(0.5, 20.0) = 2.6;
uniform float refraction_strength : hint_range(0.0, 0.1) = 0.025;
uniform float wave_speed : hint_range(0.1, 5.0) = 1.2;
uniform float wave_amplitude : hint_range(0.005, 0.15) = 0.035;
uniform float wave_frequency : hint_range(0.5, 10.0) = 3.5;

// --- Weather-Coupled Spectral Ocean Waves (Core SpectralOceanField parity) ---
uniform float u_sim_time = 0.0;
uniform vec4 u_coprime_phases = vec4(0.0); // x=torch(44s), y=campfire(37s), z=waterfall(53s), w=cavern(47s)
uniform float u_sea_level_y = 56.0;
uniform vec2 u_wind_dir = vec2(1.0, 0.0);
uniform float u_ocean_swell_amp : hint_range(0.0, 14.0) = 0.35;
uniform float u_ocean_steepness : hint_range(0.0, 0.90) = 0.40;
uniform float u_ocean_rogue_amp : hint_range(0.0, 24.0) = 0.0;

// --- Volumetric Cloud Shadows on Ocean Waves ---
uniform vec3 u_cloud_wind_offset = vec3(0.0);
uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.4;
uniform float u_cloud_altitude = 108.0;
uniform float u_cloud_thickness = 38.0;
uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);

// --- Magma Parameters ---
uniform vec4 magma_core_color : source_color = vec4(1.0, 0.45, 0.08, 1.0);
uniform vec4 magma_crust_color : source_color = vec4(0.18, 0.08, 0.06, 1.0);
uniform float magma_flow_speed : hint_range(0.01, 1.0) = 0.15;
uniform float magma_emission_boost : hint_range(1.0, 5.0) = 2.8;

// --- Z-Level Slicing & Cutaway ---
uniform float u_slice_y = 256.0;
uniform vec3 u_focus_pos = vec3(0.0, -1000.0, 0.0);
uniform float u_focus_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_focus_radius = 12.0;
uniform float u_focus_height = 10.0;
uniform vec3 u_camera_pos = vec3(0.0, 0.0, 0.0);

varying vec3 v_world_position;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;
varying vec3 v_wave_normal;
varying float v_wave_foam;
varying float v_wave_sss;
varying float v_jacobian_det;

#include "res://Shaders/ocean_waves.gdshaderinc"
#include "res://Shaders/cloud_field.gdshaderinc"
#include "res://Shaders/bump_lod.gdshaderinc"

// Multi-directional trochoidal Gerstner interference (with Q pinching & 2x2 analytical Jacobian determinant)
vec3 eval_trochoidal_gerstner_interference(
    vec2 wp,
    vec2 flow_dir,
    float t,
    float amp_base,
    float freq_base,
    out vec3 out_n,
    out float out_j_det
) {
    const float angs[4] = float[4](0.0, 0.54, -0.71, 1.18);
    const float wl_s[4] = float[4](1.00, 0.62, 0.41, 0.27);
    const float amp_s[4] = float[4](0.42, 0.28, 0.18, 0.12);
    float base_ang = atan(flow_dir.y, flow_dir.x);

    vec3 disp = vec3(0.0);
    vec3 tx = vec3(1.0, 0.0, 0.0);
    vec3 tz = vec3(0.0, 0.0, 1.0);
    float jxx = 1.0;
    float jzz = 1.0;
    float jxz = 0.0;

    for (int i = 0; i < 4; i++) {
        float ang = base_ang + angs[i];
        vec2 d = vec2(cos(ang), sin(ang));
        float k = freq_base / wl_s[i];
        float a = amp_base * amp_s[i];
        float omega = sqrt(9.80665 * k);
        float q = clamp(0.46 / max(0.0001, k * a * 4.0), 0.0, 0.88 / max(0.0001, k * a * 4.0));
        float qa = q * a;

        float ph = k * dot(d, wp) - omega * t + float(i) * 1.17;
        float cp = cos(ph);
        float sp = sin(ph);

        disp.x += qa * d.x * cp;
        disp.y += a * sp;
        disp.z += qa * d.y * cp;

        float ak = a * k;
        float qak = qa * k;
        tx += vec3(-d.x * d.x * qak * sp, d.x * ak * cp, -d.x * d.y * qak * sp);
        tz += vec3(-d.x * d.y * qak * sp, d.y * ak * cp, -d.y * d.y * qak * sp);

        jxx -= d.x * d.x * qak * sp;
        jzz -= d.y * d.y * qak * sp;
        jxz -= d.x * d.y * qak * sp;
    }

    vec3 n = normalize(cross(tz, tx));
    if (n.y < 0.0) n = -n;
    out_n = n;
    out_j_det = jxx * jzz - jxz * jxz;
    return disp;
}

// 4x4 Ordered Bayer Matrix for screen-door cutaway
float bayer4x4(vec2 screen_pos) {
    int x = int(mod(screen_pos.x, 4.0));
    int y = int(mod(screen_pos.y, 4.0));
    int idx = y * 4 + x;
    const float bayer_table[16] = float[16](
        0.0/16.0,  8.0/16.0,  2.0/16.0, 10.0/16.0,
        12.0/16.0, 4.0/16.0, 14.0/16.0,  6.0/16.0,
        3.0/16.0, 11.0/16.0,  1.0/16.0,  9.0/16.0,
        15.0/16.0, 7.0/16.0, 13.0/16.0,  5.0/16.0
    );
    return bayer_table[idx];
}

// Dave Hoskins hash12, hash22, smooth 2D noise, and Worley/Voronoi caustic interference
float fluid_hash2D(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

vec2 fluid_hash2D_vec2(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xx + p3.yz) * p3.zy);
}

float fluid_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(fluid_hash2D(i), fluid_hash2D(i + vec2(1.0, 0.0)), u.x),
               mix(fluid_hash2D(i + vec2(0.0, 1.0)), fluid_hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Returns crisp luminous Voronoi cell-edge caustic intensity [0..1]
float fluid_voronoi_edge(vec2 p, float phase) {
    vec2 n = floor(p);
    vec2 f = fract(p);
    float d1 = 8.0;
    float d2 = 8.0;
    for (int j = -1; j <= 1; j++) {
        for (int i = -1; i <= 1; i++) {
            vec2 g = vec2(float(i), float(j));
            vec2 rnd = fluid_hash2D_vec2(n + g);
            vec2 o = 0.5 + 0.42 * sin(phase + 6.2831853 * rnd);
            vec2 r = g + o - f;
            float d = dot(r, r);
            if (d < d1) {
                d2 = d1;
                d1 = d;
            } else if (d < d2) {
                d2 = d;
            }
        }
    }
    float edge_dist = sqrt(d2) - sqrt(d1);
    return pow(clamp(1.0 - edge_dist * 2.35, 0.0, 1.0), 2.5);
}

// Analytical 4-mode Fourier wave-focusing caustics Light-Glyph with prismatic dispersion (zero texture reads).
// Models wave-crest optical lensing projected onto submerged floors, modulated by depth and sun angle.
vec3 eval_fourier_caustic_light_glyph(
    vec2 pos_xz,
    vec2 flow_dir,
    float t,
    float water_depth,
    float sun_y,
    vec2 disp_dir
) {
    vec2 f_dir = dot(flow_dir, flow_dir) > 1e-5 ? normalize(flow_dir) : vec2(0.8944, 0.4472);
    vec2 f_perp = vec2(-f_dir.y, f_dir.x);

    // 4 non-orthogonal wave directions to prevent grid repetition
    vec2 d0 = f_dir;
    vec2 d1 = normalize(f_dir * 0.783 + f_perp * 0.622);
    vec2 d2 = normalize(f_dir * -0.629 + f_perp * 0.777);
    vec2 d3 = normalize(f_dir * 0.149 - f_perp * 0.989);

    float ph0 = dot(pos_xz, d0) * 1.92 - t * 1.55;
    float ph1 = dot(pos_xz, d1) * 2.68 - t * 1.21 + 1.13;
    float ph2 = dot(pos_xz, d2) * 3.84 + t * 1.73 + 2.41;
    float ph3 = dot(pos_xz, d3) * 5.17 - t * 1.38 + 0.71;

    // Chromatic dispersion shift proportional to shallow depth & refracted sun angle
    float sun_cos = clamp(sun_y, 0.05, 1.0);
    float disp_amt = (0.045 + min(water_depth, 4.0) * 0.022) * (1.25 - 0.55 * sun_cos);
    vec3 disp_off = vec3(-disp_amt, 0.0, disp_amt) * (0.65 + 0.35 * abs(dot(d0, disp_dir)));

    // Depth-dependent optical focal sharpness: sharpest in 0.25..2.2m shallows, softer in deeper beds
    float depth_soft = smoothstep(0.45, 5.8, water_depth);
    float sun_focus = smoothstep(0.05, 0.48, sun_cos);
    float focus_exp = mix(3.9, 2.15, depth_soft) * mix(0.75, 1.05, sun_focus);

    // Analytical wave curvature (lens convergence) + counter-propagating interference web per RGB channel
    vec3 lens_sum = 0.31 * cos(ph0 + disp_off)
                  + 0.27 * cos(ph1 + disp_off * 0.92)
                  + 0.23 * cos(ph2 - disp_off * 0.84)
                  + 0.19 * cos(ph3 + disp_off * 0.76);
    vec3 web_cross = abs(sin(ph0 + disp_off) * cos(ph1 + disp_off * 0.9) - cos(ph2 - disp_off * 0.8) * sin(ph3));
    vec3 ridge = pow(clamp(1.0 - web_cross * 0.92, vec3(0.0), vec3(1.0)), vec3(focus_exp));
    vec3 lens_peak = pow(clamp(lens_sum * 0.56 + 0.52, vec3(0.0), vec3(1.0)), vec3(focus_exp * 0.92));

    float focal_gain = smoothstep(0.02, 0.16, water_depth) * mix(1.22, 0.45, depth_soft);
    return clamp((ridge * 0.72 + lens_peak * 0.54) * focal_gain, vec3(0.0), vec3(1.5));
}

// Lightweight 5-step volumetric underwater light shafts projected along refracted sunbeams in shallow/clear water
vec3 eval_underwater_light_shafts(
    vec3 surf_world_pos,
    vec3 floor_world_pos,
    vec3 view_ray,
    vec3 sun_dir,
    vec2 flow_dir,
    float t,
    float clarity_mask
) {
    if (clarity_mask <= 0.002) {
        return vec3(0.0);
    }
    vec3 sun_in_water = refract(-sun_dir, vec3(0.0, 1.0, 0.0), 0.75);
    if (dot(sun_in_water, sun_in_water) < 0.001) {
        sun_in_water = vec3(0.0, -1.0, 0.0);
    } else {
        sun_in_water = normalize(sun_in_water);
    }

    vec3 ray_to_floor = floor_world_pos - surf_world_pos;
    float seg_len = length(ray_to_floor);
    if (seg_len <= 0.05) {
        return vec3(0.0);
    }
    vec3 seg_dir = ray_to_floor / seg_len;
    float march_len = min(seg_len, 8.5);
    float ds = march_len * 0.2; // 5 stratified steps

    vec2 f_dir = dot(flow_dir, flow_dir) > 1e-5 ? normalize(flow_dir) : vec2(0.8944, 0.4472);
    vec2 f_perp = vec2(-f_dir.y, f_dir.x);
    float inv_sun_y = 1.0 / max(0.32, -sun_in_water.y);

    float accum = 0.0;
    for (int i = 0; i < 5; i++) {
        float s = (float(i) + 0.5) * ds;
        vec3 p_w = surf_world_pos + seg_dir * s;
        float d_below = max(0.02, surf_world_pos.y - p_w.y);
        vec2 entry_xz = p_w.xz - sun_in_water.xz * (d_below * inv_sun_y);

        // Dual analytical Fourier sunbeam columns refracted through surface ripples
        float beam_a = 0.5 + 0.5 * cos(dot(entry_xz, f_dir) * 1.15 - t * 0.92);
        float beam_b = 0.5 + 0.5 * sin(dot(entry_xz, f_perp) * 1.48 + t * 0.74);
        float beam_env = fluid_noise2D(entry_xz * 0.24 - f_dir * (t * 0.16));
        float shaft_sample = pow(beam_a * beam_b, 1.35) * smoothstep(0.28, 0.82, beam_env);

        float atten = exp(-d_below * 0.36) * (1.0 - smoothstep(1.5, 8.0, d_below));
        accum += shaft_sample * atten;
    }

    // Mie forward-scattering phase boost when viewing toward sunlit shallow water
    float cos_scatter = dot(view_ray, sun_dir);
    float mie_phase = mix(0.48, 1.38, pow(clamp(cos_scatter * 0.5 + 0.5, 0.0, 1.0), 3.0));
    float shaft_norm = (accum * ds * 0.28) * mie_phase * clarity_mask;
    return u_sun_color.rgb * vec3(0.54, 0.90, 0.98) * clamp(shaft_norm, 0.0, 0.42);
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
    v_wave_normal = NORMAL;
    v_wave_foam = 0.0;
    v_wave_sss = 0.0;
    v_jacobian_det = 1.0;

    // Determine if magma (temperature/red vertex color)
    bool is_magma = (COLOR.r > 0.75 && COLOR.b < 0.35) || (COLOR.a > 0.85 && COLOR.r > COLOR.b);

    // Surface wave displacement on upward-facing fluid voxels
    if (NORMAL.y > 0.7) {
        if (is_magma) {
            float m_wave1 = sin(v_world_position.x * 1.5 + TIME * (wave_speed * 0.4));
            float m_wave2 = cos(v_world_position.z * 1.8 + TIME * (wave_speed * 0.35));
            VERTEX.y += (m_wave1 + m_wave2) * 0.5 * (wave_amplitude * 0.6);
        } else {
            // Damp Gerstner/ocean vertex displacement on thin shoreline, sloped, and partial-depth vertices
            // so close-up 1m squares stay coherent with surrounding water instead of tilting independently.
            float frac_off = abs(fract(v_world_position.y + 0.5) - 0.5);
            float slope_damp = smoothstep(0.84, 0.992, NORMAL.y);
            float depth_damp = 1.0 - smoothstep(0.025, 0.14, frac_off);
            float vert_wave_weight = slope_damp * depth_damp;

            vec3 wn;
            float wf;
            float wsss;
            vec3 disp = compute_spectral_ocean_wave(
                v_world_position.xz,
                v_world_position.y,
                u_sim_time,
                u_sea_level_y,
                u_wind_dir,
                u_ocean_swell_amp,
                u_ocean_steepness,
                u_ocean_rogue_amp,
                wn,
                wf,
                wsss);
            // Multi-directional trochoidal Gerstner wave interference; clamp vertex frequency above 1m Nyquist limit
            // to prevent sub-voxel aliasing from tilting individual 1m squares independently up close.
            vec2 g_dir = length(u_wind_dir) > 0.001 ? normalize(u_wind_dir) : vec2(0.8944, 0.4472);
            vec3 g_n;
            float g_jdet;
            float safe_vert_freq = min(wave_frequency * 0.72, 1.35);
            vec3 g_disp = eval_trochoidal_gerstner_interference(
                v_world_position.xz,
                g_dir,
                TIME * wave_speed + u_coprime_phases.z * 6.2831853,
                wave_amplitude * 0.55 * vert_wave_weight,
                safe_vert_freq,
                g_n,
                g_jdet);

            vec3 total_disp = (disp + g_disp) * vert_wave_weight;
            // Clamp vertical displacement amplitude proportionally on transitional/shallow vertices
            float max_shore_disp = mix(0.015, 14.0, vert_wave_weight);
            total_disp.y = clamp(total_disp.y, -max_shore_disp, max_shore_disp);
            total_disp.xz *= mix(0.15, 1.0, vert_wave_weight);

            VERTEX += total_disp;
            v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            vec3 raw_wave_n = normalize(mix(g_n, wn, clamp(smoothstep(u_sea_level_y - 3.5, u_sea_level_y - 0.35, v_world_position.y), 0.0, 1.0)));
            v_wave_normal = normalize(mix(NORMAL, raw_wave_n, vert_wave_weight));
            float local_j_foam = clamp((0.76 - g_jdet) * 2.1, 0.0, 1.0);
            v_wave_foam = max(wf, local_j_foam) * vert_wave_weight;
            v_wave_sss = wsss * vert_wave_weight;
            v_jacobian_det = mix(1.0, g_jdet, vert_wave_weight);
        }
    }
}

void fragment() {
    // 1. Z-Level Slice Discard
    if (v_world_position.y > u_slice_y) {
        discard;
    }

    // 2. Camera-to-Pawn Bayer-Dithered Cutaway
    if (u_focus_alpha > 0.01) {
        float eye_level_y = u_focus_pos.y + 1.25;
        if (v_world_position.y > eye_level_y && v_world_position.y < u_focus_pos.y + u_focus_height) {
            vec3 target = u_focus_pos + vec3(0.0, 0.75, 0.0);
            vec3 cam_to_target = target - u_camera_pos;
            float dist_to_target = length(cam_to_target);
            vec3 view_dir = cam_to_target / max(0.001, dist_to_target);

            vec3 cam_to_frag = v_world_position - u_camera_pos;
            float along_ray = dot(cam_to_frag, view_dir);

            if (along_ray > 0.0 && along_ray < dist_to_target + 0.45) {
                vec3 closest_pt = u_camera_pos + view_dir * clamp(along_ray, 0.0, dist_to_target);
                float tube_dist = length((v_world_position - closest_pt) * vec3(1.0, 0.65, 1.0));
                
                if (tube_dist < u_focus_radius) {
                    float opacity = clamp(tube_dist / u_focus_radius, 0.15, 1.0);
                    if (opacity < bayer4x4(FRAGCOORD.xy)) {
                        discard;
                    }
                }
            }
        }
    }

    // Compute pixel footprint & bump LOD in uniform control flow before branching on magma/water
    float px_footprint = length(fwidth(v_world_position.xz));
    vec2 dPdx_xz = dFdx(v_world_position.xz);
    vec2 dPdy_xz = dFdy(v_world_position.xz);
    float fluid_nyquist = nyquist_bump_fade(v_world_position, 0.65);
    vec3 fluid_base_n = normalize(mix(v_normal, v_wave_normal, clamp(v_normal.y, 0.0, 1.0)));
    vec3 fluid_view_n = normalize((VIEW_MATRIX * vec4(fluid_base_n, 0.0)).xyz);
    float fluid_bump_w = bump_lod_weight(v_world_position, CAMERA_POSITION_WORLD, fluid_view_n, VIEW, 18.0, 56.0) * fluid_nyquist;

    // Identify fluid type from vertex color (LiquidMagma vs LiquidWater)
    bool is_magma = (v_vertex_color.r > 0.75 && v_vertex_color.b < 0.35) || (v_vertex_color.a > 0.85 && v_vertex_color.r > v_vertex_color.b);

    if (is_magma) {
        // ==========================================
        // MOLTEN MAGMA (MaterialId.LiquidMagma)
        // ==========================================
        // 1. Viscous convective flow coordinates
        float m_time = TIME * magma_flow_speed;
        vec2 m_uv1 = v_world_position.xz * 0.35 + vec2(m_time * 0.5, m_time * 0.3);
        vec2 m_uv2 = v_world_position.xz * 0.25 - vec2(m_time * 0.3, -m_time * 0.4);

        // 2. Cooling basalt crust cell noise (drifting semi-solid plates)
        float n1 = sin(m_uv1.x * 4.0 + sin(m_uv1.y * 3.0)) * cos(m_uv1.y * 4.0);
        float n2 = cos(m_uv2.x * 5.0 + cos(m_uv2.y * 4.0)) * sin(m_uv2.y * 5.0);
        float crust_density = (n1 + n2) * 0.5;

        // Fissures / cracks where crust plates separate exposing glowing core
        float fissure_heat = smoothstep(-0.15, 0.45, crust_density);
        vec3 magma_col = mix(magma_core_color.rgb, magma_crust_color.rgb, fissure_heat);

        // Core thermal pulsations (geothermal breathing + coprime campfire/cavern phase drift)
        float thermal_pulse = sin(TIME * 1.8 + u_coprime_phases.y * 6.2831853 + v_world_position.x * 0.7 + v_world_position.z * 0.7) * 0.25 + 0.75;
        vec3 core_glow = magma_core_color.rgb * (1.0 - fissure_heat) * magma_emission_boost * thermal_pulse;

        // Crust also has subtle dark red hot-edge glow
        vec3 crust_glow = magma_crust_color.rgb * 0.4;

        ALBEDO = magma_col;
        EMISSION = core_glow + crust_glow;
        ROUGHNESS = mix(0.18, 0.85, fissure_heat);
        METALLIC = 0.08;
        SPECULAR = 0.3;
        ALPHA = 1.0;
    } else {
        // ==========================================
        // AAA WATER SHADER (MaterialId.LiquidWater)
        // ==========================================
        float water_dist = length(v_world_position - CAMERA_POSITION_WORLD);
        float t = TIME * 0.38 * wave_speed;
        vec2 wp = v_world_position.xz;
        vec2 flow_dir = length(u_wind_dir) > 0.001 ? normalize(u_wind_dir) : vec2(0.8944, 0.4472);
        vec2 flow_perp = vec2(-flow_dir.y, flow_dir.x);

        // 1. Flow-aligned wave trains + dual-octave fwidth-filtered capillary normal ripples (4-layer Bump LOD)
        vec2 wave_grad = vec2(0.0);
        if (fluid_bump_w > 0.01) {
            vec2 d0 = flow_dir;
            vec2 d1 = normalize(flow_dir * 0.72 + flow_perp * 0.69);
            vec2 d2 = normalize(flow_dir * -0.54 + flow_perp * 0.84);
            vec2 d3 = normalize(flow_dir * 0.31 - flow_perp * 0.95);
            float ph0 = dot(wp, d0) * 0.78 - t * 1.15;
            float ph1 = dot(wp, d1) * 1.29 - t * 0.91;
            float ph2 = dot(wp, d2) * 2.03 + t * 1.27;
            float ph3 = dot(wp, d3) * 3.11 - t * 1.04;
            wave_grad = (d0 * cos(ph0) * 0.38
                       + d1 * cos(ph1) * 0.30
                       + d2 * cos(ph2) * 0.20
                       + d3 * cos(ph3) * 0.12) * fluid_bump_w;

            // Dual-octave flow-aligned organic capillary ripples: 3-tap at 0..18m, 1-tap dFdx/dFdy at 18..56m, skip >56m/grazing
            float ripple_fade = (1.0 - smoothstep(0.12, 0.75, px_footprint)) * (1.0 - smoothstep(85.0, 220.0, water_dist));
            if (ripple_fade > 0.005) {
                vec2 rp1 = vec2(dot(wp, flow_dir), dot(wp, flow_perp)) * 1.35 - vec2(t * 1.15, t * 0.22);
                vec2 rp2 = vec2(dot(wp, d1), dot(wp, vec2(-d1.y, d1.x))) * 2.83 - vec2(t * 0.78, -t * 0.61);
                float r0 = fluid_noise2D(rp1) * 0.62 + fluid_noise2D(rp2 + vec2(4.7, 2.3)) * 0.38;
                vec2 cap_world;
                if (water_dist < 18.0) {
                    float eps = 0.06;
                    float rx = fluid_noise2D(rp1 + vec2(eps, 0.0)) * 0.62 + fluid_noise2D(rp2 + vec2(eps + 4.7, 2.3)) * 0.38;
                    float rz = fluid_noise2D(rp1 + vec2(0.0, eps)) * 0.62 + fluid_noise2D(rp2 + vec2(4.7, eps + 2.3)) * 0.38;
                    vec2 cap_local = vec2(rx - r0, rz - r0) / eps;
                    cap_world = flow_dir * cap_local.x + flow_perp * cap_local.y;
                } else {
                    cap_world = bump_screen_space_grad_2d(r0, dPdx_xz, dPdy_xz, 2.8) * 0.52;
                }
                wave_grad += cap_world * (0.20 * ripple_fade * fluid_bump_w);
            }
        }
        vec2 flow_distortion = wave_grad;

        // Gentle normal tilt blended with spectral Gerstner crest normal (kept active across distant lakes/rivers)
        vec3 base_wave_n = fluid_base_n;
        vec3 water_n_world = base_wave_n;
        if (fluid_bump_w > 0.01) {
            float wave_tilt = mix(0.085, 0.032, smoothstep(24.0, 320.0, water_dist));
            vec3 perturbed_normal = normalize(base_wave_n + vec3(flow_distortion.x, 0.0, flow_distortion.y) * wave_tilt);
            water_n_world = normalize(mix(base_wave_n, perturbed_normal, clamp(v_normal.y, 0.0, 1.0)));
        }
        NORMAL = normalize((VIEW_MATRIX * vec4(water_n_world, 0.0)).xyz);

        // 2. Depth-Fade & Edge-Guarded Screen-Space Refraction
        float raw_depth0 = texture(depth_texture, SCREEN_UV).r;
        vec3 ndc0 = vec3(SCREEN_UV * 2.0 - 1.0, raw_depth0);
        vec4 view_coords0 = INV_PROJECTION_MATRIX * vec4(ndc0, 1.0);
        view_coords0.xyz /= view_coords0.w;
        float linear_depth0 = -view_coords0.z;
        float surface_depth = -VERTEX.z;
        float base_water_depth = max(0.0, linear_depth0 - surface_depth);

        // Damp refraction near shallow shores and near viewport borders to prevent sampling artifacts
        vec2 edge_guard_xy = smoothstep(vec2(0.0), vec2(0.055), SCREEN_UV) * smoothstep(vec2(1.0), vec2(0.945), SCREEN_UV);
        float screen_edge_guard = edge_guard_xy.x * edge_guard_xy.y;
        float refract_damp = smoothstep(0.04, 0.80, base_water_depth) * screen_edge_guard;
        vec2 refracted_screen_uv = clamp(SCREEN_UV + flow_distortion * (refraction_strength * refract_damp), vec2(0.002), vec2(0.998));

        float raw_depth = texture(depth_texture, refracted_screen_uv).r;
        vec3 ndc = vec3(refracted_screen_uv * 2.0 - 1.0, raw_depth);
        vec4 view_coords = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
        view_coords.xyz /= view_coords.w;
        float linear_depth = -view_coords.z;

        if (linear_depth < surface_depth + 0.01) {
            refracted_screen_uv = SCREEN_UV;
            view_coords = view_coords0;
            linear_depth = linear_depth0;
        }

        float water_depth = max(0.0, linear_depth - surface_depth);
        vec3 floor_world_pos = (INV_VIEW_MATRIX * vec4(view_coords.xyz, 1.0)).xyz;

        // 3. RGB Beer-Lambert Exponential Spectral Absorption (refracted path-length corrected) & Volumetric In-Scattering
        vec3 view_ray = normalize(v_world_position - CAMERA_POSITION_WORLD);
        float cos_view_path = max(0.35, abs(dot(-view_ray, water_n_world)));
        float optical_depth = water_depth / mix(1.0, cos_view_path, 0.45);
        float inv_abs_dist = 1.0 / max(0.05, depth_absorption_distance);
        vec3 beer_sigma = vec3(1.05, 0.36, 0.19) * inv_abs_dist;
        vec3 transmittance = clamp(exp(-optical_depth * beer_sigma), vec3(0.0), vec3(1.0));
        float absorption = clamp(1.0 - exp(-optical_depth * inv_abs_dist), 0.0, 1.0);

        vec3 sun_dir = normalize(u_sun_direction);
        float sun_elev = smoothstep(0.02, 0.38, max(sun_dir.y, 0.0));
        float cloud_shade = cloud_shadow_from_field(v_world_position, u_sun_direction, u_cloud_wind_offset, u_cloud_coverage, u_cloud_altitude, u_cloud_thickness) * u_sky_visibility;

        // 4. Analytical Fourier/Wave Caustics Light-Glyphs + Split-Spectrum Voronoi Interference (depth > 0.02)
        // Shallow-water clarity envelope peaks in sunlit shallows (0.05..2.0m) and attenuates naturally in deep abyssal water.
        vec3 caustic_col = vec3(0.0);
        vec3 underwater_shaft_col = vec3(0.0);
        if (water_depth > 0.02 && water_dist < 220.0) {
            float caustic_depth_fade = smoothstep(0.02, 0.11, water_depth);
            float shallow_clarity = mix(1.30, 0.32, smoothstep(0.65, 5.2, water_depth));
            float caustic_dist_fade = 1.0 - smoothstep(75.0, 210.0, water_dist);
            float caustic_env = caustic_depth_fade * shallow_clarity * caustic_dist_fade * sun_elev * (1.0 - cloud_shade * 0.80) * u_sky_visibility;
            if (caustic_env > 0.004) {
                vec2 sun_proj = -sun_dir.xz / max(0.35, sun_dir.y) * min(water_depth, 4.0) * 0.22;
                vec2 c_base = floor_world_pos.xz + sun_proj + flow_distortion * 0.18;
                vec2 c_p1 = c_base * 1.18 - flow_dir * (t * 0.85);
                // Rotate second Voronoi layer by ~37 deg at irrational 1.43x scale for interference shimmer
                vec2 c_rot = vec2(c_base.x * 0.7986 - c_base.y * 0.6018, c_base.x * 0.6018 + c_base.y * 0.7986);
                vec2 c_p2 = c_rot * 1.69 + flow_perp * (t * 0.67);

                float phase_a = TIME * 1.45 * wave_speed + u_coprime_phases.z * 6.2831853;
                float phase_b = TIME * 1.18 * wave_speed + u_coprime_phases.w * 6.2831853;
                vec2 disp_vec = normalize(length(sun_proj) > 0.001 ? sun_proj : flow_dir) * (0.018 + min(water_depth, 3.0) * 0.006);

                // Analytical Fourier wave-focusing caustics Light-Glyphs (depth & sun-angle modulated)
                vec3 fourier_glyph = eval_fourier_caustic_light_glyph(
                    c_base,
                    flow_dir,
                    t + u_coprime_phases.z * 6.2831853,
                    water_depth,
                    sun_dir.y,
                    disp_vec);

                // Split-spectrum chromatic dispersion across both interference Voronoi layers (detail close-up)
                float voronoi_detail_w = 1.0 - smoothstep(28.0, 95.0, water_dist);
                vec3 caustic_net = fourier_glyph * 0.92;
                if (voronoi_detail_w > 0.01) {
                    vec3 c1_rgb = vec3(
                        fluid_voronoi_edge(c_p1 + disp_vec, phase_a),
                        fluid_voronoi_edge(c_p1, phase_a),
                        fluid_voronoi_edge(c_p1 - disp_vec, phase_a));
                    vec3 c2_rgb = vec3(
                        fluid_voronoi_edge(c_p2 + disp_vec * 0.85, phase_b),
                        fluid_voronoi_edge(c_p2, phase_b),
                        fluid_voronoi_edge(c_p2 - disp_vec * 0.85, phase_b));
                    vec3 vor_net = pow(c1_rgb * c2_rgb, vec3(0.92)) * 1.65 + (c1_rgb + c2_rgb) * 0.18;
                    caustic_net = mix(caustic_net, max(vor_net * 0.78, fourier_glyph * 0.86) + fourier_glyph * vor_net * 0.42, voronoi_detail_w);
                }

                float wave_focus = 1.0 + clamp(length(flow_distortion) * 0.35, 0.0, 0.45);
                caustic_col = caustic_net * u_sun_color.rgb * vec3(0.84, 0.98, 1.0) * (caustic_env * wave_focus * 0.94);
            }

            // Subtle volumetric underwater light shafts when looking through shallow/clear sunlit water
            if (water_depth > 0.08 && water_dist < 130.0) {
                float shaft_clarity = smoothstep(0.08, 0.45, water_depth)
                                    * (1.0 - smoothstep(3.2, 9.5, water_depth))
                                    * (1.0 - smoothstep(55.0, 125.0, water_dist))
                                    * sun_elev
                                    * (1.0 - cloud_shade * 0.78)
                                    * u_sky_visibility;
                underwater_shaft_col = eval_underwater_light_shafts(
                    v_world_position,
                    floor_world_pos,
                    view_ray,
                    sun_dir,
                    flow_dir,
                    t + u_coprime_phases.z * 6.2831853,
                    shaft_clarity);
            }
        }

        // 5. Shoreline Meniscus Contact Darkening & Wet-Rock Capillary Sheen
        float contact_dark = exp(-water_depth * 9.0) * smoothstep(0.004, 0.032, water_depth);
        float meniscus_sheen = smoothstep(0.005, 0.038, water_depth) * (1.0 - smoothstep(0.075, 0.28, water_depth));

        vec3 bg_color = texture(screen_texture, refracted_screen_uv).rgb;
        vec3 wet_bg = bg_color * mix(1.0, 0.50, contact_dark);
        vec3 water_tint = mix(water_shallow_color.rgb, water_deep_color.rgb, absorption);
        vec3 refracted_underwater = (wet_bg + caustic_col) * transmittance;
        vec3 in_scatter = water_tint * (1.0 - transmittance) * mix(0.60, 1.02, sun_elev * (1.0 - cloud_shade * 0.50)) + underwater_shaft_col;
        vec3 absorbed_screen = mix(refracted_underwater + in_scatter, water_tint, absorption * 0.36);

        // 6. Schlick Fresnel Sky, Volumetric Cloud Deck, Grazing Mirror Sheen & Sun-Path Glitter Reflection (F0 = 0.02)
        float cos_view = clamp(dot(-view_ray, water_n_world), 0.0, 1.0);
        float fresnel = 0.02 + 0.98 * pow(1.0 - cos_view, 5.0);
        float grazing_sheen = pow(1.0 - cos_view, 4.0);
        // Flatten high-frequency capillary tilt smoothly at grazing angles for crisp horizon mirror reflections
        vec3 refl_n_world = normalize(mix(water_n_world, base_wave_n, grazing_sheen * 0.58));
        vec3 reflect_ray = reflect(view_ray, refl_n_world);
        vec3 sky_reflection = mix(u_sky_horizon_color.rgb, u_sky_top_color.rgb, smoothstep(0.0, 0.58, max(reflect_ray.y, 0.0)));
        float mountain_band = 1.0 - smoothstep(0.01, 0.14, max(reflect_ray.y, 0.0));
        sky_reflection = mix(sky_reflection, u_sky_horizon_color.rgb * vec3(0.46, 0.54, 0.64), mountain_band * 0.55);
        // Luminous atmospheric horizon scatter at low grazing reflection angles
        float sun_horizon_glow = pow(max(dot(reflect_ray, sun_dir), 0.0), 3.0);
        sky_reflection = mix(sky_reflection, mix(u_sky_horizon_color.rgb * 1.12, u_sun_color.rgb, sun_horizon_glow * 0.34), grazing_sheen * 0.38);

        float refl_cloud_shade = 0.0;
        if (reflect_ray.y > 0.03 && u_sky_visibility > 0.01) {
            float t_cloud = max(0.0, (u_cloud_altitude - v_world_position.y) / reflect_ray.y);
            if (t_cloud < 2600.0) {
                vec2 cloud_hit_xz = v_world_position.xz + reflect_ray.xz * t_cloud + u_cloud_wind_offset.xz;
                float refl_col = cloud_column(cloud_hit_xz, u_cloud_coverage);
                float refl_fade = 1.0 - smoothstep(500.0, 2200.0, t_cloud);
                vec3 cloud_refl_col = mix(vec3(0.78, 0.84, 0.94), u_sun_color.rgb, 0.18 + sun_horizon_glow * 0.14);
                sky_reflection = mix(sky_reflection, cloud_refl_col, smoothstep(0.05, 0.55, refl_col) * refl_fade * 0.78);
                refl_cloud_shade = refl_col * 0.25;
            }
        }

        float sun_align = max(dot(reflect_ray, sun_dir), 0.0);
        float spec_tight = pow(sun_align, mix(380.0, 92.0, smoothstep(25.0, 280.0, water_dist))) * 2.05;
        float spec_glint = pow(sun_align, 36.0) * 0.28;
        float sun_fresnel_boost = mix(0.42, 1.35, fresnel);
        float wet_meniscus_spec = meniscus_sheen * (0.28 + 0.55 * pow(1.0 - cos_view, 2.0));
        vec3 sun_reflection = u_sun_color.rgb * ((spec_tight + spec_glint) * sun_fresnel_boost) * (1.0 - cloud_shade * 0.85) * (1.0 - refl_cloud_shade) * u_sky_visibility * clamp(v_normal.y, 0.0, 1.0) * float(FRONT_FACING);

        float reflect_w = clamp(max(fresnel * u_sky_reflection_strength, wet_meniscus_spec) + grazing_sheen * 0.14 * u_sky_reflection_strength, 0.0, 0.98) * clamp(v_normal.y, 0.0, 1.0)
                        * float(FRONT_FACING) * u_sky_visibility;

        // 7. Crisp Lacy Cellular Shoreline Foam & Jacobian Crest Whitecaps
        float shore_softness = smoothstep(0.012, 0.28, water_depth);
        vec2 foam_uv = wp * 2.4 + wave_grad * 0.55 - flow_dir * (t * 0.85);
        float foam_cells = fluid_noise2D(foam_uv) * 0.55 + fluid_noise2D(foam_uv * 2.31 + vec2(3.1, 7.4)) * 0.45;
        float foam_lacy = smoothstep(0.44, 0.72, foam_cells);
        float shore_lap = sin(water_depth * 16.0 - t * 3.1 + foam_cells * 5.2) * 0.5 + 0.5;
        float shore_band = (1.0 - smoothstep(0.04, 0.68, water_depth)) * shore_softness;
        float shore_break = shore_band * mix(0.25, 1.0, foam_lacy * shore_lap) * (0.45 + 0.55 * u_sky_visibility);
        float j_pinch_foam = smoothstep(0.84, 0.32, v_jacobian_det);
        float crest_foam = clamp(max(v_wave_foam, j_pinch_foam) * mix(0.55, 1.25, foam_lacy), 0.0, 1.0);
        float foam_mask = clamp(max(crest_foam, shore_break), 0.0, 1.0);

        float back_sss = pow(max(dot(view_ray, -sun_dir), 0.0), 4.0) * 0.22 * (1.0 - absorption);
        vec3 sss_glow = vec3(0.06, 0.62, 0.66) * ((v_wave_sss * 0.38 + back_sss) * u_sky_visibility);
        vec3 foam_col = vec3(0.93, 0.97, 1.0);

        vec3 base_albedo = mix(absorbed_screen * (1.0 - reflect_w * 0.82) + sss_glow, foam_col, foam_mask * 0.88);
        ALBEDO = base_albedo * mix(1.02, 0.68, cloud_shade);
        // Wet-rock meniscus band & grazing mirror angle tighten roughness for crisp specular gleam
        float water_rough = mix(0.10, 0.22, smoothstep(12.0, 100.0, water_dist));
        water_rough = mix(water_rough, 0.025, grazing_sheen * 0.78);
        water_rough = mix(water_rough, 0.04, meniscus_sheen * 0.85);
        ROUGHNESS = mix(water_rough, 0.70, foam_mask);
        METALLIC = 0.02;
        SPECULAR = mix(mix(0.60, 0.92, grazing_sheen), 0.88, meniscus_sheen);

        float base_alpha = mix(water_shallow_color.a, water_deep_color.a, absorption);
        ALPHA = clamp(mix(max(base_alpha, foam_mask * 0.94), 1.0, reflect_w) * shore_softness, 0.0, 0.98);

        EMISSION = (water_tint * 0.04 + sss_glow * 0.48 * (1.0 - cloud_shade * 0.5) + underwater_shaft_col * 0.38 * (1.0 - foam_mask * 0.65) + sky_reflection * reflect_w * (1.0 - foam_mask * 0.72) + sun_reflection) * shore_softness;
    }
}
