shader_type spatial;
render_mode cull_back, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Distant (> 25m / LOD2+) 1-Quad Turning-Billboard Foliage Impostor (REQ-ECO-06)
// Renders distant tree & bush canopies as a single 2-triangle CW-wound turning billboard
// oriented via MODELVIEW_MATRIX around local up, with:
//   - 2x2 deterministic Light-Glyph foliage atlas (Broadleaf, Conifer, Jungle Palm, Swamp Willow)
//   - View-rotated procedural normal perturbation & depth parallax
//   - Crisp alpha-tested foliage silhouette + cel/ink rim outline
//   - Harmonic GPU wind sway (u_sim_time) & sun-pulse lighting channel (0 extra polygons)

uniform sampler2D u_foliage_atlas : source_color, filter_linear_mipmap, repeat_disable;
uniform float u_sim_time = 0.0;
uniform vec2 u_wind_vel = vec2(4.2, 1.4);
uniform vec3 u_sun_dir = vec3(0.45, 0.78, 0.42);
uniform float u_sun_pulse : hint_range(0.0, 2.0) = 0.5;
uniform float u_slice_y = 256.0;
uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
uniform float u_atlas_cols = 2.0;
uniform float u_atlas_rows = 2.0;
uniform float u_alpha_cutoff : hint_range(0.1, 0.9) = 0.36;
uniform vec3 u_ink_outline_color : source_color = vec3(0.08, 0.06, 0.05);
uniform float u_ink_outline_strength : hint_range(0.0, 1.0) = 0.72;

varying vec2 v_uv;
varying vec4 v_color;
varying vec3 v_world_pos;
varying vec3 v_bill_right;
varying vec3 v_bill_up;
varying vec3 v_bill_fwd;
varying float v_species;
varying float v_biolum;
varying float v_root_y;
varying float v_view_yaw;
varying float v_brown_factor;

#include "res://Shaders/bump_lod.gdshaderinc"

float bayer4x4(vec2 screen_pos) {
	int x = int(mod(screen_pos.x, 4.0));
	int y = int(mod(screen_pos.y, 4.0));
	int idx = y * 4 + x;
	const float bayer_table[16] = float[16](
		0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
		12.0 / 16.0, 4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
		3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
		15.0 / 16.0, 7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
	);
	return bayer_table[idx];
}

vec3 hue_shift_rgb(vec3 col, float angle_rad) {
	const vec3 k = vec3(0.57735027);
	float c = cos(angle_rad);
	float s = sin(angle_rad);
	return max(vec3(0.0), col * c + cross(k, col) * s + k * dot(k, col) * (1.0 - c));
}

float eval_dual_lobe_hg(float cos_theta, float g_fwd, float g_back, float lobe_mix) {
	float g1 = clamp(g_fwd, -0.92, 0.92);
	float g2 = clamp(g_back, -0.92, 0.92);
	float p1 = (1.0 - g1 * g1) / pow(max(0.05, 1.0 + g1 * g1 - 2.0 * g1 * cos_theta), 1.5);
	float p2 = (1.0 - g2 * g2) / pow(max(0.05, 1.0 + g2 * g2 - 2.0 * g2 * cos_theta), 1.5);
	return mix(p1, p2, clamp(lobe_mix, 0.0, 1.0)) * 0.25;
}

vec2 eval_gust_field(vec3 world_pos, vec2 wind_vel, float sim_time) {
	float w_mag = length(wind_vel);
	vec2 w_dir = w_mag > 0.001 ? (wind_vel / w_mag) : vec2(1.0, 0.0);
	vec2 w_perp = vec2(-w_dir.y, w_dir.x);
	float p1 = dot(world_pos.xz, w_dir) * 0.18 + dot(world_pos.xz, w_perp) * 0.09;
	float p2 = dot(world_pos.xz, w_dir) * 0.41 - dot(world_pos.xz, w_perp) * 0.27;
	float gust_low = 0.65 * sin(p1 - sim_time * (1.15 + w_mag * 0.06))
				   + 0.35 * sin(p2 - sim_time * (1.85 + w_mag * 0.09) + 1.37);
	float cross_sway = 0.24 * sin(p2 * 1.3 - sim_time * 1.62 + 0.85);
	return wind_vel * (1.0 + 0.32 * gust_low) + w_perp * (w_mag * cross_sway);
}

