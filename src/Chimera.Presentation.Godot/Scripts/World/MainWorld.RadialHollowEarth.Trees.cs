using System;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Smooth organic radial flora and dramatic waterfall rendering for Hollow Earth (<c>--radial-hollow-earth</c>)
/// and Floating Planetoids. Consumes <see cref="RadialFloraField"/> and orients every tree strictly
/// along <c>up = tree.UpDirection</c> (<c>-gDir</c> toward Dragon Sun on the Hollow Earth shell,
/// outward <c>+normalize(pos - planet.Center)</c> on planetoids). Uses sculpted multi-lobe canopies,
/// fluted bioluminescent mushroom caps, flared buttress trunks, catenary hanging vines, and
/// wide cavity + floating-monolith waterfalls with soft radial plunge-pool mist.
/// </summary>
public partial class MainWorld
{
    private const float TwoPiTrees = MathF.PI * 2.0f;

    private RadialFloraField? _radialFloraField;
    private MultiMesh? _radialTreeTrunkMultiMesh;
    private MultiMeshInstance3D? _radialTreeTrunkMultiMeshInst;
    private MultiMesh? _radialPalmTrunkMultiMesh;
    private MultiMeshInstance3D? _radialPalmTrunkMultiMeshInst;
    private MultiMesh? _radialTreeCanopyMultiMesh;
    private MultiMeshInstance3D? _radialTreeCanopyMultiMeshInst;
    private MultiMesh? _radialMushroomCapMultiMesh;
    private MultiMeshInstance3D? _radialMushroomCapMultiMeshInst;
    private MultiMesh? _radialMushroomStemMultiMesh;
    private MultiMeshInstance3D? _radialMushroomStemMultiMeshInst;
    private MultiMesh? _radialFernMultiMesh;
    private MultiMeshInstance3D? _radialFernMultiMeshInst;
    private MultiMesh? _radialHangingVineMultiMesh;
    private MultiMeshInstance3D? _radialHangingVineMultiMeshInst;
    private MultiMesh? _radialPineCanopyMultiMesh;
    private MultiMeshInstance3D? _radialPineCanopyMultiMeshInst;
    private MultiMesh? _radialRedwoodCrownMultiMesh;
    private MultiMeshInstance3D? _radialRedwoodCrownMultiMeshInst;
    private MultiMesh? _radialCactusMultiMesh;
    private MultiMeshInstance3D? _radialCactusMultiMeshInst;
    private MultiMesh? _radialBasaltVentMultiMesh;
    private MultiMeshInstance3D? _radialBasaltVentMultiMeshInst;
    private MultiMesh? _radialCrystalSpireMultiMesh;
    private MultiMeshInstance3D? _radialCrystalSpireMultiMeshInst;
    private MultiMesh? _radialPlungePoolMultiMesh;
    private MultiMeshInstance3D? _radialPlungePoolMultiMeshInst;
    private MultiMesh? _radialWaterfallSourceRockMultiMesh;
    private MultiMeshInstance3D? _radialWaterfallSourceRockMultiMeshInst;
    private MultiMesh? _radialHorizonSilhouetteMultiMesh;
    private MultiMeshInstance3D? _radialHorizonSilhouetteMultiMeshInst;
    private ShaderMaterial? _radialHorizonSilhouetteMaterial;
    private GVector3 _lastProofFloraPlayerPos;
    private bool _hasLastProofFloraPlayerPos;

    private void RefreshRadialTreesIfRecentered(System.Numerics.Vector3 playerPos)
    {
        if (_radialFloraField == null || _radialHollowLoop == null) return;
        System.Numerics.Vector3 dir = playerPos - _radialHollowConfig.SphereCenter;
        bool recentered = _radialHollowConfig.InnerRadius >= 1500.0f &&
            _radialFloraField.RecenterHollowTreesAround(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowLoop.DragonSun,
                dir);
        bool proofTeleported = _autoCaptureRadialBiomeProof &&
            (!_hasLastProofFloraPlayerPos ||
             _lastProofFloraPlayerPos.DistanceSquaredTo(new GVector3(playerPos.X, playerPos.Y, playerPos.Z)) > 16.0f);
        if (recentered || proofTeleported)
        {
            EnsureRadialTreesInitializedUnsafe(forceRebuild: true);
        }
        UpdateRadialFloraFx(playerPos);
    }

    private void EnsureRadialTreesInitializedUnsafe(bool forceRebuild = false)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;

        if (_radialFloraField == null)
        {
            _radialFloraField = new RadialFloraField(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowLoop.DragonSun,
                microTickIndex: 0);
            _radialHollowLoop?.SetFloraField(_radialFloraField);
        }

        if (!forceRebuild &&
            _radialTreeTrunkMultiMesh != null && _radialTreeTrunkMultiMesh.VisibleInstanceCount > 0 &&
            IsInstanceValid(_radialTreeTrunkMultiMeshInst) &&
            IsInstanceValid(_radialPalmTrunkMultiMeshInst) &&
            IsInstanceValid(_radialTreeCanopyMultiMeshInst) &&
            IsInstanceValid(_radialMushroomCapMultiMeshInst) &&
            IsInstanceValid(_radialMushroomStemMultiMeshInst) &&
            IsInstanceValid(_radialFernMultiMeshInst) &&
            IsInstanceValid(_radialHangingVineMultiMeshInst) &&
            IsInstanceValid(_radialPineCanopyMultiMeshInst) &&
            IsInstanceValid(_radialRedwoodCrownMultiMeshInst) &&
            IsInstanceValid(_radialCactusMultiMeshInst) &&
            IsInstanceValid(_radialBasaltVentMultiMeshInst) &&
            IsInstanceValid(_radialCrystalSpireMultiMeshInst) &&
            IsInstanceValid(_radialAmethystGeodeMultiMeshInst) &&
            IsInstanceValid(_radialSurfaceBoulderMultiMeshInst) &&
            IsInstanceValid(_radialLeafCardMultiMeshInst))
        {
            return;
        }

        int treeCount = _radialFloraField.Count;
        if (treeCount <= 0) return;

        float innerR = _radialHollowConfig.InnerRadius;
        GVector3 sphereCenter = new(
            _radialHollowConfig.SphereCenter.X,
            _radialHollowConfig.SphereCenter.Y,
            _radialHollowConfig.SphereCenter.Z);

        Span<MonolithWaterfallAnchor> heroAnchorsForClearance = stackalloc MonolithWaterfallAnchor[3];
        Span<GVector3> heroPlungePoolCenters = stackalloc GVector3[3];
        Span<GVector3> heroPlungePoolFootprints = stackalloc GVector3[3];
        BuildHeroWaterfallAnchors(in _radialHollowConfig, sphereCenter, heroAnchorsForClearance);
        for (int h = 0; h < heroAnchorsForClearance.Length; h++)
        {
            ref readonly var hwf = ref heroAnchorsForClearance[h];
            heroPlungePoolCenters[h] = ComputeWaterfallPlungePos(
                in _radialHollowConfig, sphereCenter, hwf.TopPos, hwf.Up, hwf.Forward, hwf.DropHeightMeters, snapToShell: false);
            heroPlungePoolFootprints[h] = ComputeWaterfallPlungePos(
                in _radialHollowConfig, sphereCenter, hwf.TopPos, hwf.Up, hwf.Forward, hwf.DropHeightMeters, snapToShell: true);
        }

        GVector3 proofPlayerPos = new(
            _radialHollowSnapshot.PlayerBody.Position.X,
            _radialHollowSnapshot.PlayerBody.Position.Y,
            _radialHollowSnapshot.PlayerBody.Position.Z);
        if (proofPlayerPos.LengthSquared() < 1e-6f)
        {
            proofPlayerPos = new GVector3(
                _radialHollowLoop.PlayerBody.Position.X,
                _radialHollowLoop.PlayerBody.Position.Y,
                _radialHollowLoop.PlayerBody.Position.Z);
        }
        _lastProofFloraPlayerPos = proofPlayerPos;
        _hasLastProofFloraPlayerPos = true;

