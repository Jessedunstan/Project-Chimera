shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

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
    if (v_world_position.y > u_slice_y + 0.02) {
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

    // Identify non-structural natural rock/soil materials vs construction timber/metals
    bool is_wood = (v_vertex_color.r > 0.50 && v_vertex_color.g > 0.35 && v_vertex_color.b > 0.20 && v_vertex_color.b < 0.35 && v_vertex_color.r > v_vertex_color.g * 1.25);
    bool is_adamantine = (v_vertex_color.b > 0.85 && v_vertex_color.g > 0.80 && v_vertex_color.r < 0.25);
    bool is_soil = (v_vertex_color.r > 0.035 && v_vertex_color.r > v_vertex_color.b * 1.22 && v_vertex_color.b < 0.45);
    bool is_bioluminescent = (v_vertex_color.a > 0.02);
    bool is_subterranean = (v_world_position.y < 14.0);

    // 1. Lush Emerald Meadow Grass on Upward-Facing Natural Ground (Surface only, non-bioluminescent)
    if (v_normal.y > 0.7 && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.5) {
        vec3 grass_base = vec3(0.18, 0.50, 0.12);
        vec3 grass_accent = vec3(0.24, 0.58, 0.16);
        float grass_noise = fract(sin(dot(v_world_position.xz, vec2(12.9898, 78.233))) * 43758.5453);
        vec3 grass_tint = mix(grass_base, grass_accent, grass_noise * 0.7);
        base_color = grass_tint;
    }
    // 2. Minecraft-Style Grass Side Fringe & Earthy Loam Under-Layer on Upper Surface Cliff Faces
    else if (abs(v_normal.y) < 0.7 && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean) {
        float local_y = fract(v_world_position.y);
        // Top 18% of vertical block face shows overhanging grass fringe
        if (local_y > 0.82 && v_world_position.y <= u_slice_y - 0.5) {
            vec3 fringe_grass = vec3(0.18, 0.48, 0.12);
            base_color = mix(base_color, fringe_grass, 0.85);
        } else {
            // Horizontal geological strata banding for sedimentary and metamorphic rock cliffs
            float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
            float strata_band = smoothstep(-0.2, 0.2, strata);
            vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
            base_color = mix(base_color, base_color * strata_tint, 0.40);
        }
    }
    else if (abs(v_normal.y) < 0.7 && !is_wood && !is_adamantine && !is_bioluminescent) {
        // Subterranean rock cliff strata banding without surface grass fringe
        float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
        float strata_band = smoothstep(-0.2, 0.2, strata);
        vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
        base_color = mix(base_color, base_color * strata_tint, 0.40);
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

    // 3. Natural Geological Rock Joint Striations on Cliff Faces
    if (!is_soil && abs(v_normal.y) < 0.7) {
        // Subtle vertical joint fractures and natural rock cleavage fissures (eliminates artificial brick tiling)
        float joint_noise = sin(v_world_position.x * 1.8 + v_world_position.z * 1.4) * 
                            cos(v_world_position.y * 0.35 + v_world_position.x * 0.6);
        float fissure = smoothstep(0.80, 0.96, joint_noise);
        base_color *= mix(1.0, 0.86, fissure);
    }

    // 4. Subtle Surface Micro-Grain Noise (eliminates flat plastic look)
    float grain = fract(sin(dot(floor(v_world_position), vec3(12.9898, 78.233, 45.164)) + dot(block_uv, vec2(26.65, 37.11))) * 43758.5453);
    base_color *= (0.94 + grain * 0.12);

    // Hardware backface culling (cull_back) guarantees only front faces are rasterized
    vec3 view_normal = (VIEW_MATRIX * vec4(normalize(v_normal), 0.0)).xyz;
    NORMAL = view_normal;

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
