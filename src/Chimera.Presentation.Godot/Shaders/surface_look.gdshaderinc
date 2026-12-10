// Project Chimera - shared surface look of the near terrain (voxel_terrain.gdshader) and the far terrain
// (horizon_terrain_skirt.gdshader). One copy of the noise and the rock colour rule, so the world keeps one colour
// at the boundary between the voxel chunks and the far heightfield.

// Rock look (Core SurfaceLookSettings, sliders 680 - 684).
uniform vec3 u_rock_patina_color = vec3(0.30, 0.24, 0.18);          // linear albedo of the weathered oxide/lichen patina
uniform float u_rock_patina_coverage : hint_range(0.0, 1.0) = 0.50; // part of the rock albedo that the patina replaces
uniform float u_rock_brightness : hint_range(0.3, 2.0) = 1.0;
// Aerial haze target: the horizon colour of the environment sky (set from the ProceduralSkyMaterial).
uniform vec4 u_haze_sky_color : source_color = vec4(0.58, 0.73, 0.92, 1.0);

// Lattice hash "hash12" (Dave Hoskins, "Hash without Sine"). The old hash, fract(p.x * p.y * (p.x + p.y)), lost all
// float precision for lattice coordinates above about 300: every high-frequency noise (grass tussocks, grit,
// micro-normals) became one constant value, so the near terrain was a flat colour. 0.1031 and 33.33 are the
// published constants of hash12; fract() keeps the values small, so the precision holds at any world position.
float hash2D_smooth(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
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

// Bare rock albedo: the material colour (sRGB vertex colour to linear) under the weathered patina, with the regional
// mineral warmth (iron ochre vs cool slate) of macro_biome [0..1].
vec3 weathered_rock_albedo(vec3 material_srgb, float macro_biome) {
    vec3 rock_material = pow(clamp(material_srgb, vec3(0.04), vec3(0.95)), vec3(2.2)); // 2.2: sRGB to linear transfer
    vec3 albedo = mix(rock_material, u_rock_patina_color, u_rock_patina_coverage) * u_rock_brightness;
    return albedo * mix(vec3(0.94, 0.96, 0.98), vec3(1.06, 0.99, 0.92), smoothstep(0.25, 0.78, macro_biome));
}

// Aerial perspective toward the horizon sky colour; it grows with distance and is darker at the sea-level horizon.
vec3 apply_aerial_haze(vec3 col, float cam_dist, float world_y, float sea_level_y) {
    float aerial_haze = (1.0 - exp(-max(cam_dist - 96.0, 0.0) * 0.0012)) * 0.30; // 96 m clear radius, 0.30 maximum
    vec3 haze = u_haze_sky_color.rgb * mix(0.86, 1.0, smoothstep(sea_level_y, sea_level_y + 64.0, world_y));
    return mix(col, haze, clamp(aerial_haze, 0.0, 0.30));
}
