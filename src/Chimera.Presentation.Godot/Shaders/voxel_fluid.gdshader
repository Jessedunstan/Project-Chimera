shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley, specular_schlick_ggx;

// Project Chimera - Subterranean Translucent Fluid & Magma Voxel Shader
// Simulates subterranean water reservoirs (MaterialId.LiquidWater) and glowing molten magma (MaterialId.LiquidMagma)
// Features:
// - Physical depth-fade absorption using Beer-Lambert exponential attenuation and hint_depth_texture
// - Refractive flow distortion using dual-direction wave interference and hint_screen_texture
// - Dynamic surface ripple displacement on upward-facing fluid voxels
// - Viscous convective molten magma with drifting cooling basalt crust plates and incandescent blackbody core
// - Soft shore/wall edge blending eliminating hard polygon clipping against subterranean caverns
// - GPU Z-Level Slicing and Bayer-dithered roof/front-wall cutaway

// --- Textures for Depth & Screen Refraction ---
uniform sampler2D depth_texture : hint_depth_texture, filter_linear_mipmap;
uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

// --- Water Parameters ---
uniform vec4 water_deep_color : source_color = vec4(0.04, 0.22, 0.36, 0.94);
uniform vec4 water_shallow_color : source_color = vec4(0.10, 0.42, 0.58, 0.72);
// Fresnel sky reflection (Core SurfaceLookSettings slider 694); the sky colours come from the environment sky.
uniform float u_sky_reflection_strength : hint_range(0.0, 2.0) = 1.0;
uniform vec4 u_sky_top_color : source_color = vec4(0.20, 0.42, 0.80, 1.0);
uniform vec4 u_sky_horizon_color : source_color = vec4(0.58, 0.73, 0.92, 1.0);
uniform float u_sky_visibility : hint_range(0.0, 1.0) = 1.0; // open-sky share at the eye (0 underground)
uniform float depth_absorption_distance : hint_range(0.5, 20.0) = 2.6;
uniform float refraction_strength : hint_range(0.0, 0.1) = 0.025;
uniform float wave_speed : hint_range(0.1, 5.0) = 1.2;
uniform float wave_amplitude : hint_range(0.005, 0.15) = 0.035;
uniform float wave_frequency : hint_range(0.5, 10.0) = 3.5;

// --- Magma Parameters ---
uniform vec4 magma_core_color : source_color = vec4(1.0, 0.45, 0.08, 1.0);
uniform vec4 magma_crust_color : source_color = vec4(0.18, 0.08, 0.06, 1.0);
uniform float magma_flow_speed : hint_range(0.01, 1.0) = 0.15;
uniform float magma_emission_boost : hint_range(1.0, 5.0) = 2.8;

// --- Z-Level Slicing & Cutaway ---
uniform float u_slice_y = 256.0;
uniform vec3 u_focus_pos = vec3(0.0, -1000.0, 0.0);
uniform float u_focus_alpha : hint_range(0.0, 1.0) = 0.0;
uniform float u_focus_radius = 12.0;
uniform float u_focus_height = 10.0;
uniform vec3 u_camera_pos = vec3(0.0, 0.0, 0.0);

varying vec3 v_world_position;
varying vec4 v_vertex_color;
varying vec3 v_normal;
varying vec2 v_uv;

