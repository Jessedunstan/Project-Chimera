shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded;

// =============================================================================
// Project Chimera — 10-Stage Progressive Block Damage & Sub-Surface Parallax Shader
// =============================================================================
// Binds to targeted voxel box via MiningOverlayNode3D / VoxelFractureOverlayNode3D.
// Features:
// 1. 10 Discrete Stages (0..9) with continuous excavation strain progression.
// 2. Optical Sub-Surface Parallax Mapping: Fissure floor projects 3D depth into
//    the solid rock matrix based on the hero's view angle, eliminating flat sticker look.
// 3. Dual-Frequency Voronoi Rock Fissure Network with quantized 16x16 pixel-art texels.
// 4. Compressive Stress-Whitened Rock Chalk Rim & Deep Shadowed Crevice Core.
// 5. Native Dwarf Fortress Z-level Slicing Isolation (u_slice_y).
// =============================================================================

uniform int u_damage_stage : hint_range(0, 9) = 0;
uniform float u_excavation_progress : hint_range(0.0, 1.0) = 0.0;
uniform vec4 u_crack_color : source_color = vec4(0.03, 0.02, 0.02, 0.94);
uniform vec4 u_stress_edge_color : source_color = vec4(0.88, 0.84, 0.76, 0.65);
uniform float u_slice_y = 256.0;
uniform float u_parallax_depth : hint_range(0.0, 0.15) = 0.045;
uniform bool u_use_texture_atlas = false;
uniform sampler2D u_crack_atlas : source_color, filter_nearest;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_local_normal;
varying vec3 v_local_view;

// Deterministic 2D hash for procedural Voronoi rock fracture network
vec2 hash22(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xx + p3.yz) * p3.zy);
}

// Computes distance to nearest Voronoi cell border (fissure seam)
float voronoi_crack_distance(vec2 uv, float scale) {
    vec2 p = uv * scale;
    vec2 ip = floor(p);
    vec2 fp = fract(p);

    vec2 mg = vec2(0.0);
    vec2 mr = vec2(0.0);
    float md = 8.0;

    for (int j = -1; j <= 1; j++) {
        for (int i = -1; i <= 1; i++) {
            vec2 g = vec2(float(i), float(j));
            vec2 o = hash22(ip + g);
            // Quantize offsets slightly for authentic blocky Minecraft pixel-art aesthetic
            o = floor(o * 4.0) / 4.0;
            vec2 r = g + o - fp;
            float d = dot(r, r);
            if (d < md) {
                md = d;
                mr = r;
                mg = g;
            }
        }
    }

    md = 8.0;
    for (int j = -1; j <= 1; j++) {
        for (int i = -1; i <= 1; i++) {
            vec2 g = mg + vec2(float(i), float(j));
            vec2 o = hash22(ip + g);
            o = floor(o * 4.0) / 4.0;
            vec2 r = g + o - fp;
            if (dot(mr - r, mr - r) > 0.00001) {
                md = min(md, dot(0.5 * (mr + r), normalize(r - mr)));
            }
        }
    }
    return md;
}

void vertex() {
    v_local_pos = VERTEX;
    v_local_normal = NORMAL;
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;

    // View vector in local model space for sub-surface parallax ray projection
    vec3 cam_world = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    vec3 cam_local = (inverse(MODEL_MATRIX) * vec4(cam_world, 1.0)).xyz;
    v_local_view = normalize(cam_local - VERTEX);
}

