shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Universal Voxel Shader
// Integrates DF Material Albedo, Planckian Thermal Emission,
// Bioluminescent Glow, Continuous Chromatic Adaptation,
// GPU-based Z-Level Slicing, and 4x4 Bayer-Dithered Ray Roof Cutaway.

uniform vec4 global_ambient_color : source_color = vec4(0.2, 0.25, 0.35, 1.0);
uniform float chromatic_adaptation : hint_range(0.0, 1.0) = 0.0;
uniform float bioluminescence_boost : hint_range(0.0, 5.0) = 2.0;
uniform float grid_line_intensity : hint_range(0.0, 1.0) = 0.08;

// --- Z-Level Slicing & Cap Darkening ---
uniform float u_slice_y = 256.0;
uniform float u_slice_cap_darkness : hint_range(0.0, 1.0) = 0.28;

// --- Bayer-Dithered Roof & Front-Wall Cutaway ---
uniform vec3 u_focus_pos = vec3(0.0, -1000.0, 0.0);
uniform float u_focus_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_focus_radius = 12.0;
uniform float u_focus_height = 10.0;
uniform vec3 u_camera_pos = vec3(0.0, 0.0, 0.0);

varying vec3 v_world_position;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;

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
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
}

void fragment() {
    // 1. Z-Level Slice Discard (Instantaneous 60fps GPU Slicing)
    if (v_world_position.y > u_slice_y) {
        discard;
    }

    // 2. Spectator-Style Camera-to-Pawn Ray Roof & Front-Wall Cutaway
    if (u_focus_alpha > 0.01) {
        float eye_level_y = u_focus_pos.y + 1.25;
        // Strictly protect floor and ground beneath feet from disappearing
        if (v_world_position.y > eye_level_y && v_world_position.y < u_focus_pos.y + u_focus_height) {
            vec3 target = u_focus_pos + vec3(0.0, 0.75, 0.0);
            vec3 cam_to_target = target - u_camera_pos;
            float dist_to_target = length(cam_to_target);
            vec3 view_dir = cam_to_target / max(0.001, dist_to_target);

            vec3 cam_to_frag = v_world_position - u_camera_pos;
            float along_ray = dot(cam_to_frag, view_dir);

            // Dissolve front walls & ceilings between camera and pawn; preserve back walls
            if (along_ray > 0.0 && along_ray < dist_to_target + 0.45) {
                vec3 closest_pt = u_camera_pos + view_dir * clamp(along_ray, 0.0, dist_to_target);
                float tube_dist = length((v_world_position - closest_pt) * vec3(1.0, 0.65, 1.0));
                
                if (tube_dist < u_focus_radius) {
                    float opacity = clamp(tube_dist / u_focus_radius, 0.15, 1.0);
                    if (opacity < bayer4x4(FRAGCOORD.xy)) {
                        discard; // Bayer dither dissolve
                    }
                }
            }
        }
    }

    // Base albedo from vertex color RGB (Material albedo modulated by thermal radiation)
    vec3 base_color = v_vertex_color.rgb;

    // Identify warm earthy surface soils (Loam, Silt, Sand, Clay, Peat, Humus) in linear color space (R significantly > B)
    bool is_soil = (v_vertex_color.r > 0.035 && v_vertex_color.r > v_vertex_color.b * 1.22 && v_vertex_color.b < 0.45);

    // Lush meadow grass tint on upward-facing soil/ground faces
    if (v_normal.y > 0.7 && v_world_position.y <= u_slice_y - 0.5) {
        if (is_soil) {
            vec3 grass_tint = vec3(0.14, 0.42, 0.08);
            // Subtle natural color variation based on world position
            float hash = fract(sin(dot(v_world_position.xz, vec2(12.9898, 78.233))) * 43758.5453);
            grass_tint += (hash - 0.5) * 0.03;
            base_color = mix(base_color, grass_tint, 0.85);
        }
    }

    // Dark cap on sliced horizontal faces at slice level to reveal floorplans!
    if (v_normal.y > 0.8 && v_world_position.y > u_slice_y - 0.5) {
        base_color *= u_slice_cap_darkness;
    }

    // --- Tactile Voxel Shading: Bevel Chamfers, Grout Seams & Masonry Bricks ---
    vec2 block_uv = fract(v_uv);
    vec2 edge_dist = min(block_uv, 1.0 - block_uv);
    float min_edge = min(edge_dist.x, edge_dist.y);

    // 1. Crisp Outer Grout Seam (Delineates every individual 1x1 block)
    float grout = smoothstep(0.0, 0.045, min_edge);
    base_color *= mix(0.68, 1.0, grout);

    // 2. Tactile Chamfer Bevel: Directional edge shading gives 3D depth to flat block faces
    float bevel_shade = smoothstep(0.045, 0.16, min_edge);
    float bevel = mix(0.82, 1.0, bevel_shade);
    base_color *= bevel;

    // 3. Stone Masonry & Fortification Brickwork on Non-Soil Faces
    if (!is_soil && abs(v_normal.y) < 0.7) {
        // Vertical stone cliffs & fort walls: 2:1 running bond brick mortar pattern
        vec2 brick_uv = v_uv * vec2(1.0, 2.0); // 2 bricks per vertical meter
        float row = floor(brick_uv.y);
        brick_uv.x += mod(row, 2.0) * 0.5; // Staggered running bond
        vec2 b_frac = fract(brick_uv);
        vec2 b_dist = min(b_frac, 1.0 - b_frac);
        float b_min = min(b_dist.x, b_dist.y);
        float mortar = smoothstep(0.0, 0.06, b_min);
        base_color *= mix(0.72, 1.0, mortar);
    }

    // 4. Subtle Surface Micro-Grain Noise (eliminates flat plastic look)
    float grain = fract(sin(dot(floor(v_world_position) + block_uv * 16.0, vec3(12.9898, 78.233, 45.164))) * 43758.5453);
    base_color *= (0.94 + grain * 0.12);

    // Ensure outward world-space normal is preserved when cull_disabled flips backfaces
    vec3 view_normal = (VIEW_MATRIX * vec4(normalize(v_normal), 0.0)).xyz;
    NORMAL = FRONT_FACING ? view_normal : -view_normal;

    // Continuous Chromatic Adaptation: pawns and terrain blend subtly into ambient palette
    vec3 adapted_albedo = mix(base_color, global_ambient_color.rgb, chromatic_adaptation * 0.3);
    ALBEDO = adapted_albedo;

    // Bioluminescence & Thermal Incandescent Glow encoded in Vertex Color Alpha
    float emission_strength = v_vertex_color.a * bioluminescence_boost;
    EMISSION = base_color * emission_strength;

    // Physical material surface response
    ROUGHNESS = 0.85;
    METALLIC = 0.04;
}
