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

// Low Overworld Valley-Hugging Cloud Layer (clouds follow winding valleys while tall mountains poke through)
uniform float u_valley_cloud_altitude : hint_range(20.0, 140.0) = 62.0;
uniform float u_valley_cloud_thickness : hint_range(6.0, 48.0) = 22.0;
uniform float u_valley_cloud_density : hint_range(0.0, 3.0) = 0.72;
uniform float u_valley_has_terrain_map = 0.0;
uniform vec3 u_valley_map_origin = vec3(0.0, 56.0, 0.0);
uniform float u_valley_map_span = 2048.0;
uniform sampler2D u_valley_terrain_map : filter_linear, repeat_disable;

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
    float v = noise3D(p) * 0.52;
    v += noise3D(p * 2.07 + vec3(13.1, 7.7, 5.3)) * 0.26;
    v += noise3D(p * 4.21 + vec3(3.9, 19.4, 11.2)) * 0.14;
    v += noise3D(p * 8.37 + vec3(17.5, 4.1, 9.8)) * 0.08;
    return v;
}

// Henyey-Greenstein phase function for forward-scattering silver linings
float henyeyGreenstein(float cosTheta, float g) {
    float g2 = g * g;
    return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
}

// Cloud density at world position p. Sculpted 3D cumulus puffs with tapered bases, cauliflower turrets,
// and 4-octave 3D FBM billow erosion (eliminates flat-sheet bottoms and harsh cutouts).
float sampleCloudDensity(vec3 p, out float heightFraction, bool withErosion) {
    float layerBottom = u_cloud_altitude;
    float layerTop = u_cloud_altitude + u_cloud_thickness;
    heightFraction = clamp((p.y - layerBottom) / max(1.0, u_cloud_thickness), 0.0, 1.0);
    if (p.y < layerBottom || p.y > layerTop) return 0.0;

    vec3 advected = p + u_wind_offset;
    float column = cloud_column(advected.xz, u_cloud_coverage);
    if (column <= 0.0) return 0.0;

    // Tapered rounded base + billowing anvil/cumulus turret dome
    float base = 0.04 + (1.0 - column) * 0.18;
    float top = 0.34 + pow(column, 0.58) * 0.74;
    float body = smoothstep(base, base + 0.15, heightFraction) * smoothstep(top, top - 0.26, heightFraction);
    if (body <= 0.001) return 0.0;

    float density = body;
    if (withErosion) {
        float billow = fbm3D(advected * 0.036 + vec3(9.1, 3.7, 5.3));
        float wisp = noise3D(advected * 0.165 + vec3(2.3, 8.1, 4.4));
        float edgeErode = mix(0.72, 0.44, column);
        float erosion = (1.0 - billow) * edgeErode * (0.35 + 0.65 * heightFraction) + (1.0 - wisp) * 0.22;
        density = smoothstep(0.05, 0.58, density - erosion);
    }
    return clamp(density, 0.0, 1.0) * 2.4 * u_cloud_density;
}

