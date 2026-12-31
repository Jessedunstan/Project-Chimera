shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, unshaded;

// Project Chimera - Low-Cost Thermal Convection Heat-Wave Refraction Shader (REQ-VIS-05)
// Drives upward rising convection ripples in screen-space UV around magma vents, lava, and solar orbs.

uniform float u_sim_time = 0.0;
uniform float u_heat_intensity : hint_range(0.0, 2.5) = 1.0;
uniform float u_distortion_px : hint_range(0.0, 0.03) = 0.0085;
uniform float u_convection_speed : hint_range(0.2, 6.0) = 1.85;
uniform float u_fade_start_m = 18.0;
uniform float u_fade_end_m = 72.0;
uniform vec4 u_tint_warm : source_color = vec4(1.0, 0.62, 0.24, 1.0);

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

varying vec3 v_world_pos;
varying vec3 v_world_normal;
varying vec2 v_uv;

float heat_hash2D(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p.y) * p3.z);
}

float heat_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(heat_hash2D(i), heat_hash2D(i + vec2(1.0, 0.0)), u.x),
        mix(heat_hash2D(i + vec2(0.0, 1.0)), heat_hash2D(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
    v_uv = UV;
}

void fragment() {
    float cam_dist = length(CAMERA_POSITION_WORLD - v_world_pos);
    float dist_fade = 1.0 - smoothstep(u_fade_start_m, u_fade_end_m, cam_dist);
    if (dist_fade <= 0.01) {
        discard;
    }

    // Soft plume envelope along shell height & silhouette grazing angle (no polygon seam)
    vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
    float facing = clamp(abs(dot(normalize(v_world_normal), view_dir)), 0.0, 1.0);
    float shell_fade = pow(facing, 1.25);
    float vert_fade = smoothstep(0.0, 0.16, v_uv.y) * (1.0 - smoothstep(0.55, 1.0, v_uv.y));
    float mask = clamp(shell_fade * vert_fade * dist_fade * u_heat_intensity, 0.0, 1.0);
    if (mask <= 0.015) {
        discard;
    }

    float t = u_sim_time * u_convection_speed;
    vec2 p = vec2((v_world_pos.x + v_world_pos.z) * 1.65, v_world_pos.y * 2.10 - t);
    float n0 = heat_noise2D(p) * 0.65 + heat_noise2D(p * 2.35 + vec2(4.1, -t * 0.7)) * 0.35;
    float nx = heat_noise2D(p + vec2(0.18, 0.0)) * 0.65 + heat_noise2D((p + vec2(0.18, 0.0)) * 2.35 + vec2(4.1, -t * 0.7)) * 0.35;
    float ny = heat_noise2D(p + vec2(0.0, 0.18)) * 0.65 + heat_noise2D((p + vec2(0.0, 0.18)) * 2.35 + vec2(4.1, -t * 0.7)) * 0.35;

    vec2 ripple = vec2(nx - n0, ny - n0) * (u_distortion_px * mask * 5.2);
    vec3 refracted = texture(screen_texture, clamp(SCREEN_UV + ripple, vec2(0.002), vec2(0.998))).rgb;
    float warm_shimmer = smoothstep(0.52, 0.92, n0) * mask * 0.085;

    ALBEDO = refracted + u_tint_warm.rgb * warm_shimmer;
    ALPHA = clamp(mask * 0.78, 0.0, 0.82);
}
