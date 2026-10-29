shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

// -----------------------------------------------------------------------------
// PROJECT CHIMERA — SEVERED TISSUE CAP SHADER
// Concentric Dwarf Fortress anatomical tissue cross-section rendering.
// Reveals: Central Bone & Marrow -> Striated Muscle -> Adipose Fat -> Epidermal Cuff.
// Features dynamic arterial blood welling and glistening wetness.
// -----------------------------------------------------------------------------

uniform vec4 u_skin_color : source_color = vec4(0.92, 0.76, 0.62, 1.0);
uniform vec4 u_fat_color : source_color = vec4(0.88, 0.82, 0.45, 1.0);
uniform vec4 u_muscle_color : source_color = vec4(0.52, 0.08, 0.08, 1.0);
uniform vec4 u_bone_color : source_color = vec4(0.93, 0.90, 0.80, 1.0);
uniform vec4 u_marrow_color : source_color = vec4(0.38, 0.05, 0.05, 1.0);

uniform float u_bleed_intensity : hint_range(0.0, 5.0) = 1.0;
uniform float u_pulse_frequency : hint_range(0.5, 5.0) = 1.6;
uniform float u_amputation_time : hint_range(0.0, 1000.0) = 0.0;

// High wetness/specular on exposed wet flesh; dry on severed bone
uniform float u_flesh_roughness : hint_range(0.0, 1.0) = 0.18;
uniform float u_bone_roughness : hint_range(0.0, 1.0) = 0.82;

float pseudo_noise(vec2 p) {
    return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

void fragment() {
    // Centered normalized coordinate from [-1, 1] across cross-section quad
    vec2 p = (UV - vec2(0.5)) * 2.0;

    // Slight elliptical deformation to look organic rather than a machine lathe circle
    float organic_jitter = (pseudo_noise(p * 4.0) - 0.5) * 0.08;
    float r = length(vec2(p.x * 1.05, p.y * 0.95)) + organic_jitter;

    // Fibrous muscle striations
    float muscle_striation = sin(p.x * 45.0 + p.y * 20.0) * 0.08;

    vec3 albedo_out = u_skin_color.rgb;
    float roughness_out = 0.65;
    float metallic_out = 0.0;
    float specular_out = 0.5;
    vec3 emission_out = vec3(0.0);

    // Dynamic arterial pulse modulation (systolic / diastolic cycle)
    float pulse = (sin(TIME * u_pulse_frequency * 6.28318) * 0.5 + 0.5) * u_bleed_intensity;

    if (r < 0.10) {
        // Deep porous bone marrow
        albedo_out = mix(u_marrow_color.rgb, vec3(0.2, 0.02, 0.02), pseudo_noise(p * 15.0) * 0.4);
        roughness_out = 0.40;
    } else if (r < 0.25) {
        // Cortical compact bone core
        float bone_var = pseudo_noise(p * 10.0) * 0.06;
        albedo_out = u_bone_color.rgb - vec3(bone_var);
        roughness_out = u_bone_roughness;
    } else if (r < 0.72) {
        // Skeletal muscle mantle with directional fibers and vascular bleeding
        vec3 striated_muscle = u_muscle_color.rgb + vec3(muscle_striation);
        albedo_out = mix(striated_muscle, vec3(0.35, 0.02, 0.02), pulse * 0.3);
        roughness_out = u_flesh_roughness;
        specular_out = 0.85; // Glistening wet visceral tissue

        // Arterial blood welling emission (glistening red sheen)
        emission_out = vec3(0.25, 0.02, 0.02) * pulse;
    } else if (r < 0.86) {
        // Subcutaneous adipose fat layer
        albedo_out = u_fat_color.rgb;
        roughness_out = 0.35;
        specular_out = 0.6;
    } else {
        // Epidermal perimeter skin cuff
        albedo_out = u_skin_color.rgb;
        roughness_out = 0.75;
    }

    // Dynamic blood layer weeping over the entire surface
    float blood_pool = clamp(u_bleed_intensity * 0.3, 0.0, 0.8);
    if (r > 0.25) {
        albedo_out = mix(albedo_out, vec3(0.40, 0.03, 0.03), blood_pool);
        roughness_out = mix(roughness_out, 0.10, blood_pool);
    }

    ALBEDO = albedo_out;
    ROUGHNESS = roughness_out;
    METALLIC = metallic_out;
    SPECULAR = specular_out;
    EMISSION = emission_out;
}
