shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Tactical Voxel Stratigraphy, Procedural Texturing & Ore Readability Shader
// Law X Compliant: Discrete micro-voxel detail, hue-shifted ramps, 3:1 contrast,
// hydrological wetness coupling, crystalline ore matrix flecks, and Scenario 11 continuous physical sliders.

uniform vec4 global_ambient_color : source_color = vec4(0.2, 0.25, 0.35, 1.0);
uniform float chromatic_adaptation : hint_range(0.0, 1.0) = 0.0;
uniform float bioluminescence_boost : hint_range(0.0, 5.0) = 2.0;
uniform float u_slice_y = 256.0;
uniform float u_slice_cap_darkness : hint_range(0.0, 1.0) = 0.28;

// Hydrological & Moss Global Modulators
uniform float u_global_wetness_boost : hint_range(0.0, 2.0) = 1.0;
uniform float u_water_level_y = 12.0; // Water table reference

varying vec3 v_world_position;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;
varying vec2 v_uv2;

// Procedural hash functions for deterministic micro-noise
float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float hash31(vec3 p) {
    p = fract(p * vec3(123.34, 456.21, 789.92));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y * p.z);
}

// 2D Cellular Voronoi for mineral crystalline flecks and granular pebbles
vec2 cellular2d(vec2 P) {
    vec2 Pi = floor(P);
    vec2 Pf = fract(P);
    float minDist = 1.0;
    vec2 minPt = vec2(0.0);
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            vec2 lattice = vec2(float(x), float(y));
            vec2 offset = vec2(hash21(Pi + lattice), hash21(Pi + lattice + 33.1));
            vec2 cellPt = lattice + offset;
            float d = distance(cellPt, Pf);
            if (d < minDist) {
                minDist = d;
                minPt = offset;
            }
        }
    }
    return vec2(minDist, hash21(minPt));
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;
    v_uv2 = UV2;
}

