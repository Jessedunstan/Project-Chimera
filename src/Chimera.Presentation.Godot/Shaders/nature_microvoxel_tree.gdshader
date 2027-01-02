shader_type spatial;
render_mode cull_back, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Hybrid Chlorophyll / SpeedTree / MicroVoxel Forest Shader
// Modes:
//   0 = Legacy Micro-Voxel Cube Mode (preserves TestSeedNatureFoundrySite compatibility)
//   1 = Tapered Bark Mode (CW-wound octagonal/hexagonal trunks & boughs, procedural bark furrows, root moss)
//   2 = Chlorophyll Leaf-Cluster Card Mode (procedural multi-leaf Voronoi SDF cutout, spherical canopy normals, SSS, 3-octave wind, alien bioluminescence)
//   3 = Far-LOD Octahedral / Billboard Canopy Impostor Mode (single-draw-call batched distant forest silhouettes)

uniform int u_render_mode = 0;
uniform vec2 u_wind_vel = vec2(6.5, 2.0);
uniform float u_wind_time = 0.0;
uniform float u_trunk_height = 6.0;
uniform float u_wood_stiffness = 10.0;
uniform float u_species_id = 0.0; // 0..13 ProceduralTreeSpecies
uniform float u_leaf_style = 0.0; // 0..13 LeafCardStyleIndex
uniform float u_bark_roughness = 0.85;
uniform vec3 u_bark_highlight = vec3(0.46, 0.34, 0.22);
uniform float u_subsurface_translucency = 0.52;
uniform float u_biolum_strength = 0.0;
uniform vec3 u_biolum_color = vec3(0.22, 0.92, 0.98);
uniform float u_tree_seed = 0.0;
uniform vec3 u_tree_root_world = vec3(0.0);
uniform vec3 u_sun_dir = vec3(0.45, 0.78, 0.42);
uniform float u_lod_fade : hint_range(0.0, 1.0) = 1.0;
uniform float u_slice_y = 256.0;
uniform float u_season_shed : hint_range(0.0, 1.0) = 0.0;
uniform float u_palm_bark_weight : hint_range(0.0, 1.0) = 0.0;

varying float v_is_foliage;
varying float v_height_norm;
varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec2 v_uv;
varying vec2 v_uv2;
varying vec4 v_color;
varying vec3 v_world_normal;
varying float v_wind_phase;
varying float v_crown_radial;
varying float v_species;
varying float v_biolum;
varying float v_root_y;
varying vec3 v_imp_right;
varying vec3 v_imp_up;
varying vec3 v_imp_fwd;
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

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

vec2 hash22(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.xx + p3.yz) * p3.zy);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm2(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 3; i++) {
		v += a * value_noise(p);
		p *= 2.07;
		a *= 0.5;
	}
	return v;
}

// Rodrigues hue rotation around perceptual luma axis (1,1,1)/sqrt(3) for painterly chlorophyll hue-shifting
vec3 hue_shift_rgb(vec3 col, float angle_rad) {
	const vec3 k = vec3(0.57735027);
	float c = cos(angle_rad);
	float s = sin(angle_rad);
	return max(vec3(0.0), col * c + cross(k, col) * s + k * dot(k, col) * (1.0 - c));
}

// Dual-frequency harmonic wind-field gust + high-frequency leaf flutter
vec2 eval_harmonic_gust_field(vec3 world_pos, vec2 wind_vel, float wind_time) {
	float w_mag = length(wind_vel);
	vec2 w_dir = w_mag > 0.001 ? (wind_vel / w_mag) : vec2(1.0, 0.0);
	vec2 w_perp = vec2(-w_dir.y, w_dir.x);
	float p1 = dot(world_pos.xz, w_dir) * 0.18 + dot(world_pos.xz, w_perp) * 0.09;
	float p2 = dot(world_pos.xz, w_dir) * 0.41 - dot(world_pos.xz, w_perp) * 0.27;
	float gust_low = 0.65 * sin(p1 - wind_time * (1.15 + w_mag * 0.06))
				   + 0.35 * sin(p2 - wind_time * (1.85 + w_mag * 0.09) + 1.37);
	float cross_sway = 0.24 * sin(p2 * 1.3 - wind_time * 1.62 + 0.85);
	return wind_vel * (1.0 + 0.32 * gust_low) + w_perp * (w_mag * cross_sway);
}

float eval_leaf_flutter_harmonic(vec3 world_pos, float phase, float wind_time) {
	float f1 = sin(wind_time * 6.8 + world_pos.x * 2.7 + world_pos.y * 3.1 + world_pos.z * 2.3 + phase * 19.0);
	float f2 = cos(wind_time * 9.3 - world_pos.x * 3.4 + world_pos.z * 2.9 + phase * 29.0);
	return 0.62 * f1 + 0.38 * f2;
}

// Dual-lobe Henyey-Greenstein phase function for foliage subsurface scattering (BACKLIGHT)
float eval_dual_lobe_hg(float cos_theta, float g_fwd, float g_back, float lobe_mix) {
	float g1 = clamp(g_fwd, -0.92, 0.92);
	float g2 = clamp(g_back, -0.92, 0.92);
	float p1 = (1.0 - g1 * g1) / pow(max(0.05, 1.0 + g1 * g1 - 2.0 * g1 * cos_theta), 1.5);
	float p2 = (1.0 - g2 * g2) / pow(max(0.05, 1.0 + g2 * g2 - 2.0 * g2 * cos_theta), 1.5);
	return mix(p1, p2, clamp(lobe_mix, 0.0, 1.0)) * 0.25;
}

vec3 eval_trunk_sway(float local_h, float trunk_h, float stiffness, vec2 wind_vel, float wind_time, vec3 root_world) {
	float h_norm = clamp(local_h / max(1.0, trunk_h), 0.0, 1.5);
	float flex = h_norm * h_norm;
	float compliance = 0.068 / max(1.5, stiffness);
	vec2 wind = eval_harmonic_gust_field(root_world, wind_vel, wind_time);
	float dx = wind.x * flex * compliance * trunk_h;
	float dz = wind.y * flex * compliance * trunk_h;
	float lat = sqrt(dx * dx + dz * dz);
	float arc_drop = -min(0.35, lat * 0.14);
	return vec3(dx, arc_drop, dz);
}

