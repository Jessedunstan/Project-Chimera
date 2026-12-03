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

// --- Z-Level Slicing & Cap Darkening ---
uniform float u_slice_y = 256.0;
uniform float u_slice_cap_darkness : hint_range(0.0, 1.0) = 0.28;

// --- Bayer-Dithered Roof & Front-Wall Cutaway ---
uniform vec3 u_focus_pos = vec3(0.0, -1000.0, 0.0);
uniform float u_focus_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_focus_radius = 12.0;
uniform float u_focus_height = 10.0;
uniform vec3 u_camera_pos = vec3(0.0, 0.0, 0.0);

varying vec3 v_world_position;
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

// Continuous 2D Smooth Value Noise & Multi-Octave FBM (Zero 1m Block Checkerboard Artifacts)
float hash2D_smooth(vec2 p) {
    vec2 k = vec2(0.3183099, 0.3678794);
    p = p * k + k.yx;
    return fract(16.0 * k.x * fract(p.x * p.y * (p.x + p.y)));
}

float smooth_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float a = hash2D_smooth(i);
    float b = hash2D_smooth(i + vec2(1.0, 0.0));
    float c = hash2D_smooth(i + vec2(0.0, 1.0));
    float d = hash2D_smooth(i + vec2(1.0, 1.0));
    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float terrain_fbm2D(vec2 p) {
    float v = 0.0;
    float amp = 0.5;
    mat2 rot = mat2(vec2(0.8, 0.6), vec2(-0.6, 0.8));
    v += amp * smooth_noise2D(p); p = rot * p * 2.03; amp *= 0.5;
    v += amp * smooth_noise2D(p); p = rot * p * 2.01; amp *= 0.5;
    v += amp * smooth_noise2D(p);
    return v;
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

// Procedural geological heightfield for analytical micro-normal perturbation (rock strata, fractures, scree)
float rock_relief_height(vec3 p, vec3 tri_w) {
    float warp = smooth_noise2D(p.xz * 0.14) * 2.4;
    float strata = sin(p.y * 2.2 + warp) * 0.40 + sin(p.y * 5.6 + warp * 1.4) * 0.16;
    float grain_x = smooth_noise2D(p.zy * 1.35) * 0.65 + smooth_noise2D(p.zy * 3.8) * 0.35;
    float grain_y = smooth_noise2D(p.xz * 1.35) * 0.65 + smooth_noise2D(p.xz * 3.8) * 0.35;
    float grain_z = smooth_noise2D(p.xy * 1.35) * 0.65 + smooth_noise2D(p.xy * 3.8) * 0.35;
    float grain = grain_x * tri_w.x + grain_y * tri_w.y + grain_z * tri_w.z;
    // Sharp angular rock fracture fold
    float fracture = abs(grain - 0.5) * 2.0;
    return strata * 0.36 + grain * 0.42 - fracture * 0.28;
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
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

    // Core-authoritative continuous material weights for Dual Contouring (100% sim-driven, zero RGB guessing!)
    float core_soil_w = is_dual_contour ? clamp(-v_uv.x - 2000.0, 0.0, 1.0) : 0.0;
    float core_turf_w = is_dual_contour ? clamp(-v_uv.y - 2000.0, 0.0, 1.0) : 0.0;
    float core_rock_w = is_dual_contour ? clamp(v_uv2.y, 0.0, 1.0) : 0.0;
    float core_ore_w  = is_dual_contour ? clamp(v_uv2.y - 1.0, 0.0, 1.0) : 0.0;
    float core_sediment_snow_w = is_dual_contour ? clamp(1.0 - core_soil_w - core_rock_w, 0.0, 1.0) : 0.0;

    // Legacy RGB classification ONLY for GreedyVoxelMesher / architectural blocks (never misclassifying Core rock on DC!)
    bool is_wood = (!is_dual_contour) && (v_vertex_color.r > 0.50 && v_vertex_color.g > 0.35 && v_vertex_color.b > 0.20 && v_vertex_color.b < 0.35 && v_vertex_color.r > v_vertex_color.g * 1.25);
    bool is_adamantine = (v_vertex_color.b > 0.85 && v_vertex_color.g > 0.80 && v_vertex_color.r < 0.25);
    bool is_soil = is_dual_contour
        ? (core_soil_w > 0.5)
        : (v_vertex_color.r > 0.15 && v_vertex_color.r > v_vertex_color.b * 1.05 && v_vertex_color.g > v_vertex_color.b * 0.95);
    bool is_peat = (is_soil && v_vertex_color.r < 0.35 && v_vertex_color.g < 0.26);
    bool is_clay = (is_soil && v_vertex_color.r > 0.58 && v_vertex_color.g < 0.45);
    bool is_bioluminescent = (v_vertex_color.a > 0.02);
    bool is_subterranean = (v_world_position.y < 14.0);

    // Mineral Ores & Gems: strictly gated on Core ore/gem channel for Dual Contouring (eliminates false opal/rainbow on chalk/snow!)
    bool allow_ore_fx = (!is_dual_contour) || (core_ore_w > 0.5);
    bool is_gold_ore = allow_ore_fx && (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.75 && v_vertex_color.b < 0.35);
    bool is_malachite = allow_ore_fx && (v_vertex_color.g > 0.60 && v_vertex_color.r < 0.30 && v_vertex_color.b > 0.30 && v_vertex_color.b < 0.55);
    bool is_hematite = allow_ore_fx && (v_vertex_color.r > 0.48 && v_vertex_color.g < 0.26 && v_vertex_color.b < 0.25);
    bool is_cassiterite = allow_ore_fx && (!is_soil && v_vertex_color.r > 0.30 && v_vertex_color.r < 0.40 && v_vertex_color.g > 0.25 && v_vertex_color.g < 0.35 && v_vertex_color.b < 0.30);
    bool is_diamond = allow_ore_fx && (v_vertex_color.b > 0.92 && v_vertex_color.g > 0.90 && v_vertex_color.r < 0.82 && (v_vertex_color.b - v_vertex_color.r) > 0.15);
    bool is_opal = allow_ore_fx && (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.88 && v_vertex_color.b > 0.90 && abs(v_vertex_color.r - v_vertex_color.g) < 0.04);
    bool is_obsidian = (!is_soil && v_vertex_color.r < 0.15 && v_vertex_color.g < 0.15 && v_vertex_color.b < 0.18);
    bool is_lapis_lazuli = allow_ore_fx && (v_vertex_color.b > 0.65 && v_vertex_color.r < 0.25 && v_vertex_color.g < 0.35);

    float mat_roughness = 0.85;
    float mat_metallic = 0.04;
    float mat_emission = 0.0;
    float bump_strength = 0.0;

    // Continuous Physical Sliders decoded from UV2:
    float moisture = clamp(v_uv2.x, 0.0, 1.0);
    float flora_growth_raw = is_dual_contour ? core_turf_w : (floor(v_uv2.y) / 255.0);
    float gravel = is_dual_contour ? 0.0 : clamp(fract(v_uv2.y), 0.0, 1.0);
    float flora_growth = (has_grass_turf && !is_architectural) ? (flora_growth_raw > 0.001 ? flora_growth_raw : 0.85) : 0.0;

    // Coarse Aggregate Gravel blending on Greedy soil (Contrast-preserving height-blend)
    if (!is_dual_contour && is_soil && !is_architectural && gravel > 0.01) {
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
    float surface_specular = mix(0.14, 0.74, moisture);

    // -------------------------------------------------------------------------
    // SIM-DRIVEN NATURAL TERRAIN SHADING (100% Core-Material Grounded!)
    // Architectural buildings (is_architectural) are completely excluded and retain crisp masonry!
    // -------------------------------------------------------------------------
    if (is_dual_contour && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.05) {
        vec3 tri_w = triplanar_weights(world_n);
        float tri_macro = triplanar_fbm(v_world_position, tri_w, 0.065);
        float tri_mid   = triplanar_fbm(v_world_position, tri_w, 0.28);
        float fine_grain = smooth_noise2D(v_world_position.xz * 3.8 + vec2(v_world_position.y * 1.7, 5.3));

        // Organic FBM edge jitter breaks up triangle-boundary material transitions seamlessly
        float border_jitter = (tri_mid - 0.5) * 0.26;
        float w_rock = clamp(core_rock_w + border_jitter * step(0.01, core_rock_w) * step(core_rock_w, 0.99), 0.0, 1.0);
        float w_soil = clamp(core_soil_w - border_jitter * step(0.01, core_soil_w) * step(core_soil_w, 0.99), 0.0, 1.0);
        float w_sedsnow = clamp(core_sediment_snow_w, 0.0, 1.0);
        float w_sum = max(w_rock + w_soil + w_sedsnow, 0.0001);
        w_rock /= w_sum;
        w_soil /= w_sum;
        w_sedsnow /= w_sum;

        // 1. CORE SOIL: Lush Natural Meadow Grass <-> Root Loam, Forest Moss & Talus Scree Apron
        // (Strictly renders as Soil/Grass/Moss — NEVER fakes cliff rock over Core Soil!)
        float macro_meadow = terrain_fbm2D(v_world_position.xz * 0.042);
        float mid_tuft = terrain_fbm2D(v_world_position.xz * 0.30 + vec2(11.3, 4.7));
        vec3 grass_shad = vec3(0.11, 0.26, 0.09);
        vec3 grass_mid  = vec3(0.18, 0.37, 0.12);
        vec3 grass_warm = vec3(0.32, 0.45, 0.15);
        vec3 lush_grass = mix(grass_shad, grass_mid, smoothstep(0.18, 0.65, macro_meadow));
        lush_grass = mix(lush_grass, grass_warm, smoothstep(0.45, 0.88, macro_meadow * 0.6 + mid_tuft * 0.4));
        lush_grass *= (0.90 + fine_grain * 0.16);

        float dirt_clod = triplanar_fbm(v_world_position, tri_w, 0.62);
        vec3 soil_base_tint = clamp(base_color, vec3(0.16, 0.12, 0.08), vec3(0.66, 0.48, 0.32));
        vec3 earth_loam = mix(soil_base_tint * 0.72, soil_base_tint * 1.16, dirt_clod);
        vec3 deep_moss = mix(vec3(0.12, 0.24, 0.09), vec3(0.22, 0.33, 0.12), mid_tuft);
        float moss_patch = smoothstep(0.40, 0.76, terrain_fbm2D(v_world_position.xz * 0.24 + vec2(v_world_position.y * 0.22)));
        vec3 slope_earth_moss = mix(earth_loam, deep_moss, moss_patch * 0.56);

        // Authentic talus scree / gravel transition apron where Core Soil physically borders Core Bedrock
        float scree_border = clamp(w_soil * w_rock * 4.0, 0.0, 1.0);
        float pebble_speck = smooth_noise2D(v_world_position.xz * 4.8 + vec2(v_world_position.y * 3.1));
        vec3 scree_col = mix(vec3(0.34, 0.31, 0.28), vec3(0.52, 0.49, 0.45), pebble_speck);
        slope_earth_moss = mix(slope_earth_moss, scree_col, scree_border * 0.72);

        float turf_w = clamp(core_turf_w + (mid_tuft - 0.5) * 0.22, 0.0, 1.0);
        turf_w = smoothstep(0.12, 0.78, turf_w) * (1.0 - scree_border * 0.85);
        vec3 soil_final = mix(slope_earth_moss, lush_grass, turf_w);
        soil_final *= (1.0 - (0.36 * moisture));

        // 2. CORE BEDROCK: Authentic DF Host Rock Albedo calibrated to physical linear PBR reflectance
        // (Converts sRGB-bright VoxelColorPalette rock hues into realistic weathered outdoor stone reflectance ~0.12-0.40
        // so Limestone/Sandstone/Granite/Dolomite look like dramatic stone cliffs, never bleached concrete or snow!)
        vec3 phys_rock_albedo = pow(clamp(base_color, vec3(0.08), vec3(0.86)), vec3(1.90)) * 0.72;
        // Subtle natural mineral grounding blends slight cool slate weathering into overly pale chalk/limestone beds
        phys_rock_albedo = mix(phys_rock_albedo, vec3(0.24, 0.23, 0.21), 0.22);

        float strata_warp = terrain_fbm2D(v_world_position.xz * 0.08) * 3.6;
        float strata_wave = sin(v_world_position.y * 2.1 + strata_warp);
        float strata_fine = sin(v_world_position.y * 5.8 + strata_warp * 1.4);
        float strata_band = smoothstep(-0.30, 0.38, strata_wave);

        vec3 rock_dark = phys_rock_albedo * 0.48;
        vec3 rock_mid  = phys_rock_albedo * 0.88;
        vec3 rock_lite = min(phys_rock_albedo * 1.24 + vec3(0.03, 0.025, 0.02), vec3(0.46, 0.44, 0.40));
        vec3 rock_col = mix(rock_dark, rock_mid, smoothstep(0.18, 0.78, tri_mid));
        rock_col = mix(rock_col, rock_lite, strata_band * 0.45);
        rock_col *= (0.90 + strata_fine * 0.10);

        // Tectonic fracture joints & dark crevice ambient occlusion
        float joint_a = abs(triplanar_fbm(v_world_position + vec3(3.7, 0.0, 1.9), tri_w, 0.48) - 0.5) * 2.0;
        float crevice = 1.0 - smoothstep(0.0, 0.15, joint_a);
        rock_col *= mix(1.0, 0.50, crevice);

        // Sheltered alpine/forest moss & lichen clinging ONLY to flat horizontal weathered rock shelves
        float ny = world_n.y;
        float ledge_moss = smoothstep(0.86, 0.96, ny) * smoothstep(0.46, 0.78, mid_tuft)
                         * smoothstep(58.0, 62.0, v_world_position.y) * (1.0 - smoothstep(106.0, 118.0, v_world_position.y));
        rock_col = mix(rock_col, vec3(0.14, 0.25, 0.10), ledge_moss * 0.45);
        rock_col *= (1.0 - (0.30 * moisture));

        // 3. CORE SAND / ALPINE SNOW / GLACIAL ICE (Calibrated physical PBR reflectance, zero opal glitch!)
        bool is_cool_snow = (base_color.b >= base_color.r * 0.98 && base_color.g > 0.70);
        vec3 sed_snow_col;
        float sed_rough;
        if (is_cool_snow) {
            float snow_drift = smooth_noise2D(v_world_position.xz * 0.45 + vec2(v_world_position.y * 0.3));
            sed_snow_col = mix(vec3(0.68, 0.75, 0.85), vec3(0.88, 0.91, 0.95), smoothstep(0.2, 0.8, snow_drift));
            sed_rough = 0.78;
        } else {
            // Warm natural coastal & desert sand with subtle wind/wave ripples + shoreline pebble shingle
            float ripple = sin(v_world_position.x * 2.4 + v_world_position.z * 1.9 + tri_macro * 3.0) * 0.5 + 0.5;
            vec3 dry_sand = mix(vec3(0.38, 0.32, 0.21), vec3(0.50, 0.42, 0.28), ripple * 0.45 + fine_grain * 0.55);
            vec3 wet_sand = dry_sand * 0.52;
            sed_snow_col = mix(dry_sand, wet_sand, moisture);
            sed_rough = mix(0.88, 0.22, moisture * moisture);
        }

        // Composite final Core-authoritative terrain surface
        base_color = soil_final * w_soil + rock_col * w_rock + sed_snow_col * w_sedsnow;
        mat_roughness = (mix(0.86, 0.24, moisture * moisture) * w_soil) + (mix(0.92, 0.45, moisture) * w_rock) + (sed_rough * w_sedsnow);

        // Analytical micro-normal bump strength weighted strictly by Core material class
        bump_strength = (w_rock * 0.36) + (w_soil * mix(0.18, 0.06, turf_w)) + (w_sedsnow * 0.05);
    }
    else if (!is_architectural && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.05) {
        // Fallback shading path for GreedyVoxelMesher organic terrain mode
        float ny = world_n.y;
        float macro_meadow = terrain_fbm2D(v_world_position.xz * 0.045);
        float mid_tuft = terrain_fbm2D(v_world_position.xz * 0.32 + vec2(11.3, 4.7));
        if (is_soil || has_grass_turf) {
            vec3 lush_grass = mix(vec3(0.12, 0.28, 0.10), vec3(0.28, 0.44, 0.15), macro_meadow * 0.65 + mid_tuft * 0.35);
            vec3 earth_loam = mix(vec3(0.28, 0.21, 0.14), vec3(0.44, 0.34, 0.22), mid_tuft);
            float grass_w = has_grass_turf ? (smoothstep(0.73, 0.88, ny) * smoothstep(0.08, 0.65, flora_growth)) : 0.0;
            base_color = mix(earth_loam, lush_grass, grass_w);
            mat_roughness = 0.88;
        } else {
            vec3 tri_w = triplanar_weights(world_n);
            float rock_fbm = triplanar_fbm(v_world_position, tri_w, 0.24);
            base_color = mix(base_color * 0.72, base_color * 1.05, rock_fbm);
            mat_roughness = 0.93;
        }
    }
    else if (!is_architectural && abs(v_normal.y) < 0.7 && !is_wood && !is_adamantine && !is_bioluminescent) {
        // Subterranean rock cliff strata banding without surface grass fringe
        float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
        float strata_band = smoothstep(-0.2, 0.2, strata);
        vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
        base_color = mix(base_color, base_color * strata_tint, 0.40);
    }

    // 2b. Embedded Crystalline Mineral & Ore Vein Flecks (Scenario 10 Ingestion)
    if (is_gold_ore || is_malachite || is_hematite || is_cassiterite || is_diamond || is_opal || is_obsidian || is_lapis_lazuli) {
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
    if (is_architectural || is_wood || is_adamantine) {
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
    if (!is_architectural && !is_dual_contour && !is_soil && abs(v_normal.y) < 0.7) {
        // Subtle vertical joint fractures and natural rock cleavage fissures (eliminates artificial brick tiling)
        float joint_noise = sin(v_world_position.x * 1.8 + v_world_position.z * 1.4) * 
                            cos(v_world_position.y * 0.35 + v_world_position.x * 0.6);
        float fissure = smoothstep(0.80, 0.96, joint_noise);
        base_color *= mix(1.0, 0.86, fissure);
    }

    // 4. Subtle Continuous Micro-Grain Noise (zero 1m integer floor() block patchwork on terrain!)
    if (is_architectural || is_wood || is_adamantine) {
        float grain = fract(sin(dot(floor(v_world_position), vec3(12.9898, 78.233, 45.164)) + dot(block_uv, vec2(26.65, 37.11))) * 43758.5453);
        base_color *= (0.93 + grain * 0.14);
    } else {
        float organic_grain = smooth_noise2D(v_world_position.xz * 2.8 + vec2(v_world_position.y * 1.3, v_world_position.y * 0.7));
        base_color *= (0.95 + organic_grain * 0.10);
    }

    // Hardware backface culling (cull_back) guarantees only front faces are rasterized.
    // Apply analytical triplanar micro-normal perturbation strictly on organic natural terrain
    // (0.0 on crisp architectural masonry/timber/metals).
    vec3 final_world_normal = world_n;
    if (bump_strength > 0.001) {
        vec3 tri_w_n = triplanar_weights(world_n);
        float eps = 0.06;
        float h0 = rock_relief_height(v_world_position, tri_w_n);
        vec3 dh = vec3(
            rock_relief_height(v_world_position + vec3(eps, 0.0, 0.0), tri_w_n) - h0,
            rock_relief_height(v_world_position + vec3(0.0, eps, 0.0), tri_w_n) - h0,
            rock_relief_height(v_world_position + vec3(0.0, 0.0, eps), tri_w_n) - h0
        ) / eps;
        vec3 tangent_grad = dh - world_n * dot(dh, world_n);
        final_world_normal = normalize(world_n - tangent_grad * bump_strength);
    }
    vec3 view_normal = (VIEW_MATRIX * vec4(final_world_normal, 0.0)).xyz;
    NORMAL = view_normal;

    // Continuous Chromatic Adaptation: pawns and terrain blend subtly into ambient palette
    vec3 adapted_albedo = mix(base_color, global_ambient_color.rgb, chromatic_adaptation * 0.3);
    ALBEDO = adapted_albedo;

    // Bioluminescence & Thermal Incandescent Glow encoded in Vertex Color Alpha
    float emission_strength = v_vertex_color.a * bioluminescence_boost + mat_emission;
    EMISSION = (mat_emission > 0.0 ? vec3(0.8, 0.95, 1.0) : base_color) * emission_strength;

    // Physical material surface response
    ROUGHNESS = mat_roughness;
    METALLIC = mat_metallic;
    SPECULAR = surface_specular;
}
