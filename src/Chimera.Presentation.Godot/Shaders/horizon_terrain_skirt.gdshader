shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Horizon Terrain Skirt & Far-LOD Heightfield Shader
// Provides seamless aerial perspective and natural lighting across distant terrain.

uniform vec4 water_color : source_color = vec4(0.10, 0.30, 0.52, 1.0);
uniform float sea_level_y = 56.0;

varying vec3 v_world_position;
varying vec3 v_normal;
varying vec4 v_color;

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = NORMAL;
    v_color = COLOR;
}

void fragment() {
    bool is_water = (v_world_position.y <= sea_level_y + 0.5);

    if (is_water) {
        // Subtle water surface shimmer in distance
        float t = TIME * 0.5;
        float wave = sin(v_world_position.x * 0.15 + t) * cos(v_world_position.z * 0.15 + t * 0.8) * 0.05;
        vec3 perturbed_n = normalize(v_normal + vec3(wave, 0.0, wave));
        NORMAL = perturbed_n;

        ALBEDO = water_color.rgb;
        ROUGHNESS = 0.08;
        METALLIC = 0.04;
        SPECULAR = 0.8;
    } else {
        // Natural mountain terrain shading with subtle slope-based rock tint
        float slope = 1.0 - clamp(v_normal.y, 0.0, 1.0);
        vec3 rock_tint = vec3(0.48, 0.46, 0.44);
        vec3 terrain_col = mix(v_color.rgb, rock_tint, smoothstep(0.35, 0.75, slope));

        ALBEDO = terrain_col;
        ROUGHNESS = mix(0.85, 0.95, slope);
        METALLIC = 0.0;
        SPECULAR = 0.15;
    }
}
