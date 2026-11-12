shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Project Chimera — Far-LOD Horizon Mountain Impostor Shader
// Renders distant geological landmarks outside the 8-chunk (128m) active voxel streaming radius.
// Smoothly cross-fades at the chunk boundary (112m - 144m) and blends into atmospheric horizon haze.

uniform vec4 base_rock_color : source_color = vec4(0.38, 0.40, 0.44, 1.0);
uniform vec4 snow_cap_color : source_color = vec4(0.88, 0.92, 0.98, 1.0);
uniform vec4 fog_haze_color : source_color = vec4(0.68, 0.78, 0.88, 1.0);
uniform float fade_near = 112.0;
uniform float fade_far = 144.0;
uniform float max_visibility_distance = 600.0;
uniform float snow_altitude_threshold = 85.0;

varying vec3 v_world_pos;
varying vec3 v_normal;

// 4x4 Ordered Bayer Matrix for screen-door transparency without depth sorting artifacts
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

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
    float dist = length(v_world_pos - CAMERA_POSITION_WORLD);

    // 1. Chunk Boundary Cross-Fade (Screen-Door Bayer Dithering)
    // Chunks within 112m are rendered as full 3D voxels; impostor fades in between 112m and 144m
    float alpha = clamp((dist - fade_near) / (fade_far - fade_near), 0.0, 1.0);
    if (dist < fade_near || bayer4x4(FRAGCOORD.xy) > alpha) {
        discard;
    }

    // 2. Geological Altitude Layering (Base Stone vs High-Altitude Snow Cap)
    float snow_factor = clamp((v_world_pos.y - snow_altitude_threshold) / 20.0, 0.0, 1.0);
    vec3 surface_color = mix(base_rock_color.rgb, snow_cap_color.rgb, snow_factor);

    // 3. Slope-Based Rock Stratification Accent
    float slope = clamp(dot(v_normal, vec3(0.0, 1.0, 0.0)), 0.0, 1.0);
    surface_color = mix(surface_color * 0.75, surface_color, slope);

    // 4. Atmospheric Horizon Haze Distance Fog Integration
    float haze_factor = clamp((dist - fade_far) / (max_visibility_distance - fade_far), 0.0, 0.82);
    vec3 final_color = mix(surface_color, fog_haze_color.rgb, haze_factor);

    ALBEDO = final_color;
    ROUGHNESS = 0.90;
    METALLIC = 0.05;
}
