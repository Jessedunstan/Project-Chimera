// Project Chimera - Shared 4-Layer Bump-Mapping & Vector-Math LOD Helpers
// 1. Distance & grazing-angle skip (`bump_lod_weight`)
// 2. Nyquist screen-space footprint anti-aliasing (`nyquist_bump_fade`)
// 3. Mid-range 1-tap dFdx/dFdy screen-space height gradients (`bump_screen_space_grad`, `bump_screen_space_grad_2d`)

float bump_lod_weight(vec3 world_pos, vec3 cam_pos, vec3 normal_view, vec3 view_dir, float full_dist, float fade_dist) {
    float dist = distance(world_pos, cam_pos);
    float ndotv = abs(dot(normal_view, view_dir));
    if (dist > fade_dist || ndotv < 0.06) {
        return 0.0;
    }
    float dist_w = 1.0 - smoothstep(full_dist, max(full_dist + 0.001, fade_dist), dist);
    float angle_w = smoothstep(0.06, 0.16, ndotv);
    return dist_w * angle_w;
}

// Compute pixel footprint in uniform control flow to fade out sub-pixel procedural noise before Nyquist aliasing.
float nyquist_bump_fade(vec3 sample_pos, float max_footprint) {
    float footprint = length(fwidth(sample_pos));
    return 1.0 - smoothstep(max_footprint * 0.45, max(max_footprint, 0.0001), footprint);
}

// 1-tap screen-space heightfield tangent gradient (Mikkelsen 2010).
// Pass dPdx = dFdx(world_pos) and dPdy = dFdy(world_pos) sampled in uniform control flow.
vec3 bump_screen_space_grad(float h0, vec3 world_n, vec3 dPdx, vec3 dPdy, float max_len) {
    float dhdx = dFdx(h0);
    float dhdy = dFdy(h0);
    vec3 r1 = cross(dPdy, world_n);
    vec3 r2 = cross(world_n, dPdx);
    float det = dot(dPdx, r1);
    if (abs(det) < 1e-6) {
        return vec3(0.0);
    }
    vec3 grad = (dhdx * r1 + dhdy * r2) / det;
    float g_len = length(grad);
    if (g_len > max_len) {
        grad *= (max_len / g_len);
    }
    return grad;
}

// 1-tap 2D (XZ) screen-space heightfield gradient via 2x2 Jacobian inverse.
// Pass dPdx = dFdx(world_xz) and dPdy = dFdy(world_xz) sampled in uniform control flow.
vec2 bump_screen_space_grad_2d(float h0, vec2 dPdx, vec2 dPdy, float max_len) {
    float dhdx = dFdx(h0);
    float dhdy = dFdy(h0);
    float det = dPdx.x * dPdy.y - dPdx.y * dPdy.x;
    if (abs(det) < 1e-6) {
        return vec2(0.0);
    }
    vec2 grad = vec2(dhdx * dPdy.y - dhdy * dPdx.y, -dhdx * dPdy.x + dhdy * dPdx.x) / det;
    float g_len = length(grad);
    if (g_len > max_len) {
        grad *= (max_len / g_len);
    }
    return grad;
}

// Deterministic hash without sine for canopy light-glyphs & grass self-shadowing (zero texture reads).
float glyph_hash31(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}

float glyph_fast_noise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    vec3 u = f * f * (3.0 - 2.0 * f);
    float n000 = glyph_hash31(i);
    float n100 = glyph_hash31(i + vec3(1.0, 0.0, 0.0));
    float n010 = glyph_hash31(i + vec3(0.0, 1.0, 0.0));
    float n110 = glyph_hash31(i + vec3(1.0, 1.0, 0.0));
    float n001 = glyph_hash31(i + vec3(0.0, 0.0, 1.0));
    float n101 = glyph_hash31(i + vec3(1.0, 0.0, 1.0));
    float n011 = glyph_hash31(i + vec3(0.0, 1.0, 1.0));
    float n111 = glyph_hash31(i + vec3(1.0, 1.0, 1.0));
    float nx00 = mix(n000, n100, u.x);
    float nx10 = mix(n010, n110, u.x);
    float nx01 = mix(n001, n101, u.x);
    float nx11 = mix(n011, n111, u.x);
    return mix(mix(nx00, nx10, u.y), mix(nx01, nx11, u.y), u.z);
}

// Fast 2-octave value-noise + trig-lattice canopy/bough dappled light-glyph projection along sun ray (zero shadow-map draw calls).
// Returns dappled sunbeams & soft tree-crown shadows in [0.28..1.12] (1.0 when forest_density == 0).
float eval_canopy_light_glyph(vec3 world_pos, vec3 sun_dir, float forest_density) {
    float dens = clamp(forest_density, 0.0, 1.0);
    if (dens <= 0.001) {
        return 1.0;
    }
    vec3 s_dir = dot(sun_dir, sun_dir) > 1e-6 ? normalize(sun_dir) : vec3(0.0, 1.0, 0.0);
    vec3 ray_crown = world_pos - s_dir * 10.5;
    vec3 ray_bough = world_pos - s_dir * 4.6;
    vec3 ray_leaf  = world_pos - s_dir * 2.1;

    float n_crown = glyph_fast_noise3(ray_crown * 0.16);
    float n_leaf  = glyph_fast_noise3(ray_leaf * 0.95);
    vec3 b_p = ray_bough * 0.85 + vec3(n_crown * 2.1);
    float bough_trig = 0.5 + 0.166667 * (sin(b_p.x) * cos(b_p.y) + sin(b_p.y) * cos(b_p.z) + sin(b_p.z) * cos(b_p.x));

    float crown_occ = smoothstep(0.32, 0.72, n_crown);
    float bough_occ = smoothstep(0.36, 0.74, bough_trig * 0.55 + n_leaf * 0.45);
    float canopy_mask = clamp(crown_occ * 0.68 + bough_occ * 0.44, 0.0, 1.0);

    float gap_open = smoothstep(0.46, 0.78, (1.0 - bough_trig) * 0.55 + n_leaf * 0.55);
    float sunbeam_spot = smoothstep(0.62, 0.90, n_leaf) * crown_occ;

    float crown_shadow = mix(0.98, 0.28, canopy_mask * (1.0 - gap_open * 0.72));
    float dapple_beam = crown_shadow + sunbeam_spot * 0.24;
    return clamp(mix(1.0, dapple_beam, dens), 0.28, 1.12);
}

// Cheap height-field grass self-shadowing for 18..56m mid-range grass (zero extra shadow passes).
float eval_grass_mid_self_shadow(vec3 world_pos, vec3 sun_dir, float blade_h01) {
    float h01 = clamp(blade_h01, 0.0, 1.0);
    vec3 s_dir = dot(sun_dir, sun_dir) > 1e-6 ? normalize(sun_dir) : vec3(0.0, 1.0, 0.0);
    float c_here = glyph_fast_noise3(world_pos * 1.35);
    float c_sun  = glyph_fast_noise3((world_pos + s_dir * 0.48) * 1.35);
    float neighbor_occ = smoothstep(0.04, 0.52, c_sun - h01 * 0.65 + (c_sun - c_here) * 0.45);
    float depth_ao = mix(0.46, 1.0, smoothstep(0.0, 0.85, h01));
    return clamp(depth_ao * mix(1.0, 0.60, neighbor_occ * (1.0 - h01 * 0.55)), 0.42, 1.04);
}
