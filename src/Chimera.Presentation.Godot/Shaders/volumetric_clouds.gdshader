shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, unshaded;

// Project Chimera - Volumetric Atmospheric Clouds Shader (Sprint 10.2)
// Evaluates continuous 3D FBM noise with Beer-Lambert light extinction
// and Henyey-Greenstein anisotropic forward scattering phase functions.
// Driven deterministically by Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine.

uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.55;
uniform float u_cloud_density : hint_range(0.0, 5.0) = 1.25;
uniform float u_cloud_altitude : hint_range(50.0, 300.0) = 150.0;
uniform float u_cloud_thickness : hint_range(10.0, 120.0) = 45.0;
uniform vec3 u_wind_offset = vec3(0.0);

uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
uniform vec4 u_sun_color : source_color = vec4(0.98, 0.94, 0.88, 1.0);
uniform vec4 u_ambient_color : source_color = vec4(0.35, 0.42, 0.55, 1.0);
uniform vec4 u_cloud_base_color : source_color = vec4(0.95, 0.96, 1.0, 1.0);
uniform vec4 u_cloud_shadow_color : source_color = vec4(0.42, 0.46, 0.56, 1.0);

varying vec3 v_world_position;
varying vec3 v_camera_position;

// --- Procedural 3D Noise Primitives (Deterministic & 0-Texture Dependency) ---
float hash3D(vec3 p) {
    p = fract(p * 0.3183099 + vec3(0.1, 0.2, 0.3));
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float noise3D(vec3 x) {
    vec3 p = floor(x);
    vec3 w = fract(x);
    vec3 u = w * w * (3.0 - 2.0 * w);

    float n000 = hash3D(p + vec3(0.0, 0.0, 0.0));
    float n100 = hash3D(p + vec3(1.0, 0.0, 0.0));
    float n010 = hash3D(p + vec3(0.0, 1.0, 0.0));
    float n110 = hash3D(p + vec3(1.0, 1.0, 0.0));
    float n001 = hash3D(p + vec3(0.0, 0.0, 1.0));
    float n101 = hash3D(p + vec3(1.0, 0.0, 1.0));
    float n011 = hash3D(p + vec3(0.0, 1.0, 1.0));
    float n111 = hash3D(p + vec3(1.0, 1.0, 1.0));

    return mix(
        mix(mix(n000, n100, u.x), mix(n010, n110, u.x), u.y),
        mix(mix(n001, n101, u.x), mix(n011, n111, u.x), u.y),
        u.z
    );
}

float fbm3D(vec3 p) {
    float f = 0.0;
    float amp = 0.5;
    mat3 m = mat3(
        vec3(0.00,  0.80,  0.60),
        vec3(-0.80,  0.36, -0.48),
        vec3(-0.60, -0.48,  0.64)
    );

    f += amp * noise3D(p); p = m * p * 2.02; amp *= 0.5;
    f += amp * noise3D(p); p = m * p * 2.03; amp *= 0.5;
    f += amp * noise3D(p); p = m * p * 2.01; amp *= 0.5;
    f += amp * noise3D(p);
    return f;
}

// Henyey-Greenstein phase function for forward-scattering silver linings
float henyeyGreenstein(float cosTheta, float g) {
    float g2 = g * g;
    return (1.0 - g2) / (4.0 * 3.14159265 * pow(1.0 + g2 - 2.0 * g * cosTheta, 1.5));
}

// Evaluates cloud density at world coordinate p
float sampleCloudDensity(vec3 p) {
    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;
    if (p.y < layerBottom || p.y > layerTop) return 0.0;

    // Soft vertical density envelope: smooth roll-off at base and anvil top
    float heightFraction = (p.y - layerBottom) / u_cloud_thickness;
    float verticalEnvelope = smoothstep(0.0, 0.25, heightFraction) * smoothstep(1.0, 0.65, heightFraction);

    // Continuous wind advection
    vec3 sampleCoord = (p + u_wind_offset) * 0.0045;
    float noiseVal = fbm3D(sampleCoord);

    // Modulate with simulation cloud coverage tensor
    float threshold = 1.0 - u_cloud_coverage;
    float density = smoothstep(threshold, threshold + 0.35, noiseVal) * verticalEnvelope;
    return density * u_cloud_density;
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_camera_position = CAMERA_POSITION_WORLD;
}

void fragment() {
    vec3 rayOrigin = v_camera_position;
    vec3 rayDir = normalize(v_world_position - rayOrigin);

    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;

    // Ray-plane intersection with cloud layer bounds
    float tBottom = (layerBottom - rayOrigin.y) / max(0.0001, abs(rayDir.y)) * sign(rayDir.y);
    float tTop = (layerTop - rayOrigin.y) / max(0.0001, abs(rayDir.y)) * sign(rayDir.y);

    float tNear = min(tBottom, tTop);
    float tFar = max(tBottom, tTop);

    // Clamp ray range to forward viewing frustum
    tNear = max(0.0, tNear);
    if (tNear >= tFar || rayDir.y <= 0.0) {
        // Discard rays looking downward away from the cloud deck
        discard;
    }

    // Fixed-step raymarch through the atmospheric cloud layer
    const int numSteps = 24;
    float stepSize = (tFar - tNear) / float(numSteps);
    vec3 rayStep = rayDir * stepSize;
    vec3 currentPos = rayOrigin + rayDir * (tNear + stepSize * 0.5);

    vec3 sunDir = normalize(u_sun_direction);
    float cosTheta = dot(rayDir, sunDir);
    float hgScatter = henyeyGreenstein(cosTheta, 0.62) * 2.5;

    vec3 accumColor = vec3(0.0);
    float accumAlpha = 0.0;

    for (int i = 0; i < numSteps; i++) {
        float density = sampleCloudDensity(currentPos);

        if (density > 0.01) {
            // Secondary light sample toward sun for Beer-Lambert extinction
            vec3 lightStep = sunDir * (u_cloud_thickness * 0.25);
            float shadowDensity = sampleCloudDensity(currentPos + lightStep);
            float lightTransmittance = exp(-shadowDensity * 2.2);

            // Blend ambient skylight with direct sunlight & forward silver-lining scattering
            vec3 directLight = u_sun_color.rgb * lightTransmittance * (1.0 + hgScatter);
            vec3 stepColor = mix(u_cloud_shadow_color.rgb, u_cloud_base_color.rgb, lightTransmittance) + directLight;

            float stepAlpha = clamp(density * stepSize * 0.065, 0.0, 1.0);
            accumColor += (1.0 - accumAlpha) * stepColor * stepAlpha;
            accumAlpha += (1.0 - accumAlpha) * stepAlpha;

            if (accumAlpha > 0.96) {
                break; // Early ray termination (100% opaque cloud core)
            }
        }

        currentPos += rayStep;
    }

    if (accumAlpha < 0.01) {
        discard;
    }

    ALBEDO = accumColor;
    ALPHA = accumAlpha;
}
