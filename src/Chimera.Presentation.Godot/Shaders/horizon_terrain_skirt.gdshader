shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Horizon Terrain Skirt & Far-LOD Heightfield Shader
// Far terrain with the same climate rules as voxel_terrain.gdshader: steppe grass, slope-coupled snow from the
// Core frost index (vertex colour alpha), drifting cloud shadows, and blue-violet aerial perspective.
// Vertex data: COLOR.rgb = ground class colour (land: the Core palette colour of the bedrock material), COLOR.a = frost index [0..1], UV.x = turf weight [0..1].

uniform vec4 water_color : source_color = vec4(0.04, 0.22, 0.36, 1.0);
uniform float sea_level_y = 56.0;
uniform float u_sky_reflection_strength : hint_range(0.0, 2.0) = 1.0;
uniform vec4 u_sky_top_color : source_color = vec4(0.20, 0.42, 0.80, 1.0);
uniform vec4 u_sky_horizon_color : source_color = vec4(0.58, 0.73, 0.92, 1.0);

// Surface climate (Core AlpineSurfaceClimate); same names as in voxel_terrain.gdshader.
uniform float u_frost_freeze_index : hint_range(0.0, 1.0) = 0.75;
uniform float u_snow_hold_cos : hint_range(0.0, 1.0) = 0.848;
uniform float u_snow_shed_cos : hint_range(0.0, 1.0) = 0.616;
uniform float u_steppe_aridity : hint_range(0.0, 1.0) = 0.35;

uniform vec3 u_cloud_wind_offset = vec3(0.0);
uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.4;
uniform float u_cloud_altitude = 108.0;
uniform float u_cloud_thickness = 38.0;
uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
uniform float u_storm_wetness : hint_range(0.0, 1.0) = 0.0;

// Weather-coupled spectral ocean waves (shared with voxel_fluid.gdshader & Core SpectralOceanField)
uniform float u_sim_time = 0.0;
uniform vec2 u_wind_dir = vec2(1.0, 0.0);
uniform float u_ocean_swell_amp : hint_range(0.0, 14.0) = 0.35;
uniform float u_ocean_steepness : hint_range(0.0, 0.90) = 0.40;
uniform float u_ocean_rogue_amp : hint_range(0.0, 24.0) = 0.0;

varying vec3 v_world_position;
varying vec3 v_normal;
varying vec4 v_color;
varying vec2 v_uv;
varying vec3 v_wave_normal;
varying float v_wave_foam;
varying float v_wave_sss;

#include "res://Shaders/surface_look.gdshaderinc"

#include "res://Shaders/cloud_field.gdshaderinc"

#include "res://Shaders/ocean_waves.gdshaderinc"

// Sun shadow [0..1] of the cloud deck at a world position (the same cloud field as volumetric_clouds.gdshader).
float cloud_shadow_at(vec3 world_pos) {
    return cloud_shadow_from_field(world_pos, u_sun_direction, u_cloud_wind_offset, u_cloud_coverage, u_cloud_altitude, u_cloud_thickness);
}

// Multi-octave rock relief heightfield for far-LOD boulders, peaks, and cliffs (REQ-VIS-02).
float far_rock_relief_height(vec2 xz, float y) {
    float macro_ridge = 1.0 - abs(terrain_fbm2D(xz * 0.045 + vec2(y * 0.03, -y * 0.02)) * 2.0 - 1.0);
    float mid_crag = 1.0 - abs(terrain_fbm2D(xz * 0.11 + vec2(4.7, 9.1)) * 2.0 - 1.0);
    float fine_fracture = terrain_fbm2D(xz * 0.28 + vec2(y * 0.14)) * 0.42;
    return macro_ridge * 0.65 + mid_crag * 0.48 + fine_fracture;
}

