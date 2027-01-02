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
