shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded;

// =============================================================================
// Project Chimera — 10-Stage Progressive Block Damage & Sub-Surface Parallax Shader
// =============================================================================
// Binds to targeted voxel box via MiningOverlayNode3D.
// Features:
// 1. 10 Discrete Stages (0..9) with hierarchical branching fracture progression.
// 2. Anti-Bleed Isolation: Discards faces where adjacent neighbor blocks are solid (u_exposed_faces_mask).
// 3. Optical Sub-Surface Parallax Mapping: Fissure floor projects 3D depth into rock matrix.
// 4. Quantized 16x16 pixel-art texels matching canonical voxel aesthetics.
// 5. Compressive Stress-Whitened Rock Chalk Rim & Deep Shadowed Crevice Core.
// 6. Native Dwarf Fortress Z-level Slicing Isolation (u_slice_y).
// =============================================================================

uniform int u_damage_stage : hint_range(0, 9) = 0;
uniform float u_excavation_progress : hint_range(0.0, 1.0) = 0.0;
uniform int u_exposed_faces_mask = 63; // Bits: 0=+X, 1=-X, 2=+Y, 3=-Y, 4=+Z, 5=-Z
uniform vec4 u_crack_color : source_color = vec4(0.04, 0.03, 0.03, 0.96);
uniform vec4 u_stress_edge_color : source_color = vec4(0.92, 0.88, 0.80, 0.75);
uniform float u_slice_y = 256.0;
uniform float u_parallax_depth : hint_range(0.0, 0.15) = 0.040;
uniform bool u_use_texture_atlas = false;
uniform sampler2D u_crack_atlas : source_color, filter_nearest;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_local_normal;
varying vec3 v_local_view;

// Deterministic 2D hash for discrete pixel-art fracture patterns
float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

// Distance to a 2D line segment between point a and b
float dist_segment(vec2 p, vec2 a, vec2 b) {
    vec2 pa = p - a;
    vec2 ba = b - a;
    float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
    return length(pa - ba * h);
}

void vertex() {
    v_local_pos = VERTEX;
    v_local_normal = NORMAL;
    // Micro-bias outward to eliminate Z-fighting without expanding bounding box
    vec3 biased_vertex = VERTEX + NORMAL * 0.0015;
    v_world_pos = (MODEL_MATRIX * vec4(biased_vertex, 1.0)).xyz;

    // View vector in local model space for parallax ray projection
    vec3 cam_world = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    vec3 cam_local = (inverse(MODEL_MATRIX) * vec4(cam_world, 1.0)).xyz;
    v_local_view = normalize(cam_local - VERTEX);
}