// Dual-layer ground macro + medium bump heightfield with distinct dirt vs grass frequencies and dirt-patch edge relief (REQ-VIS-01).
float far_ground_dual_height(vec2 xz, float dirt_w, float edge_ring) {
    float macro_swell = terrain_fbm2D(xz * 0.085 + vec2(2.3, -4.1)) * 0.52;
    float dirt_clods = (1.0 - abs(terrain_fbm2D(xz * 0.34 + vec2(5.1, 1.7)) * 2.0 - 1.0)) * 0.42;
    float grass_mounds = terrain_fbm2D(xz * 0.22 + vec2(7.3, 3.1)) * 0.26;
    float med = mix(grass_mounds, dirt_clods, dirt_w);
    return macro_swell + med + (1.0 - dirt_w) * 0.14 + edge_ring * 0.22;
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = NORMAL;
    v_color = COLOR;
    v_uv = UV;
    v_wave_normal = NORMAL;
    v_wave_foam = 0.0;
    v_wave_sss = 0.0;

    if (UV.y < sea_level_y && u_ocean_swell_amp > 0.01) {
        vec3 wn;
        float wf;
        float wsss;
        vec3 disp = compute_spectral_ocean_wave(
            v_world_position.xz,
            sea_level_y,
            u_sim_time,
            sea_level_y,
            u_wind_dir,
            u_ocean_swell_amp,
            u_ocean_steepness,
            u_ocean_rogue_amp,
            wn,
            wf,
            wsss);
        VERTEX += disp;
        v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        v_wave_normal = wn;
        v_wave_foam = wf;
        v_wave_sss = wsss;
    }
}

