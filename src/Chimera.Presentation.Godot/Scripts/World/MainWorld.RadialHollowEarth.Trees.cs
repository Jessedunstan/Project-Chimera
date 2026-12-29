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
    private MultiMesh? _radialTreeCanopyMultiMesh;
    private MultiMeshInstance3D? _radialTreeCanopyMultiMeshInst;
    private MultiMesh? _radialMushroomCapMultiMesh;
    private MultiMeshInstance3D? _radialMushroomCapMultiMeshInst;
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
            IsInstanceValid(_radialTreeCanopyMultiMeshInst) &&
            IsInstanceValid(_radialMushroomCapMultiMeshInst) &&
            IsInstanceValid(_radialFernMultiMeshInst) &&
            IsInstanceValid(_radialHangingVineMultiMeshInst) &&
            IsInstanceValid(_radialPineCanopyMultiMeshInst) &&
            IsInstanceValid(_radialRedwoodCrownMultiMeshInst) &&
            IsInstanceValid(_radialCactusMultiMeshInst) &&
            IsInstanceValid(_radialBasaltVentMultiMeshInst) &&
            IsInstanceValid(_radialCrystalSpireMultiMeshInst) &&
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
                case RadialFloraArchetype.MegafaunaHomeTree: activeTreeCount++; trunkCapCount += 5; vineCount += 4; break;
                case RadialFloraArchetype.SpiralJunglePalm: activeTreeCount++; trunkCapCount += 2; break;
                case RadialFloraArchetype.BioluminescentMushroom: activeTreeCount++; mushroomCount++; break;
                case RadialFloraArchetype.TropicalFernCluster: fernCount++; break;
                case RadialFloraArchetype.AlpineConiferPine: activeTreeCount++; pineCount++; break;
                case RadialFloraArchetype.GiantRedwoodSpire: activeTreeCount++; redwoodCount++; break;
                case RadialFloraArchetype.MesaSaguaroCactus: cactusCount++; break;
                case RadialFloraArchetype.VolcanicBasaltVent: basaltVentCount++; break;
                case RadialFloraArchetype.AmethystCrystalSpire: crystalSpireCount++; break;
            }
        }

        const int PreallocLargeFloraCapacity = 8192;
        const int PreallocMediumFloraCapacity = 4096;
        int safeCanopies = Math.Max(1, trunkCapCount);
        int safeVines = Math.Max(1, vineCount);
        int trunkCapacity = Math.Max(PreallocLargeFloraCapacity, Math.Max(1, activeTreeCount));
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
            (_radialTreeTrunkMultiMesh, _radialTreeTrunkMultiMeshInst) = CreateRadialFloraLayer("RadialOrganicTreeTrunks", trunkCapacity, BuildFlaredButtressTrunkMesh(0.42f, 0.105f, 1.0f, 14), CreateRadialBarkShaderMaterial());
        EnsureMultiMeshCapacity(_radialTreeTrunkMultiMesh, trunkCapacity);

        if (_radialTreeCanopyMultiMeshInst == null || !IsInstanceValid(_radialTreeCanopyMultiMeshInst))
            (_radialTreeCanopyMultiMesh, _radialTreeCanopyMultiMeshInst) = CreateRadialFloraLayer("RadialOrganicTreeCanopies", canopyCapacity, BuildOrganicCanopyClusterMesh(), CreateUpgradedRadialCanopyShaderMaterial(sphereCenter));
        EnsureMultiMeshCapacity(_radialTreeCanopyMultiMesh, canopyCapacity);

        if (_radialMushroomCapMultiMeshInst == null || !IsInstanceValid(_radialMushroomCapMultiMeshInst))
            (_radialMushroomCapMultiMesh, _radialMushroomCapMultiMeshInst) = CreateRadialFloraLayer("RadialBioluminescentMushrooms", mushroomCapacity, BuildFlutedMushroomCapMesh(), CreateRadialMushroomShaderMaterial(sphereCenter));
        EnsureMultiMeshCapacity(_radialMushroomCapMultiMesh, mushroomCapacity);

        if (_radialFernMultiMeshInst == null || !IsInstanceValid(_radialFernMultiMeshInst))
            (_radialFernMultiMesh, _radialFernMultiMeshInst) = CreateRadialFloraLayer("RadialTropicalFerns", fernCapacity, BuildFernFrondClusterMesh(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White, Roughness = 0.72f, CullMode = BaseMaterial3D.CullModeEnum.Back });
        EnsureMultiMeshCapacity(_radialFernMultiMesh, fernCapacity);

        if (_radialHangingVineMultiMeshInst == null || !IsInstanceValid(_radialHangingVineMultiMeshInst))
        {
            var vineMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                        void vertex() {
                            float tipWeight = clamp(UV.y, 0.0, 1.0);
                            VERTEX.x += sin(TIME * 1.65 + UV.y * 5.0 + VERTEX.z * 3.0) * 0.09 * tipWeight;
                            VERTEX.z += cos(TIME * 1.25 + UV.y * 4.0) * 0.05 * tipWeight;
                        }
                        void fragment() {
                            ALBEDO = COLOR.rgb * mix(0.82, 1.04, clamp(UV.y, 0.0, 1.0));
                            EMISSION = vec3(0.0);
                            ROUGHNESS = 0.88;
                            SPECULAR = 0.10;
                        }
                        """
                }
            };
            (_radialHangingVineMultiMesh, _radialHangingVineMultiMeshInst) = CreateRadialFloraLayer("RadialHangingBioluminescentVines", vineCapacity, BuildCurvedVineMesh(), vineMat);
        }
        EnsureMultiMeshCapacity(_radialHangingVineMultiMesh, vineCapacity);

        if (_radialPineCanopyMultiMeshInst == null || !IsInstanceValid(_radialPineCanopyMultiMeshInst))
            (_radialPineCanopyMultiMesh, _radialPineCanopyMultiMeshInst) = CreateRadialFloraLayer("RadialAlpinePineCrowns", pineCapacity, BuildConiferPineCrownMesh(), CreateUpgradedConiferNeedleShaderMaterial());
        EnsureMultiMeshCapacity(_radialPineCanopyMultiMesh, pineCapacity);

        if (_radialRedwoodCrownMultiMeshInst == null || !IsInstanceValid(_radialRedwoodCrownMultiMeshInst))
            (_radialRedwoodCrownMultiMesh, _radialRedwoodCrownMultiMeshInst) = CreateRadialFloraLayer("RadialGiantRedwoodCrowns", redwoodCapacity, BuildRedwoodBoughCrownMesh(), CreateUpgradedConiferNeedleShaderMaterial());
        EnsureMultiMeshCapacity(_radialRedwoodCrownMultiMesh, redwoodCapacity);

        if (_radialCactusMultiMeshInst == null || !IsInstanceValid(_radialCactusMultiMeshInst))
            (_radialCactusMultiMesh, _radialCactusMultiMeshInst) = CreateRadialFloraLayer("RadialMesaSaguaroCacti", cactusCapacity, BuildSaguaroCactusMesh(), new StandardMaterial3D { VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White, Roughness = 0.78f, CullMode = BaseMaterial3D.CullModeEnum.Back });
        EnsureMultiMeshCapacity(_radialCactusMultiMesh, cactusCapacity);

        if (_radialBasaltVentMultiMeshInst == null || !IsInstanceValid(_radialBasaltVentMultiMeshInst))
            (_radialBasaltVentMultiMesh, _radialBasaltVentMultiMeshInst) = CreateRadialFloraLayer("RadialVolcanicBasaltVents", basaltVentCapacity, BuildVolcanicBasaltVentMesh(), CreateRadialBasaltVentShaderMaterial());
        EnsureMultiMeshCapacity(_radialBasaltVentMultiMesh, basaltVentCapacity);

        if (_radialCrystalSpireMultiMeshInst == null || !IsInstanceValid(_radialCrystalSpireMultiMeshInst))
            (_radialCrystalSpireMultiMesh, _radialCrystalSpireMultiMeshInst) = CreateRadialFloraLayer("RadialAmethystCrystalSpires", crystalCapacity, BuildAmethystCrystalSpireMesh(), CreateRadialCrystalShaderMaterial());
        EnsureMultiMeshCapacity(_radialCrystalSpireMultiMesh, crystalCapacity);

        BeginRadialFloraHarvestTracking(activeTreeCount, safeCanopies, safeVines);
        ResetRadialFloraFxSlots(activeTreeCount);
        int trunkIdx = 0, canopyIdx = 0, mushIdx = 0, fernIdx = 0, vineIdx = 0, pineIdx = 0, redwoodIdx = 0, cactusIdx = 0, basaltVentIdx = 0, crystalIdx = 0;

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
                float fScale = canopyR * (0.88f + nCluster * 0.35f);
                GVector3 fernRoot = rootPos - tiltedUp * 0.45f;
                Transform3D fernXf = new(orient.ScaledLocal(new GVector3(fScale, t.HeightMeters * (0.66f + nTilt * 0.25f), fScale)), fernRoot);
                _radialFernMultiMesh!.SetInstanceTransform(fernIdx, fernXf);
                GColor fCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.86f || t.ColorHue01 > 0.75f);
                _radialFernMultiMesh.SetInstanceColor(fernIdx, fCol);
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, canopyR, -1, default, 0, 0, 0, 0, -1, fernIdx, fernXf, fCol);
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
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, crystalH, canopyR, -1, default, 0, 0, 0, 0, -1, crystalIdx, crystalXf, xCol);
                crystalIdx++;
                continue;
            }

            // Embed flared buttress trunks 1.45m-2.20m into sloped DualContour terrain along -tiltedUp (+gDir) so roots never float
            float trunkEmbed = t.Archetype == RadialFloraArchetype.BioluminescentMushroom
                ? Math.Clamp(t.HeightMeters * 0.25f, 1.25f, 1.85f)
                : Math.Clamp(MathF.Max(1.45f, t.TrunkRadiusMeters * 2.15f), 1.45f, 2.20f);
            rootPos -= tiltedUp * trunkEmbed;
            trunkHeight += trunkEmbed * 0.55f;
            Transform3D trunkXf = new(orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ)), rootPos);
            _radialTreeTrunkMultiMesh!.SetInstanceTransform(trunkIdx, trunkXf);
            GColor trunkCol = t.Archetype == RadialFloraArchetype.BioluminescentMushroom
                ? (t.ColorHue01 > 0.75f
                    ? new GColor(0.56f + nHue * 0.16f, 0.34f + nCluster * 0.14f, 0.88f)
                    : new GColor(0.38f + nHue * 0.18f, 0.72f + nCluster * 0.16f, 0.88f))
                : new GColor(0.36f + nHue * 0.12f, 0.24f + nTilt * 0.08f, 0.17f + nCluster * 0.07f);
            int assignedTrunkSlot = trunkIdx;
            _radialTreeTrunkMultiMesh.SetInstanceColor(trunkIdx++, trunkCol);

            if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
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
                RegisterRadialFloraHarvestSlot(i, in t, tiltedUp, trunkHeight, capR, assignedTrunkSlot, trunkXf, 0, 0, 0, 0, mushIdx, -1, capXf, mCol);
                if (_radialActiveFloraCount > 0 && _radialFloraSlots[_radialActiveFloraCount - 1].TreeIndex == i)
                {
                    RegisterRadialFloraFxSlot(_radialActiveFloraCount - 1, t.Archetype);
                }
                mushIdx++;
            }
            else if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree)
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
        _radialTreeCanopyMultiMesh!.VisibleInstanceCount = canopyIdx;
        _radialMushroomCapMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialFernMultiMesh!.VisibleInstanceCount = fernIdx;
        _radialHangingVineMultiMesh!.VisibleInstanceCount = vineIdx;
        _radialPineCanopyMultiMesh!.VisibleInstanceCount = pineIdx;
        _radialRedwoodCrownMultiMesh!.VisibleInstanceCount = redwoodIdx;
        _radialCactusMultiMesh!.VisibleInstanceCount = cactusIdx;
        _radialBasaltVentMultiMesh!.VisibleInstanceCount = basaltVentIdx;
        _radialCrystalSpireMultiMesh!.VisibleInstanceCount = crystalIdx;
        CompleteRadialFloraHarvestTracking();
        EnsureUpgradedRadialLeafCardLayerUnsafe(sphereCenter);
        UpdateRadialFloraFx(_radialHollowLoop.PlayerBody.Position);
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

    private static ShaderMaterial CreateUpgradedRadialLeafCardShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_sphere_view_n;
                    varying vec3 v_sphere_world_n;
                    varying vec3 v_world_pos;
                    varying vec3 v_radial_up;
                    varying float v_phase;
                    void vertex() {
                        vec3 sphere_n = normalize(INSTANCE_CUSTOM.rgb * 2.0 - 1.0);
                        v_phase = INSTANCE_CUSTOM.a * 6.28318;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang_a = normalize(cross(ref_ax, radial_up));
                        vec3 tang_b = normalize(cross(radial_up, tang_a));
                        float edge_w = clamp(length(UV - 0.5) * 2.0, 0.0, 1.0);
                        float gust = sin(TIME * 2.2 + v_phase + dot(wpos, vec3(0.25, 0.19, 0.29)));
                        float flutter = cos(TIME * 4.0 + v_phase * 2.0 + UV.x * 5.0) * 0.42;
                        wpos += (tang_a * gust + tang_b * flutter) * (0.085 * edge_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                        v_radial_up = radial_up;
                        v_sphere_world_n = sphere_n;
                        v_sphere_view_n = normalize((VIEW_MATRIX * vec4(sphere_n, 0.0)).xyz);
                    }
                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float r = length(p);
                        float ang = atan(p.y, p.x);
                        float lobe_a = sin(ang * 7.0 + v_phase);
                        float lobe_b = cos(ang * 11.0 - v_phase * 1.7);
                        float serr = 0.085 * sin(ang * 28.0 + r * 14.0);
                        float outer_env = 0.80 + 0.16 * lobe_a + 0.08 * lobe_b + serr;
                        float stem_gap = smoothstep(0.06, 0.22, abs(sin(ang * 3.5 + v_phase * 0.5)) + r * 0.52);
                        float outer_leaf = (1.0 - smoothstep(outer_env - 0.10, outer_env + 0.02, r)) * stem_gap;
                        float inner_leaf = 1.0 - smoothstep(0.45 + 0.10 * lobe_b + serr * 0.7, 0.55 + 0.10 * lobe_b, r);
                        ALPHA = clamp(max(outer_leaf, inner_leaf * 0.92), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.44;
                        NORMAL = normalize(v_sphere_view_n);
                        float tip_t = clamp((r - 0.18) / 0.74, 0.0, 1.0) * (0.64 + 0.36 * max(0.0, lobe_a));
                        float vein = 0.5 + 0.5 * cos((p.x * 8.5 + sin(p.y * 9.5) * 1.4) + v_phase);
                        float is_cool_bio = step(COLOR.g * 1.12, COLOR.b);
                        vec3 olive_shadow = COLOR.rgb * vec3(0.54, 0.62, 0.36);
                        vec3 deep_emerald = COLOR.rgb * vec3(0.76, 1.06, 0.66);
                        vec3 sunlit_lime = COLOR.rgb * vec3(1.22, 1.32, 0.54) + vec3(0.05, 0.08, 0.01);
                        vec3 leaf_col = mix(olive_shadow, deep_emerald, smoothstep(0.14, 0.60, tip_t + vein * 0.18));
                        leaf_col = mix(leaf_col, sunlit_lime, smoothstep(0.54, 0.96, tip_t) * (1.0 - is_cool_bio * 0.75));
                        float up_sun = smoothstep(-0.35, 0.65, dot(normalize(v_sphere_world_n), normalize(v_radial_up)));
                        vec3 sun_world = normalize(u_sphere_center - v_world_pos);
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(sun_world, 0.0)).xyz);
                        float sss = pow(clamp(dot(normalize(-VIEW), sun_view), 0.0, 1.0), 2.8) * (0.50 + 0.50 * tip_t);
                        ALBEDO = mix(olive_shadow, leaf_col, 0.35 + 0.65 * up_sun);
                        BACKLIGHT = leaf_col * vec3(1.04, 1.24, 0.56) * 0.62;
                        EMISSION = mix(leaf_col * vec3(0.32, 0.52, 0.14) * (sss * 0.60), COLOR.rgb * 0.18, is_cool_bio * 0.5);
                        ROUGHNESS = mix(0.74, 0.56, tip_t);
                        SPECULAR = 0.18;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", sphereCenter);
        return mat;
    }

    private ShaderMaterial CreateUpgradedRadialCanopyShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_local_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    vec3 hash33_uc(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }
                    float voronoi_uc(vec3 x) {
                        vec3 n = floor(x), f = fract(x);
                        float md = 4.0;
                        for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
                            vec3 g = vec3(float(i), float(j), float(k));
                            vec3 r = g + hash33_uc(n + g) - f;
                            md = min(md, dot(r, r));
                        }
                        return sqrt(md);
                    }
                    void vertex() {
                        v_local_pos = VERTEX;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_radial_up = normalize(u_sphere_center - wpos);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 vp = v_local_pos * 6.4;
                        float f1 = voronoi_uc(vp);
                        float fx = voronoi_uc(vp + vec3(0.07, 0.0, 0.0));
                        float fz = voronoi_uc(vp + vec3(0.0, 0.0, 0.07));
                        NORMAL = normalize(NORMAL + normalize(v_tang_view) * ((fx - f1) * 4.8) + normalize(v_bitang_view) * ((fz - f1) * 4.8));
                        float sun_dot = smoothstep(-0.35, 0.72, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float tip_mask = clamp((1.0 - f1 * 0.90) * (0.45 + 0.55 * sun_dot), 0.0, 1.0);
                        float is_cool_bio = step(COLOR.g * 1.12, COLOR.b);
                        vec3 olive_sh = COLOR.rgb * vec3(0.56, 0.64, 0.36);
                        vec3 em_core = COLOR.rgb * vec3(0.78, 1.06, 0.68);
                        vec3 lime_tip = COLOR.rgb * vec3(1.18, 1.28, 0.56) + vec3(0.04, 0.07, 0.01);
                        vec3 col = mix(olive_sh, em_core, smoothstep(0.18, 0.62, tip_mask));
                        col = mix(col, lime_tip, smoothstep(0.60, 0.95, tip_mask) * (1.0 - is_cool_bio * 0.75));
                        ALBEDO = col;
                        EMISSION = mix(col * (0.04 + 0.06 * sun_dot), COLOR.rgb * 0.16, is_cool_bio * 0.5);
                        ROUGHNESS = mix(0.84, 0.62, tip_mask);
                        SPECULAR = 0.16;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", sphereCenter);
        _radialCanopyMaterial = mat;
        return mat;
    }

    private static ShaderMaterial CreateUpgradedConiferNeedleShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    void fragment() {
                        float edge_dist = abs(UV.x - 0.5) * 2.0;
                        float needle = 0.5 + 0.5 * sin(edge_dist * 38.0 + UV.y * 22.0);
                        float tip_t = clamp(UV.y * 0.78 + edge_dist * 0.28, 0.0, 1.0);
                        float is_frost = step(COLOR.g * 0.92, COLOR.b);
                        vec3 olive_sh = COLOR.rgb * vec3(0.58, 0.64, 0.42);
                        vec3 emerald_mid = COLOR.rgb * vec3(0.82, 1.04, 0.74);
                        vec3 sunlit_tip = mix(COLOR.rgb * vec3(1.16, 1.24, 0.58), COLOR.rgb * 1.12, is_frost);
                        vec3 col = mix(olive_sh, emerald_mid, smoothstep(0.15, 0.60, tip_t + needle * 0.18));
                        col = mix(col, sunlit_tip, smoothstep(0.62, 0.98, tip_t));
                        ALBEDO = col * mix(0.88, 1.08, needle);
                        EMISSION = col * 0.03;
                        ROUGHNESS = mix(0.86, 0.68, tip_t);
                        SPECULAR = 0.14;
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
        float minHorizonDist = innerR >= 1500.0f ? 95.0f : MathF.Max(60.0f, innerR * 0.25f);
        float maxHorizonDist = innerR * 2.15f;
        float minHorizonDistSq = innerR >= 1500.0f ? 95.0f * 95.0f : minHorizonDist * minHorizonDist;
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
                        float aerial_fog = (1.0 - exp(-max(0.0, view_dist - 180.0) / (dist_scale * 1.45))) * 0.42;
                        vec3 view_dir = normalize(v_world_pos - u_player_pos);
                        vec3 sun_dir = normalize(u_sphere_center - u_player_pos);
                        float cos_theta = dot(view_dir, sun_dir);
                        float g = 0.62;
                        float hg = (1.0 - g * g) / (4.0 * 3.14159265 * pow(max(0.05, 1.0 + g * g - 2.0 * g * cos_theta), 1.5));
                        float mie = clamp(hg * 0.42, 0.0, 0.85);
                        vec3 fog_col = mix(vec3(0.08, 0.22, 0.26), vec3(0.42, 0.36, 0.22), clamp(mie * 0.55, 0.0, 1.0));
                        vec3 lit = COLOR.rgb * mix(0.62, 0.94, clamp(UV.y, 0.0, 1.0));
                        ALBEDO = mix(lit, fog_col, clamp(aerial_fog, 0.0, 0.42));
                        EMISSION = COLOR.rgb * 0.04 + fog_col * (aerial_fog * 0.05);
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

            float horizonSink = innerR >= 1500.0f ? 2.10f : 1.65f;
            GVector3 rootPos = sphereCenter + new GVector3(dir.X * (localR + horizonSink), dir.Y * (localR + horizonSink), dir.Z * (localR + horizonSink));
            float distSq = rootPos.DistanceSquaredTo(focusPos);
            if (distSq < minHorizonDistSq || distSq > maxHorizonDistSq) continue;
            if (IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, 95.0f)) continue;

            HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, dir, out _, out float moist, out _);
            if (biome == HollowBiomeKind.VolcanicBasalt || biome == HollowBiomeKind.SunlitMesa) continue;
            float wFrac = ((hSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float hFrac = ((hSeed >> 24) & 0xFFFFUL) / 65535.0f;
            float yawJitter = (((hSeed >> 40) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;

            float dist = MathF.Sqrt(distSq);
            float farHemisphereT = Math.Clamp((dist - innerR * 0.85f) / MathF.Max(1.0f, innerR * 0.65f), 0.0f, 1.0f);
            float width = innerR >= 1500.0f
                ? ((24.0f + wFrac * 32.0f) * (1.0f + 0.35f * farHemisphereT))
                : (5.0f + wFrac * 5.0f);
            float height = innerR >= 1500.0f
                ? ((36.0f + hFrac * 44.0f) + farHemisphereT * (9.0f + hFrac * 6.0f))
                : (9.0f + hFrac * 10.0f);

            GVector3 up = new GVector3(-dir.X, -dir.Y, -dir.Z).Normalized();
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter).ScaledLocal(new GVector3(width, height, width));

            GColor col = biome switch
            {
                HollowBiomeKind.AlpinePeaks => new GColor(0.06f, 0.20f, 0.18f),
                HollowBiomeKind.RedwoodHighlands => new GColor(0.06f, 0.22f, 0.09f),
                HollowBiomeKind.AmethystCrystalGrove => new GColor(0.28f, 0.16f, 0.48f),
                _ => (hFrac < 0.34f
                    ? new GColor(0.04f, 0.22f + moist * 0.08f, 0.10f)
                    : (hFrac < 0.68f
                        ? new GColor(0.05f, 0.26f + moist * 0.08f, 0.16f)
                        : new GColor(0.05f, 0.22f + moist * 0.06f, 0.22f)))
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

    private (MultiMesh, MultiMeshInstance3D) CreateRadialFloraLayer(string name, int count, ArrayMesh mesh, Material mat)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = count, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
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