// Low valley-hugging cloud field: follows winding river valleys & basins while tall mountains poke cleanly through.
float sampleValleyCloudDensity(vec3 p, out float hFrac) {
    float vBottom = u_valley_cloud_altitude;
    float vTop = u_valley_cloud_altitude + u_valley_cloud_thickness;
    hFrac = clamp((p.y - vBottom) / max(1.0, u_valley_cloud_thickness), 0.0, 1.0);
    if (p.y < vBottom || p.y > vTop) return 0.0;

    vec2 advXZ = p.xz + u_wind_offset.xz * 0.28;
    vec2 q = advXZ * 0.0042;
    vec2 warp = vec2(cloud_noise2D(q * 0.75 + vec2(3.1, 8.7)), cloud_noise2D(q * 0.75 + vec2(9.4, 2.3))) - 0.5;
    float valleyChannel = 1.0 - abs(cloud_noise2D(q + warp * 1.45) * 2.0 - 1.0);
    float valleyMask = smoothstep(0.42, 0.84, valleyChannel);

    if (u_valley_has_terrain_map > 0.5) {
        vec2 mapUV = (p.xz - u_valley_map_origin.xz) / max(1.0, u_valley_map_span) + 0.5;
        if (all(greaterThanEqual(mapUV, vec2(0.01))) && all(lessThanEqual(mapUV, vec2(0.99)))) {
            vec2 tSample = texture(u_valley_terrain_map, mapUV).rg;
            float terrainElevY = u_valley_map_origin.y + tSample.r * 96.0;
            float watershedVal = tSample.g;
            float belowPeak = 1.0 - smoothstep(p.y - 4.0, p.y + 6.0, terrainElevY);
            valleyMask = mix(valleyMask, clamp(watershedVal * 0.75 + valleyChannel * 0.45, 0.0, 1.0), 0.70) * belowPeak;
        }
    }

    if (valleyMask <= 0.02) return 0.0;
    float vertProfile = smoothstep(0.0, 0.14, hFrac) * smoothstep(1.0, 0.34, hFrac);
    float wisp = fbm3D((p + u_wind_offset * 0.25) * 0.048);
    float d = valleyMask * vertProfile * smoothstep(0.24, 0.72, wisp);
    return clamp(d * u_valley_cloud_density, 0.0, 1.0);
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

    // Radial horizon distance + smooth cubic elevation fade eliminates rectangular mesh edge cutoffs
    vec3 entryPos = rayOrigin + rayDir * tNear;
    float horizDist = length(entryPos.xz - rayOrigin.xz);
    float elevFade = smoothstep(u_horizon_fade_low, u_horizon_fade_high, abs(rayDir.y));
    float horizonFade = (1.0 - smoothstep(380.0, 1080.0, horizDist)) * elevFade * elevFade;
    if (horizonFade < 0.01) {
        discard;
    }

    // 44-step high-resolution raymarch with IGN jitter eliminates visible step slicing on cloud edges
    float marchLength = min(tFar - tNear, max(210.0, u_cloud_thickness * 4.6));
    const int numSteps = 44;
    float stepSize = marchLength / float(numSteps);
    vec3 rayStep = rayDir * stepSize;
    float jitter = fract(52.9829189 * fract(dot(FRAGCOORD.xy, vec2(0.06711056, 0.00583715))));
    vec3 currentPos = rayOrigin + rayDir * (tNear + stepSize * jitter);

    vec3 sunDir = normalize(u_sun_direction);
    float cosTheta = dot(rayDir, sunDir);
    float hgScatter = clamp(henyeyGreenstein(cosTheta, 0.72) * 0.72 + henyeyGreenstein(cosTheta, 0.22) * 0.28, 0.0, 0.85);

    vec3 accumColor = vec3(0.0);
    float accumAlpha = 0.0;

    for (int i = 0; i < numSteps; i++) {
        float hFrac = 0.0;
        float density = sampleCloudDensity(currentPos, hFrac, true);

        if (density > 0.008) {
            // 3-sample Beer-Powder light marching toward sun for billowing self-shadow & bright sun-rim crests
            float dummyH = 0.0;
            float shadowD1 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.14), dummyH, true);
            float shadowD2 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.36), dummyH, false);
            float shadowD3 = sampleCloudDensity(currentPos + sunDir * (u_cloud_thickness * 0.70), dummyH, false);
            float opticalDepth = (shadowD1 * 0.45 + shadowD2 * 0.35 + shadowD3 * 0.20) * 3.8;
            float beer = exp(-opticalDepth);
            float powder = 1.0 - 0.65 * exp(-opticalDepth * 2.6);
            float lightTransmittance = clamp(beer * powder * 1.48, 0.0, 1.0);

            // Vertical self-shadowing: cool atmospheric undersides, warm sun-edge rim crests
            float heightLight = mix(0.24, 1.0, smoothstep(0.06, 0.82, hFrac));
            float directFactor = clamp(lightTransmittance * heightLight, 0.0, 1.0);
            float sunRim = smoothstep(0.42, 0.94, hFrac) * clamp(beer * 1.4, 0.0, 1.0) * smoothstep(-0.2, 0.85, cosTheta * 0.5 + 0.5);

            vec3 shadowTint = mix(u_cloud_shadow_color.rgb, u_ambient_color.rgb, 0.38) * 0.88;
            vec3 litTint = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.20) * 1.06;
            vec3 stepColor = mix(shadowTint, litTint, directFactor);
            stepColor += u_sun_color.rgb * (hgScatter * beer * 0.48 + sunRim * 0.22);
            stepColor = clamp(stepColor, vec3(0.26), vec3(1.10));

            float stepAlpha = 1.0 - exp(-density * stepSize * 0.082);
            accumColor += (1.0 - accumAlpha) * stepColor * stepAlpha;
            accumAlpha += (1.0 - accumAlpha) * stepAlpha;

            if (accumAlpha > 0.96) {
                break;
            }
        }

        currentPos += rayStep;
    }

    // High-altitude wispy cirrus / altocumulus veil above primary cumulus deck for multi-layer sky depth
    if (accumAlpha < 0.94 && rayDir.y > 0.04) {
        float cirrusAlt = layerTop + 56.0;
        float tCirrus = (cirrusAlt - rayOrigin.y) / rayDir.y;
        if (tCirrus > 0.0 && tCirrus < length(sceneWorld - rayOrigin)) {
            vec3 cirrusPos = rayOrigin + rayDir * tCirrus + u_wind_offset * 1.45;
            vec2 cq = cirrusPos.xz * 0.0028;
            float cWarp = cloud_noise2D(cq * 1.4) * 1.8;
            float cStreak = cloud_noise2D(vec2(cq.x * 2.2 + cWarp, cq.y * 0.85 - cWarp * 0.6)) * 0.62
                          + cloud_noise2D(vec2(cq.x * 4.8 + cWarp, cq.y * 1.9)) * 0.38;
            float cirrusAlpha = smoothstep(0.56, 0.84, cStreak) * 0.24 * (1.0 - smoothstep(1400.0, 3200.0, tCirrus));
            if (cirrusAlpha > 0.004) {
                vec3 cirrusCol = mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.24 + hgScatter * 0.35);
                accumColor += (1.0 - accumAlpha) * cirrusCol * cirrusAlpha;
                accumAlpha += (1.0 - accumAlpha) * cirrusAlpha;
            }
        }
    }

    float finalAlpha = clamp(accumAlpha * horizonFade, 0.0, 0.92);

    // Low valley-hugging cloud layer (visible below upper deck; tall mountains poke through via sceneDist clamp)
    float sceneDist = length(sceneWorld - rayOrigin);
    float vBottom = u_valley_cloud_altitude;
    float vTop = u_valley_cloud_altitude + u_valley_cloud_thickness;
    float vInvY = abs(rayDir.y) > 0.002 ? (1.0 / rayDir.y) : 500.0;
    float vt0 = (vBottom - rayOrigin.y) * vInvY;
    float vt1 = (vTop - rayOrigin.y) * vInvY;
    float vtNear = abs(rayDir.y) > 0.002 ? max(0.0, min(vt0, vt1)) : 0.0;
    float vtFar = abs(rayDir.y) > 0.002 ? min(max(vt0, vt1), sceneDist) : sceneDist;
    if (vtFar > vtNear + 1.0 && accumAlpha < 0.95) {
        float vSpan = min(vtFar - vtNear, 220.0);
        const int vSteps = 16;
        float vStep = vSpan / float(vSteps);
        vec3 vPos = rayOrigin + rayDir * (vtNear + vStep * jitter);
        for (int vi = 0; vi < vSteps; vi++) {
            float vh = 0.0;
            float vd = sampleValleyCloudDensity(vPos, vh);
            if (vd > 0.01) {
                float depthSoft = smoothstep(0.0, 6.0, sceneDist - (vtNear + vStep * (float(vi) + 0.5)));
                float va = (1.0 - exp(-vd * vStep * 0.055)) * depthSoft * (1.0 - smoothstep(420.0, 1280.0, length(vPos.xz - rayOrigin.xz)));
                vec3 vCol = mix(u_ambient_color.rgb * 1.15, mix(u_cloud_base_color.rgb, u_sun_color.rgb, 0.14), 0.55 + 0.45 * vh);
                accumColor += (1.0 - accumAlpha) * vCol * va;
                accumAlpha += (1.0 - accumAlpha) * va;
                finalAlpha = max(finalAlpha, clamp(accumAlpha, 0.0, 0.86));
                if (accumAlpha > 0.94) break;
            }
            vPos += rayDir * vStep;
        }
    }

    if (finalAlpha < 0.008) {
        discard;
    }

    // Premultiplied-safe un-premultiply + gentle sky-horizon tint near low viewing angles
    vec3 finalColor = accumAlpha > 0.001 ? (accumColor / accumAlpha) : u_cloud_base_color.rgb;
    finalColor = mix(mix(u_ambient_color.rgb * 1.25, u_cloud_base_color.rgb, 0.55), finalColor, smoothstep(0.05, 0.35, abs(rayDir.y)));
    ALBEDO = clamp(finalColor, vec3(0.28), vec3(1.06));
    ALPHA = finalAlpha;
}
