shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled;

uniform bool u_billboard = false;
uniform float u_splat_size_mult = 1.35;
uniform float u_falloff_sharpness = 1.75;

varying vec4 v_color;
varying vec3 v_sheen;
varying float v_metallic;
varying vec3 v_normal;

void vertex() {
    v_color = COLOR;
    v_sheen = INSTANCE_CUSTOM.rgb;
    v_metallic = INSTANCE_CUSTOM.a;
    v_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;

    if (u_billboard) {
        // Canonical camera-facing spherical billboard preserving instance scale
        mat4 mat_world = mat4(
            normalize(INV_VIEW_MATRIX[0]) * length(MODEL_MATRIX[0].xyz) * u_splat_size_mult,
            normalize(INV_VIEW_MATRIX[1]) * length(MODEL_MATRIX[1].xyz) * u_splat_size_mult,
            normalize(INV_VIEW_MATRIX[2]) * length(MODEL_MATRIX[2].xyz) * u_splat_size_mult,
            MODEL_MATRIX[3]
        );
        MODELVIEW_MATRIX = VIEW_MATRIX * mat_world;
    }
}

void fragment() {
    // Distance from splat quad center: normalized in [-1.0, 1.0]
    vec2 d = (UV - vec2(0.5)) * 2.0;
    float r2 = dot(d, d);
    if (r2 > 1.0) {
        discard;
    }

    // Smooth overlapping 3D Gaussian kernel with Hann window taper at r=1
    float window = clamp(1.0 - r2, 0.0, 1.0);
    float gaussianFalloff = exp(-u_falloff_sharpness * r2) * window;
    float centerBoost = clamp(1.0 - r2 * 0.65, 0.0, 1.0);
    
    // Core diffuse + anisotropic specular sheen radiance (HLD + BG2 vibrancy)
    vec3 baseCol = v_color.rgb;
    vec3 finalAlbedo = mix(baseCol, baseCol + v_sheen * 0.28, centerBoost * v_metallic);
    
    ALBEDO = clamp(finalAlbedo, vec3(0.0), vec3(1.0));
    EMISSION = finalAlbedo * (0.18 + 0.14 * v_metallic * centerBoost);
    ALPHA = clamp(gaussianFalloff * 0.82, 0.0, 0.92) * v_color.a;
    METALLIC = clamp(v_metallic * 0.20, 0.0, 0.25);
    ROUGHNESS = mix(0.28, 0.62, 1.0 - v_metallic);
    SPECULAR = 0.60;
}