        var trees = _radialFloraField.AllTrees;
        int activeTreeCount = 0;
        int nonPalmTrunkCount = 0;
        int palmCount = 0;
        int trunkCapCount = 0;
        int mushroomCount = 0;
        int fernCount = 0;
        int vineCount = 0;
        int pineCount = 0;
        int redwoodCount = 0;
        int cactusCount = 0;
        int basaltVentCount = 0;
        int crystalSpireCount = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            GVector3 pos = new(trees[i].RootPosition.X, trees[i].RootPosition.Y, trees[i].RootPosition.Z);
            if (ShouldSkipRadialFloraForClearance(trees[i].Archetype, pos, sphereCenter, innerR, proofPlayerPos, heroPlungePoolCenters, heroPlungePoolFootprints)) continue;
            switch (trees[i].Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree: activeTreeCount++; nonPalmTrunkCount++; trunkCapCount += 5; vineCount += 4; break;
                case RadialFloraArchetype.SpiralJunglePalm: activeTreeCount++; palmCount++; trunkCapCount += 2; break;
                case RadialFloraArchetype.BioluminescentMushroom: activeTreeCount++; mushroomCount++; break;
                case RadialFloraArchetype.TropicalFernCluster: fernCount++; break;
                case RadialFloraArchetype.AlpineConiferPine: activeTreeCount++; nonPalmTrunkCount++; pineCount++; break;
                case RadialFloraArchetype.GiantRedwoodSpire: activeTreeCount++; nonPalmTrunkCount++; redwoodCount++; break;
                case RadialFloraArchetype.MesaSaguaroCactus: cactusCount++; break;
                case RadialFloraArchetype.VolcanicBasaltVent: basaltVentCount++; break;
                case RadialFloraArchetype.AmethystCrystalSpire: crystalSpireCount++; break;
            }
        }

        const int PreallocLargeFloraCapacity = 8192;
        const int PreallocMediumFloraCapacity = 4096;
        int safeCanopies = Math.Max(1, trunkCapCount);
        int safeVines = Math.Max(1, vineCount);
        int trunkCapacity = Math.Max(PreallocLargeFloraCapacity, Math.Max(1, nonPalmTrunkCount));
        int palmCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, palmCount));
        int canopyCapacity = Math.Max(PreallocLargeFloraCapacity, safeCanopies);
        int fernCapacity = Math.Max(PreallocLargeFloraCapacity, Math.Max(1, fernCount));
        int mushroomCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, mushroomCount));
        int vineCapacity = Math.Max(PreallocMediumFloraCapacity, safeVines);
        int pineCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, pineCount));
        int redwoodCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, redwoodCount));
        int cactusCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, cactusCount));
        int basaltVentCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, basaltVentCount));
        int crystalCapacity = Math.Max(PreallocMediumFloraCapacity, Math.Max(1, crystalSpireCount));

        static void EnsureMultiMeshCapacity(MultiMesh? mm, int needed) { if (mm != null && mm.InstanceCount < needed) mm.InstanceCount = needed; }

        if (_radialTreeTrunkMultiMeshInst == null || !IsInstanceValid(_radialTreeTrunkMultiMeshInst))
            (_radialTreeTrunkMultiMesh, _radialTreeTrunkMultiMeshInst) = CreateRadialFloraLayer("RadialOrganicTreeTrunks", trunkCapacity, BuildFlaredButtressTrunkMesh(0.42f, 0.105f, 1.0f, 14), CreateRadialBarkShaderMaterial(), useCustomData: true, castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialTreeTrunkMultiMesh, trunkCapacity);

        if (_radialPalmTrunkMultiMeshInst == null || !IsInstanceValid(_radialPalmTrunkMultiMeshInst))
            (_radialPalmTrunkMultiMesh, _radialPalmTrunkMultiMeshInst) = CreateRadialFloraLayer("RadialRingedPalmTrunks", palmCapacity, BuildRingedPalmTrunkMesh(0.26f, 0.11f, 1.0f, 12), _radialTreeTrunkMultiMeshInst!.MaterialOverride, useCustomData: true, castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialPalmTrunkMultiMesh, palmCapacity);

        if (_radialTreeCanopyMultiMeshInst == null || !IsInstanceValid(_radialTreeCanopyMultiMeshInst))
            (_radialTreeCanopyMultiMesh, _radialTreeCanopyMultiMeshInst) = CreateRadialFloraLayer("RadialOrganicTreeCanopies", canopyCapacity, BuildOrganicCanopyClusterMesh(), CreateUpgradedRadialCanopyShaderMaterial(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialTreeCanopyMultiMesh, canopyCapacity);

        if (_radialMushroomCapMultiMeshInst == null || !IsInstanceValid(_radialMushroomCapMultiMeshInst))
            (_radialMushroomCapMultiMesh, _radialMushroomCapMultiMeshInst) = CreateRadialFloraLayer("RadialBioluminescentMushrooms", mushroomCapacity, BuildFlutedMushroomCapMesh(), CreateRadialMushroomShaderMaterial(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialMushroomCapMultiMesh, mushroomCapacity);

        if (_radialMushroomStemMultiMeshInst == null || !IsInstanceValid(_radialMushroomStemMultiMeshInst))
            (_radialMushroomStemMultiMesh, _radialMushroomStemMultiMeshInst) = CreateRadialFloraLayer("RadialBioluminescentMushroomStems", mushroomCapacity, BuildBioluminescentMushroomStemMesh(), _radialTreeTrunkMultiMeshInst!.MaterialOverride, useCustomData: true, castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialMushroomStemMultiMesh, mushroomCapacity);

        if (_radialFernMultiMeshInst == null || !IsInstanceValid(_radialFernMultiMeshInst))
            (_radialFernMultiMesh, _radialFernMultiMeshInst) = CreateRadialFloraLayer("RadialTropicalFerns", fernCapacity, BuildFernFrondClusterMesh(), CreateUpgradedRadialFernShaderMaterial(sphereCenter));
        EnsureMultiMeshCapacity(_radialFernMultiMesh, fernCapacity);

        if (_radialHangingVineMultiMeshInst == null || !IsInstanceValid(_radialHangingVineMultiMeshInst))
        {
            var vineMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                        varying vec2 v_uv;
                        varying float v_hang_t;
                        varying vec3 v_tang_view;
                        varying vec3 v_bitang_view;
                        float vine_leaf_bump(vec2 uv) {
                            float u_s = (uv.x - 0.5) * 2.0;
                            float au = abs(u_s);
                            float midrib = -exp(-au * 18.0) * 0.68;
                            float lat = pow(0.5 + 0.5 * cos((uv.y * 22.0 - au * 8.5) * 3.14159265), 2.8) * smoothstep(0.06, 0.24, au) * 0.50;
                            float micro = 0.14 * sin(uv.x * 48.0) * cos(uv.y * 54.0);
                            return midrib + lat + micro;
                        }
                        void vertex() {
                            v_uv = UV;
                            float tipWeight = clamp(-VERTEX.y, 0.0, 1.0);
                            v_hang_t = tipWeight;
                            VERTEX.x += sin(TIME * 1.65 + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.08 * tipWeight;
                            VERTEX.z += cos(TIME * 1.25 + tipWeight * 4.0) * 0.05 * tipWeight;
                            vec3 n = normalize(NORMAL);
                            vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                            vec3 tang = normalize(cross(up_r, n));
                            v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                            v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                        }
                        void fragment() {
                            if (v_uv.y < -0.05) {
                                ALPHA = 1.0;
                                ALPHA_SCISSOR_THRESHOLD = 0.44;
                                float eps = 0.014;
                                float s0 = 0.5 + 0.5 * sin(v_uv.x * 31.4159 + v_uv.y * 28.0);
                                float sx = 0.5 + 0.5 * sin((v_uv.x + eps) * 31.4159 + v_uv.y * 28.0);
                                float sy = 0.5 + 0.5 * sin(v_uv.x * 31.4159 + (v_uv.y + eps) * 28.0);
                                vec3 n_stem = normalize(NORMAL - normalize(v_tang_view) * ((sx - s0) * 1.6) - normalize(v_bitang_view) * ((sy - s0) * 1.1));
                                NORMAL = FRONT_FACING ? n_stem : -n_stem;
                                ALBEDO = COLOR.rgb * vec3(0.76, 0.72, 0.48) * mix(0.74, 1.14, s0);
                                ROUGHNESS = 0.88;
                                SPECULAR = 0.14;
                            } else {
                                float t = clamp(v_uv.y, 0.0, 1.0);
                                float u_s = (v_uv.x - 0.5) * 2.0;
                                float petiole = (1.0 - smoothstep(0.04, 0.09, abs(u_s))) * step(t, 0.18);
                                float tooth = 1.0 - 0.17 * max(0.0, sin(t * 26.0));
                                float blade_w = 0.92 * pow(sin(clamp((t - 0.04) / 0.96, 0.0, 1.0) * 3.14159265), 0.62) * (1.12 - 0.24 * t) * tooth;
                                float blade = step(0.04, t) * (1.0 - smoothstep(blade_w * 0.78, blade_w + 0.025, abs(u_s)));
                                ALPHA = max(petiole, blade);
                                ALPHA_SCISSOR_THRESHOLD = 0.44;
                                float h0 = vine_leaf_bump(v_uv);
                                float hx = vine_leaf_bump(v_uv + vec2(0.014, 0.0));
                                float hy = vine_leaf_bump(v_uv + vec2(0.0, 0.014));
                                vec3 n_leaf = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.2) - normalize(v_bitang_view) * ((hy - h0) * 2.2));
                                NORMAL = FRONT_FACING ? n_leaf : -n_leaf;
                                vec3 col = COLOR.rgb * mix(vec3(0.68, 0.76, 0.48), vec3(1.06, 1.16, 0.74), t * 0.75 + 0.25 * (1.0 - v_hang_t));
                                ALBEDO = col;
                                BACKLIGHT = col * vec3(0.95, 1.15, 0.54) * 0.55;
                                EMISSION = vec3(0.0);
                                ROUGHNESS = mix(0.68, 0.42, t);
                                SPECULAR = 0.26;
                            }
                        }
                        """
                }
            };
            (_radialHangingVineMultiMesh, _radialHangingVineMultiMeshInst) = CreateRadialFloraLayer("RadialHangingBioluminescentVines", vineCapacity, BuildCurvedVineMesh(), vineMat, castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        }
        EnsureMultiMeshCapacity(_radialHangingVineMultiMesh, vineCapacity);

        if (_radialPineCanopyMultiMeshInst == null || !IsInstanceValid(_radialPineCanopyMultiMeshInst))
            (_radialPineCanopyMultiMesh, _radialPineCanopyMultiMeshInst) = CreateRadialFloraLayer("RadialAlpinePineCrowns", pineCapacity, BuildConiferPineCrownMesh(), CreateUpgradedConiferNeedleShaderMaterial(), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialPineCanopyMultiMesh, pineCapacity);

        if (_radialRedwoodCrownMultiMeshInst == null || !IsInstanceValid(_radialRedwoodCrownMultiMeshInst))
            (_radialRedwoodCrownMultiMesh, _radialRedwoodCrownMultiMeshInst) = CreateRadialFloraLayer("RadialGiantRedwoodCrowns", redwoodCapacity, BuildRedwoodBoughCrownMesh(), CreateUpgradedConiferNeedleShaderMaterial(), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialRedwoodCrownMultiMesh, redwoodCapacity);

        if (_radialCactusMultiMeshInst == null || !IsInstanceValid(_radialCactusMultiMeshInst))
            (_radialCactusMultiMesh, _radialCactusMultiMeshInst) = CreateRadialFloraLayer("RadialMesaSaguaroCacti", cactusCapacity, BuildSaguaroCactusMesh(), CreateUpgradedRadialCactusShaderMaterial(sphereCenter), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialCactusMultiMesh, cactusCapacity);

        if (_radialBasaltVentMultiMeshInst == null || !IsInstanceValid(_radialBasaltVentMultiMeshInst))
            (_radialBasaltVentMultiMesh, _radialBasaltVentMultiMeshInst) = CreateRadialFloraLayer("RadialVolcanicBasaltVents", basaltVentCapacity, BuildVolcanicBasaltVentMesh(), CreateRadialBasaltVentShaderMaterial());
        EnsureMultiMeshCapacity(_radialBasaltVentMultiMesh, basaltVentCapacity);

        if (_radialCrystalSpireMultiMeshInst == null || !IsInstanceValid(_radialCrystalSpireMultiMeshInst))
            (_radialCrystalSpireMultiMesh, _radialCrystalSpireMultiMeshInst) = CreateRadialFloraLayer("RadialAmethystCrystalSpires", crystalCapacity, BuildAmethystCrystalSpireMesh(), CreateRadialCrystalShaderMaterial(), castShadow: GeometryInstance3D.ShadowCastingSetting.On);
        EnsureMultiMeshCapacity(_radialCrystalSpireMultiMesh, crystalCapacity);

        if (_radialAmethystGeodeMultiMeshInst == null || !IsInstanceValid(_radialAmethystGeodeMultiMeshInst))
        {
            _radialAmethystGeodeMaterial ??= CreateRadialAmethystGeodeShaderMaterial();
            (_radialAmethystGeodeMultiMesh, _radialAmethystGeodeMultiMeshInst) = CreateRadialFloraLayer("RadialAmethystGeodeVeins", crystalCapacity, BuildAmethystGeodeVeinMesh(), _radialAmethystGeodeMaterial, castShadow: GeometryInstance3D.ShadowCastingSetting.Off);
        }
        EnsureMultiMeshCapacity(_radialAmethystGeodeMultiMesh, crystalCapacity);

        BeginRadialFloraHarvestTracking(activeTreeCount, safeCanopies, safeVines);
        ResetRadialFloraFxSlots(activeTreeCount);
        int trunkIdx = 0, palmIdx = 0, canopyIdx = 0, mushIdx = 0, fernIdx = 0, vineIdx = 0, pineIdx = 0, redwoodIdx = 0, cactusIdx = 0, basaltVentIdx = 0, crystalIdx = 0;

        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            up = up.Normalized();

            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            if (fwd.LengthSquared() < 1e-6f || MathF.Abs(fwd.Normalized().Dot(up)) > 0.98f)
            {
                fwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Forward;
            }
            GVector3 baseRight = fwd.Cross(up).Normalized();
            GVector3 baseFwd = up.Cross(baseRight).Normalized();

            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            if (ShouldSkipRadialFloraForClearance(t.Archetype, rootPos, sphereCenter, innerR, proofPlayerPos, heroPlungePoolCenters, heroPlungePoolFootprints)) continue;

            SampleFloraVariation(rootPos, out float nYaw, out float nTilt, out float nHue, out float nCluster);

            // Deterministic per-tree yaw & organic lean/tilt around local surface normal
            float yawAngle = (nYaw * TwoPiTrees) + (t.ColorHue01 * 1.9f);
            float cosY = MathF.Cos(yawAngle);
            float sinY = MathF.Sin(yawAngle);
            GVector3 yawRight = (baseRight * cosY + baseFwd * sinY).Normalized();
            GVector3 yawFwd = up.Cross(yawRight).Normalized();

            float maxTilt = t.Archetype switch
            {
                RadialFloraArchetype.SpiralJunglePalm => 0.22f,
                RadialFloraArchetype.MegafaunaHomeTree => 0.12f,
                RadialFloraArchetype.BioluminescentMushroom => 0.16f,
                _ => 0.14f
            };
            float tiltAngle = (nTilt - 0.5f) * 2.0f * maxTilt;
            float tiltAzimuth = nCluster * TwoPiTrees;
            GVector3 tiltDir = (yawRight * MathF.Cos(tiltAzimuth) + yawFwd * MathF.Sin(tiltAzimuth)).Normalized();
            GVector3 tiltedUp = (up * MathF.Cos(tiltAngle) + tiltDir * MathF.Sin(tiltAngle)).Normalized();
            GVector3 right = yawFwd.Cross(tiltedUp).Normalized();
            GVector3 orthoFwd = right.Cross(tiltedUp).Normalized();
            Basis orient = new(right, tiltedUp, orthoFwd);

            float trunkScaleXZ = MathF.Max(0.28f, (t.TrunkRadiusMeters / 0.42f) * (0.86f + nCluster * 0.34f));
            float trunkHeight = MathF.Max(1.2f, t.HeightMeters * (0.70f + nTilt * 0.10f));
            float canopyR = MathF.Max(0.95f, t.CanopyRadiusMeters * (0.94f + nCluster * 0.32f));

            if (t.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                float fernSpread = Math.Clamp(t.CanopyRadiusMeters * (0.88f + nCluster * 0.28f), 0.38f, 6.2f);
                float fernHeight = Math.Clamp(t.HeightMeters * (0.96f + nTilt * 0.22f), 0.42f, 6.8f);
                float fernEmbed = Math.Clamp(fernHeight * 0.08f, 0.04f, 0.24f);
                GVector3 fernRoot = rootPos - tiltedUp * fernEmbed;
                Transform3D fernXf = new(orient.ScaledLocal(new GVector3(fernSpread, fernHeight, fernSpread)), fernRoot);
                _radialFernMultiMesh!.SetInstanceTransform(fernIdx, fernXf);
                GColor fCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.86f || t.ColorHue01 > 0.75f);
                _radialFernMultiMesh.SetInstanceColor(fernIdx, fCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, MathF.Max(0.45f, fernSpread), -1, default, 0, 0, 0, 0, -1, fernIdx, fernXf, fCol);
                fernIdx++;
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.MesaSaguaroCactus)
            {
                float cScaleXZ = MathF.Max(0.45f, (t.TrunkRadiusMeters / 0.32f) * (0.88f + nCluster * 0.28f));
                float cactusEmbed = Math.Clamp(t.HeightMeters * 0.26f, 1.45f, 2.05f);
                GVector3 cactusRoot = rootPos - tiltedUp * cactusEmbed;
                float cactusH = t.HeightMeters + cactusEmbed * 0.65f;
                Transform3D cactusXf = new(orient.ScaledLocal(new GVector3(cScaleXZ, cactusH, cScaleXZ)), cactusRoot);
                _radialCactusMultiMesh!.SetInstanceTransform(cactusIdx, cactusXf);
                GColor cCol = new(0.24f + nHue * 0.12f, 0.48f + nCluster * 0.14f, 0.18f + nTilt * 0.06f);
                _radialCactusMultiMesh.SetInstanceColor(cactusIdx, cCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, cactusH, canopyR, -1, default, 0, 0, 0, 0, -1, cactusIdx, cactusXf, cCol);
                cactusIdx++;
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.VolcanicBasaltVent)
            {
                float vScaleXZ = MathF.Max(0.65f, t.TrunkRadiusMeters * (1.25f + nCluster * 0.40f));
                float ventEmbed = Math.Clamp(t.HeightMeters * 0.24f, 1.45f, 2.15f);
                GVector3 ventRoot = rootPos - tiltedUp * ventEmbed;
                float ventH = t.HeightMeters + ventEmbed * 0.55f;
                Transform3D ventXf = new(orient.ScaledLocal(new GVector3(vScaleXZ, ventH, vScaleXZ)), ventRoot);
                _radialBasaltVentMultiMesh!.SetInstanceTransform(basaltVentIdx, ventXf);
                GColor vCol = new(0.26f + nHue * 0.08f, 0.22f + nTilt * 0.06f, 0.24f + nCluster * 0.06f);
                _radialBasaltVentMultiMesh.SetInstanceColor(basaltVentIdx, vCol);
                RegisterRadialBasaltVentAnchor(ventRoot, tiltedUp, ventH, vScaleXZ);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, ventH, canopyR, -1, default, 0, 0, 0, 0, -1, basaltVentIdx, ventXf, vCol);
                basaltVentIdx++;
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                float xScaleXZ = MathF.Max(0.55f, t.TrunkRadiusMeters * (1.15f + nCluster * 0.35f));
                float crystalEmbed = Math.Clamp(t.HeightMeters * 0.24f, 1.45f, 2.15f);
                GVector3 crystalRoot = rootPos - tiltedUp * crystalEmbed;
                float crystalH = t.HeightMeters + crystalEmbed * 0.55f;
                Transform3D crystalXf = new(orient.ScaledLocal(new GVector3(xScaleXZ, crystalH, xScaleXZ)), crystalRoot);
                _radialCrystalSpireMultiMesh!.SetInstanceTransform(crystalIdx, crystalXf);
                GColor xCol = nHue < 0.55f
                    ? new GColor(0.62f + nCluster * 0.16f, 0.24f + nTilt * 0.10f, 0.94f)
                    : new GColor(0.46f + nCluster * 0.14f, 0.34f + nTilt * 0.12f, 0.96f);
                _radialCrystalSpireMultiMesh.SetInstanceColor(crystalIdx, xCol);
                Transform3D geodeXf = new(orient.ScaledLocal(new GVector3(xScaleXZ * 1.18f, MathF.Max(0.75f, crystalH * 0.42f), xScaleXZ * 1.18f)), rootPos - tiltedUp * 0.14f);
                _radialAmethystGeodeMultiMesh!.SetInstanceTransform(crystalIdx, geodeXf);
                _radialAmethystGeodeMultiMesh.SetInstanceColor(crystalIdx, new GColor(0.24f + nHue * 0.08f, 0.18f + nTilt * 0.06f, 0.34f + nCluster * 0.10f));
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, crystalH, canopyR, -1, default, 0, 0, 0, 0, -1, crystalIdx, crystalXf, xCol);
                crystalIdx++;
                continue;
            }

            if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                float stemEmbed = Math.Clamp(t.HeightMeters * 0.25f, 1.25f, 1.85f);
                rootPos -= tiltedUp * stemEmbed;
                trunkHeight += stemEmbed * 0.55f;
                Transform3D stemXf = new(orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ)), rootPos);
                _radialMushroomStemMultiMesh!.SetInstanceTransform(mushIdx, stemXf);
                _radialMushroomStemMultiMesh.SetInstanceColor(mushIdx, new GColor(0.85f, 0.78f, 0.94f));
                _radialMushroomStemMultiMesh.SetInstanceCustomData(mushIdx, new GColor(1.0f, nHue, 0.0f, 1.0f));

                float capR = MathF.Min(2.2f, canopyR * (0.95f + nCluster * 0.28f));
                Basis capBasis = orient.ScaledLocal(new GVector3(capR, capR * (0.44f + nTilt * 0.14f), capR));
                GVector3 capPos = rootPos + tiltedUp * (trunkHeight * 0.96f);
                Transform3D capXf = new(capBasis, capPos);
                _radialMushroomCapMultiMesh!.SetInstanceTransform(mushIdx, capXf);
                GColor mCol;
                if (t.ColorHue01 > 0.75f)
                {
                    mCol = nHue < 0.55f
                        ? new GColor(0.76f, 0.28f, 0.96f)  // Amethyst-magenta cap
                        : new GColor(0.58f, 0.26f, 0.92f); // Deep violet-indigo cap
                }
                else if (t.ColorHue01 >= 0.48f)
                {
                    mCol = nHue < 0.55f
                        ? new GColor(0.12f, 0.76f, 0.94f)  // Deep teal-cyan cap
                        : new GColor(0.18f, 0.60f, 0.92f); // Cobalt-teal cap
                }
                else
                {
                    float bioMix = MathF.Min(1.0f, 0.45f * t.ColorHue01 + 0.55f * nHue);
                    mCol = bioMix switch
                    {
                        < 0.34f => new GColor(0.12f, 0.92f, 0.96f), // Electric cyan-jade
                        < 0.70f => new GColor(0.86f, 0.24f, 0.92f), // Magenta-violet
                        _ => new GColor(0.24f, 0.88f, 0.62f)        // Luminous sea-emerald
                    };
                }
                _radialMushroomCapMultiMesh.SetInstanceColor(mushIdx, mCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, capR, -1, stemXf, 0, 0, 0, 0, mushIdx, -1, capXf, mCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
                mushIdx++;
                continue;
            }

            // Embed flared buttress / ringed palm trunks 1.45m-2.20m into sloped DualContour terrain along -tiltedUp (+gDir) so roots never float
            float trunkEmbed = Math.Clamp(MathF.Max(1.45f, t.TrunkRadiusMeters * 2.15f), 1.45f, 2.20f);
            rootPos -= tiltedUp * trunkEmbed;
            trunkHeight += trunkEmbed * 0.55f;
            bool isPaleSilverBirch = t.Archetype == RadialFloraArchetype.MegafaunaHomeTree && (nHue > 0.68f || t.ColorHue01 > 0.68f);
            float barkStyle = t.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => 0.67f,
                RadialFloraArchetype.SpiralJunglePalm => 1.00f,
                _ => isPaleSilverBirch ? 0.33f : 0.00f
            };
            GColor trunkCol = t.Archetype switch
            {
                RadialFloraArchetype.GiantRedwoodSpire => new GColor(0.42f + nHue * 0.10f, 0.19f + nTilt * 0.06f, 0.13f + nCluster * 0.05f),
                RadialFloraArchetype.AlpineConiferPine => new GColor(0.38f + nHue * 0.10f, 0.28f + nTilt * 0.07f, 0.21f + nCluster * 0.05f),
                RadialFloraArchetype.SpiralJunglePalm => new GColor(0.44f + nHue * 0.10f, 0.36f + nTilt * 0.07f, 0.24f + nCluster * 0.05f),
                _ => isPaleSilverBirch
                    ? new GColor(0.74f + nHue * 0.12f, 0.70f + nTilt * 0.10f, 0.64f + nCluster * 0.08f)
                    : new GColor(0.36f + nHue * 0.12f, 0.24f + nTilt * 0.08f, 0.17f + nCluster * 0.07f)
            };

            if (t.Archetype == RadialFloraArchetype.SpiralJunglePalm)
            {
                // Dedicated slender curved ringed palm trunk (no oak-style forked boughs)
                float palmScaleXZ = MathF.Max(0.32f, (t.TrunkRadiusMeters / 0.26f) * (0.86f + nCluster * 0.28f));
                float palmHeight = MathF.Max(2.2f, t.HeightMeters * (0.82f + nTilt * 0.12f));
                Transform3D palmTrunkXf = new(orient.ScaledLocal(new GVector3(palmScaleXZ, palmHeight, palmScaleXZ)), rootPos);
                int assignedPalmSlot = palmIdx++;
                _radialPalmTrunkMultiMesh!.SetInstanceTransform(assignedPalmSlot, palmTrunkXf);
                _radialPalmTrunkMultiMesh.SetInstanceCustomData(assignedPalmSlot, new GColor(barkStyle, nCluster, 0.0f, 0.0f));
                _radialPalmTrunkMultiMesh.SetInstanceColor(assignedPalmSlot, trunkCol);

                System.Numerics.Vector3 palmDir = new(t.RootPosition.X - _radialHollowConfig.SphereCenter.X, t.RootPosition.Y - _radialHollowConfig.SphereCenter.Y, t.RootPosition.Z - _radialHollowConfig.SphereCenter.Z);
                HollowBiomeKind palmBiome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, palmDir, out _, out _, out _);
                float palmInwardH = _radialHollowConfig.InnerRadius - palmDir.Length();
                GColor pCol = EvaluateCanopyTintColor(nHue, t.ColorHue01, t.Bioluminescence01, warmShift: nCluster > 0.65f, palmBiome, palmInwardH);
                int slotCanopyStart = canopyIdx;
                GVector3 canopyTop = palmTrunkXf * PalmTrunkLocalApex;
                Basis canopyBasis0 = orient.ScaledLocal(new GVector3(canopyR * 1.10f, canopyR * 0.60f, canopyR * 1.10f));
                Transform3D palmXf0 = new(canopyBasis0, canopyTop);
                RecordRadialCanopyBaseTransform(canopyIdx, palmXf0);
                _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, palmXf0);
                _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol);

                if (canopyIdx < safeCanopies)
                {
                    float crownRot = 1.45f + nYaw * 2.0f;
                    Basis upperOrient = RotateBasisAroundUp(orient, tiltedUp, crownRot);
                    GVector3 upperOffset = (right * MathF.Cos(crownRot) + orthoFwd * MathF.Sin(crownRot)) * (canopyR * 0.16f);
                    Basis canopyBasis1 = upperOrient.ScaledLocal(new GVector3(canopyR * 0.78f, canopyR * 0.54f, canopyR * 0.78f));
                    Transform3D palmXf1 = new(canopyBasis1, canopyTop + tiltedUp * (canopyR * 0.36f) + upperOffset);
                    RecordRadialCanopyBaseTransform(canopyIdx, palmXf1);
                    _radialTreeCanopyMultiMesh.SetInstanceTransform(canopyIdx, palmXf1);
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol.Lightened(0.08f));
                }

                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, palmHeight, canopyR, -1, palmTrunkXf, slotCanopyStart, canopyIdx - slotCanopyStart, 0, 0, -1, assignedPalmSlot, palmTrunkXf, pCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
                continue;
            }

            Transform3D trunkXf = new(orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ)), rootPos);
            _radialTreeTrunkMultiMesh!.SetInstanceTransform(trunkIdx, trunkXf);
            int assignedTrunkSlot = trunkIdx;
            _radialTreeTrunkMultiMesh.SetInstanceCustomData(trunkIdx, new GColor(barkStyle, nCluster, 0.0f, 0.0f));
            _radialTreeTrunkMultiMesh.SetInstanceColor(trunkIdx++, trunkCol);

            if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree)
            {
                // 3 wide staggered non-intersecting umbrella tiers + 2 outer satellite sub-crown clusters
                System.Numerics.Vector3 treeDir = new(t.RootPosition.X - _radialHollowConfig.SphereCenter.X, t.RootPosition.Y - _radialHollowConfig.SphereCenter.Y, t.RootPosition.Z - _radialHollowConfig.SphereCenter.Z);
                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, treeDir, out _, out _, out _);
                float inwardH = _radialHollowConfig.InnerRadius - treeDir.Length();
                GColor cColMain = EvaluateCanopyTintColor(nHue, t.ColorHue01, t.Bioluminescence01, warmShift: false, biome, inwardH);
                GColor cColCrown = EvaluateCanopyTintColor(MathF.Abs(nHue - 0.25f), t.ColorHue01, MathF.Min(1.0f, t.Bioluminescence01 + 0.25f), warmShift: true, biome, inwardH);
                int slotCanopyStart = canopyIdx;
                int slotVineStart = vineIdx;

                for (int tier = 0; tier < 3 && canopyIdx < safeCanopies; tier++)
                {
                    float tierScale = 1.16f - (tier * 0.24f);
                    float tierY = trunkHeight * (0.72f + tier * 0.18f);
                    float tierRot = tier * 1.38f + nCluster * 0.9f;
                    Basis tierOrient = RotateBasisAroundUp(orient, tiltedUp, tierRot);
                    GVector3 radialJostle = (right * MathF.Cos(tierRot) + orthoFwd * MathF.Sin(tierRot)) * (canopyR * 0.12f * tier);
                    Basis tierBasis = tierOrient.ScaledLocal(new GVector3(canopyR * tierScale, canopyR * 0.58f * tierScale, canopyR * tierScale));
                    Transform3D tierXf = new(tierBasis, rootPos + tiltedUp * tierY + radialJostle);
                    RecordRadialCanopyBaseTransform(canopyIdx, tierXf);
                    _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, tierXf);
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, tier == 2 ? cColCrown : cColMain);
                }

                for (int sub = 0; sub < 2 && canopyIdx < safeCanopies; sub++)
                {
                    float subAngle = yawAngle + sub * 2.95f + 0.75f;
                    GVector3 subOffset = (right * MathF.Cos(subAngle) + orthoFwd * MathF.Sin(subAngle)) * (canopyR * 1.24f);
                    float subY = trunkHeight * (0.64f + sub * 0.18f);
                    float subScale = canopyR * (0.58f - sub * 0.06f);
                    Basis subOrient = RotateBasisAroundUp(orient, tiltedUp, subAngle);
                    Basis subBasis = subOrient.ScaledLocal(new GVector3(subScale, subScale * 0.58f, subScale));
                    Transform3D subXf = new(subBasis, rootPos + tiltedUp * subY + subOffset);
                    RecordRadialCanopyBaseTransform(canopyIdx, subXf);
                    _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, subXf);
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, sub == 1 ? cColCrown : cColMain);
                }

                // 4 curved catenary bioluminescent hanging vines around the outer skirt
                for (int v = 0; v < 4 && vineIdx < safeVines; v++)
                {
                    float vAngle = yawAngle + v * (TwoPiTrees * 0.25f) + nTilt * 0.9f;
                    GVector3 radialDir = (right * MathF.Cos(vAngle) + orthoFwd * MathF.Sin(vAngle)).Normalized();
                    GVector3 radialOff = radialDir * (canopyR * (0.46f + 0.16f * ((v & 1) == 0 ? 1.0f : 0.6f)));
                    float vineLen = trunkHeight * (0.44f + 0.14f * ((v % 3) * 0.5f));
                    GVector3 vineTop = rootPos + tiltedUp * (trunkHeight * 0.78f) + radialOff;
                    Basis vineOrient = RotateBasisAroundUp(orient, tiltedUp, vAngle);
                    Basis vineBasis = vineOrient.ScaledLocal(new GVector3(1.15f, vineLen, 1.15f));
                    Transform3D vineXf = new(vineBasis, vineTop);
                    RecordRadialVineBaseTransform(vineIdx, vineXf);
                    _radialHangingVineMultiMesh!.SetInstanceTransform(vineIdx, vineXf);
                    float vineTone = Math.Clamp(0.5f * nHue + 0.5f * ((v & 1) == 0 ? 0.25f : 0.78f), 0.0f, 1.0f);
                    GColor vCol = t.ColorHue01 > 0.75f
                        ? new GColor(0.36f + 0.12f * vineTone, 0.16f + 0.06f * vineTone, 0.56f + 0.14f * vineTone)
                        : (t.ColorHue01 >= 0.48f
                            ? new GColor(0.08f + 0.04f * vineTone, 0.34f + 0.08f * vineTone, 0.48f + 0.10f * vineTone)
                            : ((v & 1) == 0
                                ? new GColor(0.12f + 0.04f * vineTone, 0.30f + 0.05f * vineTone, 0.14f + 0.02f * vineTone)
                                : new GColor(0.16f + 0.04f * vineTone, 0.33f + 0.05f * vineTone, 0.15f + 0.03f * vineTone)));
                    _radialHangingVineMultiMesh.SetInstanceColor(vineIdx++, vCol);
                }

                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, slotCanopyStart, canopyIdx - slotCanopyStart, slotVineStart, vineIdx - slotVineStart, -1, -1, default, cColMain);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
            }
            else if (t.Archetype == RadialFloraArchetype.AlpineConiferPine)
            {
                float pineW = canopyR * (1.05f + nCluster * 0.25f);
                float pineH = MathF.Max(3.2f, t.HeightMeters * 0.76f);
                GVector3 crownPos = rootPos + tiltedUp * (t.HeightMeters * 0.28f + trunkEmbed * 0.55f);
                Transform3D pineXf = new(orient.ScaledLocal(new GVector3(pineW, pineH, pineW)), crownPos);
                _radialPineCanopyMultiMesh!.SetInstanceTransform(pineIdx, pineXf);
                GColor pineCol = new(0.14f + nHue * 0.08f, 0.34f + nCluster * 0.12f, 0.24f + nTilt * 0.08f);
                _radialPineCanopyMultiMesh.SetInstanceColor(pineIdx, pineCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, 0, 0, 0, 0, -1, pineIdx, pineXf, pineCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
                pineIdx++;
            }
            else if (t.Archetype == RadialFloraArchetype.GiantRedwoodSpire)
            {
                float rwW = canopyR * (1.15f + nCluster * 0.22f);
                float rwH = MathF.Max(8.0f, t.HeightMeters * 0.64f);
                GVector3 crownPos = rootPos + tiltedUp * (t.HeightMeters * 0.38f + trunkEmbed * 0.55f);
                Transform3D rwXf = new(orient.ScaledLocal(new GVector3(rwW, rwH, rwW)), crownPos);
                _radialRedwoodCrownMultiMesh!.SetInstanceTransform(redwoodIdx, rwXf);
                GColor rwCol = new(0.14f + nHue * 0.08f, 0.38f + nCluster * 0.12f, 0.14f + nTilt * 0.06f);
                _radialRedwoodCrownMultiMesh.SetInstanceColor(redwoodIdx, rwCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, 0, 0, 0, 0, -1, redwoodIdx, rwXf, rwCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
                redwoodIdx++;
            }
            else
            {
                // SpiralJunglePalm: 2 vertically separated banyan/frond crowns
                System.Numerics.Vector3 palmDir = new(t.RootPosition.X - _radialHollowConfig.SphereCenter.X, t.RootPosition.Y - _radialHollowConfig.SphereCenter.Y, t.RootPosition.Z - _radialHollowConfig.SphereCenter.Z);
                HollowBiomeKind palmBiome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, palmDir, out _, out _, out _);
                float palmInwardH = _radialHollowConfig.InnerRadius - palmDir.Length();
                GColor pCol = EvaluateCanopyTintColor(nHue, t.ColorHue01, t.Bioluminescence01, warmShift: nCluster > 0.65f, palmBiome, palmInwardH);
                int slotCanopyStart = canopyIdx;
                GVector3 canopyTop = rootPos + tiltedUp * trunkHeight;
                Basis canopyBasis0 = orient.ScaledLocal(new GVector3(canopyR * 1.10f, canopyR * 0.60f, canopyR * 1.10f));
                Transform3D palmXf0 = new(canopyBasis0, canopyTop);
                RecordRadialCanopyBaseTransform(canopyIdx, palmXf0);
                _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, palmXf0);
                _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol);

                if (canopyIdx < safeCanopies)
                {
                    float crownRot = 1.45f + nYaw * 2.0f;
                    Basis upperOrient = RotateBasisAroundUp(orient, tiltedUp, crownRot);
                    GVector3 upperOffset = (right * MathF.Cos(crownRot) + orthoFwd * MathF.Sin(crownRot)) * (canopyR * 0.16f);
                    Basis canopyBasis1 = upperOrient.ScaledLocal(new GVector3(canopyR * 0.78f, canopyR * 0.54f, canopyR * 0.78f));
                    Transform3D palmXf1 = new(canopyBasis1, canopyTop + tiltedUp * (canopyR * 0.36f) + upperOffset);
                    RecordRadialCanopyBaseTransform(canopyIdx, palmXf1);
                    _radialTreeCanopyMultiMesh.SetInstanceTransform(canopyIdx, palmXf1);
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol.Lightened(0.08f));
                }

                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, canopyR, assignedTrunkSlot, trunkXf, slotCanopyStart, canopyIdx - slotCanopyStart, 0, 0, -1, -1, default, pCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
            }
        }

        _radialTreeTrunkMultiMesh!.VisibleInstanceCount = trunkIdx;
        _radialPalmTrunkMultiMesh!.VisibleInstanceCount = palmIdx;
        _radialTreeCanopyMultiMesh!.VisibleInstanceCount = canopyIdx;
        _radialMushroomCapMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialMushroomStemMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialFernMultiMesh!.VisibleInstanceCount = fernIdx;
        _radialHangingVineMultiMesh!.VisibleInstanceCount = vineIdx;
        _radialPineCanopyMultiMesh!.VisibleInstanceCount = pineIdx;
        _radialRedwoodCrownMultiMesh!.VisibleInstanceCount = redwoodIdx;
        _radialCactusMultiMesh!.VisibleInstanceCount = cactusIdx;
        _radialBasaltVentMultiMesh!.VisibleInstanceCount = basaltVentIdx;
        _radialCrystalSpireMultiMesh!.VisibleInstanceCount = crystalIdx;
        _radialAmethystGeodeMultiMesh!.VisibleInstanceCount = crystalIdx;
        CompleteRadialFloraHarvestTracking();
        EnsureUpgradedRadialLeafCardLayerUnsafe(sphereCenter);
        UpdateRadialFloraFx(_radialHollowLoop.PlayerBody.Position);
        EnsureRadialSurfaceBouldersUpdatedUnsafe(sphereCenter);
        PopulateRadialUnderstoryClustersUnsafe(sphereCenter, innerR);
        EnsureRadialHorizonSilhouettesInitializedUnsafe(forceRebuild);
    }

    private void EnsureUpgradedRadialLeafCardLayerUnsafe(GVector3 sphereCenter)
    {
        if (_radialLeafCardMultiMeshInst != null && IsInstanceValid(_radialLeafCardMultiMeshInst)) return;
        _radialLeafCardMaterial = CreateUpgradedRadialLeafCardShaderMaterial(sphereCenter);
        _radialLeafCardMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxLod0LeafCards,
            VisibleInstanceCount = 0,
            Mesh = BuildDenseSerratedLeafSprayClusterMesh()
        };
        _radialLeafCardMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialForegroundLeafCards",
            Multimesh = _radialLeafCardMultiMesh,
            MaterialOverride = _radialLeafCardMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot!.AddChild(_radialLeafCardMultiMeshInst);
        _floraFxDirty = true;
    }

    private static ArrayMesh BuildDenseSerratedLeafSprayClusterMesh()
    {
        // 3 intersecting canted octagonal leaf-spray planes per instance (3x crown density, zero extra CPU loop cost)
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 8;
        GColor innerCol = new(0.76f, 0.80f, 0.68f, 1.0f);
        GColor outerCol = new(1.06f, 1.08f, 0.94f, 1.0f);
        Span<float> yAngles = stackalloc float[] { 0.0f, 0.92f, -0.92f };
        Span<float> xTilts = stackalloc float[] { 0.0f, 0.30f, -0.30f };
        for (int p = 0; p < 3; p++)
        {
            Basis rot = new Basis(GVector3.Up, yAngles[p]) * new Basis(GVector3.Right, xTilts[p]);
            float radius = p == 0 ? 0.64f : 0.58f;
            GVector3 center = rot * new GVector3(0f, 0f, 0.05f);
            GVector3 centerN = (rot * GVector3.Back).Normalized();
            GVector2 uvCenter = new(0.5f, 0.5f);
            for (int s = 0; s < sides; s++)
            {
                float a0 = (TwoPiTrees * s) / sides + (MathF.PI / sides);
                float a1 = (TwoPiTrees * (s + 1)) / sides + (MathF.PI / sides);
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                GVector3 p0 = rot * new GVector3(c0 * radius, s0 * radius, -0.025f);
                GVector3 p1 = rot * new GVector3(c1 * radius, s1 * radius, -0.025f);
                GVector3 n0 = (rot * new GVector3(c0 * 0.22f, s0 * 0.22f, 0.97f)).Normalized();
                GVector3 n1 = (rot * new GVector3(c1 * 0.22f, s1 * 0.22f, 0.97f)).Normalized();
                EmitTriCwUv(st, center, p0, p1, centerN, n0, n1, innerCol, outerCol, outerCol,
                    uvCenter, new GVector2(0.5f + c0 * 0.49f, 0.5f - s0 * 0.49f), new GVector2(0.5f + c1 * 0.49f, 0.5f - s1 * 0.49f));
            }
        }
        return st.Commit();
    }

    private ShaderMaterial CreateUpgradedRadialCanopyShaderMaterial(GVector3 sphereCenter)
        => CreateTier2CanopyCardShaderMaterial(sphereCenter);

    private static ShaderMaterial CreateUpgradedConiferNeedleShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float conifer_needle_height(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float twig_ridge = exp(-au * 16.0) * 0.72;
                        float needle_ridge = pow(0.5 + 0.5 * cos((uv.y * 56.0 - au * 20.0) * 3.14159265), 2.0) * 0.58;
                        float shoot_rib = 0.26 * sin((uv.y * 10.5 - au * 3.4) * 3.14159265);
                        return twig_ridge + needle_ridge + shoot_rib;
                    }
                    void vertex() {
                        v_uv = UV;
                        float tip_w = smoothstep(0.25, 1.0, UV.y);
                        float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.21, 0.29, 0.17));
                        VERTEX.x += sin(TIME * 1.85 + phase + UV.y * 3.0) * 0.022 * tip_w;
                        VERTEX.z += cos(TIME * 1.55 + phase * 1.3 + UV.x * 2.5) * 0.018 * tip_w;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float u_s = (v_uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float rachis = (1.0 - smoothstep(0.04, 0.11, au * (0.62 + 0.52 * t))) * step(t, 0.94);
                        float shoot_band = abs(sin((t * 10.5 - au * 3.4) * 3.14159265));
                        float needle_comb = 0.5 + 0.5 * cos((t * 56.0 - au * 20.0) * 3.14159265);
                        float env = sin(clamp(t * 0.88 + 0.10, 0.0, 1.0) * 3.14159265);
                        float bristle_edge = env * (0.78 + 0.24 * needle_comb + 0.14 * shoot_band);
                        float tip_bristles = 1.0 - smoothstep(0.76, 1.0, t - 0.16 * needle_comb * (1.0 - au * 0.5));
                        float needle_mask = (1.0 - smoothstep(bristle_edge * 0.72, bristle_edge + 0.06, au))
                                          * smoothstep(0.22, 0.54, shoot_band * 0.62 + needle_comb * 0.38)
                                          * tip_bristles;
                        ALPHA = clamp(max(rachis, needle_mask), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.44;

                        float h0 = conifer_needle_height(v_uv);
                        float hx = conifer_needle_height(v_uv + vec2(0.012, 0.0));
                        float hy = conifer_needle_height(v_uv + vec2(0.0, 0.012));
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.4) - normalize(v_bitang_view) * ((hy - h0) * 2.4));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;

                        float tip_t = clamp(t * 0.78 + au * 0.28, 0.0, 1.0);
                        float is_frost = step(COLOR.g * 0.92, COLOR.b);
                        vec3 woody_twig = COLOR.rgb * vec3(0.56, 0.42, 0.28);
                        vec3 olive_sh = COLOR.rgb * vec3(0.54, 0.62, 0.40);
                        vec3 emerald_mid = COLOR.rgb * vec3(0.84, 1.06, 0.74);
                        vec3 sunlit_tip = mix(COLOR.rgb * vec3(1.18, 1.26, 0.58), COLOR.rgb * 1.14, is_frost);
                        vec3 col = mix(olive_sh, emerald_mid, smoothstep(0.14, 0.60, tip_t + needle_comb * 0.18));
                        col = mix(col, sunlit_tip, smoothstep(0.60, 0.98, tip_t));
                        col = mix(col, woody_twig, rachis * (1.0 - tip_t * 0.75) * 0.65);

                        ALBEDO = col * mix(0.86, 1.10, needle_comb);
                        BACKLIGHT = col * vec3(0.88, 1.08, 0.52) * 0.46;
                        EMISSION = col * 0.03;
                        ROUGHNESS = mix(0.84, 0.62, tip_t);
                        SPECULAR = 0.18;
                    }
                    """
            }
        };
    }

    private void EnsureRadialHorizonSilhouettesInitializedUnsafe(bool forceRebuild = false)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        bool alreadyBuilt = _radialHorizonSilhouetteMultiMeshInst != null && IsInstanceValid(_radialHorizonSilhouetteMultiMeshInst);
        if (!forceRebuild && alreadyBuilt) return;

        const int targetCards = 14000;
        const int maxCandidates = 48000;
        const float goldenAngle = 2.39996323f;

        System.Numerics.Vector3 sc = _radialHollowConfig.SphereCenter;
        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.35f;
        float minHorizonDist = innerR >= 1500.0f ? 145.0f : MathF.Max(60.0f, innerR * 0.25f);
        float maxHorizonDist = innerR * 2.15f;
        float minHorizonDistSq = minHorizonDist * minHorizonDist;
        float maxHorizonDistSq = maxHorizonDist * maxHorizonDist;
        GVector3 sphereCenter = new(sc.X, sc.Y, sc.Z);
        GVector3 focusPos = new(
            _radialHollowLoop.PlayerBody.Position.X,
            _radialHollowLoop.PlayerBody.Position.Y,
            _radialHollowLoop.PlayerBody.Position.Z);

        if (!alreadyBuilt)
        {
            var silShader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform vec3 u_player_pos = vec3(0.0);
                    uniform float u_inner_radius = 5000.0;
                    varying vec3 v_world_pos;
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        float view_dist = distance(v_world_pos, u_player_pos);
                        float dist_scale = max(480.0, u_inner_radius);
                        float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 110.0) / (dist_scale * 1.45))) * 0.62;
                        vec3 view_dir = normalize(v_world_pos - u_player_pos);
                        vec3 sun_dir = normalize(u_sphere_center - u_player_pos);
                        float cos_theta = dot(view_dir, sun_dir);
                        float g = 0.62;
                        float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                        float mie = clamp(hg * 0.34, 0.0, 0.55);
                        vec3 fog_col = mix(vec3(0.08, 0.30, 0.31), vec3(0.18, 0.42, 0.38), clamp(mie * 0.65, 0.0, 1.0));
                        vec3 lit = COLOR.rgb * mix(0.76, 1.00, clamp(UV.y, 0.0, 1.0));
                        ALBEDO = mix(lit, fog_col, clamp(aerial_fog, 0.0, 0.62));
                        EMISSION = COLOR.rgb * 0.06 + fog_col * (aerial_fog * 0.12);
                        ROUGHNESS = 0.90;
                        SPECULAR = 0.08;
                    }
                    """
            };
            var silMat = new ShaderMaterial { Shader = silShader };
            silMat.SetShaderParameter("u_sphere_center", sphereCenter);
            silMat.SetShaderParameter("u_player_pos", focusPos);
            silMat.SetShaderParameter("u_inner_radius", innerR);
            _radialHorizonSilhouetteMaterial = silMat;

            (_radialHorizonSilhouetteMultiMesh, _radialHorizonSilhouetteMultiMeshInst) = CreateRadialFloraLayer(
                "RadialHorizonSilhouetteCards", targetCards, BuildCwHorizonSilhouetteCardMesh(), silMat);
            _radialHorizonSilhouetteMultiMeshInst.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        else
        {
            _radialHorizonSilhouetteMaterial?.SetShaderParameter("u_player_pos", focusPos);
        }

        System.Numerics.Vector3 focusDir = focusPos.DistanceSquaredTo(sphereCenter) > 1e-4f
            ? System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(focusPos.X - sc.X, focusPos.Y - sc.Y, focusPos.Z - sc.Z))
            : -System.Numerics.Vector3.UnitY;
        System.Numerics.Vector3 capRef = MathF.Abs(focusDir.Y) < 0.9f ? System.Numerics.Vector3.UnitY : System.Numerics.Vector3.UnitX;
        System.Numerics.Vector3 capT1 = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(capRef, focusDir));
        System.Numerics.Vector3 capT2 = System.Numerics.Vector3.Cross(focusDir, capT1);
        float cosMax = Math.Clamp(1.0f - (minHorizonDist * minHorizonDist) / (2.0f * innerR * innerR), -1.0f, 1.0f);
        float cosMin = Math.Clamp(1.0f - (maxHorizonDist * maxHorizonDist) / (2.0f * innerR * innerR), -1.0f, cosMax - 1e-4f);

        ulong hSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_horizon_silhouettes"u8);
        int placed = 0;
        for (int c = 0; c < maxCandidates && placed < targetCards; c++)
        {
            hSeed = HollowEarthSeedMirror.SplitMix64(hSeed);
            float t = (c + 0.5f) / maxCandidates;
            float cosTheta = cosMax - t * (cosMax - cosMin);
            float sinTheta = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosTheta * cosTheta));
            float phi = c * goldenAngle + ((hSeed & 0xFFUL) / 255.0f) * 0.09f;
            System.Numerics.Vector3 dir = System.Numerics.Vector3.Normalize(
                focusDir * cosTheta + (capT1 * MathF.Cos(phi) + capT2 * MathF.Sin(phi)) * sinTheta);

            float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
            if (localR > waterTableR) continue;

            float horizonSink = innerR >= 1500.0f ? 9.50f : 6.50f;
            GVector3 rootPos = sphereCenter + new GVector3(dir.X * (localR + horizonSink), dir.Y * (localR + horizonSink), dir.Z * (localR + horizonSink));
            float distSq = rootPos.DistanceSquaredTo(focusPos);
            if (distSq < minHorizonDistSq || distSq > maxHorizonDistSq) continue;
            if (IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, 95.0f)) continue;

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, dir, out _, out float moist, out _);
            if (biome == HollowBiomeKind.VolcanicBasalt || biome == HollowBiomeKind.SunlitMesa) continue;

            System.Numerics.Vector3 surfPos = sc + (dir * localR);
            System.Numerics.Vector3 surfNormal = HollowSphereGenerator.EvaluateSdfNormal(surfPos, in _radialHollowConfig);
            float normalDot = System.Numerics.Vector3.Dot(surfNormal, -dir);
            if (normalDot < 0.72f) continue;

            float wFrac = ((hSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float hFrac = ((hSeed >> 24) & 0xFFFFUL) / 65535.0f;
            float yawJitter = (((hSeed >> 40) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;

            float dist = MathF.Sqrt(distSq);
            float farHemisphereT = Math.Clamp((dist - innerR * 0.85f) / MathF.Max(1.0f, innerR * 0.65f), 0.0f, 1.0f);
            float width = innerR >= 1500.0f
                ? Math.Clamp((12.0f + wFrac * 10.0f) * (1.0f + 0.18f * farHemisphereT), 12.0f, 24.0f)
                : (5.0f + wFrac * 5.0f);
            float height = innerR >= 1500.0f
                ? Math.Clamp((20.0f + hFrac * 16.0f) + farHemisphereT * (3.0f + hFrac * 3.0f), 20.0f, 40.0f)
                : (9.0f + hFrac * 10.0f);

            GVector3 up = new GVector3(-dir.X, -dir.Y, -dir.Z).Normalized();
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter).ScaledLocal(new GVector3(width, height, width));

            GColor col = biome switch
            {
                HollowBiomeKind.AlpinePeaks => new GColor(0.14f, 0.36f, 0.34f),
                HollowBiomeKind.RedwoodHighlands => new GColor(0.14f, 0.34f, 0.24f),
                HollowBiomeKind.AmethystCrystalGrove => new GColor(0.32f, 0.24f, 0.52f),
                _ => (hFrac < 0.34f
                    ? new GColor(0.11f, 0.34f + moist * 0.08f, 0.26f)
                    : (hFrac < 0.68f
                        ? new GColor(0.12f, 0.38f + moist * 0.08f, 0.32f)
                        : new GColor(0.13f, 0.35f + moist * 0.07f, 0.36f)))
            };

            _radialHorizonSilhouetteMultiMesh!.SetInstanceTransform(placed, new Transform3D(orient, rootPos));
            _radialHorizonSilhouetteMultiMesh.SetInstanceColor(placed, col);
            placed++;
        }

        _radialHorizonSilhouetteMultiMesh!.VisibleInstanceCount = placed;
    }

    private static void SampleFloraVariation(
        GVector3 p,
        out float nYaw,
        out float nTilt,
        out float nHue,
        out float nCluster)
    {
        float o1 = MathF.Sin(p.X * 0.043f + p.Z * 0.031f + p.Y * 0.027f);
        float o2 = MathF.Cos(p.X * 0.097f - p.Y * 0.083f + p.Z * 0.071f);
        float o3 = MathF.Sin(p.Z * 0.193f + p.X * 0.167f - p.Y * 0.131f);
        float o4 = MathF.Cos(p.Y * 0.271f + p.X * 0.223f - p.Z * 0.211f);

        nYaw = Math.Clamp(0.5f + 0.30f * o1 + 0.15f * o2 + 0.05f * o3, 0.0f, 1.0f);
        nTilt = Math.Clamp(0.5f + 0.28f * o2 + 0.16f * o3 + 0.06f * o4, 0.0f, 1.0f);
        nHue = Math.Clamp(0.5f + 0.32f * o1 + 0.14f * o3 + 0.04f * o4, 0.0f, 1.0f);
        nCluster = Math.Clamp(0.5f + 0.26f * o3 + 0.18f * o4 + 0.06f * o1, 0.0f, 1.0f);
    }

    private static GColor EvaluateFloraPaletteColor(float nHue, float treeHue01, float bio01, bool isAccentViolet)
    {
        if (isAccentViolet || treeHue01 > 0.75f)
        {
            float vMix = Math.Clamp(0.5f * nHue + 0.5f * treeHue01, 0.0f, 1.0f);
            return new GColor(
                0.58f + vMix * 0.18f,
                0.24f + bio01 * 0.12f,
                0.84f + vMix * 0.12f);
        }

        if (treeHue01 >= 0.48f)
        {
            float wMix = Math.Clamp(0.5f * nHue + 0.5f * ((treeHue01 - 0.48f) / 0.27f), 0.0f, 1.0f);
            return new GColor(
                0.10f + wMix * 0.08f,
                0.52f + wMix * 0.16f,
                0.72f + wMix * 0.16f);
        }

        float t = Math.Clamp(0.62f * nHue + 0.38f * treeHue01, 0.0f, 1.0f);
        if (t < 0.34f)
        {
            // Rich deep emerald
            float k = t / 0.34f;
            return new GColor(0.06f + k * 0.04f, 0.54f + k * 0.14f, 0.22f + k * 0.12f);
        }
        if (t < 0.68f)
        {
            // Lush teal-gold emerald
            float k = (t - 0.34f) / 0.34f;
            return new GColor(0.12f + k * 0.10f, 0.58f + k * 0.12f, 0.32f + k * 0.14f);
        }
        // Bioluminescent emerald-jade
        float j = (t - 0.68f) / 0.32f;
        return new GColor(0.14f + j * 0.12f, 0.72f + j * 0.16f, 0.42f + bio01 * 0.20f);
    }

    private static GColor EvaluateCanopyTintColor(
        float nHue,
        float treeHue01,
        float bio01,
        bool warmShift,
        HollowBiomeKind biome = HollowBiomeKind.EmeraldJungle,
        float inwardHeight = 0.0f)
    {
        float t = Math.Clamp(0.55f * nHue + 0.45f * (warmShift ? 0.78f : 0.22f), 0.0f, 1.0f);
        if (biome == HollowBiomeKind.VolcanicBasalt)
        {
            // Volcanic basalt: charred obsidian-ember / crimson ash
            return warmShift
                ? new GColor(0.72f + t * 0.18f, 0.22f + t * 0.10f, 0.10f + bio01 * 0.06f)
                : new GColor(0.20f + t * 0.12f, 0.12f + t * 0.06f, 0.14f + t * 0.04f);
        }

        if (biome == HollowBiomeKind.AlpinePeaks || inwardHeight > 36.0f)
        {
            // Alpine peaks: frost-pine / snow-dusted evergreen
            return warmShift
                ? new GColor(0.78f + t * 0.14f, 0.86f + t * 0.10f, 0.94f)
                : new GColor(0.16f + t * 0.10f, 0.36f + t * 0.12f, 0.30f + t * 0.10f);
        }

        if (biome == HollowBiomeKind.SunlitMesa)
        {
            // Sunlit mesa: arid golden-ochre / sage
            return warmShift
                ? new GColor(0.74f + t * 0.16f, 0.54f + t * 0.12f, 0.20f + t * 0.08f)
                : new GColor(0.40f + t * 0.14f, 0.46f + t * 0.12f, 0.18f + t * 0.06f);
        }

        if (biome == HollowBiomeKind.RedwoodHighlands && treeHue01 < 0.48f)
        {
            // Redwood highlands: deep cedar / warm russet-green
            return warmShift
                ? new GColor(0.48f + t * 0.18f, 0.26f + t * 0.10f, 0.14f)
                : new GColor(0.16f + t * 0.10f, 0.34f + t * 0.12f, 0.14f);
        }

        if (biome == HollowBiomeKind.AmethystCrystalGrove)
        {
            return new GColor(
                0.36f + t * 0.16f,
                0.24f + t * 0.08f + bio01 * 0.04f,
                0.56f + t * 0.14f);
        }

        // EmeraldJungle & default: natural forest green-gold
        float floorMix = Math.Clamp(0.62f * nHue + 0.38f * treeHue01, 0.0f, 1.0f);
        float r = warmShift ? 0.26f + floorMix * 0.18f : 0.10f + floorMix * 0.12f;
        float g = warmShift ? 0.48f + 0.10f * bio01 : 0.38f + 0.12f * bio01;
        float b = warmShift ? 0.12f + floorMix * 0.08f : 0.14f + floorMix * 0.10f;
        return new GColor(r, g, b);
    }

    private static Basis RotateBasisAroundUp(Basis basis, GVector3 up, float angle)
    {
        Basis rot = new(up, angle);
        return rot * basis;
    }

    private (MultiMesh, MultiMeshInstance3D) CreateRadialFloraLayer(
        string name,
        int count,
        ArrayMesh mesh,
        Material mat,
        bool useCustomData = false,
        GeometryInstance3D.ShadowCastingSetting castShadow = GeometryInstance3D.ShadowCastingSetting.Off)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = useCustomData, InstanceCount = count, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = castShadow };
        _radialHollowRoot!.AddChild(inst);
        return (mm, inst);
    }

    private bool ShouldSkipRadialFloraForClearance(
        RadialFloraArchetype archetype,
        GVector3 pos,
        GVector3 sphereCenter,
        float innerR,
        GVector3 proofPlayerPos,
        ReadOnlySpan<GVector3> heroPlungePoolCenters,
        ReadOnlySpan<GVector3> heroPlungePoolFootprints)
    {
        float clearance = GetProofCardinalClearance(archetype);
        if (clearance > 0.0f && IsNearProofCardinalSpawn(pos, sphereCenter, innerR, clearance))
        {
            return true;
        }

        if (_autoCaptureRadialBiomeProof &&
            IsTallOrWideProofFlora(archetype) &&
            pos.DistanceSquaredTo(proofPlayerPos) < (7.0f * 7.0f))
        {
            return true;
        }

        return IsNearHeroPlungePool(pos, heroPlungePoolCenters, 22.0f) ||
               IsNearHeroPlungePool(pos, heroPlungePoolFootprints, 22.0f);
    }

    private static bool IsTallOrWideProofFlora(RadialFloraArchetype archetype) => archetype switch
    {
        RadialFloraArchetype.MegafaunaHomeTree => true,
        RadialFloraArchetype.GiantRedwoodSpire => true,
        RadialFloraArchetype.SpiralJunglePalm => true,
        RadialFloraArchetype.AlpineConiferPine => true,
        RadialFloraArchetype.BioluminescentMushroom => true,
        RadialFloraArchetype.MesaSaguaroCactus => true,
        RadialFloraArchetype.VolcanicBasaltVent => true,
        RadialFloraArchetype.AmethystCrystalSpire => true,
        _ => false
    };

    private static float GetProofCardinalClearance(RadialFloraArchetype archetype) => archetype switch
    {
        RadialFloraArchetype.MegafaunaHomeTree => 34.0f,
        RadialFloraArchetype.GiantRedwoodSpire => 34.0f,
        RadialFloraArchetype.SpiralJunglePalm => 26.0f,
        RadialFloraArchetype.AlpineConiferPine => 20.0f,
        RadialFloraArchetype.VolcanicBasaltVent => 20.0f,
        RadialFloraArchetype.AmethystCrystalSpire => 20.0f,
        RadialFloraArchetype.BioluminescentMushroom => 10.0f,
        RadialFloraArchetype.TropicalFernCluster => 8.0f,
        _ => 8.0f
    };

    private static bool IsNearProofCardinalSpawn(GVector3 rootPos, GVector3 sphereCenter, float innerR, float clearanceMeters)
    {
        GVector3 offset = rootPos - sphereCenter;
        float lenSq = offset.LengthSquared();
        if (lenSq < 1e-6f) return false;
        GVector3 dir = offset / MathF.Sqrt(lenSq);
        float maxChord = clearanceMeters / MathF.Max(1.0f, innerR);
        float maxChordSq = maxChord * maxChord;
        return dir.DistanceSquaredTo(GVector3.Down) < maxChordSq
            || dir.DistanceSquaredTo(GVector3.Right) < maxChordSq
            || dir.DistanceSquaredTo(GVector3.Up) < maxChordSq;
    }

    private static bool IsNearHeroPlungePool(GVector3 rootPos, ReadOnlySpan<GVector3> poolCenters, float clearanceMeters)
    {
        float clearanceSq = clearanceMeters * clearanceMeters;
        for (int i = 0; i < poolCenters.Length; i++)
        {
            if (rootPos.DistanceSquaredTo(poolCenters[i]) < clearanceSq)
            {
                return true;
            }
        }
        return false;
    }

}
