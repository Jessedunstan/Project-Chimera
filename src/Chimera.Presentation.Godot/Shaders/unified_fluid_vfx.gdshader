shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, specular_schlick_ggx;

uniform sampler2D u_field_tex : filter_linear, repeat_disable;   // R=waterH, G=suspendedSilt, B=deformationD, A=looseSand
uniform sampler2D u_thermal_tex : filter_linear, repeat_disable; // R=heatNorm, G=frost, B=steam, A=dust
uniform float u_time = 0.0;

varying vec2 v_field_uv;

void vertex() {
	v_field_uv = UV;
	vec4 field = texture(u_field_tex, UV);
	float water_lift = field.r * 0.35;
	float impress_dip = field.b * 0.14 * (1.0 - step(0.15, field.r));
	VERTEX.y += water_lift - impress_dip;
}

void fragment() {
	vec4 field = texture(u_field_tex, v_field_uv);
	vec4 therm = texture(u_thermal_tex, v_field_uv);

	float water = field.r;
	float silt = field.g;
	float deform = field.b;
	float sand = field.a;

	float heat = therm.r;
	float frost = therm.g;
	float steam = therm.b;
	float dust = therm.a;

	// Base terrain-overlay tone (desert sand vs damp bare silt vs grass-locked earth)
	vec3 sand_col = vec3(0.76, 0.65, 0.44);
	vec3 bare_mud = vec3(0.36, 0.27, 0.19);
	vec3 base_col = mix(bare_mud, sand_col, sand);

	// Real-time creature / footstep / wind ripple impressions darken recessed tracks cleanly
	base_col *= (1.0 - deform * 0.42);

	// Brown suspended silt runoff swirls visibly inside flowing shallow water
	vec3 clear_water = vec3(0.08, 0.46, 0.72);
	vec3 muddy_silt = vec3(0.46, 0.31, 0.16);
	float water_blend = clamp(water * 2.4, 0.0, 0.88);
	vec3 water_col = mix(clear_water, muddy_silt, clamp(silt * 2.5, 0.0, 0.92));

	// Animated shallow water wave shimmer
	float ripple = sin(v_field_uv.x * 75.0 + u_time * 3.2) * cos(v_field_uv.y * 75.0 - u_time * 2.7);
	water_col += vec3(0.10, 0.16, 0.20) * ripple * clamp(water * 1.5, 0.0, 1.0);

	vec3 col = mix(base_col, water_col, water_blend);

	// Crystalline Cold/Frost accumulation
	vec3 frost_col = vec3(0.68, 0.92, 1.0);
	float frost_mask = clamp(frost * 0.92, 0.0, 0.92);
	col = mix(col, frost_col, frost_mask);

	// High HeatSlider scorch + glowing steam boundary (localized strictly above boiling threshold)
	float hot_mask = smoothstep(0.28, 0.78, heat);
	vec3 ember_col = mix(vec3(0.95, 0.38, 0.06), vec3(1.0, 0.82, 0.30), smoothstep(0.50, 0.92, heat));
	col = mix(col, ember_col, hot_mask * 0.72);
	col = mix(col, vec3(0.92, 0.96, 1.0), clamp(steam * 0.58, 0.0, 0.65));

	float activity = max(water_blend, max(deform * 0.90, max(frost_mask, max(hot_mask, max(silt * 1.6, max(steam * 0.75, dust * 0.7))))));
	ALBEDO = clamp(col + vec3(0.14, 0.10, 0.06) * dust, vec3(0.0), vec3(1.0));
	ROUGHNESS = clamp(mix(0.86, 0.08, water_blend) - frost_mask * 0.35, 0.05, 0.95);
	METALLIC = clamp(frost_mask * 0.16 + water_blend * 0.14, 0.0, 0.32);
	EMISSION = ember_col * hot_mask * 0.65 + vec3(0.14, 0.30, 0.48) * frost_mask * 0.25;
	ALPHA = smoothstep(0.04, 0.24, activity) * clamp(max(0.55, activity), 0.0, 0.92);
}