void fragment() {
    // True unsunk surface elevation arrives in v_uv.y (eliminates fake lakes in sunk dry inland hollows).
    bool is_water = (v_uv.y < sea_level_y);
    float cam_dist = length(v_world_position - CAMERA_POSITION_WORLD);
    // A cloud shadow only takes away sunlight: no cloud darkening on a face that is turned away from the sun.
    float cloud_shade = cloud_shadow_at(v_world_position) * smoothstep(0.0, 0.25, dot(normalize(v_normal), normalize(u_sun_direction)));
    vec3 n = normalize(v_normal);

    vec3 col;
    vec3 water_emission = vec3(0.0);
    if (is_water) {
        // Spectral wave normal blended with directional shimmer
        float t = TIME * 0.45;
        vec2 wp = v_world_position.xz;
        float w1 = cos(dot(wp, vec2(0.89, 0.45)) * 0.12 + t);
        float w2 = cos(dot(wp, vec2(-0.62, 0.78)) * 0.19 + t * 0.83);
        vec3 water_n = normalize(v_wave_normal + vec3((w1 + w2) * 0.025, 0.0, (w1 - w2) * 0.025));
        NORMAL = (VIEW_MATRIX * vec4(water_n, 0.0)).xyz;

        vec3 view_ray = normalize(v_world_position - CAMERA_POSITION_WORLD);
        float cos_view = clamp(dot(-view_ray, water_n), 0.0, 1.0);
        float fresnel = 0.02 + 0.98 * pow(1.0 - cos_view, 5.0);
        vec3 reflect_ray = reflect(view_ray, water_n);
        vec3 sky_reflection = mix(u_sky_horizon_color.rgb, u_sky_top_color.rgb, smoothstep(0.0, 0.6, max(reflect_ray.y, 0.0)));
        float mountain_band = 1.0 - smoothstep(0.01, 0.14, max(reflect_ray.y, 0.0));
        sky_reflection = mix(sky_reflection, u_sky_horizon_color.rgb * vec3(0.46, 0.54, 0.64), mountain_band * 0.55);
        if (reflect_ray.y > 0.03) {
            float t_cloud = max(0.0, (u_cloud_altitude - v_world_position.y) / reflect_ray.y);
            if (t_cloud < 3200.0) {
                vec2 cloud_hit_xz = v_world_position.xz + reflect_ray.xz * t_cloud + u_cloud_wind_offset.xz;
                float refl_col = cloud_column(cloud_hit_xz, u_cloud_coverage);
                float refl_fade = 1.0 - smoothstep(700.0, 2800.0, t_cloud);
                vec3 cloud_refl_col = mix(vec3(0.78, 0.84, 0.94), u_sun_color.rgb, 0.18);
                sky_reflection = mix(sky_reflection, cloud_refl_col, smoothstep(0.05, 0.55, refl_col) * refl_fade * 0.72);
            }
        }
        float sun_align = max(dot(reflect_ray, normalize(u_sun_direction)), 0.0);
        vec3 sun_reflection = u_sun_color.rgb * (pow(sun_align, 72.0) * 1.15 + pow(sun_align, 20.0) * 0.18) * (1.0 - cloud_shade * 0.85);
        float reflect_w = clamp(fresnel * u_sky_reflection_strength, 0.0, 0.95);

        vec3 sss_glow = vec3(0.06, 0.62, 0.66) * (v_wave_sss * 0.35);
        vec3 base_sea = water_color.rgb * (1.0 - reflect_w * 0.85) + sss_glow;
        col = mix(base_sea, vec3(0.90, 0.96, 1.0), v_wave_foam * 0.80);
        water_emission = water_color.rgb * 0.05 + sss_glow * 0.45 + sky_reflection * reflect_w + sun_reflection;
        ROUGHNESS = mix(0.20, 0.70, v_wave_foam);
        METALLIC = 0.02;
        SPECULAR = 0.52;
    } else {
        float slope = 1.0 - clamp(n.y, 0.0, 1.0);
        float frost = clamp(v_color.a, 0.0, 1.0);
        float turf = clamp(v_uv.x, 0.0, 1.0);

        // Meadow and steppe palette (same harmonies as voxel_terrain.gdshader)
        float macro_meadow = terrain_fbm2D(v_world_position.xz * 0.042);
        float macro_biome = terrain_fbm2D(v_world_position.xz * 0.011 + vec2(3.7, -5.2));
        float mid_tuft = terrain_fbm2D(v_world_position.xz * 0.12 + vec2(11.3, 4.7));
        vec3 lush = mix(vec3(0.08, 0.21, 0.08), vec3(0.16, 0.34, 0.11), smoothstep(0.18, 0.62, macro_meadow));
        lush = mix(lush, vec3(0.28, 0.41, 0.14), smoothstep(0.42, 0.85, macro_meadow * 0.55 + mid_tuft * 0.45));
        float cold_cure = smoothstep(0.0, max(u_frost_freeze_index, 0.01), frost);
        float dryness = clamp(max(u_steppe_aridity, cold_cure * 0.92) + (macro_meadow - 0.5) * 0.55 + (mid_tuft - 0.5) * 0.30, 0.0, 1.0);
        vec3 steppe = mix(vec3(0.27, 0.30, 0.13), vec3(0.45, 0.34, 0.11), smoothstep(0.30, 0.66, dryness));
        steppe = mix(steppe, vec3(0.53, 0.42, 0.18), smoothstep(0.62, 0.95, dryness) * (0.45 + mid_tuft * 0.55));
        vec3 grass = mix(lush, steppe, smoothstep(0.22, 0.60, dryness));

        // Rock: the same material colour and patina rule as the near terrain, plus craggy ridge/crevice relief.
        vec3 rock = weathered_rock_albedo(v_color.rgb, macro_biome) * mix(0.84, 1.10, mid_tuft);
        rock = (n.y >= 0.85)
            ? apply_surface_tone(rock, v_world_position, 0.0)
            : apply_surface_tone_sloped(rock, v_world_position, 0.0, smoothstep(0.35, 0.85, n.y));
        float far_ridge = 1.0 - abs(terrain_fbm2D(v_world_position.xz * 0.075 + vec2(v_world_position.y * 0.06)) * 2.0 - 1.0);
        float far_crevice = 1.0 - smoothstep(0.0, 0.22, far_ridge);
        rock *= mix(1.0, 0.72, far_crevice * smoothstep(0.18, 0.55, slope));

        float rock_w = max(1.0 - turf, smoothstep(0.30, 0.55, slope));
        // Crisp dirt patch breakup & edge detail around brown dirt patches on grass (REQ-VIS-01)
        float fine_patch = smooth_noise2D(v_world_position.xz * 0.85 + vec2(3.1, 7.4));
        float turf_patch_w = smoothstep(0.36, 0.56, clamp(turf + (mid_tuft - 0.5) * 0.34 + (fine_patch - 0.5) * 0.18, 0.0, 1.0));
        float dirt_patch_w = (1.0 - turf_patch_w) * (1.0 - rock_w);
        float dirt_edge_ring = clamp(4.0 * turf_patch_w * (1.0 - turf_patch_w), 0.0, 1.0) * (1.0 - rock_w);
        vec3 dirt_patch_col = apply_surface_tone(vec3(0.32, 0.23, 0.14) * mix(0.82, 1.16, fine_patch), v_world_position, 0.0);
        dirt_patch_col *= mix(1.0, 0.82, dirt_edge_ring * 0.65);
        vec3 ground_col = mix(dirt_patch_col, grass, turf_patch_w);
        col = mix(ground_col, rock, rock_w);
        // Scree apron where grass meets rock
        col = mix(col, vec3(0.38, 0.35, 0.31), smoothstep(0.16, 0.30, slope) * (1.0 - smoothstep(0.30, 0.50, slope)) * 0.55);

        // Sandy shore (use true elevation v_uv.y so sunk skirt rings do not paint upland hills sandy)
        float shore_blend = 1.0 - smoothstep(sea_level_y + 0.5, sea_level_y + 3.0, v_uv.y);
        col = mix(col, mix(v_color.rgb, vec3(0.52, 0.47, 0.36), 0.6), shore_blend * (1.0 - smoothstep(0.18, 0.35, slope)));

        // Slope- and temperature-coupled snow (Core frost index)
        float snow_thermal = clamp((frost - u_frost_freeze_index) / max(1.0 - u_frost_freeze_index, 0.001), 0.0, 1.0);
        float snow_hold = smoothstep(u_snow_shed_cos, u_snow_hold_cos, n.y);
        float snow_patch = terrain_fbm2D(v_world_position.xz * 0.06 + vec2(v_world_position.y * 0.05));
        float snow_w = smoothstep(0.25, 0.55, snow_thermal * snow_hold + (snow_patch - 0.5) * 0.5);
        vec3 snow_col = mix(vec3(0.72, 0.80, 0.93), vec3(0.90, 0.93, 0.97), smoothstep(0.3, 0.7, mid_tuft));
        col = mix(col, snow_col, snow_w);

        // Distance-adaptive multi-octave rock relief + dual-layer ground/dirt-patch bump mapping (REQ-VIS-01 & REQ-VIS-02)
        float far_bump_fade = (1.0 - smoothstep(260.0, 1800.0, cam_dist)) * (1.0 - snow_w * 0.65);
        if (far_bump_fade > 0.01) {
            float eps_f = mix(0.65, 2.2, smoothstep(140.0, 900.0, cam_dist));
            vec3 perturbed_n = n;
            if (rock_w > 0.05) {
                float rh0 = far_rock_relief_height(v_world_position.xz, v_world_position.y);
                float rhx = far_rock_relief_height(v_world_position.xz + vec2(eps_f, 0.0), v_world_position.y);
                float rhz = far_rock_relief_height(v_world_position.xz + vec2(0.0, eps_f), v_world_position.y);
                perturbed_n = normalize(perturbed_n - vec3((rhx - rh0) / eps_f, 0.0, (rhz - rh0) / eps_f) * (0.62 * rock_w * far_bump_fade));
            }
            float ground_w = 1.0 - rock_w;
            if (ground_w > 0.05) {
                float gh0 = far_ground_dual_height(v_world_position.xz, dirt_patch_w, dirt_edge_ring);
                float ghx = far_ground_dual_height(v_world_position.xz + vec2(eps_f, 0.0), dirt_patch_w, dirt_edge_ring);
                float ghz = far_ground_dual_height(v_world_position.xz + vec2(0.0, eps_f), dirt_patch_w, dirt_edge_ring);
                float g_amp = mix(0.32, 0.52, dirt_patch_w) * (1.0 + dirt_edge_ring * 0.35) * ground_w * far_bump_fade;
                perturbed_n = normalize(perturbed_n - vec3((ghx - gh0) / eps_f, 0.0, (ghz - gh0) / eps_f) * g_amp);
            }
            NORMAL = (VIEW_MATRIX * vec4(perturbed_n, 0.0)).xyz;
        }

        ROUGHNESS = mix(mix(0.88, 0.96, slope), 0.58, snow_w);
        METALLIC = 0.0;
        SPECULAR = 0.14;
    }

    // Cloud shadows, storm wetness & Rayleigh/Mie sun-angle aerial perspective
    if (!is_water && u_storm_wetness > 0.001) {
        col *= mix(1.0, 0.72, u_storm_wetness);
        ROUGHNESS = mix(ROUGHNESS, 0.22, u_storm_wetness * 0.75);
    }
    col *= mix(1.04, 0.68, cloud_shade);
    col = mix(col, col * vec3(0.90, 0.95, 1.08), cloud_shade * 0.5);
    vec3 view_dir_h = normalize(v_world_position - CAMERA_POSITION_WORLD);
    float mie_cos = max(dot(view_dir_h, normalize(u_sun_direction)), 0.0);
    float mie_halo = pow(mie_cos, 6.0) * smoothstep(25.0, 400.0, cam_dist) * (1.0 - u_storm_wetness * 0.65);
    vec3 hazed = apply_aerial_haze(col, cam_dist, v_world_position.y, sea_level_y);
    hazed = mix(hazed, vec3(0.98, 0.84, 0.64), mie_halo * 0.28);
    ALBEDO = hazed;
    EMISSION = apply_aerial_haze(water_emission, cam_dist, v_world_position.y, sea_level_y) * float(is_water);
}
