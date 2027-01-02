shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, diffuse_burley;

// Project Chimera — Multi-State 1-Texture Light-Glyphs & Ground-Projected 14-Shell Parallax Grass
// REQ-PRES-07 / REQ_VECTOR_GRAPHICS_AND_SDF.md §5.1-5.2
//
// Evaluates a single packed RGBA Light-Glyph texture (u_glyph_tex):
//   R: Dormant grass/moss & carved Dwarven rune base silhouette
//   G: Mana-Active glowing Dwarven rune & crystal shoot harmonic
//   B: Corrupted spore-vein & thorny bramble harmonic
//   A: Height-parallax field (0..1)
//
// Steps 14 parallax shells along the view-tangent ray with wind sway, blade tip taper,
// rune glow bleed, and distance fade with zero grass polygons.

uniform sampler2D u_glyph_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 u_state_weights = vec3(0.82, 0.14, 0.04); // x=Dormant, y=Mana-Pulse, z=Corrupted
uniform float u_sim_time = 0.0;
uniform vec3 u_hero_pos = vec3(0.0);
uniform vec2 u_wind_dir = vec2(0.85, 0.52);
uniform float u_wind_strength : hint_range(0.0, 3.0) = 0.90;
uniform float u_uv_scale = 5.6;
uniform vec2 u_uv_offset = vec2(0.0);
uniform float u_shell_height : hint_range(0.02, 0.65) = 0.24;
uniform float u_patch_radius = 14.0;
uniform float u_fade_start = 15.0;
uniform float u_fade_end = 26.0;
uniform float u_slice_y = 256.0;
uniform float u_is_radial = 0.0;

varying vec3 v_world_pos;
varying vec3 v_local_pos;
varying vec3 v_world_normal;
varying vec3 v_world_tangent;
varying vec3 v_world_binormal;

const int SHELL_COUNT = 14;

void vertex() {
    v_local_pos = VERTEX;
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    v_world_tangent = normalize((MODEL_MATRIX * vec4(TANGENT, 0.0)).xyz);
    v_world_binormal = normalize((MODEL_MATRIX * vec4(BINORMAL, 0.0)).xyz);
}