// Procedural bark furrow height with thick upward-flowing ribs, occasional smooth cambium patches & knots,
// thickened ridges near branch junctions, and NZ Nikau palm layered fibrous leaf-sheath collars.
float eval_bark_furrow(vec2 uv, vec2 uv2, vec3 local_pos, float species, float trunk_h, float seed_val, float junction_hint) {
	float u_ang = uv.x * 6.2831853;
	float v_h = local_pos.y;
	float is_palm = clamp(max(u_palm_bark_weight, max(step(13.5, species), step(0.18, uv2.x) * step(uv2.x, 0.35))), 0.0, 1.0);
	float dicot_mask = 1.0 - is_palm;

	// Branch junction proximity: explicit segment attachment hint + bough collar base/fork + trunk whorl bands
	float bough_collar = step(0.45, uv2.x) * max(1.0 - smoothstep(0.0, 0.30, uv.y), smoothstep(0.76, 1.0, uv.y) * 0.65);
	float crown_whorl = step(uv2.x, 0.45) * pow(max(0.0, sin(v_h * 1.45 + seed_val * 0.37)), 6.0) * smoothstep(0.24, 0.65, v_h / max(1.0, trunk_h));
	float root_flare_j = 1.0 - smoothstep(0.0, max(1.6, trunk_h * 0.14), v_h);
	float junction = clamp(max(junction_hint * dicot_mask, max(bough_collar, max(crown_whorl * 0.78 * dicot_mask, root_flare_j * 0.72))), 0.0, 1.0);

	// Occasional smooth healed-cambium patches & swirling bark knots/burls (dicot only; never palm trunks)
	float smooth_patch = smoothstep(0.56, 0.80, fbm2(vec2(u_ang * 0.85 + 4.1, v_h * 0.36 + seed_val * 0.13))) * dicot_mask;
	vec2 knot_grid = vec2(u_ang * 1.15, v_h * 0.48 + seed_val * 0.17);
	vec2 knot_cell = floor(knot_grid);
	vec2 knot_rnd = hash22(knot_cell + vec2(seed_val * 0.11, 7.3));
	vec2 knot_delta = fract(knot_grid) - (0.25 + 0.50 * knot_rnd);
	float knot_dist = length(knot_delta);
	float knot_gate = step(0.68, knot_rnd.x) * dicot_mask;
	float knot_swirl = exp(-knot_dist * knot_dist * 16.0) * knot_gate;
	float knot_rings = (0.5 + 0.5 * cos(knot_dist * 24.0)) * knot_swirl;

	float base_h;
	if (is_palm > 0.5) {
		// NZ Nikau palm layered fibrous leaf-sheath collars: stepped ring-scar ledges, coarse longitudinal vascular bundles, pithy collar crevices & micro-pitting
		float v_norm = uv.y;
		float ring_coord = (v_norm - 0.04) * 12.0 + seed_val * 0.18 + 0.10 * sin(u_ang + seed_val) + 0.05 * fbm2(vec2(u_ang * 2.0, v_norm * 8.0));
		float r_frac = fract(ring_coord);
		float sheath_slope = pow(smoothstep(0.0, 0.76, r_frac), 0.72);
		float collar_lip = exp(-pow((r_frac - 0.79) / 0.055, 2.0));
		float pith_crevice = max(exp(-pow((r_frac - 0.89) / 0.050, 2.0)), uv2.y * (1.0 - step(0.45, uv2.x)) * 0.85);
		float sub_scar = exp(-pow((r_frac - 0.40) / 0.042, 2.0)) * 0.34;
		float fiber_warp = fbm2(vec2(u_ang * 2.6 + seed_val, v_norm * 14.0)) * 0.95;
		float coarse_bundle = pow(0.5 + 0.5 * cos(u_ang * 22.0 + fiber_warp * 1.8), 1.40);
		float fine_bundle = pow(0.5 + 0.5 * cos(u_ang * 48.0 - fiber_warp * 2.4 + v_norm * 6.0), 1.80);
		float micro_pit = value_noise(vec2(u_ang * 38.0 + seed_val * 3.1, v_norm * 165.0)) * 0.55 + value_noise(vec2(u_ang * 76.0, v_norm * 310.0)) * 0.45;
		float frayed_fiber = mix(0.65, 1.25, collar_lip + pith_crevice * 0.4) * (coarse_bundle * 0.24 + fine_bundle * 0.14);
		return clamp(0.14 + 0.38 * sheath_slope + 0.34 * collar_lip - 0.32 * pith_crevice * (0.65 + 0.35 * micro_pit) + 0.16 * sub_scar + frayed_fiber - 0.11 * (1.0 - micro_pit), 0.0, 1.22);
	} else if (abs(species - 7.0) < 0.5) {
		// SilverBirch: smooth papery bark with horizontal lenticel bands + occasional knot scars
		float band = sin(v_h * 8.5 + fbm2(vec2(u_ang * 1.4, v_h * 0.7)) * 2.2);
		float fine = value_noise(vec2(u_ang * 3.0, v_h * 8.0)) - 0.5;
		base_h = 0.5 + 0.30 * band + 0.14 * fine;
	} else if (abs(species - 8.0) < 0.5) {
		// AlienCrystalSpire: sharp faceted prismatic planes
		float facet = abs(sin(u_ang * 3.0 + v_h * 0.65));
		float stria = sin(v_h * 8.0 + u_ang * 2.0);
		return 0.3 + 0.5 * facet + 0.2 * stria + junction * 0.12;
	} else if (abs(species - 10.0) < 0.5) {
		// AlienSporeUmbrella: thick upward-flowing fibrous fungal stipe ribs that flare near cap collar
		float flow = fbm2(vec2(u_ang * 1.6, v_h * 0.40)) * 1.9 + knot_swirl * 1.4;
		float rib = pow(0.5 + 0.5 * cos(u_ang * 10.0 + flow), 1.35);
		base_h = mix(0.24, 0.88, rib);
	} else {
		// Thick vertical upward-flowing bark ribs (species-modulated rib count & upward flow warp)
		float rib_count = (abs(species - 1.0) < 0.5 || abs(species - 3.0) < 0.5) ? 6.0
			: (species > 8.5 ? 5.0 : (abs(species - 2.0) < 0.5 ? 4.0 : 7.0));
		float twist_shear = (abs(species - 2.0) < 0.5 || species > 8.5) ? 1.65 : 0.28;
		float upward_flow = fbm2(vec2(u_ang * 1.35, v_h * 0.32 + seed_val * 0.05)) * 2.6 + v_h * twist_shear + knot_swirl * 2.1;
		float thick_rib = pow(0.5 + 0.5 * cos(u_ang * rib_count + upward_flow), 1.45);
		float sub_rib = pow(0.5 + 0.5 * cos(u_ang * (rib_count * 2.0) + upward_flow * 1.35 + 1.1), 1.6) * 0.28;
		float fine_grain = (value_noise(vec2(u_ang * 12.0, v_h * 5.5)) - 0.5) * 0.14;
		base_h = clamp(0.18 + thick_rib * 0.66 + sub_rib + fine_grain, 0.0, 1.0);
	}

	// Smooth out intermittently into calm cambium, thicken & deepen near branch junctions & knots
	float smoothed = mix(base_h, 0.50 + (base_h - 0.50) * 0.24, smooth_patch * (1.0 - junction * 0.75));
	float thickened = mix(smoothed, smoothstep(0.18, 0.86, smoothed) * 1.16 + 0.06, junction * 0.78);
	return clamp(mix(thickened, 0.62 + knot_rings * 0.38, knot_swirl * 0.75), 0.0, 1.25);
}

