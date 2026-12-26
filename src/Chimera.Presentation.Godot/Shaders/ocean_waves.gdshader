shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, specular_schlick_ggx;

uniform float u_time = 0.0;
uniform float u_wind_speed = 16.0;
uniform vec2 u_wind_dir = vec2(0.88, 0.47);
uniform float u_water_depth = 28.0;
uniform float u_open_fetch = 260.0;
uniform vec3 u_sun_dir = vec3(0.45, 0.65, -0.60);
uniform vec3 u_deep_color : source_color = vec3(0.015, 0.11, 0.22);
uniform vec3 u_shallow_color : source_color = vec3(0.04, 0.46, 0.56);
uniform vec3 u_sss_color : source_color = vec3(0.12, 0.85, 0.88);
uniform vec3 u_foam_color : source_color = vec3(0.92, 0.96, 0.99);

varying float v_jacobian_foam;
varying float v_crest_height;
varying vec3 v_world_pos;

float smoothstep_f(float e0, float e1, float x) {
    float t = clamp((x - e0) / max(0.0001, e1 - e0), 0.0, 1.0);
    return t * t * (3.0 - 2.0 * t);
}

void gerstner_cascade(
    vec2 pos_xz,
    float wavelength,
    float base_amp,
    float steepness,
    vec2 dir,
    float speed_scale,
    float amp_gain,
    float shoal_factor,
    float depth,
    inout vec3 disp,
    inout vec3 tangent,
    inout vec3 binormal,
    inout float jxx,
    inout float jzz,
    inout float jxz
) {
    float k = 6.2831853 / wavelength;
    float tanh_kd = tanh(min(12.0, k * depth));
    float omega = sqrt(9.80665 * k * tanh_kd) * speed_scale;

    vec2 d = normalize(mix(normalize(dir), normalize(u_wind_dir), 0.35));
    float amp = min(base_amp * amp_gain, depth * 0.42);
    float q = clamp(steepness * shoal_factor, 0.0, 0.85) / max(0.0001, k * amp * 8.0 * 0.55);
    float qa = q * amp;

    float phase = k * dot(d, pos_xz) - omega * u_time;
    float cos_p = cos(phase);
    float sin_p = sin(phase);

    disp.x += qa * d.x * cos_p;
    disp.y += amp * sin_p;
    disp.z += qa * d.y * cos_p;

    float wa = k * amp;
    float qwa = q * wa;

    tangent += vec3(-d.x * d.x * qwa * sin_p, d.x * wa * cos_p, -d.x * d.y * qwa * sin_p);
    binormal += vec3(-d.x * d.y * qwa * sin_p, d.y * wa * cos_p, -d.y * d.y * qwa * sin_p);

    jxx -= d.x * d.x * qwa * sin_p;
    jzz -= d.y * d.y * qwa * sin_p;
    jxz -= d.x * d.y * qwa * sin_p;
}

void vertex() {
    vec4 world_base = MODEL_MATRIX * vec4(VERTEX, 1.0);
    vec2 xz = world_base.xz;

    float depth = max(0.05, u_water_depth);
    float fetch_norm = smoothstep_f(4.0, 200.0, u_open_fetch);
    float wind_clamped = clamp(u_wind_speed, 0.5, 40.0);
    float storm_scale = 0.12 + 2.28 * smoothstep_f(2.0, 28.0, wind_clamped);
    float amp_gain = fetch_norm * storm_scale;
    float shoal_factor = 1.0 + 0.45 * (1.0 - smoothstep_f(1.0, 10.0, depth));

    vec3 disp = vec3(0.0);
    vec3 tangent = vec3(1.0, 0.0, 0.0);
    vec3 binormal = vec3(0.0, 0.0, 1.0);
    float jxx = 1.0;
    float jzz = 1.0;
    float jxz = 0.0;

    gerstner_cascade(xz, 74.0, 1.85, 0.52, vec2( 0.88,  0.47), 1.00, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz, 46.0, 1.15, 0.48, vec2( 0.65, -0.76), 1.04, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz, 29.0, 0.68, 0.45, vec2( 0.96, -0.28), 1.08, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz, 18.5, 0.42, 0.42, vec2( 0.42,  0.91), 1.12, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz, 11.2, 0.24, 0.38, vec2(-0.52,  0.85), 1.16, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz,  6.8, 0.14, 0.34, vec2( 0.79,  0.61), 1.20, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz,  3.9, 0.07, 0.28, vec2(-0.84, -0.54), 1.25, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);
    gerstner_cascade(xz,  2.1, 0.035,0.22, vec2( 0.22, -0.97), 1.30, amp_gain, shoal_factor, depth, disp, tangent, binormal, jxx, jzz, jxz);

    VERTEX += disp;
    vec3 n = normalize(cross(binormal, tangent));
    if (n.y < 0.0) n = -n;
    NORMAL = n;

    float j_det = jxx * jzz - jxz * jxz;
    v_jacobian_foam = clamp((0.78 - j_det) * 1.85, 0.0, 1.0);
    v_crest_height = disp.y;
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    vec3 V = normalize(CAMERA_POSITION_WORLD - v_world_pos);
    vec3 N = normalize(NORMAL);
    vec3 L = normalize(u_sun_dir);

    float fresnel = pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 4.2);
    float depth_blend = clamp(u_water_depth / 24.0, 0.0, 1.0);
    vec3 water_col = mix(u_shallow_color, u_deep_color, depth_blend);

    // Crest Subsurface Scattering (bright cyan glow on thin wave crests)
    float crest_mask = clamp((v_crest_height + 0.5) * 0.35, 0.0, 1.0);
    float back_light = pow(clamp(dot(V, -L + N * 0.45), 0.0, 1.0), 3.0);
    vec3 sss = u_sss_color * crest_mask * (0.35 + 0.95 * back_light);

    // Micro-ripple detail
    float ripple = sin(v_world_pos.x * 2.7 + u_time * 3.1) * cos(v_world_pos.z * 2.9 - u_time * 2.4) * 0.03;
    float foam = clamp(v_jacobian_foam + ripple * 0.5, 0.0, 1.0);

    vec3 col = mix(water_col + sss, u_foam_color, foam * 0.88);
    ALBEDO = col;
    ROUGHNESS = mix(0.06, 0.72, foam);
    METALLIC = 0.05;
    SPECULAR = mix(0.85, 0.15, foam) + fresnel * 0.15;
    ALPHA = clamp(0.84 + fresnel * 0.14 + foam * 0.16, 0.0, 1.0);
}
