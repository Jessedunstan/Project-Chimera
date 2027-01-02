shader_type canvas_item;

// Project Chimera - Stylized Ink-Outline & 3-Band Warm Cel Shading (DuneCrawler-inspired Fantasy Diorama)
// Lightweight screen-space post-process for locked 2.5D Isometric Commander Mode.
// Samples hint_screen_texture with a 3x3 Sobel luminance + chroma kernel for crisp quill-ink outlines
// and quantizes scene luminance into 3 warm fantasy cel bands without altering terrain materials.

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;

uniform float u_outline_thickness : hint_range(0.5, 3.0) = 1.15;
uniform float u_outline_threshold : hint_range(0.05, 0.8) = 0.20;
uniform float u_outline_softness : hint_range(0.01, 0.3) = 0.08;
uniform float u_outline_opacity : hint_range(0.0, 1.0) = 0.88;
uniform vec4 u_ink_color : source_color = vec4(0.11, 0.08, 0.06, 1.0);

uniform float u_cel_strength : hint_range(0.0, 1.0) = 0.62;
uniform float u_band_shadow : hint_range(0.05, 0.5) = 0.26;
uniform float u_band_mid : hint_range(0.3, 0.85) = 0.58;
uniform float u_band_softness : hint_range(0.005, 0.12) = 0.035;
uniform vec3 u_shadow_tint : source_color = vec3(0.78, 0.80, 0.92);
uniform vec3 u_highlight_tint : source_color = vec3(1.08, 1.02, 0.92);

float luminance(vec3 c) {
    return dot(c, vec3(0.2126, 0.7152, 0.0722));
}

void fragment() {
    vec2 px = SCREEN_PIXEL_SIZE * u_outline_thickness;

    vec3 c00 = texture(screen_texture, SCREEN_UV + vec2(-px.x, -px.y)).rgb;
    vec3 c10 = texture(screen_texture, SCREEN_UV + vec2(0.0,   -px.y)).rgb;
    vec3 c20 = texture(screen_texture, SCREEN_UV + vec2(px.x,  -px.y)).rgb;
    vec3 c01 = texture(screen_texture, SCREEN_UV + vec2(-px.x,  0.0)).rgb;
    vec4 center = texture(screen_texture, SCREEN_UV);
    vec3 c21 = texture(screen_texture, SCREEN_UV + vec2(px.x,   0.0)).rgb;
    vec3 c02 = texture(screen_texture, SCREEN_UV + vec2(-px.x,  px.y)).rgb;
    vec3 c12 = texture(screen_texture, SCREEN_UV + vec2(0.0,    px.y)).rgb;
    vec3 c22 = texture(screen_texture, SCREEN_UV + vec2(px.x,   px.y)).rgb;

    float l00 = luminance(c00);
    float l10 = luminance(c10);
    float l20 = luminance(c20);
    float l01 = luminance(c01);
    float l21 = luminance(c21);
    float l02 = luminance(c02);
    float l12 = luminance(c12);
    float l22 = luminance(c22);

    // 3x3 Sobel edge detection across luminance and chroma so iso-luminant material seams stay crisp
    float gx_lum = (-l00 + l20) + 2.0 * (-l01 + l21) + (-l02 + l22);
    float gy_lum = (-l00 - 2.0 * l10 - l20) + (l02 + 2.0 * l12 + l22);
    float edge_lum = sqrt(gx_lum * gx_lum + gy_lum * gy_lum);

    vec3 gx_col = (-c00 + c20) + 2.0 * (-c01 + c21) + (-c02 + c22);
    vec3 gy_col = (-c00 - 2.0 * c10 - c20) + (c02 + 2.0 * c12 + c22);
    float edge_col = sqrt(dot(gx_col, gx_col) + dot(gy_col, gy_col)) * 0.45;

    float edge = max(edge_lum, edge_col);
    float ink_mask = smoothstep(u_outline_threshold, u_outline_threshold + u_outline_softness, edge) * u_outline_opacity;

    // 3-Band warm cel luminance quantization with dark-noise guard
    float lum = luminance(center.rgb);
    float b1 = smoothstep(u_band_shadow - u_band_softness, u_band_shadow + u_band_softness, lum);
    float b2 = smoothstep(u_band_mid - u_band_softness, u_band_mid + u_band_softness, lum);
    float cel_lum = mix(0.20, 0.50, b1);
    cel_lum = mix(cel_lum, 0.88, b2);

    float gain = mix(1.0, cel_lum / max(lum, 0.04), smoothstep(0.015, 0.06, lum));
    vec3 band_tint = mix(u_shadow_tint, vec3(1.0), b1);
    band_tint = mix(band_tint, u_highlight_tint, b2);
    vec3 cel_rgb = clamp(center.rgb * gain * band_tint, vec3(0.0), vec3(1.25));

    vec3 shaded = mix(center.rgb, cel_rgb, u_cel_strength);
    vec3 final_rgb = mix(shaded, u_ink_color.rgb, ink_mask);

    COLOR = vec4(final_rgb, center.a);
}
