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
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                varying float v_is_monolith;
                void vertex() {
                    v_is_monolith = INSTANCE_CUSTOM.r;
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
                void fragment() {
                    float turbMain = wfFbm(vec2(UV.x * 7.5, UV.y * 2.8 - TIME * 1.85));
                    float turbDetail = wfFbm(vec2(UV.x * 16.0 + turbMain * 1.4, UV.y * 5.2 - TIME * 2.95));
                    float turbFine = wfFbm(vec2(UV.x * 26.0 - turbDetail * 1.1, UV.y * 9.0 - TIME * 3.80));
                    float crestFoam = smoothstep(0.22, 0.0, UV.y) * (0.55 + 0.45 * turbDetail);
                    float plungeFoam = smoothstep(0.62, 1.0, UV.y) * (0.60 + 0.40 * turbMain) * (1.0 - step(0.5, v_is_monolith) * 0.65);
                    float cascadeFoam = smoothstep(0.40, 0.84, turbMain * 0.60 + turbDetail * 0.40) * 0.78;
                    float foam = clamp(cascadeFoam + crestFoam + plungeFoam + turbFine * 0.24, 0.0, 1.0);
                    vec3 deepAqua = vec3(0.08, 0.50, 0.72);
                    vec3 midCascade = vec3(0.22, 0.76, 0.90);
                    vec3 brightFoam = vec3(0.88, 0.96, 0.96);
                    vec3 col = mix(deepAqua, midCascade, clamp(turbMain * 1.15, 0.0, 1.0));
                    col = mix(col, brightFoam, foam);
                    ALBEDO = min(col, vec3(0.94));
                    float edgeWarp = (turbMain - 0.5) * 0.14;
                    float sideFade = smoothstep(0.0, 0.20, UV.x + edgeWarp) * smoothstep(1.0, 0.80, UV.x + edgeWarp);
                    float topFade = smoothstep(0.0, 0.035, UV.y + (turbDetail - 0.5) * 0.02);
                    float monoBottomFade = smoothstep(1.0, 0.65, UV.y - (turbMain - 0.5) * 0.05);
                    float groundBottomFade = smoothstep(1.0, 0.80, UV.y - (turbMain - 0.5) * 0.06);
                    float bottomFade = mix(groundBottomFade, monoBottomFade, step(0.5, v_is_monolith));
                    float baseAlpha = clamp(0.28 + foam * 0.26 + turbDetail * 0.06, 0.22, 0.58);
                    ALPHA = min(0.58, baseAlpha * sideFade * topFade * bottomFade);
                }
                """
        };
        _radialWaterfallMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildWaterfallCurtainMesh() };
        _radialWaterfallMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowWaterfalls", Multimesh = _radialWaterfallMultiMesh, MaterialOverride = new ShaderMaterial { Shader = wfShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallMultiMeshInst);

        var mistShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_back, unshaded;
                void fragment() {
                    float ndv = max(dot(normalize(NORMAL), normalize(VIEW)), 0.0);
                    float radialFalloff = pow(ndv, 1.55);
                    float billow = 0.76 + 0.24 * sin(UV.x * 12.566 + TIME * 0.9) * cos(UV.y * 8.0 - TIME * 0.7);
                    float heightFade = smoothstep(0.0, 0.22, UV.y) * smoothstep(1.0, 0.18, UV.y);
                    ALBEDO = vec3(0.76, 0.92, 0.96);
                    ALPHA = clamp(radialFalloff * billow * heightFade * 0.35, 0.0, 0.35);
                }
                """
        };
        _radialWaterfallMistMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildWaterfallMistCloudMesh() };
        _radialWaterfallMistMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowWaterfallMist", Multimesh = _radialWaterfallMistMultiMesh, MaterialOverride = new ShaderMaterial { Shader = mistShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallMistMultiMeshInst);

        var plungeShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, diffuse_burley, specular_schlick_ggx;
                void fragment() {
                    vec2 p = UV * 2.0 - 1.0;
                    float dist = length(p);
                    float ang = atan(p.y, p.x);

                    vec3 deepCenter = vec3(0.03, 0.28, 0.36);
                    vec3 midWater = vec3(0.08, 0.52, 0.58);
                    vec3 waterCol = mix(deepCenter, midWater, smoothstep(0.10, 0.72, dist));

                    float rippleWave = 0.5 + 0.5 * sin(dist * 26.0 - TIME * 4.2 + sin(ang * 3.0) * 0.35);
                    float rippleMask = smoothstep(0.12, 0.28, dist) * smoothstep(0.96, 0.35, dist);
                    float rippleCrest = smoothstep(0.62, 0.96, rippleWave) * rippleMask;
                    waterCol = mix(waterCol, vec3(0.12, 0.62, 0.66), rippleCrest * 0.28);

                    float angNoise = 0.5 + 0.5 * sin(ang * 5.0 + TIME * 2.1) * cos(ang * 3.0 - TIME * 1.5);
                    float impactRing = smoothstep(0.14, 0.0, abs(dist - 0.19 + (angNoise - 0.5) * 0.04));
                    float innerChurn = smoothstep(0.30, 0.06, dist) * (0.35 + 0.45 * rippleWave);
                    float splashMask = step(dist, 0.32) * smoothstep(0.32, 0.22, dist);
                    float splashFoam = clamp((impactRing * 0.72 + innerChurn * 0.48) * splashMask, 0.0, 0.85);
                    vec3 foamCol = vec3(0.76, 0.90, 0.92);
                    vec3 finalCol = mix(waterCol, foamCol, splashFoam);
                    finalCol = mix(finalCol, vec3(0.03, 0.16, 0.20), smoothstep(0.76, 0.94, dist) * 0.55);

                    float shorelineAlpha = smoothstep(0.95, 0.72, dist);
                    float waterAlpha = mix(0.68, 0.54, smoothstep(0.0, 0.75, dist));

                    ALBEDO = finalCol;
                    EMISSION = min(finalCol * 0.08 + vec3(0.01, 0.04, 0.05) * rippleCrest, vec3(0.08));
                    ROUGHNESS = mix(0.10, 0.42, splashFoam);
                    SPECULAR = 0.68;
                    ALPHA = clamp((waterAlpha + splashFoam * 0.20) * shorelineAlpha, 0.0, 0.84);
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
        _radialPlungePoolMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = totalCount, VisibleInstanceCount = totalCount, Mesh = BuildPlungePoolDiscMesh(plungeMat, sourceRockMat) };
        _radialPlungePoolMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowPlungePools", Multimesh = _radialPlungePoolMultiMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialPlungePoolMultiMeshInst);

        _radialWaterfallSourceRockMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = Math.Max(1, sourceRockCount), VisibleInstanceCount = sourceRockCount, Mesh = BuildCraggyOverhangShelfMesh() };
        _radialWaterfallSourceRockMultiMeshInst = new MultiMeshInstance3D { Name = "RadialWaterfallSourceRocks", Multimesh = _radialWaterfallSourceRockMultiMesh, MaterialOverride = sourceRockMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialWaterfallSourceRockMultiMeshInst);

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
        _radialWaterfallMultiMesh!.SetInstanceTransform(idx, new Transform3D(wfBasis, topPos));
        _radialWaterfallMultiMesh.SetInstanceCustomData(idx, new GColor(isMonolith ? 1.0f : 0.0f, 0.0f, 0.0f, 0.0f));

        float mistR = width * 0.72f * 1.6f;
        Basis mistBasis = orient.ScaledLocal(new GVector3(mistR, mistR * 0.58f, mistR));
        _radialWaterfallMistMultiMesh!.SetInstanceTransform(idx, new Transform3D(mistBasis, plungePos + up * (mistR * 0.14f)));

        float poolR = isMonolith ? 0.01f : (isHeroCliff ? 13.5f : MathF.Max(10.0f, width * 1.15f));
        float poolYScale = isMonolith ? 0.01f : 1.0f;
        GVector3 poolTargetPos = isMonolith ? (plungePos - up * 2.5f) : plungePos;
        Basis poolOrient = orient;
        Basis poolBasis = poolOrient.ScaledLocal(new GVector3(poolR, poolYScale, poolR * 0.92f));
        _radialPlungePoolMultiMesh!.SetInstanceTransform(idx, new Transform3D(poolBasis, poolTargetPos));
    }
}