void fragment() {
    if (u_is_radial < 0.5 && u_slice_y < 200.0 && v_world_pos.y > u_slice_y + 0.08) {
        discard;
    }

    float cam_dist = distance(v_world_pos, CAMERA_POSITION_WORLD);
    float dist_fade = 1.0 - smoothstep(u_fade_start, max(u_fade_start + 0.1, u_fade_end), cam_dist);
    float edge_r = length(v_local_pos.xz) / max(u_patch_radius, 0.1);
    float radial_fade = 1.0 - smoothstep(0.55, 0.98, edge_r);
    float patch_vis = dist_fade * radial_fade;
    if (patch_vis <= 0.005) {
        discard;
    }

    // Normalize the 3 orthogonal Light-Glyph state weights (Dormant / Mana-Pulse / Corrupted)
    vec3 w_raw = max(u_state_weights, vec3(0.0));
    float w_sum = w_raw.x + w_raw.y + w_raw.z;
    vec3 w = w_sum > 1e-4 ? (w_raw / w_sum) : vec3(1.0, 0.0, 0.0);

    // View-tangent ray direction projected onto the ground plane
    vec3 view_vec = normalize(CAMERA_POSITION_WORLD - v_world_pos);
    float vn = max(abs(dot(view_vec, v_world_normal)), 0.24);
    vec2 view_tan = vec2(dot(view_vec, v_world_tangent), dot(view_vec, v_world_binormal)) / vn;
    float vt_len = length(view_tan);
    if (vt_len > 1.75) {
        view_tan *= (1.75 / vt_len);
    }

    vec2 base_uv = (UV - vec2(0.5)) * u_uv_scale + u_uv_offset;
    vec4 base_glyph = texture(u_glyph_tex, base_uv);

    // Harmonic pulse beats for Mana-Active Dwarven runes and Corrupted spore-veins
    float mana_beat = 0.68 + 0.32 * sin(u_sim_time * 3.14159 + (base_uv.x + base_uv.y) * 1.4);
    float corrupt_beat = 0.72 + 0.28 * cos(u_sim_time * 2.25 - base_uv.x * 1.9);

    // Subtle hero step parting around feet in tangent UV space
    vec3 hero_delta = v_world_pos - u_hero_pos;
    float hero_dist = length(hero_delta);
    float hero_aura = 1.0 - smoothstep(0.45, 2.6, hero_dist);
    vec2 hero_tan = vec2(dot(hero_delta, v_world_tangent), dot(hero_delta, v_world_binormal));
    float ht_len = length(hero_tan);
    vec2 foot_part = ht_len > 1e-4 ? (hero_tan / ht_len) * (hero_aura * 0.05) : vec2(0.0);

    vec2 wind_dir = dot(u_wind_dir, u_wind_dir) > 1e-5 ? normalize(u_wind_dir) : vec2(0.85, 0.52);

    // Base ground-moss & rune silhouette before shell accumulation
    float base_moss = base_glyph.r * (0.45 + 0.55 * w.x);
    float base_mana_rune = smoothstep(0.38, 0.86, base_glyph.g) * w.y * mana_beat;
    float base_corrupt_vein = smoothstep(0.40, 0.88, base_glyph.b) * w.z * corrupt_beat;

    vec3 accum_albedo = mix(vec3(0.08, 0.14, 0.07), vec3(0.14, 0.24, 0.11), base_moss);
    accum_albedo = mix(accum_albedo, vec3(0.09, 0.18, 0.22), w.y * 0.55);
    accum_albedo = mix(accum_albedo, vec3(0.16, 0.08, 0.14), w.z * 0.65);

    vec3 mana_glow_col = vec3(0.18, 0.88, 0.96);
    vec3 corrupt_glow_col = vec3(0.82, 0.22, 0.54);
    vec3 dormant_rune_col = vec3(0.28, 0.36, 0.32);

    vec3 rune_bleed_accum = dormant_rune_col * (smoothstep(0.45, 0.90, base_glyph.r) * w.x * 0.25)
        + mana_glow_col * (base_mana_rune * 0.85)
        + corrupt_glow_col * (base_corrupt_vein * 0.75);

    float grass_coverage = 0.0;
    float grass_height_hit = 0.0;
    vec3 grass_color = accum_albedo;

    // 14-shell ground-projected parallax grass (0 grass polygons)
    for (int s = 1; s <= SHELL_COUNT; s++) {
        float h = float(s) / 14.0;
        float sway_phase = sin(u_sim_time * (1.85 + u_wind_strength * 0.60) + (base_uv.x * 2.4 + base_uv.y * 1.9));
        vec2 sway_off = (wind_dir * (sway_phase * 0.032 * u_wind_strength) + foot_part) * (h * h);
        vec2 shell_uv = base_uv + view_tan * (u_shell_height * h) - sway_off;

        vec4 g_tex = texture(u_glyph_tex, shell_uv);

        // Orthogonal state tuft modulation from single packed RGBA glyph texture
        float state_density = w.x * g_tex.r + w.y * g_tex.g + w.z * g_tex.b;
        float blade_field = g_tex.a * (0.76 + 0.34 * state_density);

        // Blade tip taper: higher shells tighten the acceptance threshold
        float blade_threshold = 0.26 + h * 0.58;
        float rune_groove = w.y * smoothstep(0.52, 0.92, g_tex.g) + w.z * smoothstep(0.58, 0.94, g_tex.b) * 0.45;

        if (blade_field > blade_threshold && rune_groove < 0.55) {
            // Quantized 3-band stylized cel + vertical tip illumination
            float cel_band = h > 0.72 ? 1.0 : (h > 0.36 ? 0.72 : 0.48);
            float tip_ao = mix(0.42, 1.04, cel_band);

            vec3 col_dormant = mix(vec3(0.14, 0.28, 0.11), vec3(0.32, 0.56, 0.22), h);
            vec3 col_mana = mix(vec3(0.08, 0.34, 0.32), vec3(0.22, 0.86, 0.76) * (0.85 + 0.25 * mana_beat), h);
            vec3 col_corrupt = mix(vec3(0.18, 0.08, 0.14), vec3(0.54, 0.18, 0.38) * (0.85 + 0.20 * corrupt_beat), h);

            vec3 shell_col = (col_dormant * w.x + col_mana * w.y + col_corrupt * w.z) * tip_ao;

            // Rune glow bleed onto lower grass blades
            float bleed_w = (1.0 - h * 0.65) * 0.55;
            shell_col += (mana_glow_col * (g_tex.g * w.y * mana_beat) + corrupt_glow_col * (g_tex.b * w.z * corrupt_beat)) * bleed_w;

            grass_color = shell_col;
            grass_coverage = max(grass_coverage, smoothstep(blade_threshold, blade_threshold + 0.14, blade_field));
            grass_height_hit = h;
        } else if (rune_groove > 0.40 && s <= 7) {
            float shell_bleed = (1.0 - float(s) / 8.0) * 0.36;
            rune_bleed_accum += mana_glow_col * (g_tex.g * w.y * mana_beat * shell_bleed)
                + corrupt_glow_col * (g_tex.b * w.z * corrupt_beat * shell_bleed);
        }
    }

    float rune_alpha = clamp(base_mana_rune * 0.88 + base_corrupt_vein * 0.78 + base_moss * w.x * 0.22, 0.0, 0.92);
    float combined_alpha = max(grass_coverage * 0.92, rune_alpha) * patch_vis;
    if (combined_alpha <= 0.01) {
        discard;
    }

    vec3 final_albedo = mix(accum_albedo, grass_color, grass_coverage);
    vec3 final_emission = rune_bleed_accum * mix(1.0, 0.42, grass_coverage * grass_height_hit) * patch_vis;
    // Slight hero-proximity arcane resonance pulse on Dwarven runes
    final_emission *= (1.0 + hero_aura * 0.35 * (w.y + w.z));

    ALBEDO = final_albedo;
    EMISSION = final_emission;
    ROUGHNESS = mix(0.84, 0.52, grass_height_hit * 0.6 + w.y * 0.35);
    SPECULAR = mix(0.14, 0.32, w.y * 0.6);
    ALPHA = combined_alpha;
}
