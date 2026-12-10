shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

// Project Chimera - Volumetric Atmospheric Clouds Shader (Sprint 10.2 Refined)
// Evaluates continuous 3D FBM cumulus sculpting with Beer-Lambert light extinction,
// Henyey-Greenstein anisotropic forward scattering, vertical anvil shading,
// and radial horizon fade (zero planar edge cutoff, zero HDR whiteout).
// Driven deterministically by Chimera.Core.Macro.Atmosphere.AtmosphericWeatherEngine.

uniform float u_cloud_coverage : hint_range(0.0, 1.0) = 0.52;
uniform float u_cloud_density : hint_range(0.0, 5.0) = 1.15;
uniform float u_cloud_altitude : hint_range(50.0, 350.0) = 108.0;
uniform float u_cloud_thickness : hint_range(10.0, 140.0) = 38.0;
uniform vec3 u_wind_offset = vec3(0.0);

uniform vec3 u_sun_direction = vec3(0.45, 0.75, 0.48);
uniform vec4 u_sun_color : source_color = vec4(1.0, 0.95, 0.86, 1.0);
uniform vec4 u_ambient_color : source_color = vec4(0.38, 0.50, 0.68, 1.0);
uniform vec4 u_cloud_base_color : source_color = vec4(0.95, 0.96, 0.98, 1.0);
uniform vec4 u_cloud_shadow_color : source_color = vec4(0.42, 0.50, 0.62, 1.0);
// Horizon fade band as sines of the view elevation (Core SurfaceLookSettings, sliders 692 - 693).
uniform float u_horizon_fade_low = 0.052;  // sin(3 deg): rays below this are fully faded
uniform float u_horizon_fade_high = 0.242; // sin(14 deg): rays above this have full opacity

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
    return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
}

// Evaluates cumulus cloud density at world coordinate p
float sampleCloudDensity(vec3 p, out float heightFraction) {
    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;
    heightFraction = clamp((p.y - layerBottom) / max(1.0, u_cloud_thickness), 0.0, 1.0);
    if (p.y < layerBottom || p.y > layerTop) return 0.0;

    // Flat cumulus base with billowing rounded tops
    float verticalEnvelope = smoothstep(0.0, 0.18, heightFraction) * smoothstep(1.0, 0.45, heightFraction);

    // Macro cumulus towers + fine wispy detail erosion
    vec3 advected = p + u_wind_offset;
    float macroShape = fbm3D(advected * vec3(0.0028, 0.0055, 0.0028));
    float detailErosion = fbm3D(advected * vec3(0.0095, 0.014, 0.0095) + vec3(4.2, 1.9, 7.1));
    float sculpted = macroShape - (1.0 - detailErosion) * 0.24 * (0.4 + 0.6 * heightFraction);
    // Fine 30 m billows erode the edges: crisp cumulus outlines in place of soft smeared sheets.
    sculpted -= (1.0 - noise3D(advected * 0.034 + vec3(9.1, 3.7, 5.3))) * 0.07 * (0.3 + 0.7 * heightFraction);

    // Map coverage [0..1] into distinct puffy cloud formations with clear sky gaps
    float cov = clamp(u_cloud_coverage, 0.25, 0.88);
    float threshold = mix(0.56, 0.30, cov); // keep equal to cloud_shadow_at() in voxel_terrain.gdshader
    // The threshold rises with height: each cloud is a dome (wide flat base, narrow top), not a flat sheet of noise.
    float domeThreshold = threshold + heightFraction * 0.10;
    float density = smoothstep(domeThreshold, domeThreshold + 0.12, sculpted) * verticalEnvelope * 2.2;
    return density * u_cloud_density;
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_camera_position = CAMERA_POSITION_WORLD;
}

