shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Universal Voxel Shader
// Integrates DF Material Albedo, Planckian Thermal Emission,
// Bioluminescent Glow, Continuous Chromatic Adaptation,
// GPU-based Z-Level Slicing, and 4x4 Bayer-Dithered Ray Roof Cutaway.

uniform vec4 global_ambient_color : source_color = vec4(0.2, 0.25, 0.35, 1.0);
uniform float chromatic_adaptation : hint_range(0.0, 1.0) = 0.0;
uniform float bioluminescence_boost : hint_range(0.0, 5.0) = 2.0;
uniform float grid_line_intensity : hint_range(0.0, 1.0) = 0.08;
uniform vec4 u_coprime_phases = vec4(0.0); // x=torch(44s), y=campfire(37s), z=waterfall(53s), w=cavern(47s)

// --- Z-Level Slicing, Sea Level & Cap Darkening ---
uniform float u_slice_y = 256.0;
uniform float u_sea_level_y = 56.0;
uniform float u_slice_cap_darkness : hint_range(0.0, 1.0) = 0.28;

// --- Bayer-Dithered Roof & Front-Wall Cutaway ---
uniform vec3 u_focus_pos = vec3(0.0, -1000.0, 0.0);
uniform float u_focus_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_focus_radius = 12.0;
uniform float u_focus_height = 10.0;
uniform vec3 u_camera_pos = vec3(0.0, 0.0, 0.0);

// Surface climate (Core AlpineSurfaceClimate): the frost index arrives per vertex as a negative UV2.x.
uniform float u_frost_freeze_index : hint_range(0.0, 1.0) = 0.75; // frost index at the freezing point
uniform float u_snow_hold_cos : hint_range(0.0, 1.0) = 0.848;     // cos of the steepest slope with full snow
uniform float u_snow_shed_cos : hint_range(0.0, 1.0) = 0.616;     // cos of the slope where snow slides off
uniform float u_steppe_aridity : hint_range(0.0, 1.0) = 0.35;     // regional dryness from the Core climate

// Cloud shadows: the same cloud field as volumetric_clouds.gdshader, projected along the sun direction.
uniform vec3 u_cloud_wind_offset = vec3(0.0);
uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.4;
uniform float u_cloud_altitude = 108.0;
uniform float u_cloud_thickness = 38.0;
uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
uniform float u_storm_wetness : hint_range(0.0, 1.0) = 0.0;

// --- SDF Proximity Ground-Contact Blending & Soft Contact Shadows (REQ-VEC-02) ---
uniform vec4 u_sdf_contact_spheres[8];
uniform int u_sdf_contact_count = 0;
uniform float u_sdf_contact_shadow_strength : hint_range(0.0, 1.0) = 0.52;
uniform float u_sdf_ground_contact_blend : hint_range(0.0, 1.0) = 0.38;

// Surface look (Core SurfaceLookSettings, sliders 680 - 691): bare rock, exposed ore and near-field grass.
#include "res://Shaders/surface_look.gdshaderinc"
#include "res://Shaders/bump_lod.gdshaderinc"
uniform float u_rock_strata_contrast : hint_range(0.0, 1.0) = 0.10;
uniform float u_rock_crevice_shade : hint_range(0.0, 1.0) = 0.15;
uniform float u_rock_relief_strength : hint_range(0.0, 1.0) = 0.24;
uniform float u_ore_surface_weathering : hint_range(0.0, 1.0) = 0.95;
uniform float u_grass_detail_strength : hint_range(0.0, 2.0) = 1.35;
uniform float u_grass_detail_range = 48.0;                          // m: the blade and tuft detail is gone at this distance
uniform float u_grass_blade_frequency = 28.0;                       // blades for each metre
uniform float u_sim_time = 0.0;
uniform vec2 u_wind_dir = vec2(1.0, 0.0);

// Block face looks (Core VoxelSurfaceLookTable, sliders 1110 - 1116). A greedy face carries a look code in UV2.y above
// 256 (material id, + 512 when built). The table texture holds per code: row 0 shadow tone + look kind (alpha, byte),
// row 1 mid tone, row 2 light tone. Kinds: 0 plain, 1 foliage, 2 bark, 3 masonry, 4 timber, 5 metal, 6 snow, 7 ice,
// 8 ore/gem, 9 rock, 10 cloth.
uniform sampler2D u_surface_looks : filter_nearest, repeat_disable;
uniform float u_block_face_variation : hint_range(0.0, 0.6) = 0.22;
uniform float u_block_edge_darkening : hint_range(0.0, 0.8) = 0.38;
uniform float u_block_edge_width : hint_range(0.01, 0.4) = 0.12;
uniform float u_foliage_gap_shade : hint_range(0.0, 1.0) = 0.62;
uniform float u_bark_grain_strength : hint_range(0.0, 1.0) = 0.75;
uniform float u_micro_cells_per_metre = 8.0;   // micro-voxel cells of face detail for each metre
uniform float u_block_detail_range = 60.0;     // m: the fine face detail has faded at this distance

varying vec3 v_world_position;
varying vec3 v_look_position;   // pattern space: world position on the static chunk grid, object position on a moving body
varying vec3 v_look_normal;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;
varying vec2 v_uv2;

// 4x4 Ordered Bayer Matrix for screen-door transparency without depth sorting artifacts
float bayer4x4(vec2 screen_pos) {
    int x = int(mod(screen_pos.x, 4.0));
    int y = int(mod(screen_pos.y, 4.0));
    int idx = y * 4 + x;
    const float bayer_table[16] = float[16](
        0.0/16.0,  8.0/16.0,  2.0/16.0, 10.0/16.0,
        12.0/16.0, 4.0/16.0, 14.0/16.0,  6.0/16.0,
        3.0/16.0, 11.0/16.0,  1.0/16.0,  9.0/16.0,
        15.0/16.0, 7.0/16.0, 13.0/16.0,  5.0/16.0
    );
    return bayer_table[idx];
}

// World-space triplanar blend weights (eliminates 45-deg diagonal UV stretching on steep cliffs)
vec3 triplanar_weights(vec3 n) {
    vec3 w = pow(abs(n), vec3(4.0));
    return w / max(w.x + w.y + w.z, 0.0001);
}

float triplanar_fbm(vec3 p, vec3 w, float scale) {
    float nx = terrain_fbm2D(p.zy * scale);
    float ny = terrain_fbm2D(p.xz * scale);
    float nz = terrain_fbm2D(p.xy * scale);
    return nx * w.x + ny * w.y + nz * w.z;
}

// Stochastic rotated-grid anti-tiling: blends 4 jittered rotated lattice cells with variance-preserving weights
float stochastic_rotated_fbm2D(vec2 p, float cell_freq) {
    vec2 g = p * cell_freq;
    vec2 i0 = floor(g);
    vec2 f = fract(g);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float w00 = (1.0 - u.x) * (1.0 - u.y);
    float w10 = u.x * (1.0 - u.y);
    float w01 = (1.0 - u.x) * u.y;
    float w11 = u.x * u.y;
    float inv_norm = inversesqrt(max(w00 * w00 + w10 * w10 + w01 * w01 + w11 * w11, 0.0001));

    float acc = 0.0;
    for (int j = 0; j <= 1; j++) {
        for (int i = 0; i <= 1; i++) {
            vec2 cid = i0 + vec2(float(i), float(j));
            float h1 = hash2D_smooth(cid);
            float h2 = hash2D_smooth(cid + vec2(17.3, 41.7));
            float ang = h1 * 6.2831853;
            float ca = cos(ang);
            float sa = sin(ang);
            vec2 rp = mat2(vec2(ca, sa), vec2(-sa, ca)) * p + vec2(h1, h2) * 37.0;
            float wij = (i == 0 ? (1.0 - u.x) : u.x) * (j == 0 ? (1.0 - u.y) : u.y);
            acc += wij * (terrain_fbm2D(rp) - 0.5);
        }
    }
    return clamp(0.5 + acc * inv_norm, 0.0, 1.0);
}

float triplanar_stochastic_fbm(vec3 p, vec3 w, float scale, float cell_freq) {
    float nx = stochastic_rotated_fbm2D(p.zy * scale, cell_freq);
    float ny = stochastic_rotated_fbm2D(p.xz * scale, cell_freq);
    float nz = stochastic_rotated_fbm2D(p.xy * scale, cell_freq);
    return nx * w.x + ny * w.y + nz * w.z;
}

// 3-octave triplanar FBM scalar heightfield for analytical micro-normal perturbation
float triplanar_fbm3(vec3 p, vec3 w) {
    float s = 0.0;
    float amp = 0.5;
    float freq = 1.65;
    for (int oct = 0; oct < 3; oct++) {
        float nx = smooth_noise2D(p.zy * freq);
        float ny = smooth_noise2D(p.xz * freq);
        float nz = smooth_noise2D(p.xy * freq);
        s += amp * (nx * w.x + ny * w.y + nz * w.z);
        freq *= 2.13;
        amp *= 0.5;
    }
    return s;
}

// Procedural geological heightfield for analytical micro-normal perturbation (craggy rock ridges, non-periodic strata, fractures)
float rock_relief_height(vec3 p, vec3 tri_w) {
    float warp = smooth_noise2D(p.xz * 0.14) * 3.8 + smooth_noise2D(p.xy * 0.23) * 1.4;
    // Non-periodic irregular bedding shelves (noise-modulated phase prevents uniform corduroy stripes)
    float bed_n = smooth_noise2D(vec2((p.y + warp) * 0.55, p.x * 0.06 - p.z * 0.06));
    float strata = (bed_n - 0.5) * 1.15 + sin(p.y * 1.45 + warp * 1.8) * 0.18;
    float grain_x = smooth_noise2D(p.zy * 1.15) * 0.60 + smooth_noise2D(p.zy * 3.4) * 0.40;
    float grain_y = smooth_noise2D(p.xz * 1.15) * 0.60 + smooth_noise2D(p.xz * 3.4) * 0.40;
    float grain_z = smooth_noise2D(p.xy * 1.15) * 0.60 + smooth_noise2D(p.xy * 3.4) * 0.40;
    float grain = grain_x * tri_w.x + grain_y * tri_w.y + grain_z * tri_w.z;
    // Multi-scale angular crag ridges (sharp inverted abs fold gives faceted rock ribs and deep V-clefts)
    float ridge1 = 1.0 - abs(grain * 2.0 - 1.0);
    float fine_x = smooth_noise2D(p.zy * 2.65 + vec2(4.1, 7.3));
    float fine_z = smooth_noise2D(p.xy * 2.65 + vec2(1.9, 6.2));
    float fine_y = smooth_noise2D(p.xz * 2.65 + vec2(8.4, 2.5));
    float fine_ridge = 1.0 - abs((fine_x * tri_w.x + fine_y * tri_w.y + fine_z * tri_w.z) * 2.0 - 1.0);
    // Steep-slope diagonal fracture shelves & vertical cliff buttress flutes
    float steep_w = clamp(1.0 - tri_w.y, 0.0, 1.0);
    float cliff_flute = (1.0 - abs(smooth_noise2D(vec2(p.x * 0.68 + p.z * 0.73, p.y * 0.16)) * 2.0 - 1.0)) * steep_w;
    float diag_cleave_a = 1.0 - abs(smooth_noise2D(vec2(p.x * 0.85 - p.z * 0.82 + warp * 0.25, p.y * 0.92)) * 2.0 - 1.0);
    float diag_cleave_b = 1.0 - abs(smooth_noise2D(vec2(p.x * 1.65 + p.z * 1.55, p.y * 2.15 - warp * 0.35)) * 2.0 - 1.0);
    float crag_ledge = (diag_cleave_a * diag_cleave_a * 0.42 + diag_cleave_b * 0.24) * (0.35 + 0.65 * steep_w);
    return strata * (0.75 * u_rock_strata_contrast) + ridge1 * ridge1 * 0.58 + fine_ridge * 0.32 + cliff_flute * 0.42 + crag_ledge;
}

// Multi-octave rock relief + 3-octave triplanar FBM wrapper for rock and boulder normal perturbation.
float rock_multi_octave_height(vec3 p, vec3 tri_w, float micro_fade) {
    float base_relief = rock_relief_height(p, tri_w);
    float med_fracture = triplanar_fbm(p, tri_w, 0.58) * 0.34;
    float fine_detail = micro_fade > 0.01 ? (triplanar_fbm3(p, tri_w) * 0.38 * micro_fade) : 0.0;
    return base_relief + med_fracture + fine_detail;
}

// Dual-layer ground bump heightfield (macro + medium layer underneath fine ground bump) with distinct
// frequencies/amplitudes for dirt vs grass, plus crisp edge relief around brown dirt patches on grass.
float ground_dual_layer_height(vec3 p, vec3 tri_w, float dirt_w, float dirt_edge_ring, float micro_fade) {
    // Layer 1 (Macro): broad rolling terrain swells & earthen mounds visible from far away
    float macro_earth = terrain_fbm2D(p.xz * 0.11 + vec2(2.3, -4.1)) * 0.55
                      + triplanar_fbm(p, tri_w, 0.15) * 0.25;
    // Layer 2 (Medium): distinct cloddy ruts for dirt vs broader turf pillow swells for grass
    float dirt_clods_raw = triplanar_fbm(p, tri_w, 0.68);
    float dirt_clod_ridges = (1.0 - abs(dirt_clods_raw * 2.0 - 1.0)) * 0.52 + dirt_clods_raw * 0.26;
    float grass_mounds = terrain_fbm2D(p.xz * 0.42 + vec2(7.1, 3.3)) * 0.32
                       + terrain_fbm2D(p.xz * 0.96 - vec2(1.9, 5.4)) * 0.16;
    float medium_layer = mix(grass_mounds, dirt_clod_ridges, dirt_w);
    // Layer 3 (Fine): crisp close-range grit/pebbles + raised turf root-lip at dirt patch edges
    float fine_soil = micro_fade > 0.01 ? (triplanar_fbm3(p * 1.35, tri_w) * mix(0.14, 0.30, dirt_w) * micro_fade) : 0.0;
    float edge_lip = (1.0 - dirt_w) * 0.18 + dirt_edge_ring * (0.18 + 0.16 * smooth_noise2D(p.xz * 7.5));
    return macro_earth + medium_layer + fine_soil + edge_lip;
}

