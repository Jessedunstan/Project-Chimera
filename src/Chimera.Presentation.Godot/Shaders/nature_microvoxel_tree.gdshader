shader_type spatial;
render_mode cull_back, depth_draw_opaque;

uniform vec2 u_wind_vel = vec2(6.5, 2.0);
uniform float u_wind_time = 0.0;

varying float v_is_foliage;
varying float v_height_norm;

void vertex() {
	// INSTANCE_CUSTOM: r = localHeightY, g = trunkHeightMeters, b = stiffnessGpa, a = isFoliage (0 or 1)
	float local_h = max(0.0, INSTANCE_CUSTOM.r);
	float trunk_h = max(1.0, INSTANCE_CUSTOM.g);
	float stiffness = max(1.5, INSTANCE_CUSTOM.b);
	v_is_foliage = INSTANCE_CUSTOM.a;

	float h_norm = clamp(local_h / trunk_h, 0.0, 1.4);
	v_height_norm = h_norm;

	// Euler-Bernoulli cantilever quadratic deflection matching ProceduralTreeGenomeEngine.EvaluateWindDeflection
	vec3 world_origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float gust = 1.0 + 0.28 * sin(u_wind_time * 1.45 + world_origin.x * 0.19 + world_origin.z * 0.17);
	float flex = h_norm * h_norm;
	float compliance = 0.068 / stiffness;
	vec2 wind = u_wind_vel * gust;
	float dx = wind.x * flex * compliance * trunk_h;
	float dz = wind.y * flex * compliance * trunk_h;
	float lat = sqrt(dx * dx + dz * dz);
	float arc_drop = -min(0.30, lat * 0.14);

	// Additional organic micro-flutter for leaf/needle voxel clusters
	float flutter = v_is_foliage * sin(u_wind_time * 4.4 + world_origin.x * 2.7 + world_origin.y * 3.1 + world_origin.z * 2.3) * (0.015 + clamp(length(wind) * 0.004, 0.0, 0.06));
	vec3 tree_sway = vec3(dx + flutter, arc_drop + flutter * 0.4, dz - flutter * 0.6);

	// Transform tree-space offset cleanly into instance-local mesh space
	vec3 local_sway = (inverse(mat3(MODEL_MATRIX))) * tree_sway;
	VERTEX += local_sway;
}

void fragment() {
	vec3 base_col = COLOR.rgb;
	// Hue-shifted shadow/highlight shading between bark and sunlit leaf micro-voxels
	float crown_sun = mix(0.86, 1.16, clamp(v_height_norm, 0.0, 1.0));
	ALBEDO = clamp(base_col * crown_sun, vec3(0.0), vec3(1.0));
	ROUGHNESS = mix(0.88, 0.56, v_is_foliage);
	SPECULAR = mix(0.14, 0.42, v_is_foliage);
}