void fragment() {
    // Respect Dwarf Fortress Z-level slicing plane
    if (v_world_pos.y > u_slice_y) {
        discard;
    }

    int stage = clamp(u_damage_stage, 0, 9);
    float stage_norm = float(stage + 1) / 10.0; // 0.1 at stage 0 -> 1.0 at stage 9

    // Sub-surface Parallax Vector: project local view vector onto face tangent plane
    vec3 n = normalize(v_local_normal);
    vec3 abs_n = abs(n);
    vec2 face_view_tangent = vec2(0.0);

    if (abs_n.x > 0.5) {
        // X-face: tangent plane is (Z, Y)
        face_view_tangent = vec2(v_local_view.z * sign(n.x), -v_local_view.y);
    } else if (abs_n.y > 0.5) {
        // Y-face: tangent plane is (X, Z)
        face_view_tangent = vec2(v_local_view.x, v_local_view.z * sign(n.y));
    } else {
        // Z-face: tangent plane is (X, Y)
        face_view_tangent = vec2(-v_local_view.x * sign(n.z), -v_local_view.y);
    }

    // Depth scales with damage stage: stage 0 is surface micro-fissure; stage 9 cuts deep into rock
    float effective_depth = u_parallax_depth * mix(0.25, 1.0, stage_norm);
    vec2 parallax_offset = face_view_tangent * effective_depth;

    // Quantize face UV to 16x16 texel grid matching canonical Minecraft 16x16 block resolution
    vec2 surface_uv = (floor(UV * 16.0) + 0.5) / 16.0;
    vec2 deep_uv = (floor((UV - parallax_offset) * 16.0) + 0.5) / 16.0;

    if (u_use_texture_atlas) {
        vec2 atlas_uv = vec2((surface_uv.x + float(stage)) / 10.0, surface_uv.y);
        vec4 tex = texture(u_crack_atlas, atlas_uv);
        if (tex.a < 0.05) {
            discard;
        }
        ALBEDO = tex.rgb;
        ALPHA = tex.a;
    } else {
        // Center-outward radial propagation:
        // Stage 0: micro-fractures strictly confined to center impact point (r < 0.22)
        // Stage 9: total spiderweb fracture spreading to all edges and corners (r < 0.95)
        vec2 centered_surf = surface_uv - vec2(0.5);
        vec2 centered_deep = deep_uv - vec2(0.5);
        float radial_dist_surf = length(centered_surf);
        float radial_dist_deep = length(centered_deep);

        float max_radius = mix(0.22, 0.92, stage_norm);
        if (radial_dist_surf > max_radius && radial_dist_deep > max_radius) {
            discard;
        }

        // Crack width widens progressively with stage [0..9]
        float primary_width = mix(0.038, 0.125, stage_norm);
        float secondary_width = stage >= 4 ? mix(0.015, 0.082, (float(stage - 3) / 6.0)) : 0.0;

        // Sample surface fracture seams
        float surf_p_seam = voronoi_crack_distance(surface_uv, 3.4);
        float surf_s_seam = voronoi_crack_distance(surface_uv + vec2(1.7, 3.1), 6.8);
        bool is_surf_p = surf_p_seam < primary_width && radial_dist_surf <= max_radius;
        bool is_surf_s = surf_s_seam < secondary_width && radial_dist_surf <= (max_radius * 0.88);

        // Sample deep sub-surface parallax fissure seams
        float deep_p_seam = voronoi_crack_distance(deep_uv, 3.4);
        float deep_s_seam = voronoi_crack_distance(deep_uv + vec2(1.7, 3.1), 6.8);
        bool is_deep_p = deep_p_seam < (primary_width * 0.82) && radial_dist_deep <= max_radius;
        bool is_deep_s = deep_s_seam < (secondary_width * 0.82) && radial_dist_deep <= (max_radius * 0.88);

        if (!is_surf_p && !is_surf_s && !is_deep_p && !is_deep_s) {
            discard;
        }

        // Determine sub-surface depth factor for optical depth cues
        float depth_factor = 0.0;
        if (is_deep_p || is_deep_s) {
            depth_factor = 0.85; // Looking into the shadowed sub-surface trench
        }

        // Chalky pulverized stress-whitening along outer rim
        float rim_factor = is_surf_p
            ? smoothstep(primary_width * 0.45, primary_width, surf_p_seam)
            : (is_surf_s ? smoothstep(secondary_width * 0.45, secondary_width, surf_s_seam) : 0.0);

        // Deep crevice floor is darker; rim is highlighted with crushed rock chalk dust
        vec3 base_crack = mix(u_crack_color.rgb, vec3(0.01, 0.01, 0.01), depth_factor * 0.6);
        vec3 final_rgb = mix(base_crack, u_stress_edge_color.rgb, rim_factor * 0.55);
        float final_alpha = mix(u_crack_color.a, u_stress_edge_color.a, rim_factor * 0.35);

        ALBEDO = final_rgb;
        ALPHA = clamp(final_alpha * (0.68 + 0.32 * stage_norm), 0.0, 0.98);
    }
}
