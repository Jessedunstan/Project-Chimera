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
    private MultiMesh? _radialPlungePoolMultiMesh;
    private MultiMeshInstance3D? _radialPlungePoolMultiMeshInst;
    private MultiMesh? _radialWaterfallSourceRockMultiMesh;
    private MultiMeshInstance3D? _radialWaterfallSourceRockMultiMeshInst;

    private void RefreshRadialTreesIfRecentered(System.Numerics.Vector3 playerPos)
    {
        if (_radialFloraField == null || _radialHollowLoop == null || _radialHollowConfig.InnerRadius < 1500.0f) return;
        System.Numerics.Vector3 dir = playerPos - _radialHollowConfig.SphereCenter;
        if (_radialFloraField.RecenterHollowTreesAround(
            in _radialHollowConfig,
            in _radialPlanetoidField,
            _radialHollowLoop.DragonSun,
            dir))
        {
            EnsureRadialTreesInitializedUnsafe(forceRebuild: true);
        }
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
            IsInstanceValid(_radialHangingVineMultiMeshInst))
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

        var trees = _radialFloraField.AllTrees;
        int activeTreeCount = 0;
        int trunkCapCount = 0;
        int mushroomCount = 0;
        int fernCount = 0;
        int vineCount = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            GVector3 pos = new(trees[i].RootPosition.X, trees[i].RootPosition.Y, trees[i].RootPosition.Z);
            float clearance = GetProofCardinalClearance(trees[i].Archetype);
            if ((clearance > 0.0f && IsNearProofCardinalSpawn(pos, sphereCenter, innerR, clearance)) ||
                IsNearHeroPlungePool(pos, heroPlungePoolCenters, 22.0f) ||
                IsNearHeroPlungePool(pos, heroPlungePoolFootprints, 22.0f))
            {
                continue;
            }

            activeTreeCount++;
            switch (trees[i].Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree:
                    trunkCapCount += 5; // 3-tier umbrella + 2 overlapping sub-crown clusters
                    vineCount += 4;     // 4 curved catenary bioluminescent vines per Home-Tree
                    break;
                case RadialFloraArchetype.SpiralJunglePalm:
                    trunkCapCount += 2; // Dual overlapping palm crown clusters
                    break;
                case RadialFloraArchetype.BioluminescentMushroom:
                    mushroomCount++;
                    break;
                case RadialFloraArchetype.TropicalFernCluster:
                    fernCount++;
                    break;
            }
        }

        int safeTrunks = Math.Max(1, activeTreeCount);
        int safeCanopies = Math.Max(1, trunkCapCount);
        int safeMushrooms = Math.Max(1, mushroomCount);
        int safeFerns = Math.Max(1, fernCount);
        int safeVines = Math.Max(1, vineCount);

        if (_radialTreeTrunkMultiMeshInst == null || !IsInstanceValid(_radialTreeTrunkMultiMeshInst))
        {
            var trunkMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White, Roughness = 0.88f, CullMode = BaseMaterial3D.CullModeEnum.Back };
            (_radialTreeTrunkMultiMesh, _radialTreeTrunkMultiMeshInst) = CreateRadialFloraLayer(
                "RadialOrganicTreeTrunks", safeTrunks, BuildFlaredButtressTrunkMesh(0.42f, 0.15f, 1.0f, 12), trunkMat);
        }

        if (_radialTreeCanopyMultiMeshInst == null || !IsInstanceValid(_radialTreeCanopyMultiMeshInst))
        {
            var canopyMat = new ShaderMaterial
            {
                Shader = new Shader { Code = "shader_type spatial;\nrender_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;\nvoid fragment() { ALBEDO = COLOR.rgb * 0.96; EMISSION = COLOR.rgb * 0.10; ROUGHNESS = 0.84; SPECULAR = 0.14; }" }
            };
            (_radialTreeCanopyMultiMesh, _radialTreeCanopyMultiMeshInst) = CreateRadialFloraLayer(
                "RadialOrganicTreeCanopies", safeCanopies, BuildOrganicCanopyClusterMesh(), canopyMat);
        }

        if (_radialMushroomCapMultiMeshInst == null || !IsInstanceValid(_radialMushroomCapMultiMeshInst))
        {
            var mushMat = new ShaderMaterial
            {
                Shader = new Shader { Code = "shader_type spatial;\nrender_mode blend_mix, depth_draw_opaque, cull_back;\nvoid fragment() { float pulse = 0.80 + 0.20 * sin(TIME * 2.2 + UV.x * 6.28318); float gillMask = smoothstep(0.30, 0.95, UV.y); ALBEDO = COLOR.rgb; EMISSION = COLOR.rgb * (0.45 + 1.15 * gillMask) * pulse; ROUGHNESS = 0.34; }" }
            };
            (_radialMushroomCapMultiMesh, _radialMushroomCapMultiMeshInst) = CreateRadialFloraLayer(
                "RadialBioluminescentMushrooms", safeMushrooms, BuildFlutedMushroomCapMesh(), mushMat);
        }

        if (_radialFernMultiMeshInst == null || !IsInstanceValid(_radialFernMultiMeshInst))
        {
            var fernMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White, Roughness = 0.72f, CullMode = BaseMaterial3D.CullModeEnum.Back };
            (_radialFernMultiMesh, _radialFernMultiMeshInst) = CreateRadialFloraLayer(
                "RadialTropicalFerns", safeFerns, BuildFernFrondClusterMesh(), fernMat);
        }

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
            (_radialHangingVineMultiMesh, _radialHangingVineMultiMeshInst) = CreateRadialFloraLayer(
                "RadialHangingBioluminescentVines", safeVines, BuildCurvedVineMesh(), vineMat);
        }

        BeginRadialFloraHarvestTracking(activeTreeCount, safeCanopies, safeVines);
        int trunkIdx = 0;
        int canopyIdx = 0;
        int mushIdx = 0;
        int fernIdx = 0;
        int vineIdx = 0;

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
            float clearance = GetProofCardinalClearance(t.Archetype);
            if ((clearance > 0.0f && IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR, clearance)) ||
                IsNearHeroPlungePool(rootPos, heroPlungePoolCenters, 22.0f) ||
                IsNearHeroPlungePool(rootPos, heroPlungePoolFootprints, 22.0f))
            {
                continue;
            }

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
                Transform3D fernXf = new(orient.ScaledLocal(new GVector3(fScale, t.HeightMeters * (0.58f + nTilt * 0.25f), fScale)), rootPos);
                _radialFernMultiMesh!.SetInstanceTransform(fernIdx, fernXf);
                GColor fCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.86f || t.ColorHue01 > 0.75f);
                _radialFernMultiMesh.SetInstanceColor(fernIdx, fCol);
                RegisterRadialFloraHarvestSlot(
                    treeIndex: i,
                    in t,
                    tiltedUp,
                    trunkHeight,
                    canopyR,
                    trunkSlot: -1,
                    trunkXf: default,
                    canopyStartSlot: 0,
                    canopyCount: 0,
                    vineStartSlot: 0,
                    vineCount: 0,
                    mushroomCapSlot: -1,
                    secondarySlot: fernIdx,
                    secondaryXf: fernXf,
                    baseTint: fCol);
                fernIdx++;
                continue;
            }

            // Flared buttress trunk for Home-Tree, Spiral Palm, and Mushroom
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
                float capR = canopyR * (0.95f + nCluster * 0.28f);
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
                RegisterRadialFloraHarvestSlot(
                    treeIndex: i,
                    in t,
                    tiltedUp,
                    trunkHeight,
                    capR,
                    trunkSlot: assignedTrunkSlot,
                    trunkXf: trunkXf,
                    canopyStartSlot: 0,
                    canopyCount: 0,
                    vineStartSlot: 0,
                    vineCount: 0,
                    mushroomCapSlot: mushIdx,
                    secondarySlot: -1,
                    secondaryXf: capXf,
                    baseTint: mCol);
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

                RegisterRadialFloraHarvestSlot(
                    treeIndex: i,
                    in t,
                    tiltedUp,
                    trunkHeight,
                    canopyR,
                    trunkSlot: assignedTrunkSlot,
                    trunkXf: trunkXf,
                    canopyStartSlot: slotCanopyStart,
                    canopyCount: canopyIdx - slotCanopyStart,
                    vineStartSlot: slotVineStart,
                    vineCount: vineIdx - slotVineStart,
                    mushroomCapSlot: -1,
                    secondarySlot: -1,
                    secondaryXf: default,
                    baseTint: cColMain);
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

                RegisterRadialFloraHarvestSlot(
                    treeIndex: i,
                    in t,
                    tiltedUp,
                    trunkHeight,
                    canopyR,
                    trunkSlot: assignedTrunkSlot,
                    trunkXf: trunkXf,
                    canopyStartSlot: slotCanopyStart,
                    canopyCount: canopyIdx - slotCanopyStart,
                    vineStartSlot: 0,
                    vineCount: 0,
                    mushroomCapSlot: -1,
                    secondarySlot: -1,
                    secondaryXf: default,
                    baseTint: pCol);
            }
        }

        _radialTreeTrunkMultiMesh!.VisibleInstanceCount = trunkIdx;
        _radialTreeCanopyMultiMesh!.VisibleInstanceCount = canopyIdx;
        _radialMushroomCapMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialFernMultiMesh!.VisibleInstanceCount = fernIdx;
        _radialHangingVineMultiMesh!.VisibleInstanceCount = vineIdx;
        CompleteRadialFloraHarvestTracking();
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

    private static void EmitTriCwUv(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC)
    {
        GVector3 faceN = nA + nB + nC;
        if (faceN.LengthSquared() < 1e-8f)
        {
            faceN = (b - a).Cross(c - a);
        }

        // Godot 4 uses clockwise (CW) front-face winding: (b - a) x (c - a) points OPPOSITE outward normal.
        if ((b - a).Cross(c - a).Dot(faceN) > 0.0f)
        {
            (b, c) = (c, b);
            (nB, nC) = (nC, nB);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
        }

        st.SetColor(colA); st.SetNormal(nA.Normalized()); st.SetUV(uvA); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(nB.Normalized()); st.SetUV(uvB); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(nC.Normalized()); st.SetUV(uvC); st.AddVertex(c);
    }

    private (MultiMesh, MultiMeshInstance3D) CreateRadialFloraLayer(string name, int count, ArrayMesh mesh, Material mat)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = count, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat };
        _radialHollowRoot!.AddChild(inst);
        return (mm, inst);
    }

    private static float GetProofCardinalClearance(RadialFloraArchetype archetype) => archetype switch
    {
        RadialFloraArchetype.MegafaunaHomeTree => 34.0f,
        RadialFloraArchetype.SpiralJunglePalm => 26.0f,
        _ => 0.0f
    };

    private static bool IsNearProofCardinalSpawn(GVector3 rootPos, GVector3 sphereCenter, float innerR, float clearanceMeters)
    {
        float clearanceSq = clearanceMeters * clearanceMeters;
        GVector3 pFloor = sphereCenter + new GVector3(0.0f, -innerR, 0.0f);
        GVector3 pWall = sphereCenter + new GVector3(innerR, 0.0f, 0.0f);
        GVector3 pCeil = sphereCenter + new GVector3(0.0f, innerR, 0.0f);
        return rootPos.DistanceSquaredTo(pFloor) < clearanceSq
            || rootPos.DistanceSquaredTo(pWall) < clearanceSq
            || rootPos.DistanceSquaredTo(pCeil) < clearanceSq;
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

    private static void EmitFacetedTriCwUv(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GColor colA, GColor colB, GColor colC,
        GVector2 uvA, GVector2 uvB, GVector2 uvC,
        GVector3 expectedOutward)
    {
        GVector3 faceN = (c - a).Cross(b - a);
        if (faceN.LengthSquared() < 1e-10f) return;
        faceN = faceN.Normalized();
        if (faceN.Dot(expectedOutward) < 0.0f)
        {
            (b, c) = (c, b);
            (colB, colC) = (colC, colB);
            (uvB, uvC) = (uvC, uvB);
            faceN = -faceN;
        }
        st.SetColor(colA); st.SetNormal(faceN); st.SetUV(uvA); st.AddVertex(a);
        st.SetColor(colB); st.SetNormal(faceN); st.SetUV(uvB); st.AddVertex(b);
        st.SetColor(colC); st.SetNormal(faceN); st.SetUV(uvC); st.AddVertex(c);
    }

    private static void EmitFacetedBoxCw(SurfaceTool st, GVector3 center, GVector3 halfExtents, float yaw, float pitch, GColor botCol, GColor topCol, float topTaper = 1.0f)
    {
        Basis rot = new Basis(GVector3.Up, yaw) * new Basis(GVector3.Right, pitch);
        float hx = halfExtents.X, hy = halfExtents.Y, hz = halfExtents.Z, tx = hx * topTaper, tz = hz * topTaper;
        GVector3 b0 = center + rot * new GVector3(-hx, -hy, -hz), b1 = center + rot * new GVector3(hx, -hy, -hz);
        GVector3 b2 = center + rot * new GVector3(hx, -hy, hz), b3 = center + rot * new GVector3(-hx, -hy, hz);
        GVector3 t0 = center + rot * new GVector3(-tx, hy, -tz), t1 = center + rot * new GVector3(tx, hy, -tz);
        GVector3 t2 = center + rot * new GVector3(tx, hy, tz), t3 = center + rot * new GVector3(-tx, hy, tz);
        GVector2 u00 = new(0f, 0f), u10 = new(1f, 0f), u11 = new(1f, 1f), u01 = new(0f, 1f);
        void EmitQuad(GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3, GColor c0, GColor c1, GColor c2, GColor c3, GVector3 outDir)
        {
            GVector3 n = rot * outDir;
            EmitFacetedTriCwUv(st, p0, p1, p2, c0, c1, c2, u00, u10, u11, n);
            EmitFacetedTriCwUv(st, p0, p2, p3, c0, c2, c3, u00, u11, u01, n);
        }
        EmitQuad(t0, t3, t2, t1, topCol, topCol, topCol, topCol, GVector3.Up);
        EmitQuad(b0, b1, b2, b3, botCol, botCol, botCol, botCol, GVector3.Down);
        EmitQuad(b0, t0, t1, b1, botCol, topCol, topCol, botCol, GVector3.Forward);
        EmitQuad(b2, t2, t3, b3, botCol, topCol, topCol, botCol, GVector3.Back);
        EmitQuad(b3, t3, t0, b0, botCol, topCol, topCol, botCol, GVector3.Left);
        EmitQuad(b1, t1, t2, b2, botCol, topCol, topCol, botCol, GVector3.Right);
    }

    private static ArrayMesh BuildOrganicCanopyClusterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 3 visible angled dark-bark sub-branches radiating from the crown base
        GColor barkBot = new(0.15f, 0.10f, 0.08f, 1.0f), barkTop = new(0.23f, 0.15f, 0.10f, 1.0f);
        for (int b = 0; b < 3; b++)
        {
            float yaw = 0.35f + b * (TwoPiTrees / 3.0f);
            GVector3 bCenter = new(MathF.Sin(yaw) * 0.30f, -0.14f, MathF.Cos(yaw) * 0.30f);
            EmitFacetedBoxCw(st, bCenter, new GVector3(0.095f, 0.38f, 0.095f), yaw, pitch: 0.72f, barkBot, barkTop, topTaper: 0.56f);
        }

        // 20 overlapping asymmetric faceted voxel-stepped leaf clusters (forest-emerald / jade / teal, 0.10..0.48)
        for (int i = 0; i < 20; i++)
        {
            float h0 = MathF.Sin(i * 12.9898f + 4.14f) * 43758.5453f, r0 = h0 - MathF.Floor(h0);
            float h1 = MathF.Sin(i * 78.233f + 1.97f) * 28411.317f, r1 = h1 - MathF.Floor(h1);
            float a, radial, yPos, tierScale;
            if (i < 9)
            {
                a = (i / 9.0f) * TwoPiTrees + (r0 - 0.5f) * 0.38f;
                radial = 0.72f + r1 * 0.34f; yPos = -0.02f + (r0 - 0.35f) * 0.18f; tierScale = 1.05f;
            }
            else if (i < 16)
            {
                a = ((i - 9) / 7.0f) * TwoPiTrees + 0.42f + (r0 - 0.5f) * 0.44f;
                radial = 0.38f + r1 * 0.28f; yPos = 0.18f + r0 * 0.14f; tierScale = 0.96f;
            }
            else
            {
                a = ((i - 16) / 4.0f) * TwoPiTrees + 0.25f + (r0 - 0.5f) * 0.50f;
                radial = 0.08f + r1 * 0.22f; yPos = 0.36f + r0 * 0.16f; tierScale = 0.88f;
            }
            EmitVoxelLeafCluster(st, i, a, radial, yPos, tierScale, r0, r1);
        }
        return st.Commit();
    }

    private static void EmitVoxelLeafCluster(
        SurfaceTool st, int idx, float angle, float radial, float yPos, float tierScale, float r0, float r1)
    {
        GVector3 center = new(MathF.Cos(angle) * radial, yPos, MathF.Sin(angle) * radial);
        float hx = (0.24f + r0 * 0.12f) * tierScale;
        float hy = (0.14f + r1 * 0.07f) * tierScale;
        float hz = (0.22f + ((r0 + r1) * 0.5f) * 0.11f) * tierScale;
        float yaw = angle + (r0 - 0.5f) * 0.65f;
        float pitch = (r1 - 0.5f) * 0.24f;

        int pal = idx % 3;
        // Neutral grayscale AO so MultiMesh InstanceColor (emerald-gold / teal-cobalt / amethyst-violet) renders faithfully.
        float aoBot = 0.48f + pal * 0.03f;
        float aoTop = 0.90f + pal * 0.04f;
        GColor botCol = new(aoBot, aoBot, aoBot, 1.0f);
        GColor topCol = new(aoTop, aoTop, aoTop, 1.0f);

        // Main faceted voxel cluster + offset stepped upper voxel tier
        EmitFacetedBoxCw(st, center, new GVector3(hx, hy, hz), yaw, pitch, botCol, topCol, topTaper: 0.92f);
        GVector3 stepCenter = center + new GVector3((r0 - 0.5f) * 0.12f, hy * 0.92f, (r1 - 0.5f) * 0.12f);
        EmitFacetedBoxCw(st, stepCenter, new GVector3(hx * 0.66f, hy * 0.62f, hz * 0.64f), yaw + 0.32f, pitch * 0.5f, botCol, topCol, topTaper: 0.88f);
    }

    private static ArrayMesh BuildFlutedMushroomCapMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int radialSegs = 24;
        const int upperRings = 6;
        const int gillRings = 5;

        // Upper parabolic umbonate bell with 12-flute scalloped margin
        for (int r = 0; r < upperRings; r++)
        {
            float f0 = (float)r / upperRings;
            float f1 = (float)(r + 1) / upperRings;
            for (int s = 0; s < radialSegs; s++)
            {
                float p0 = TwoPiTrees * s / radialSegs;
                float p1 = TwoPiTrees * (s + 1) / radialSegs;

                EvalMushroomUpper(f0, p0, out GVector3 a, out GVector3 na, out GColor ca, out GVector2 uva);
                EvalMushroomUpper(f1, p0, out GVector3 b, out GVector3 nb, out GColor cb, out GVector2 uvb);
                EvalMushroomUpper(f1, p1, out GVector3 c, out GVector3 nc, out GColor cc, out GVector2 uvc);
                EvalMushroomUpper(f0, p1, out GVector3 d, out GVector3 nd, out GColor cd, out GVector2 uvd);

                EmitTriCwUv(st, a, d, c, na, nd, nc, ca, cd, cc, uva, uvd, uvc);
                EmitTriCwUv(st, a, c, b, na, nc, nb, ca, cc, cb, uva, uvc, uvb);
            }
        }

        // Underside flared gills radiating from inner stalk collar to scalloped rim
        for (int r = 0; r < gillRings; r++)
        {
            float f0 = (float)r / gillRings;
            float f1 = (float)(r + 1) / gillRings;
            for (int s = 0; s < radialSegs; s++)
            {
                float p0 = TwoPiTrees * s / radialSegs;
                float p1 = TwoPiTrees * (s + 1) / radialSegs;

                EvalMushroomGill(f0, p0, s, out GVector3 a, out GVector3 na, out GColor ca, out GVector2 uva);
                EvalMushroomGill(f1, p0, s, out GVector3 b, out GVector3 nb, out GColor cb, out GVector2 uvb);
                EvalMushroomGill(f1, p1, s + 1, out GVector3 c, out GVector3 nc, out GColor cc, out GVector2 uvc);
                EvalMushroomGill(f0, p1, s + 1, out GVector3 d, out GVector3 nd, out GColor cd, out GVector2 uvd);

                EmitTriCwUv(st, a, b, c, na, nb, nc, ca, cb, cc, uva, uvb, uvc);
                EmitTriCwUv(st, a, c, d, na, nc, nd, ca, cc, cd, uva, uvc, uvd);
            }
        }

        return st.Commit();
    }

    private static void EvalMushroomUpper(float f, float phi, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        float flute = MathF.Cos(12.0f * phi);
        float flare = f * f;
        float r = MathF.Max(0.002f, f * (1.0f + 0.08f * flare * flute));
        float umbo = 0.24f * MathF.Exp(-f * f * 9.0f);
        float y = 0.62f * (1.0f - f * f) + umbo + 0.085f * flare * MathF.Sin(12.0f * phi);

        float cosP = MathF.Cos(phi);
        float sinP = MathF.Sin(phi);
        pos = new GVector3(cosP * r, y, sinP * r);
        normal = new GVector3(cosP * (0.45f + 0.55f * f), 0.85f - 0.35f * f, sinP * (0.45f + 0.55f * f)).Normalized();
        float ao = Math.Clamp(0.68f + 0.30f * (1.0f - f) + 0.08f * flute * flare, 0.50f, 1.02f);
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.15f + 0.70f * flare, 0.0f, 1.0f));
    }

    private static void EvalMushroomGill(float f, float phi, int segIndex, out GVector3 pos, out GVector3 normal, out GColor col, out GVector2 uv)
    {
        float flute = MathF.Cos(12.0f * phi);
        float flare = f * f;
        float r = 0.14f + (1.0f - 0.14f) * f * (1.0f + 0.08f * flare * flute);
        bool isGillCrest = (segIndex & 1) == 0;
        float gillDepth = (isGillCrest ? -0.14f : 0.03f) * MathF.Sin(f * MathF.PI);
        float rimY = 0.085f * flare * MathF.Sin(12.0f * phi);
        float archY = -0.16f + 0.16f * f + rimY + gillDepth;

        float cosP = MathF.Cos(phi);
        float sinP = MathF.Sin(phi);
        pos = new GVector3(cosP * r, archY, sinP * r);
        normal = new GVector3(cosP * 0.28f, -0.92f, sinP * 0.28f).Normalized();
        float ao = isGillCrest ? 1.02f : 0.42f;
        col = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(phi / TwoPiTrees, isGillCrest ? 0.98f : 0.52f);
    }

    private static ArrayMesh BuildFlaredButtressTrunkMesh(float baseRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int vSegs = 7;
        for (int v = 0; v < vSegs; v++)
        {
            float f0 = (float)v / vSegs;
            float f1 = (float)(v + 1) / vSegs;
            for (int i = 0; i < radialSegs; i++)
            {
                float a0 = TwoPiTrees * i / radialSegs;
                float a1 = TwoPiTrees * (i + 1) / radialSegs;

                EvalTrunkVertex(f0, a0, baseRadius, topRadius, height, out GVector3 b0, out GVector3 nb0, out GColor cb0, out GVector2 uvb0);
                EvalTrunkVertex(f0, a1, baseRadius, topRadius, height, out GVector3 b1, out GVector3 nb1, out GColor cb1, out GVector2 uvb1);
                EvalTrunkVertex(f1, a1, baseRadius, topRadius, height, out GVector3 t1, out GVector3 nt1, out GColor ct1, out GVector2 uvt1);
                EvalTrunkVertex(f1, a0, baseRadius, topRadius, height, out GVector3 t0, out GVector3 nt0, out GColor ct0, out GVector2 uvt0);

                EmitTriCwUv(st, b0, b1, t1, nb0, nb1, nt1, cb0, cb1, ct1, uvb0, uvb1, uvt1);
                EmitTriCwUv(st, b0, t1, t0, nb0, nt1, nt0, cb0, ct1, ct0, uvb0, uvt1, uvt0);
            }
        }
        return st.Commit();
    }

    private static void EvalTrunkVertex(
        float f, float angle, float baseRadius, float topRadius, float height,
        out GVector3 pos, out GVector3 normal, out GColor aoCol, out GVector2 uv)
    {
        float linearR = baseRadius + (topRadius - baseRadius) * MathF.Pow(f, 0.85f);
        float rootWeight = MathF.Pow(Math.Max(0.0f, 1.0f - (f / 0.45f)), 1.8f);
        float rootFlute = MathF.Max(0.0f, MathF.Cos(5.0f * angle + f * 1.4f));
        float collarFlare = f > 0.80f ? MathF.Pow((f - 0.80f) / 0.20f, 2.0f) * 0.24f * topRadius : 0.0f;
        float r = linearR * (1.0f + 0.92f * rootWeight * rootFlute) + collarFlare;

        float leanX = 0.08f * MathF.Sin(f * MathF.PI);
        float leanZ = 0.05f * (1.0f - MathF.Cos(f * MathF.PI));
        float cosA = MathF.Cos(angle);
        float sinA = MathF.Sin(angle);

        pos = new GVector3(cosA * r + leanX, f * height, sinA * r + leanZ);
        normal = new GVector3(cosA, 0.14f - 0.10f * rootWeight, sinA).Normalized();
        float ao = Math.Clamp(0.56f + 0.36f * MathF.Sin(f * MathF.PI) + 0.14f * rootFlute, 0.44f, 0.98f);
        aoCol = new GColor(ao, ao, ao, 1.0f);
        uv = new GVector2(angle / TwoPiTrees, f);
    }

    private static ArrayMesh BuildCurvedVineMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Dual orthogonal catenary/drooping liana ribbons hanging from Y=0 (canopy) down to Y=-1 (tip)
        const int segs = 16;
        for (int ribbon = 0; ribbon < 2; ribbon++)
        {
            GVector3 widthAxis = ribbon == 0 ? GVector3.Right : GVector3.Back;
            GVector3 faceNormal = ribbon == 0 ? GVector3.Forward : GVector3.Right;

            for (int i = 0; i < segs; i++)
            {
                float t0 = (float)i / segs;
                float t1 = (float)(i + 1) / segs;

                EvalVinePoint(t0, out GVector3 c0, out float w0);
                EvalVinePoint(t1, out GVector3 c1, out float w1);

                GVector3 a = c0 - widthAxis * w0;
                GVector3 b = c0 + widthAxis * w0;
                GVector3 c = c1 + widthAxis * w1;
                GVector3 d = c1 - widthAxis * w1;

                float lobeShade0 = 0.70f + 0.30f * MathF.Abs(MathF.Sin(t0 * MathF.PI * 5.0f));
                float lobeShade1 = 0.70f + 0.30f * MathF.Abs(MathF.Sin(t1 * MathF.PI * 5.0f));
                GColor col0 = new GColor(lobeShade0 * 0.90f, lobeShade0, lobeShade0 * 0.92f, 1.0f);
                GColor col1 = new GColor(lobeShade1 * 0.90f, lobeShade1, lobeShade1 * 0.92f, 1.0f);

                EmitTriCwUv(st, a, b, c, faceNormal, faceNormal, faceNormal, col0, col0, col1, new GVector2(0f, t0), new GVector2(1f, t0), new GVector2(1f, t1));
                EmitTriCwUv(st, a, c, d, faceNormal, faceNormal, faceNormal, col0, col1, col1, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(0f, t1));
            }
        }

        return st.Commit();
    }

    private static void EvalVinePoint(float t, out GVector3 center, out float halfWidth)
    {
        float x = 0.18f * MathF.Sin(t * MathF.PI * 1.15f) + 0.11f * t * t;
        float z = 0.14f * MathF.Sin(t * MathF.PI * 0.85f);
        float y = -t;
        center = new GVector3(x, y, z);

        // Thick jungle liana with 5 segmented leaf-cluster bulges (halfWidth 0.38f..0.52f)
        float leafCluster = MathF.Pow(MathF.Abs(MathF.Sin(t * MathF.PI * 5.0f)), 0.65f);
        float baseWidth = 0.38f + 0.14f * leafCluster;
        float tipTaper = t > 0.88f ? 1.0f - ((t - 0.88f) / 0.12f) * 0.45f : 1.0f;
        halfWidth = baseWidth * tipTaper;
    }

    private static ArrayMesh BuildFernFrondClusterMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int frondCount = 7;
        const int segs = 5;

        for (int f = 0; f < frondCount; f++)
        {
            float az = TwoPiTrees * f / frondCount + (f % 2) * 0.18f;
            GVector3 dir = new(MathF.Cos(az), 0.0f, MathF.Sin(az));
            GVector3 side = new(-dir.Z, 0.0f, dir.X);
            float heightScale = 0.78f + (f % 3) * 0.14f;

            for (int s = 0; s < segs; s++)
            {
                float t0 = (float)s / segs;
                float t1 = (float)(s + 1) / segs;

                EvalFernSpine(t0, heightScale, dir, out GVector3 m0, out float w0);
                EvalFernSpine(t1, heightScale, dir, out GVector3 m1, out float w1);

                GVector3 l0 = m0 - side * w0 - GVector3.Up * (w0 * 0.25f);
                GVector3 r0 = m0 + side * w0 - GVector3.Up * (w0 * 0.25f);
                GVector3 l1 = m1 - side * w1 - GVector3.Up * (w1 * 0.25f);
                GVector3 r1 = m1 + side * w1 - GVector3.Up * (w1 * 0.25f);

                GVector3 nL = (GVector3.Up - side * 0.35f).Normalized();
                GVector3 nR = (GVector3.Up + side * 0.35f).Normalized();
                GVector3 nBot = GVector3.Down;
                GColor c0 = new GColor(0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 0.55f + 0.45f * t0, 1.0f);
                GColor c1 = new GColor(0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 0.55f + 0.45f * t1, 1.0f);

                // Top V-folded blade (CW outward upward)
                EmitTriCwUv(st, m0, l0, l1, GVector3.Up, nL, nL, c0, c0, c1, new GVector2(0.5f, t0), new GVector2(0f, t0), new GVector2(0f, t1));
                EmitTriCwUv(st, m0, l1, m1, GVector3.Up, nL, GVector3.Up, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0f, t1), new GVector2(0.5f, t1));
                EmitTriCwUv(st, m0, r1, r0, GVector3.Up, nR, nR, c0, c1, c0, new GVector2(0.5f, t0), new GVector2(1f, t1), new GVector2(1f, t0));
                EmitTriCwUv(st, m0, m1, r1, GVector3.Up, GVector3.Up, nR, c0, c1, c1, new GVector2(0.5f, t0), new GVector2(0.5f, t1), new GVector2(1f, t1));

                // Underside closing plate so CullModeEnum.Back renders cleanly from below too
                EmitTriCwUv(st, l0, r0, r1, nBot, nBot, nBot, c0 * 0.72f, c0 * 0.72f, c1 * 0.72f, new GVector2(0f, t0), new GVector2(1f, t0), new GVector2(1f, t1));
                EmitTriCwUv(st, l0, r1, l1, nBot, nBot, nBot, c0 * 0.72f, c1 * 0.72f, c1 * 0.72f, new GVector2(0f, t0), new GVector2(1f, t1), new GVector2(0f, t1));
            }
        }

        return st.Commit();
    }

    private static void EvalFernSpine(float t, float heightScale, GVector3 dir, out GVector3 spine, out float halfWidth)
    {
        float r = 0.08f + t * 1.05f;
        float y = MathF.Sin(t * MathF.PI * 0.82f) * 0.78f * heightScale + 0.06f;
        spine = dir * r + GVector3.Up * y;
        halfWidth = 0.24f * MathF.Sin(Math.Clamp(t * 0.88f + 0.12f, 0.0f, 1.0f) * MathF.PI);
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
            const int monolithCount = 28;
            const int vinesPerMonolith = 9;
            const float goldenAngle = 2.39996323f;
            ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);

            for (int i = 0; i < monolithCount && monolithWfCount < monolithWaterfalls.Length; i++)
            {
                mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
                float t = (i + 0.5f) / monolithCount;
                float y = 1.0f - (2.0f * t);
                float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
                float phi = i * goldenAngle + ((mSeed & 0xFFUL) * 0.02f);
                GVector3 dir = new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized();

                float orbitDist = 135.0f + ((mSeed & 0xFFFFUL) / 65535.0f) * 205.0f;
                float width = 6.5f + (((mSeed >> 16) & 0xFFFFUL) / 65535.0f) * 14.0f;
                float height = width * (1.25f + (((mSeed >> 32) & 0xFFFFUL) / 65535.0f) * 0.85f);
                float edgeAngle = (((mSeed >> 48) & 0xFFUL) / 255.0f) * TwoPiTrees;

                // Keep PRNG stream 100% synchronized with MainWorld.RadialHollowEarth.Planetoids.cs
                for (int v = 0; v < vinesPerMonolith; v++) mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);

                if ((width < 10.2f && (i % 3) != 0) || orbitDist < 225.0f) continue;

                GVector3 monolithPos = sphereCenter + dir * orbitDist;
                GVector3 up = -(monolithPos - sphereCenter).Normalized();
                GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 right = refFwd.Cross(up).Normalized();
                GVector3 fwd = up.Cross(right).Normalized();

                GVector3 edgeDir = (right * MathF.Cos(edgeAngle) + fwd * MathF.Sin(edgeAngle)).Normalized();
                GVector3 lipPos = monolithPos + up * (height * 0.42f) + edgeDir * (width * 0.78f);
                float wfWidth = MathF.Max(8.5f, width * 0.95f);
                float wfDrop = Math.Clamp(24.0f + ((width - 6.5f) / 14.0f) * 12.0f, 24.0f, 36.0f);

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
        _radialWaterfallSourceRockMultiMeshInst = new MultiMeshInstance3D { Name = "RadialWaterfallSourceRocks", Multimesh = _radialWaterfallSourceRockMultiMesh, MaterialOverride = sourceRockMat };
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
