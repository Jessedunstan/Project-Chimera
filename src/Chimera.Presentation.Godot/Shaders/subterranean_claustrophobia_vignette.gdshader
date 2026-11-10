shader_type canvas_item;

// Subterranean Claustrophobia Screen-Space Post-Process Vignette
// Simulates peripheral tunnel-vision constriction, psychological heartbeat pulse,
// and chromatic aberration during acute low-ceiling panic or prolonged sky deprivation.

uniform float u_severity : hint_range(0.0, 1.0) = 0.0;
uniform float u_hazard_rate : hint_range(0.0, 1.0) = 0.0;
uniform float u_pulse_speed : hint_range(0.5, 6.0) = 2.0;
uniform vec4 u_vignette_color : source_color = vec4(0.05, 0.01, 0.02, 1.0);
uniform float u_chromatic_aberration : hint_range(0.0, 0.05) = 0.012;

void fragment() {
    vec2 uv = UV;
    vec2 center = vec2(0.5, 0.5);
    float dist = distance(uv, center);

    // Dynamic heartbeat pulse frequency driven by Poisson break hazard rate
    float pulse = sin(TIME * (u_pulse_speed + u_hazard_rate * 5.0)) * 0.5 + 0.5;
    float pulse_mod = mix(1.0, 0.88 + 0.12 * pulse, u_severity);

    // Tunneled aperture radius: wide open (0.75) when calm, constricted down to (0.32) under acute panic
    float radius = mix(0.75, 0.32 * pulse_mod, u_severity);
    float smoothness = mix(0.45, 0.25, u_severity);

    // Smoothstep radial vignette mask
    float vignette = smoothstep(radius, radius - smoothness, dist);
    float darkness = (1.0 - vignette) * u_severity;

    // Apply color tint and edge shadow
    COLOR = vec4(u_vignette_color.rgb, darkness * 0.92);
}