// Multi-octave mathematical wind-swept dune ripples + fine mineral grain heightfield (Law X).
float sand_ripple_and_grain_height(vec3 p, vec2 wind_dir, float detail_fade, float ripple_freq, float grain_amp) {
    vec2 wdir = length(wind_dir) > 0.001 ? normalize(wind_dir) : vec2(0.84, 0.54);
    vec2 cdir = vec2(-wdir.y, wdir.x);
    float warp = terrain_fbm2D(p.xz * 0.12) * 2.8 + smooth_noise2D(p.xz * 0.45) * 0.85;
    float swell = sin(dot(p.xz, wdir) * 1.45 + warp * 0.9) * 0.30;
    float p1 = dot(p.xz, wdir) * ripple_freq + warp * 2.2 + dot(p.xz, cdir) * 1.85;
    float r1 = sin(p1) + 0.36 * sin(2.0 * p1 - 0.55) + 0.12 * sin(3.0 * p1 - 1.15);
    float p2 = dot(p.xz, normalize(wdir * 0.86 + cdir * 0.51)) * (ripple_freq * 2.08) - warp * 1.4;
    float r2 = sin(p2) * 0.45;
    // Multi-scale mineral grain micro-facets (coarse sand grains + fine quartz/mica grit, plus vertical Y projection for slip-faces)
    float grain_coarse = smooth_noise2D(p.xz * 24.0 + vec2(p.y * 6.5, 2.1)) - 0.5;
    float grain_fine = smooth_noise2D(p.xz * 52.0 - vec2(p.y * 13.0, 9.7)) - 0.5;
    float grain = grain_coarse * 0.62 + grain_fine * 0.38;
    return swell + (r1 * 0.29 + r2 * 0.13 + grain * grain_amp) * detail_fade;
}

float white_sand_ripple_height(vec3 p, vec2 wind_dir, float detail_fade) {
    return sand_ripple_and_grain_height(p, wind_dir, detail_fade, 14.8, 0.26);
}

#include "res://Shaders/cloud_field.gdshaderinc"

// Sun shadow [0..1] of the cloud deck at a world position (the same cloud field as volumetric_clouds.gdshader).
float cloud_shadow_at(vec3 world_pos) {
    return cloud_shadow_from_field(world_pos, u_sun_direction, u_cloud_wind_offset, u_cloud_coverage, u_cloud_altitude, u_cloud_thickness);
}

