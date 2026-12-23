shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Subterranean Translucent Fluid & Magma Voxel Shader
// Simulates subterranean water reservoirs (MaterialId.LiquidWater) and glowing molten magma (MaterialId.LiquidMagma)
// Features:
// - Physical depth-fade absorption using Beer-Lambert exponential attenuation and hint_depth_texture
// - Refractive flow distortion using dual-direction wave interference and hint_screen_texture
// - Dynamic surface ripple displacement on upward-facing fluid voxels
// - Viscous convective molten magma with drifting cooling basalt crust plates and incandescent blackbody core
// - Soft shore/wall edge blending eliminating hard polygon clipping against subterranean caverns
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

#include "res://Shaders/ocean_waves.gdshaderinc"
#include "res://Shaders/cloud_field.gdshaderinc"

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

// Dave Hoskins hash12 + smooth 2D noise for organic non-grid capillary wind ripples
float fluid_hash2D(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float fluid_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(fluid_hash2D(i), fluid_hash2D(i + vec2(1.0, 0.0)), u.x),
               mix(fluid_hash2D(i + vec2(0.0, 1.0)), fluid_hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
    v_wave_normal = NORMAL;
    v_wave_foam = 0.0;
    v_wave_sss = 0.0;

    // Determine if magma (temperature/red vertex color)
    bool is_magma = (COLOR.r > 0.75 && COLOR.b < 0.35) || (COLOR.a > 0.85 && COLOR.r > COLOR.b);

    // Surface wave displacement on upward-facing fluid voxels
    if (NORMAL.y > 0.7) {
        if (is_magma) {
            float m_wave1 = sin(v_world_position.x * 1.5 + TIME * (wave_speed * 0.4));
            float m_wave2 = cos(v_world_position.z * 1.8 + TIME * (wave_speed * 0.35));
            VERTEX.y += (m_wave1 + m_wave2) * 0.5 * (wave_amplitude * 0.6);
        } else {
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
            // Blend subtle cavern ripples when below sea level (coprime phase-shifted so visuals never lock to audio)
            float cp_water = u_coprime_phases.z * 6.2831853;
            float cp_cavern = u_coprime_phases.w * 6.2831853;
            float w1 = sin(dot(v_world_position.xz, vec2(0.89, 0.45)) * wave_frequency * 0.65 + TIME * wave_speed + cp_water);
            float w2 = sin(dot(v_world_position.xz, vec2(-0.62, 0.78)) * wave_frequency * 0.91 + TIME * (wave_speed * 0.83) + cp_cavern);
            float cavern_ripple = (w1 + w2) * 0.5 * (wave_amplitude * 0.25);
            VERTEX += disp + vec3(0.0, cavern_ripple, 0.0);
            v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
            v_wave_normal = wn;
            v_wave_foam = wf;
            v_wave_sss = wsss;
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
        // SUBTERRANEAN TRANSLUCENT WATER (MaterialId.LiquidWater)
        // ==========================================
        // 1. Multi-directional non-orthogonal wind waves + fwidth-filtered organic capillary ripples (zero grid, zero speckle)
        float water_dist = length(v_world_position - CAMERA_POSITION_WORLD);
        float px_footprint = length(fwidth(v_world_position.xz));
        float t = TIME * 0.38 * wave_speed;
        vec2 wp = v_world_position.xz;

        // 4 non-orthogonal wave trains with irrational frequency ratios (no 2D waffle grid)
        vec2 d0 = vec2(0.8944, 0.4472);
        vec2 d1 = vec2(-0.6247, 0.7809);
        vec2 d2 = vec2(0.3714, -0.9285);
        vec2 d3 = vec2(-0.9487, -0.3162);
        float ph0 = dot(wp, d0) * 0.78 + t * 1.10;
        float ph1 = dot(wp, d1) * 1.23 + t * 0.87;
        float ph2 = dot(wp, d2) * 1.97 + t * 1.31;
        float ph3 = dot(wp, d3) * 2.89 - t * 1.05;
        vec2 wave_grad = d0 * cos(ph0) * 0.40
                       + d1 * cos(ph1) * 0.32
                       + d2 * cos(ph2) * 0.18
                       + d3 * cos(ph3) * 0.10;

        // Organic FBM capillary ripples filtered by pixel footprint & distance so sub-pixel facets never speckle
        float ripple_fade = (1.0 - smoothstep(0.05, 0.38, px_footprint)) * (1.0 - smoothstep(22.0, 95.0, water_dist));
        if (ripple_fade > 0.005) {
            vec2 rp = wp * 1.45 + vec2(t * 0.9, -t * 0.65);
            float eps = 0.08;
            float r0 = fluid_noise2D(rp) * 0.6 + fluid_noise2D(rp * 2.13 + vec2(4.7, 2.3)) * 0.4;
            float rx = fluid_noise2D(rp + vec2(eps, 0.0)) * 0.6 + fluid_noise2D((rp + vec2(eps, 0.0)) * 2.13 + vec2(4.7, 2.3)) * 0.4;
            float rz = fluid_noise2D(rp + vec2(0.0, eps)) * 0.6 + fluid_noise2D((rp + vec2(0.0, eps)) * 2.13 + vec2(4.7, 2.3)) * 0.4;
            vec2 cap_grad = vec2(rx - r0, rz - r0) / eps;
            wave_grad += cap_grad * 0.18 * ripple_fade;
        }
        vec2 flow_distortion = wave_grad;

        // Gentle normal tilt blended with spectral Gerstner crest normal
        float wave_tilt = mix(0.075, 0.020, smoothstep(12.0, 95.0, water_dist));
        vec3 base_wave_n = normalize(mix(v_normal, v_wave_normal, clamp(v_normal.y, 0.0, 1.0)));
        vec3 perturbed_normal = normalize(base_wave_n + vec3(flow_distortion.x, 0.0, flow_distortion.y) * wave_tilt);
        vec3 water_n_world = normalize(mix(base_wave_n, perturbed_normal, clamp(v_normal.y, 0.0, 1.0)));
        NORMAL = normalize((VIEW_MATRIX * vec4(water_n_world, 0.0)).xyz);

        // 2. Depth-Fade Absorption using hint_depth_texture (unrefracted depth pre-check avoids shoreline refraction pop)
        float raw_depth0 = texture(depth_texture, SCREEN_UV).r;
        vec3 ndc0 = vec3(SCREEN_UV * 2.0 - 1.0, raw_depth0);
        vec4 view_coords0 = INV_PROJECTION_MATRIX * vec4(ndc0, 1.0);
        view_coords0.xyz /= view_coords0.w;
        float linear_depth0 = -view_coords0.z;
        float surface_depth = -VERTEX.z;
        float base_water_depth = max(0.0, linear_depth0 - surface_depth);

        // Damp refraction smoothly near shallow shore edges so underwater outlines never jitter or speckle
        float refract_damp = smoothstep(0.06, 0.85, base_water_depth);
        vec2 refracted_screen_uv = SCREEN_UV + flow_distortion * (refraction_strength * refract_damp);

        float raw_depth = texture(depth_texture, refracted_screen_uv).r;
        vec3 ndc = vec3(refracted_screen_uv * 2.0 - 1.0, raw_depth);
        vec4 view_coords = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
        view_coords.xyz /= view_coords.w;
        float linear_depth = -view_coords.z;

        if (linear_depth < surface_depth + 0.01) {
            refracted_screen_uv = SCREEN_UV;
            linear_depth = linear_depth0;
        }

        float water_depth = max(0.0, linear_depth - surface_depth);

        // RGB-selective Beer-Lambert exponential depth absorption (red attenuates fastest -> cerulean/teal shallow to deep cobalt)
        float inv_abs_dist = 1.0 / max(0.05, depth_absorption_distance);
        vec3 absorb_rgb = clamp(1.0 - exp(-water_depth * vec3(0.95, 0.36, 0.22) * inv_abs_dist), vec3(0.0), vec3(1.0));
        float absorption = clamp(1.0 - exp(-water_depth * inv_abs_dist), 0.0, 1.0);

        // 3. Screen Color & Underwater Filtration
        vec3 bg_color = texture(screen_texture, refracted_screen_uv).rgb;
        vec3 water_tint = mix(water_shallow_color.rgb, water_deep_color.rgb, absorption);
        vec3 absorbed_screen = mix(bg_color * (1.0 - absorb_rgb * 0.72), water_tint, absorption * 0.78);

        // 4. Fresnel sky, cloud deck, grazing mountain-foothill & sun-path glitter reflection (Schlick F0 = 0.02)
        vec3 view_ray = normalize(v_world_position - CAMERA_POSITION_WORLD);
        float cos_view = clamp(dot(-view_ray, water_n_world), 0.0, 1.0);
        float fresnel = 0.02 + 0.98 * pow(1.0 - cos_view, 5.0);
        vec3 reflect_ray = reflect(view_ray, water_n_world);
        vec3 sky_reflection = mix(u_sky_horizon_color.rgb, u_sky_top_color.rgb, smoothstep(0.0, 0.58, max(reflect_ray.y, 0.0)));
        // Grazing-angle mountain/shoreline shadow band attenuates flat cyan horizon glow
        float mountain_band = 1.0 - smoothstep(0.01, 0.14, max(reflect_ray.y, 0.0));
        sky_reflection = mix(sky_reflection, u_sky_horizon_color.rgb * vec3(0.46, 0.54, 0.64), mountain_band * 0.55);

        // Reflected volumetric cloud deck lookup on the sky plane
        float refl_cloud_shade = 0.0;
        if (reflect_ray.y > 0.03 && u_sky_visibility > 0.01) {
            float t_cloud = max(0.0, (u_cloud_altitude - v_world_position.y) / reflect_ray.y);
            if (t_cloud < 2600.0) {
                vec2 cloud_hit_xz = v_world_position.xz + reflect_ray.xz * t_cloud + u_cloud_wind_offset.xz;
                float refl_col = cloud_column(cloud_hit_xz, u_cloud_coverage);
                float refl_fade = 1.0 - smoothstep(500.0, 2200.0, t_cloud);
                vec3 cloud_refl_col = mix(vec3(0.78, 0.84, 0.94), u_sun_color.rgb, 0.18);
                sky_reflection = mix(sky_reflection, cloud_refl_col, smoothstep(0.05, 0.55, refl_col) * refl_fade * 0.78);
                refl_cloud_shade = refl_col * 0.25;
            }
        }

        float cloud_shade = cloud_shadow_from_field(v_world_position, u_sun_direction, u_cloud_wind_offset, u_cloud_coverage, u_cloud_altitude, u_cloud_thickness) * u_sky_visibility;
        // Crisp sun-path specular glitter modulated by capillary normals & cloud occlusion
        vec3 sun_dir = normalize(u_sun_direction);
        float sun_align = max(dot(reflect_ray, sun_dir), 0.0);
        float spec_tight = pow(sun_align, mix(220.0, 64.0, smoothstep(10.0, 90.0, water_dist))) * 1.45;
        float spec_glint = pow(sun_align, 28.0) * 0.22;
        vec3 sun_reflection = u_sun_color.rgb * (spec_tight + spec_glint) * (1.0 - cloud_shade * 0.85) * (1.0 - refl_cloud_shade) * u_sky_visibility * clamp(v_normal.y, 0.0, 1.0) * float(FRONT_FACING);

        float reflect_w = clamp(fresnel * u_sky_reflection_strength, 0.0, 0.95) * clamp(v_normal.y, 0.0, 1.0)
                        * float(FRONT_FACING) * u_sky_visibility;

        // Soft shore fade + crest SSS + organic lacy shoreline foam & Jacobian whitecaps
        float shore_softness = smoothstep(0.02, 0.42, water_depth);
        float shore_noise = fluid_noise2D(wp * 2.2 + wave_grad * 0.65 - vec2(t * 0.75, t * 0.42));
        float shore_lap = sin(water_depth * 14.0 - t * 2.8 + shore_noise * 4.5) * 0.5 + 0.5;
        float shore_break = (1.0 - smoothstep(0.06, 1.15, water_depth)) * shore_softness * mix(0.45, 0.95, shore_noise * shore_lap) * u_sky_visibility;
        float foam_mask = clamp(max(v_wave_foam, shore_break), 0.0, 1.0);
        vec3 sss_glow = vec3(0.06, 0.62, 0.66) * (v_wave_sss * 0.38 * u_sky_visibility);
        vec3 foam_col = vec3(0.92, 0.97, 1.0);

        vec3 base_albedo = mix(absorbed_screen * (1.0 - reflect_w * 0.85) + sss_glow, foam_col, foam_mask * 0.86);
        ALBEDO = base_albedo * mix(1.02, 0.68, cloud_shade);
        ROUGHNESS = mix(mix(0.14, 0.26, smoothstep(12.0, 100.0, water_dist)), 0.72, foam_mask);
        METALLIC = 0.02;
        SPECULAR = 0.55;

        float base_alpha = mix(water_shallow_color.a, water_deep_color.a, absorption);
        ALPHA = clamp(mix(max(base_alpha, foam_mask * 0.92), 1.0, reflect_w) * shore_softness, 0.0, 0.98);

        EMISSION = (water_tint * 0.05 + sss_glow * 0.50 * (1.0 - cloud_shade * 0.5) + sky_reflection * reflect_w * (1.0 - foam_mask * 0.7) + sun_reflection) * shore_softness;
    }
}
