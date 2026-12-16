// Project Chimera - shared cloud field of the volumetric clouds (volumetric_clouds.gdshader) and the cloud shadows on
// the near and far terrain (voxel_terrain.gdshader, horizon_terrain_skirt.gdshader). One copy, so each shadow on the
// ground belongs to a cloud in the sky.
//
// The cloud cover is a 2D field: a domain-warped value noise of 3 octaves. Each cloud is a column over the cover
// with a flat base and a rounded top (the top rises with the column strength). The old field was one 3D fbm sheet
// that the thin layer drew as long smooth streaks and veils.

// Lattice hash "hash12" (Dave Hoskins, "Hash without Sine"): 0.1031 and 33.33 are its published constants.
float cloud_hash2D(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float cloud_noise2D(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(cloud_hash2D(i), cloud_hash2D(i + vec2(1.0, 0.0)), u.x),
               mix(cloud_hash2D(i + vec2(0.0, 1.0)), cloud_hash2D(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Cloud cover [0..1] at a wind-advected world position (x, z).
float cloud_cover(vec2 xz) {
    vec2 q = xz * 0.0082;                                   // ~120 m cumulus puffs with crisp sky gaps
    vec2 warp = vec2(cloud_noise2D(q * 0.70 + vec2(1.3, 7.1)), cloud_noise2D(q * 0.70 + vec2(8.2, 2.4))) - 0.5;
    q += warp * 1.35;                                       // domain warp: sculpted cumulus outlines, zero streaks
    return cloud_noise2D(q) * 0.50
         + cloud_noise2D(q * 2.13 + vec2(3.9, 1.7)) * 0.27
         + cloud_noise2D(q * 4.29 + vec2(6.1, 9.4)) * 0.15
         + cloud_noise2D(q * 8.17 + vec2(2.7, 4.3)) * 0.08; // octave weights sum to 1
}

// Column strength [0..1] of the cloud above (x, z): 0 at the cloud edge, 1 at the thickest centre.
// Coverage 0.25 gives scattered cumulus (threshold 0.68), coverage 0.88 an almost closed deck (threshold 0.44).
float cloud_column(vec2 xz, float coverage) {
    float threshold = mix(0.68, 0.44, (clamp(coverage, 0.25, 0.88) - 0.25) / 0.63);
    return clamp((cloud_cover(xz) - threshold) / (1.0 - threshold), 0.0, 1.0);
}

// Sun shadow [0..1] of the cloud deck at a world position: the cloud column where the sun ray crosses the layer.
float cloud_shadow_from_field(vec3 world_pos, vec3 sun_direction, vec3 wind_offset, float coverage, float altitude, float thickness) {
    vec3 sun_dir = normalize(sun_direction);
    if (sun_dir.y < 0.05) return 0.0;
    float mid_y = altitude + thickness * 0.35;
    if (world_pos.y >= mid_y) return 0.0;
    vec3 p = world_pos + sun_dir * ((mid_y - world_pos.y) / sun_dir.y) + wind_offset;
    return smoothstep(0.0, 0.30, cloud_column(p.xz, coverage));
}
