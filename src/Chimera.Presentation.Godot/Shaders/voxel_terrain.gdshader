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

    // Identify non-structural natural rock/soil materials vs construction timber/metals
    bool is_wood = (v_vertex_color.r > 0.50 && v_vertex_color.g > 0.35 && v_vertex_color.b > 0.20 && v_vertex_color.b < 0.35 && v_vertex_color.r > v_vertex_color.g * 1.25);
    bool is_adamantine = (v_vertex_color.b > 0.85 && v_vertex_color.g > 0.80 && v_vertex_color.r < 0.25);
    // Robust soil recognition for Loam, Sand, Clay, Silt, Peat, Humus (warm brownish/earth tones)
    bool is_soil = (v_vertex_color.r > 0.15 && v_vertex_color.r > v_vertex_color.b * 1.05 && v_vertex_color.g > v_vertex_color.b * 0.95);
    bool is_peat = (is_soil && v_vertex_color.r < 0.35 && v_vertex_color.g < 0.26);
    bool is_clay = (is_soil && v_vertex_color.r > 0.60 && v_vertex_color.g < 0.45);
    bool is_bioluminescent = (v_vertex_color.a > 0.02);
    bool is_subterranean = (v_world_position.y < 14.0);

    // Mineral Ores & Gems (Scenario 10 Law X Crystalline Readability)
    bool is_gold_ore = (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.75 && v_vertex_color.b < 0.35);
    bool is_malachite = (v_vertex_color.g > 0.60 && v_vertex_color.r < 0.30 && v_vertex_color.b > 0.30 && v_vertex_color.b < 0.55);
    bool is_hematite = (v_vertex_color.r > 0.48 && v_vertex_color.g < 0.26 && v_vertex_color.b < 0.25);
    bool is_cassiterite = (!is_soil && v_vertex_color.r > 0.30 && v_vertex_color.r < 0.40 && v_vertex_color.g > 0.25 && v_vertex_color.g < 0.35 && v_vertex_color.b < 0.30);
    bool is_diamond = (v_vertex_color.b > 0.92 && v_vertex_color.g > 0.90 && v_vertex_color.r < 0.82 && (v_vertex_color.b - v_vertex_color.r) > 0.15);
    bool is_opal = (v_vertex_color.r > 0.88 && v_vertex_color.g > 0.88 && v_vertex_color.b > 0.90 && abs(v_vertex_color.r - v_vertex_color.g) < 0.04);
    bool is_obsidian = (!is_soil && v_vertex_color.r < 0.15 && v_vertex_color.g < 0.15 && v_vertex_color.b < 0.18);
    bool is_lapis_lazuli = (v_vertex_color.b > 0.65 && v_vertex_color.r < 0.25 && v_vertex_color.g < 0.35);

    float mat_roughness = 0.85;
    float mat_metallic = 0.04;
    float mat_emission = 0.0;

    // Authoritative Grass Turf Flag encoded in negative UV.x by GreedyVoxelMesher:
    // ONLY true when the block is surface soil (Loam/Clay/Silt/Peat/Humus) AND the voxel at (X, Y+1, Z) is open air!
    // Buried dirt blocks underneath other blocks and Z-slice cap quads have v_uv.x >= 0.0 and render as pure dirt/rock!
    bool has_grass_turf = (v_uv.x < -10.0);
    vec2 clean_uv = vec2(has_grass_turf ? (v_uv.x + 1000.0) : v_uv.x, v_uv.y);
    vec2 block_uv = fract(clean_uv);

    // Continuous Physical Sliders decoded from UV2:
    // v_uv2.x: MoistureSlider [0.0 Bone Dry <-> 1.0 Saturated Mud]
    // v_uv2.y: Packed Flora Turf Growth (floor) and Aggregate Gravel (fract)
    float moisture = clamp(v_uv2.x, 0.0, 1.0);
    float flora_growth_raw = floor(v_uv2.y) / 255.0;
    float gravel = clamp(fract(v_uv2.y), 0.0, 1.0);
    float flora_growth = has_grass_turf ? (flora_growth_raw > 0.001 ? flora_growth_raw : 0.85) : 0.0;

    // Coarse Aggregate Gravel blending on soil (Contrast-preserving height-blend: zero texture overlap)
    if (is_soil && gravel > 0.01) {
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
    if (is_soil) {
        base_color *= (1.0 - (0.42 * moisture));
        mat_roughness = mix(mat_roughness, 0.16, moisture * moisture);
    }
    float surface_specular = mix(0.12, 0.78, moisture);

    // 1. Lush Emerald Meadow Grass on Upward-Facing Natural Topsoil (Continuous Smooth FBM, Zero 1m Pixel Blocks)
    float slope_grass_mask = smoothstep(0.52, 0.80, v_normal.y);
    if (slope_grass_mask > 0.01 && has_grass_turf && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean && v_world_position.y <= u_slice_y - 0.05) {
        vec3 grass_warm_high = vec3(0.32, 0.56, 0.16); // Sunlit meadow olive-emerald (+H warm)
        vec3 grass_cool_mid  = vec3(0.18, 0.44, 0.13); // Rich midland meadow
        vec3 grass_cool_shad = vec3(0.11, 0.31, 0.10); // Deep mossy shadow (-H cool)

        // Multi-scale continuous FBM: macro rolling meadow tone + mid tussock variation + fine organic blade micro-detail
        float macro_meadow = terrain_fbm2D(v_world_position.xz * 0.045);
        float mid_tuft = terrain_fbm2D(v_world_position.xz * 0.35 + vec2(11.3, 4.7));
        float fine_blade = smooth_noise2D(v_world_position.xz * 4.5 + vec2(3.1, 8.9));

        vec3 lush_grass = mix(grass_cool_shad, grass_cool_mid, smoothstep(0.20, 0.65, macro_meadow));
        lush_grass = mix(lush_grass, grass_warm_high, smoothstep(0.45, 0.88, macro_meadow * 0.6 + mid_tuft * 0.4));
        lush_grass *= (0.90 + fine_blade * 0.18);

        // Continuous S-curve blend with slope transition: lush turf on gentle crests -> earthy loam on steep slopes
        float turf_weight = smoothstep(0.08, 0.65, flora_growth) * slope_grass_mask;
        base_color = mix(base_color, lush_grass, turf_weight);
        mat_roughness = mix(mat_roughness, 0.90, turf_weight);
    }
    // 1b. Non-Turf Top Soil (Uncovered buried dirt, excavated trenches, mud silt paths)
    else if (v_normal.y > 0.7 && is_soil && !is_wood && !is_adamantine && !is_bioluminescent) {
        float dirt_clod = terrain_fbm2D(v_world_position.xz * 0.85);
        if (is_clay) {
            base_color = mix(vec3(0.45, 0.25, 0.22), vec3(0.76, 0.48, 0.34), dirt_clod);
            mat_roughness = 0.65;
        } else if (is_peat) {
            base_color = mix(vec3(0.24, 0.18, 0.12), vec3(0.38, 0.30, 0.20), dirt_clod);
            mat_roughness = 0.92;
        } else {
            base_color *= (0.86 + dirt_clod * 0.26);
        }
    }
    // 2. Organic Steep-Slope Soil & Cliff Transition (No sharp 1m grass stripes on smooth slopes)
    else if (abs(v_normal.y) <= 0.80 && !is_wood && !is_adamantine && !is_bioluminescent && !is_subterranean) {
        if (is_soil) {
            float dirt_clod = terrain_fbm2D(vec2(v_world_position.x + v_world_position.z, v_world_position.y) * 0.75);
            if (is_clay) {
                float shear = sin(v_world_position.x * 2.5 + v_world_position.y * 1.8) * 0.5 + 0.5;
                base_color = mix(vec3(0.45, 0.25, 0.22), vec3(0.76, 0.48, 0.34), shear * 0.5 + dirt_clod * 0.5);
                mat_roughness = 0.65;
            } else if (is_peat) {
                base_color = mix(vec3(0.24, 0.18, 0.12), vec3(0.38, 0.30, 0.20), dirt_clod);
                mat_roughness = 0.92;
            } else {
                base_color *= (0.86 + dirt_clod * 0.24);
            }
        } else {
            // Horizontal geological strata banding for sedimentary and metamorphic rock cliffs
            float strata = sin(v_world_position.y * 3.14159 * 0.75 + sin(v_world_position.x * 0.1 + v_world_position.z * 0.1) * 1.5);
            float strata_band = smoothstep(-0.2, 0.2, strata);
            vec3 strata_tint = mix(vec3(0.85, 0.80, 0.74), vec3(0.58, 0.54, 0.48), strata_band);
            base_color = mix(base_color, base_color * strata_tint, 0.40);
        }
    }
    else if (abs(v_normal.y) < 0.7 && !is_wood && !is_adamantine && !is_bioluminescent) {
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
    // Only crafted timber and worked metals display crisp 1m geometric grout seams and bevel chamfers.
    // Natural terrain (grass turf, loam, raw stone cliffs, sand) retains organic continuous surfaces with zero artificial grid lines.
    if (is_wood || is_adamantine) {
        vec2 edge_dist = min(block_uv, 1.0 - block_uv);
        float min_edge = min(edge_dist.x, edge_dist.y);

        // 1. Crisp Outer Grout Seam (Delineates crafted masonry/timber bricks)
        float grout = smoothstep(0.0, 0.045, min_edge);
        float grout_strength = 0.68;
        base_color *= mix(grout_strength, 1.0, grout);

        // 2. Tactile Chamfer Bevel: Directional edge shading gives 3D depth to flat block faces
        float bevel_shade = smoothstep(0.045, 0.16, min_edge);
        float bevel = mix(0.88, 1.0, bevel_shade);
        base_color *= bevel;
    }

    // 3. Natural Geological Rock Joint Striations on Cliff Faces
    if (!is_soil && abs(v_normal.y) < 0.7) {
        // Subtle vertical joint fractures and natural rock cleavage fissures (eliminates artificial brick tiling)
        float joint_noise = sin(v_world_position.x * 1.8 + v_world_position.z * 1.4) * 
                            cos(v_world_position.y * 0.35 + v_world_position.x * 0.6);
        float fissure = smoothstep(0.80, 0.96, joint_noise);
        base_color *= mix(1.0, 0.86, fissure);
    }

    // 4. Subtle Continuous Micro-Grain Noise (zero 1m integer floor() block patchwork!)
    if (is_wood || is_adamantine) {
        float grain = fract(sin(dot(floor(v_world_position), vec3(12.9898, 78.233, 45.164)) + dot(block_uv, vec2(26.65, 37.11))) * 43758.5453);
        base_color *= (0.94 + grain * 0.12);
    } else {
        float organic_grain = smooth_noise2D(v_world_position.xz * 2.8 + vec2(v_world_position.y * 1.3, v_world_position.y * 0.7));
        base_color *= (0.95 + organic_grain * 0.10);
    }

    // Hardware backface culling (cull_back) guarantees only front faces are rasterized
    vec3 view_normal = (VIEW_MATRIX * vec4(normalize(v_normal), 0.0)).xyz;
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
