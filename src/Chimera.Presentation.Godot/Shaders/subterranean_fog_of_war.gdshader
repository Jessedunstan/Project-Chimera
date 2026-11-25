shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Project Chimera - 3D Subterranean Fog of War & Anti-Cheat Cutaway Occlusion Shader
// State 0 (Undiscovered): Deep pitch-black cutaway stone (#08080A). Anti-cheat prevents scouting unmined caverns.
// State 1 (ExploredFog): Muted desaturated stone patina, memory of explored terrain without live visibility.
// State 2 (ActiveLineOfSight): Full vibrant vertex colors, natural rock strata, tactile seams, and live lighting.

uniform vec4 global_ambient_color : source_color = vec4(0.2, 0.25, 0.35, 1.0);
uniform float chromatic_adaptation : hint_range(0.0, 1.0) = 0.0;
uniform float bioluminescence_boost : hint_range(0.0, 5.0) = 2.0;

// --- Z-Level Slicing & Cap Darkening ---
uniform float u_slice_y = 256.0;
uniform float u_slice_cap_darkness : hint_range(0.0, 1.0) = 0.38;

// --- 3D Subterranean Fog of War & Occlusion Mask ---
uniform sampler3D u_fog_mask : filter_nearest;
uniform vec3 u_fog_world_min = vec3(-32.0, 0.0, -32.0);
uniform vec3 u_fog_world_max = vec3(32.0, 48.0, 32.0);
uniform bool u_fog_enabled = true;
uniform bool u_debug_reveal_all = false;

varying vec3 v_world_position;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
}

void fragment() {
    // 1. Instantaneous GPU Z-Level Slicing Discard
    if (v_world_position.y > u_slice_y + 0.02) {
        discard;
    }

    // 2. Sample 3D Fog of War discovery state
    float fog_state = 1.0; // Default active if out of bounds or disabled
    if (u_fog_enabled && !u_debug_reveal_all) {
        vec3 fog_uv = (v_world_position - u_fog_world_min) / (u_fog_world_max - u_fog_world_min);
        if (fog_uv.x >= 0.0 && fog_uv.x <= 1.0 &&
            fog_uv.y >= 0.0 && fog_uv.y <= 1.0 &&
            fog_uv.z >= 0.0 && fog_uv.z <= 1.0) {
            fog_state = texture(u_fog_mask, fog_uv).r;
        } else {
            fog_state = 0.0; // Out of bounds is undiscovered pitch black
        }
    }

    // Base albedo from vertex color RGB
    vec3 base_color = v_vertex_color.rgb;

    // Tactile Voxel Shading: Apply chamfer bevels and grout seams ONLY to worked masonry or structural blocks
    // Natural soil, clay, sediment, and smooth dual contoured terrain preserve continuous albedo
    if (abs(v_normal.y) > 0.95 || abs(v_normal.x) > 0.95 || abs(v_normal.z) > 0.95) {
        vec2 block_uv = fract(v_uv);
        vec2 edge_dist = min(block_uv, 1.0 - block_uv);
        float min_edge = min(edge_dist.x, edge_dist.y);

        // Subtle grout seam on strict planar faces
        float grout = smoothstep(0.0, 0.035, min_edge);
        base_color *= mix(0.85, 1.0, grout);
    }

    // Natural rock strata striations
    if (abs(v_normal.y) < 0.7) {
        float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
        float strata_band = smoothstep(-0.2, 0.2, strata);
        vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
        base_color = mix(base_color, base_color * strata_tint, 0.35);
    }

    // Dark cap on sliced horizontal faces at slice level to reveal floorplans
    if (v_normal.y > 0.8 && v_world_position.y > u_slice_y - 0.5) {
        base_color *= u_slice_cap_darkness;
    }

    vec3 view_normal = (VIEW_MATRIX * vec4(normalize(v_normal), 0.0)).xyz;
    NORMAL = view_normal;

    // State 0: Undiscovered (< 0.25) -> Deep pitch-black cutaway stone (#08080A)
    // Anti-Cheat: Slicing into a mountain cannot scout hidden ore veins or subterranean hollow chambers!
    if (fog_state < 0.25) {
        ALBEDO = vec3(0.03137, 0.03137, 0.03922); // #08080A Pitch-Black Cutaway Stone
        EMISSION = vec3(0.0);
        ROUGHNESS = 0.98;
        METALLIC = 0.0;
    }
    // State 1: Explored Fog (0.25 <= fog_state < 0.75) -> Muted desaturated stone patina
    else if (fog_state < 0.75) {
        float lum = dot(base_color, vec3(0.299, 0.587, 0.114));
        vec3 patina = vec3(lum * 0.85, lum * 0.90, lum * 1.05); // Cool desaturated subterranean patina
        base_color = mix(patina, base_color, 0.22) * 0.45;
        ALBEDO = base_color;
        EMISSION = vec3(0.0);
        ROUGHNESS = 0.92;
        METALLIC = 0.02;
    }
    // State 2: Active Line of Sight (fog_state >= 0.75) -> Full color and bioluminescence
    else {
        vec3 adapted_albedo = mix(base_color, global_ambient_color.rgb, chromatic_adaptation * 0.25);
        ALBEDO = adapted_albedo;

        float emission_strength = v_vertex_color.a * bioluminescence_boost;
        EMISSION = base_color * emission_strength;

        ROUGHNESS = 0.82;
        METALLIC = 0.04;
    }
}
