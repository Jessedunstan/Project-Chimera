shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

uniform bool u_billboard = false;
uniform float u_splat_size_mult = 1.08;
uniform float u_falloff_sharpness = 3.2;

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

    // Authentic 3D Gaussian exponential falloff: exp(-k * r^2)
    float gaussianFalloff = exp(-u_falloff_sharpness * r2);
    float centerBoost = clamp(1.0 - r2 * 0.55, 0.0, 1.0);
    
    // Core diffuse + anisotropic specular sheen radiance (HLD + BG2 vibrancy)
    vec3 baseCol = v_color.rgb;
    vec3 finalAlbedo = mix(baseCol, baseCol + v_sheen * 0.45, centerBoost * v_metallic);
    
    ALBEDO = clamp(finalAlbedo, vec3(0.0), vec3(1.0));
    EMISSION = finalAlbedo * (0.22 + 0.18 * v_metallic * centerBoost);
    ALPHA = clamp(gaussianFalloff * 1.25, 0.0, 1.0) * v_color.a;
    METALLIC = clamp(v_metallic * 0.22, 0.0, 0.30);
    ROUGHNESS = mix(0.25, 0.60, 1.0 - v_metallic);
    SPECULAR = 0.65;
}
