shader_type spatial;
render_mode depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 u_sphere_center = vec3(0.0);
uniform vec3 u_player_pos = vec3(0.0);
uniform float u_inner_hole_radius = 104.0;
uniform float u_inner_radius = 5000.0;
uniform vec3 u_biome_tint = vec3(0.14, 0.38, 0.16);
uniform float u_biome_tint_strength = 0.0;
uniform float u_macro_face_size = 512.0;
uniform float u_has_baked_macro_arrays = 0.0;
uniform sampler2DArray u_macro_height_array : filter_nearest, repeat_disable;
uniform sampler2DArray u_macro_albedo_array : filter_linear, repeat_disable;
uniform sampler2DArray u_macro_normal_array : filter_linear, repeat_disable;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_world_normal;
varying vec2 v_uv;
varying vec2 v_uv2;
varying vec3 v_face_uv;
varying vec4 v_terrain_meta;

#include "res://Shaders/bump_lod.gdshaderinc"

vec3 far_face_dir(int f, float u, float v) {
	if (f == 0) return normalize(vec3( 1.0, v,  u));
	if (f == 1) return normalize(vec3(-1.0, v, -u));
	if (f == 2) return normalize(vec3( u,  1.0,  v));
	if (f == 3) return normalize(vec3( u, -1.0, -v));
	if (f == 4) return normalize(vec3(-u,  v,  1.0));
	return normalize(vec3( u,  v, -1.0));
}

vec2 far_cube_uv_to_tex(float u, float v) {
	float max_idx = max(1.0, u_macro_face_size - 1.0);
	return ((clamp(vec2(u, v) * 0.5 + 0.5, 0.0, 1.0) * max_idx) + 0.5) / u_macro_face_size;
}

float sample_macro_height_bilinear(int face, float u, float v) {
	float max_idx = max(1.0, u_macro_face_size - 1.0);
	float fx = clamp(u * 0.5 + 0.5, 0.0, 1.0) * max_idx;
	float fy = clamp(v * 0.5 + 0.5, 0.0, 1.0) * max_idx;
	int max_i = int(max_idx);
	int ix0 = clamp(int(floor(fx)), 0, max_i);
	int iy0 = clamp(int(floor(fy)), 0, max_i);
	int ix1 = min(ix0 + 1, max_i);
	int iy1 = min(iy0 + 1, max_i);
	float tx = fx - float(ix0);
	float ty = fy - float(iy0);
	float h00 = texelFetch(u_macro_height_array, ivec3(ix0, iy0, face), 0).r;
	float h10 = texelFetch(u_macro_height_array, ivec3(ix1, iy0, face), 0).r;
	float h01 = texelFetch(u_macro_height_array, ivec3(ix0, iy1, face), 0).r;
	float h11 = texelFetch(u_macro_height_array, ivec3(ix1, iy1, face), 0).r;
	return mix(mix(h00, h10, tx), mix(h01, h11, tx), ty);
}

float fh3(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.x + p.y) * p.z);
}

vec4 fn3_grad(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	vec3 u = f * f * (3.0 - 2.0 * f);
	vec3 du = 6.0 * f * (1.0 - f);
	float a = fh3(i);
	float b = fh3(i + vec3(1.0, 0.0, 0.0));
	float c = fh3(i + vec3(0.0, 1.0, 0.0));
	float d = fh3(i + vec3(1.0, 1.0, 0.0));
	float e = fh3(i + vec3(0.0, 0.0, 1.0));
	float g = fh3(i + vec3(1.0, 0.0, 1.0));
	float h = fh3(i + vec3(0.0, 1.0, 1.0));
	float k = fh3(i + vec3(1.0, 1.0, 1.0));
	float k1 = b - a;
	float k2 = c - a;
	float k3 = e - a;
	float k4 = a - b - c + d;
	float k5 = a - c - e + h;
	float k6 = a - b - e + g;
	float k7 = -a + b + c - d + e - g - h + k;
	float val = a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z;
	vec3 grad = du * vec3(
		k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z,
		k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x,
		k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y
	);
	return vec4(val, grad);
}

float far_bayer4x4(vec2 p) {
	ivec2 c = ivec2(mod(p, 4.0));
	int x = c.x;
	int y = c.y;
	int b0 = ((x & 1) ^ (y & 1)) * 2 + (y & 1);
	int b1 = (((x >> 1) & 1) ^ ((y >> 1) & 1)) * 2 + ((y >> 1) & 1);
	return (float(b0 * 4 + b1) + 0.5) / 16.0;
}