void fragment() {
    vec3 rayOrigin = v_camera_position;
    vec3 rayDir = normalize(v_world_position - rayOrigin);

    // Render cloud deck both from below and from above (ATMOSFAR cloud sea). Rays that are almost horizontal cross
    // hundreds of metres of the thin layer and draw the noise as long streaks: they are faded out.
    if (abs(rayDir.y) <= max(u_horizon_fade_low, 0.03)) {
        discard;
    }

    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;

    float invDirY = 1.0 / (rayDir.y >= 0.0 ? max(0.03, rayDir.y) : min(-0.03, rayDir.y));
    float tBottom = (layerBottom - rayOrigin.y) * invDirY;
    float tTop = (layerTop - rayOrigin.y) * invDirY;

    float tNear = max(0.0, min(tBottom, tTop));
    float tFar = max(tBottom, tTop);
    if (tNear >= tFar || tFar <= 0.0) {
        discard;
    }

    // Radial horizon distance fade eliminates rectangular mesh edge cutoffs
    vec3 entryPos = rayOrigin + rayDir * tNear;
    float horizDist = length(entryPos.xz - rayOrigin.xz);
    float horizonFade = (1.0 - smoothstep(420.0, 1080.0, horizDist)) * smoothstep(u_horizon_fade_low, u_horizon_fade_high, abs(rayDir.y));
    if (horizonFade < 0.01) {
        discard;
    }

    // Clamp ray segment length so low elevation rays do not explode step sizes
    // The march is bounded by twice the layer thickness: a low-angle ray no longer sums a long flat path through the
    // thin layer (that sum drew each cloud as a long streak). A steep ray crosses the layer in less than this bound.
    float marchLength = min(tFar - tNear, min(240.0, u_cloud_thickness * 2.0));
    const int numSteps = 20;
    float stepSize = marchLength / float(numSteps);
    vec3 rayStep = rayDir * stepSize;
    // Interleaved gradient noise (Jimenez 2014) offsets the first sample per pixel: no step banding along the ray.
    float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
    vec3 currentPos = rayOrigin + rayDir * (tNear + stepSize * jitter);

    vec3 sunDir = normalize(u_sun_direction);
    float cosTheta = dot(rayDir, sunDir);
    float hgScatter = clamp(henyeyGreenstein(cosTheta, 0.58), 0.0, 0.45);

    vec3 accumColor = vec3(0.0);
    float accumAlpha = 0.0;

    for (int i = 0; i < numSteps; i++) {
        float hFrac = 0.0;
        float density = sampleCloudDensity(currentPos, hFrac);

        if (density > 0.01) {
            // Secondary light sample toward sun for Beer-Lambert optical extinction
            float dummyH = 0.0;
            float shadowD1 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.22), dummyH);
            float shadowD2 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.55), dummyH);
            float opticalDepth = (shadowD1 * 0.6 + shadowD2 * 0.4) * 2.8;
            float lightTransmittance = exp(-opticalDepth);

            // Vertical self-shadowing: darker cool undersides, sunlit warm cloud tops
            float heightLight = mix(0.45, 1.0, smoothstep(0.05, 0.85, hFrac));
            float directFactor = clamp(lightTransmittance * heightLight, 0.0, 1.0);

            // Physically bounded shading (prevents HDR tonemapper pure-white blowout)
            vec3 shadowTint = mix(u_cloud_shadow_color.rgb, u_ambient_color.rgb, 0.35);
            vec3 litTint = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.25);
            vec3 stepColor = mix(shadowTint, litTint, directFactor);
            stepColor += u_sun_color.rgb * hgScatter * lightTransmittance * 0.35;
            stepColor = clamp(stepColor, vec3(0.25), vec3(1.05));

            float stepAlpha = 1.0 - exp(-density * stepSize * 0.085);
            accumColor += (1.0 - accumAlpha) * stepColor * stepAlpha;
            accumAlpha += (1.0 - accumAlpha) * stepAlpha;

            if (accumAlpha > 0.94) {
                break;
            }
        }

        currentPos += rayStep;
    }

    float finalAlpha = clamp(accumAlpha * horizonFade, 0.0, 0.92);
    if (finalAlpha < 0.01) {
        discard;
    }

    // Premultiplied-safe un-premultiply so blend_mix preserves soft translucent edges cleanly
    vec3 finalColor = accumAlpha > 0.001 ? (accumColor / accumAlpha) : u_cloud_base_color.rgb;
    ALBEDO = clamp(finalColor, vec3(0.25), vec3(1.05));
    ALPHA = finalAlpha;
}
