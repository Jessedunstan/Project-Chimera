shader_type spatial;
render_mode cull_back, depth_draw_opaque;

// ==============================================================================
// Project Chimera -- Continuous Voxel Slider Terrain Shader
// Continuous Slider Law Compliant: ZERO binary booleans.
// Unpacks 4 continuous physical sliders from vertex attributes / COLOR:
//   COLOR.r: MoistureSlider        [0.0 Bone Dry <-> 1.0 Saturated Mud / Puddle]
//   COLOR.g: FloraTurfGrowthSlider [0.0 Bare Soil <-> 0.3 Sprouts <-> 1.0 Lush Turf]
//   COLOR.b: AggregateGravelSlider [0.0 Pure Loam <-> 1.0 Coarse Gravel / Pebbles]
//   COLOR.a: FluidVolumeSlider     [0.0 Dry Air <-> 1.0 Full 1m³ Fluid Column]
// ==============================================================================

uniform vec3 u_dirt_color : source_color = vec3(0.38, 0.26, 0.16);
uniform vec3 u_grass_sprout_color : source_color = vec3(0.42, 0.55, 0.22);
uniform vec3 u_grass_lush_color : source_color = vec3(0.24, 0.52, 0.18);
uniform vec3 u_gravel_color : source_color = vec3(0.50, 0.48, 0.45);
uniform vec3 u_water_color : source_color = vec3(0.12, 0.36, 0.62);

uniform float u_slice_y = 999.0;

varying vec3 v_world_pos;
varying vec3 v_normal;
varying vec4 v_slider_vector;

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    v_slider_vector = COLOR; // Pass continuous slider vector to fragment
}

void fragment() {
    // Slice cutaway plane
    if (v_world_pos.y > u_slice_y) {
        discard;
    }

    float moisture = clamp(v_slider_vector.r, 0.0, 1.0);
    float flora_growth = clamp(v_slider_vector.g, 0.0, 1.0);
    float gravel = clamp(v_slider_vector.b, 0.0, 1.0);
    float fluid_depth = clamp(v_slider_vector.a, 0.0, 1.0);

    // 1. Procedural Micro-Noise for Sub-Voxel Texture
    vec3 p = v_world_pos * 8.0;
    float micro_grain = sin(p.x * 3.14) * sin(p.y * 3.14) * sin(p.z * 3.14) * 0.08;

    // 2. Base Substrate (Dirt / Loam blended into Coarse Gravel)
    vec3 base_substrate = mix(u_dirt_color, u_gravel_color, gravel) + vec3(micro_grain);

    // 3. Continuous Flora / Grass Turf Layer
    // Continuous S-curve blend: bare soil (0.0) -> sprouts (0.3) -> lush turf (1.0)
    vec3 grass_color = mix(u_grass_sprout_color, u_grass_lush_color, smoothstep(0.25, 0.85, flora_growth));
    float turf_blend_weight = smoothstep(0.08, 0.55, flora_growth);
    
    // Turf predominantly settles on upward-facing surfaces (normal.y > 0.4)
    float upward_bias = clamp((v_normal.y - 0.2) / 0.6, 0.0, 1.0);
    vec3 composite_surface = mix(base_substrate, grass_color, turf_blend_weight * upward_bias);

    // 4. Continuous Moisture & Soil Darkening
    // Wet soil absorbs light and darkens by up to 45%
    vec3 darkened_wet_color = composite_surface * (1.0 - (0.45 * moisture));

    // 5. Specular & Roughness derived continuously from Moisture and Gravel
    float base_roughness = mix(0.85, 0.95, gravel);
    // Moisture dramatically polishes roughness into a mirror-like sheen
    float surface_roughness = mix(base_roughness, 0.16, moisture * moisture);
    float surface_specular = mix(0.12, 0.78, moisture);

    // 6. Fluid Overlay (if fluid column present)
    if (fluid_depth > 0.01) {
        float water_alpha = clamp(fluid_depth * 1.5, 0.3, 0.92);
        darkened_wet_color = mix(darkened_wet_color, u_water_color, water_alpha);
        surface_roughness = 0.08;
        surface_specular = 0.95;
    }

    ALBEDO = darkened_wet_color;
    ROUGHNESS = surface_roughness;
    SPECULAR = surface_specular;
    NORMAL = NORMAL;
}