void vertex() {
	int face = clamp(int(round(MODEL_MATRIX[3].x)), 0, 5);
	float skirt_depth = MODEL_MATRIX[3].y;
	float tu = mix(INSTANCE_CUSTOM.x, INSTANCE_CUSTOM.y, UV.x);
	float tv = mix(INSTANCE_CUSTOM.z, INSTANCE_CUSTOM.w, UV.y);
	float is_skirt = step(0.5, VERTEX.z);

	vec3 dir = far_face_dir(face, tu, tv);
	float local_r = u_inner_radius;
	vec3 n_inward = -dir;
	float slope = 0.0;
	vec4 baked_albedo = vec4(0.28, 0.30, 0.34, 0.0);

	if (u_has_baked_macro_arrays > 0.5) {
		local_r = sample_macro_height_bilinear(face, tu, tv);
		vec2 uv_tex = far_cube_uv_to_tex(tu, tv);
		vec4 n_sample = textureLod(u_macro_normal_array, vec3(uv_tex, float(face)), 0.0);
		vec3 n_decoded = n_sample.xyz * 2.0 - 1.0;
		if (dot(n_decoded, n_decoded) > 1e-4) {
			n_inward = normalize(n_decoded);
		}
		slope = n_sample.a;
		baked_albedo = textureLod(u_macro_albedo_array, vec3(uv_tex, float(face)), 0.0);
	}

	float r = local_r + (is_skirt * skirt_depth);
	vec3 world_pos = u_sphere_center + (dir * r);
	float v_dist = distance(world_pos, u_player_pos);
	float hole_clip_lo = max(0.0, u_inner_hole_radius - 20.0);
	if (v_dist < hole_clip_lo) {
		world_pos += dir * 16.0;
	}

	// MODEL_MATRIX has Basis.Identity and Origin = vec3(face, skirt_depth, level).
	VERTEX = world_pos - MODEL_MATRIX[3].xyz;
	NORMAL = n_inward;
	vec3 vert_tint = COLOR.rgb;
	COLOR = vec4(baked_albedo.rgb * mix(vec3(1.0), vert_tint, 0.5), baked_albedo.a);
	float height_above_sea_v = (u_inner_radius + 0.35) - local_r;
	float slope_v = max(slope, 1.0 - clamp(dot(n_inward, -dir), 0.0, 1.0));
	float contour_v = 0.5 + 0.5 * sin(height_above_sea_v * 0.42 + (world_pos.x + world_pos.z) * 0.008);
	float river_corr_v = (1.0 - smoothstep(0.0, 6.8, max(0.0, height_above_sea_v))) * (1.0 - smoothstep(0.18, 0.50, slope_v)) * (1.0 - step(0.5, baked_albedo.a));
	v_world_pos = world_pos;
	v_local_pos = world_pos - u_sphere_center;
	v_world_normal = n_inward;
	v_uv = vec2(height_above_sea_v, 0.0);
	v_uv2 = vec2(baked_albedo.a, slope_v);
	v_face_uv = vec3(tu, tv, float(face));
	v_terrain_meta = vec4(height_above_sea_v, contour_v, river_corr_v, is_skirt);
}

