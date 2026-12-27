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

    private void EnsureRadialTreesInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;

        if (_radialFloraField == null)
        {
            _radialFloraField = new RadialFloraField(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowLoop.DragonSun,
                microTickIndex: 0);
        }

        if (_radialTreeTrunkMultiMesh != null && _radialTreeTrunkMultiMesh.VisibleInstanceCount > 0 &&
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

        var trees = _radialFloraField.AllTrees;
        int activeTreeCount = 0;
        int trunkCapCount = 0;
        int mushroomCount = 0;
        int fernCount = 0;
        int vineCount = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            GVector3 pos = new(trees[i].RootPosition.X, trees[i].RootPosition.Y, trees[i].RootPosition.Z);
            if (trees[i].Archetype == RadialFloraArchetype.MegafaunaHomeTree &&
                IsNearProofCardinalSpawn(pos, sphereCenter, innerR))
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
            var trunkMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = Colors.White,
                Roughness = 0.88f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialTreeTrunkMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeTrunks,
                VisibleInstanceCount = 0,
                Mesh = BuildFlaredButtressTrunkMesh(baseRadius: 0.42f, topRadius: 0.15f, height: 1.0f, radialSegs: 12)
            };
            _radialTreeTrunkMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialOrganicTreeTrunks",
                Multimesh = _radialTreeTrunkMultiMesh,
                MaterialOverride = trunkMat
            };
            _radialHollowRoot.AddChild(_radialTreeTrunkMultiMeshInst);
        }

        if (_radialTreeCanopyMultiMeshInst == null || !IsInstanceValid(_radialTreeCanopyMultiMeshInst))
        {
            var canopyMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                        void fragment() {
                            float rim = pow(1.0 - max(dot(normalize(NORMAL), normalize(VIEW)), 0.0), 2.1);
                            float glowMask = clamp(0.45 + 0.35 * UV.y + 0.20 * rim, 0.0, 1.0);
                            ALBEDO = COLOR.rgb * 0.68;
                            EMISSION = COLOR.rgb * 0.06 * glowMask;
                            ROUGHNESS = 0.72;
                        }
                        """
                }
            };
            _radialTreeCanopyMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeCanopies,
                VisibleInstanceCount = 0,
                Mesh = BuildOrganicCanopyClusterMesh()
            };
            _radialTreeCanopyMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialOrganicTreeCanopies",
                Multimesh = _radialTreeCanopyMultiMesh,
                MaterialOverride = canopyMat
            };
            _radialHollowRoot.AddChild(_radialTreeCanopyMultiMeshInst);
        }

        if (_radialMushroomCapMultiMeshInst == null || !IsInstanceValid(_radialMushroomCapMultiMeshInst))
        {
            var mushMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode blend_mix, depth_draw_opaque, cull_back;
                        void fragment() {
                            float pulse = 0.80 + 0.20 * sin(TIME * 2.2 + UV.x * 6.28318);
                            float gillMask = smoothstep(0.30, 0.95, UV.y);
                            ALBEDO = COLOR.rgb;
                            EMISSION = COLOR.rgb * (0.45 + 1.15 * gillMask) * pulse;
                            ROUGHNESS = 0.34;
                        }
                        """
                }
            };
            _radialMushroomCapMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeMushrooms,
                VisibleInstanceCount = 0,
                Mesh = BuildFlutedMushroomCapMesh()
            };
            _radialMushroomCapMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialBioluminescentMushrooms",
                Multimesh = _radialMushroomCapMultiMesh,
                MaterialOverride = mushMat
            };
            _radialHollowRoot.AddChild(_radialMushroomCapMultiMeshInst);
        }

        if (_radialFernMultiMeshInst == null || !IsInstanceValid(_radialFernMultiMeshInst))
        {
            var fernMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = Colors.White,
                Roughness = 0.72f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialFernMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeFerns,
                VisibleInstanceCount = 0,
                Mesh = BuildFernFrondClusterMesh()
            };
            _radialFernMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialTropicalFerns",
                Multimesh = _radialFernMultiMesh,
                MaterialOverride = fernMat
            };
            _radialHollowRoot.AddChild(_radialFernMultiMeshInst);
        }

        if (_radialHangingVineMultiMeshInst == null || !IsInstanceValid(_radialHangingVineMultiMeshInst))
        {
            var vineMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode blend_mix, depth_draw_opaque, cull_disabled, unshaded;
                        void vertex() {
                            float tipWeight = clamp(UV.y, 0.0, 1.0);
                            float sway = sin(TIME * 1.65 + UV.y * 5.0 + VERTEX.z * 3.0) * 0.09 * tipWeight;
                            VERTEX.x += sway;
                            VERTEX.z += cos(TIME * 1.25 + UV.y * 4.0) * 0.05 * tipWeight;
                        }
                        void fragment() {
                            float pulse = 0.72 + 0.28 * sin(TIME * 2.1 + UV.y * 7.5);
                            float tipGlow = mix(0.65, 1.35, clamp(UV.y, 0.0, 1.0));
                            ALBEDO = COLOR.rgb * pulse * tipGlow;
                        }
                        """
                }
            };
            _radialHangingVineMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeVines,
                VisibleInstanceCount = 0,
                Mesh = BuildCurvedVineMesh()
            };
            _radialHangingVineMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialHangingBioluminescentVines",
                Multimesh = _radialHangingVineMultiMesh,
                MaterialOverride = vineMat
            };
            _radialHollowRoot.AddChild(_radialHangingVineMultiMeshInst);
        }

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
            if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree &&
                IsNearProofCardinalSpawn(rootPos, sphereCenter, innerR))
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
            GVector3 orthoFwd = tiltedUp.Cross(right).Normalized();
            Basis orient = new(right, tiltedUp, orthoFwd);

            float trunkScaleXZ = MathF.Max(0.28f, (t.TrunkRadiusMeters / 0.42f) * (0.86f + nCluster * 0.34f));
            float trunkHeight = MathF.Max(1.2f, t.HeightMeters * (0.70f + nTilt * 0.10f));
            float canopyR = MathF.Max(0.95f, t.CanopyRadiusMeters * (0.94f + nCluster * 0.32f));

            if (t.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                float fScale = canopyR * (0.88f + nCluster * 0.35f);
                Basis fernBasis = orient.ScaledLocal(new GVector3(fScale, t.HeightMeters * (0.58f + nTilt * 0.25f), fScale));
                _radialFernMultiMesh!.SetInstanceTransform(fernIdx, new Transform3D(fernBasis, rootPos));
                GColor fCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.86f);
                _radialFernMultiMesh.SetInstanceColor(fernIdx++, fCol);
                continue;
            }

            // Flared buttress trunk for Home-Tree, Spiral Palm, and Mushroom
            Basis trunkBasis = orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ));
            _radialTreeTrunkMultiMesh!.SetInstanceTransform(trunkIdx, new Transform3D(trunkBasis, rootPos));
            GColor trunkCol = t.Archetype == RadialFloraArchetype.BioluminescentMushroom
                ? new GColor(0.38f + nHue * 0.18f, 0.72f + nCluster * 0.16f, 0.88f)
                : new GColor(0.36f + nHue * 0.12f, 0.24f + nTilt * 0.08f, 0.17f + nCluster * 0.07f);
            _radialTreeTrunkMultiMesh.SetInstanceColor(trunkIdx++, trunkCol);

            if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                float capR = canopyR * (0.95f + nCluster * 0.28f);
                Basis capBasis = orient.ScaledLocal(new GVector3(capR, capR * (0.44f + nTilt * 0.14f), capR));
                GVector3 capPos = rootPos + tiltedUp * (trunkHeight * 0.96f);
                _radialMushroomCapMultiMesh!.SetInstanceTransform(mushIdx, new Transform3D(capBasis, capPos));
                float bioMix = MathF.Min(1.0f, 0.45f * t.ColorHue01 + 0.55f * nHue);
                GColor mCol = bioMix switch
                {
                    < 0.34f => new GColor(0.12f, 0.92f, 0.96f), // Electric cyan-jade
                    < 0.70f => new GColor(0.86f, 0.24f, 0.92f), // Magenta-violet
                    _ => new GColor(0.24f, 0.88f, 0.62f)        // Luminous sea-emerald
                };
                _radialMushroomCapMultiMesh.SetInstanceColor(mushIdx++, mCol);
            }
            else if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree)
            {
                // 3 wide staggered umbrella canopy tiers + 2 dense overlapping sub-crown clusters
                GColor cColMain = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.78f);
                GColor cColCrown = EvaluateFloraPaletteColor(MathF.Abs(nHue - 0.25f), t.ColorHue01, MathF.Min(1.0f, t.Bioluminescence01 + 0.25f), isAccentViolet: nTilt > 0.72f);

                for (int tier = 0; tier < 3 && canopyIdx < safeCanopies; tier++)
                {
                    float tierScale = 1.18f - (tier * 0.23f);
                    float tierY = trunkHeight * (0.72f + tier * 0.18f);
                    float tierRot = tier * 1.38f + nCluster * 0.9f;
                    Basis tierOrient = RotateBasisAroundUp(orient, tiltedUp, tierRot);
                    GVector3 radialJostle = (right * MathF.Cos(tierRot) + orthoFwd * MathF.Sin(tierRot)) * (canopyR * 0.16f * tier);
                    Basis tierBasis = tierOrient.ScaledLocal(new GVector3(canopyR * tierScale, canopyR * 0.44f * tierScale, canopyR * tierScale));
                    _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, new Transform3D(tierBasis, rootPos + tiltedUp * tierY + radialJostle));
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, tier == 2 ? cColCrown : cColMain);
                }

                for (int sub = 0; sub < 2 && canopyIdx < safeCanopies; sub++)
                {
                    float subAngle = yawAngle + sub * 2.75f + 0.8f;
                    GVector3 subOffset = (right * MathF.Cos(subAngle) + orthoFwd * MathF.Sin(subAngle)) * (canopyR * 0.56f);
                    float subY = trunkHeight * (0.78f + sub * 0.14f);
                    float subScale = canopyR * (0.72f - sub * 0.08f);
                    Basis subOrient = RotateBasisAroundUp(orient, tiltedUp, subAngle);
                    Basis subBasis = subOrient.ScaledLocal(new GVector3(subScale, subScale * 0.46f, subScale));
                    _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, new Transform3D(subBasis, rootPos + tiltedUp * subY + subOffset));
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
                    _radialHangingVineMultiMesh!.SetInstanceTransform(vineIdx, new Transform3D(vineBasis, vineTop));
                    GColor vCol = (v & 1) == 0
                        ? new GColor(0.20f, 0.96f, 0.86f)
                        : new GColor(0.74f, 0.36f, 0.98f);
                    _radialHangingVineMultiMesh.SetInstanceColor(vineIdx++, vCol);
                }
            }
            else
            {
                // SpiralJunglePalm: 2 overlapping organic cluster crowns
                GColor pCol = EvaluateFloraPaletteColor(nHue, t.ColorHue01, t.Bioluminescence01, isAccentViolet: nCluster > 0.84f);
                GVector3 canopyTop = rootPos + tiltedUp * trunkHeight;
                Basis canopyBasis0 = orient.ScaledLocal(new GVector3(canopyR * 1.12f, canopyR * 0.52f, canopyR * 1.12f));
                _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, new Transform3D(canopyBasis0, canopyTop));
                _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol);

                if (canopyIdx < safeCanopies)
                {
                    float crownRot = 1.45f + nYaw * 2.0f;
                    Basis upperOrient = RotateBasisAroundUp(orient, tiltedUp, crownRot);
                    GVector3 upperOffset = (right * MathF.Cos(crownRot) + orthoFwd * MathF.Sin(crownRot)) * (canopyR * 0.24f);
                    Basis canopyBasis1 = upperOrient.ScaledLocal(new GVector3(canopyR * 0.82f, canopyR * 0.44f, canopyR * 0.82f));
                    _radialTreeCanopyMultiMesh.SetInstanceTransform(canopyIdx, new Transform3D(canopyBasis1, canopyTop + tiltedUp * (canopyR * 0.24f) + upperOffset));
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol.Lightened(0.10f));
                }
            }
        }

        _radialTreeTrunkMultiMesh!.VisibleInstanceCount = trunkIdx;
        _radialTreeCanopyMultiMesh!.VisibleInstanceCount = canopyIdx;
        _radialMushroomCapMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialFernMultiMesh!.VisibleInstanceCount = fernIdx;
        _radialHangingVineMultiMesh!.VisibleInstanceCount = vineIdx;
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
        if (isAccentViolet)
        {
            float vMix = Math.Clamp(0.5f * nHue + 0.5f * treeHue01, 0.0f, 1.0f);
            return new GColor(
                0.56f + vMix * 0.24f,
                0.22f + bio01 * 0.18f,
                0.76f + vMix * 0.20f);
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
            // Lush teal
            float k = (t - 0.34f) / 0.34f;
            return new GColor(0.07f + k * 0.05f, 0.58f + k * 0.12f, 0.44f + k * 0.16f);
        }
        // Bioluminescent cyan-jade
        float j = (t - 0.68f) / 0.32f;
        return new GColor(0.10f + j * 0.08f, 0.72f + j * 0.16f, 0.56f + bio01 * 0.24f);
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

    private static bool IsNearProofCardinalSpawn(GVector3 rootPos, GVector3 sphereCenter, float innerR)
    {
        const float clearanceSq = 16.0f * 16.0f;
        GVector3 pFloor = sphereCenter + new GVector3(0.0f, -innerR, 0.0f);
        GVector3 pWall = sphereCenter + new GVector3(innerR, 0.0f, 0.0f);
        GVector3 pCeil = sphereCenter + new GVector3(0.0f, innerR, 0.0f);
        return rootPos.DistanceSquaredTo(pFloor) < clearanceSq
            || rootPos.DistanceSquaredTo(pWall) < clearanceSq
            || rootPos.DistanceSquaredTo(pCeil) < clearanceSq;
    }

    private static ArrayMesh BuildOrganicCanopyClusterMesh()
    {
        // 7 closed, manifold oblate foliage lobes with smooth averaged vertex normals
        ReadOnlySpan<(GVector3 Center, GVector3 Radii, float Yaw)> lobes = stackalloc[]
        {
            (new GVector3( 0.00f,  0.22f,  0.00f), new GVector3(0.64f, 0.34f, 0.60f), 0.00f),
            (new GVector3( 0.44f,  0.04f,  0.24f), new GVector3(0.56f, 0.28f, 0.50f), 0.45f),
            (new GVector3(-0.46f,  0.06f, -0.20f), new GVector3(0.58f, 0.30f, 0.48f), 2.15f),
            (new GVector3(-0.28f, -0.08f,  0.44f), new GVector3(0.50f, 0.25f, 0.52f), 3.85f),
            (new GVector3( 0.32f,  0.10f, -0.42f), new GVector3(0.52f, 0.27f, 0.46f), 5.10f),
            (new GVector3( 0.56f, -0.06f, -0.10f), new GVector3(0.44f, 0.23f, 0.42f), 1.20f),
            (new GVector3(-0.14f,  0.26f,  0.12f), new GVector3(0.46f, 0.27f, 0.44f), 2.90f),
        };

        BuildUnitIcosphere(subdivisions: 2, out GVector3[] sphereVerts, out int[] cwTris);
        int vCount = sphereVerts.Length;
        GVector3[] posBuf = new GVector3[vCount];
        GVector3[] normBuf = new GVector3[vCount];
        GColor[] colBuf = new GColor[vCount];
        GVector2[] uvBuf = new GVector2[vCount];

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int k = 0; k < lobes.Length; k++)
        {
            var (center, radii, yaw) = lobes[k];
            float cy = MathF.Cos(yaw), sy = MathF.Sin(yaw);

            for (int v = 0; v < vCount; v++)
            {
                GVector3 u = sphereVerts[v];
                float upperBlend = 0.5f + 0.5f * u.Y;
                float ySquash = 0.72f + 0.28f * upperBlend;
                float billow = 1.0f
                    + 0.075f * MathF.Sin(u.X * 2.9f + u.Z * 2.3f + k * 1.7f)
                    + 0.055f * MathF.Cos(u.Z * 3.1f - u.Y * 2.1f + k * 2.3f);

                float lx = u.X * radii.X * billow;
                float ly = u.Y * radii.Y * ySquash * (1.0f + 0.04f * MathF.Sin(u.X * 2.4f - u.Z * 2.6f + k));
                float lz = u.Z * radii.Z * billow;

                GVector3 pos = center + new GVector3(lx * cy - lz * sy, ly, lx * sy + lz * cy);
                posBuf[v] = pos;
                normBuf[v] = GVector3.Zero;

                float distOut = Math.Clamp(pos.Length() / 1.15f, 0.0f, 1.0f);
                float ao = Math.Clamp(0.62f + 0.24f * upperBlend + 0.14f * distOut, 0.55f, 1.0f);
                colBuf[v] = new GColor(ao, ao, ao, 1.0f);
                uvBuf[v] = new GVector2(0.5f + 0.5f * u.X, Math.Clamp(upperBlend, 0.0f, 1.0f));
            }

            for (int t = 0; t < cwTris.Length; t += 3)
            {
                int i0 = cwTris[t], i1 = cwTris[t + 1], i2 = cwTris[t + 2];
                GVector3 faceOut = (posBuf[i2] - posBuf[i0]).Cross(posBuf[i1] - posBuf[i0]);
                normBuf[i0] += faceOut;
                normBuf[i1] += faceOut;
                normBuf[i2] += faceOut;
            }

            for (int v = 0; v < vCount; v++)
            {
                GVector3 n = normBuf[v];
                if (n.LengthSquared() < 1e-8f)
                {
                    GVector3 u = sphereVerts[v];
                    n = new GVector3(u.X * cy - u.Z * sy, u.Y, u.X * sy + u.Z * cy);
                }
                normBuf[v] = n.Normalized();
            }

            for (int t = 0; t < cwTris.Length; t += 3)
            {
                int i0 = cwTris[t], i1 = cwTris[t + 1], i2 = cwTris[t + 2];
                EmitTriCwUv(st, posBuf[i0], posBuf[i1], posBuf[i2],
                    normBuf[i0], normBuf[i1], normBuf[i2],
                    colBuf[i0], colBuf[i1], colBuf[i2],
                    uvBuf[i0], uvBuf[i1], uvBuf[i2]);
            }
        }

        return st.Commit();
    }

    private static void BuildUnitIcosphere(int subdivisions, out GVector3[] vertices, out int[] cwTriangles)
    {
        float t = (1.0f + MathF.Sqrt(5.0f)) * 0.5f;
        var verts = new System.Collections.Generic.List<GVector3>(162)
        {
            new GVector3(-1f,  t, 0f).Normalized(), new GVector3( 1f,  t, 0f).Normalized(),
            new GVector3(-1f, -t, 0f).Normalized(), new GVector3( 1f, -t, 0f).Normalized(),
            new GVector3(0f, -1f,  t).Normalized(), new GVector3(0f,  1f,  t).Normalized(),
            new GVector3(0f, -1f, -t).Normalized(), new GVector3(0f,  1f, -t).Normalized(),
            new GVector3( t, 0f, -1f).Normalized(), new GVector3( t, 0f,  1f).Normalized(),
            new GVector3(-t, 0f, -1f).Normalized(), new GVector3(-t, 0f,  1f).Normalized()
        };
        int[] baseFaces =
        {
            0, 11, 5,   0, 5, 1,    0, 1, 7,    0, 7, 10,   0, 10, 11,
            1, 5, 9,    5, 11, 4,   11, 10, 2,  10, 7, 6,   7, 1, 8,
            3, 9, 4,    3, 4, 2,    3, 2, 6,    3, 6, 8,    3, 8, 9,
            4, 9, 5,    2, 4, 11,   6, 2, 10,   8, 6, 7,    9, 8, 1
        };

        var tris = new System.Collections.Generic.List<int>(320 * 3);
        for (int i = 0; i < baseFaces.Length; i += 3)
        {
            int i0 = baseFaces[i], i1 = baseFaces[i + 1], i2 = baseFaces[i + 2];
            GVector3 a = verts[i0], b = verts[i1], c = verts[i2];
            if ((b - a).Cross(c - a).Dot(a + b + c) > 0.0f) (i1, i2) = (i2, i1);
            tris.Add(i0); tris.Add(i1); tris.Add(i2);
        }

        var midpointCache = new System.Collections.Generic.Dictionary<ulong, int>(512);
        int GetMidpoint(int a, int b)
        {
            ulong key = ((ulong)(uint)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            if (midpointCache.TryGetValue(key, out int cached)) return cached;
            int idx = verts.Count;
            verts.Add((verts[a] + verts[b]).Normalized());
            midpointCache[key] = idx;
            return idx;
        }

        for (int s = 0; s < subdivisions; s++)
        {
            var nextTris = new System.Collections.Generic.List<int>(tris.Count * 4);
            midpointCache.Clear();
            for (int i = 0; i < tris.Count; i += 3)
            {
                int v0 = tris[i], v1 = tris[i + 1], v2 = tris[i + 2];
                int m01 = GetMidpoint(v0, v1), m12 = GetMidpoint(v1, v2), m20 = GetMidpoint(v2, v0);
                nextTris.Add(v0);  nextTris.Add(m01); nextTris.Add(m20);
                nextTris.Add(m01); nextTris.Add(v1);  nextTris.Add(m12);
                nextTris.Add(m20); nextTris.Add(m12); nextTris.Add(v2);
                nextTris.Add(m01); nextTris.Add(m12); nextTris.Add(m20);
            }
            tris = nextTris;
        }

        vertices = verts.ToArray();
        cwTriangles = tris.ToArray();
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

        // Dual orthogonal catenary/drooping vine ribbons hanging from Y=0 (canopy) down to Y=-1 (tip)
        const int segs = 10;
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

                GColor col0 = new GColor(0.75f + 0.25f * t0, 0.75f + 0.25f * t0, 0.75f + 0.25f * t0, 1.0f);
                GColor col1 = new GColor(0.75f + 0.25f * t1, 0.75f + 0.25f * t1, 0.75f + 0.25f * t1, 1.0f);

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

        float leafNode = 1.0f + 0.55f * MathF.Abs(MathF.Sin(t * MathF.PI * 4.0f));
        halfWidth = (0.11f * (1.0f - 0.72f * t)) * leafNode;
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

    private readonly struct MonolithWaterfallAnchor
    {
        public readonly GVector3 TopPos;
        public readonly GVector3 Up;
        public readonly GVector3 Forward;
        public readonly float WidthMeters;
        public readonly float DropHeightMeters;

        public MonolithWaterfallAnchor(GVector3 topPos, GVector3 up, GVector3 forward, float widthMeters, float dropHeightMeters)
        {
            TopPos = topPos;
            Up = up;
            Forward = forward;
            WidthMeters = widthMeters;
            DropHeightMeters = dropHeightMeters;
        }
    }

    private void EnsureRadialWaterfallsInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        if (_radialWaterfallMultiMeshInst != null && IsInstanceValid(_radialWaterfallMultiMeshInst)) return;

        Span<HollowWaterfallAnchor> anchors = stackalloc HollowWaterfallAnchor[96];
        int cavityCount = HollowSphereGenerator.GenerateWaterfallAnchors(in _radialHollowConfig, anchors);

        // Add dramatic waterfalls cascading off the rims of floating monoliths into the cavity
        Span<MonolithWaterfallAnchor> monolithWaterfalls = stackalloc MonolithWaterfallAnchor[16];
        int monolithWfCount = 0;
        if (_radialHollowConfig.InnerRadius >= 100.0f)
        {
            const int monolithCount = 28;
            const float goldenAngle = 2.39996323f;
            ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);
            GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);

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

                if (width < 10.2f && (i % 3) != 0) continue;

                GVector3 up = -dir;
                GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 right = refFwd.Cross(up).Normalized();
                GVector3 fwd = up.Cross(right).Normalized();
                GVector3 pos = sphereCenter + dir * orbitDist;

                float edgeAngle = (((mSeed >> 48) & 0xFFUL) / 255.0f) * TwoPiTrees;
                GVector3 edgeDir = (right * MathF.Cos(edgeAngle) + fwd * MathF.Sin(edgeAngle)).Normalized();
                GVector3 lipPos = pos + up * (height * 0.44f) + edgeDir * (width * 0.86f);
                float wfWidth = MathF.Max(8.5f, width * 0.95f);
                float wfDrop = Math.Clamp((_radialHollowConfig.InnerRadius - orbitDist) * 0.72f, 38.0f, 120.0f);

                monolithWaterfalls[monolithWfCount++] = new MonolithWaterfallAnchor(lipPos, up, edgeDir, wfWidth, wfDrop);
            }
        }

        int totalCount = cavityCount + monolithWfCount;
        if (totalCount <= 0) return;

        var wfShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                float wfHash(vec2 p) {
                    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453123);
                }
                float wfNoise(vec2 p) {
                    vec2 i = floor(p);
                    vec2 f = fract(p);
                    vec2 u = f * f * (3.0 - 2.0 * f);
                    return mix(
                        mix(wfHash(i), wfHash(i + vec2(1.0, 0.0)), u.x),
                        mix(wfHash(i + vec2(0.0, 1.0)), wfHash(i + vec2(1.0, 1.0)), u.x),
                        u.y);
                }
                float wfFbm(vec2 p) {
                    float v = 0.0;
                    float a = 0.5;
                    for (int i = 0; i < 3; i++) {
                        v += a * wfNoise(p);
                        p = p * 2.07 + vec2(13.7, 7.3);
                        a *= 0.5;
                    }
                    return v;
                }
                void fragment() {
                    float turbMain = wfFbm(vec2(UV.x * 7.5, UV.y * 2.8 - TIME * 1.85));
                    float turbDetail = wfFbm(vec2(UV.x * 16.0 + turbMain * 1.4, UV.y * 5.2 - TIME * 2.95));
                    float turbFine = wfFbm(vec2(UV.x * 26.0 - turbDetail * 1.1, UV.y * 9.0 - TIME * 3.80));
                    float crestFoam = smoothstep(0.18, 0.0, UV.y) * (0.45 + 0.40 * turbDetail);
                    float plungeFoam = smoothstep(0.66, 1.0, UV.y) * (0.50 + 0.45 * turbMain);
                    float cascadeFoam = smoothstep(0.46, 0.88, turbMain * 0.60 + turbDetail * 0.40) * 0.68;
                    float foam = clamp(cascadeFoam + crestFoam + plungeFoam + turbFine * 0.22, 0.0, 1.0);
                    vec3 deepAqua = vec3(0.07, 0.46, 0.68);
                    vec3 midCascade = vec3(0.18, 0.68, 0.84);
                    vec3 brightFoam = vec3(0.76, 0.88, 0.92);
                    vec3 col = mix(deepAqua, midCascade, clamp(turbMain * 1.15, 0.0, 1.0));
                    col = mix(col, brightFoam, foam);
                    ALBEDO = min(col, vec3(0.92));
                    float edgeWarp = (turbMain - 0.5) * 0.16;
                    float sideFade = smoothstep(0.0, 0.24, UV.x + edgeWarp) * smoothstep(1.0, 0.76, UV.x + edgeWarp);
                    float topFade = smoothstep(0.0, 0.14, UV.y + (turbDetail - 0.5) * 0.06);
                    float bottomFade = smoothstep(1.0, 0.76, UV.y - (turbMain - 0.5) * 0.08);
                    float baseAlpha = clamp(0.28 + foam * 0.48 + turbDetail * 0.14, 0.20, 0.84);
                    ALPHA = baseAlpha * sideFade * topFade * bottomFade;
                }
                """
        };
        var wfMat = new ShaderMaterial { Shader = wfShader };

        _radialWaterfallMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = totalCount,
            VisibleInstanceCount = totalCount,
            Mesh = BuildWaterfallCurtainMesh()
        };
        _radialWaterfallMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialHollowWaterfalls",
            Multimesh = _radialWaterfallMultiMesh,
            MaterialOverride = wfMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialWaterfallMultiMeshInst);

        var mistShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_back, unshaded;
                void fragment() {
                    float ndv = max(dot(normalize(NORMAL), normalize(VIEW)), 0.0);
                    float radialFalloff = pow(ndv, 2.35);
                    float billow = 0.82 + 0.18 * sin(UV.x * 12.566 + TIME * 0.9) * cos(UV.y * 8.0 - TIME * 0.7);
                    float heightFade = smoothstep(0.0, 0.28, UV.y) * smoothstep(1.0, 0.22, UV.y);
                    ALBEDO = vec3(0.62, 0.84, 0.90);
                    ALPHA = clamp(radialFalloff * billow * heightFade * 0.24, 0.0, 0.24);
                }
                """
        };
        var mistMat = new ShaderMaterial { Shader = mistShader };

        _radialWaterfallMistMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = totalCount,
            VisibleInstanceCount = totalCount,
            Mesh = BuildWaterfallMistCloudMesh()
        };
        _radialWaterfallMistMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialHollowWaterfallMist",
            Multimesh = _radialWaterfallMistMultiMesh,
            MaterialOverride = mistMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialWaterfallMistMultiMeshInst);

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
            SetWaterfallAndMistTransform(idx++, topPos, up, fwd, wideW, tallDrop);
        }

        for (int m = 0; m < monolithWfCount; m++)
        {
            ref readonly var mwf = ref monolithWaterfalls[m];
            SetWaterfallAndMistTransform(idx++, mwf.TopPos, mwf.Up, mwf.Forward, mwf.WidthMeters, mwf.DropHeightMeters);
        }
    }

    private void SetWaterfallAndMistTransform(int idx, GVector3 topPos, GVector3 up, GVector3 fwd, float width, float dropHeight)
    {
        GVector3 right = fwd.Cross(up).Normalized();
        Basis orient = new(right, up, fwd);

        Basis wfBasis = orient.ScaledLocal(new GVector3(width, dropHeight, 1.0f));
        _radialWaterfallMultiMesh!.SetInstanceTransform(idx, new Transform3D(wfBasis, topPos));

        GVector3 plungePos = topPos - up * dropHeight + fwd * 1.6f;
        float mistR = width * 0.72f * 1.6f;
        Basis mistBasis = orient.ScaledLocal(new GVector3(mistR, mistR * 0.58f, mistR));
        _radialWaterfallMistMultiMesh!.SetInstanceTransform(idx, new Transform3D(mistBasis, plungePos));
    }

    private static ArrayMesh BuildWaterfallCurtainMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Curved, tapered cascade curtain: 1.0x width at lip (v=0) widening to 1.55x at plunge (v=1)
        const int xSegs = 10;
        const int ySegs = 16;
        for (int iy = 0; iy < ySegs; iy++)
        {
            float v0 = (float)iy / ySegs;
            float v1 = (float)(iy + 1) / ySegs;
            float y0 = -v0;
            float y1 = -v1;
            float wScale0 = 1.0f + 0.55f * MathF.Pow(v0, 0.85f);
            float wScale1 = 1.0f + 0.55f * MathF.Pow(v1, 0.85f);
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

                float arch0 = 0.22f * MathF.Sin(u0 * MathF.PI);
                float arch1 = 0.22f * MathF.Sin(u1 * MathF.PI);
                float r00 = (arch0 * (0.35f + 0.65f * v0)) + (0.11f * MathF.Sin(u0 * MathF.PI * 3.0f + v0 * 2.4f) + 0.05f * MathF.Cos(u0 * MathF.PI * 5.0f - v0 * 3.0f)) * v0;
                float r10 = (arch1 * (0.35f + 0.65f * v0)) + (0.11f * MathF.Sin(u1 * MathF.PI * 3.0f + v0 * 2.4f) + 0.05f * MathF.Cos(u1 * MathF.PI * 5.0f - v0 * 3.0f)) * v0;
                float r11 = (arch1 * (0.35f + 0.65f * v1)) + (0.11f * MathF.Sin(u1 * MathF.PI * 3.0f + v1 * 2.4f) + 0.05f * MathF.Cos(u1 * MathF.PI * 5.0f - v1 * 3.0f)) * v1;
                float r01 = (arch0 * (0.35f + 0.65f * v1)) + (0.11f * MathF.Sin(u0 * MathF.PI * 3.0f + v1 * 2.4f) + 0.05f * MathF.Cos(u0 * MathF.PI * 5.0f - v1 * 3.0f)) * v1;

                GVector3 a = new(x0Top, y0, zBase0 + r00);
                GVector3 b = new(x1Top, y0, zBase0 + r10);
                GVector3 c = new(x1Bot, y1, zBase1 + r11);
                GVector3 d = new(x0Bot, y1, zBase1 + r01);

                GVector3 n0 = new GVector3((u0 - 0.5f) * 0.45f, 0.14f, 1.0f).Normalized();
                GVector3 n1 = new GVector3((u1 - 0.5f) * 0.45f, 0.14f, 1.0f).Normalized();

                st.SetNormal(n0); st.SetUV(new GVector2(u0, v0)); st.AddVertex(a);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v0)); st.AddVertex(b);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v1)); st.AddVertex(c);

                st.SetNormal(n0); st.SetUV(new GVector2(u0, v0)); st.AddVertex(a);
                st.SetNormal(n1); st.SetUV(new GVector2(u1, v1)); st.AddVertex(c);
                st.SetNormal(n0); st.SetUV(new GVector2(u0, v1)); st.AddVertex(d);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildWaterfallMistCloudMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 4 overlapping billowing mist lobes with strict CW winding for soft radial alpha fade
        ReadOnlySpan<(GVector3 Center, GVector3 Radii)> puffs = stackalloc[]
        {
            (new GVector3(0.00f, 0.10f, 0.00f), new GVector3(1.00f, 0.72f, 1.00f)),
            (new GVector3(0.55f, 0.00f, 0.22f), new GVector3(0.72f, 0.56f, 0.74f)),
            (new GVector3(-0.55f, 0.02f, -0.18f), new GVector3(0.74f, 0.58f, 0.70f)),
            (new GVector3(0.05f, 0.28f, -0.35f), new GVector3(0.68f, 0.54f, 0.68f)),
        };

        const int latSegs = 6;
        const int lonSegs = 10;

        for (int k = 0; k < puffs.Length; k++)
        {
            var (center, radii) = puffs[k];
            for (int lat = 0; lat < latSegs; lat++)
            {
                float t0 = MathF.PI * lat / latSegs;
                float t1 = MathF.PI * (lat + 1) / latSegs;
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    float p0 = TwoPiTrees * lon / lonSegs;
                    float p1 = TwoPiTrees * (lon + 1) / lonSegs;

                    EvalMistVertex(t0, p0, center, radii, out GVector3 a, out GVector3 na, out GVector2 uva);
                    EvalMistVertex(t1, p0, center, radii, out GVector3 b, out GVector3 nb, out GVector2 uvb);
                    EvalMistVertex(t1, p1, center, radii, out GVector3 c, out GVector3 nc, out GVector2 uvc);
                    EvalMistVertex(t0, p1, center, radii, out GVector3 d, out GVector3 nd, out GVector2 uvd);

                    EmitTriCwUv(st, a, d, c, na, nd, nc, Colors.White, Colors.White, Colors.White, uva, uvd, uvc);
                    EmitTriCwUv(st, a, c, b, na, nc, nb, Colors.White, Colors.White, Colors.White, uva, uvc, uvb);
                }
            }
        }

        return st.Commit();
    }

    private static void EvalMistVertex(float theta, float phi, GVector3 center, GVector3 radii, out GVector3 pos, out GVector3 normal, out GVector2 uv)
    {
        float sinT = MathF.Sin(theta);
        float cosT = MathF.Cos(theta);
        float cosP = MathF.Cos(phi);
        float sinP = MathF.Sin(phi);
        GVector3 unit = new(sinT * cosP, cosT, sinT * sinP);
        pos = center + new GVector3(unit.X * radii.X, unit.Y * radii.Y, unit.Z * radii.Z);
        normal = new GVector3(unit.X / radii.X, unit.Y / radii.Y, unit.Z / radii.Z).Normalized();
        uv = new GVector2(phi / TwoPiTrees, Math.Clamp(0.5f + 0.5f * cosT, 0.0f, 1.0f));
    }
}
