shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Horizon Terrain Skirt & Far-LOD Heightfield Shader
// Far terrain with the same climate rules as voxel_terrain.gdshader: steppe grass, slope-coupled snow from the
// Core frost index (vertex colour alpha), drifting cloud shadows, and blue-violet aerial perspective.
// Vertex data: COLOR.rgb = ground class colour, COLOR.a = frost index [0..1], UV.x = turf weight [0..1].

uniform vec4 water_color : source_color = vec4(0.07, 0.25, 0.38, 1.0);
uniform float sea_level_y = 56.0;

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

varying vec3 v_world_position;
varying vec3 v_normal;
varying vec4 v_color;
varying vec2 v_uv;

float hash2D_smooth(vec2 p) {
    vec2 k = vec2(0.3183099, 0.3678794);
    p = p * k + k.yx;
    return fract(16.0 * k.x * fract(p.x * p.y * (p.x + p.y)));
}

float smooth_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hash2D_smooth(i);
    float b = hash2D_smooth(i + vec2(1.0, 0.0));
    float c = hash2D_smooth(i + vec2(0.0, 1.0));
    float d = hash2D_smooth(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float terrain_fbm2D(vec2 p) {
    float v = 0.0;
    float amp = 0.5;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    v += amp * smooth_noise2D(p); p = rot * p * 2.03; amp *= 0.5;
    v += amp * smooth_noise2D(p); p = rot * p * 2.01; amp *= 0.5;
    v += amp * smooth_noise2D(p);
    return v;
}

// --- Cloud field copy (must stay equal to volumetric_clouds.gdshader) ---
float cloud_hash3D(vec3 p) {
    p = fract(p * 0.3183099 + vec3(0.1, 0.2, 0.3));
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float cloud_noise3D(vec3 x) {
    vec3 p = floor(x);
    vec3 w = fract(x);
    vec3 u = w * w * (3.0 - 2.0 * w);
    return mix(
        mix(mix(cloud_hash3D(p), cloud_hash3D(p + vec3(1.0, 0.0, 0.0)), u.x),
            mix(cloud_hash3D(p + vec3(0.0, 1.0, 0.0)), cloud_hash3D(p + vec3(1.0, 1.0, 0.0)), u.x), u.y),
        mix(mix(cloud_hash3D(p + vec3(0.0, 0.0, 1.0)), cloud_hash3D(p + vec3(1.0, 0.0, 1.0)), u.x),
            mix(cloud_hash3D(p + vec3(0.0, 1.0, 1.0)), cloud_hash3D(p + vec3(1.0, 1.0, 1.0)), u.x), u.y),
        u.z);
}

float cloud_fbm3D(vec3 p) {
    float f = 0.0;
    float amp = 0.5;
    mat3 m = mat3(vec3(0.00, 0.80, 0.60), vec3(-0.80, 0.36, -0.48), vec3(-0.60, -0.48, 0.64));
    f += amp * cloud_noise3D(p); p = m * p * 2.02; amp *= 0.5;
    f += amp * cloud_noise3D(p); p = m * p * 2.03; amp *= 0.5;
    f += amp * cloud_noise3D(p); p = m * p * 2.01; amp *= 0.5;
    f += amp * cloud_noise3D(p);
    return f;
}

float cloud_shadow_at(vec3 world_pos) {
    vec3 sun_dir = normalize(u_sun_direction);
    if (sun_dir.y < 0.05) return 0.0;
    float mid_y = u_cloud_altitude + u_cloud_thickness * 0.45;
    if (world_pos.y >= mid_y) return 0.0;
    vec3 p = world_pos + sun_dir * ((mid_y - world_pos.y) / sun_dir.y) + u_cloud_wind_offset;
    float macro_shape = cloud_fbm3D(p * vec3(0.0028, 0.0055, 0.0028));
    float cov = clamp(u_cloud_coverage, 0.25, 0.88);
    float threshold = mix(0.56, 0.30, cov);
    return smoothstep(threshold, threshold + 0.14, macro_shape - 0.07);
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = NORMAL;
    v_color = COLOR;
    v_uv = UV;
}

void fragment() {
    bool is_water = (v_world_position.y <= sea_level_y + 0.5);
    float cam_dist = length(v_world_position - CAMERA_POSITION_WORLD);
    float cloud_shade = cloud_shadow_at(v_world_position);
    vec3 n = normalize(v_normal);

    vec3 col;
    if (is_water) {
        // Wind ripple shimmer in the distance
        float t = TIME * 0.5;
        float wave = sin(v_world_position.x * 0.15 + t) * cos(v_world_position.z * 0.15 + t * 0.8) * 0.05;
        NORMAL = (VIEW_MATRIX * vec4(normalize(n + vec3(wave, 0.0, wave)), 0.0)).xyz;

        col = water_color.rgb;
        ROUGHNESS = 0.10;
        METALLIC = 0.02;
        SPECULAR = 0.5;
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

        // Rock: strata bands and regional mineral warmth
        float strata = sin(v_world_position.y * 0.9 + terrain_fbm2D(v_world_position.xz * 0.02) * 5.0) * 0.5 + 0.5;
        vec3 rock = mix(vec3(0.17, 0.14, 0.13), vec3(0.36, 0.29, 0.24), strata * 0.6 + mid_tuft * 0.4);
        rock *= mix(vec3(0.90, 0.94, 1.00), vec3(1.10, 0.98, 0.86), smoothstep(0.25, 0.78, macro_biome));

        float rock_w = max(1.0 - turf, smoothstep(0.30, 0.55, slope));
        col = mix(grass, rock, rock_w);
        // Scree apron where grass meets rock
        col = mix(col, vec3(0.38, 0.35, 0.31), smoothstep(0.16, 0.30, slope) * (1.0 - smoothstep(0.30, 0.50, slope)) * 0.55);

        // Sandy shore
        float shore_blend = 1.0 - smoothstep(sea_level_y + 0.5, sea_level_y + 3.0, v_world_position.y);
        col = mix(col, mix(v_color.rgb, vec3(0.52, 0.47, 0.36), 0.6), shore_blend * (1.0 - smoothstep(0.18, 0.35, slope)));

        // Slope- and temperature-coupled snow (Core frost index)
        float snow_thermal = clamp((frost - u_frost_freeze_index) / max(1.0 - u_frost_freeze_index, 0.001), 0.0, 1.0);
        float snow_hold = smoothstep(u_snow_shed_cos, u_snow_hold_cos, n.y);
        float snow_patch = terrain_fbm2D(v_world_position.xz * 0.06 + vec2(v_world_position.y * 0.05));
        float snow_w = smoothstep(0.25, 0.55, snow_thermal * snow_hold + (snow_patch - 0.5) * 0.5);
        vec3 snow_col = mix(vec3(0.72, 0.80, 0.93), vec3(0.90, 0.93, 0.97), smoothstep(0.3, 0.7, mid_tuft));
        col = mix(col, snow_col, snow_w);

        ROUGHNESS = mix(mix(0.88, 0.96, slope), 0.58, snow_w);
        METALLIC = 0.0;
        SPECULAR = 0.14;
    }

    // Cloud shadows and aerial perspective
    col *= mix(1.04, 0.68, cloud_shade);
    col = mix(col, col * vec3(0.90, 0.95, 1.08), cloud_shade * 0.5);
    float aerial_haze = (1.0 - exp(-max(cam_dist - 96.0, 0.0) * 0.0012)) * 0.30;
    vec3 horizon_sky = mix(vec3(0.44, 0.56, 0.78), vec3(0.56, 0.66, 0.84), smoothstep(sea_level_y, sea_level_y + 64.0, v_world_position.y));
    ALBEDO = mix(col, horizon_sky, clamp(aerial_haze, 0.0, 0.30));
}