// Hash without sine (stable at large coordinates).
float look_hash(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

// Micro-ripple crest/trough contrast & multi-mineral grain micro-albedo variation for coastal and desert sands (Law X).
vec3 eval_sand_micro_albedo(vec3 base_sand_col, vec3 p, float sand_h, float moisture, float detail_fade, float desert_mix) {
    float macro_drift = terrain_fbm2D(p.xz * 0.065 + vec2(4.2, -7.1));
    float ripple_crest = clamp(sand_h * 0.16, -0.10, 0.12);
    float grain_hi = look_hash(floor(p * 34.0));
    float grain_mid = smooth_noise2D(p.xz * 14.5 + vec2(p.y * 5.7, 3.3));
    float grain_speck = look_hash(floor(p * 46.0 + vec3(11.3, 7.1, 19.7)));
    float quartz_fleck = smoothstep(0.76, 0.96, grain_hi) * detail_fade;
    float dark_mineral = smoothstep(0.84, 0.98, grain_speck) * detail_fade;
    vec3 desert_crest = mix(base_sand_col, vec3(0.96, 0.89, 0.67), desert_mix * 0.45);
    vec3 desert_trough = mix(base_sand_col, vec3(0.76, 0.61, 0.37), desert_mix * 0.42);
    vec3 col = mix(desert_trough, desert_crest, smoothstep(0.24, 0.78, macro_drift * 0.55 + (0.5 + sand_h * 0.6) * 0.45));
    col *= (0.92 + ripple_crest + (grain_mid - 0.5) * 0.08 * detail_fade);
    col = mix(col, col * vec3(1.12, 1.09, 1.02), quartz_fleck * (0.28 + 0.14 * desert_mix));
    col = mix(col, col * vec3(0.72, 0.64, 0.54), dark_mineral * (0.18 + 0.14 * desert_mix));
    return col * (1.0 - (0.38 * moisture));
}

// Lush tropical moss & near-field procedural fern-carpet for humid, non-freezing organic terrain.
// Returns rgb = lush moss/fern tint, a = coverage [0..1] (also outputs micro-bump via inout bump).
vec4 eval_tropical_moss_fern_carpet(
    vec3 world_pos,
    vec3 world_n,
    float humidity,
    float warmth,
    float cam_dist,
    inout float out_bump)
{
    float lush_gate = clamp(humidity * warmth, 0.0, 1.0);
    if (lush_gate <= 0.01) {
        return vec4(0.0);
    }

    vec2 xz = world_pos.xz;
    float px_m = length(fwidth(xz));
    float near_fade = 1.0 - smoothstep(14.0, 46.0, cam_dist);
    float micro_fade = (1.0 - smoothstep(0.35, 1.05, px_m * 12.0)) * near_fade;

    float moss_macro = terrain_fbm2D(xz * 0.09 + vec2(4.2, -7.1));
    float moss_cushion = terrain_fbm2D(xz * 0.55 + vec2(1.7, 9.3));
    float velvet = smooth_noise2D(xz * 9.5 + vec2(world_pos.y * 2.1, 3.4));

    // Procedural radiating fern-frond rosettes in near-field
    vec2 cell = floor(xz * 1.15);
    vec2 f_uv = fract(xz * 1.15) - 0.5;
    float cell_rnd = hash2D_smooth(cell);
    float r = length(f_uv);
    float ang = atan(f_uv.y, f_uv.x) + cell_rnd * 6.28318;
    float spokes = 0.5 + 0.5 * cos(ang * (7.0 + floor(cell_rnd * 4.0)));
    float pinnae = 0.5 + 0.5 * sin(r * 36.0 - spokes * 2.2);
    float fern_shape = smoothstep(0.46, 0.10, r) * smoothstep(0.32, 0.78, spokes * 0.68 + pinnae * 0.32);
    float fern_mask = fern_shape * step(0.44, cell_rnd) * micro_fade;

    vec3 deep_velvet = vec3(0.04, 0.18, 0.09);
    vec3 emerald_moss = vec3(0.10, 0.34, 0.12);
    vec3 frond_chartreuse = vec3(0.22, 0.48, 0.14);
    vec3 moss_col = mix(deep_velvet, emerald_moss, smoothstep(0.22, 0.76, moss_cushion * 0.7 + velvet * 0.3));
    moss_col = mix(moss_col, frond_chartreuse, fern_mask * 0.72);

    float up_w = smoothstep(0.45, 0.88, world_n.y);
    float patch_w = smoothstep(0.28, 0.74, moss_macro * 0.55 + moss_cushion * 0.45);
    float cov = clamp(up_w * patch_w * lush_gate * (0.48 + 0.52 * moss_cushion), 0.0, 0.86);
    out_bump += (moss_cushion * 0.12 + fern_mask * 0.24) * cov;
    return vec4(moss_col, cov);
}

// Triplanar vertical cliff-face moss drapes & hanging vine streaks on steep crags (zero 45-deg UV stretching).
vec4 eval_cliff_moss_vine_streaks(
    vec3 world_pos,
    vec3 world_n,
    vec3 tri_w,
    float humidity,
    float warmth,
    float crevice,
    float sim_time,
    float cam_dist,
    inout float out_bump)
{
    float steep_w = 1.0 - smoothstep(0.30, 0.82, abs(world_n.y));
    float overhang_guard = smoothstep(-0.42, 0.08, world_n.y);
    float gate = clamp(steep_w * overhang_guard * humidity * warmth, 0.0, 1.0);
    if (gate <= 0.01) {
        return vec4(0.0);
    }

    float detail_fade = 1.0 - smoothstep(28.0, 88.0, cam_dist);
    // Project horizontally along cliff tangent axes (Z for +/-X faces, X for +/-Z faces)
    float u_x = world_pos.z;
    float u_z = world_pos.x;

    float warp_x = smooth_noise2D(vec2(u_x * 0.35, world_pos.y * 0.18)) * 1.35;
    float warp_z = smooth_noise2D(vec2(u_z * 0.35 + 7.3, world_pos.y * 0.18)) * 1.35;

    // Hanging vertical vine ribbons (narrow sinuous columns with gentle wind sway)
    float vine_col_x = abs(sin((u_x + warp_x * 0.55 + sin(world_pos.y * 0.45 + sim_time * 0.45) * 0.08) * 3.14159 * 0.85));
    float vine_col_z = abs(sin((u_z + warp_z * 0.55 + sin(world_pos.y * 0.45 + sim_time * 0.45 + 1.9) * 0.08) * 3.14159 * 0.85));
    float vine_x = smoothstep(0.92, 0.992, vine_col_x) * smoothstep(0.28, 0.72, smooth_noise2D(vec2(floor(u_x * 0.85), world_pos.y * 0.09 + 3.1)));
    float vine_z = smoothstep(0.92, 0.992, vine_col_z) * smoothstep(0.28, 0.72, smooth_noise2D(vec2(floor(u_z * 0.85) + 11.0, world_pos.y * 0.09 + 5.7)));
    float vine_streak = clamp((vine_x * tri_w.x + vine_z * tri_w.z) * (0.45 + 0.55 * detail_fade), 0.0, 1.0);

    // Damp vertical moss runnels & ledge-lip drapes clinging to crag flutes & crevices
    float moss_run_x = smooth_noise2D(vec2(u_x * 0.75 + warp_x * 0.3, world_pos.y * 0.22));
    float moss_run_z = smooth_noise2D(vec2(u_z * 0.75 + warp_z * 0.3, world_pos.y * 0.22 + 4.4));
    float moss_run = moss_run_x * tri_w.x + moss_run_z * tri_w.z;
    float moss_streak = smoothstep(0.46, 0.82, moss_run * 0.72 + crevice * 0.45);

    float leaf_bud = smooth_noise2D(vec2((u_x * tri_w.x + u_z * tri_w.z) * 7.5, world_pos.y * 7.5));
    vec3 cliff_moss_col = mix(vec3(0.05, 0.19, 0.08), vec3(0.14, 0.32, 0.11), moss_run);
    vec3 vine_leaf_col = mix(vec3(0.08, 0.28, 0.09), vec3(0.20, 0.46, 0.14), leaf_bud);
    vec3 final_col = mix(cliff_moss_col, vine_leaf_col, vine_streak);

    float cov = clamp(max(moss_streak * 0.76, vine_streak * 0.92) * gate, 0.0, 0.90);
    out_bump += (moss_streak * 0.10 + vine_streak * 0.22) * gate;
    return vec4(final_col, cov);
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    // Static chunks sit on the 16 m grid without rotation: their face patterns use world cells (no repeat per chunk).
    // A moving body (falling tree, deck, island) uses its own grid, so the pattern stays on the voxels while it moves.
    vec3 node_origin = MODEL_MATRIX[3].xyz;
    bool on_world_grid = abs(MODEL_MATRIX[0].x - 1.0) < 1e-4 && abs(MODEL_MATRIX[1].y - 1.0) < 1e-4
        && all(lessThan(abs(node_origin / 16.0 - round(node_origin / 16.0)), vec3(1e-3)));
    v_look_position = VERTEX + (on_world_grid ? node_origin : vec3(0.0));
    v_look_normal = NORMAL;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
    v_uv2 = UV2;
}

void fragment() {
    // 1. Z-Level Slice Discard (Instantaneous 60fps GPU Slicing)
    if (v_world_position.y > u_slice_y + 0.02) {
        discard;
    }

    // 2. Spectator-Style Camera-to-Pawn Ray Roof & Front-Wall Cutaway
    if (u_focus_alpha > 0.01) {
        float eye_level_y = u_focus_pos.y + 1.25;
        // Strictly protect floor and ground beneath feet from disappearing
        if (v_world_position.y > eye_level_y && v_world_position.y < u_focus_pos.y + u_focus_height) {
            vec3 target = u_focus_pos + vec3(0.0, 0.75, 0.0);
            vec3 cam_to_target = target - u_camera_pos;
            float dist_to_target = length(cam_to_target);
            vec3 view_dir = cam_to_target / max(0.001, dist_to_target);

            vec3 cam_to_frag = v_world_position - u_camera_pos;
            float along_ray = dot(cam_to_frag, view_dir);

            // Dissolve front walls & ceilings between camera and pawn; preserve back walls
            if (along_ray > 0.0 && along_ray < dist_to_target + 0.45) {
                vec3 closest_pt = u_camera_pos + view_dir * clamp(along_ray, 0.0, dist_to_target);
                float tube_dist = length((v_world_position - closest_pt) * vec3(1.0, 0.65, 1.0));
                
                if (tube_dist < u_focus_radius) {
                    float opacity = clamp(tube_dist / u_focus_radius, 0.15, 1.0);
                    if (opacity < bayer4x4(FRAGCOORD.xy)) {
                        discard; // Bayer dither dissolve
                    }
                }
            }
        }
    }

    // Base albedo from vertex color RGB (Material albedo modulated by thermal radiation)
    vec3 base_color = v_vertex_color.rgb;
    vec3 world_n = normalize(v_normal);

    // Authoritative Surface Channel Flags encoded in UV.x:
    // - v_uv.x > 2500.0                 => Crisp 90-degree architectural masonry/timber/metal (is_architectural)
    // - v_uv.x < -1500.0                => Smooth Dual Contouring terrain with Core-authoritative material weights [-2001..-2000]
    // - -1500.0 <= v_uv.x < -10.0       => GreedyVoxelMesher surface soil eligible for grass turf
    bool is_architectural = (v_uv.x > 2500.0);
    bool is_dual_contour = (v_uv.x < -1500.0);
    bool has_grass_turf = (!is_dual_contour && !is_architectural && v_uv.x < -10.0);

    vec2 clean_uv = vec2(
        has_grass_turf ? (v_uv.x + 1000.0) : (is_architectural ? (v_uv.x - 5000.0) : v_uv.x),
        v_uv.y);
    vec2 block_uv = is_dual_contour ? fract(v_world_position.xz) : fract(clean_uv);

    // Block face look of a greedy face (code 0: a mesh without a code, the older look).
    float look_code = is_dual_contour ? 0.0 : floor(v_uv2.y / 256.0);
    float uv2y_rest = v_uv2.y - (look_code * 256.0); // flora growth byte + gravel fraction
    vec4 look_row0 = texelFetch(u_surface_looks, ivec2(int(look_code), 0), 0);
    vec3 ramp_dark = look_row0.rgb;
    vec3 ramp_mid = texelFetch(u_surface_looks, ivec2(int(look_code), 1), 0).rgb;
    vec3 ramp_light = texelFetch(u_surface_looks, ivec2(int(look_code), 2), 0).rgb;
    int look_kind = is_dual_contour ? 0 : int(look_row0.a * 255.0 + 0.5);
    // Face plane in pattern space: x across, y up on side faces (z on top and bottom faces). The pixel footprint
    // (fwidth) is taken here, in uniform control flow.
    vec3 look_n = normalize(v_look_normal);
    vec3 look_an = abs(look_n);
    vec2 face_p = look_an.y > 0.5 ? v_look_position.xz : (look_an.x > 0.5 ? v_look_position.zy : v_look_position.xy);
    float face_px = length(fwidth(face_p));
    vec3 dPdx_world = dFdx(v_world_position);
    vec3 dPdy_world = dFdy(v_world_position);
    float terrain_nyquist_fade = nyquist_bump_fade(v_world_position, 0.55);

    // Core-authoritative continuous material weights for Dual Contouring (100% sim-driven, zero RGB guessing!)
    float core_soil_w = is_dual_contour ? clamp(-v_uv.x - 2000.0, 0.0, 1.0) : 0.0;
    float core_turf_w = is_dual_contour ? clamp(-v_uv.y - 2000.0, 0.0, 1.0) : 0.0;
    float core_rock_w = is_dual_contour ? clamp(v_uv2.y, 0.0, 1.0) : 0.0;
    float core_ore_w  = is_dual_contour ? clamp(v_uv2.y - 1.0, 0.0, 1.0) : 0.0;
    // Open sky over ore (Core, the same factor as for frost): UV2.y 2.0 under open sky, 2.5 in a cave.
    float ore_open_sky = is_dual_contour ? 1.0 - clamp((v_uv2.y - 2.0) * 2.0, 0.0, 1.0) : 0.0;
    float core_sediment_snow_w = is_dual_contour ? clamp(1.0 - core_soil_w - core_rock_w, 0.0, 1.0) : 0.0;

    // Legacy RGB classification ONLY for GreedyVoxelMesher / architectural blocks (never misclassifying Core rock on DC!)
    bool is_wood = (!is_dual_contour) && (v_vertex_color.r > 0.50 && v_vertex_color.g > 0.35 && v_vertex_color.b > 0.20 && v_vertex_color.b < 0.35 && v_vertex_color.r > v_vertex_color.g * 1.25);
    bool is_adamantine = (!is_dual_contour || core_ore_w > 0.5) && (v_vertex_color.b > 0.85 && v_vertex_color.g > 0.80 && v_vertex_color.r < 0.25);
    bool is_soil = is_dual_contour
        ? (core_soil_w > 0.5)
        : (v_vertex_color.r > 0.15 && v_vertex_color.r > v_vertex_color.b * 1.05 && v_vertex_color.g > v_vertex_color.b * 0.95);
    bool is_peat = (is_soil && v_vertex_color.r < 0.35 && v_vertex_color.g < 0.26);
    bool is_clay = (is_soil && v_vertex_color.r > 0.58 && v_vertex_color.g < 0.45);
    bool is_bioluminescent = (v_vertex_color.a > 0.02);
    bool is_subterranean = (v_world_position.y < (u_sea_level_y - 42.0));

    // Mineral Ores & Gems: strictly gated on Core ore/gem channel for Dual Contouring (eliminates false opal/rainbow on chalk/snow!)
    // Greedy faces: only the ore and gem look kind (snow, Malachor V and pale stone have opal-like colours).
    bool allow_ore_fx = is_dual_contour ? (core_ore_w > 0.5) : (look_code < 0.5 || look_kind == 8);
    bool is_gold_ore = allow_ore_fx && (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.75 && v_vertex_color.b < 0.35);
    bool is_malachite = allow_ore_fx && (v_vertex_color.g > 0.60 && v_vertex_color.r < 0.30 && v_vertex_color.b > 0.30 && v_vertex_color.b < 0.55);
    bool is_hematite = allow_ore_fx && (v_vertex_color.r > 0.48 && v_vertex_color.g < 0.26 && v_vertex_color.b < 0.25);
    bool is_cassiterite = allow_ore_fx && (!is_soil && v_vertex_color.r > 0.30 && v_vertex_color.r < 0.40 && v_vertex_color.g > 0.25 && v_vertex_color.g < 0.35 && v_vertex_color.b < 0.30);
    bool is_diamond = allow_ore_fx && (v_vertex_color.b > 0.92 && v_vertex_color.g > 0.90 && v_vertex_color.r < 0.82 && (v_vertex_color.b - v_vertex_color.r) > 0.15);
    bool is_opal = allow_ore_fx && (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.88 && v_vertex_color.b > 0.90 && abs(v_vertex_color.r - v_vertex_color.g) < 0.04);
    bool is_obsidian = allow_ore_fx && (!is_soil && v_vertex_color.r < 0.15 && v_vertex_color.g < 0.15 && v_vertex_color.b < 0.18);
    bool is_lapis_lazuli = allow_ore_fx && (v_vertex_color.b > 0.65 && v_vertex_color.r < 0.25 && v_vertex_color.g < 0.35);

    float mat_roughness = 0.85;
    float mat_metallic = 0.04;
    float mat_emission = 0.0;
    float bump_strength = 0.0;
    float ground_bump_strength = 0.0;
    float ground_dirt_w = 0.0;
    float ground_edge_ring = 0.0;
    float white_sand_w = 0.0;
    float white_sand_bump = 0.0;
    float desert_sand_w = 0.0;
    float desert_sand_bump = 0.0;
    bool is_white_sand_color = (v_vertex_color.r > 0.82 && v_vertex_color.g > 0.79 && v_vertex_color.b > 0.74 && v_vertex_color.r > v_vertex_color.b + 0.025);
    bool is_desert_sand_color = (!is_white_sand_color && v_vertex_color.r > 0.66 && v_vertex_color.g > 0.58 && v_vertex_color.b > 0.34
        && (v_vertex_color.r - v_vertex_color.g) < 0.15
        && (v_vertex_color.r - v_vertex_color.b) > 0.14 && (v_vertex_color.g - v_vertex_color.b) > 0.09);

    // Continuous Physical Sliders decoded from UV2:
    float moisture = clamp(v_uv2.x, 0.0, 1.0);
    float frost = is_architectural ? 0.0 : clamp(-v_uv2.x, 0.0, 1.0); // both meshers write the frost index as a negative UV2.x
    float flora_growth_raw = is_dual_contour ? core_turf_w : (floor(uv2y_rest) / 255.0);
    float gravel = is_dual_contour ? 0.0 : clamp(fract(uv2y_rest), 0.0, 1.0);
    float flora_growth = (has_grass_turf && !is_architectural) ? (flora_growth_raw > 0.001 ? flora_growth_raw : 0.85) : 0.0;

    // Coarse Aggregate Gravel blending on Greedy soil (Contrast-preserving height-blend)
    if (!is_dual_contour && is_soil && !is_white_sand_color && !is_architectural && gravel > 0.01) {
        float pebble_noise = fract(sin(dot(floor(block_uv * 16.0), vec2(12.9898, 78.233))) * 43758.5453);
        float pebble_dist = length(fract(block_uv * 16.0) - vec2(0.5));
        float pebble_height = clamp(1.0 - pebble_dist * 2.0, 0.0, 1.0);
        float soil_height = pebble_noise * 0.35;
        
        float score_soil = soil_height + (1.0 - gravel) * 1.2;
        float score_pebble = pebble_height + gravel * 1.2;
        float pebble_weight = clamp((score_pebble - score_soil + 0.12) / 0.24, 0.0, 1.0);
        
        vec3 pebble_color = mix(vec3(0.42, 0.40, 0.38), vec3(0.62, 0.60, 0.58), pebble_noise);
        base_color = mix(base_color, pebble_color, pebble_weight);
        mat_roughness = mix(mat_roughness, 0.95, pebble_weight);
    }

    // Wet Soil Moisture Light Absorption (Soil absorbs light, darkening by up to 42%)
    if (!is_dual_contour && is_soil && !is_architectural) {
        base_color *= (1.0 - (0.42 * moisture));
        mat_roughness = mix(mat_roughness, 0.16, moisture * moisture);
    }
    float surface_specular = mix(0.14, 0.42, moisture);

    // -------------------------------------------------------------------------
    // SIM-DRIVEN AAA NATURAL TERRAIN SHADING (100% Core-Material Grounded!)
    // Synthesizes RDR2 / Enshrouded / No Man's Sky / Valheim / BotW techniques:
    // Height-based material blending, curated painterly biome harmonies, cavity AO,
    // soft moving cloud shadows, dual-scale distance-adaptive micro-normals, and aerial perspective.
    // Architectural buildings (is_architectural) are completely excluded and retain crisp masonry!
    // -------------------------------------------------------------------------
    float cam_dist = length(v_world_position - CAMERA_POSITION_WORLD);
    float micro_detail_fade = 1.0 - smoothstep(14.0, 58.0, cam_dist);

    // Block face looks (Law X: discrete micro-voxel cells, hue-shifted ramps). Leaves are leaf materials only, so cave
    // flora keeps its own colour everywhere. Ore and gem faces keep the crystal effects below.
    bool block_look = !is_dual_contour && look_kind != 0 && look_kind != 8 && !is_bioluminescent
        && v_world_position.y <= u_slice_y - 0.05;
    if (block_look) {
        vec3 cell = floor(v_look_position - look_n * 0.5);             // the voxel behind this face
        float face_id = look_an.y > 0.5 ? 1.0 : (look_an.x > 0.5 ? 2.0 : 3.0);
        float plane = floor(dot(v_look_position, look_an) + 0.5) + (dot(look_n, vec3(1.0)) > 0.0 ? 0.5 : 0.0);
        vec2 in_block = fract(face_p);
        vec2 edge2 = min(in_block, 1.0 - in_block);
        float edge = min(edge2.x, edge2.y);
        float cells = u_micro_cells_per_metre;
        vec2 micro = floor(face_p * cells);
        float micro_h = look_hash(vec3(micro, plane * 7.0 + face_id * 131.0));
        float voxel_h = look_hash(cell * 1.37 + vec3(17.0));
        // Fine detail fades where a micro cell is smaller than about one pixel, and beyond the detail range.
        float detail = (1.0 - smoothstep(0.4, 1.0, face_px * cells)) * (1.0 - smoothstep(u_block_detail_range * 0.5, u_block_detail_range, cam_dist));
        float edge_shade = 1.0 - u_block_edge_darkening * (1.0 - smoothstep(0.0, u_block_edge_width, edge));
        float var = u_block_face_variation;
        float up = look_n.y; // +1 top face, -1 bottom face (object space; a falling tree tilts its faces with it)
        vec3 c = ramp_mid;
        mat_metallic = 0.0;

        if (look_kind == 1) {
            // Leaf mass: clusters of micro-voxel leaves (three tones) with dark gaps that read as depth into the crown.
            // Top faces catch the sky (light tone), bottom faces are in the crown shadow (shadow tone).
            float cluster = smooth_noise2D(face_p * 2.6 + vec2(plane * 3.1, face_id * 5.7));
            float leaf_pick = micro_h + (voxel_h - 0.5) * var * 2.0 + up * 0.28 + (cluster - 0.5) * 0.5;
            vec3 leaf = leaf_pick < 0.26 ? ramp_dark : (leaf_pick < 0.76 ? ramp_mid : ramp_light);
            leaf = mix(ramp_mid, leaf, 0.8);
            float gap = step(cluster + (micro_h - 0.5) * 0.5, 0.27);
            vec3 gap_col = ramp_dark * (1.0 - u_foliage_gap_shade * 0.45);
            vec3 near_leaf = mix(leaf, gap_col, gap);
            // Mean tone at range: mostly mid, with the gap share darkening it.
            vec3 far_leaf = mix(ramp_mid, ramp_dark, 0.12 + u_foliage_gap_shade * 0.08) * (1.0 + (voxel_h - 0.5) * var);
            c = mix(far_leaf, near_leaf, detail);
            c *= up > 0.5 ? 1.12 : (up < -0.5 ? 0.62 : mix(0.80, 1.0, in_block.y)); // self-shadow inside the voxel, lit from above
            mat_roughness = 0.82;
        } else if (look_kind == 2) {
            if (look_an.y > 0.5) {
                // Cut end: growth rings in the sawn wood colour (the palette colour), bark around the rim.
                float r = length(in_block - 0.5);
                float ring = smoothstep(0.2, 0.8, sin(floor(r * cells * 2.0) * 2.4) * 0.5 + 0.5);
                c = base_color * mix(0.78, 1.04, ring);
                c = mix(c, ramp_dark, smoothstep(0.40, 0.46, r));
            } else {
                // Bark: vertical furrows and ridges in micro-voxel columns, plates broken along the trunk.
                vec2 q = (floor(face_p * vec2(cells, cells * 0.5)) + 0.5) / vec2(cells, cells * 0.5);
                float col_h = look_hash(vec3(floor(face_p.x * cells), plane, face_id + 3.0));
                float ridge = smooth_noise2D(vec2(q.x * cells * 0.55 + col_h * 3.0, q.y * 1.6 + col_h * 9.0));
                float furrow = smoothstep(0.38, 0.62, ridge);
                vec3 bark = mix(ramp_dark, ramp_mid, furrow);
                bark = mix(bark, ramp_light, smoothstep(0.70, 0.92, ridge + (micro_h - 0.5) * 0.3) * 0.55);
                vec3 far_bark = mix(ramp_dark, ramp_mid, 0.62) * (1.0 + (voxel_h - 0.5) * var * 0.6);
                c = mix(ramp_mid, mix(far_bark, bark, detail), u_bark_grain_strength);
            }
            mat_roughness = 0.9;
        } else if (look_kind == 3) {
            // Masonry: a tone for each block, fine chisel grain, chiselled edges.
            float t = (voxel_h - 0.5) * var * 2.4;
            c = t < 0.0 ? mix(ramp_mid, ramp_dark, -t) : mix(ramp_mid, ramp_light, t);
            float mottle = smooth_noise2D(face_p * 2.3 + vec2(plane * 1.7, face_id * 3.1));
            c *= 1.0 + (mottle - 0.5) * 0.22 + (micro_h - 0.5) * 0.16 * detail; // weathered patches and chisel grain
            c *= mix(1.0, 1.04, smoothstep(0.15, 0.5, edge)); // slightly raised face centre
            c *= edge_shade;
            mat_roughness = 0.9;
        } else if (look_kind == 4) {
            // Timber: four planks for each metre along the face, a tone each, soft seams, grain along the plank.
            float planks = 4.0;
            float along_y = face_p.y;
            float plank_i = floor(along_y * planks);
            float plank_h = look_hash(vec3(plank_i, plane * 3.0 + face_id, floor(face_p.x) * 0.37));
            float t = (plank_h - 0.5) * var * 2.4;
            c = t < 0.0 ? mix(ramp_mid, ramp_dark, -t) : mix(ramp_mid, ramp_light, t);
            float in_plank = fract(along_y * planks);
            float seam = 1.0 - smoothstep(0.0, 0.10, min(in_plank, 1.0 - in_plank));
            float grain = smooth_noise2D(vec2(face_p.x * 1.4 + plank_h * 13.0, along_y * planks * 9.0));
            c *= 1.0 + (grain - 0.5) * 0.28 * u_bark_grain_strength * detail;
            c *= 1.0 - seam * 0.32 * mix(0.4, 1.0, detail);
            c *= mix(1.0, edge_shade, 0.7);
            mat_roughness = 0.82;
        } else if (look_kind == 5) {
            // Worked metal: brushed streaks, a tone for each block, soft edges.
            float streak = smooth_noise2D(vec2(face_p.x * cells * 2.0, face_p.y * 0.8 + voxel_h * 11.0));
            c = mix(ramp_mid, ramp_light, (streak - 0.5) * 0.5 * detail + 0.15 + (voxel_h - 0.5) * var);
            c *= edge_shade;
            mat_metallic = 0.65;
            mat_roughness = 0.38;
        } else if (look_kind == 6) {
            // Snow: soft drifts; the shadow tone on side and lower faces.
            float drift = smooth_noise2D(face_p * 1.3 + vec2(plane * 0.7)) * 0.7 + micro_h * 0.3 * detail;
            c = mix(ramp_mid, ramp_light, smoothstep(0.2, 0.8, drift));
            c = mix(c, ramp_dark, (1.0 - max(up, 0.0)) * 0.22);
            c *= mix(1.0, edge_shade, 0.35);
            mat_roughness = 0.65;
        } else if (look_kind == 7) {
            // Ice: clear dark body with pale fracture lines.
            float n1 = smooth_noise2D(face_p * 1.7 + vec2(plane));
            float crack = 1.0 - smoothstep(0.0, 0.035, abs(n1 - 0.5));
            c = mix(mix(ramp_dark, ramp_mid, 0.65), ramp_light, crack * 0.7 * detail);
            c *= mix(1.0, edge_shade, 0.5);
            mat_roughness = 0.08;
            surface_specular = 0.6;
        } else if (look_kind == 10) {
            // Woven cloth: over and under threads at twice the micro-voxel scale, darker gaps between the threads.
            // Faces across the thin side of the cloth (normal in the cloth plane) carry a darker rope hem.
            vec2 t = face_p * cells * 2.0;
            vec2 ti = floor(t);
            float over = mod(ti.x + ti.y, 2.0);
            vec2 tf = fract(t);
            float thread = over > 0.5 ? smoothstep(0.0, 0.25, min(tf.y, 1.0 - tf.y)) : smoothstep(0.0, 0.25, min(tf.x, 1.0 - tf.x));
            vec3 weave = mix(ramp_mid, ramp_light, over * 0.35 + (micro_h - 0.5) * 0.25);
            weave *= mix(0.72, 1.0, thread);
            c = mix(mix(ramp_mid, ramp_light, 0.12), weave, detail);
            // Large forms that stay visible far away: soft folds that sag between the stitched panel seams (2 m panels),
            // instead of a tone for each 1 m block (that would show the block grid on a sheet of cloth).
            float fold = sin(face_p.x * 3.14159 + smooth_noise2D(face_p * 0.35) * 2.0);
            c *= 0.90 + 0.12 * fold;
            float seam = abs(fract(face_p.x * 0.5) - 0.5) * 2.0;
            c = mix(c, ramp_dark, (1.0 - smoothstep(0.0, 0.04, 1.0 - seam)) * 0.6);
            if (look_an.z < 0.5) c = mix(c, ramp_dark, 0.55); // hem: the cloth is one block thick, its thin side reads as rope
            mat_roughness = 0.88;
        } else {
            // Natural stone blocks: micro-voxel tone grain across the ramp, a tone for each block, soft edges.
            float g = micro_h * 0.55 + smooth_noise2D(face_p * 1.9 + vec2(plane * 1.3)) * 0.45;
            vec3 grain_c = g < 0.33 ? mix(ramp_dark, ramp_mid, 0.55) : (g < 0.80 ? ramp_mid : mix(ramp_mid, ramp_light, 0.7));
            c = mix(ramp_mid, grain_c, detail) * (1.0 + (voxel_h - 0.5) * var);
            c *= mix(1.0, edge_shade, 0.5);
            if (up < -0.5) {
                // Underside (overhangs, the keel of a sky island): damp dark stone with hanging drip tips.
                float tip = look_hash(vec3(floor(face_p * cells * 0.5), plane * 3.0 + 91.0));
                c = mix(c, ramp_dark, 0.40 + voxel_h * 0.20);
                c *= mix(1.0, tip > 0.74 ? 0.42 : (tip > 0.55 ? 0.78 : 1.0), detail);
            } else if (up < 0.5) {
                // Side: dark seep streaks run down from cracks, in micro-voxel columns.
                float col = look_hash(vec3(floor(face_p.x * cells), plane, face_id + 41.0));
                float run = smooth_noise2D(vec2(floor(face_p.x * cells) * 0.71, face_p.y * 0.9 + col * 7.0));
                c *= mix(1.0, 1.0 - 0.30 * step(0.62, col) * smoothstep(0.35, 0.65, run), detail);
            }
            // Frost snow on natural stone tops (the same Core frost rule as the terrain).
            float snow_t = clamp((frost - u_frost_freeze_index) / max(1.0 - u_frost_freeze_index, 0.001), 0.0, 1.0);
            float snow_b = smoothstep(0.25, 0.55, snow_t * smoothstep(u_snow_shed_cos, u_snow_hold_cos, world_n.y));
            c = mix(c, mix(vec3(0.72, 0.80, 0.93), vec3(0.90, 0.93, 0.97), micro_h), snow_b);
            mat_roughness = 0.92;
        }
        base_color = c;
    }
    else if (is_dual_contour && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.05) {
        vec3 tri_w = triplanar_weights(world_n);
        float anti_tile_w = smoothstep(16.0, 56.0, cam_dist);
        float tri_macro_base = triplanar_fbm(v_world_position, tri_w, 0.055);
        float tri_mid_base   = triplanar_fbm(v_world_position, tri_w, 0.28);
        float tri_macro = (anti_tile_w > 0.001)
            ? mix(tri_macro_base, triplanar_stochastic_fbm(v_world_position, tri_w, 0.055, 0.22), anti_tile_w)
            : tri_macro_base;
        float tri_mid = (anti_tile_w > 0.001)
            ? mix(tri_mid_base, triplanar_stochastic_fbm(v_world_position, tri_w, 0.28, 0.14), anti_tile_w)
            : tri_mid_base;
        float fine_grain = smooth_noise2D(v_world_position.xz * 4.2 + vec2(v_world_position.y * 1.9, 5.3));
        float micro_grit = smooth_noise2D(v_world_position.xz * 12.5 + vec2(v_world_position.y * 6.3, 1.7));

        // 1. Procedural physical micro-heights for AAA Height-Based Blending (rock ribs punch cleanly through soil/scree!)
        float h_rock_raw = rock_relief_height(v_world_position, tri_w);
        float h_rock = clamp(h_rock_raw * 0.55 + 0.52, 0.0, 1.0);
        float dirt_clod = triplanar_fbm(v_world_position, tri_w, 0.62);
        float h_soil = clamp(dirt_clod * 0.70 + fine_grain * 0.25, 0.0, 1.0);
        float h_sedsnow = clamp(fine_grain * 0.55 + tri_mid * 0.35, 0.0, 1.0);

        // Contrast-sharpened height competition strictly bounded to active Core weights (Core Soil NEVER fakes rock!)
        float s_rock = core_rock_w > 0.001 ? (core_rock_w + h_rock * 0.42) : -1.0;
        float s_soil = core_soil_w > 0.001 ? (core_soil_w + h_soil * 0.34) : -1.0;
        float s_sed  = core_sediment_snow_w > 0.001 ? (core_sediment_snow_w + h_sedsnow * 0.30) : -1.0;
        float s_floor = max(s_rock, max(s_soil, s_sed)) - 0.22;
        float w_rock = max(s_rock - s_floor, 0.0);
        float w_soil = max(s_soil - s_floor, 0.0);
        float w_sedsnow = max(s_sed - s_floor, 0.0);
        float w_sum = max(w_rock + w_soil + w_sedsnow, 0.0001);
        w_rock /= w_sum;
        w_soil /= w_sum;
        w_sedsnow /= w_sum;

        // 2. CORE SOIL: Curated Painterly Macro Biome Harmonies (NMS-D1 / BotW / RDR2)
        // Rich valley emeralds, sun-warmed golden-olive ridge meadows, cool pine-moss hollows, root loam & talus scree
        float macro_biome  = terrain_fbm2D(v_world_position.xz * 0.011 + vec2(3.7, -5.2));
        float macro_meadow_base = terrain_fbm2D(v_world_position.xz * 0.042);
        float macro_meadow = (anti_tile_w > 0.001)
            ? mix(macro_meadow_base, stochastic_rotated_fbm2D(v_world_position.xz * 0.042, 0.32), anti_tile_w)
            : macro_meadow_base;
        float mid_tuft     = terrain_fbm2D(v_world_position.xz * 0.30 + vec2(11.3, 4.7));
        float alt_warmth   = smoothstep(u_sea_level_y + 4.0, u_sea_level_y + 40.0, v_world_position.y);

        vec3 grass_deep_hollow = vec3(0.08, 0.21, 0.08);  // Cool shaded valley pine-moss
        vec3 grass_emerald_mid = vec3(0.16, 0.34, 0.11);  // Lush temperate meadow
        vec3 grass_sun_olive   = vec3(0.28, 0.41, 0.14);  // Sunlit upland olive grass
        vec3 grass_gold_crest  = vec3(0.38, 0.43, 0.17);  // Warm dry highland meadow straw

        vec3 lush_grass = mix(grass_deep_hollow, grass_emerald_mid, smoothstep(0.18, 0.62, macro_meadow));
        lush_grass = mix(lush_grass, grass_sun_olive, smoothstep(0.42, 0.85, macro_meadow * 0.55 + mid_tuft * 0.45));
        lush_grass = mix(lush_grass, grass_gold_crest, smoothstep(0.45, 0.85, macro_biome * 0.65 + alt_warmth * 0.45) * 0.62);
        // Steppe: dry golden-ochre and olive-sage grass. Dryness comes from the Core climate: the regional aridity
        // and the frost index below the freezing point (alpine grass cures to straw before the snow line).
        float cold_cure = smoothstep(0.0, max(u_frost_freeze_index, 0.01), frost);
        // Steep, well-drained slopes carry drier, thinner grass than the flat meadow (0.25: dryness added at the steepest turf).
        float slope_dry = 1.0 - smoothstep(0.80, 0.97, world_n.y);
        float dryness = clamp(max(u_steppe_aridity, cold_cure * 0.92) + (macro_meadow - 0.5) * 0.55 + (mid_tuft - 0.5) * 0.30 + slope_dry * 0.25, 0.0, 1.0);
        vec3 steppe_sage  = vec3(0.27, 0.30, 0.13);  // olive-sage feather grass
        vec3 steppe_ochre = vec3(0.45, 0.34, 0.11);  // cured golden-ochre steppe
        vec3 steppe_straw = vec3(0.53, 0.42, 0.18);  // sun-bleached straw
        vec3 steppe_grass = mix(steppe_sage, steppe_ochre, smoothstep(0.30, 0.66, dryness + (fine_grain - 0.5) * 0.22));
        steppe_grass = mix(steppe_grass, steppe_straw, smoothstep(0.62, 0.95, dryness) * (0.45 + mid_tuft * 0.55));
        lush_grass = mix(lush_grass, steppe_grass, smoothstep(0.22, 0.60, dryness));
        // Tussock clumps and wind-combed streaks: visible grass structure near the eye (fades with distance, no grid)
        float tussock = smooth_noise2D(v_world_position.xz * 5.5 + vec2(mid_tuft * 2.0, fine_grain)) * 0.6
                      + smooth_noise2D(v_world_position.xz * 13.0 + vec2(3.1, 7.9)) * 0.4;
        float wind_comb = smooth_noise2D(vec2(dot(v_world_position.xz, vec2(0.82, 0.57)) * 0.9, dot(v_world_position.xz, vec2(-0.57, 0.82)) * 7.0));
        float grass_structure = (smoothstep(0.34, 0.66, tussock) - 0.5) * 0.36 + (wind_comb - 0.5) * 0.16;
        lush_grass *= (1.0 + grass_structure * mix(0.35, 1.0, micro_detail_fade));
        // Subtle clover/wild-ochre micro-dapple up close
        lush_grass *= (0.89 + fine_grain * 0.15 + (micro_grit - 0.5) * 0.08 * micro_detail_fade);

        // Near-field grass blades, wind sway, and tussock clumps (no meshes).
        // Each scale fades smoothly via fwidth(gp) so there is zero aliasing or shimmer at distance.
        vec2 gp = v_world_position.xz;
        float px_m = length(fwidth(gp)); // world metres for each pixel on the ground
        float near_fade = (1.0 - smoothstep(u_grass_detail_range * 0.28, u_grass_detail_range, cam_dist)) * u_grass_detail_strength;
        float grass_bump = 0.0;
        if (near_fade > 0.001) {
            float blade_f = u_grass_blade_frequency;
            float tuft_f = blade_f * 0.14;
            float blade_fade = 1.0 - smoothstep(0.45, 1.15, px_m * blade_f);
            float tuft_fade = 1.0 - smoothstep(0.45, 1.15, px_m * tuft_f);

            vec2 wind_n = length(u_wind_dir) > 0.001 ? normalize(u_wind_dir) : vec2(0.85, 0.52);
            float gust_wave = sin(dot(gp, wind_n) * 0.34 - u_sim_time * 1.10 + smooth_noise2D(gp * 0.14) * 3.2);
            float lean = smooth_noise2D(gp * 0.32 + vec2(7.7, 1.3)) * 6.28318 + gust_wave * 0.20;
            vec2 along = vec2(cos(lean), sin(lean));
            vec2 across = vec2(-along.y, along.x);

            // Travelling wind-swayed blade tips relative to anchored base stems (subtle 8mm sway, zero texture crawl)
            vec2 tip_gp = gp + wind_n * (gust_wave * 0.008);
            float blades_a = smooth_noise2D(vec2(dot(tip_gp, across) * blade_f, dot(tip_gp, along) * blade_f * 0.16));
            float blades_b = smooth_noise2D(vec2(dot(tip_gp, across) * blade_f * 1.42 + 11.4, dot(tip_gp, along) * blade_f * 0.21 + 5.7));
            float blades_c = smooth_noise2D(vec2(dot(gp, across) * blade_f * 0.65 - 3.2, dot(gp, along) * blade_f * 0.28 + 19.1));
            float blade = max(max(blades_a, blades_b * 0.92), blades_c * 0.85);
            float tuft = smoothstep(0.28, 0.74, smooth_noise2D(gp * tuft_f + vec2(4.1, 9.3)));

            // High-contrast sunlit blade tips + wind gust sheen vs shaded thatch/root gaps
            float blade_mask = smoothstep(0.32, 0.84, blade);
            float gust_sheen = (0.5 + 0.5 * gust_wave) * 0.14 * tuft;
            float blade_light = mix(1.0, mix(0.56, 1.38 + gust_sheen, blade_mask), blade_fade);
            float gap_shade = mix(1.0, mix(0.60, 1.14, tuft), tuft_fade);

            // Rich steppe & meadow color diversity: cool emerald-sage roots, warm ochre blades, golden straw seed-heads
            float color_patch = smooth_noise2D(gp * 1.65 + vec2(3.3, 0.6));
            float straw_seed = smoothstep(0.74, 0.92, blades_b) * smoothstep(0.35, 0.80, dryness + color_patch * 0.35);
            vec3 tuft_tint = mix(vec3(0.84, 1.04, 0.80), vec3(1.18, 1.01, 0.72), smoothstep(0.26, 0.74, color_patch));
            tuft_tint = mix(tuft_tint, vec3(1.26, 1.10, 0.76), straw_seed * 0.75);
            vec3 grass_detailed = lush_grass * blade_light * gap_shade * mix(vec3(1.0), tuft_tint, tuft_fade);
            lush_grass = mix(lush_grass, grass_detailed, clamp(near_fade, 0.0, 1.4));
            grass_bump = (blade_mask * blade_fade * 0.18 + tuft * tuft_fade * 0.14) * clamp(near_fade, 0.0, 1.0);
        }

        vec3 soil_base_tint = clamp(base_color, vec3(0.15, 0.11, 0.07), vec3(0.62, 0.44, 0.28));
        // Bare soil weathers like the rock: the patina coverage also lowers its chroma (0.7: at full coverage 70 % grey).
        soil_base_tint = mix(soil_base_tint, vec3(dot(soil_base_tint, vec3(0.299, 0.587, 0.114))), u_rock_patina_coverage * 0.7);
        vec3 earth_loam = mix(soil_base_tint * 0.66, soil_base_tint * 1.14, dirt_clod);
        earth_loam = apply_surface_tone(earth_loam, v_world_position, 1.0); // shared with the far terrain
        vec3 deep_moss = mix(vec3(0.10, 0.22, 0.08), vec3(0.20, 0.31, 0.11), mid_tuft);
        float moss_patch = smoothstep(0.38, 0.74, terrain_fbm2D(v_world_position.xz * 0.24 + vec2(v_world_position.y * 0.22)));
        vec3 slope_earth_moss = mix(earth_loam, deep_moss, moss_patch * 0.58);

        // Sharp height-modulated soil-over-rock contact edge (distinct 1-2 tile spread, never blurry fade)
        float soil_rock_sum = max(core_soil_w + core_rock_w, 0.001);
        float soil_share = core_soil_w / soil_rock_sum;
        float contact_height = 0.48 + (tri_mid - 0.5) * 0.28 + (fine_grain - 0.5) * 0.14;
        float sharp_dirt_mask = smoothstep(contact_height - 0.045, contact_height + 0.045, soil_share);
        float scree_lip = smoothstep(0.06, 0.14, core_soil_w) * smoothstep(0.06, 0.14, core_rock_w) * (1.0 - abs(sharp_dirt_mask * 2.0 - 1.0));
        float pebble_speck = smooth_noise2D(v_world_position.xz * 5.2 + vec2(v_world_position.y * 3.4));
        vec3 scree_col = mix(vec3(0.26, 0.24, 0.21), vec3(0.44, 0.41, 0.37), pebble_speck);
        slope_earth_moss = mix(slope_earth_moss, scree_col, scree_lip * 0.55);

        // Crisp organic dirt-patch edge breakup & raised root/pebble lip around brown dirt patches on grass (REQ-VIS-01)
        float patch_breakup = (mid_tuft - 0.5) * 0.34 + (fine_grain - 0.5) * 0.22 + (micro_grit - 0.5) * 0.10 * micro_detail_fade;
        float turf_raw = clamp(core_turf_w + patch_breakup, 0.0, 1.0);
        float turf_w = smoothstep(0.38, 0.56, turf_raw) * (1.0 - scree_lip * 0.65);
        float dirt_patch_w = clamp(1.0 - turf_w, 0.0, 1.0);
        float dirt_edge_ring = clamp(4.0 * turf_w * dirt_patch_w, 0.0, 1.0);
        float edge_pebbles = smooth_noise2D(v_world_position.xz * 8.4 + vec2(v_world_position.y * 2.1, 3.7));
        slope_earth_moss *= mix(1.0, 0.78 + edge_pebbles * 0.36, dirt_edge_ring * 0.68);
        vec3 soil_final = mix(slope_earth_moss, lush_grass, turf_w);

        // Tropical moss & fern-carpet overlay on humid, non-freezing turf & soil
        float trop_warmth = 1.0 - smoothstep(0.18, max(u_frost_freeze_index * 0.72, 0.28), frost);
        float trop_humidity = clamp((1.0 - u_steppe_aridity) * 0.85 + moisture * 0.65, 0.0, 1.0) * (1.0 - smoothstep(0.32, 0.68, dryness));
        float trop_soil_bump = 0.0;
        vec4 trop_carpet = eval_tropical_moss_fern_carpet(v_world_position, world_n, trop_humidity, trop_warmth, cam_dist, trop_soil_bump);
        soil_final = mix(soil_final, trop_carpet.rgb, trop_carpet.a * (0.45 + 0.55 * turf_w));
        soil_final *= (1.0 - (0.38 * moisture));

        // 3. CORE BEDROCK: the material colour (sRGB vertex colour to linear albedo) under a weathered oxide and lichen
        // patina. Form comes from the sun on the faceted rock normals, not from dark colour bands.
        // An ore vertex carries the ore colour (lapis ultramarine, hematite red), and it is interpolated into the host
        // rock triangles around it: that drew navy and dark red patches on bare slopes. The host rock takes the ore
        // colour without its hue where the Core ore channel is above zero; the soft stain below gives the ore hue.
        float ore_bleed = clamp(core_ore_w * 5.0, 0.0, 1.0); // eliminate dark/saturated ore tint bleeding into adjacent cliff triangles
        vec3 host_srgb = mix(base_color, vec3(max(dot(base_color, vec3(0.299, 0.587, 0.114)), 0.48)), ore_bleed); // 0.48: prevent dark blotch host
        vec3 phys_rock_albedo = weathered_rock_albedo(host_srgb, macro_biome); // shared with the far terrain

        float strata_warp = terrain_fbm2D(v_world_position.xz * 0.08) * 3.6;
        float strata_wave = sin(v_world_position.y * 2.1 + strata_warp);
        float strata_fine = sin(v_world_position.y * 5.8 + strata_warp * 1.4);
        float strata_band = smoothstep(-0.30, 0.38, strata_wave);

        // Broad tonal mottling from the triplanar noise (no stripes); thin bedding bands at the strata contrast slider.
        vec3 rock_col = phys_rock_albedo * mix(0.86, 1.08, smoothstep(0.16, 0.78, tri_mid)) * mix(0.94, 1.05, tri_macro);
        rock_col *= 1.0 + ((strata_band - 0.5) + strata_fine * 0.3) * u_rock_strata_contrast;
        rock_col = apply_surface_tone_sloped(rock_col, v_world_position, 1.0, smoothstep(0.35, 0.85, world_n.y)); // suppress steep cliff damp blotches

        // Cavity AO in deep intersecting tectonic fractures + weathered sun-bleached mineral highlight along crag ridges
        float steep_slope = 1.0 - smoothstep(0.30, 0.84, abs(world_n.y));
        float joint_a = abs(triplanar_fbm(v_world_position + vec3(3.7, 0.0, 1.9), tri_w, 0.44) - 0.5) * 2.0;
        float joint_b = abs(triplanar_fbm(v_world_position * 1.35 + vec3(9.1, 4.3, -2.7), tri_w, 0.62) - 0.5) * 2.0;
        float joint_c = abs(triplanar_fbm(v_world_position * 1.85 + vec3(-4.2, 7.1, 3.3), tri_w, 1.28) - 0.5) * 2.0;
        float crevice = max(
            max(1.0 - smoothstep(0.0, 0.20, joint_a), (1.0 - smoothstep(0.0, 0.16, joint_b)) * 0.82),
            (1.0 - smoothstep(0.0, 0.13, joint_c)) * 0.62 * micro_detail_fade
        );
        float trough_concave = (1.0 - smoothstep(0.18, 0.54, h_rock)) * (0.45 + 0.55 * steep_slope);
        float eff_crevice_shade = clamp(u_rock_crevice_shade * (1.20 + steep_slope * 0.70), 0.0, 0.72);
        float cavity_ao = clamp(
            mix(1.0, 1.0 - eff_crevice_shade, crevice)
            * mix(1.0, 0.74 - 0.08 * steep_slope, trough_concave * clamp(u_rock_crevice_shade * 3.0, 0.25, 1.0))
            * mix(0.82, 1.07, smoothstep(0.14, 0.86, h_rock)),
            0.48, 1.08);
        float edge_wear = smoothstep(0.60, 0.90, h_rock) * (0.22 + steep_slope * 0.08);
        rock_col = rock_col * cavity_ao + vec3(edge_wear * 0.34, edge_wear * 0.31, edge_wear * 0.27);
        rock_col *= (0.94 + (micro_grit - 0.5) * 0.12 * micro_detail_fade * (1.0 - moisture * 0.70));

        // Luminous pale-white Malachor V magnetic limestone/cliff preserve (ATMOSFAR silhouette)
        float is_malachor = smoothstep(0.86, 0.92, min(base_color.r, min(base_color.g, base_color.b)));
        vec3 malachor_white = vec3(0.84, 0.88, 0.93) * (0.88 + strata_band * 0.14) * mix(0.76, 1.04, cavity_ao);
        rock_col = mix(rock_col, malachor_white, is_malachor);

        // Sheltered alpine/forest moss & lichen clinging to horizontal moist rock shelves + tropical moss/fern carpet
        float ny = world_n.y;
        float ledge_moss = smoothstep(0.85, 0.95, ny) * smoothstep(0.44, 0.76, mid_tuft)
                         * smoothstep(0.18, 0.52, moisture)
                         * smoothstep(u_sea_level_y + 2.0, u_sea_level_y + 6.0, v_world_position.y)
                         * (1.0 - smoothstep(u_sea_level_y + 50.0, u_sea_level_y + 62.0, v_world_position.y));
        rock_col = mix(rock_col, vec3(0.13, 0.24, 0.09), ledge_moss * 0.48);

        // Vertical cliff-face moss drapes & hanging vine streaks on humid steep crags (zero snow/arid bleed)
        float rock_trop_humidity = clamp((1.0 - u_steppe_aridity) * 0.90 + moisture * 0.55, 0.0, 1.0) * (1.0 - is_malachor * 0.75);
        float cliff_vine_bump = 0.0;
        vec4 cliff_vines = eval_cliff_moss_vine_streaks(v_world_position, world_n, tri_w, rock_trop_humidity, trop_warmth, crevice, u_sim_time, cam_dist, cliff_vine_bump);
        rock_col = mix(rock_col, cliff_vines.rgb, cliff_vines.a);
        vec4 rock_ledge_carpet = eval_tropical_moss_fern_carpet(v_world_position, world_n, rock_trop_humidity, trop_warmth, cam_dist, cliff_vine_bump);
        rock_col = mix(rock_col, rock_ledge_carpet.rgb, rock_ledge_carpet.a * 0.72 * (1.0 - is_malachor * 0.75));
        rock_col *= (1.0 - (0.34 * moisture));

        // Preserve authentic Core VoxelColorPalette albedo for ALL registered Ore & Gem voxels (never overwritten by generic rock!)
        // Soft ore weight from the interpolated Core ore channel: no hard vein outline.
        float ore_w = smoothstep(0.25, 0.75, core_ore_w);
        if (ore_w > 0.0) {
            vec3 ore_lin = pow(clamp(base_color, vec3(0.04), vec3(0.95)), vec3(2.2)); // 2.2: sRGB to linear transfer
            vec3 ore_fresh = mix(ore_lin * (0.78 + fine_grain * 0.26), rock_col, 0.22);
            // Exposed surface ore weathers to a stain inside the rock colour: a faint oxide hue of the ore, broken up
            // by the rock noise (0.20: the hue strength where the stain is fullest).
            vec3 ore_hue = ore_lin / max(dot(ore_lin, vec3(0.3333)), 0.02);
            float stain = smoothstep(0.30, 0.70, tri_mid * 0.6 + fine_grain * 0.4);
            vec3 ore_weathered = rock_col * mix(vec3(1.0), clamp(ore_hue, vec3(0.6), vec3(1.5)), 0.20 * stain);
            rock_col = mix(rock_col, mix(ore_fresh, ore_weathered, u_ore_surface_weathering * ore_open_sky), ore_w);
        }

        // 4. CORE NON-ROCK/NON-EARTH MATERIALS (Sand, Snow, Ice, Flora): Preserve & modulate Core base_color (zero RGB guessing!)
        float ripple = sin(v_world_position.x * 2.4 + v_world_position.z * 1.9 + tri_macro * 3.0) * 0.5 + 0.5;
        vec3 phys_sed_base = pow(clamp(base_color, vec3(0.06), vec3(0.96)), vec3(1.55)) * 0.88;
        vec3 sed_snow_col = phys_sed_base * (0.86 + ripple * 0.12 + fine_grain * 0.14);
        sed_snow_col *= (1.0 - (0.44 * moisture));
        float sed_rough = mix(0.84, 0.18, moisture * moisture);

        float warm_white_sand_mask = smoothstep(0.82, 0.91, base_color.r)
            * smoothstep(0.79, 0.88, base_color.g)
            * smoothstep(0.02, 0.05, base_color.r - base_color.b);
        float coastal_shore_sand_mask = (1.0 - smoothstep(1.5, 5.5, abs(v_world_position.y - u_sea_level_y)))
            * smoothstep(0.74, 0.90, world_n.y)
            * smoothstep(0.72, 0.84, base_color.r)
            * smoothstep(0.04, 0.12, base_color.r - base_color.b);
        white_sand_w = w_sedsnow * clamp(max(warm_white_sand_mask, coastal_shore_sand_mask), 0.0, 1.0);
        if (white_sand_w > 0.001) {
            float sand_h = white_sand_ripple_height(v_world_position, u_wind_dir, micro_detail_fade);
            vec3 coral_white_sand = eval_sand_micro_albedo(vec3(0.95, 0.92, 0.86), v_world_position, sand_h, moisture, micro_detail_fade, 0.0);
            sed_snow_col = mix(sed_snow_col, coral_white_sand, clamp(white_sand_w / max(w_sedsnow, 0.001), 0.0, 1.0));
        }

        float desert_sand_mask = smoothstep(0.64, 0.76, base_color.r)
            * smoothstep(0.56, 0.68, base_color.g)
            * smoothstep(0.11, 0.20, base_color.r - base_color.b)
            * smoothstep(0.08, 0.16, base_color.g - base_color.b)
            * (1.0 - warm_white_sand_mask);
        desert_sand_w = w_sedsnow * desert_sand_mask * (1.0 - white_sand_w);
        if (desert_sand_w > 0.001) {
            float sand_h_d = sand_ripple_and_grain_height(v_world_position, u_wind_dir, micro_detail_fade, 18.5, 0.36);
            vec3 warm_desert_sand = eval_sand_micro_albedo(vec3(0.91, 0.81, 0.56), v_world_position, sand_h_d, moisture, micro_detail_fade, 1.0);
            sed_snow_col = mix(sed_snow_col, warm_desert_sand, clamp(desert_sand_w / max(w_sedsnow, 0.001), 0.0, 1.0));
        }

        // Composite final Core-authoritative terrain surface with crisp height-modulated soil-over-rock boundary
        float soil_rock_pair = w_soil + w_rock;
        float sharp_soil_w = soil_rock_pair * sharp_dirt_mask;
        float sharp_rock_w = soil_rock_pair * (1.0 - sharp_dirt_mask);
        base_color = soil_final * sharp_soil_w + rock_col * sharp_rock_w + sed_snow_col * w_sedsnow;
        mat_roughness = (mix(0.86, 0.38, moisture * moisture) * sharp_soil_w) + (mix(0.92, 0.44, moisture * moisture) * sharp_rock_w) + (mix(0.84, 0.38, moisture * moisture) * w_sedsnow);

        // 4b. Slope- and temperature-coupled snow (Core frost index; zero flat altitude cutoffs).
        // Snow stays on gentle ground and in hollows, slides off steep faces, and rock ribs break through first.
        float snow_thermal = clamp((frost - u_frost_freeze_index) / max(1.0 - u_frost_freeze_index, 0.001), 0.0, 1.0);
        float snow_hold = smoothstep(u_snow_shed_cos, u_snow_hold_cos, world_n.y);
        float snow_amount = snow_thermal * snow_hold;
        float snow_patch = tri_mid * 0.55 + fine_grain * 0.25 + (1.0 - h_rock) * 0.20 * w_rock + 0.20 * (1.0 - w_rock);
        float snow_w = smoothstep(0.25, 0.55, snow_amount + (snow_patch - 0.5) * 0.5);
        vec3 snow_col = mix(vec3(0.72, 0.80, 0.93), vec3(0.90, 0.93, 0.97), smoothstep(0.25, 0.75, fine_grain * 0.6 + tri_macro * 0.4));
        snow_col *= (0.96 + (micro_grit - 0.5) * 0.06 * micro_detail_fade);
        base_color = mix(base_color, snow_col, snow_w);
        mat_roughness = mix(mat_roughness, 0.58, snow_w);

        // 5. Cloud shadows: the real cloud deck projected along the sun direction (they drift with the wind).
        // A cloud shadow only takes away sunlight: a face that is turned away from the sun gets no cloud darkening
        // (before, those faces were darkened twice, by the missing sun and by the cloud, and showed as navy patches).
        float sun_facing = smoothstep(0.0, 0.25, dot(world_n, normalize(u_sun_direction)));
        float cloud_shade = cloud_shadow_at(v_world_position) * sun_facing;
        base_color *= mix(1.04, 0.68, cloud_shade);
        base_color = mix(base_color, base_color * vec3(0.90, 0.95, 1.08), cloud_shade * 0.5);

        // 5b. Forest floor dappled sunlight & tree-crown shadows via deterministic canopy light-glyphs (zero shadow-map draw calls).
        float forest_floor_density = clamp(
            w_soil * (0.42 + 0.58 * turf_w)
            * (1.0 - snow_w)
            * (1.0 - white_sand_w)
            * (1.0 - desert_sand_w)
            * (1.0 - smoothstep(0.45, 0.88, dryness))
            * smoothstep(0.40, 0.85, world_n.y)
            * smoothstep(0.22, 0.72, macro_biome * 0.52 + macro_meadow * 0.48),
            0.0, 1.0) * sun_facing;
        if (forest_floor_density > 0.001) {
            float canopy_glyph = eval_canopy_light_glyph(v_world_position, u_sun_direction, forest_floor_density);
            float crown_shadow_t = clamp((1.0 - canopy_glyph) / 0.72, 0.0, 1.0);
            float sunbeam_t = clamp((canopy_glyph - 1.0) / 0.12, 0.0, 1.0);
            base_color *= canopy_glyph;
            base_color = mix(base_color, base_color * vec3(0.86, 0.96, 1.02), crown_shadow_t * 0.42);
            base_color = mix(base_color, base_color * vec3(1.06, 1.02, 0.88), sunbeam_t * 0.45);
        }

        // 6. Aerial perspective: cool blue-violet haze that grows with distance (depth separation, no whiteout).
        base_color = apply_aerial_haze(base_color, cam_dist, v_world_position.y, u_sea_level_y);

        // Dual-scale analytical micro-normal bump strength weighted strictly by Core material class (damped on wet shorelines to prevent specular speckle)
        bump_strength = (w_rock * (u_rock_relief_strength * (1.0 + steep_slope * 0.48) + cliff_vine_bump)) + (w_sedsnow * 0.07 * (1.0 - white_sand_w) * (1.0 - desert_sand_w));
        bump_strength *= (1.0 - snow_w * 0.72) * (1.0 - moisture * 0.60);
        ground_dirt_w = dirt_patch_w;
        ground_edge_ring = dirt_edge_ring;
        ground_bump_strength = w_soil * mix(0.28, 0.46, dirt_patch_w) * (1.0 + grass_bump + trop_soil_bump * 1.4 + dirt_edge_ring * 0.45);
        ground_bump_strength *= (1.0 - snow_w * 0.72) * (1.0 - moisture * 0.55);
        white_sand_bump = white_sand_w * 0.42 * (1.0 - snow_w * 0.72) * (1.0 - moisture * 0.65);
        desert_sand_bump = desert_sand_w * 0.46 * (1.0 - snow_w * 0.72) * (1.0 - moisture * 0.62);
    }
    else if (!is_architectural && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.05) {
        // Fallback shading path for GreedyVoxelMesher organic terrain mode
        float ny = world_n.y;
        float macro_meadow = terrain_fbm2D(v_world_position.xz * 0.045);
        float mid_tuft = terrain_fbm2D(v_world_position.xz * 0.32 + vec2(11.3, 4.7));
        float fine_g = smooth_noise2D(v_world_position.xz * 4.2 + vec2(v_world_position.y * 1.9, 5.3));
        float trop_warmth_g = 1.0 - smoothstep(0.18, max(u_frost_freeze_index * 0.72, 0.28), frost);
        float trop_humidity_g = clamp((1.0 - u_steppe_aridity) * 0.85 + moisture * 0.60, 0.0, 1.0);
        float trop_bump_g = 0.0;
        if (is_white_sand_color) {
            float sand_h_g = white_sand_ripple_height(v_world_position, u_wind_dir, micro_detail_fade);
            base_color = eval_sand_micro_albedo(vec3(0.95, 0.92, 0.86), v_world_position, sand_h_g, moisture, micro_detail_fade, 0.0);
            white_sand_w = 1.0;
            white_sand_bump = 0.38 * (1.0 - moisture * 0.65);
            mat_roughness = mix(0.84, 0.38, moisture * moisture);
        } else if (is_desert_sand_color) {
            float sand_h_dg = sand_ripple_and_grain_height(v_world_position, u_wind_dir, micro_detail_fade, 18.5, 0.36);
            base_color = eval_sand_micro_albedo(vec3(0.91, 0.81, 0.56), v_world_position, sand_h_dg, moisture, micro_detail_fade, 1.0);
            desert_sand_w = 1.0;
            desert_sand_bump = 0.44 * (1.0 - moisture * 0.62);
            mat_roughness = mix(0.84, 0.36, moisture * moisture);
        } else if (is_soil || has_grass_turf) {
            vec3 lush_grass = mix(vec3(0.12, 0.28, 0.10), vec3(0.28, 0.44, 0.15), macro_meadow * 0.65 + mid_tuft * 0.35);
            vec3 earth_loam = mix(vec3(0.28, 0.21, 0.14), vec3(0.44, 0.34, 0.22), mid_tuft);
            float edge_breakup_g = (mid_tuft - 0.5) * 0.32 + (fine_g - 0.5) * 0.20;
            float grass_w = has_grass_turf ? (smoothstep(0.73, 0.88, ny) * smoothstep(0.36, 0.54, clamp(flora_growth + edge_breakup_g, 0.0, 1.0))) : 0.0;
            float dirt_w_g = 1.0 - grass_w;
            float edge_ring_g = clamp(4.0 * grass_w * dirt_w_g, 0.0, 1.0);
            earth_loam *= mix(1.0, 0.78 + fine_g * 0.34, edge_ring_g * 0.65);
            base_color = mix(earth_loam, lush_grass, grass_w);
            vec4 carpet_g = eval_tropical_moss_fern_carpet(v_world_position, world_n, trop_humidity_g, trop_warmth_g, cam_dist, trop_bump_g);
            base_color = mix(base_color, carpet_g.rgb, carpet_g.a * (0.45 + 0.55 * grass_w));
            ground_dirt_w = dirt_w_g;
            ground_edge_ring = edge_ring_g;
            ground_bump_strength = mix(0.26, 0.44, dirt_w_g) * (1.0 + trop_bump_g * 1.4 + edge_ring_g * 0.40);
            mat_roughness = 0.88;
        } else {
            vec3 tri_w = triplanar_weights(world_n);
            float rock_fbm = triplanar_fbm(v_world_position, tri_w, 0.24);
            float steep_g = 1.0 - smoothstep(0.30, 0.84, abs(ny));
            float h_rock_g = clamp(rock_relief_height(v_world_position, tri_w) * 0.55 + 0.52, 0.0, 1.0);
            float j_g = abs(triplanar_fbm(v_world_position + vec3(3.7, 0.0, 1.9), tri_w, 0.46) - 0.5) * 2.0;
            float crev_g = 1.0 - smoothstep(0.0, 0.19, j_g);
            float cav_g = clamp(mix(1.0, 1.0 - clamp(u_rock_crevice_shade * (1.20 + steep_g * 0.65), 0.0, 0.72), crev_g) * mix(0.80, 1.06, h_rock_g), 0.52, 1.06);
            base_color = mix(base_color * 0.72, base_color * 1.05, rock_fbm) * cav_g;
            vec4 cliff_vines_g = eval_cliff_moss_vine_streaks(v_world_position, world_n, tri_w, trop_humidity_g, trop_warmth_g, crev_g, u_sim_time, cam_dist, trop_bump_g);
            base_color = mix(base_color, cliff_vines_g.rgb, cliff_vines_g.a);
            vec4 ledge_carpet_g = eval_tropical_moss_fern_carpet(v_world_position, world_n, trop_humidity_g, trop_warmth_g, cam_dist, trop_bump_g);
            base_color = mix(base_color, ledge_carpet_g.rgb, ledge_carpet_g.a * 0.65);
            bump_strength = max(u_rock_relief_strength, 0.24) * (0.95 + steep_g * 0.45) + trop_bump_g;
            mat_roughness = 0.93;
        }
        // Slope- and temperature-coupled snow from the Core frost index (same rule as the smooth terrain above).
        float snow_thermal_g = clamp((frost - u_frost_freeze_index) / max(1.0 - u_frost_freeze_index, 0.001), 0.0, 1.0);
        float snow_w_g = smoothstep(0.25, 0.55, snow_thermal_g * smoothstep(u_snow_shed_cos, u_snow_hold_cos, ny) + (macro_meadow - 0.5) * 0.3);
        base_color = mix(base_color, mix(vec3(0.72, 0.80, 0.93), vec3(0.90, 0.93, 0.97), mid_tuft), snow_w_g);
        mat_roughness = mix(mat_roughness, 0.58, snow_w_g);

        float sun_facing_g = smoothstep(0.0, 0.25, dot(world_n, normalize(u_sun_direction)));
        float forest_floor_g = (is_soil || has_grass_turf)
            ? clamp((0.35 + 0.65 * clamp(flora_growth, 0.0, 1.0)) * (1.0 - snow_w_g) * (1.0 - white_sand_w) * smoothstep(0.40, 0.85, ny) * smoothstep(0.22, 0.74, macro_meadow) * trop_humidity_g, 0.0, 1.0) * sun_facing_g
            : 0.0;
        if (forest_floor_g > 0.001) {
            base_color *= eval_canopy_light_glyph(v_world_position, u_sun_direction, forest_floor_g);
        }
    }
    else if (!is_architectural && abs(v_normal.y) < 0.7 && !is_wood && !is_adamantine && !is_bioluminescent) {
        // Subterranean rock cliff strata banding + multi-octave normal perturbation without surface grass fringe
        float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
        float strata_band = smoothstep(-0.2, 0.2, strata);
        vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
        base_color = mix(base_color, base_color * strata_tint, 0.40);
        bump_strength = max(u_rock_relief_strength, 0.24) * 1.15;
    }
    else if (!is_architectural && !is_wood && !is_adamantine && !is_bioluminescent && !is_soil && !has_grass_turf) {
        // Ensure subterranean rock floors/ceilings and raw boulders also receive multi-octave rock bump mapping (REQ-VIS-02)
        bump_strength = max(u_rock_relief_strength, 0.22);
    }

    // 2b. Embedded Crystalline Mineral & Ore Vein Flecks (Scenario 10 Ingestion)
    // Exposed surface ore of the smooth terrain is weathered above (no fresh crystal flecks); caves keep the flecks.
    bool ore_weathered_surface = is_dual_contour && ore_open_sky > 0.5 && u_ore_surface_weathering > 0.0;
    if (!ore_weathered_surface && (is_gold_ore || is_malachite || is_hematite || is_cassiterite || is_diamond || is_opal || is_obsidian || is_lapis_lazuli)) {
        float ore_cell = fract(sin(dot(floor(block_uv * 12.0), vec2(127.1, 311.7))) * 43758.5453);
        if (is_gold_ore && ore_cell > 0.62) {
            base_color = mix(vec3(0.95, 0.82, 0.20), vec3(1.0, 0.96, 0.55), ore_cell);
            mat_metallic = 0.95;
            mat_roughness = 0.15;
        } else if (is_malachite && ore_cell > 0.48) {
            base_color = mix(vec3(0.12, 0.55, 0.30), vec3(0.35, 0.95, 0.60), ore_cell);
            mat_metallic = 0.35;
            mat_roughness = 0.30;
        } else if (is_hematite && ore_cell > 0.55) {
            base_color = mix(vec3(0.45, 0.15, 0.14), vec3(0.85, 0.35, 0.30), ore_cell);
            mat_metallic = 0.82;
            mat_roughness = 0.22;
        } else if (is_cassiterite && ore_cell > 0.58) {
            base_color = mix(vec3(0.20, 0.16, 0.12), vec3(0.58, 0.48, 0.35), ore_cell);
            mat_metallic = 0.72;
            mat_roughness = 0.20;
        } else if (is_diamond && ore_cell > 0.72) {
            base_color = mix(vec3(0.75, 0.92, 0.98), vec3(1.0, 1.0, 1.0), ore_cell);
            mat_metallic = 0.08;
            mat_roughness = 0.04;
            mat_emission = 1.35;
        } else if (is_opal && ore_cell > 0.45) {
            float wave = fract(ore_cell * 3.0 + dot(normalize(-v_world_position), v_normal) * 1.5);
            vec3 rainbow = 0.5 + 0.5 * cos(6.28318 * (wave + vec3(0.0, 0.33, 0.67)));
            base_color = mix(vec3(0.92, 0.92, 0.95), rainbow, 0.65);
            mat_metallic = 0.04;
            mat_roughness = 0.08;
            mat_emission = 0.45;
        } else if (is_obsidian) {
            float ring = sin(ore_cell * 32.0) * 0.5 + 0.5;
            base_color = mix(vec3(0.04, 0.04, 0.05), vec3(0.12, 0.12, 0.15), ring * 0.35);
            mat_metallic = 0.08;
            mat_roughness = 0.05;
        } else if (is_lapis_lazuli) {
            if (ore_cell > 0.75) {
                // Pyrite brass inclusion
                base_color = mix(vec3(0.85, 0.72, 0.25), vec3(1.0, 0.90, 0.45), ore_cell);
                mat_metallic = 0.85;
                mat_roughness = 0.12;
                mat_emission = 0.50;
            } else if (ore_cell < 0.18) {
                // Calcite white micro-ribbon
                base_color = vec3(0.90, 0.90, 0.92);
                mat_metallic = 0.02;
                mat_roughness = 0.50;
            } else {
                // Lazurite matrix
                base_color = mix(vec3(0.06, 0.14, 0.62), vec3(0.10, 0.24, 0.78), ore_cell);
                mat_metallic = 0.06;
                mat_roughness = 0.24;
            }
        }
    }

    // Dark cap on sliced horizontal faces at slice level to reveal floorplans!
    if (v_normal.y > 0.8 && v_world_position.y > u_slice_y - 0.5) {
        base_color *= u_slice_cap_darkness;
    }

    // --- Tactile Voxel Shading: Bevel Chamfers, Grout Seams & Masonry Bricks ---
    // Crafted architectural buildings (stone masonry, timber, worked metals) display crisp 1m geometric grout seams and bevel chamfers.
    // Natural terrain (grass turf, loam, raw stone cliffs, sand) retains organic continuous surfaces with zero artificial grid lines.
    if (!block_look && (is_architectural || is_wood || is_adamantine)) {
        vec2 edge_dist = min(block_uv, 1.0 - block_uv);
        float min_edge = min(edge_dist.x, edge_dist.y);

        // 1. Crisp Outer Grout Seam (Delineates crafted masonry/timber bricks)
        float grout = smoothstep(0.0, 0.048, min_edge);
        float grout_strength = 0.64;
        base_color *= mix(grout_strength, 1.0, grout);

        // 2. Tactile Chamfer Bevel: Directional edge shading gives 3D depth to flat block faces
        float bevel_shade = smoothstep(0.048, 0.16, min_edge);
        float bevel = mix(0.86, 1.0, bevel_shade);
        base_color *= bevel;
    }

    // 3. Natural Geological Rock Joint Striations on Cliff Faces (Greedy mode only; DC uses triplanar crevice AO above)
    if (!block_look && !is_architectural && !is_dual_contour && !is_soil && abs(v_normal.y) < 0.7) {
        // Subtle vertical joint fractures and natural rock cleavage fissures (eliminates artificial brick tiling)
        float joint_noise = sin(v_world_position.x * 1.8 + v_world_position.z * 1.4) * 
                            cos(v_world_position.y * 0.35 + v_world_position.x * 0.6);
        float fissure = smoothstep(0.80, 0.96, joint_noise);
        float micro_crevice = 1.0 - smoothstep(0.0, 0.16, abs(smooth_noise2D(vec2(v_world_position.x + v_world_position.z, v_world_position.y * 0.75) * 0.85) - 0.5) * 2.0);
        base_color *= mix(1.0, 0.78, max(fissure, micro_crevice * 0.75));
    }

    // 4. Subtle Continuous Micro-Grain Noise (zero 1m integer floor() block patchwork on terrain!)
    if (block_look) {
        // The block looks carry their own grain.
    } else if (is_architectural || is_wood || is_adamantine) {
        float grain = fract(sin(dot(floor(v_world_position), vec3(12.9898, 78.233, 45.164)) + dot(block_uv, vec2(26.65, 37.11))) * 43758.5453);
        base_color *= (0.93 + grain * 0.14);
    } else {
        float organic_grain = smooth_noise2D(v_world_position.xz * 2.8 + vec2(v_world_position.y * 1.3, v_world_position.y * 0.7));
        base_color *= (0.95 + organic_grain * 0.10);
    }

    // Hardware backface culling (cull_back) guarantees only front faces are rasterized.
    // Apply multi-octave rock relief + dual-layer ground (macro/medium + fine + dirt-patch edge) normal perturbation
    // strictly on organic natural terrain (0.0 on crisp architectural masonry/timber/metals).
    vec3 final_world_normal = world_n;
    if (block_look && look_kind == 9) {
        bump_strength = max(bump_strength, u_rock_relief_strength * 0.65);
    }
    vec3 base_view_n = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);
    float bump_w = bump_lod_weight(v_world_position, CAMERA_POSITION_WORLD, base_view_n, VIEW, 18.0, 56.0) * terrain_nyquist_fade;
    if (bump_w > 0.01) {
        if (bump_strength > 0.001) {
            vec3 tri_w_n = triplanar_weights(world_n);
            float h0 = rock_multi_octave_height(v_world_position, tri_w_n, micro_detail_fade);
            vec3 tangent_grad;
            if (cam_dist < 18.0) {
                float eps = 0.06;
                vec3 dh = vec3(
                    rock_multi_octave_height(v_world_position + vec3(eps, 0.0, 0.0), tri_w_n, micro_detail_fade) - h0,
                    rock_multi_octave_height(v_world_position + vec3(0.0, eps, 0.0), tri_w_n, micro_detail_fade) - h0,
                    rock_multi_octave_height(v_world_position + vec3(0.0, 0.0, eps), tri_w_n, micro_detail_fade) - h0
                ) / eps;
                tangent_grad = dh - world_n * dot(dh, world_n);
            } else {
                tangent_grad = bump_screen_space_grad(h0, world_n, dPdx_world, dPdy_world, 1.35);
            }
            final_world_normal = normalize(world_n - tangent_grad * (bump_strength * bump_w));
        }
        if (ground_bump_strength > 0.001) {
            vec3 tri_w_g = triplanar_weights(world_n);
            float gh0 = ground_dual_layer_height(v_world_position, tri_w_g, ground_dirt_w, ground_edge_ring, micro_detail_fade);
            vec3 g_tang;
            if (cam_dist < 18.0) {
                float g_eps = mix(0.09, 0.28, smoothstep(24.0, 140.0, cam_dist));
                vec3 gdh = vec3(
                    ground_dual_layer_height(v_world_position + vec3(g_eps, 0.0, 0.0), tri_w_g, ground_dirt_w, ground_edge_ring, micro_detail_fade) - gh0,
                    ground_dual_layer_height(v_world_position + vec3(0.0, g_eps, 0.0), tri_w_g, ground_dirt_w, ground_edge_ring, micro_detail_fade) - gh0,
                    ground_dual_layer_height(v_world_position + vec3(0.0, 0.0, g_eps), tri_w_g, ground_dirt_w, ground_edge_ring, micro_detail_fade) - gh0
                ) / g_eps;
                g_tang = gdh - final_world_normal * dot(gdh, final_world_normal);
                float g_len = length(g_tang);
                if (g_len > 1.15) g_tang *= (1.15 / g_len);
            } else {
                g_tang = bump_screen_space_grad(gh0, final_world_normal, dPdx_world, dPdy_world, 1.15);
            }
            final_world_normal = normalize(final_world_normal - g_tang * (ground_bump_strength * bump_w));
        }
        if (white_sand_bump > 0.001 || desert_sand_bump > 0.001) {
            float sand_bump_amt = max(white_sand_bump, desert_sand_bump);
            float rip_freq = desert_sand_bump > white_sand_bump ? 18.5 : 14.8;
            float grain_amp = desert_sand_bump > white_sand_bump ? 0.36 : 0.26;
            float sh0 = sand_ripple_and_grain_height(v_world_position, u_wind_dir, micro_detail_fade, rip_freq, grain_amp);
            vec3 s_tang;
            if (cam_dist < 18.0) {
                float s_eps = 0.030;
                vec3 sdh = vec3(
                    sand_ripple_and_grain_height(v_world_position + vec3(s_eps, 0.0, 0.0), u_wind_dir, micro_detail_fade, rip_freq, grain_amp) - sh0,
                    sand_ripple_and_grain_height(v_world_position + vec3(0.0, s_eps, 0.0), u_wind_dir, micro_detail_fade, rip_freq, grain_amp) - sh0,
                    sand_ripple_and_grain_height(v_world_position + vec3(0.0, 0.0, s_eps), u_wind_dir, micro_detail_fade, rip_freq, grain_amp) - sh0
                ) / s_eps;
                s_tang = sdh - final_world_normal * dot(sdh, final_world_normal);
                float s_len = length(s_tang);
                if (s_len > 0.92) s_tang *= (0.92 / s_len);
            } else {
                s_tang = bump_screen_space_grad(sh0, final_world_normal, dPdx_world, dPdy_world, 0.92);
            }
            final_world_normal = normalize(final_world_normal - s_tang * (sand_bump_amt * bump_w));
        }
    }
    vec3 view_normal = (VIEW_MATRIX * vec4(final_world_normal, 0.0)).xyz;
    NORMAL = view_normal;

    // Slope-aware & elevation-aware roughness/specular modulation:
    // (a) Wet low-roughness capillary sheen near/below sea level & riverbanks
    // (b) Crisp mineral sparkle on fractured steep crags
    if (!is_architectural && !is_subterranean) {
        float water_elev_delta = v_world_position.y - u_sea_level_y;
        float wet_capillary = (1.0 - smoothstep(-0.35, 1.85, max(0.0, water_elev_delta))) * smoothstep(-0.25, 0.65, world_n.y);
        float shore_band = max(wet_capillary, 1.0 - smoothstep(0.0, 1.35, abs(water_elev_delta)));
        if (shore_band > 0.001) {
            float wet_strength = shore_band * (is_dual_contour ? 1.0 : 0.72);
            base_color *= mix(1.0, 0.72, wet_strength);
            mat_roughness = mix(mat_roughness, 0.12, wet_strength * 0.88);
            surface_specular = mix(surface_specular, 0.78, wet_strength * 0.76);
        }

        // Fractured crag mineral micro-facet sparkle on steep un-snowed rock slopes
        float slope_steep = 1.0 - smoothstep(0.28, 0.82, abs(world_n.y));
        float sparkle_dist_fade = 1.0 - smoothstep(12.0, 46.0, cam_dist);
        if (slope_steep > 0.02 && sparkle_dist_fade > 0.01 && !is_soil) {
            vec3 crag_cell = floor(v_world_position * 13.5);
            float fh1 = look_hash(crag_cell);
            float fh2 = look_hash(crag_cell + vec3(19.7, 7.3, 31.1));
            float fh3 = look_hash(crag_cell + vec3(5.1, 29.3, 11.7));
            vec3 view_dir_w = normalize(CAMERA_POSITION_WORLD - v_world_position);
            vec3 sun_dir_w = normalize(u_sun_direction);
            vec3 half_w = normalize(view_dir_w + sun_dir_w);
            vec3 facet_n = normalize(final_world_normal + (vec3(fh1, fh2, fh3) - 0.5) * 0.58);
            float glint_raw = pow(max(dot(facet_n, half_w), 0.0), 48.0) * step(0.72, fh1);
            float sun_vis = smoothstep(0.0, 0.25, dot(world_n, sun_dir_w));
            float crag_sparkle = glint_raw * slope_steep * sparkle_dist_fade * sun_vis * (1.0 - moisture * 0.65);
            mat_roughness = mix(mat_roughness, 0.34, clamp(crag_sparkle * 1.4, 0.0, 0.85));
            surface_specular = clamp(surface_specular + slope_steep * 0.14 + crag_sparkle * 0.58, 0.0, 1.0);
            mat_emission += crag_sparkle * 0.09;
        }

        // Fine sparkling quartz & mineral grain glint on sunlit dry coastal & desert sand
        float any_sand_w = clamp(white_sand_w + desert_sand_w * 0.82, 0.0, 1.0);
        if (any_sand_w > 0.01 && sparkle_dist_fade > 0.01) {
            vec3 q_cell = floor(v_world_position * 26.0);
            float qh1 = look_hash(q_cell);
            float qh2 = look_hash(q_cell + vec3(13.7, 29.3, 5.1));
            float qh3 = look_hash(q_cell + vec3(7.9, 11.3, 37.7));
            vec3 view_dir_q = normalize(CAMERA_POSITION_WORLD - v_world_position);
            vec3 sun_dir_q = normalize(u_sun_direction);
            vec3 half_q = normalize(view_dir_q + sun_dir_q);
            vec3 q_facet_n = normalize(final_world_normal + (vec3(qh1, qh2, qh3) - 0.5) * 0.44);
            float q_glint = pow(max(dot(q_facet_n, half_q), 0.0), 72.0) * step(0.84, qh1);
            float q_sun_vis = smoothstep(0.0, 0.25, dot(world_n, sun_dir_q));
            float quartz_sparkle = q_glint * any_sand_w * sparkle_dist_fade * q_sun_vis * (1.0 - moisture * 0.78);
            surface_specular = clamp(surface_specular + quartz_sparkle * 0.65, 0.0, 1.0);
            mat_emission += quartz_sparkle * 0.14;
        }
    }

    // Smooth C1 atmospheric aerial-perspective distance blend across outdoor terrain (height-density + forward Mie sun scatter)
    if (!is_subterranean) {
        float atm_onset = smoothstep(36.0, 132.0, cam_dist);
        float height_density = exp(-max(v_world_position.y - u_sea_level_y, 0.0) * 0.0085);
        float atm_tau = (1.0 - exp(-max(cam_dist - 36.0, 0.0) * (u_haze_density * 0.85 * height_density))) * (u_haze_max * 0.85) * atm_onset;
        vec3 view_ray_w = normalize(v_world_position - CAMERA_POSITION_WORLD);
        float sun_scatter = pow(max(dot(view_ray_w, normalize(u_sun_direction)), 0.0), 4.0);
        vec3 atm_tint = mix(u_haze_sky_color.rgb * mix(0.86, 1.0, smoothstep(u_sea_level_y, u_sea_level_y + 64.0, v_world_position.y)),
                            vec3(1.0, 0.94, 0.84), sun_scatter * 0.28);
        base_color = mix(base_color, atm_tint, clamp(atm_tau, 0.0, u_haze_max));
    }

    // Storm rain-wetness darkening & specular sheen on exposed terrain
    if (u_storm_wetness > 0.001 && !is_architectural) {
        float rain_mask = u_storm_wetness * smoothstep(-0.2, 0.65, world_n.y);
        base_color *= mix(1.0, 0.68, rain_mask);
        mat_roughness = mix(mat_roughness, 0.16, rain_mask * 0.85);
        surface_specular = mix(surface_specular, 0.72, rain_mask * 0.75);
    }

    // SDF Proximity Ground-Contact Blending & Soft Contact Shadows (REQ-VEC-02)
    float sdf_contact_shadow = 1.0;
    float ground_contact_seam = 0.0;
    int active_sdf = min(u_sdf_contact_count, 8);
    for (int s_idx = 0; s_idx < active_sdf; s_idx++) {
        vec4 sp = u_sdf_contact_spheres[s_idx];
        float r = max(0.05, sp.w);
        vec3 delta = v_world_position - sp.xyz;
        float horiz_dist = length(delta.xz);
        float vert_gap = sp.y - v_world_position.y;
        float prox = 1.0 - smoothstep(0.0, r * 2.2, length(delta) - r * 0.35);
        float under_foot = smoothstep(-0.25, r * 1.4, vert_gap) * (1.0 - smoothstep(r * 0.4, r * 2.0, horiz_dist));
        sdf_contact_shadow = min(sdf_contact_shadow, 1.0 - under_foot * u_sdf_contact_shadow_strength);
        ground_contact_seam = max(ground_contact_seam, prox * smoothstep(-0.2, 0.7, world_n.y));
    }
    base_color *= sdf_contact_shadow;
    base_color = mix(base_color, base_color * vec3(0.76, 0.71, 0.66), ground_contact_seam * u_sdf_ground_contact_blend);

    // Continuous Chromatic Adaptation: pawns and terrain blend subtly into ambient palette
    vec3 adapted_albedo = mix(base_color, global_ambient_color.rgb, chromatic_adaptation * 0.3);
    ALBEDO = adapted_albedo;

    // Bioluminescence & Thermal Incandescent Glow encoded in Vertex Color Alpha (modulated by coprime cavern/torch visual phases)
    float coprime_bio = 1.0 + 0.08 * sin(u_coprime_phases.w * 6.2831853 + u_coprime_phases.x * 3.1415926 + v_world_position.x * 0.17 + v_world_position.z * 0.13);
    float emission_strength = v_vertex_color.a * bioluminescence_boost * coprime_bio + mat_emission;
    EMISSION = (mat_emission > 0.0 ? vec3(0.8, 0.95, 1.0) : base_color) * emission_strength;

    // Physical material surface response
    ROUGHNESS = mat_roughness;
    METALLIC = mat_metallic;
    SPECULAR = surface_specular;
}
