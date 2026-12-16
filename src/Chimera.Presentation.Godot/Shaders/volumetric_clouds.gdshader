shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

// Project Chimera - Volumetric Atmospheric Clouds Shader (Sprint 10.2 Refined)
// Evaluates the shared cloud field (cloud_field.gdshaderinc) as flat-based, round-topped columns with Beer-Lambert light extinction,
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

uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

#include "res://Shaders/cloud_field.gdshaderinc"

varying vec3 v_world_position;
varying vec3 v_camera_position;

// --- Procedural 3D Noise Primitives (Dave Hoskins hash13: precision-stable at any world coordinate) ---
float hash3D(vec3 p3) {
    p3 = fract(p3 * 0.1031);
    p3 += dot(p3, p3.zyx + 31.32);
    return fract((p3.x + p3.y) * p3.z);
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
    float v = noise3D(p) * 0.56;
    v += noise3D(p * 2.07 + vec3(13.1, 7.7, 5.3)) * 0.29;
    v += noise3D(p * 4.21 + vec3(3.9, 19.4, 11.2)) * 0.15;
    return v;
}

// Henyey-Greenstein phase function for forward-scattering silver linings
float henyeyGreenstein(float cosTheta, float g) {
    float g2 = g * g;
    return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
}

// Cloud density at world position p. Sculpted 3D cumulus puffs with tapered bases, cauliflower turrets,
// and 3-octave 3D FBM billow erosion (eliminates flat-sheet bottoms and harsh cutouts).
float sampleCloudDensity(vec3 p, out float heightFraction, bool withErosion) {
    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;
    heightFraction = clamp((p.y - layerBottom) / max(1.0, u_cloud_thickness), 0.0, 1.0);
    if (p.y < layerBottom || p.y > layerTop) return 0.0;

    vec3 advected = p + u_wind_offset;
    float column = cloud_column(advected.xz, u_cloud_coverage);
    if (column <= 0.0) return 0.0;

    // Tapered rounded base + rising dome top so thin edges lift smoothly and never form a flat ceiling sheet.
    float base = 0.04 + (1.0 - column) * 0.18;
    float top = 0.34 + pow(column, 0.60) * 0.72;
    float body = smoothstep(base, base + 0.16, heightFraction) * smoothstep(top, top - 0.28, heightFraction);
    if (body <= 0.001) return 0.0;

    float density = body;
    if (withErosion) {
        float billow = fbm3D(advected * 0.034 + vec3(9.1, 3.7, 5.3));
        float wisp = noise3D(advected * 0.145 + vec3(2.3, 8.1, 4.4));
        float erosion = (1.0 - billow) * 0.58 * (0.35 + 0.65 * heightFraction) + (1.0 - wisp) * 0.18;
        density = smoothstep(0.06, 0.62, density - erosion);
    }
    return clamp(density, 0.0, 1.0) * 2.3 * u_cloud_density;
}

void vertex() {
    v_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_camera_position = CAMERA_POSITION_WORLD;
}

void fragment() {
    vec3 rayOrigin = v_camera_position;
    vec3 rayDir = normalize(v_world_position - rayOrigin);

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
    float sceneDepth = texture(depth_texture, SCREEN_UV).r;
    vec4 sceneView = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, sceneDepth, 1.0);
    vec3 sceneWorld = (INV_VIEW_MATRIX * vec4(sceneView.xyz / sceneView.w, 1.0)).xyz;
    tFar = min(tFar, length(sceneWorld - rayOrigin));
    if (tNear >= tFar || tFar <= 0.0) {
        discard;
    }

    // Radial horizon distance + view elevation fade eliminates rectangular mesh edge cutoffs
    vec3 entryPos = rayOrigin + rayDir * tNear;
    float horizDist = length(entryPos.xz - rayOrigin.xz);
    float horizonFade = (1.0 - smoothstep(380.0, 1020.0, horizDist)) * smoothstep(u_horizon_fade_low, u_horizon_fade_high, abs(rayDir.y));
    if (horizonFade < 0.01) {
        discard;
    }

    // Allow oblique rays to traverse the full billowing cumulus depth without premature clipping
    float marchLength = min(tFar - tNear, max(200.0, u_cloud_thickness * 4.5));
    const int numSteps = 28;
    float stepSize = marchLength / float(numSteps);
    vec3 rayStep = rayDir * stepSize;
    float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
    vec3 currentPos = rayOrigin + rayDir * (tNear + stepSize * jitter);

    vec3 sunDir = normalize(u_sun_direction);
    float cosTheta = dot(rayDir, sunDir);
    float hgScatter = clamp(henyeyGreenstein(cosTheta, 0.62) * 0.75 + henyeyGreenstein(cosTheta, -0.25) * 0.25, 0.0, 0.55);

    vec3 accumColor = vec3(0.0);
    float accumAlpha = 0.0;

    for (int i = 0; i < numSteps; i++) {
        float hFrac = 0.0;
        float density = sampleCloudDensity(currentPos, hFrac, true);

        if (density > 0.008) {
            // 3-sample Beer-Powder light marching toward sun for billowing self-shadow & bright crests
            float dummyH = 0.0;
            float shadowD1 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.14), dummyH, true);
            float shadowD2 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.36), dummyH, false);
            float shadowD3 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.70), dummyH, false);
            float opticalDepth = (shadowD1 * 0.45 + shadowD2 * 0.35 + shadowD3 * 0.20) * 3.6;
            float beer = exp(-opticalDepth);
            float powder = 1.0 - 0.58 * exp(-opticalDepth * 2.4);
            float lightTransmittance = clamp(beer * powder * 1.40, 0.0, 1.0);

            // Vertical self-shadowing: cool blue-grey undersides, sunlit warm cloud tops
            float heightLight = mix(0.28, 1.0, smoothstep(0.06, 0.82, hFrac));
            float directFactor = clamp(lightTransmittance * heightLight, 0.0, 1.0);

            vec3 shadowTint = mix(u_cloud_shadow_color.rgb, u_ambient_color.rgb, 0.30) * 0.92;
            vec3 litTint = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.15) * 1.04;
            vec3 stepColor = mix(shadowTint, litTint, directFactor);
            stepColor += u_sun_color.rgb * hgScatter * beer * 0.42;
            stepColor = clamp(stepColor, vec3(0.28), vec3(1.05));

            float stepAlpha = 1.0 - exp(-density * stepSize * 0.075);
            accumColor += (1.0 - accumAlpha) * stepColor * stepAlpha;
            accumAlpha += (1.0 - accumAlpha) * stepAlpha;

            if (accumAlpha > 0.95) {
                break;
            }
        }

        currentPos += rayStep;
    }

    float finalAlpha = clamp(accumAlpha * horizonFade, 0.0, 0.92);
    if (finalAlpha < 0.008) {
        discard;
    }

    // Premultiplied-safe un-premultiply so blend_mix preserves soft translucent wisps cleanly
    vec3 finalColor = accumAlpha > 0.001 ? (accumColor / accumAlpha) : u_cloud_base_color.rgb;
    ALBEDO = clamp(finalColor, vec3(0.28), vec3(1.04));
    ALPHA = finalAlpha;
}