// Procedural Voronoi multi-leaf cluster cutout (zero external textures)
// Returns: x = leaf coverage [0..1], y = vein/midrib highlight [0..1], z = per-leaf tint variation [0..1]
vec3 eval_leaf_cluster_sdf(vec2 centered, float phase, float style) {
	float r = length(centered);
	if (r > 1.02) {
		return vec3(0.0);
	}

	bool is_conifer = (abs(style - 1.0) < 0.5) || (abs(style - 3.0) < 0.5);
	bool is_willow = (abs(style - 4.0) < 0.5) || (abs(style - 9.0) < 0.5);
	bool is_crystal = abs(style - 8.0) < 0.5;
	bool is_spore = abs(style - 10.0) < 0.5;
	bool is_palm_frond = abs(style - 14.0) < 0.5;
	bool is_alien_frond = (style > 8.5) && !is_palm_frond;

	float grid_scale = is_conifer ? 3.2 : (is_willow ? 2.9 : 2.6);
	vec2 p = centered * grid_scale + vec2(phase * 17.3, phase * 9.7);
	vec2 ip = floor(p);
	vec2 fp = fract(p);

	float best_cov = 0.0;
	float best_vein = 0.0;
	float best_id = 0.5;

	for (int dy = -1; dy <= 1; dy++) {
		for (int dx = -1; dx <= 1; dx++) {
			vec2 cell = vec2(float(dx), float(dy));
			vec2 cid = ip + cell;
			vec2 rnd = hash22(cid);
			vec2 center_in_cell = cell + 0.22 + 0.56 * rnd - fp;

			// Orient leaf outward from cluster center (or downward for weeping willow)
			vec2 cell_world = (cid + 0.5 - vec2(phase * 17.3, phase * 9.7)) / grid_scale;
			float base_ang = is_willow
				? (-1.570796 + (rnd.x - 0.5) * 0.65)
				: ((dot(cell_world, cell_world) > 1e-6) ? atan(cell_world.y, cell_world.x) : (rnd.x * 6.28318));
			float out_ang = base_ang + (rnd.x - 0.5) * (is_willow ? 0.35 : 1.25);
			float ca = cos(out_ang);
			float sa = sin(out_ang);
			vec2 lp = vec2(ca * center_in_cell.x + sa * center_in_cell.y,
						  -sa * center_in_cell.x + ca * center_in_cell.y);

			float leaf_shape = 0.0;
			float vein = 0.0;
			if (is_conifer) {
				// Conifer / Redwood needle spray: 3 sharp radiating needles per cell
				float needle_a = smoothstep(0.11, 0.03, abs(lp.y)) * smoothstep(0.58, 0.15, abs(lp.x));
				float needle_b = smoothstep(0.09, 0.025, abs(lp.y - lp.x * 0.42)) * smoothstep(0.52, 0.12, abs(lp.x));
				float needle_c = smoothstep(0.09, 0.025, abs(lp.y + lp.x * 0.42)) * smoothstep(0.52, 0.12, abs(lp.x));
				leaf_shape = max(needle_a, max(needle_b, needle_c));
				vein = needle_a * 0.8;
			} else if (is_crystal) {
				// Prismatic hexagonal diamond crystal shard
				float d = abs(lp.x) * 1.1 + abs(lp.y) * 2.2;
				leaf_shape = smoothstep(0.62, 0.42, d);
				vein = smoothstep(0.12, 0.02, abs(lp.y)) * smoothstep(0.55, 0.0, abs(lp.x));
			} else if (is_spore) {
				// Bioluminescent rounded fungal spore disc & luminous rim
				float d = length(lp * vec2(1.15, 1.35));
				leaf_shape = smoothstep(0.56, 0.36, d);
				vein = smoothstep(0.18, 0.45, d) * leaf_shape * 1.25;
			} else if (is_willow) {
				// Slender elongated pendulous willow leaves
				float d = length(vec2(lp.x * 0.95, lp.y * 3.6));
				leaf_shape = smoothstep(0.68, 0.38, d);
				vein = smoothstep(0.05, 0.01, abs(lp.y)) * smoothstep(0.55, -0.35, lp.x);
			} else if (is_palm_frond) {
				// NZ Nikau pinnate palm leaflets radiating along central rachis
				float pinna_band = 0.5 + 0.5 * cos((lp.x * 16.0 - abs(lp.y) * 5.0) * 3.14159265);
				float lance = smoothstep(0.58, 0.14, abs(lp.x)) * smoothstep(0.32, 0.06, abs(lp.y));
				leaf_shape = max(smoothstep(0.06, 0.02, abs(lp.y)) * smoothstep(0.55, 0.10, abs(lp.x)), lance * smoothstep(0.28, 0.62, pinna_band));
				vein = smoothstep(0.05, 0.01, abs(lp.y)) * smoothstep(0.52, -0.35, lp.x);
			} else if (is_alien_frond) {
				// Alien bioluminescent frond petal with glowing central rib & spore tip
				float w = mix(0.28, 0.06, clamp(lp.x * 0.9 + 0.5, 0.0, 1.0));
				float d = length(vec2(lp.x * 1.35, lp.y / max(0.05, w * 1.8)));
				leaf_shape = smoothstep(0.72, 0.42, d);
				float rib = smoothstep(0.075, 0.015, abs(lp.y)) * smoothstep(0.55, -0.2, lp.x);
				float spore = smoothstep(0.16, 0.05, length(lp - vec2(0.28, 0.0)));
				vein = max(rib, spore * 1.35);
			} else {
				// Broadleaf Oak / Baobab / Banyan / Birch / Krummholz ovate leaf with serrated margin
				float taper = mix(0.36, 0.12, clamp(lp.x * 0.85 + 0.45, 0.0, 1.0));
				float serration = 0.025 * sin(lp.x * 26.0);
				float d = length(vec2(lp.x * 1.45, lp.y / max(0.08, (taper + serration) * 1.7)));
				leaf_shape = smoothstep(0.76, 0.46, d);
				vein = smoothstep(0.05, 0.01, abs(lp.y)) * smoothstep(0.45, -0.35, lp.x);
			}

			if (leaf_shape > best_cov) {
				best_cov = leaf_shape;
				best_vein = vein;
				best_id = rnd.y;
			}
		}
	}

	float disc_envelope = 1.0 - smoothstep(0.58, 1.0, r);
	return vec3(best_cov * disc_envelope, best_vein, best_id);
}

