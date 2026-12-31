shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Amethyst Crystal & Faceted Gem Shader (REQ-VIS-04)
// Unique 3D crystal-facet bump mapping, glass-like semi-transparency with Beer-Lambert
// internal absorption, chromatic screen-space refraction, and ReflectionProbe/SSR response.

uniform vec4 u_crystal_base_color : source_color = vec4(0.34, 0.11, 0.56, 1.0);
uniform vec4 u_crystal_highlight_color : source_color = vec4(0.80, 0.48, 0.99, 1.0);
uniform vec4 u_internal_glow_color : source_color = vec4(0.68, 0.24, 0.96, 1.0);
uniform float u_alpha : hint_range(0.25, 0.98) = 0.78;
uniform float u_refraction_strength : hint_range(0.0, 0.10) = 0.032;
uniform float u_facet_bump_strength : hint_range(0.0, 1.5) = 0.62;
uniform float u_glow_energy : hint_range(0.0, 4.0) = 0.65;
uniform float u_sim_time = 0.0;
uniform float u_slice_y = 256.0;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_world_normal;
varying vec4 v_color;

float crystal_hash(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

vec3 crystal_hash3(vec3 p) {
    p = vec3(dot(p, vec3(127.1, 311.7, 74.7)),
             dot(p, vec3(269.5, 183.3, 246.1)),
             dot(p, vec3(113.5, 271.9, 124.6)));
    return fract(sin(p) * 43758.5453123);
}

// Unique faceted cleavage + stepped growth striae heightfield for amethyst crystals
float crystal_facet_height(vec3 p, out float cleavage_edge) {
    vec3 q = p * 3.4;
    vec3 ip = floor(q);
    vec3 fp = fract(q);

    float f1 = 8.0;
    float f2 = 8.0;
    float facet_id = 0.0;
    for (int z = -1; z <= 1; z++) {
        for (int y = -1; y <= 1; y++) {
            for (int x = -1; x <= 1; x++) {
                vec3 cell = vec3(float(x), float(y), float(z));
                vec3 rnd = crystal_hash3(ip + cell);
                vec3 diff = cell + 0.15 + 0.70 * rnd - fp;
                // Octahedral/hexagonal L1-L2 hybrid metric yields sharp crystal facets
                float d = mix(length(diff), abs(diff.x) + abs(diff.y) * 0.85 + abs(diff.z), 0.42);
                if (d < f1) {
                    f2 = f1;
                    f1 = d;
                    facet_id = rnd.x;
                } else if (d < f2) {
                    f2 = d;
                }
            }
        }
    }

    cleavage_edge = clamp((f2 - f1) * 3.2, 0.0, 1.0);
    // Horizontal crystal growth striae perpendicular to prism c-axis
    float striae = sin(p.y * 28.0 + facet_id * 6.28318) * 0.16 + sin(p.y * 62.0) * 0.06;
    float micro_step = abs(fract(dot(p, vec3(0.577, 0.577, 0.577)) * 4.5 + facet_id) - 0.5) * 0.30;
    return (1.0 - f1) * 0.55 + facet_id * 0.25 + striae + micro_step;
}

void vertex() {
    v_local_pos = VERTEX;
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
    v_color = COLOR;
}

void fragment() {
    if (v_world_pos.y > u_slice_y + 0.02) {
        discard;
    }

    float edge_dist = 1.0;
    float h0 = crystal_facet_height(v_local_pos, edge_dist);
    float eps = 0.025;
    float dummy = 0.0;
    vec3 grad = vec3(
        crystal_facet_height(v_local_pos + vec3(eps, 0.0, 0.0), dummy) - h0,
        crystal_facet_height(v_local_pos + vec3(0.0, eps, 0.0), dummy) - h0,
        crystal_facet_height(v_local_pos + vec3(0.0, 0.0, eps), dummy) - h0
    ) / eps;

    vec3 base_wn = normalize(v_world_normal);
    vec3 world_grad = mat3(MODEL_MATRIX) * grad;
    vec3 tang_grad = world_grad - base_wn * dot(world_grad, base_wn);
    vec3 facet_wn = normalize(base_wn - tang_grad * u_facet_bump_strength);
    vec3 view_n = normalize((VIEW_MATRIX * vec4(facet_wn, 0.0)).xyz);
    NORMAL = view_n;

    vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
    float n_dot_v = clamp(dot(facet_wn, view_dir), 0.0, 1.0);
    float fresnel = 0.055 + 0.945 * pow(1.0 - n_dot_v, 4.5);

    // Chromatic glass refraction through background screen buffer
    vec2 refr_offset = view_n.xy * u_refraction_strength * (0.65 + 0.35 * (1.0 - n_dot_v));
    vec3 refr_r = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 1.12, vec2(0.002), vec2(0.998))).rgb;
    vec3 refr_g = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 1.00, vec2(0.002), vec2(0.998))).rgb;
    vec3 refr_b = texture(screen_texture, clamp(SCREEN_UV + refr_offset * 0.88, vec2(0.002), vec2(0.998))).rgb;
    vec3 refracted_bg = vec3(refr_r.r, refr_g.g, refr_b.b);

    // Beer-Lambert internal violet crystal tint + facet edge highlight
    vec3 tint_in = mix(u_crystal_base_color.rgb, v_color.rgb, clamp(dot(v_color.rgb, vec3(0.333)) * 0.5, 0.0, 0.45));
    vec3 absorbed = refracted_bg * exp(-vec3(0.65, 1.35, 0.28) * (1.1 - n_dot_v * 0.5)) * tint_in * 1.65;
    float edge_ridge = 1.0 - smoothstep(0.0, 0.24, edge_dist);
    vec3 crystal_col = mix(absorbed, mix(tint_in, u_crystal_highlight_color.rgb, fresnel * 0.72 + edge_ridge * 0.42), 0.58 + fresnel * 0.28);

    float pulse = 0.78 + 0.22 * sin(u_sim_time * 2.1 + v_world_pos.x * 0.7 + v_world_pos.z * 0.9);
    float inner_vein = smoothstep(0.35, 0.88, h0) * (0.45 + 0.55 * (1.0 - n_dot_v));

    ALBEDO = clamp(crystal_col, vec3(0.02), vec3(1.15));
    ROUGHNESS = mix(0.04, 0.17, edge_ridge * 0.5 + (1.0 - h0) * 0.25);
    METALLIC = 0.06;
    SPECULAR = 0.94;
    CLEARCOAT = 0.88;
    CLEARCOAT_ROUGHNESS = 0.06;
    EMISSION = u_internal_glow_color.rgb * u_glow_energy * pulse * (0.28 + inner_vein * 0.55 + edge_ridge * 0.35 + fresnel * 0.30);
    ALPHA = clamp(mix(u_alpha * 0.74, 0.97, fresnel * 0.82 + edge_ridge * 0.18), 0.32, 0.97);
}