void fragment() {
    // 1. Instantaneous GPU Z-Slice Cutaway Discard
    if (v_world_position.y > u_slice_y + 0.02) {
        discard;
    }

    vec3 base_color = v_vertex_color.rgb;
    bool has_grass_turf = (v_uv.x < -10.0);
    vec2 clean_uv = vec2(has_grass_turf ? (v_uv.x + 1000.0) : v_uv.x, v_uv.y);
    vec2 block_uv = fract(clean_uv);

    // Continuous Physical Sliders decoded from UV2 (Scenario 11 Architecture):
    // v_uv2.x: MoistureSlider [0.0 Bone Dry <-> 1.0 Saturated Mud]
    // v_uv2.y: Packed Flora Turf Growth (floor / 255.0) and Aggregate Gravel (fract)
    float moisture_slider = clamp(v_uv2.x, 0.0, 1.0);
    float flora_growth_raw = floor(v_uv2.y) / 255.0;
    float gravel_slider = clamp(fract(v_uv2.y), 0.0, 1.0);
    float turf_density = has_grass_turf ? (flora_growth_raw > 0.001 ? flora_growth_raw : 0.85) : 0.0;

    // Identify material types from vertex color and elevation
    bool is_subterranean = (v_world_position.y < 14.0);
    bool is_water = (base_color.b > 0.70 && base_color.r < 0.30 && base_color.g < 0.55);
    bool is_magma = (base_color.r > 0.85 && base_color.g > 0.25 && base_color.b < 0.15);

    // Material category heuristics based on vertex color
    bool is_soil = (base_color.r > 0.20 && base_color.r > base_color.b * 1.35 && base_color.b < 0.45 && base_color.g < base_color.r);
    bool is_peat = (is_soil && base_color.r < 0.35 && base_color.g < 0.26);
    bool is_clay = (is_soil && base_color.r > 0.60 && base_color.g < 0.45);
    bool is_loam = (is_soil && !is_peat && !is_clay);

    // Sedimentary & Metamorphic & Igneous Rocks
    bool is_limestone = (!is_soil && base_color.r > 0.70 && base_color.g > 0.68 && base_color.b > 0.60 && abs(base_color.r - base_color.g) < 0.08);
    bool is_sandstone = (!is_soil && base_color.r > 0.75 && base_color.g > 0.55 && base_color.b < 0.50);
    bool is_shale = (!is_soil && abs(base_color.r - base_color.g) < 0.05 && abs(base_color.g - base_color.b) < 0.06 && base_color.r > 0.40 && base_color.r < 0.55);
    bool is_granite = (!is_soil && base_color.r > 0.65 && base_color.g > 0.50 && base_color.b > 0.48 && base_color.r > base_color.g * 1.15);
    bool is_basalt = (!is_soil && base_color.r < 0.28 && base_color.g < 0.28 && base_color.b < 0.30);
    bool is_obsidian = (!is_soil && base_color.r < 0.15 && base_color.g < 0.15 && base_color.b < 0.18);

    // Mineral Ores & Gems
    bool is_gold_ore = (base_color.r > 0.88 && base_color.g > 0.75 && base_color.b < 0.35);
    bool is_malachite = (base_color.g > 0.60 && base_color.r < 0.30 && base_color.b > 0.30 && base_color.b < 0.55);
    bool is_hematite = (base_color.r > 0.48 && base_color.g < 0.26 && base_color.b < 0.25);
    bool is_cassiterite = (!is_soil && base_color.r > 0.30 && base_color.r < 0.40 && base_color.g > 0.25 && base_color.g < 0.35 && base_color.b < 0.30);
    bool is_diamond = (base_color.r > 0.75 && base_color.g > 0.88 && base_color.b > 0.90 && (base_color.b - base_color.r) > 0.10);
    bool is_opal = (base_color.r > 0.88 && base_color.g > 0.88 && base_color.b > 0.90 && abs(base_color.r - base_color.g) < 0.04);
    bool is_lapis_lazuli = (base_color.b > 0.65 && base_color.r < 0.25 && base_color.g < 0.35);

    float mat_roughness = 0.85;
    float mat_metallic = 0.04;
    float mat_emission = 0.0;

    // Coarse Aggregate Gravel blending on soil (Contrast-preserving height-blend: zero texture overlap)
    if (is_soil && gravel_slider > 0.01) {
        vec2 pebble_cell = cellular2d(block_uv * 16.0);
        float pebble_height = 1.0 - pebble_cell.x; // High at center of pebble
        float soil_height = hash21(floor(block_uv * 16.0)) * 0.35;
        
        // Height-blend scores: pebbles poke through soil without muddy overlap
        float score_soil = soil_height + (1.0 - gravel_slider) * 1.2;
        float score_pebble = pebble_height + gravel_slider * 1.2;
        float pebble_weight = clamp((score_pebble - score_soil + 0.12) / 0.24, 0.0, 1.0);
        
        vec3 pebble_color = mix(vec3(0.42, 0.40, 0.38), vec3(0.62, 0.60, 0.58), pebble_cell.y);
        base_color = mix(base_color, pebble_color, pebble_weight);
        mat_roughness = mix(mat_roughness, 0.95, pebble_weight);
    }

    // =========================================================================
    // 1. TRUE SOIL & ROCK STRATIGRAPHY (Continuous Sliders + Law X Ramps)
    // =========================================================================

    // A. Topsoil Turf (Continuous S-curve wear: bare dirt 0.0 <-> sprouts 0.3 <-> lush turf 1.0)
    if (v_normal.y > 0.7 && has_grass_turf && v_world_position.y <= u_slice_y - 0.05) {
        vec3 grass_warm_high = vec3(0.28, 0.62, 0.15); // Warm +H highlight
        vec3 grass_cool_mid  = vec3(0.18, 0.48, 0.12);
        vec3 grass_cool_shad = vec3(0.10, 0.32, 0.08); // Cool -H shadow
        float g_noise = hash21(floor(v_world_position.xz * 4.0));
        vec3 grass_tint = mix(grass_cool_mid, (g_noise > 0.5 ? grass_warm_high : grass_cool_shad), abs(g_noise - 0.5) * 1.5);

        // Smoothly blend between bare soil base and emerald grass turf based on continuous slider!
        float turf_blend = smoothstep(0.08, 0.65, turf_density);
        base_color = mix(base_color, grass_tint, turf_blend);
    }
    // B. Minecraft-Style Grass Side Fringe (Dynamic side fringe responding to turf growth)
    else if (abs(v_normal.y) < 0.7 && has_grass_turf && turf_density > 0.20 && fract(v_world_position.y) > 0.78 && v_world_position.y <= u_slice_y - 0.05) {
        vec3 fringe_grass = vec3(0.18, 0.48, 0.12);
        float fringe_weight = smoothstep(0.20, 0.70, turf_density);
        base_color = mix(base_color, fringe_grass, 0.85 * fringe_weight);
    }
    // C. Buried Subsoil Micro-Detail (Loam, Clay, Peat)
    else if (is_soil) {
        vec2 cell = cellular2d(block_uv * 8.0);
        if (is_clay) {
            // Slickenside shear planes: smooth clay clods with warm highlight
            float shear = sin(block_uv.x * 12.0 + block_uv.y * 8.0) * 0.5 + 0.5;
            vec3 clay_high = vec3(0.82, 0.52, 0.36);
            vec3 clay_shad = vec3(0.45, 0.25, 0.22);
            base_color = mix(clay_shad, clay_high, shear * 0.6 + cell.x * 0.4);
            mat_roughness = 0.65;
        } else if (is_peat) {
            // Dark fibrous organic detritus
            float fiber = hash21(floor(block_uv * 16.0));
            vec3 peat_high = vec3(0.38, 0.30, 0.20);
            vec3 peat_shad = vec3(0.16, 0.12, 0.10);
            base_color = mix(peat_shad, peat_high, fiber);
            mat_roughness = 0.92;
        } else {
            // Soil Loam: rich clods and micro-pebbles
            float clod = cell.x;
            vec3 loam_high = vec3(0.56, 0.40, 0.24);
            vec3 loam_shad = vec3(0.26, 0.16, 0.12);
            base_color = mix(loam_shad, loam_high, smoothstep(0.15, 0.85, clod));
        }
    }
    // D. Sedimentary Rock Bands & Foliated Metamorphic Strata
    else if (is_limestone || is_sandstone || is_shale) {
        float strata = sin(v_world_position.y * 3.14159 * 0.85 + sin(v_world_position.x * 0.15 + v_world_position.z * 0.15) * 1.2);
        float strata_band = smoothstep(-0.3, 0.3, strata);

        if (is_sandstone) {
            vec3 sand_high = vec3(0.95, 0.76, 0.52);
            vec3 sand_shad = vec3(0.60, 0.44, 0.36);
            base_color = mix(sand_shad, sand_high, strata_band * 0.7 + hash21(floor(block_uv * 8.0)) * 0.3);
        } else if (is_limestone) {
            vec3 lime_high = vec3(0.90, 0.87, 0.78);
            vec3 lime_shad = vec3(0.55, 0.52, 0.50);
            base_color = mix(lime_shad, lime_high, strata_band * 0.6 + hash21(floor(block_uv * 6.0)) * 0.4);
        } else {
            float sheet = fract(v_world_position.y * 8.0);
            base_color *= (sheet > 0.85 ? 0.75 : 1.05);
        }
    }
    // E. Deep Igneous Strata (Granite, Basalt, Obsidian)
    else if (is_granite || is_basalt || is_obsidian) {
        if (is_granite) {
            vec2 crystal = cellular2d(block_uv * 10.0);
            if (crystal.y < 0.25) {
                base_color = vec3(0.18, 0.18, 0.20); // Dark biotite mica flecks
            } else if (crystal.y < 0.60) {
                base_color = vec3(0.85, 0.70, 0.66); // Warm pink orthoclase feldspar
            } else {
                base_color = vec3(0.72, 0.74, 0.76); // Translucent quartz grains
            }
        } else if (is_obsidian) {
            float fracture = abs(sin(block_uv.x * 10.0 + block_uv.y * 14.0));
            base_color = mix(vec3(0.06, 0.06, 0.08), vec3(0.24, 0.24, 0.30), smoothstep(0.88, 0.98, fracture));
            mat_roughness = 0.12;
            mat_metallic = 0.18;
        } else {
            float vesicle = hash21(floor(block_uv * 12.0));
            base_color *= (vesicle < 0.18 ? 0.65 : 1.05);
            mat_roughness = 0.88;
        }
    }

    // =========================================================================
    // 2. MINERAL & ORE VEIN READABILITY (Embedded Crystalline Facets)
    // =========================================================================
    vec3 facet_normal_perturb = vec3(0.0);
    if (is_gold_ore || is_malachite || is_hematite || is_cassiterite || is_diamond || is_opal || is_obsidian || is_lapis_lazuli) {
        vec2 oreCell = cellular2d(block_uv * 12.0);
        float oreHash = oreCell.y;
        float oreDist = oreCell.x;

        if (is_gold_ore) {
            if (oreDist < 0.38) {
                // Isometric Cubic System: Stepped micro-terraces
                float stepU = floor(block_uv.x * 24.0) / 24.0;
                base_color = mix(vec3(0.95, 0.82, 0.20), vec3(1.0, 0.96, 0.55), oreHash);
                mat_metallic = 0.95;
                mat_roughness = 0.12;
                facet_normal_perturb = vec3((oreHash - 0.5) * 0.3, 0.0, (stepU - 0.5) * 0.4);
            } else {
                base_color = vec3(0.55, 0.50, 0.48); // Host rock matrix
                mat_metallic = 0.04;
                mat_roughness = 0.85;
            }
        } else if (is_malachite) {
            // Monoclinic System: Botryoidal radial fibrous micro-structure
            float malBands = sin((block_uv.x + block_uv.y) * 24.0 + oreHash * 6.0) * 0.5 + 0.5;
            if (oreDist < 0.55 || malBands > 0.50) {
                base_color = mix(vec3(0.12, 0.55, 0.30), vec3(0.35, 0.95, 0.60), malBands);
                mat_metallic = 0.35;
                mat_roughness = 0.25;
                facet_normal_perturb = vec3(cos(malBands * 6.28) * 0.35, 0.0, sin(malBands * 6.28) * 0.35);
            } else {
                base_color = vec3(0.65, 0.62, 0.58); // Host limestone matrix
            }
        } else if (is_hematite) {
            // Trigonal System: Specular tabular basal pinacoid {0001} mirror facets
            if (oreDist < 0.45) {
                base_color = mix(vec3(0.45, 0.15, 0.14), vec3(0.85, 0.35, 0.30), oreHash);
                mat_metallic = 0.85;
                mat_roughness = 0.16;
                facet_normal_perturb = vec3((oreHash - 0.5) * 0.4, 0.0, (fract(block_uv.y * 16.0) - 0.5) * 0.3);
            } else {
                base_color = vec3(0.38, 0.38, 0.40); // Host metamorphic schist matrix
            }
        } else if (is_cassiterite) {
            // Tetragonal System: Geniculate knee-twin facets (n=2.00)
            if (oreDist < 0.40) {
                base_color = mix(vec3(0.20, 0.16, 0.12), vec3(0.58, 0.48, 0.35), oreHash);
                mat_metallic = 0.72;
                mat_roughness = 0.18;
                facet_normal_perturb = vec3(0.35 * (oreHash > 0.5 ? 1.0 : -1.0), 0.0, 0.25);
            } else {
                base_color = vec3(0.68, 0.58, 0.55); // Host granite matrix
            }
        } else if (is_diamond) {
            // Isometric Octahedral System: Cleavage {111} at 54.74 deg tilt
            if (oreDist < 0.28) {
                base_color = mix(vec3(0.75, 0.92, 0.98), vec3(1.0, 1.0, 1.0), oreHash);
                mat_metallic = 0.10;
                mat_roughness = 0.03;
                mat_emission = 1.45; // Brilliant scintillation
                // 54.7 degree octahedral facet normal perturbation (1/sqrt(3) ~ 0.577)
                float sx = (oreHash > 0.5) ? 0.577 : -0.577;
                float sz = (fract(oreHash * 7.1) > 0.5) ? 0.577 : -0.577;
                facet_normal_perturb = vec3(sx, 0.0, sz);
            } else {
                base_color = vec3(0.28, 0.32, 0.34); // Host kimberlite pipe matrix
            }
        } else if (is_opal) {
            // Amorphous Photonic System: Sub-micron silica spheres with Bragg thin-film diffraction
            if (oreDist < 0.42) {
                float wave = fract(oreDist * 4.0 + dot(normalize(-v_world_position), v_normal) * 1.5 + oreHash);
                vec3 rainbow = 0.5 + 0.5 * cos(6.28318 * (wave + vec3(0.0, 0.33, 0.67)));
                base_color = mix(vec3(0.92, 0.92, 0.95), rainbow, 0.68);
                mat_metallic = 0.04;
                mat_roughness = 0.08;
                mat_emission = 0.45;
                facet_normal_perturb = vec3(sin(wave * 6.28) * 0.22, 0.0, cos(wave * 6.28) * 0.22);
            } else {
                base_color = vec3(0.78, 0.75, 0.72); // Host sandstone / ironstone matrix
            }
        } else if (is_obsidian) {
            // Amorphous Vitreous System: Conchoidal fracture ridges with razor-sharp specular curvature
            float ring = sin(oreDist * 48.0) * 0.5 + 0.5;
            base_color = mix(vec3(0.03, 0.03, 0.04), vec3(0.12, 0.12, 0.15), ring * 0.35);
            mat_metallic = 0.08;
            mat_roughness = 0.05;
            mat_emission = 0.10;
            facet_normal_perturb = vec3(cos(oreDist * 48.0) * 0.25, 0.0, sin(oreDist * 48.0) * 0.25);
        } else if (is_lapis_lazuli) {
            // Isometric Lazurite Matrix with Brass Pyrite Micro-Crystals and Calcite Veins
            if (oreDist < 0.22) {
                // Brass pyrite inclusions: high metallic specular reflectance
                base_color = mix(vec3(0.85, 0.72, 0.25), vec3(1.0, 0.90, 0.45), oreHash);
                mat_metallic = 0.85;
                mat_roughness = 0.12;
                mat_emission = 0.50;
                facet_normal_perturb = vec3((oreHash - 0.5) * 0.4, 0.0, (fract(block_uv.x * 20.0) - 0.5) * 0.35);
            } else if (oreHash > 0.84) {
                // Calcite white micro-veins
                base_color = vec3(0.90, 0.90, 0.92);
                mat_metallic = 0.02;
                mat_roughness = 0.55;
            } else {
                // Deep royal ultramarine lazurite matrix
                base_color = mix(vec3(0.06, 0.14, 0.62), vec3(0.10, 0.24, 0.78), oreDist);
                mat_metallic = 0.06;
                mat_roughness = 0.24;
            }
        }
    }

    // =========================================================================
    // 3. HYDROLOGICAL WETNESS & SUBTERRANEAN MOSS COUPLING (MoistureSlider Driven)
    // =========================================================================
    float dist_to_water_table = abs(v_world_position.y - u_water_level_y);
    float water_prox = clamp(1.0 - (dist_to_water_table / 3.0), 0.0, 1.0);
    // Dynamic wetness driven by continuous MoistureSlider or water proximity
    float wetness = clamp(max(moisture_slider, water_prox) * u_global_wetness_boost, 0.0, 1.0);
    vec3 ripple_normal_perturb = vec3(0.0);

    if (wetness > 0.02 && !is_water && !is_magma) {
        // Dynamic darkening: damp rock/soil darkens by up to 38%
        base_color *= (1.0 - 0.38 * wetness);
        // Specular dampness: roughness drops and wet specular reflection develops
        mat_roughness = mix(mat_roughness, 0.22, wetness);
        mat_metallic = mix(mat_metallic, 0.35, wetness * 0.6);

        // Dynamic Capillary Wetness Ripples on saturated surfaces (wetness > 0.35)
        if (wetness > 0.35) {
            float phase_x = (v_world_position.x + clean_uv.x) * 16.0 + TIME * 4.2;
            float phase_z = (v_world_position.z + clean_uv.y) * 16.0 + TIME * 5.1;
            float dEtaX = cos(phase_x) * 0.12 * (wetness - 0.35);
            float dEtaZ = sin(phase_z) * 0.12 * (wetness - 0.35);
            ripple_normal_perturb = vec3(dEtaX, 0.0, dEtaZ);
        }

        // Subterranean Bryophyte Moss: develops on damp surfaces exposed to cavern air
        if (wetness > 0.25 && abs(v_normal.y) < 0.85) {
            float moss_hash = hash31(floor(v_world_position * 2.0));
            float moss_factor = clamp((wetness - 0.25) / 0.75 * moss_hash * 1.4, 0.0, 1.0);
            vec3 velvety_moss = vec3(0.12, 0.44, 0.16); // Cool emerald bryophyte
            base_color = mix(base_color, velvety_moss, moss_factor * 0.75);
            mat_roughness = mix(mat_roughness, 0.90, moss_factor); // Velvety moss texture
        }
    }

    // Dark cap on sliced horizontal faces at slice level to reveal floorplans!
    if (v_normal.y > 0.8 && v_world_position.y > u_slice_y - 0.5) {
        base_color *= u_slice_cap_darkness;
    }

    // --- Tactile Voxel Shading: Grout Seams & Bevel Chamfers ---
    vec2 edge_dist = min(block_uv, 1.0 - block_uv);
    float min_edge = min(edge_dist.x, edge_dist.y);

    float grout = smoothstep(0.0, 0.040, min_edge);
    base_color *= mix(0.70, 1.0, grout);

    float bevel_shade = smoothstep(0.040, 0.15, min_edge);
    base_color *= mix(0.85, 1.0, bevel_shade);

    // Compute perturbed world normal combining base normal, crystalline facets, and capillary ripples
    vec3 combined_world_normal = normalize(v_normal + facet_normal_perturb + ripple_normal_perturb);
    vec3 view_normal = (VIEW_MATRIX * vec4(combined_world_normal, 0.0)).xyz;
    NORMAL = view_normal;

    vec3 adapted_albedo = mix(base_color, global_ambient_color.rgb, chromatic_adaptation * 0.3);
    ALBEDO = adapted_albedo;

    float emission_strength = v_vertex_color.a * bioluminescence_boost + mat_emission;
    EMISSION = (mat_emission > 0.0 ? vec3(0.8, 0.95, 1.0) : base_color) * emission_strength;

    ROUGHNESS = mat_roughness;
    METALLIC = mat_metallic;
}