vec3 eval_billboard_wind_sway(float local_h, float tree_h, float stiffness, vec2 wind_vel, float sim_time, vec3 root_world) {
	float h_norm = clamp(local_h / max(1.0, tree_h), 0.0, 1.5);
	float flex = h_norm * h_norm;
	float compliance = 0.068 / max(1.5, stiffness);
	vec2 wind = eval_gust_field(root_world, wind_vel, sim_time);
	float dx = wind.x * flex * compliance * tree_h;
	float dz = wind.y * flex * compliance * tree_h;
	float lat = sqrt(dx * dx + dz * dz);
	float arc_drop = -min(0.35, lat * 0.14);
	return vec3(dx, arc_drop, dz);
}

// Maps ProceduralTreeSpecies (0..13) into the 2x2 Light-Glyph atlas:
//   (0, 0) Broadleaf Leaves (Oak, Birch, World Tree)
//   (1, 0) Conifer Boughs (Alpine Conifer, Krummholz, Giant Redwood, Crystal Spire)
//   (0, 1) Jungle Palm Fronds & Umbrella Crowns (Baobab, Banyan, Spore Umbrella, Floating Canopy)
//   (1, 1) Swamp Willow (Weeping Willow, Bioluminescent Willow, Void Tendril)
vec2 resolve_atlas_tile(float species_id) {
	int sp = int(floor(species_id + 0.5));
	if (sp == 1 || sp == 2 || sp == 3 || sp == 8) {
		return vec2(1.0, 0.0);
	}
	if (sp == 5 || sp == 6 || sp == 10 || sp == 12) {
		return vec2(0.0, 1.0);
	}
	if (sp == 4 || sp == 9 || sp == 11) {
		return vec2(1.0, 1.0);
	}
	return vec2(0.0, 0.0);
}

