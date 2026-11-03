shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded;

// Project Chimera — Minecraft-Style 10-Stage Progressive Block Damage & Micro-Fissure Cracking Shader
// Binds to the targeted voxel coordinate (targetX, targetY, targetZ) via MiningOverlayNode3D.
// Scales discrete crack stage: u_damage_stage = clamp(int(progress * 10.0), 0, 9)
// Supports both procedural multi-scale Voronoi fracture synthesis (Zero external asset dependency)
// and optional 10-frame destroy_stage_0..9 horizontal texture strip sampling.

uniform int u_damage_stage : hint_range(0, 9) = 0;
uniform float u_excavation_progress : hint_range(0.0, 1.0) = 0.0;
uniform vec4 u_crack_color : source_color = vec4(0.04, 0.03, 0.02, 0.92);
uniform vec4 u_stress_edge_color : source_color = vec4(0.85, 0.82, 0.75, 0.55);
uniform float u_slice_y = 256.0;
uniform bool u_use_texture_atlas = false;
uniform sampler2D u_crack_atlas : source_color, filter_nearest;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_normal;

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
            // Quantize offsets slightly for blocky Minecraft-style pixel-art aesthetic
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
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = NORMAL;
}

void fragment() {
    // Respect Dwarf Fortress Z-level slicing plane
    if (v_world_pos.y > u_slice_y) {
        discard;
    }

    int stage = clamp(u_damage_stage, 0, 9);
    float stage_norm = float(stage + 1) / 10.0; // 0.1 at stage 0 -> 1.0 at stage 9

    // Quantize face UV to 16x16 texel grid matching canonical Minecraft 16x16 block resolution
    vec2 pixel_uv = (floor(UV * 16.0) + 0.5) / 16.0;

    if (u_use_texture_atlas) {
        vec2 atlas_uv = vec2((pixel_uv.x + float(stage)) / 10.0, pixel_uv.y);
        vec4 tex = texture(u_crack_atlas, atlas_uv);
        if (tex.a < 0.05) {
            discard;
        }
        ALBEDO = tex.rgb;
        ALPHA = tex.a;
    } else {
        // Center-outward radial propagation: stage 0 cracks only near face center (r < 0.22);
        // stage 9 propagates fissures to all block corners (r < 0.85)
        vec2 centered = pixel_uv - vec2(0.5);
        float radial_dist = length(centered);
        float max_radius = mix(0.20, 0.82, stage_norm);

        if (radial_dist > max_radius) {
            discard;
        }

        // Primary macro-fissure network (coarse Voronoi cells)
        float primary_seam = voronoi_crack_distance(pixel_uv, 3.5);
        // Secondary branching micro-fissures (appear at stage >= 4)
        float secondary_seam = voronoi_crack_distance(pixel_uv + vec2(1.7, 3.1), 7.0);

        // Crack width widens progressively with stage (0..9)
        float primary_width = mix(0.035, 0.115, stage_norm);
        float secondary_width = stage >= 4 ? mix(0.0, 0.075, (float(stage - 3) / 6.0)) : 0.0;

        bool is_primary_crack = primary_seam < primary_width;
        bool is_secondary_crack = secondary_seam < secondary_width && (radial_dist < max_radius * 0.85);

        if (!is_primary_crack && !is_secondary_crack) {
            discard;
        }

        // Crisp dark fissure core with chalky pulverized stress-whitened rock rim
        float rim_factor = is_primary_crack
            ? smoothstep(primary_width * 0.45, primary_width, primary_seam)
            : 0.65;

        vec3 final_rgb = mix(u_crack_color.rgb, u_stress_edge_color.rgb, rim_factor * 0.45);
        float final_alpha = mix(u_crack_color.a, u_stress_edge_color.a, rim_factor * 0.35);

        ALBEDO = final_rgb;
        ALPHA = clamp(final_alpha * (0.65 + 0.35 * stage_norm), 0.0, 0.96);
    }
}