void vertex() {
	v_uv = UV;
	v_uv2 = UV2;
	v_color = COLOR;
	v_local_pos = VERTEX;

	if (u_render_mode == 0) {
		// Mode 0: Legacy Micro-Voxel Cube Mode (TestSeedNatureFoundrySite)
		float local_h = max(0.0, INSTANCE_CUSTOM.r);
		float trunk_h = max(1.0, INSTANCE_CUSTOM.g);
		float stiffness = max(1.5, INSTANCE_CUSTOM.b);
		v_is_foliage = INSTANCE_CUSTOM.a;
		v_species = u_species_id;
		v_height_norm = clamp(local_h / trunk_h, 0.0, 1.4);
		float inst_brown0 = max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8;
		v_brown_factor = clamp(max(u_season_shed * (1.0 - smoothstep(0.15, 0.72, v_height_norm)), inst_brown0), 0.0, 1.0);

		vec3 world_origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		vec3 tree_sway = eval_trunk_sway(local_h, trunk_h, stiffness, u_wind_vel, u_wind_time, world_origin);
		float flutter_h = eval_leaf_flutter_harmonic(world_origin + VERTEX, 0.0, u_wind_time);
		float flutter = v_is_foliage * flutter_h * (0.018 + clamp(length(u_wind_vel) * 0.0045, 0.0, 0.07));
		vec3 total_sway = tree_sway + vec3(flutter, flutter * 0.4, -flutter * 0.6);
		VERTEX += (inverse(mat3(MODEL_MATRIX))) * total_sway;
		v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
		v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
	} else if (u_render_mode == 1) {
		// Mode 1: Tapered CW Bark & Branch Mode
		v_is_foliage = 0.0;
		v_species = u_species_id;
		v_biolum = u_biolum_strength;
		v_brown_factor = clamp(u_season_shed, 0.0, 1.0);
		float local_h = max(0.0, VERTEX.y);
		v_height_norm = clamp(local_h / max(1.0, u_trunk_height), 0.0, 1.5);

		vec3 trunk_sway = eval_trunk_sway(local_h, u_trunk_height, u_wood_stiffness, u_wind_vel, u_wind_time, u_tree_root_world);

		// Secondary bough wave bend driven by UV2.x (branch depth) & UV2.y (branch phase)
		float bough_depth = clamp(UV2.x, 0.0, 2.0);
		float wind_mag = length(u_wind_vel);
		vec2 wind_dir = wind_mag > 0.01 ? (u_wind_vel / wind_mag) : vec2(1.0, 0.0);
		float bough_wave = sin(u_wind_time * 2.35 + UV2.y * 6.28318 + u_tree_root_world.x * 0.23 + u_tree_root_world.z * 0.19);
		float bough_amp = bough_depth * (0.016 + clamp(wind_mag * 0.009, 0.0, 0.11)) * clamp(UV.y, 0.0, 1.0);
		vec3 bough_sway = vec3(wind_dir.x * bough_wave * bough_amp, bough_wave * bough_amp * 0.35, wind_dir.y * bough_wave * bough_amp);

		vec3 local_sway = (inverse(mat3(MODEL_MATRIX))) * (trunk_sway + bough_sway);
		VERTEX += local_sway;
		v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
		v_world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
	} else if (u_render_mode == 2) {
		// Mode 2: Chlorophyll Leaf-Cluster Card Mode (MultiMeshInstance3D)
		v_is_foliage = 1.0;
		v_species = u_species_id;
		v_biolum = u_biolum_strength;
		v_crown_radial = COLOR.a;
		v_wind_phase = INSTANCE_CUSTOM.a;

		vec3 cluster_world = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		float card_size = max(0.20, length(MODEL_MATRIX[0].xyz));
		float local_h = max(0.0, cluster_world.y - u_tree_root_world.y);
		v_height_norm = clamp(local_h / max(1.0, u_trunk_height), 0.0, 1.5);

		// 3-Octave Hierarchical Wind:
		// Octave 1: Euler-Bernoulli trunk cantilever sway
		vec3 trunk_sway = eval_trunk_sway(local_h, u_trunk_height, u_wood_stiffness, u_wind_vel, u_wind_time, u_tree_root_world);

		// Octave 2: Mid-frequency bough wave
		float wind_mag = length(u_wind_vel);
		float bough_t = u_wind_time * 2.35 + v_wind_phase * 6.28318 + cluster_world.x * 0.27 + cluster_world.z * 0.21;
		float bough_amp = (0.04 + clamp(wind_mag * 0.018, 0.0, 0.24)) * (0.35 + 0.65 * v_crown_radial);
		vec3 bough_sway = vec3(cos(bough_t), 0.35 * sin(bough_t * 1.3), sin(bough_t)) * bough_amp;

		// Octave 3: High-frequency per-corner leaf flutter
		float roll_ang = v_wind_phase * 6.28318 + sin(u_wind_time * 2.1 + v_wind_phase * 11.0) * 0.12;
		float cr = cos(roll_ang);
		float sr = sin(roll_ang);
		vec2 rot_xy = vec2(cr * VERTEX.x - sr * VERTEX.y, sr * VERTEX.x + cr * VERTEX.y);

		float flut_harm = eval_leaf_flutter_harmonic(cluster_world + vec3(VERTEX.xy, 0.0), v_wind_phase, u_wind_time);
		float flut_amp = (0.025 + clamp(wind_mag * 0.012, 0.0, 0.10)) * card_size * (0.55 + 0.45 * v_crown_radial);
		float flut_x = flut_harm * flut_amp;
		float flut_y = cos(u_wind_time * 8.4 + v_wind_phase * 23.0 + VERTEX.x * 4.5 + VERTEX.y * 3.7) * flut_amp * 0.7;

		// Camera-facing billboard card expansion
		vec3 cam_right = normalize(INV_VIEW_MATRIX[0].xyz);
		vec3 cam_up = normalize(INV_VIEW_MATRIX[1].xyz);
		vec3 cam_fwd = normalize(INV_VIEW_MATRIX[2].xyz);

		vec3 world_pos = cluster_world + trunk_sway + bough_sway
			+ cam_right * (rot_xy.x * card_size + flut_x)
			+ cam_up * (rot_xy.y * card_size + flut_y)
			+ cam_fwd * (0.05 * card_size * v_crown_radial);

		VERTEX = (inverse(MODEL_MATRIX) * vec4(world_pos, 1.0)).xyz;
		v_world_pos = world_pos;

		// Spherical canopy-normal transfer (decoded from INSTANCE_CUSTOM.rgb)
		vec3 canopy_n_local = normalize(INSTANCE_CUSTOM.rgb * 2.0 - 1.0);
		vec3 canopy_n_world = normalize(mat3(MODEL_MATRIX) * canopy_n_local + vec3(0.0, 0.16, 0.0));
		NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * canopy_n_world);
		v_world_normal = canopy_n_world;
		float bottom_frond = smoothstep(0.60, 0.14, v_height_norm) * smoothstep(0.35, -0.45, canopy_n_local.y);
		float inst_brown2 = max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8;
		v_brown_factor = clamp(max(u_season_shed * (0.35 + 0.85 * bottom_frond + 0.25 * (1.0 - v_crown_radial)), inst_brown2 * (0.55 + 0.65 * bottom_frond)), 0.0, 1.0);
	} else {
		// Mode 3: Far-LOD Batched Octahedral / Billboard Canopy Impostor
		float tree_h = max(2.0, INSTANCE_CUSTOM.r);
		float stiffness = max(1.5, INSTANCE_CUSTOM.g);
		v_species = INSTANCE_CUSTOM.b;
		v_biolum = INSTANCE_CUSTOM.a;
		v_is_foliage = 1.0;
		v_brown_factor = clamp(max(u_season_shed, max(0.0, COLOR.r - max(COLOR.g, COLOR.b)) * 1.8), 0.0, 1.0);

		vec3 root_world = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
		v_root_y = root_world.y;
		float width = max(1.5, length(MODEL_MATRIX[0].xyz));
		float height = max(2.0, length(MODEL_MATRIX[1].xyz));

		vec3 to_cam = CAMERA_POSITION_WORLD - root_world;
		float dist = max(0.001, length(to_cam));
		vec3 fwd = to_cam / dist;
		vec3 raw_right = cross(vec3(0.0, 1.0, 0.0), fwd);
		vec3 right = length(raw_right) > 0.001 ? normalize(raw_right) : vec3(1.0, 0.0, 0.0);
		vec3 cam_up = normalize(cross(fwd, right));
		vec3 up_vec = normalize(mix(vec3(0.0, 1.0, 0.0), cam_up, 0.55));

		v_imp_right = right;
		v_imp_up = up_vec;
		v_imp_fwd = fwd;

		float h_frac = clamp(VERTEX.y, 0.0, 1.0);
		v_height_norm = h_frac;
		vec3 sway = eval_trunk_sway(h_frac * tree_h, tree_h, stiffness, u_wind_vel, u_wind_time, root_world);

		vec3 world_pos = root_world + sway + right * (VERTEX.x * width) + up_vec * (VERTEX.y * height);
		VERTEX = (inverse(MODEL_MATRIX) * vec4(world_pos, 1.0)).xyz;
		v_world_pos = world_pos;
		v_world_normal = normalize(mix(up_vec, fwd, 0.55));
		NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * v_world_normal);
	}
}