// 4x4 Ordered Bayer Matrix for screen-door cutaway
float bayer4x4(vec2 screen_pos) {
    int x = int(mod(screen_pos.x, 4.0));
    int y = int(mod(screen_pos.y, 4.0));
    int idx = y * 4 + x;
    const float bayer_table[16] = float[16](
        0.0/16.0,  8.0/16.0,  2.0/16.0, 10.0/16.0,
        12.0/16.0, 4.0/16.0, 14.0/16.0,  6.0/16.0,
        3.0/16.0, 11.0/16.0,  1.0/16.0,  9.0/16.0,
        15.0/16.0, 7.0/16.0, 13.0/16.0,  5.0/16.0
    );
    return bayer_table[idx];
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_vertex_color = COLOR;
    v_normal = NORMAL;
    v_uv = UV;

    // Determine if magma (temperature/red vertex color)
    bool is_magma = (COLOR.r > 0.75 && COLOR.b < 0.35) || (COLOR.a > 0.85 && COLOR.r > COLOR.b);

    // Surface wave displacement on upward-facing fluid voxels
    if (NORMAL.y > 0.7) {
        if (is_magma) {
            // Slower, thick undulating convective magma heave
            float m_wave1 = sin(v_world_position.x * 1.5 + TIME * (wave_speed * 0.4));
            float m_wave2 = cos(v_world_position.z * 1.8 + TIME * (wave_speed * 0.35));
            VERTEX.y += (m_wave1 + m_wave2) * 0.5 * (wave_amplitude * 0.6);
        } else {
            // Flowing sinusoidal surface ripple waves for water
            float w1 = sin(v_world_position.x * wave_frequency + TIME * wave_speed);
            float w2 = cos(v_world_position.z * (wave_frequency * 1.25) + TIME * (wave_speed * 0.85));
            float w3 = sin((v_world_position.x + v_world_position.z) * (wave_frequency * 0.7) + TIME * (wave_speed * 1.15));
            VERTEX.y += (w1 + w2 + w3) * 0.333 * wave_amplitude;
        }
    }
}

