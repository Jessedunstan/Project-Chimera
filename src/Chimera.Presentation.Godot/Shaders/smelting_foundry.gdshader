shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// Uniforms for In-World Blast Furnace PBR & Thermal Emissivity
uniform vec4 u_base_color : source_color = vec4(0.35, 0.33, 0.30, 1.0);
uniform float u_roughness : hint_range(0.0, 1.0) = 0.85;
uniform float u_metallic : hint_range(0.0, 1.0) = 0.05;

// Dynamic simulation parameters from SmeltingThermodynamicsEngine
uniform float u_temperature_k = 293.15; // Ambient 20°C
uniform float u_slag_presence : hint_range(0.0, 1.0) = 0.0;
uniform float u_molten_metal_presence : hint_range(0.0, 1.0) = 0.0;

// Planckian Blackbody Color Approximation for Thermal Radiation
vec3 CalculateBlackbodyEmissivity(float tempK) {
    if (tempK < 750.0) {
        return vec3(0.0);
    }
    
    // Normalized thermal ramp: 800K (dull cherry red) -> 1200K (bright orange) -> 1800K (dazzling white)
    float t = clamp((tempK - 750.0) / 1100.0, 0.0, 1.0);
    
    vec3 cherryRed = vec3(0.75, 0.08, 0.02);
    vec3 incandescentOrange = vec3(1.0, 0.52, 0.05);
    vec3 radiantWhite = vec3(1.3, 1.1, 0.85);
    
    vec3 glow = (t < 0.45) 
        ? mix(cherryRed, incandescentOrange, t / 0.45)
        : mix(incandescentOrange, radiantWhite, (t - 0.45) / 0.55);
        
    float intensity = pow(t, 1.6) * 3.5;
    return glow * intensity;
}

// Procedural high-frequency refractory brick grain
float BrickNoise(vec3 pos) {
    vec3 p = fract(pos * 8.0) - vec3(0.5);
    return dot(p, p);
}

void fragment() {
    vec3 worldPos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float grain = BrickNoise(worldPos);
    
    // 1. Base Albedo with mineral grain modulation
    vec3 col = u_base_color.rgb * (0.85 + 0.30 * grain);
    float rough = u_roughness;
    float metal = u_metallic;
    
    // 2. Liquid Slag Presence (Glassy, smooth, floating on surface)
    if (u_slag_presence > 0.01) {
        vec3 slagColor = vec3(0.18, 0.22, 0.16); // Olive glassy silicate
        col = mix(col, slagColor, u_slag_presence * 0.8);
        rough = mix(rough, 0.15, u_slag_presence); // Glassy low roughness
    }
    
    // 3. Liquid Molten Metal Presence (High metallic, dazzling radiance)
    if (u_molten_metal_presence > 0.01) {
        vec3 moltenGoldOrange = vec3(1.0, 0.65, 0.15);
        col = mix(col, moltenGoldOrange, u_molten_metal_presence);
        metal = mix(metal, 0.95, u_molten_metal_presence);
        rough = mix(rough, 0.20, u_molten_metal_presence);
    }
    
    // 4. Stefan-Boltzmann Blackbody Thermal Emission
    vec3 thermalEmission = CalculateBlackbodyEmissivity(u_temperature_k);
    
    // Molten pools and tap notches boost emission radiance
    float surfaceActivity = max(u_molten_metal_presence, u_slag_presence * 0.7);
    if (surfaceActivity > 0.01 && u_temperature_k >= 1100.0) {
        thermalEmission *= (1.0 + surfaceActivity * 1.5);
    }
    
    ALBEDO = col;
    ROUGHNESS = rough;
    METALLIC = metal;
    EMISSION = thermalEmission;
}
