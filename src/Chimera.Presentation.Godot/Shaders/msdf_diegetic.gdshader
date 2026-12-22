shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// -----------------------------------------------------------------------------
// PROJECT CHIMERA — MSDF DIEGETIC WORLD SIGNAGE, RUNES & UI ICON SHADER (REQ-VEC-03)
// Zoom-independent Multi-Channel Signed Distance Field (MSDF) rendering.
// Supports carved stone inscriptions, metallic/painted heraldry, and crisp UI icons.
// -----------------------------------------------------------------------------

uniform sampler2D u_msdf_tex : source_color, filter_linear_mipmap;
uniform vec4 u_fg_color : source_color = vec4(0.92, 0.84, 0.62, 1.0);
uniform vec4 u_bg_color : source_color = vec4(0.14, 0.13, 0.12, 1.0);
uniform vec4 u_outline_color : source_color = vec4(0.05, 0.04, 0.03, 1.0);
uniform float u_px_range : hint_range(1.0, 16.0) = 4.0;
uniform float u_outline_width : hint_range(0.0, 0.35) = 0.08;
uniform float u_carved_bevel_strength : hint_range(0.0, 1.0) = 0.35;
uniform float u_emissive_rune : hint_range(0.0, 3.0) = 0.0;

float msdf_median(float r, float g, float b) {
    return max(min(r, g), min(max(r, g), b));
}

void fragment() {
    vec3 msd = texture(u_msdf_tex, UV).rgb;
    float sd = msdf_median(msd.r, msd.g, msd.b);

    vec2 tex_size = vec2(textureSize(u_msdf_tex, 0));
    vec2 unit_range = vec2(u_px_range) / max(tex_size, vec2(1.0));
    vec2 screen_tex_size = vec2(1.0) / max(fwidth(UV), vec2(1e-5));
    float screen_px_range = max(0.5 * dot(unit_range, screen_tex_size), 1.0);

    float screen_px_dist = screen_px_range * (sd - 0.5);
    float fill_alpha = clamp(screen_px_dist + 0.5, 0.0, 1.0);
    float outline_alpha = clamp(screen_px_dist + u_outline_width * screen_px_range + 0.5, 0.0, 1.0);

    // Subtle carved-stone bevel from distance gradient
    vec2 grad = vec2(dFdx(sd), dFdy(sd));
    float bevel = clamp(dot(normalize(grad + vec2(1e-5)), normalize(vec2(-0.5, 0.8))) * u_carved_bevel_strength, -0.25, 0.25);

    vec3 col = mix(u_bg_color.rgb, u_outline_color.rgb, outline_alpha);
    col = mix(col, u_fg_color.rgb * (1.0 + bevel), fill_alpha);

    ALBEDO = col;
    ROUGHNESS = mix(0.85, 0.32, fill_alpha);
    EMISSION = u_fg_color.rgb * (fill_alpha * u_emissive_rune);
}