void fragment() {
	vec3 view_dir = normalize(CAMERA_POSITION_WORLD - v_world_pos);
	vec3 sun_dir = normalize(u_sun_dir);
	vec3 dPdx_world = dFdx(v_world_pos);
	vec3 dPdy_world = dFdy(v_world_pos);
	float tree_nyquist = nyquist_bump_fade(v_world_pos, 0.45);
	float tree_dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
	vec3 base_view_n = normalize(mat3(VIEW_MATRIX) * normalize(v_world_normal));
	float bump_w = bump_lod_weight(v_world_pos, CAMERA_POSITION_WORLD, base_view_n, VIEW, 18.0, 52.0) * tree_nyquist;

	if (u_render_mode == 0) {
		// Legacy Cube Mode (bark cubes receive the same upward flowing vertical bark ribs & knots)
		vec3 base_col = COLOR.rgb;
		if (v_is_foliage < 0.5 && bump_w > 0.01) {
			vec2 bark_uv = vec2(atan(v_world_pos.z, v_world_pos.x) * 0.1591549 + 0.5, v_height_norm);
			float furrow0 = eval_bark_furrow(bark_uv, vec2(0.0), v_world_pos, v_species, u_trunk_height, u_tree_seed, 0.0);
			vec3 wn0 = normalize(v_world_normal);
			vec3 pn0;
			if (tree_dist < 18.0) {
				float f_eps = 0.02;
				float fu0 = eval_bark_furrow(bark_uv + vec2(f_eps, 0.0), vec2(0.0), v_world_pos, v_species, u_trunk_height, u_tree_seed, 0.0);
				float fv0 = eval_bark_furrow(bark_uv, vec2(0.0), v_world_pos + vec3(0.0, f_eps * 3.0, 0.0), v_species, u_trunk_height, u_tree_seed, 0.0);
				vec3 up0 = abs(wn0.y) < 0.95 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
				vec3 t0 = normalize(cross(up0, wn0));
				vec3 b0 = normalize(cross(wn0, t0));
				pn0 = normalize(wn0 + (t0 * ((furrow0 - fu0) * 5.0) + b0 * ((furrow0 - fv0) * 3.6)) * bump_w);
			} else {
				vec3 g0 = bump_screen_space_grad(furrow0, wn0, dPdx_world, dPdy_world, 1.4);
				pn0 = normalize(wn0 - g0 * (0.45 * bump_w));
			}
			NORMAL = normalize(mat3(VIEW_MATRIX) * pn0);
			base_col *= mix(1.0, mix(0.82, 1.16, clamp(furrow0, 0.0, 1.0)), bump_w);
		}
		float crown_sun = mix(0.86, 1.16, clamp(v_height_norm, 0.0, 1.0));
		vec3 dry_col0 = mix(vec3(0.42, 0.30, 0.15), vec3(0.60, 0.44, 0.20), clamp(v_height_norm, 0.0, 1.0));
		ALBEDO = mix(clamp(base_col * crown_sun, vec3(0.0), vec3(1.0)), dry_col0, v_brown_factor * v_is_foliage);
		ROUGHNESS = mix(mix(0.88, 0.56, v_is_foliage), 0.90, v_brown_factor * v_is_foliage);
		float cos_scatter = dot(view_dir, -sun_dir);
		float hg_phase = eval_dual_lobe_hg(cos_scatter, 0.62, -0.25, 0.30);
		float rim_sheen = pow(1.0 - clamp(dot(normalize(v_world_normal), view_dir), 0.0, 1.0), 3.0) * v_is_foliage;
		SPECULAR = mix(mix(0.14, 0.42 + rim_sheen * 0.28, v_is_foliage), 0.08, v_brown_factor * v_is_foliage);
		BACKLIGHT = ALBEDO * (v_is_foliage * (1.0 - v_brown_factor * 0.72) * u_subsurface_translucency * (0.45 + 0.65 * hg_phase) * vec3(0.82, 1.18, 0.52));
		EMISSION = ALBEDO * vec3(0.85, 1.05, 0.72) * (rim_sheen * 0.14 * (1.0 - v_brown_factor));
	} else if (u_render_mode == 1) {
		// Mode 1: Tapered Bark Mode
		if (u_lod_fade < 0.999 && bayer4x4(FRAGCOORD.xy) > u_lod_fade) {
			discard;
		}

		float palm_weight = clamp(max(u_palm_bark_weight, max(step(13.5, v_species), step(0.18, v_uv2.x) * step(v_uv2.x, 0.35))), 0.0, 1.0);
		vec3 wn = normalize(v_world_normal);
		float furrow = 0.5;
		float furrow_vis = 0.5;
		if (bump_w > 0.01) {
			float junction_hint = clamp(1.0 - v_color.a, 0.0, 1.0);
			furrow = eval_bark_furrow(v_uv, v_uv2, v_local_pos, v_species, u_trunk_height, u_tree_seed, junction_hint);
			furrow_vis = mix(0.5, furrow, bump_w);
			float bump_strength = mix((v_species > 2.5) ? 0.46 : 0.38, 0.62, palm_weight) * (1.0 + junction_hint * 0.55) * bump_w;
			vec3 perturbed_wn;
			if (tree_dist < 18.0) {
				float eps = mix(0.015, 0.004, palm_weight);
				float fu = eval_bark_furrow(v_uv + vec2(eps, 0.0), v_uv2, v_local_pos, v_species, u_trunk_height, u_tree_seed, junction_hint);
				float fv = eval_bark_furrow(v_uv + vec2(0.0, eps * palm_weight), v_uv2, v_local_pos + vec3(0.0, eps * 4.0, 0.0), v_species, u_trunk_height, u_tree_seed, junction_hint);
				vec3 up_ref = abs(wn.y) < 0.95 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
				vec3 tang = normalize(cross(up_ref, wn));
				vec3 bitang = normalize(cross(wn, tang));
				perturbed_wn = normalize(wn + tang * ((furrow - fu) * bump_strength * 14.0) + bitang * ((furrow - fv) * bump_strength * mix(10.0, 15.0, palm_weight)));
			} else {
				vec3 bark_grad = bump_screen_space_grad(furrow, wn, dPdx_world, dPdy_world, 1.4);
				perturbed_wn = normalize(wn - bark_grad * (bump_strength * 0.58));
			}
			NORMAL = normalize(mat3(VIEW_MATRIX) * perturbed_wn);
		}

		vec3 bark_col = mix(v_color.rgb * 0.84, u_bark_highlight, clamp(furrow_vis, 0.0, 1.0) * 0.30) * mix(0.78, 1.18, clamp(furrow_vis, 0.0, 1.0));
		if (palm_weight > 0.5) {
			float v_norm = v_uv.y;
			float r_frac = fract((v_norm - 0.04) * 12.0 + u_tree_seed * 0.18 + 0.10 * sin(v_uv.x * 6.2831853 + u_tree_seed));
			float palm_lip = exp(-pow((r_frac - 0.79) / 0.055, 2.0));
			float palm_crevice = exp(-pow((r_frac - 0.89) / 0.050, 2.0));
			bark_col = mix(bark_col, bark_col * vec3(1.18, 1.12, 1.02) + vec3(0.04, 0.03, 0.02), palm_lip * 0.50);
			bark_col = mix(bark_col, bark_col * vec3(0.42, 0.34, 0.25), palm_crevice * 0.78);
			bark_col = mix(bark_col, vec3(0.46, 0.33, 0.18) * mix(0.78, 1.15, clamp(furrow_vis, 0.0, 1.0)), v_brown_factor * 0.75);
		}

		// SilverBirch horizontal dark lenticels
		if (abs(v_species - 7.0) < 0.5) {
			float lenticel = smoothstep(0.74, 0.90, furrow_vis) * step(0.32, value_noise(vec2(v_uv.x * 6.0, v_local_pos.y * 5.0)));
			bark_col = mix(v_color.rgb * mix(0.90, 1.08, furrow_vis), u_bark_highlight, lenticel * 0.85);
		} else if (abs(v_species - 8.0) < 0.5) {
			// AlienCrystalSpire prismatic highlight facets
			bark_col = mix(v_color.rgb, u_bark_highlight, smoothstep(0.45, 0.92, furrow_vis) * 0.72);
		}

		// Moss & lichen height-blend near root flares, upper boughs & hanging vines (terrestrial & non-crystal trees)
		float moss_mask = 0.0;
		bool is_hanging_vine = (v_uv2.x > 2.1);
		if (abs(v_species - 8.0) >= 0.5 && abs(v_species - 10.0) >= 0.5) {
			float moss_noise = fbm2(v_local_pos.xz * 2.8 + vec2(v_local_pos.y * 1.4, u_tree_seed * 0.01));
			float root_band = smoothstep(max(2.6, u_trunk_height * 0.22), 0.10, v_local_pos.y);
			float bough_top_moss = smoothstep(0.32, 0.85, wn.y) * smoothstep(0.5, 1.5, v_uv2.x);
			float up_bias = smoothstep(-0.15, 0.55, wn.y + 0.25);
			float base_moss = clamp(max(root_band * up_bias, bough_top_moss * 0.72) * smoothstep(0.30, 0.72, moss_noise), 0.0, 0.90);
			moss_mask = is_hanging_vine ? clamp(0.62 + 0.35 * moss_noise, 0.0, 0.95) : base_moss;
			vec3 moss_col = mix(vec3(0.08, 0.24, 0.10), vec3(0.28, 0.44, 0.16), smoothstep(0.48, 0.85, moss_noise));
			if (is_hanging_vine) {
				moss_col = mix(moss_col, vec3(0.10, 0.38, 0.24), 0.45);
			}
			bark_col = mix(bark_col, moss_col, moss_mask);
		}

		ALBEDO = clamp(bark_col, vec3(0.0), vec3(1.0));
		ROUGHNESS = clamp(u_bark_roughness + (0.5 - furrow_vis) * 0.16 + moss_mask * 0.06, 0.08, 0.98);
		SPECULAR = (abs(v_species - 8.0) < 0.5) ? 0.78 : mix(0.10, 0.26, furrow_vis);

		// Twilight & canopy-shade mask for bioluminescent bark sap veins & hanging vine accents
		float twilight_f = smoothstep(0.36, -0.06, sun_dir.y);
		float shade_f = smoothstep(0.30, -0.45, dot(wn, sun_dir));
		float shade_twilight = clamp(max(twilight_f, shade_f * 0.72), 0.14, 1.0);

		vec3 bark_emission = vec3(0.0);
		if (v_biolum > 0.01) {
			float bio_norm = clamp(v_biolum / 3.5, 0.0, 1.0);
			float vein_noise = fbm2(v_local_pos.xz * 2.4 + vec2(v_local_pos.y * 1.5, u_tree_seed * 0.01));
			float vein_mask = smoothstep(0.70, 0.95, 1.0 - furrow_vis) * smoothstep(0.32, 0.82, vein_noise + 0.28);
			float pulse = 0.65 + 0.35 * sin(u_wind_time * 2.2 + v_local_pos.y * 1.8 + v_uv.x * 6.28318);
			bark_emission += u_biolum_color * vein_mask * bio_norm * pulse * mix(0.45, 0.82, shade_twilight);
		}
		if (is_hanging_vine) {
			// Subtle bioluminescent tendril nodes along hanging jungle vines in shade/twilight
			float vine_node = pow(0.5 + 0.5 * sin(v_local_pos.y * 4.6 + v_uv2.y * 19.0 + u_tree_seed * 0.1), 4.0);
			float vine_pulse = 0.60 + 0.40 * sin(u_wind_time * 1.9 + v_uv2.y * 6.28318 + v_local_pos.y * 1.1);
			vec3 vine_bio_col = (v_biolum > 0.01) ? u_biolum_color : vec3(0.18, 0.88, 0.68);
			bark_emission += vine_bio_col * vine_node * vine_pulse * shade_twilight * (v_biolum > 0.01 ? 0.55 : 0.22);
		} else if (moss_mask > 0.25 && shade_twilight > 0.35) {
			// Subtle epiphytic spore glow in shaded buttress moss crevices
			float spore_dot = smoothstep(0.74, 0.92, value_noise(v_local_pos.xz * 5.5 + vec2(v_local_pos.y * 3.2, u_tree_seed * 0.03)));
			bark_emission += vec3(0.16, 0.82, 0.64) * spore_dot * moss_mask * smoothstep(0.35, 0.95, shade_twilight) * 0.14;
		}
		EMISSION = bark_emission;
	} else if (u_render_mode == 2) {
		// Mode 2: Chlorophyll Leaf-Cluster Card Mode
		vec2 centered = v_uv * 2.0 - 1.0;
		vec3 leaf_data = eval_leaf_cluster_sdf(centered, v_wind_phase, u_leaf_style);
		float leaf_cov = leaf_data.x;
		float vein_hi = leaf_data.y;
		float leaf_var = leaf_data.z;

		float dither = bayer4x4(FRAGCOORD.xy);
		if (leaf_cov < mix(0.28, 0.58, dither) || (u_lod_fade < 0.999 && dither > u_lod_fade)) {
			discard;
		}

		// Lush alien chlorophyll hue-shifting across canopy depth, height & leaf variation:
		// Sunlit upper outer crowns shift warm chartreuse-lime; shaded understory/inner crowns shift cool jade-teal.
		float canopy_macro = fbm2(v_world_pos.xz * 0.12 + vec2(v_world_pos.y * 0.08, v_wind_phase * 3.1));
		float radial_01 = clamp(v_crown_radial, 0.0, 1.0);
		float height_01 = clamp(v_height_norm, 0.0, 1.0);
		float sun_wrap_n = clamp(dot(normalize(v_world_normal), sun_dir) * 0.5 + 0.5, 0.0, 1.0);
		float warm_canopy = clamp(radial_01 * 0.50 + height_01 * 0.32 + sun_wrap_n * 0.28 - 0.18, 0.0, 1.0);

		float hue_delta = mix(0.24, -0.18, warm_canopy) + (leaf_var - 0.5) * 0.22 + (canopy_macro - 0.5) * 0.16;
		vec3 shifted_leaf = hue_shift_rgb(v_color.rgb, hue_delta) * mix(0.82, 1.18, leaf_var);
		// Cool teal understory tint vs warm tropical chartreuse sunlit tip
		vec3 shadow_teal = shifted_leaf * vec3(0.76, 0.96, 1.12);
		vec3 sunlit_chartreuse = shifted_leaf * vec3(1.12, 1.10, 0.78);
		vec3 base_leaf = mix(shadow_teal, sunlit_chartreuse, warm_canopy);

		float crown_ao = mix(0.56, 1.08, radial_01);
		vec3 leaf_col = base_leaf * crown_ao + base_leaf * vein_hi * 0.18;
		vec3 dry_frond_col = mix(vec3(0.42, 0.30, 0.14), vec3(0.62, 0.46, 0.22), clamp(radial_01 * 0.65 + vein_hi * 0.35, 0.0, 1.0)) * crown_ao;
		leaf_col = mix(leaf_col, dry_frond_col, v_brown_factor);
		ALBEDO = clamp(leaf_col, vec3(0.0), vec3(1.0));
		ROUGHNESS = mix(mix(0.62, 0.40, radial_01), 0.90, v_brown_factor);
		vec3 leaf_wn = normalize(v_world_normal);
		float view_rim_f = pow(1.0 - clamp(dot(leaf_wn, view_dir), 0.0, 1.0), 3.0);
		float sun_rim_wrap = 0.35 + 0.65 * clamp(dot(leaf_wn, sun_dir) * 0.5 + 0.5, 0.0, 1.0);
		float foliage_rim_sheen = view_rim_f * sun_rim_wrap * (0.45 + 0.55 * radial_01);
		SPECULAR = mix((abs(u_leaf_style - 8.0) < 0.5) ? 0.72 : (0.36 + foliage_rim_sheen * 0.34), 0.08, v_brown_factor);

		// Dual-lobe Henyey-Greenstein subsurface scattering (BACKLIGHT) + view-angle foliage rim-sheen
		float trans_scale = clamp(u_subsurface_translucency * 1.45, 0.24, 1.28) * (1.0 - v_brown_factor * 0.78);
		float outer_trans = mix(0.32, 0.92, radial_01) * trans_scale;
		float is_alien_style = step(8.5, u_leaf_style) * (1.0 - step(13.5, u_leaf_style));
		vec3 sss_tint = mix(vec3(0.78, 1.24, 0.42), mix(vec3(0.68, 1.20, 0.88), u_biolum_color * 1.25 + vec3(0.20), 0.55), is_alien_style);
		float cos_scatter = dot(view_dir, -sun_dir);
		float hg_dual = eval_dual_lobe_hg(cos_scatter, 0.64, -0.26, 0.28);
		BACKLIGHT = ALBEDO * outer_trans * sss_tint * (0.42 + 0.78 * hg_dual);

		float sky_trans = max(0.0, sun_dir.y) * (0.28 + 0.72 * radial_01);
		float rim = 1.0 - smoothstep(0.18, 0.85, leaf_cov);
		vec3 rim_sheen_col = mix(vec3(0.74, 0.94, 0.78), vec3(1.0, 0.98, 0.86), max(sun_dir.y, 0.0));
		vec3 sss_glow = (ALBEDO * sss_tint * (hg_dual * (0.22 + 0.38 * outer_trans + 0.16 * rim) + sky_trans * outer_trans * 0.08)
					  + ALBEDO * rim_sheen_col * (foliage_rim_sheen * 0.22)) * (1.0 - v_brown_factor * 0.85);
		EMISSION = sss_glow;

		// Subtle bioluminescent canopy & understory accents in shade / twilight
		float twilight_f = smoothstep(0.36, -0.06, sun_dir.y);
		float canopy_shade_f = clamp((1.0 - radial_01 * 0.75) * 0.65 + smoothstep(0.35, -0.45, dot(normalize(v_world_normal), sun_dir)) * 0.55, 0.0, 1.0);
		float shade_twilight = clamp(max(twilight_f, canopy_shade_f * 0.75), 0.12, 1.0);
		float pulse = 0.65 + 0.35 * sin(u_wind_time * 2.1 + v_wind_phase * 6.28318 + v_world_pos.x * 0.25 + v_world_pos.z * 0.25 + length(centered) * 3.8);

		if (v_biolum > 0.01) {
			float bio_norm = clamp(v_biolum / 3.5, 0.0, 1.0);
			float spore_glow = smoothstep(0.26, 1.0, vein_hi) * (0.35 + 0.65 * radial_01);
			EMISSION += u_biolum_color * spore_glow * bio_norm * pulse * mix(0.45, 0.92, shade_twilight);
		} else if (shade_twilight > 0.28) {
			// Subtle Avatar-style nocturnal/shade bioluminescent midrib & tip spore accents on tropical canopies
			float vein_accent = smoothstep(0.38, 0.95, vein_hi) * smoothstep(0.55, 0.95, leaf_var);
			float tip_dew = rim * smoothstep(0.65, 0.98, canopy_macro);
			vec3 jungle_bio = mix(vec3(0.14, 0.92, 0.72), vec3(0.32, 0.84, 1.00), leaf_var);
			EMISSION += jungle_bio * (vein_accent * 0.75 + tip_dew * 0.45) * pulse * smoothstep(0.28, 0.92, shade_twilight) * 0.20;
		}
	} else {
		// Mode 3: Far-LOD Octahedral / Billboard Canopy Impostor
		if (v_root_y > u_slice_y + 1.0) {
			discard;
		}

		float lod_alpha = v_color.a;
		float dither = bayer4x4(FRAGCOORD.xy);
		if (lod_alpha < 0.02 || dither > lod_alpha) {
			discard;
		}

		float ux = (v_uv.x - 0.5) * 2.0; // [-1 .. +1]
		float uy = v_uv.y;               // [0 .. 1] (0 = root, 1 = tip)

		// Trunk silhouette (with flared root buttress)
		float buttress = uy < 0.10 ? (1.0 - uy / 0.10) * 0.065 : 0.0;
		float trunk_half_w = mix(0.095, 0.032, clamp(uy / 0.65, 0.0, 1.0)) + buttress;
		bool in_trunk = (uy < 0.62) && (abs(ux) < trunk_half_w);

		// Multi-lobe octahedral canopy silhouette shaped by species (0..13)
		float crown_cov = 0.0;
		vec3 crown_local_n = vec3(0.0, 0.6, 0.8);
		bool is_conifer = (abs(v_species - 1.0) < 0.5) || (abs(v_species - 3.0) < 0.5);
		bool is_spire = abs(v_species - 8.0) < 0.5;
		bool is_umbrella = (abs(v_species - 5.0) < 0.5) || (abs(v_species - 6.0) < 0.5) || (abs(v_species - 10.0) < 0.5) || (abs(v_species - 12.0) < 0.5);
		if (is_conifer || is_spire) {
			// Conifer / Redwood / Crystal Spire: stepped conical tiers
			float t_y = clamp((uy - 0.22) / 0.78, 0.0, 1.0);
			if (uy > 0.22) {
				float tier_wave = is_spire ? (1.0 + 0.08 * sin(t_y * 16.0)) : (1.0 + 0.18 * sin(t_y * 24.0));
				float cone_w = (1.0 - t_y * (is_spire ? 0.94 : 0.88)) * (is_spire ? 0.36 : 0.88) * tier_wave;
				float edge_jostle = is_spire ? (0.03 * sin(uy * 21.0)) : (0.08 * sin(ux * 18.0 + uy * 27.0));
				crown_cov = smoothstep(cone_w + 0.05, cone_w - 0.05, abs(ux) + edge_jostle);
				crown_local_n = normalize(vec3(ux * 1.25, 0.35 + t_y * 0.45, 0.65));
			}
		} else {
			// Broadleaf / Willow / Umbrella / World Tree: 3 overlapping organic foliage lobes
			float lobe_y = is_umbrella ? 0.76 : 0.66;
			vec2 c0 = vec2(0.0, lobe_y);
			vec2 c1 = vec2(is_umbrella ? -0.44 : -0.36, lobe_y - 0.10);
			vec2 c2 = vec2(is_umbrella ? 0.44 : 0.36, lobe_y - 0.08);
			float r_scale = (abs(v_species - 13.0) < 0.5) ? 0.56 : 0.46;
			float noise_edge = 0.08 * sin(ux * 15.0 + uy * 19.0) + 0.05 * cos(ux * 23.0 - uy * 13.0);
			float d0 = length((vec2(ux, uy) - c0) * vec2(1.0, 1.45)) + noise_edge;
			float d1 = length((vec2(ux, uy) - c1) * vec2(1.1, 1.65)) + noise_edge;
			float d2 = length((vec2(ux, uy) - c2) * vec2(1.1, 1.65)) + noise_edge;
			float d_min = min(d0, min(d1, d2));
			crown_cov = smoothstep(r_scale + 0.06, r_scale - 0.05, d_min);
			vec2 dome = vec2(ux * 1.35, (uy - lobe_y) * 2.2);
			float nz = sqrt(max(0.08, 1.0 - dot(dome, dome) * 0.65));
			crown_local_n = normalize(vec3(dome.x, dome.y + 0.25, nz));
		}

		bool draw_crown = crown_cov > mix(0.25, 0.62, dither);
		if (!draw_crown && !in_trunk) {
			discard;
		}

		if (draw_crown) {
			vec3 world_n = normalize(v_imp_right * crown_local_n.x + v_imp_up * crown_local_n.y + v_imp_fwd * crown_local_n.z);
			NORMAL = normalize(mat3(VIEW_MATRIX) * world_n);

			float sun_wrap = clamp(dot(world_n, sun_dir) * 0.42 + 0.62, 0.34, 1.05);
			float shade = mix(0.66, 1.08, clamp(uy, 0.0, 1.0)) * sun_wrap;
			vec3 imp_shifted = hue_shift_rgb(v_color.rgb, mix(0.20, -0.16, clamp(uy, 0.0, 1.0)));
			float imp_brown = clamp(v_brown_factor * mix(1.0, 0.42, clamp(uy, 0.0, 1.0)), 0.0, 1.0);
			ALBEDO = mix(clamp(imp_shifted * shade, vec3(0.0), vec3(1.0)), vec3(0.50, 0.36, 0.18) * shade, imp_brown);
			ROUGHNESS = mix(0.66, 0.90, imp_brown);
			float imp_rim = pow(1.0 - clamp(dot(world_n, view_dir), 0.0, 1.0), 3.0) * (0.4 + 0.6 * clamp(uy, 0.0, 1.0));
			SPECULAR = 0.24 + imp_rim * 0.26;
			float imp_hg = eval_dual_lobe_hg(dot(view_dir, -sun_dir), 0.62, -0.25, 0.30);
			BACKLIGHT = ALBEDO * (0.28 + 0.42 * imp_hg) * vec3(0.88, 1.18, 0.56);

			EMISSION = ALBEDO * vec3(0.92, 1.16, 0.46) * imp_hg * 0.22 + ALBEDO * vec3(0.84, 0.96, 0.80) * (imp_rim * 0.14);
			float twilight_f = smoothstep(0.36, -0.06, sun_dir.y);
			if (v_biolum > 0.01) {
				float bio_norm = clamp(v_biolum / 3.85, 0.0, 1.0);
				float pulse = 0.65 + 0.35 * sin(u_wind_time * 2.2 + v_root_y * 0.3);
				vec3 bio_col = vec3(0.22, 0.92, 0.98);
				if (abs(v_species - 10.0) < 0.5) bio_col = vec3(0.92, 0.34, 0.78);
				else if (abs(v_species - 11.0) < 0.5) bio_col = vec3(0.76, 0.28, 1.00);
				else if (abs(v_species - 12.0) < 0.5) bio_col = vec3(0.18, 0.96, 0.76);
				else if (abs(v_species - 13.0) < 0.5) bio_col = vec3(0.96, 0.78, 0.28);
				EMISSION += bio_col * bio_norm * pulse * mix(0.32, 0.58, twilight_f) * smoothstep(0.45, 0.95, crown_cov);
			} else if (twilight_f > 0.25) {
				float pulse = 0.65 + 0.35 * sin(u_wind_time * 1.9 + v_root_y * 0.4);
				EMISSION += vec3(0.16, 0.88, 0.72) * twilight_f * pulse * 0.10 * smoothstep(0.55, 0.95, crown_cov);
			}
		} else {
			float nx = clamp(ux / max(0.01, trunk_half_w), -1.0, 1.0);
			float nz = sqrt(max(0.05, 1.0 - nx * nx));
			vec3 world_n = normalize(v_imp_right * nx + v_imp_fwd * nz);
			NORMAL = normalize(mat3(VIEW_MATRIX) * world_n);

			vec3 bark_col = (abs(v_species - 7.0) < 0.5 ? vec3(0.84, 0.82, 0.78) : vec3(0.32, 0.21, 0.13)) * mix(0.78, 1.12, nz);
			ALBEDO = bark_col;
			ROUGHNESS = 0.88;
			SPECULAR = 0.12;
		}
	}
}