void fragment() {
	float view_dist = distance(v_world_pos, u_player_pos);

	vec3 radial_up = normalize(u_sphere_center - v_world_pos);
	vec3 w_n = normalize(v_world_normal);
	vec4 px_albedo = COLOR;
	float shore_slope = v_uv2.y;
	if (u_has_baked_macro_arrays > 0.5) {
		int pface = clamp(int(round(v_face_uv.z)), 0, 5);
		vec2 puv_tex = far_cube_uv_to_tex(v_face_uv.x, v_face_uv.y);
		px_albedo = texture(u_macro_albedo_array, vec3(puv_tex, float(pface)));
		vec4 px_norm = texture(u_macro_normal_array, vec3(puv_tex, float(pface)));
		vec3 px_n = px_norm.xyz * 2.0 - 1.0;
		if (dot(px_n, px_n) > 1e-4) {
			w_n = normalize(mix(w_n, normalize(px_n), 0.72));
		}
		shore_slope = mix(shore_slope, px_norm.a, 0.72);
	}
	float is_water = max(step(0.5, px_albedo.a), step(0.5, v_uv2.x));

	vec3 up_ref = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
	vec3 t1 = normalize(cross(up_ref, radial_up));
	vec3 t2 = cross(radial_up, t1);
	vec3 far_wind_dir = normalize(t1 * 0.82 + t2 * 0.57);
	vec3 far_cross_dir = cross(radial_up, far_wind_dir);

	float far_pixel_footprint = max(length(fwidth(v_world_pos)), 0.01);
	float far_nyquist = nyquist_bump_fade(v_world_pos, 6.5);
	vec3 far_view_n = normalize((VIEW_MATRIX * vec4(w_n, 0.0)).xyz);
	float bump_w = bump_lod_weight(v_world_pos, u_player_pos, far_view_n, VIEW, 180.0, 450.0) * far_nyquist;

	float far_aa_med = 1.0 - smoothstep(2.2, 6.5, far_pixel_footprint);
	float far_aa_micro = 1.0 - smoothstep(0.95, 2.80, far_pixel_footprint);
	float far_aa_fine = 1.0 - smoothstep(0.28, 0.85, far_pixel_footprint);
	float med_lod = (1.0 - smoothstep(180.0, 450.0, view_dist)) * far_aa_med;
	float micro_lod = (1.0 - smoothstep(120.0, 360.0, view_dist)) * far_aa_micro;
	float fine_lod = (1.0 - smoothstep(65.0, 240.0, view_dist)) * far_aa_fine;

	float macro_scale = u_inner_radius >= 1500.0 ? 0.0024 : 0.0085;
	float detail_scale = u_inner_radius >= 1500.0 ? 0.015 : 0.042;
	vec4 m_grad = vec4(0.5, 0.0, 0.0, 0.0);
	vec4 d_grad = vec4(0.5, 0.0, 0.0, 0.0);
	vec4 r1 = vec4(0.5, 0.0, 0.0, 0.0);
	vec4 r2 = vec4(0.5, 0.0, 0.0, 0.0);
	vec4 r3 = vec4(0.5, 0.0, 0.0, 0.0);
	vec4 r4 = vec4(0.5, 0.0, 0.0, 0.0);
	float m0 = 0.5;
	float d0 = 0.5;
	vec3 grad_macro_w = vec3(0.0);
	vec3 grad_detail_w = vec3(0.0);
	float rock_f1 = 0.5;
	float rock_f2 = 0.5;
	float rock_f3 = 0.5;
	float rock_f4 = 0.5;
	vec3 grad_f1 = vec3(0.0);
	vec3 grad_f2 = vec3(0.0);
	vec3 grad_f3 = vec3(0.0);
	vec3 grad_f4 = vec3(0.0);

	// Skip 100% of macro crag fn3_grad evaluations beyond 450m, at grazing angles (<0.06), or when Nyquist-filtered
	if (bump_w > 0.01) {
		vec3 p_macro = v_world_pos * macro_scale;
		m_grad = fn3_grad(p_macro);
		m0 = mix(0.5, m_grad.x, bump_w);
		grad_macro_w = m_grad.yzw * (macro_scale * bump_w);

		if (is_water < 0.5) {
			vec3 p_detail = v_world_pos * detail_scale + radial_up * (m0 * 1.8);
			d_grad = fn3_grad(p_detail);
			d0 = mix(0.5, d_grad.x, bump_w);
			grad_detail_w = d_grad.yzw * (detail_scale * bump_w);

			r1 = fn3_grad(v_world_pos * 0.018);
			r2 = med_lod > 0.005 ? fn3_grad(v_world_pos * 0.075) : vec4(0.5, 0.0, 0.0, 0.0);
			r3 = micro_lod > 0.005 ? fn3_grad(v_world_pos * 0.32) : vec4(0.5, 0.0, 0.0, 0.0);
			r4 = fine_lod > 0.005 ? fn3_grad(v_world_pos * 1.15) : vec4(0.5, 0.0, 0.0, 0.0);
			rock_f1 = mix(0.5, r1.x, bump_w);
			rock_f2 = mix(0.5, mix(0.5, r2.x, med_lod), bump_w);
			rock_f3 = mix(0.5, r3.x, bump_w);
			rock_f4 = mix(0.5, r4.x, bump_w);
			grad_f1 = r1.yzw * (0.018 * bump_w);
			grad_f2 = r2.yzw * (0.075 * med_lod * bump_w);
			grad_f3 = r3.yzw * (0.32 * micro_lod * bump_w);
			grad_f4 = r4.yzw * (1.15 * fine_lod * bump_w);
		}
	}

	float fbm2 = m0 * 0.64 + d0 * 0.36;
	float height_above_sea = v_uv.x;
	float strata_phase = height_above_sea * 0.28 + rock_f1 * 4.2 + rock_f2 * 1.4 + rock_f3 * 0.45;
	float strata_band = 0.5 + 0.5 * sin(strata_phase);
	float strata_deriv = 0.5 * cos(strata_phase);
	vec3 grad_strata = strata_deriv * (0.28 * radial_up + 4.2 * grad_f1 + 1.4 * grad_f2 + 0.45 * grad_f3);
	float ridge_crag = 1.0 - abs(rock_f2 * 2.0 - 1.0);
	float canopy_tuft = mix(0.78, 1.14, rock_f3 * 0.60 + rock_f4 * 0.40);
	float rock_mod = mix(0.72, 1.10, rock_f1 * 0.36 + rock_f2 * 0.28 + strata_band * 0.20 + ridge_crag * 0.16) * canopy_tuft;

	vec3 c_raw = px_albedo.rgb;
	float is_far_white_color = smoothstep(0.76, 0.88, c_raw.r)
		* smoothstep(0.73, 0.85, c_raw.g)
		* smoothstep(0.68, 0.78, c_raw.b)
		* smoothstep(0.015, 0.055, c_raw.r - c_raw.b)
		* (1.0 - smoothstep(0.12, 0.22, c_raw.r - c_raw.b));
	float mesa_terracotta = smoothstep(0.30, 0.52, c_raw.r) * smoothstep(1.18, 1.60, c_raw.r / max(c_raw.g, 0.02)) * smoothstep(1.22, 1.85, c_raw.g / max(c_raw.b, 0.02));
	float desert_ochre = smoothstep(0.56, 0.78, c_raw.r) * smoothstep(0.44, 0.68, c_raw.g) * smoothstep(0.16, 0.28, c_raw.r - c_raw.b) * smoothstep(0.09, 0.18, c_raw.g - c_raw.b);

	float c_max = max(c_raw.r, max(c_raw.g, c_raw.b));
	float far_amethyst_w = (1.0 - is_water) * smoothstep(1.08, 1.35, c_raw.b / max(c_raw.r, 0.02)) * smoothstep(1.35, 1.95, c_raw.b / max(c_raw.g, 0.02));
	float far_mesa_w = (1.0 - is_water) * max(mesa_terracotta, desert_ochre);
	float is_mesa_tint = smoothstep(0.30, 0.50, u_biome_tint.r) * smoothstep(1.35, 2.10, u_biome_tint.r / max(u_biome_tint.g, 0.02));
	float near_biome_w = (1.0 - is_water) * (1.0 - smoothstep(140.0, 520.0, view_dist));
	far_mesa_w = clamp(max(far_mesa_w, is_mesa_tint * near_biome_w * clamp(u_biome_tint_strength * 2.5, 0.0, 1.0)), 0.0, 1.0);
	float far_shore_band = (1.0 - is_water) * (1.0 - far_mesa_w * 0.85) * smoothstep(-0.15, 0.25, height_above_sea) * (1.0 - smoothstep(2.4, 3.8, height_above_sea)) * (1.0 - smoothstep(0.24, 0.42, shore_slope));
	float far_white_sand_w = clamp(max(is_far_white_color * (1.0 - is_water), far_shore_band), 0.0, 1.0);
	float far_volcanic_w = (1.0 - is_water) * (1.0 - smoothstep(0.18, 0.28, c_max)) * (1.0 - far_amethyst_w) * (1.0 - far_mesa_w);
	float far_jungle_w = clamp(1.0 - far_mesa_w - far_volcanic_w - far_amethyst_w, 0.0, 1.0);

	float far_grass_region = far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water)
		* smoothstep(0.04, 0.38, c_raw.g - c_raw.r * 0.60)
		* (1.0 - smoothstep(0.30, 0.56, shore_slope));
	float far_dirt_field = m0 * 0.42 + rock_f1 * 0.38 + rock_f2 * 0.20;
	float far_dirt_patch = (1.0 - smoothstep(0.33, 0.49, far_dirt_field)) * far_grass_region;
	float far_dirt_slope = far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water) * (1.0 - far_grass_region)
		* (1.0 - smoothstep(0.42, 0.72, shore_slope));
	float far_dirt_w = clamp(far_dirt_patch + far_dirt_slope, 0.0, 1.0);
	float far_turf_w = clamp(far_grass_region - far_dirt_patch, 0.0, 1.0);
	float far_patch_delta = far_dirt_field - 0.41;
	float far_patch_rim = exp(-(far_patch_delta * far_patch_delta) * 185.0) * far_grass_region;
	vec3 grad_far_patch = grad_macro_w * 0.42 + grad_f1 * 0.38 + grad_f2 * 0.20;
	vec3 far_patch_rim_grad = -far_patch_delta * 22.0 * far_patch_rim * grad_far_patch;

	vec3 n_world_pert = w_n;
	float far_rip_phase = dot(v_world_pos, far_wind_dir) * 1.45 + rock_f1 * 3.8 + rock_f2 * 1.2 + dot(v_world_pos, far_cross_dir) * 0.25;
	float far_rip_wave = sin(far_rip_phase) + 0.30 * sin(2.0 * far_rip_phase - 0.55);
	if (bump_w > 0.01) {
		float frac_sign = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.015);
		vec3 rock_grad = grad_f1 * 12.0 + grad_f2 * 5.2 + grad_f3 * 1.65 + grad_f4 * 0.45 + grad_strata * 2.6 + (frac_sign * grad_f2 * 3.2);
		float grass_swale = dot(v_world_pos, far_wind_dir) * 0.24 + rock_f1 * 2.8;
		vec3 far_grass_macro_med = grad_macro_w * 28.0 + grad_f1 * 9.5 + (cos(grass_swale) * (0.24 * far_wind_dir + grad_f1 * 2.8)) * 0.26
								 + grad_detail_w * 9.0 + grad_f2 * 3.8;
		float far_clod_s = (rock_f2 - 0.5) / sqrt((rock_f2 - 0.5) * (rock_f2 - 0.5) + 0.018);
		float far_rill_s = (rock_f1 - 0.5) / sqrt((rock_f1 - 0.5) * (rock_f1 - 0.5) + 0.025);
		vec3 far_dirt_macro_med = grad_macro_w * 42.0 + far_rill_s * grad_f1 * 15.0 + grad_detail_w * 16.0 + far_clod_s * grad_f2 * 7.8;
		vec3 far_soil_fine = grad_f3 * mix(1.35, 2.15, far_dirt_w) + grad_f4 * mix(0.40, 0.72, far_dirt_w);
		vec3 far_soil_grad = (far_grass_macro_med * far_turf_w) + (far_dirt_macro_med * far_dirt_w) + far_soil_fine * (far_turf_w + far_dirt_w) + far_patch_rim_grad;
		vec3 ground_grad = mix(rock_grad, far_soil_grad, clamp(far_turf_w + far_dirt_w, 0.0, 1.0));

		vec3 rock_pert_world = (ground_grad - w_n * dot(w_n, ground_grad)) * (1.0 - is_water);
		vec3 m_tang = m_grad.yzw - w_n * dot(w_n, m_grad.yzw);
		vec3 d_tang = d_grad.yzw - w_n * dot(w_n, d_grad.yzw);
		vec3 macro_pert_world = -(m_tang * 0.4375 + d_tang * 0.21) * (1.0 - is_water * 0.88) * bump_w;
		vec3 pert_world = macro_pert_world - rock_pert_world;
		float pert_len = length(pert_world);
		if (pert_len > 0.92) pert_world *= (0.92 / pert_len);
		n_world_pert = normalize(w_n + pert_world);

		if (far_white_sand_w > 0.01) {
			vec3 far_rip_grad = (cos(far_rip_phase) + 0.60 * cos(2.0 * far_rip_phase - 0.55))
							  * (1.45 * far_wind_dir + 0.25 * far_cross_dir + grad_f1 * 3.8 + grad_f2 * 1.2)
							  * (0.28 + 0.72 * micro_lod) * bump_w;
			vec3 far_sand_micro = grad_f3 * 0.45 + grad_f4 * 0.35;
			vec3 sand_pert_world = ((far_rip_grad - w_n * dot(w_n, far_rip_grad)) * 0.32)
								 + ((far_sand_micro - w_n * dot(w_n, far_sand_micro)) * 0.35);
			pert_world = mix(pert_world, sand_pert_world, far_white_sand_w);
			n_world_pert = normalize(w_n + pert_world);
		}
	}
	NORMAL = normalize((VIEW_MATRIX * vec4(n_world_pert, 0.0)).xyz);

	vec3 c_dir = normalize(v_world_pos - u_sphere_center);
	float cs1 = sin(c_dir.x * 11.0 + c_dir.z * 7.0 + TIME * 0.015) * cos(c_dir.y * 9.0 - c_dir.x * 5.0 - TIME * 0.010);
	float cs2 = sin(c_dir.z * 19.0 - c_dir.y * 13.0 + TIME * 0.022) * cos(c_dir.x * 17.0 + c_dir.y * 11.0);
	float cloud_shadow = mix(0.64, 1.0, smoothstep(-0.35, 0.45, cs1 * 0.65 + cs2 * 0.35));

	float slope_dot = clamp(dot(n_world_pert, radial_up), 0.0, 1.0);
	float elev_contour_band = 0.5 + 0.5 * sin(height_above_sea * 0.42 + rock_f1 * 2.4 + (v_terrain_meta.y - 0.5) * 0.65);
	float elev_tier = smoothstep(4.0, 78.0, max(0.0, height_above_sea));
	float mesa_cliff_w = clamp(max(1.0 - smoothstep(0.42, 0.80, slope_dot), smoothstep(0.32, 0.60, shore_slope)) + smoothstep(24.0, 56.0, height_above_sea) * (1.0 - smoothstep(0.62, 0.92, slope_dot)) * 0.65, 0.0, 1.0);
	float az_strata_a = 0.5 + 0.5 * sin(height_above_sea * 0.64 + rock_f1 * 3.6 + rock_f2 * 1.1);
	float az_strata_b = 0.5 + 0.5 * sin(height_above_sea * 1.95 + rock_f2 * 2.2);
	float az_band = clamp(az_strata_a * 0.72 + az_strata_b * 0.28, 0.0, 1.0);
	vec3 desert_sand_pal = mix(vec3(0.84, 0.67, 0.40), vec3(0.95, 0.88, 0.64), clamp(fbm2 * 0.62 + (0.5 + 0.5 * far_rip_wave) * 0.26 + elev_contour_band * 0.12, 0.0, 1.0));
	desert_sand_pal = mix(desert_sand_pal, vec3(0.98, 0.93, 0.74), smoothstep(0.62, 0.92, fbm2) * 0.42);
	vec3 arizona_cliff_col = mix(vec3(0.22, 0.10, 0.07), vec3(0.44, 0.18, 0.10), smoothstep(0.18, 0.52, az_band));
	arizona_cliff_col = mix(arizona_cliff_col, vec3(0.68, 0.33, 0.15), smoothstep(0.50, 0.80, az_band));
	arizona_cliff_col = mix(arizona_cliff_col, vec3(0.82, 0.56, 0.34), smoothstep(0.82, 0.97, az_band) * 0.72);
	vec3 mesa_canyon_col = mix(desert_sand_pal, arizona_cliff_col, mesa_cliff_w);

	vec3 far_base_col = mix(c_raw, mesa_canyon_col, far_mesa_w);
	vec3 far_dirt_col = mix(vec3(0.20, 0.13, 0.08), vec3(0.34, 0.22, 0.13), rock_f2 * 0.55 + rock_f3 * 0.45);
	far_base_col = mix(far_base_col, far_dirt_col, far_dirt_patch * 0.86) * mix(1.0, 0.74, far_patch_rim * 0.85);
	// Multi-tone island biome modulation, elevation contour contrast & river-corridor shading
	vec3 jungle_multi_tone = mix(vec3(0.84, 0.96, 0.96), vec3(1.18, 1.12, 0.84), clamp(rock_f1 * 0.55 + elev_tier * 0.45, 0.0, 1.0));
	far_base_col *= mix(vec3(1.0), jungle_multi_tone, far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water) * 0.65);
	float river_meander = smoothstep(0.30, 0.72, rock_f1 * 0.58 + m0 * 0.42);
	float river_corr_w = clamp(max(v_terrain_meta.z, (1.0 - smoothstep(0.0, 6.2, max(0.0, height_above_sea))) * (1.0 - smoothstep(0.20, 0.48, shore_slope)) * (1.0 - is_water)) * river_meander, 0.0, 1.0);
	vec3 river_corr_col = mix(vec3(0.10, 0.32, 0.15), vec3(0.30, 0.48, 0.22), far_mesa_w);
	river_corr_col = mix(river_corr_col, vec3(0.10, 0.11, 0.13), far_volcanic_w);
	far_base_col = mix(far_base_col, river_corr_col, river_corr_w * 0.55);
	float non_mesa_cliff = (1.0 - smoothstep(0.36, 0.80, slope_dot)) * (1.0 - is_water) * (1.0 - far_mesa_w);
	vec3 generic_cliff_strata = mix(vec3(0.20, 0.21, 0.24), vec3(0.45, 0.43, 0.39), clamp(strata_band * 0.7 + (0.5 + 0.5 * sin(strata_phase * 2.6)) * 0.3, 0.0, 1.0));
	far_base_col = mix(far_base_col, generic_cliff_strata, non_mesa_cliff * 0.58);
	if (is_water < 0.5 && u_biome_tint_strength > 0.01) {
		far_base_col = mix(far_base_col, u_biome_tint, near_biome_w * u_biome_tint_strength * (1.0 - far_white_sand_w) * (1.0 - far_dirt_patch * 0.75) * (1.0 - far_mesa_w * 0.60));
	}
	float macro_contour = mix(0.84, 1.08, smoothstep(0.18, 0.82, slope_dot * 0.48 + fbm2 * 0.32 + (1.0 - shore_slope) * 0.12 + elev_contour_band * 0.08));
	float far_forest_density = clamp(far_jungle_w * (1.0 - far_white_sand_w) * (1.0 - is_water) * smoothstep(0.24, 0.72, far_grass_region + far_turf_w * 0.45) * smoothstep(0.30, 0.76, slope_dot), 0.0, 1.0);
	float far_forest_shadow = 1.0;
	if (far_forest_density > 0.01) {
		float far_glyph = (view_dist < 900.0) ? eval_canopy_light_glyph(v_world_pos, radial_up, far_forest_density) : 1.0;
		float macro_forest_baked = mix(0.66, 1.04, rock_f1 * 0.58 + fbm2 * 0.42);
		float glyph_blend = 1.0 - smoothstep(280.0, 820.0, view_dist);
		far_forest_shadow = mix(mix(1.0, macro_forest_baked, far_forest_density), far_glyph, glyph_blend);
	}
	float sun_shade = clamp((0.62 + 0.34 * slope_dot + (fbm2 - 0.5) * 0.24 + (rock_f2 - 0.5) * 0.14) * cloud_shadow * macro_contour * far_forest_shadow, 0.20, 1.04);
	float cliff_strata = mix(1.0, 0.78 + 0.28 * strata_band, (1.0 - slope_dot) * (1.0 - is_water));
	float water_ripple = clamp(0.90 + 0.10 * sin(v_world_pos.x * 0.03 + v_world_pos.z * 0.03 + m0 * 4.0), 0.76, 0.98);
	float desert_flat_w = far_mesa_w * (1.0 - mesa_cliff_w) * (1.0 - is_water);
	float desert_sun_shade = clamp((0.84 + 0.18 * slope_dot) * mix(0.78, 1.0, cloud_shadow) * mix(0.94, 1.06, elev_contour_band), 0.56, 1.06);
	float land_shade = mix(rock_mod * cliff_strata * sun_shade, desert_sun_shade, desert_flat_w);
	vec3 lit_col = clamp(far_base_col * mix(land_shade, water_ripple * mix(0.82, 1.0, cloud_shadow), is_water), 0.0, 1.0);
	float rock_strata_albedo = clamp(mix(0.78, 1.10, strata_band * 0.6 + rock_f2 * 0.4) * mix(0.88, 1.04, rock_f1), 0.72, 1.10);
	lit_col = clamp(lit_col * mix(rock_strata_albedo, 1.0, max(is_water, desert_flat_w)), 0.0, 1.0);
	float far_sand_wet = 1.0 - smoothstep(0.0, 0.95, max(0.0, height_above_sea));
	float far_shore_wet = (1.0 - is_water) * smoothstep(-1.1, 0.0, height_above_sea) * (1.0 - smoothstep(0.15, 1.85, height_above_sea)) * (1.0 - smoothstep(0.42, 0.78, shore_slope));
	lit_col *= mix(1.0, 0.56, far_shore_wet * (1.0 - far_white_sand_w) * (1.0 - desert_flat_w * 0.65));
	if (far_white_sand_w > 0.01) {
		vec3 far_sand_col = vec3(0.95, 0.92, 0.86) * (0.91 + clamp(far_rip_wave * 0.06, -0.06, 0.07) + (rock_f4 - 0.5) * 0.05 * fine_lod);
		far_sand_col *= mix(1.0, 0.66, far_sand_wet);
		float far_sand_shade = clamp((0.72 + 0.28 * slope_dot) * cloud_shadow, 0.34, 1.0);
		lit_col = mix(lit_col, clamp(far_sand_col * far_sand_shade, 0.0, 1.0), far_white_sand_w);
	}

	float dist_scale = max(420.0, u_inner_radius);
	float basin_mist = exp(-max(0.0, height_above_sea) * 0.055) * smoothstep(80.0, dist_scale * 0.32, view_dist) * 0.42;
	float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 100.0) / (dist_scale * 1.45))) * 0.62;
	float total_fog = clamp(max(aerial_fog, basin_mist + aerial_fog * 0.30), 0.0, 0.68);

	vec3 view_dir = normalize(v_world_pos - u_player_pos);
	vec3 sun_dir_player = normalize(u_sphere_center - u_player_pos);
	float cos_theta = dot(view_dir, sun_dir_player);
	float g = 0.62;
	float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
	float mie = clamp(hg * 0.28, 0.0, 0.35);

	vec3 jungle_haze = mix(vec3(0.06, 0.28, 0.28), vec3(0.14, 0.40, 0.36), mie * 0.65);
	vec3 mesa_haze = mix(vec3(0.76, 0.62, 0.40), vec3(0.90, 0.78, 0.54), mie * 0.75);
	vec3 volcanic_haze = mix(vec3(0.07, 0.07, 0.09), vec3(0.16, 0.12, 0.13), mie * 0.50);
	vec3 amethyst_haze = mix(vec3(0.12, 0.08, 0.24), vec3(0.24, 0.15, 0.42), mie * 0.60);

	vec3 biome_aerial_col = (jungle_haze * far_jungle_w)
						  + (mesa_haze * far_mesa_w)
						  + (volcanic_haze * far_volcanic_w)
						  + (amethyst_haze * far_amethyst_w);
	vec3 humid_basin_col = vec3(0.05, 0.26, 0.27);
	vec3 valley_haze_col = mix(humid_basin_col, biome_aerial_col, clamp(far_volcanic_w * 0.75 + far_amethyst_w * 0.65 + far_mesa_w * 0.35, 0.0, 1.0));
	vec3 fog_col = clamp(mix(biome_aerial_col, valley_haze_col, clamp(basin_mist * 1.35, 0.0, 0.85)), 0.0, 1.0);

	vec3 ridge_tint = mix(biome_aerial_col * 1.35 + vec3(0.08), vec3(0.86, 0.64, 0.36), far_mesa_w);
	float ridge_glow = clamp(smoothstep(24.0, 72.0, height_above_sea) * smoothstep(0.40, 0.88, slope_dot) * (0.04 + 0.12 * mie) * cloud_shadow, 0.0, 0.14);
	float matte_rough = mix(0.95, 0.85, rock_f2 * 0.55 + rock_f3 * 0.45);
	matte_rough = mix(matte_rough, 0.80, far_dirt_w * 0.85);
	matte_rough = mix(matte_rough, 0.28, far_shore_wet * (1.0 - far_white_sand_w));
	matte_rough = mix(matte_rough, mix(0.76, 0.24, far_sand_wet), far_white_sand_w);

	float fwidth_n = length(fwidth(NORMAL));
	float fwidth_p = length(fwidth(v_world_pos));
	float dist_fade = clamp(max(smoothstep(90.0, 900.0, view_dist), smoothstep(0.35, 3.8, fwidth_p)), 0.0, 1.0);

	ALBEDO = clamp(mix(lit_col, fog_col, total_fog), 0.0, 1.0);
	EMISSION = clamp((fog_col * total_fog * 0.10) + (ridge_tint * ridge_glow), 0.0, 0.28);
	float far_water_damp = smoothstep(180.0, 1400.0, view_dist);
	float base_rough = mix(matte_rough, mix(0.18, 0.62, far_water_damp), is_water);
	ROUGHNESS = max(base_rough, clamp(fwidth_n * 0.6 + dist_fade * 0.35, 0.15, 0.94));
	METALLIC = 0.0;
	float land_spec = mix(0.12, 0.20, far_dirt_w);
	float base_spec = mix(mix(land_spec, mix(0.28, 0.52, far_sand_wet), far_white_sand_w), mix(0.55, 0.18, far_water_damp), is_water);
	base_spec = mix(base_spec, 0.44, far_shore_wet * (1.0 - far_white_sand_w));
	SPECULAR = base_spec * mix(1.0, 0.20, dist_fade);
}
