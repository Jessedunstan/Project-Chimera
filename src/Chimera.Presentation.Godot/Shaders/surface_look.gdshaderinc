// Project Chimera - shared surface look of the near terrain (voxel_terrain.gdshader) and the far terrain
// (horizon_terrain_skirt.gdshader). One copy of the noise and the rock colour rule, so the world keeps one colour
// at the boundary between the voxel chunks and the far heightfield.

// Rock look (Core SurfaceLookSettings, sliders 680 - 684).
uniform vec3 u_rock_patina_color = vec3(0.30, 0.24, 0.18);          // linear albedo of the weathered oxide/lichen patina
uniform float u_rock_patina_coverage : hint_range(0.0, 1.0) = 0.50; // part of the rock albedo that the patina replaces
uniform float u_rock_brightness : hint_range(0.3, 2.0) = 1.0;
// Tone of bare ground and rock across a slope (sliders 695 - 696): one material is not one flat colour.
uniform float u_surface_tone_variation : hint_range(0.0, 1.0) = 0.35; // strength of the 60 m / 12 m / 2.5 m tone
uniform float u_damp_patch_shade : hint_range(0.0, 1.0) = 0.22;       // darkening at the centre of a damp patch
// Aerial haze target: the horizon colour of the environment sky (set from the ProceduralSkyMaterial).
uniform vec4 u_haze_sky_color : source_color = vec4(0.58, 0.73, 0.92, 1.0);
// Aerial haze strength (sliders 698 - 699): the largest haze share and its growth with distance.
uniform float u_haze_max : hint_range(0.0, 1.0) = 0.30;
uniform float u_haze_density : hint_range(0.0, 0.01) = 0.0012; // per metre beyond the clear radius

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
// mineral warmth (iron ochre vs cool slate) of macro_biome [0..1]. Compresses extreme dark/light rock luminance
// (e.g. Shale/Slate/Coal vs Limestone/Sandstone) toward a natural weathered cliff range so exposed strata never
// form unnatural dark blotches.
vec3 weathered_rock_albedo(vec3 material_srgb, float macro_biome) {
    vec3 rock_material = pow(clamp(material_srgb, vec3(0.04), vec3(0.95)), vec3(2.2)); // 2.2: sRGB to linear transfer
    float rock_luma = dot(rock_material, vec3(0.299, 0.587, 0.114));
    float weathered_luma = clamp(mix(0.36, rock_luma, 0.32), 0.28, 0.54);
    vec3 safe_rock = rock_material * (weathered_luma / max(rock_luma, 0.001));
    // Softly warm/neutralize extreme cool-blue chroma on weathered open-sky rock
    safe_rock = mix(vec3(weathered_luma), safe_rock, 0.65);
    vec3 albedo = mix(safe_rock, u_rock_patina_color, u_rock_patina_coverage) * u_rock_brightness;
    return albedo * mix(vec3(0.95, 0.97, 0.98), vec3(1.05, 0.99, 0.93), smoothstep(0.25, 0.78, macro_biome));
}

// Bare soil or rock albedo with tone variation at three scales (about 60 m, 12 m and 2.5 m) and darker damp
// patches. A hue-shifted ramp: the dark side is warmer, the light side paler and cooler. fine_fade [0..1] removes
// the 2.5 m scale where a pixel covers more ground than that scale (the far terrain gives 0).
// damp_weight [0..1] suppresses moisture pooling on steep rock cliffs that shed rainwater.
vec3 apply_surface_tone_sloped(vec3 albedo, vec3 p, float fine_fade, float damp_weight) {
    float broad = terrain_fbm2D(p.xz * 0.016 + vec2(p.y * 0.014, 3.1 - p.y * 0.011)) - 0.5;
    float mid = terrain_fbm2D(p.xz * 0.085 + vec2(5.7 + p.y * 0.05, -p.y * 0.04)) - 0.5;
    float fine = smooth_noise2D(p.xz * 0.40 + vec2(p.y * 0.35, 8.3 - p.y * 0.25)) - 0.5;
    float tone = broad * 1.1 + mid * 0.75 + fine * 0.45 * fine_fade; // weights: broad > mid > fine
    float luma = dot(albedo, vec3(0.299, 0.587, 0.114));
    vec3 dark = albedo * vec3(0.79, 0.74, 0.72);
    vec3 light = mix(albedo, vec3(luma), 0.30) * 1.22;
    vec3 col = mix(albedo, tone < 0.0 ? dark : light, clamp(abs(tone) * 2.0, 0.0, 1.0) * u_surface_tone_variation);
    // Damp patches (about 25 m) with an edge warped by the 12 m tone, suppressed on steep cliff walls.
    float damp = smoothstep(0.55, 0.75, terrain_fbm2D(p.xz * 0.04 + vec2(1.9 + p.y * 0.03 + mid * 0.9, 7.4 - p.y * 0.025 - mid * 0.6)));
    return col * (1.0 - damp * u_damp_patch_shade * clamp(damp_weight, 0.0, 1.0));
}

vec3 apply_surface_tone(vec3 albedo, vec3 p, float fine_fade) {
    return apply_surface_tone_sloped(albedo, p, fine_fade, 1.0);
}

// Aerial perspective toward the horizon sky colour; it grows with distance and is darker at the sea-level horizon.
vec3 apply_aerial_haze(vec3 col, float cam_dist, float world_y, float sea_y) {
    float aerial_haze = (1.0 - exp(-max(cam_dist - 96.0, 0.0) * u_haze_density)) * u_haze_max; // 96 m clear radius
    vec3 haze = u_haze_sky_color.rgb * mix(0.86, 1.0, smoothstep(sea_y, sea_y + 64.0, world_y));
    return mix(col, haze, clamp(aerial_haze, 0.0, u_haze_max));
}