void fragment() {
    // 1. Respect Dwarf Fortress Z-level slicing plane
    if (v_world_pos.y > u_slice_y) {
        discard;
    }

    // 2. Anti-Bleed Isolation: Discard faces that abut solid voxels
    vec3 n = normalize(v_local_normal);
    vec3 abs_n = abs(n);
    int face_bit = 0;
    if (abs_n.x > 0.5) {
        face_bit = (n.x > 0.0) ? 1 : 2; // +X (bit 0) or -X (bit 1)
    } else if (abs_n.y > 0.5) {
        face_bit = (n.y > 0.0) ? 4 : 8; // +Y (bit 2) or -Y (bit 3)
    } else {
        face_bit = (n.z > 0.0) ? 16 : 32; // +Z (bit 4) or -Z (bit 5)
    }

    if ((u_exposed_faces_mask & face_bit) == 0) {
        discard;
    }

    int stage = clamp(u_damage_stage, 0, 9);
    float stage_norm = float(stage + 1) / 10.0; // 0.1 at stage 0 -> 1.0 at stage 9

    // Sub-surface Parallax Vector: project local view vector onto face tangent plane
    vec2 face_view_tangent = vec2(0.0);
    if (abs_n.x > 0.5) {
        face_view_tangent = vec2(v_local_view.z * sign(n.x), -v_local_view.y);
    } else if (abs_n.y > 0.5) {
        face_view_tangent = vec2(v_local_view.x, v_local_view.z * sign(n.y));
    } else {
        face_view_tangent = vec2(-v_local_view.x * sign(n.z), -v_local_view.y);
    }

    float effective_depth = u_parallax_depth * mix(0.20, 1.0, stage_norm);
    vec2 parallax_offset = face_view_tangent * effective_depth;

    // Quantize to 16x16 pixel-art texel grid
    vec2 surface_uv = (floor(UV * 16.0) + 0.5) / 16.0;
    vec2 deep_uv = (floor((UV - parallax_offset) * 16.0) + 0.5) / 16.0;

    if (u_use_texture_atlas) {
        vec2 atlas_uv = vec2((surface_uv.x + float(stage)) / 10.0, surface_uv.y);
        vec4 tex = texture(u_crack_atlas, atlas_uv);
        if (tex.a < 0.05) discard;
        ALBEDO = tex.rgb;
        ALPHA = tex.a;
    } else {
        // =========================================================================
        // Authentic Hierarchical Branching Crack Network (Stages 0..9)
        // =========================================================================
        vec2 c = vec2(0.5, 0.5); // Impact center
        float r_surf = length(surface_uv - c);
        float r_deep = length(deep_uv - c);

        float max_reach = mix(0.18, 0.96, stage_norm);
        if (r_surf > max_reach && r_deep > max_reach) {
            discard;
        }

        // Crack line thickness scales with stage
        float crack_radius = mix(0.026, 0.075, stage_norm);
        float min_dist_surf = 10.0;
        float min_dist_deep = 10.0;

        // Center crater impact pit
        float pit_radius = mix(0.04, 0.14, stage_norm);
        min_dist_surf = min(min_dist_surf, max(0.0, r_surf - pit_radius));
        min_dist_deep = min(min_dist_deep, max(0.0, r_deep - pit_radius * 0.8));

        // Branch 1: Top-Right (North-East jagged arm)
        vec2 p1 = c + vec2(0.15, 0.12) * min(1.0, stage_norm * 1.5);
        vec2 p2 = p1 + vec2(0.18, 0.22) * min(1.0, stage_norm * 1.2);
        vec2 p3 = p2 + vec2(0.12, 0.14) * min(1.0, stage_norm * 1.0);
        min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, c, p1));
        min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, c, p1));
        if (stage >= 2) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, p1, p2));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, p1, p2));
        }
        if (stage >= 6) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, p2, p3));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, p2, p3));
        }

        // Branch 2: Bottom-Left (South-West jagged arm)
        vec2 q1 = c + vec2(-0.14, -0.16) * min(1.0, stage_norm * 1.5);
        vec2 q2 = q1 + vec2(-0.20, -0.15) * min(1.0, stage_norm * 1.2);
        vec2 q3 = q2 + vec2(-0.12, -0.16) * min(1.0, stage_norm * 1.0);
        min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, c, q1));
        min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, c, q1));
        if (stage >= 1) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, q1, q2));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, q1, q2));
        }
        if (stage >= 5) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, q2, q3));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, q2, q3));
        }

        // Branch 3: Top-Left (North-West arm)
        vec2 u1 = c + vec2(-0.16, 0.14) * min(1.0, stage_norm * 1.4);
        vec2 u2 = u1 + vec2(-0.18, 0.20) * min(1.0, stage_norm * 1.1);
        if (stage >= 3) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, c, u1));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, c, u1));
        }
        if (stage >= 7) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, u1, u2));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, u1, u2));
        }

        // Branch 4: Bottom-Right (South-East arm)
        vec2 v1 = c + vec2(0.18, -0.12) * min(1.0, stage_norm * 1.4);
        vec2 v2 = v1 + vec2(0.20, -0.22) * min(1.0, stage_norm * 1.1);
        if (stage >= 4) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, c, v1));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, c, v1));
        }
        if (stage >= 8) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, v1, v2));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, v1, v2));
        }

        // Secondary Cross-Lattice Webbing (Stage 5+)
        if (stage >= 5) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, p1, v1));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, p1, v1));
        }
        if (stage >= 7) {
            min_dist_surf = min(min_dist_surf, dist_segment(surface_uv, q1, u1));
            min_dist_deep = min(min_dist_deep, dist_segment(deep_uv, q1, u1));
        }

        // Final distance evaluation
        bool in_surface = min_dist_surf < crack_radius;
        bool in_deep = min_dist_deep < (crack_radius * 0.82);

        if (!in_surface && !in_deep) {
            discard;
        }

        // Chalky pulverized stress-whitening along outer rim
        float rim_factor = in_surface
            ? smoothstep(crack_radius * 0.40, crack_radius, min_dist_surf)
            : 0.0;

        float depth_factor = (in_deep && !in_surface) ? 0.85 : 0.0;

        // Dark shadowed core with high-contrast chalk dust rim
        vec3 base_crack = mix(u_crack_color.rgb, vec3(0.01, 0.01, 0.02), depth_factor * 0.7);
        vec3 final_rgb = mix(base_crack, u_stress_edge_color.rgb, rim_factor * 0.70);
        float final_alpha = mix(u_crack_color.a, u_stress_edge_color.a, rim_factor * 0.35);

        ALBEDO = final_rgb;
        ALPHA = clamp(final_alpha * (0.75 + 0.25 * stage_norm), 0.0, 0.98);
    }
}