void vertex() {
	v_uv = UV;
	v_color = COLOR;

	float tree_h = max(2.0, INSTANCE_CUSTOM.r);
	float stiffness = max(1.5, INSTANCE_CUSTOM.g);
	v_species = INSTANCE_CUSTOM.b;
	v_biolum = INSTANCE_CUSTOM.a;
	v_brown_factor = clamp(max(u_season_shed, max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8), 0.0, 1.0);

	vec3 root_world = MODEL_MATRIX[3].xyz;
	v_root_y = root_world.y;
	float width = max(1.5, length(MODEL_MATRIX[0].xyz));
	float height = max(2.0, length(MODEL_MATRIX[1].xyz));
	vec3 local_up = length(MODEL_MATRIX[1].xyz) > 1e-4 ? normalize(MODEL_MATRIX[1].xyz) : vec3(0.0, 1.0, 0.0);

	// Turning-billboard basis around local up facing CAMERA_POSITION_WORLD
	vec3 to_cam = CAMERA_POSITION_WORLD - root_world;
	float cam_dist = max(0.001, length(to_cam));
	vec3 fwd_cam = to_cam / cam_dist;
	vec3 raw_right = cross(local_up, fwd_cam);
	vec3 right_w = length(raw_right) > 1e-4 ? normalize(raw_right) : vec3(1.0, 0.0, 0.0);
	vec3 cam_up_w = normalize(cross(fwd_cam, right_w));
	vec3 up_w = normalize(mix(local_up, cam_up_w, 0.42));
	vec3 fwd_w = normalize(cross(right_w, up_w));

	v_bill_right = right_w;
	v_bill_up = up_w;
	v_bill_fwd = fwd_w;
	v_view_yaw = atan(fwd_cam.x, fwd_cam.z);

	float h_frac = clamp(VERTEX.y, 0.0, 1.0);
	vec3 sway = eval_billboard_wind_sway(h_frac * tree_h, tree_h, stiffness, u_wind_vel, u_sim_time, root_world);

	mat4 mat_world = mat4(
		vec4(right_w * width, 0.0),
		vec4(up_w * height, 0.0),
		vec4(fwd_w * width, 0.0),
		vec4(root_world + sway, 1.0)
	);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat_world;
	v_world_pos = (mat_world * vec4(VERTEX, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	if (u_slice_y < 200.0 && v_root_y > u_slice_y + 1.0) {
		discard;
	}

	float lod_alpha = v_color.a;
	float dither = bayer4x4(FRAGCOORD.xy);
	if (lod_alpha < 0.02 || dither > lod_alpha) {
		discard;
	}

	vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
	vec3 sun_dir = dot(u_sun_dir, u_sun_dir) > 1e-6 ? normalize(u_sun_dir) : vec3(0.45, 0.78, 0.42);

	float ux = (v_uv.x - 0.5) * 2.0; // [-1 .. +1]
	float uy = clamp(v_uv.y, 0.0, 1.0); // [0=root .. 1=tip]

	// Flared buttress trunk silhouette in lower quad region
	float buttress = uy < 0.12 ? (1.0 - uy / 0.12) * 0.065 : 0.0;
	float trunk_half_w = mix(0.092, 0.030, clamp(uy / 0.64, 0.0, 1.0)) + buttress;
	bool in_trunk = (uy < 0.62) && (abs(ux) < trunk_half_w);

	// Crown atlas UV mapped cleanly to [0..1] inside species tile with subtle view-angle parallax & wind flutter
	vec2 tile_idx = resolve_atlas_tile(v_species);
	float crown_v_frac = clamp((uy - 0.16) / 0.84, 0.0, 1.0);
	float crown_flutter = 0.014 * sin(u_sim_time * 3.4 + uy * 7.0 + v_root_y * 0.6);
	float view_parallax_x = sin(v_view_yaw * 2.0) * 0.032 * (0.5 - crown_v_frac);
	vec2 local_uv = clamp(vec2(v_uv.x + crown_flutter + view_parallax_x, 1.0 - crown_v_frac), vec2(0.01), vec2(0.99));

	vec2 tile_scale = vec2(1.0 / max(1.0, u_atlas_cols), 1.0 / max(1.0, u_atlas_rows));
	vec2 tile_uv = (tile_idx + local_uv) * tile_scale;
	vec2 uv_step = tile_scale * 0.012;

	vec4 glyph = texture(u_foliage_atlas, tile_uv);
	float depth_l = texture(u_foliage_atlas, (tile_idx + clamp(local_uv - vec2(0.012, 0.0), vec2(0.01), vec2(0.99))) * tile_scale).b;
	float depth_r = texture(u_foliage_atlas, (tile_idx + clamp(local_uv + vec2(0.012, 0.0), vec2(0.01), vec2(0.99))) * tile_scale).b;
	float depth_d = texture(u_foliage_atlas, (tile_idx + clamp(local_uv - vec2(0.0, 0.012), vec2(0.01), vec2(0.99))) * tile_scale).b;
	float depth_u = texture(u_foliage_atlas, (tile_idx + clamp(local_uv + vec2(0.0, 0.012), vec2(0.01), vec2(0.99))) * tile_scale).b;

	float silhouette_cov = uy > 0.16 ? glyph.a : 0.0;
	bool draw_crown = silhouette_cov >= u_alpha_cutoff;
	if (!draw_crown && !in_trunk) {
		discard;
	}

	if (draw_crown) {
		// View-rotated procedural normal perturbation from Light-Glyph depth dome + micro-leaf ripple
		float grad_x = (depth_l - depth_r) * 2.4;
		float grad_y = (depth_d - depth_u) * 2.4;
		vec2 dome_xy = vec2(ux * 1.15, (uy - 0.62) * 1.85);
		float dome_z = sqrt(max(0.12, 1.0 - dot(dome_xy, dome_xy) * 0.55));
		vec3 base_local_n = normalize(vec3(dome_xy.x + grad_x, dome_xy.y + 0.25 - grad_y, dome_z));

		// Rotate local normal slightly around Y by view yaw so facets catch sun differently as camera orbits
		float rot_ang = sin(v_view_yaw) * 0.28;
		float rc = cos(rot_ang);
		float rs = sin(rot_ang);
		vec3 rot_local_n = normalize(vec3(
			base_local_n.x * rc + base_local_n.z * rs,
			base_local_n.y,
			-base_local_n.x * rs + base_local_n.z * rc
		));

		vec3 world_n = normalize(v_bill_right * rot_local_n.x + v_bill_up * rot_local_n.y + v_bill_fwd * rot_local_n.z);
		float bump_w = bump_lod_weight(v_world_pos, CAMERA_POSITION_WORLD, normalize(mat3(VIEW_MATRIX) * world_n), VIEW, 40.0, 260.0);
		if (bump_w > 0.01) {
			float micro_ripple = glyph_fast_noise3(v_world_pos * 1.35 + vec3(u_sim_time * 0.4, 0.0, 0.0));
			vec3 dPdx_w = dFdx(v_world_pos);
			vec3 dPdy_w = dFdy(v_world_pos);
			vec3 micro_g = bump_screen_space_grad(micro_ripple, world_n, dPdx_w, dPdy_w, 0.9);
			world_n = normalize(world_n - micro_g * (0.28 * bump_w));
		}
		NORMAL = normalize(mat3(VIEW_MATRIX) * world_n);

		// Sun-pulse lighting channel + 3-band stylized cel + canopy Light-Glyph dappling
		float pulse_wave = 0.86 + 0.28 * clamp(u_sun_pulse, 0.0, 2.0) * (0.65 + 0.35 * sin(u_sim_time * 2.1 + v_root_y * 0.25));
		float ndl = dot(world_n, sun_dir) * 0.5 + 0.5;
		float cel_band = ndl > 0.72 ? 1.06 : (ndl > 0.42 ? 0.82 : 0.56);
		float glyph_dapple = eval_canopy_light_glyph(v_world_pos, sun_dir, 0.45);
		float shade = mix(0.66, 1.12, uy) * cel_band * mix(0.84, 1.14, glyph.g) * glyph_dapple * pulse_wave;

		vec3 shifted = hue_shift_rgb(v_color.rgb, mix(0.22, -0.18, uy) + (glyph.r - 0.5) * 0.14);
		vec3 dry_col = vec3(0.50, 0.36, 0.18) * shade;
		float imp_brown = clamp(v_brown_factor * mix(1.0, 0.42, uy), 0.0, 1.0);
		vec3 lit_albedo = mix(clamp(shifted * shade, vec3(0.0), vec3(1.15)), dry_col, imp_brown);

		// Cel/ink rim outline along alpha silhouette edge + grazing rim
		float edge_band = 1.0 - smoothstep(u_alpha_cutoff, u_alpha_cutoff + 0.14, silhouette_cov);
		float grazing_rim = pow(1.0 - clamp(dot(world_n, view_dir), 0.0, 1.0), 3.6);
		float ink_mask = clamp(max(edge_band * 0.95, grazing_rim * 0.45) * u_ink_outline_strength, 0.0, 1.0);

		ALBEDO = mix(lit_albedo, u_ink_outline_color, ink_mask);
		ROUGHNESS = mix(0.64, 0.90, imp_brown);
		SPECULAR = 0.22 + grazing_rim * 0.20;

		float imp_hg = eval_dual_lobe_hg(dot(view_dir, -sun_dir), 0.62, -0.25, 0.30);
		BACKLIGHT = lit_albedo * (0.30 + 0.45 * imp_hg) * vec3(0.88, 1.18, 0.56);

		// Sun-pulse rim shimmer & twilight bioluminescence
		float sun_spark = smoothstep(0.62, 0.98, glyph.g) * clamp(u_sun_pulse, 0.0, 2.0) * 0.18;
		EMISSION = lit_albedo * vec3(0.92, 1.16, 0.46) * (imp_hg * 0.20 + sun_spark);

		float twilight_f = smoothstep(0.36, -0.06, sun_dir.y);
		if (v_biolum > 0.01) {
			float bio_norm = clamp(v_biolum / 3.85, 0.0, 1.0);
			float bio_pulse = 0.65 + 0.35 * sin(u_sim_time * 2.2 + v_root_y * 0.3);
			vec3 bio_col = vec3(0.22, 0.92, 0.98);
			if (abs(v_species - 10.0) < 0.5) bio_col = vec3(0.92, 0.34, 0.78);
			else if (abs(v_species - 11.0) < 0.5) bio_col = vec3(0.76, 0.28, 1.00);
			else if (abs(v_species - 12.0) < 0.5) bio_col = vec3(0.18, 0.96, 0.76);
			else if (abs(v_species - 13.0) < 0.5) bio_col = vec3(0.96, 0.78, 0.28);
			EMISSION += bio_col * bio_norm * bio_pulse * mix(0.34, 0.62, twilight_f) * smoothstep(0.42, 0.94, glyph.r);
		} else if (twilight_f > 0.25) {
			float bio_pulse = 0.65 + 0.35 * sin(u_sim_time * 1.9 + v_root_y * 0.4);
			EMISSION += vec3(0.16, 0.88, 0.72) * twilight_f * bio_pulse * 0.08 * smoothstep(0.50, 0.95, glyph.r);
		}
	} else {
		float nx = clamp(ux / max(0.01, trunk_half_w), -1.0, 1.0);
		float nz = sqrt(max(0.05, 1.0 - nx * nx));
		vec3 world_n = normalize(v_bill_right * nx + v_bill_fwd * nz);
		NORMAL = normalize(mat3(VIEW_MATRIX) * world_n);

		vec3 bark_col = (abs(v_species - 7.0) < 0.5 ? vec3(0.84, 0.82, 0.78) : vec3(0.32, 0.21, 0.13)) * mix(0.78, 1.12, nz);
		float trunk_edge = smoothstep(0.78, 0.98, abs(nx));
		ALBEDO = mix(bark_col, u_ink_outline_color, trunk_edge * u_ink_outline_strength * 0.85);
		ROUGHNESS = 0.88;
		SPECULAR = 0.12;
	}
}
