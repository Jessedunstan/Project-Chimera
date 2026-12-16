shader_type canvas_item;

// Project Chimera - Deep Abyssal Beer-Lambert Extinction, Caustics & Barotrauma Pressure Overlay
uniform float u_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_depth_meters : hint_range(0.0, 400.0) = 0.0;
uniform float u_extinction_k : hint_range(0.005, 0.25) = 0.06;
uniform float u_crush_ratio : hint_range(0.0, 3.0) = 0.0;
uniform float u_is_magma : hint_range(0.0, 1.0) = 0.0;

float caustic_cell(vec2 uv, float t) {
    vec2 p = mod(uv * 6.2831853, 6.2831853) - 250.0;
    vec2 i = p;
    float c = 1.0;
    float inten = 0.005;
    for (int n = 0; n < 3; n++) {
        float nt = t * (1.0 - (3.5 / float(n + 1)));
        i = p + vec2(cos(nt - i.x) + sin(nt + i.y), sin(nt - i.y) + cos(nt + i.x));
        c += 1.0 / max(0.0001, length(vec2(p.x / (sin(i.x + nt) / inten), p.y / (cos(i.y + nt) / inten))));
    }
    c /= 3.0;
    c = 1.17 - pow(c, 1.4);
    return clamp(pow(abs(c), 7.0), 0.0, 1.0);
}

void fragment() {
    if (u_alpha <= 0.002) {
        COLOR = vec4(0.0);
    } else if (u_is_magma > 0.5) {
        float ember = 0.85 + 0.15 * sin(TIME * 6.0 + UV.y * 14.0);
        COLOR = vec4(vec3(0.92, 0.26, 0.05) * ember, u_alpha);
    } else {
        // Beer-Lambert wavelength extinction: red attenuates fastest, then green, blue persists into twilight
        vec3 transmit = exp(-vec3(4.5, 1.4, 0.75) * u_extinction_k * max(0.0, u_depth_meters));
        vec3 shallow_water = vec3(0.08, 0.44, 0.62);
        vec3 deep_abyss = vec3(0.01, 0.03, 0.07);
        vec3 base_col = mix(deep_abyss, shallow_water * transmit, clamp(transmit.b * 1.15, 0.0, 1.0));

        // Shallow sunlit caustics fading smoothly above 50m depth
        float caustic_fade = exp(-u_depth_meters * 0.045);
        float c1 = caustic_cell(UV * 1.4 + vec2(TIME * 0.02, -TIME * 0.015), TIME * 0.55);
        vec3 caustic_glow = vec3(0.22, 0.78, 0.90) * (c1 * 0.32 * caustic_fade);

        // Edge darkening + barotrauma crush pulse when exceeding HydrostaticCrushTolerance
        float edge_dist = length((UV - vec2(0.5)) * vec2(1.4, 1.0));
        float crush_excess = smoothstep(0.85, 1.40, u_crush_ratio);
        float pulse = 0.5 + 0.5 * sin(TIME * 7.5);
        float vig = smoothstep(0.35, 1.05, edge_dist);
        vec3 baro_tint = mix(vec3(0.0), vec3(0.75, 0.06, 0.08), crush_excess * vig * (0.45 + 0.35 * pulse));

        // Deeper water raises opacity smoothly toward pitch-black abyssal gloom
        float abyss_opacity = clamp(u_alpha + (1.0 - transmit.b) * 0.48, 0.0, 0.94);
        COLOR = vec4(base_col + caustic_glow + baro_tint, abyss_opacity);
    }
}
