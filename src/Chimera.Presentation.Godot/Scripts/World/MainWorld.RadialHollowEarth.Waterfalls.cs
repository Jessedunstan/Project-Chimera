using System;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

public partial class MainWorld
{
    private readonly struct MonolithWaterfallAnchor(GVector3 topPos, GVector3 up, GVector3 forward, float widthMeters, float dropHeightMeters)
    {
        public readonly GVector3 TopPos = topPos;
        public readonly GVector3 Up = up;
        public readonly GVector3 Forward = forward;
        public readonly float WidthMeters = widthMeters;
        public readonly float DropHeightMeters = dropHeightMeters;
    }

    private void EnsureRadialWaterfallsInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        if (_radialWaterfallMultiMeshInst != null && IsInstanceValid(_radialWaterfallMultiMeshInst) &&
            IsInstanceValid(_radialPlungePoolMultiMeshInst) && IsInstanceValid(_radialWaterfallSourceRockMultiMeshInst)) return;

        Span<HollowWaterfallAnchor> anchors = stackalloc HollowWaterfallAnchor[96];
        int cavityCount = HollowSphereGenerator.GenerateWaterfallAnchors(in _radialHollowConfig, anchors);

        GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);

        // Add dramatic waterfalls cascading off the rims of floating monoliths straight along radial gravity to the shell
        Span<MonolithWaterfallAnchor> monolithWaterfalls = stackalloc MonolithWaterfallAnchor[16];
        int monolithWfCount = 0;
        if (_radialHollowConfig.InnerRadius >= 100.0f)
        {
            ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);
            float minWfOrbit = _radialHollowConfig.InnerRadius >= 1500.0f ? _radialHollowConfig.InnerRadius * 0.48f : 225.0f;
            float minWfWidth = _radialHollowConfig.InnerRadius >= 1500.0f ? 32.0f : 10.2f;

            for (int i = 0; i < RadialFloatingMonolithCount && monolithWfCount < monolithWaterfalls.Length; i++)
            {
                EvaluateFloatingMonolithPlacement(
                    in _radialHollowConfig,
                    i,
                    ref mSeed,
                    out GVector3 dir,
                    out float orbitDist,
                    out float width,
                    out float height,
                    out float edgeAngle);

                // Keep PRNG stream 100% synchronized with MainWorld.RadialHollowEarth.Planetoids.cs
                for (int v = 0; v < RadialVinesPerMonolith; v++) mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);

                if ((width < minWfWidth && (i % 3) != 0) || orbitDist < minWfOrbit) continue;

                GVector3 monolithPos = sphereCenter + dir * orbitDist;
                GVector3 up = -(monolithPos - sphereCenter).Normalized();
                GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 right = refFwd.Cross(up).Normalized();
                GVector3 fwd = up.Cross(right).Normalized();

                GVector3 edgeDir = (right * MathF.Cos(edgeAngle) + fwd * MathF.Sin(edgeAngle)).Normalized();
                GVector3 lipPos = monolithPos + up * (height * 0.42f) + edgeDir * (width * 0.78f);
                float wfWidth = MathF.Max(8.5f, width * (_radialHollowConfig.InnerRadius >= 1500.0f ? 0.55f : 0.95f));
                float wfDrop = _radialHollowConfig.InnerRadius >= 1500.0f
                    ? Math.Clamp(height * 0.55f, 36.0f, 120.0f)
                    : Math.Clamp(24.0f + ((width - 6.5f) / 14.0f) * 12.0f, 24.0f, 36.0f);

                monolithWaterfalls[monolithWfCount++] = new MonolithWaterfallAnchor(lipPos, up, edgeDir, wfWidth, wfDrop);
            }
        }

        // Natural terrain waterfalls only (no copy-pasted cardinal pyramid mockups)
        int totalCount = cavityCount + monolithWfCount;
        int sourceRockCount = monolithWfCount;
        if (totalCount <= 0) return;

        var wfShader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                varying vec4 v_custom;
                {{RadialWaterDepthAndAaGlsl}}
                void vertex() {
                    v_custom = INSTANCE_CUSTOM;
                    float sway = sin(TIME * 2.2 + v_custom.g * 6.2831 + UV.y * 4.5) * 0.028 * UV.y;
                    VERTEX.x += sway;
                }
                float wfHash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123); }
                float wfNoise(vec2 p) {
                    vec2 i = floor(p); vec2 f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
                    return mix(mix(wfHash(i), wfHash(i + vec2(1.0, 0.0)), u.x), mix(wfHash(i + vec2(0.0, 1.0)), wfHash(i + vec2(1.0, 1.0)), u.x), u.y);
                }
                float wfFbm(vec2 p) {
                    float v = 0.0; float a = 0.5;
                    for (int i = 0; i < 3; i++) { v += a * wfNoise(p); p = p * 2.07 + vec2(13.7, 7.3); a *= 0.5; }
                    return v;
                }
                float wfCaustic(vec2 p, float t) {
                    vec2 warp = vec2(wfNoise(p * 1.4 + vec2(0.0, -t * 1.4)), wfNoise(p * 1.9 + vec2(5.2, -t * 1.9)));
                    vec2 q = p + warp * 0.65;
                    // Analytical 3-mode Fourier wave-interference caustic Light-Glyphs
                    float ph1 = q.x * 6.8 + sin(q.y * 3.1 - t * 2.4) * 1.35;
                    float ph2 = q.x * 10.7 - q.y * 2.6 - t * 3.1;
                    float ph3 = (q.x * 0.78 + q.y * 0.62) * 13.4 - t * 3.7;
                    float w1 = 1.0 - abs(sin(ph1));
                    float w2 = 1.0 - abs(sin(ph2));
                    float lens = clamp(0.52 + 0.24 * cos(ph1) + 0.16 * cos(ph2) + 0.12 * cos(ph3), 0.0, 1.0);
                    return clamp(pow(clamp(w1 * w2, 0.0, 1.0), 1.95) * 0.78 + pow(lens, 3.2) * 0.42, 0.0, 1.0);
                }
                void fragment() {
                    float isMono = step(0.5, v_custom.r);
                    float phase = v_custom.g * 6.2831853;
                    float dropScale = max(0.35, v_custom.b);
                    float widthScale = max(0.5, v_custom.a);
                    float flowSpeed = 1.85 + dropScale * 0.75;
                    float t = TIME + phase;

                    vec2 flowUv = vec2(UV.x * 7.5 * widthScale, UV.y * (2.6 * dropScale) - t * flowSpeed);
                    float turbMain = wfFbm(flowUv);
                    float turbDetail = wfFbm(vec2(UV.x * 15.5 * widthScale + turbMain * 1.35, UV.y * (5.2 * dropScale) - t * (flowSpeed * 1.55)));
                    float turbFine = wfFbm(vec2(UV.x * 26.0 * widthScale - turbDetail * 1.05, UV.y * (9.0 * dropScale) - t * (flowSpeed * 2.05)));

                    float causticStreaks = wfCaustic(vec2(UV.x * 3.4 * widthScale, UV.y * (1.8 * dropScale)), t * (0.9 + 0.3 * dropScale));
                    float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                    float fresnel = pow(clamp(1.0 - ndv, 0.0, 1.0), 2.15);

                    float crestFoam = smoothstep(0.24, 0.0, UV.y) * (0.58 + 0.42 * turbDetail);
                    float plungeFoam = smoothstep(0.58, 1.0, UV.y) * (0.64 + 0.36 * turbMain) * (1.0 - isMono * 0.55);
                    float cascadeFoam = smoothstep(0.38, 0.82, turbMain * 0.55 + turbDetail * 0.45) * 0.74;
                    float streakHighlight = causticStreaks * (0.58 + 0.42 * fresnel) * 0.88;
                    float foam = clamp(cascadeFoam + crestFoam + plungeFoam + streakHighlight + turbFine * 0.22, 0.0, 1.0);

                    vec3 deepAqua = vec3(0.06, 0.46, 0.68);
                    vec3 midCascade = vec3(0.18, 0.74, 0.89);
                    vec3 causticGlow = vec3(0.58, 0.94, 0.98);
                    vec3 brightFoam = vec3(0.90, 0.97, 0.98);

                    vec3 col = mix(deepAqua, midCascade, clamp(turbMain * 1.15, 0.0, 1.0));
                    col = mix(col, causticGlow, clamp(causticStreaks * 0.65 + fresnel * 0.48, 0.0, 0.85));
                    col = mix(col, brightFoam, foam);
                    ALBEDO = min(col, vec3(0.96));

                    float edgeWarp = (turbMain - 0.5) * 0.14;
                    float sideFade = smoothstep(0.0, 0.20, UV.x + edgeWarp) * smoothstep(1.0, 0.80, UV.x + edgeWarp);
                    float topFade = smoothstep(0.0, 0.035, UV.y + (turbDetail - 0.5) * 0.02);
                    float monoBottomFade = smoothstep(1.0, 0.65, UV.y - (turbMain - 0.5) * 0.05);
                    float groundBottomFade = smoothstep(1.0, 0.80, UV.y - (turbMain - 0.5) * 0.06);
                    float bottomFade = mix(groundBottomFade, monoBottomFade, isMono);
                    float baseAlpha = clamp(0.28 + foam * 0.24 + fresnel * 0.18 + turbDetail * 0.06, 0.22, 0.68);
                    float depthDiff = eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 32.0);
                    float terrainFade = smoothstep(0.0, 1.4, depthDiff);
                    ALPHA = min(0.68, baseAlpha * sideFade * topFade * bottomFade * terrainFade);
                }
                """
        };
        _radialWaterfallMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildUpgradedWaterfallCurtainMesh() };
        _radialWaterfallMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowWaterfalls", Multimesh = _radialWaterfallMultiMesh, MaterialOverride = new ShaderMaterial { Shader = wfShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallMultiMeshInst);

        var mistShader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                varying vec4 v_custom;
                varying vec3 v_world_pos;
                {{RadialWaterDepthAndAaGlsl}}
                void vertex() {
                    v_custom = INSTANCE_CUSTOM;
                    float phase = v_custom.r * 6.2831853;
                    float windAz = v_custom.b;
                    float windStr = v_custom.a;
                    float h = clamp(UV.y, 0.0, 1.0);
                    float riseLift = sin(TIME * 1.15 + phase + UV.x * 6.2831) * 0.05 * h;
                    float gust = 0.82 + 0.18 * sin(TIME * 0.75 + phase * 1.7 + h * 2.6);
                    vec2 windDir = vec2(cos(windAz), sin(windAz));
                    float advect = pow(h, 1.30) * windStr * gust * 0.30;
                    float flare = 1.0 + h * 0.24;
                    VERTEX.xz *= flare;
                    VERTEX.x += windDir.x * advect;
                    VERTEX.z += windDir.y * advect;
                    VERTEX.y += riseLift + h * 0.12 * v_custom.g;
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                }
                float mistHash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123); }
                float mistNoise(vec2 p) {
                    vec2 i = floor(p); vec2 f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
                    return mix(mix(mistHash(i), mistHash(i + vec2(1.0, 0.0)), u.x), mix(mistHash(i + vec2(0.0, 1.0)), mistHash(i + vec2(1.0, 1.0)), u.x), u.y);
                }
                float mistFbm(vec2 p) {
                    float v = 0.0; float a = 0.5;
                    for (int i = 0; i < 3; i++) { v += a * mistNoise(p); p = p * 2.05 + vec2(9.1, 17.3); a *= 0.5; }
                    return v;
                }
                // Analytical 3-mode Fourier wave caustic Light-Glyph projected through waterfall spray & plunge-pool mist
                float mistFourierCaustic(vec2 p, float t) {
                    float ph0 = p.x * 2.35 + p.y * 1.15 - t * 1.65;
                    float ph1 = p.x * -1.82 + p.y * 3.14 - t * 1.32 + 1.07;
                    float ph2 = p.x * 3.41 + p.y * -2.28 + t * 1.88 + 2.19;
                    float web = 1.0 - abs(sin(ph0) * cos(ph1) - cos(ph2) * 0.55);
                    float lens = clamp(0.50 + 0.28 * cos(ph0) + 0.22 * cos(ph1) + 0.16 * cos(ph2), 0.0, 1.0);
                    return clamp(pow(clamp(web, 0.0, 1.0), 3.1) * 0.72 + pow(lens, 3.6) * 0.45, 0.0, 1.0);
                }
                // Lightweight analytical volumetric light shafts slicing through spray & mist (zero extra texture reads)
                float mistVolumetricLightShafts(vec3 worldPos, vec3 viewDir, vec3 beamViewDir, float uvY, float t, float wispMask) {
                    vec3 beamAxis = vec3(0.288675, 0.904534, 0.312348); // normalized core-sun shaft axis
                    vec3 perp = worldPos - beamAxis * dot(worldPos, beamAxis);
                    float s0 = 0.5 + 0.5 * cos(perp.x * 0.85 + perp.z * 0.52 - t * 0.55);
                    float s1 = 0.5 + 0.5 * sin(perp.z * 1.32 - perp.x * 0.74 + t * 0.41);
                    float beamRibbons = pow(s0 * s1, 1.65);
                    float heightMask = smoothstep(0.04, 0.24, uvY) * smoothstep(0.96, 0.16, uvY);
                    float forwardScatter = mix(0.45, 1.45, pow(clamp(dot(-viewDir, beamViewDir), 0.0, 1.0), 2.5));
                    return clamp(beamRibbons * heightMask * (0.35 + 0.65 * wispMask) * forwardScatter, 0.0, 1.2);
                }
                void fragment() {
                    float phase = v_custom.r * 6.2831853;
                    float energy = clamp(v_custom.g, 0.5, 1.6);
                    float windStr = v_custom.a;
                    vec3 viewDir = normalize(VIEW);
                    float ndv = abs(dot(normalize(NORMAL), viewDir));
                    float radialFalloff = pow(clamp(ndv, 0.0, 1.0), 1.95);

                    float t = TIME + phase;
                    vec2 driftUv = vec2(v_world_pos.x * 0.18 + v_world_pos.z * 0.16 - t * (0.28 * windStr), UV.y * 2.6 - t * (0.85 + 0.22 * energy));
                    float plumeFbm = mistFbm(driftUv);
                    float fineSpray = mistFbm(vec2(v_world_pos.z * 0.34 - v_world_pos.x * 0.28 + plumeFbm * 0.9, UV.y * 5.0 - t * 1.45));
                    float wispMask = smoothstep(0.28, 0.86, plumeFbm * 0.65 + fineSpray * 0.35);

                    // Projected wave caustics Light-Glyphs + slanted volumetric light shafts across spray and mist
                    vec2 causticProjUv = v_world_pos.xz * 0.42 + vec2(plumeFbm * 0.55, UV.y * 1.85);
                    float causticGlyph = mistFourierCaustic(causticProjUv, t * (0.85 + 0.2 * energy));
                    float causticMask = smoothstep(0.84, 0.06, UV.y) * (0.30 + 0.70 * wispMask);
                    vec3 beamViewDir = normalize((VIEW_MATRIX * vec4(0.288675, 0.904534, 0.312348, 0.0)).xyz);
                    float volShafts = mistVolumetricLightShafts(v_world_pos, viewDir, beamViewDir, UV.y, t, wispMask);

                    float baseSpray = smoothstep(0.05, 0.28, UV.y) * smoothstep(0.98, 0.26, UV.y);
                    float coreDense = mix(0.60, 1.0, COLOR.r);
                    float camDist = length(VERTEX);
                    float nearFade = smoothstep(4.0, 14.0, camDist);
                    float depthDiff = eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 32.0);
                    float terrainFade = smoothstep(0.0, 3.2, depthDiff);
                    vec3 sprayTint = mix(vec3(0.70, 0.90, 0.95), vec3(0.92, 0.98, 1.0), fineSpray * 0.6 + (1.0 - UV.y) * 0.35);
                    vec3 causticGlow = vec3(0.46, 0.92, 0.98) * (causticGlyph * causticMask * (0.28 + 0.12 * energy));
                    vec3 shaftGlow = vec3(0.78, 0.95, 1.0) * (volShafts * (0.24 + 0.10 * energy));
                    ALBEDO = min(sprayTint + causticGlow + shaftGlow, vec3(0.98));
                    float mistAlpha = radialFalloff * wispMask * baseSpray * coreDense * (0.26 + 0.10 * energy) + volShafts * radialFalloff * coreDense * 0.065;
                    ALPHA = clamp(mistAlpha, 0.0, 0.38) * nearFade * terrainFade;
                }
                """
        };
        _radialWaterfallMistMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildVerticalSprayMistPlumeMesh() };
        _radialWaterfallMistMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowWaterfallMist", Multimesh = _radialWaterfallMistMultiMesh, MaterialOverride = new ShaderMaterial { Shader = mistShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallMistMultiMeshInst);

        var plungeShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;
                varying vec4 v_custom;
                void vertex() {
                    v_custom = INSTANCE_CUSTOM;
                }
                float plHash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123); }
                float plNoise(vec2 p) {
                    vec2 i = floor(p); vec2 f = fract(p); vec2 u = f * f * (3.0 - 2.0 * f);
                    return mix(mix(plHash(i), plHash(i + vec2(1.0, 0.0)), u.x), mix(plHash(i + vec2(0.0, 1.0)), plHash(i + vec2(1.0, 1.0)), u.x), u.y);
                }
                float plFbm(vec2 p) {
                    float v = 0.0; float a = 0.5;
                    for (int i = 0; i < 3; i++) { v += a * plNoise(p); p = p * 2.03 + vec2(11.3, 5.7); a *= 0.5; }
                    return v;
                }
                float plFourierCaustic(vec2 p, float t) {
                    float ph0 = p.x * 9.4 + p.y * 4.2 - t * 1.85;
                    float ph1 = p.x * -6.1 + p.y * 10.8 - t * 1.42 + 0.95;
                    float ph2 = p.x * 12.7 - p.y * 8.3 + t * 2.15 + 2.10;
                    float web = 1.0 - abs(sin(ph0) * cos(ph1) - cos(ph2) * 0.52);
                    float lens = clamp(0.50 + 0.28 * cos(ph0) + 0.22 * cos(ph1) + 0.15 * cos(ph2), 0.0, 1.0);
                    return clamp(pow(clamp(web, 0.0, 1.0), 3.0) * 0.72 + pow(lens, 3.4) * 0.45, 0.0, 1.0);
                }
                void fragment() {
                    vec2 p = UV * 2.0 - 1.0;
                    float dist = length(p);
                    float phase = v_custom.r * 6.2831853;
                    float energy = max(0.5, v_custom.g);
                    vec2 strikeOffset = vec2(0.0, 0.08);
                    vec2 fromStrike = p - strikeOffset;
                    float strikeDist = length(fromStrike);
                    float ang = atan(fromStrike.y, fromStrike.x);

                    vec3 deepCenter = vec3(0.03, 0.28, 0.38);
                    vec3 midWater = vec3(0.08, 0.54, 0.62);
                    vec3 waterCol = mix(deepCenter, midWater, smoothstep(0.08, 0.76, dist));

                    float t = TIME + phase;
                    float turb = plFbm(vec2(cos(ang) * 2.4 + strikeDist * 3.5, sin(ang) * 2.4 - t * 0.85));
                    float causticFbm = plFbm(p * 6.5 + vec2(t * 0.45, -t * 0.55));
                    float causticGlyph = plFourierCaustic(p + (turb - 0.5) * 0.14, t);
                    float causticHighlight = clamp(max(smoothstep(0.56, 0.86, causticFbm) * 0.65, causticGlyph * 0.95), 0.0, 1.0) * smoothstep(0.90, 0.22, dist);
                    float mistShaftPool = smoothstep(0.70, 0.12, strikeDist) * (0.45 + 0.55 * sin(p.x * 5.2 + p.y * 2.8 - t * 0.75)) * 0.24;
                    waterCol = mix(waterCol, vec3(0.28, 0.84, 0.90), clamp(causticHighlight * 0.42 + mistShaftPool, 0.0, 0.62));

                    // Expanding concentric plunge-pool foam rings radiating outward from cascade strike
                    float ringSpeed = 0.42 + 0.14 * energy;
                    float ringCoord = strikeDist * 3.4 - t * ringSpeed + (turb - 0.5) * 0.32;
                    float ringPhaseA = fract(ringCoord);
                    float ringPhaseB = fract(ringCoord + 0.5);
                    float ringCrestA = smoothstep(0.08, 0.0, abs(ringPhaseA - 0.14)) * (0.55 + 0.45 * turb);
                    float ringCrestB = smoothstep(0.07, 0.0, abs(ringPhaseB - 0.14)) * (0.45 + 0.55 * plNoise(vec2(ang * 4.0, strikeDist * 7.0)));
                    float ringEnvelope = smoothstep(0.08, 0.22, strikeDist) * smoothstep(0.92, 0.32, dist);
                    float expandingRings = clamp((ringCrestA + ringCrestB * 0.75) * ringEnvelope, 0.0, 1.0);

                    // Turbulent whitewater impact boil & shoreline foam against rim boulders
                    float boilRipple = 0.5 + 0.5 * sin(strikeDist * 28.0 - t * 4.8 + turb * 3.2);
                    float impactRing = smoothstep(0.12, 0.0, abs(strikeDist - 0.18 + (turb - 0.5) * 0.05));
                    float innerChurn = smoothstep(0.30, 0.04, strikeDist) * (0.42 + 0.48 * boilRipple);
                    float shoreFoam = smoothstep(0.73, 0.88, dist + (turb - 0.5) * 0.08) * smoothstep(0.96, 0.84, dist) * 0.62;
                    float splashFoam = clamp(impactRing * 0.76 + innerChurn * 0.68 + expandingRings * 0.84 + shoreFoam, 0.0, 0.94);

                    float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                    float fresnel = pow(clamp(1.0 - ndv, 0.0, 1.0), 2.8);
                    vec3 foamCol = vec3(0.84, 0.95, 0.97);
                    vec3 finalCol = mix(waterCol, foamCol, splashFoam);
                    finalCol = mix(finalCol, vec3(0.45, 0.86, 0.92), fresnel * 0.26 * (1.0 - splashFoam));
                    finalCol = mix(finalCol, vec3(0.03, 0.16, 0.20), smoothstep(0.82, 0.95, dist) * 0.45);

                    float shorelineAlpha = smoothstep(0.96, 0.74, dist);
                    float waterAlpha = mix(0.72, 0.56, smoothstep(0.0, 0.78, dist));

                    ALBEDO = finalCol;
                    EMISSION = min(finalCol * 0.09 + vec3(0.03, 0.08, 0.10) * (causticHighlight + expandingRings * 0.55), vec3(0.14));
                    ROUGHNESS = mix(0.08, 0.48, splashFoam);
                    SPECULAR = 0.74;
                    ALPHA = clamp((waterAlpha + splashFoam * 0.24 + fresnel * 0.12) * shorelineAlpha, 0.0, 0.88);
                }
                """
        };
        var sourceRockMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    void fragment() {
                        ALBEDO = COLOR.rgb * 0.55;
                        ROUGHNESS = 0.94;
                        SPECULAR = 0.08;
                    }
                    """
            }
        };
        var plungeMat = new ShaderMaterial { Shader = plungeShader };
        _radialPlungePoolMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildPlungePoolDiscMesh(plungeMat, sourceRockMat) };
        _radialPlungePoolMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowPlungePools", Multimesh = _radialPlungePoolMultiMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialPlungePoolMultiMeshInst);

        _radialWaterfallSourceRockMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = Math.Max(1, sourceRockCount), VisibleInstanceCount = sourceRockCount, Mesh = BuildCraggyOverhangShelfMesh() };
        _radialWaterfallSourceRockMultiMeshInst = new MultiMeshInstance3D { Name = "RadialWaterfallSourceRocks", Multimesh = _radialWaterfallSourceRockMultiMesh, MaterialOverride = sourceRockMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallSourceRockMultiMeshInst);

        _radialHollowLoop.FluidSimulator.ClearCliffWaterfallEmitters();

        int idx = 0;
        for (int i = 0; i < cavityCount; i++)
        {
            ref readonly var wf = ref anchors[i];
            GVector3 up = new GVector3(wf.UpDirection.X, wf.UpDirection.Y, wf.UpDirection.Z).Normalized();
            GVector3 fwd = new GVector3(wf.ForwardDirection.X, wf.ForwardDirection.Y, wf.ForwardDirection.Z);
            fwd = (fwd - up * fwd.Dot(up)).Normalized();
            if (fwd.LengthSquared() < 1e-6f) fwd = GVector3.Forward;

            float wideW = MathF.Max(8.5f, wf.WidthMeters * 2.4f);
            float tallDrop = wf.DropHeightMeters * 1.4f;
            GVector3 topPos = new(wf.TopPosition.X, wf.TopPosition.Y, wf.TopPosition.Z);
            SetWaterfallAndMistTransform(idx++, sphereCenter, topPos, up, fwd, wideW, tallDrop, rockIdx: -1, isMonolith: false, isHeroCliff: false);
        }

        int rockIdx = 0;
        for (int m = 0; m < monolithWfCount; m++)
        {
            ref readonly var mwf = ref monolithWaterfalls[m];
            SetWaterfallAndMistTransform(idx++, sphereCenter, mwf.TopPos, mwf.Up, mwf.Forward, mwf.WidthMeters, mwf.DropHeightMeters, rockIdx++, isMonolith: true, isHeroCliff: false);
        }
    }

    private static void BuildHeroWaterfallAnchors(in HollowSphereConfig config, GVector3 sphereCenter, Span<MonolithWaterfallAnchor> heroWaterfalls)
    {
        float r = config.InnerRadius;
        ReadOnlySpan<GVector3> cardinalVps = stackalloc[]
        {
            new GVector3(0.0f, -(r - 3.0f), 0.0f),
            new GVector3(r - 5.0f, 0.0f, 0.0f),
            new GVector3(0.0f, r, 0.0f)
        };
        for (int h = 0; h < cardinalVps.Length && h < heroWaterfalls.Length; h++)
        {
            GVector3 vp = cardinalVps[h];
            GVector3 hUp = (sphereCenter - vp).Normalized();
            float ax = MathF.Abs(hUp.X), ay = MathF.Abs(hUp.Y), az = MathF.Abs(hUp.Z);
            GVector3 seedAxis = (ax <= ay && ax <= az) ? GVector3.Right : (ay <= az ? GVector3.Up : new GVector3(0.0f, 0.0f, 1.0f));
            GVector3 hFwd = (seedAxis - hUp * seedAxis.Dot(hUp)).Normalized();
            GVector3 hRight = hFwd.Cross(hUp).Normalized();

            float distAhead = 64.0f + h * 1.5f;
            float sideOffset = 0.0f;
            float crestAboveGround = 44.0f;
            float wfWidth = 15.5f + h * 0.8f;

            GVector3 groundGuess = vp + hFwd * distAhead + hRight * sideOffset;
            GVector3 groundDir = (groundGuess - sphereCenter).Normalized();
            float shellR = HollowSphereGenerator.EvaluateLocalInnerRadius(
                in config,
                new System.Numerics.Vector3(groundDir.X, groundDir.Y, groundDir.Z));
            GVector3 groundPos = sphereCenter + groundDir * shellR;

            GVector3 topPos = groundPos + hUp * crestAboveGround;
            float wfDrop = 28.5f; // Drops 28.5m down from 44m crest onto plunge pool at groundPos + hUp * 15.5f
            GVector3 wfFwd = (-hFwd * 0.86f + hRight * 0.51f).Normalized();
            heroWaterfalls[h] = new MonolithWaterfallAnchor(topPos, hUp, wfFwd, wfWidth, wfDrop);
        }
    }

    private static GVector3 ComputeWaterfallPlungePos(
        in HollowSphereConfig config,
        GVector3 sphereCenter,
        GVector3 topPos,
        GVector3 up,
        GVector3 fwd,
        float dropHeight,
        bool snapToShell)
    {
        GVector3 plungePos = topPos - up * dropHeight + fwd * 1.65f;
        if (!snapToShell) return plungePos;

        GVector3 plungeDir = (plungePos - sphereCenter).Normalized();
        float shellR = HollowSphereGenerator.EvaluateLocalInnerRadius(
            in config,
            new System.Numerics.Vector3(plungeDir.X, plungeDir.Y, plungeDir.Z));
        return sphereCenter + plungeDir * MathF.Max(4.0f, shellR - 0.45f);
    }

    private void SetWaterfallAndMistTransform(
        int idx,
        GVector3 sphereCenter,
        GVector3 topPos,
        GVector3 up,
        GVector3 fwd,
        float width,
        float dropHeight,
        int rockIdx,
        bool isMonolith,
        bool isHeroCliff)
    {
        GVector3 right = up.Cross(fwd).Normalized();
        Basis orient = new(right, up, fwd);

        GVector3 plungePos = ComputeWaterfallPlungePos(
            in _radialHollowConfig, sphereCenter, topPos, up, fwd, dropHeight, snapToShell: !isMonolith && !isHeroCliff);

        if (rockIdx >= 0 && _radialWaterfallSourceRockMultiMesh != null)
        {
            if (isHeroCliff)
            {
                float shelfW = width * 2.15f;
                float shelfH = 48.0f;
                float shelfD = Math.Clamp(width * 1.95f, 16.0f, 34.0f);
                Basis rockBasis = orient.ScaledLocal(new GVector3(shelfW, shelfH, shelfD));
                _radialWaterfallSourceRockMultiMesh.SetInstanceTransform(rockIdx, new Transform3D(rockBasis, topPos - fwd * (shelfD * 0.20f)));
            }
            else
            {
                float shelfW = width * 1.38f;
                float shelfH = Math.Clamp(width * 0.95f, 8.5f, 18.0f);
                float shelfD = Math.Clamp(width * 1.15f, 9.5f, 28.0f);
                Basis rockBasis = orient.ScaledLocal(new GVector3(shelfW, shelfH, shelfD));
                _radialWaterfallSourceRockMultiMesh.SetInstanceTransform(rockIdx, new Transform3D(rockBasis, topPos));
            }
        }

        Basis wfBasis = orient.ScaledLocal(new GVector3(width, dropHeight, 1.0f));
        float phaseOffset = (idx * 0.61803398875f) % 1.0f;
        float dropScale = Math.Clamp(dropHeight / 32.0f, 0.45f, 1.65f);
        float widthScale = Math.Clamp(width / 12.0f, 0.60f, 2.0f);

        _radialWaterfallMultiMesh!.SetInstanceTransform(idx, new Transform3D(wfBasis, topPos));
        _radialWaterfallMultiMesh.SetInstanceCustomData(idx, new GColor(isMonolith ? 1.0f : 0.0f, phaseOffset, dropScale, widthScale));

        // Deterministic radial-wind advection direction projected onto local tangential plane (right, fwd)
        GVector3 worldOutward = (plungePos - sphereCenter);
        GVector3 radialDir = worldOutward.LengthSquared() > 1e-6f ? worldOutward.Normalized() : -up;
        GVector3 globalWindAxis = new GVector3(0.32f, 0.88f, 0.35f).Normalized();
        GVector3 tangentWind = globalWindAxis.Cross(radialDir);
        if (tangentWind.LengthSquared() < 1e-5f) tangentWind = right;
        else tangentWind = tangentWind.Normalized();
        float windAzimuth = MathF.Atan2(tangentWind.Dot(fwd), tangentWind.Dot(right));
        float windStrength = Math.Clamp(0.65f + (dropHeight * 0.012f), 0.65f, 1.35f);

        float mistR = isMonolith
            ? Math.Clamp(width * 0.38f, 3.5f, 12.0f)
            : Math.Clamp(width * 0.62f, 4.5f, 11.5f);
        Basis mistBasis = orient.ScaledLocal(new GVector3(mistR, mistR * 1.05f, mistR));
        _radialWaterfallMistMultiMesh!.SetInstanceTransform(idx, new Transform3D(mistBasis, plungePos + up * (mistR * 0.08f)));
        _radialWaterfallMistMultiMesh.SetInstanceCustomData(idx, new GColor(phaseOffset, dropScale, windAzimuth, windStrength));

        float poolR = isMonolith ? 0.01f : (isHeroCliff ? 13.5f : MathF.Max(10.0f, width * 1.15f));
        float poolYScale = isMonolith ? 0.01f : 1.0f;
        GVector3 poolTargetPos = isMonolith ? (plungePos - up * 2.5f) : plungePos;
        Basis poolOrient = orient;
        Basis poolBasis = poolOrient.ScaledLocal(new GVector3(poolR, poolYScale, poolR * 0.92f));
        _radialPlungePoolMultiMesh!.SetInstanceTransform(idx, new Transform3D(poolBasis, poolTargetPos));
        _radialPlungePoolMultiMesh.SetInstanceCustomData(idx, new GColor(phaseOffset, dropScale, Math.Clamp(width / MathF.Max(1.0f, poolR), 0.3f, 1.5f), isMonolith ? 1.0f : 0.0f));

        if (_radialHollowLoop != null)
        {
            var emitter = new RadialCliffWaterfallEmitter
            {
                Id = idx + 1,
                SourcePosition = new System.Numerics.Vector3(topPos.X, topPos.Y, topPos.Z),
                RadialOutwardDir = new System.Numerics.Vector3(radialDir.X, radialDir.Y, radialDir.Z),
                PlungeTargetPosition = new System.Numerics.Vector3(plungePos.X, plungePos.Y, plungePos.Z),
                WidthMeters = width,
                DropDistanceMeters = dropHeight,
                FlowRateLitersPerSec = Math.Clamp(width * 16.0f + dropHeight * 2.5f, 120.0f, 480.0f),
                PlumePhase = phaseOffset * MathF.Tau,
                Active = 1,
                InjectsIntoFluidGrid = 1
            };
            _radialHollowLoop.FluidSimulator.RegisterCliffWaterfallEmitter(in emitter);
        }
    }

    private static void EmitWaterTriCwUv(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 na, GVector3 nb, GVector3 nc,
        GColor ca, GColor cb, GColor cc,
        GVector2 uva, GVector2 uvb, GVector2 uvc)
    {
        GVector3 avgN = na + nb + nc;
        if ((b - a).Cross(c - a).Dot(avgN) > 0.0f)
        {
            (b, c) = (c, b);
            (nb, nc) = (nc, nb);
            (cb, cc) = (cc, cb);
            (uvb, uvc) = (uvc, uvb);
        }
        st.SetNormal(na); st.SetColor(ca); st.SetUV(uva); st.AddVertex(a);
        st.SetNormal(nb); st.SetColor(cb); st.SetUV(uvb); st.AddVertex(b);
        st.SetNormal(nc); st.SetColor(cc); st.SetUV(uvc); st.AddVertex(c);
    }

    private static ArrayMesh BuildUpgradedWaterfallCurtainMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int xSegs = 14;
        const int ySegs = 22;
        for (int iy = 0; iy < ySegs; iy++)
        {
            float v0 = (float)iy / ySegs;
            float v1 = (float)(iy + 1) / ySegs;
            float y0 = -v0;
            float y1 = -v1;
            float wScale0 = 1.0f + 0.58f * MathF.Pow(v0, 0.82f);
            float wScale1 = 1.0f + 0.58f * MathF.Pow(v1, 0.82f);
            float zBase0 = MathF.Sin(v0 * MathF.PI * 0.5f) * 1.65f;
            float zBase1 = MathF.Sin(v1 * MathF.PI * 0.5f) * 1.65f;

            for (int ix = 0; ix < xSegs; ix++)
            {
                float u0 = (float)ix / xSegs;
                float u1 = (float)(ix + 1) / xSegs;
                float x0Top = (u0 - 0.5f) * wScale0;
                float x1Top = (u1 - 0.5f) * wScale0;
                float x0Bot = (u0 - 0.5f) * wScale1;
                float x1Bot = (u1 - 0.5f) * wScale1;

                float arch0 = 0.24f * MathF.Sin(u0 * MathF.PI);
                float arch1 = 0.24f * MathF.Sin(u1 * MathF.PI);
                float r00 = (arch0 * (0.35f + 0.65f * v0)) + (0.12f * MathF.Sin(u0 * MathF.PI * 3.0f + v0 * 2.4f) + 0.06f * MathF.Cos(u0 * MathF.PI * 5.0f - v0 * 3.2f)) * v0;
                float r10 = (arch1 * (0.35f + 0.65f * v0)) + (0.12f * MathF.Sin(u1 * MathF.PI * 3.0f + v0 * 2.4f) + 0.06f * MathF.Cos(u1 * MathF.PI * 5.0f - v0 * 3.2f)) * v0;
                float r11 = (arch1 * (0.35f + 0.65f * v1)) + (0.12f * MathF.Sin(u1 * MathF.PI * 3.0f + v1 * 2.4f) + 0.06f * MathF.Cos(u1 * MathF.PI * 5.0f - v1 * 3.2f)) * v1;
                float r01 = (arch0 * (0.35f + 0.65f * v1)) + (0.12f * MathF.Sin(u0 * MathF.PI * 3.0f + v1 * 2.4f) + 0.06f * MathF.Cos(u0 * MathF.PI * 5.0f - v1 * 3.2f)) * v1;

                GVector3 a = new(x0Top, y0, zBase0 + r00);
                GVector3 b = new(x1Top, y0, zBase0 + r10);
                GVector3 c = new(x1Bot, y1, zBase1 + r11);
                GVector3 d = new(x0Bot, y1, zBase1 + r01);

                GVector3 n0 = new GVector3((u0 - 0.5f) * 0.55f, 0.16f, 1.0f).Normalized();
                GVector3 n1 = new GVector3((u1 - 0.5f) * 0.55f, 0.16f, 1.0f).Normalized();
                GVector2 uv00 = new(u0, v0), uv10 = new(u1, v0), uv11 = new(u1, v1), uv01 = new(u0, v1);

                EmitWaterTriCwUv(st, a, b, c, n0, n1, n1, Colors.White, Colors.White, Colors.White, uv00, uv10, uv11);
                EmitWaterTriCwUv(st, a, c, d, n0, n1, n0, Colors.White, Colors.White, Colors.White, uv00, uv11, uv01);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildVerticalSprayMistPlumeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Two concentric rising plume skirts + billowing spray dome (UV.y = 0 at pool surface -> 1 at crest)
        ReadOnlySpan<(float rBase, float rTop, float hMax, float density)> shells = stackalloc[]
        {
            (0.48f, 0.86f, 1.35f, 1.00f),
            (0.76f, 1.12f, 0.92f, 0.65f)
        };
        const int ySegs = 8;
        const int lonSegs = 14;
        const float TwoPi = MathF.PI * 2.0f;

        for (int s = 0; s < shells.Length; s++)
        {
            var (rBase, rTop, hMax, density) = shells[s];
            GColor shellCol = new(density, density, density, 1.0f);

            for (int iy = 0; iy < ySegs; iy++)
            {
                float v0 = (float)iy / ySegs;
                float v1 = (float)(iy + 1) / ySegs;
                float y0 = -0.06f + v0 * hMax;
                float y1 = -0.06f + v1 * hMax;
                float rad0 = rBase + (rTop - rBase) * MathF.Sin(v0 * MathF.PI * 0.68f);
                float rad1 = rBase + (rTop - rBase) * MathF.Sin(v1 * MathF.PI * 0.68f);

                for (int il = 0; il < lonSegs; il++)
                {
                    float u0 = (float)il / lonSegs;
                    float u1 = (float)(il + 1) / lonSegs;
                    float p0 = u0 * TwoPi;
                    float p1 = u1 * TwoPi;
                    float c0 = MathF.Cos(p0), s0 = MathF.Sin(p0);
                    float c1 = MathF.Cos(p1), s1 = MathF.Sin(p1);
                    float lobe0 = 1.0f + 0.14f * MathF.Sin(p0 * 3.0f + v0 * 2.2f);
                    float lobe1 = 1.0f + 0.14f * MathF.Sin(p1 * 3.0f + v0 * 2.2f);

                    GVector3 a = new(c0 * rad0 * lobe0, y0, s0 * rad0 * lobe0);
                    GVector3 b = new(c1 * rad0 * lobe1, y0, s1 * rad0 * lobe1);
                    GVector3 c = new(c1 * rad1 * lobe1, y1, s1 * rad1 * lobe1);
                    GVector3 d = new(c0 * rad1 * lobe0, y1, s0 * rad1 * lobe0);

                    GVector3 na = new GVector3(c0, 0.35f, s0).Normalized();
                    GVector3 nb = new GVector3(c1, 0.35f, s1).Normalized();
                    EmitWaterTriCwUv(st, a, d, c, na, na, nb, shellCol, shellCol, shellCol, new(u0, v0), new(u0, v1), new(u1, v1));
                    EmitWaterTriCwUv(st, a, c, b, na, nb, nb, shellCol, shellCol, shellCol, new(u0, v0), new(u1, v1), new(u1, v0));
                }
            }
        }
        return st.Commit();
    }
}