void fragment() {
    // 1. Z-Level Slice Discard
    if (v_world_position.y > u_slice_y) {
        discard;
    }

    // 2. Camera-to-Pawn Bayer-Dithered Cutaway
    if (u_focus_alpha > 0.01) {
        float eye_level_y = u_focus_pos.y + 1.25;
        if (v_world_position.y > eye_level_y && v_world_position.y < u_focus_pos.y + u_focus_height) {
            vec3 target = u_focus_pos + vec3(0.0, 0.75, 0.0);
            vec3 cam_to_target = target - u_camera_pos;
            float dist_to_target = length(cam_to_target);
            vec3 view_dir = cam_to_target / max(0.001, dist_to_target);

            vec3 cam_to_frag = v_world_position - u_camera_pos;
            float along_ray = dot(cam_to_frag, view_dir);

            if (along_ray > 0.0 && along_ray < dist_to_target + 0.45) {
                vec3 closest_pt = u_camera_pos + view_dir * clamp(along_ray, 0.0, dist_to_target);
                float tube_dist = length((v_world_position - closest_pt) * vec3(1.0, 0.65, 1.0));
                
                if (tube_dist < u_focus_radius) {
                    float opacity = clamp(tube_dist / u_focus_radius, 0.15, 1.0);
                    if (opacity < bayer4x4(FRAGCOORD.xy)) {
                        discard;
                    }
                }
            }
        }
    }

    // Identify fluid type from vertex color (LiquidMagma vs LiquidWater)
    bool is_magma = (v_vertex_color.r > 0.75 && v_vertex_color.b < 0.35) || (v_vertex_color.a > 0.85 && v_vertex_color.r > v_vertex_color.b);

    if (is_magma) {
        // ==========================================
        // MOLTEN MAGMA (MaterialId.LiquidMagma)
        // ==========================================
        // 1. Viscous convective flow coordinates
        float m_time = TIME * magma_flow_speed;
        vec2 m_uv1 = v_world_position.xz * 0.35 + vec2(m_time * 0.5, m_time * 0.3);
        vec2 m_uv2 = v_world_position.xz * 0.25 - vec2(m_time * 0.3, -m_time * 0.4);

        // 2. Cooling basalt crust cell noise (drifting semi-solid plates)
        float n1 = sin(m_uv1.x * 4.0 + sin(m_uv1.y * 3.0)) * cos(m_uv1.y * 4.0);
        float n2 = cos(m_uv2.x * 5.0 + cos(m_uv2.y * 4.0)) * sin(m_uv2.y * 5.0);
        float crust_density = (n1 + n2) * 0.5;

        // Fissures / cracks where crust plates separate exposing glowing core
        float fissure_heat = smoothstep(-0.15, 0.45, crust_density);
        vec3 magma_col = mix(magma_core_color.rgb, magma_crust_color.rgb, fissure_heat);

        // Core thermal pulsations (geothermal breathing)
        float thermal_pulse = sin(TIME * 1.8 + v_world_position.x * 0.7 + v_world_position.z * 0.7) * 0.25 + 0.75;
        vec3 core_glow = magma_core_color.rgb * (1.0 - fissure_heat) * magma_emission_boost * thermal_pulse;

        // Crust also has subtle dark red hot-edge glow
        vec3 crust_glow = magma_crust_color.rgb * 0.4;

        ALBEDO = magma_col;
        EMISSION = core_glow + crust_glow;
        ROUGHNESS = mix(0.18, 0.85, fissure_heat);
        METALLIC = 0.08;
        SPECULAR = 0.3;
        ALPHA = 1.0;
    } else {
        // ==========================================
        // SUBTERRANEAN TRANSLUCENT WATER (MaterialId.LiquidWater)
        // ==========================================
        // 1. Dual-direction flow coordinate distortion
        float t = TIME * 0.4;
        vec2 flow_dir1 = vec2(1.0, 0.6);
        vec2 flow_dir2 = vec2(-0.7, 0.8);
        vec2 flow_uv1 = (v_world_position.xz * 0.4) + flow_dir1 * (t * wave_speed);
        vec2 flow_uv2 = (v_world_position.xz * 0.3) + flow_dir2 * (t * wave_speed * 0.85);

        // Wave derivatives for normal perturbation and refraction
        vec2 d1 = vec2(cos(flow_uv1.x * 5.0 + flow_uv1.y * 2.5), sin(flow_uv1.y * 5.0 + flow_uv1.x * 2.0));
        vec2 d2 = vec2(sin(flow_uv2.x * 6.0 - flow_uv2.y * 3.0), cos(flow_uv2.y * 6.0 + flow_uv2.x * 2.5));
        vec2 flow_distortion = (d1 + d2) * 0.5;

        // Wind-driven capillary ripples: two fine wave trains along the flow directions (fade with distance)
        float ripple_fade = 1.0 - smoothstep(30.0, 140.0, length(v_world_position - CAMERA_POSITION_WORLD));
        vec2 cap1 = v_world_position.xz * 2.6 + flow_dir1 * (t * wave_speed * 3.2);
        vec2 cap2 = v_world_position.xz * 3.7 + flow_dir2 * (t * wave_speed * 2.7);
        vec2 capillary = vec2(cos(cap1.x + cap1.y * 0.6) + sin(cap2.x * 1.3 - cap2.y), sin(cap1.y + cap1.x * 0.4) + cos(cap2.y * 1.1 + cap2.x)) * 0.5;
        flow_distortion += capillary * 0.45 * ripple_fade;

        // Perturb normal on upward water faces. The wave normal is in world space; NORMAL is in view space.
        // The wave tilt falls with distance (0.20 near, 0.05 beyond 120 m): far away, many tilted facets in one pixel
        // each caught the sun or a grazing Fresnel reflection and the lake looked like white ice speckle.
        float water_dist = length(v_world_position - CAMERA_POSITION_WORLD);
        float wave_tilt = mix(0.20, 0.05, smoothstep(15.0, 120.0, water_dist));
        vec3 perturbed_normal = normalize(v_normal + vec3(flow_distortion.x, 0.0, flow_distortion.y) * wave_tilt);
        vec3 water_n_world = normalize(mix(v_normal, perturbed_normal, clamp(v_normal.y, 0.0, 1.0)));
        NORMAL = normalize((VIEW_MATRIX * vec4(water_n_world, 0.0)).xyz);

        // 2. Depth-Fade Absorption using hint_depth_texture
        vec2 refracted_screen_uv = SCREEN_UV + flow_distortion * refraction_strength;

        // Sample background depth at refracted screen coordinates
        float raw_depth = texture(depth_texture, refracted_screen_uv).r;
        vec3 ndc = vec3(refracted_screen_uv * 2.0 - 1.0, raw_depth);
        vec4 view_coords = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
        view_coords.xyz /= view_coords.w;
        float linear_depth = -view_coords.z;
        float surface_depth = -VERTEX.z;

        // If refraction samples geometry in front of water, fall back to unrefracted SCREEN_UV
        if (linear_depth < surface_depth) {
            refracted_screen_uv = SCREEN_UV;
            raw_depth = texture(depth_texture, SCREEN_UV).r;
            ndc = vec3(SCREEN_UV * 2.0 - 1.0, raw_depth);
            view_coords = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
            view_coords.xyz /= view_coords.w;
            linear_depth = -view_coords.z;
        }

        float water_depth = max(0.0, linear_depth - surface_depth);

        // Beer-Lambert physical exponential depth absorption
        float absorption = clamp(1.0 - exp(-water_depth / max(0.01, depth_absorption_distance)), 0.0, 1.0);

        // 3. Screen Color & Underwater Filtration
        vec3 bg_color = texture(screen_texture, refracted_screen_uv).rgb;
        vec3 water_tint = mix(water_shallow_color.rgb, water_deep_color.rgb, absorption);

        // Transmitted background light is absorbed and tinted by water depth
        vec3 absorbed_screen = mix(bg_color * water_tint * 1.15, water_tint, absorption * 0.65);

        // 4. Fresnel sky reflection: Schlick with F0 = 0.02 (water, refractive index 1.33). The reflected ray samples
        // the sky gradient of the environment (horizon colour low, zenith colour high).
        vec3 view_ray = normalize(v_world_position - CAMERA_POSITION_WORLD);
        float cos_view = clamp(dot(-view_ray, water_n_world), 0.0, 1.0);
        float fresnel = 0.02 + 0.98 * pow(1.0 - cos_view, 5.0);
        vec3 reflect_ray = reflect(view_ray, water_n_world);
        vec3 sky_reflection = mix(u_sky_horizon_color.rgb, u_sky_top_color.rgb, smoothstep(0.0, 0.6, max(reflect_ray.y, 0.0)));
        // Only the top side reflects the sky (cull_disabled: from under water the back face is seen), and only under
        // an open sky (a cave pool does not shine in the horizon sky colour).
        float reflect_w = clamp(fresnel * u_sky_reflection_strength, 0.0, 1.0) * clamp(v_normal.y, 0.0, 1.0)
                        * float(FRONT_FACING) * u_sky_visibility;

        // Soft shore fade: smoothly fade alpha near shallow wall intersections
        float shore_softness = smoothstep(0.0, 0.15, water_depth);

        // The transmitted water colour gives way to the reflected sky (emission: the reflection is not lit again).
        ALBEDO = absorbed_screen * (1.0 - reflect_w);
        // A little rougher with distance (0.10 to 0.18): the sun glint is one soft highlight, not single bright pixels.
        ROUGHNESS = mix(0.10, 0.18, smoothstep(15.0, 120.0, water_dist));
        METALLIC = 0.02;
        SPECULAR = 0.50;

        // Alpha blends from shallow transparency to deep opacity; the reflected part is opaque.
        float base_alpha = mix(water_shallow_color.a, water_deep_color.a, absorption);
        ALPHA = clamp(mix(base_alpha, 1.0, reflect_w) * shore_softness, 0.0, 0.97);

        // Subtle cavern bioluminescent scattering emission + the sky reflection
        EMISSION = water_tint * 0.06 + sky_reflection * reflect_w;
    }
}
