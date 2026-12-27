using System;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Smooth organic radial flora rendering for Hollow Earth (<c>--radial-hollow-earth</c>) and
/// Floating Planetoids. Consumes <see cref="RadialFloraField"/> and orients every tree strictly
/// along <c>up = tree.UpDirection</c> (<c>-gDir</c> toward Dragon Sun on the Hollow Earth shell,
/// outward <c>+normalize(pos - planet.Center)</c> on planetoids). Zero blocky cubes.
/// </summary>
public partial class MainWorld
{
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

        int treeCount = _radialFloraField.Count;
        if (treeCount <= 0) return;

        var trees = _radialFloraField.AllTrees;
        int trunkCapCount = 0;
        int mushroomCount = 0;
        int fernCount = 0;
        int vineCount = 0;
        for (int i = 0; i < trees.Length; i++)
        {
            switch (trees[i].Archetype)
            {
                case RadialFloraArchetype.MegafaunaHomeTree:
                    trunkCapCount += 3; // 3-tier umbrella canopy + trunk
                    vineCount += 2;
                    break;
                case RadialFloraArchetype.SpiralJunglePalm:
                    trunkCapCount += 1;
                    break;
                case RadialFloraArchetype.BioluminescentMushroom:
                    mushroomCount++;
                    break;
                case RadialFloraArchetype.TropicalFernCluster:
                    fernCount++;
                    break;
            }
        }

        int safeTrunks = Math.Max(1, treeCount);
        int safeCanopies = Math.Max(1, trunkCapCount);
        int safeMushrooms = Math.Max(1, mushroomCount);
        int safeFerns = Math.Max(1, fernCount);
        int safeVines = Math.Max(1, vineCount);

        if (_radialTreeTrunkMultiMeshInst == null || !IsInstanceValid(_radialTreeTrunkMultiMeshInst))
        {
            var trunkMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = false,
                AlbedoColor = new GColor(0.36f, 0.24f, 0.16f),
                Roughness = 0.88f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialTreeTrunkMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeTrunks,
                VisibleInstanceCount = 0,
                Mesh = BuildCwTaperedTrunkArrayMesh(baseRadius: 0.40f, topRadius: 0.14f, height: 1.0f, radialSegs: 8)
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
                            ALBEDO = COLOR.rgb;
                            EMISSION = COLOR.rgb * 0.22;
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
                Mesh = BuildCwUvSphereArrayMesh(1.0f, 7, 12)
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
                            float pulse = 0.78 + 0.22 * sin(TIME * 2.4 + UV.x * 6.28);
                            ALBEDO = COLOR.rgb;
                            EMISSION = COLOR.rgb * (0.95 * pulse);
                            ROUGHNESS = 0.35;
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
                Mesh = BuildCwUvSphereArrayMesh(1.0f, 6, 12)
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
                Roughness = 0.75f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialFernMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = safeFerns,
                VisibleInstanceCount = 0,
                Mesh = BuildCwUvSphereArrayMesh(1.0f, 5, 8)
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
                        render_mode blend_mix, depth_draw_opaque, cull_back, unshaded;
                        void fragment() {
                            float sway = 0.7 + 0.3 * sin(TIME * 1.8 + UV.y * 8.0);
                            ALBEDO = COLOR.rgb * sway;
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
                Mesh = BuildCwTaperedTrunkArrayMesh(baseRadius: 0.10f, topRadius: 0.04f, height: 1.0f, radialSegs: 5)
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
            GVector3 right = fwd.Cross(up).Normalized();
            GVector3 orthoFwd = up.Cross(right).Normalized();
            Basis orient = new(right, up, orthoFwd);

            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            float trunkScaleXZ = MathF.Max(0.25f, t.TrunkRadiusMeters / 0.40f);
            float trunkHeight = MathF.Max(1.2f, t.HeightMeters * 0.74f);
            float canopyR = MathF.Max(0.85f, t.CanopyRadiusMeters);

            if (t.Archetype == RadialFloraArchetype.TropicalFernCluster)
            {
                Basis fernBasis = orient.ScaledLocal(new GVector3(canopyR, t.HeightMeters * 0.55f, canopyR));
                _radialFernMultiMesh!.SetInstanceTransform(fernIdx, new Transform3D(fernBasis, rootPos + up * (t.HeightMeters * 0.25f)));
                GColor fCol = new GColor(0.08f + t.ColorHue01 * 0.14f, 0.62f + t.ColorHue01 * 0.28f, 0.26f + t.Bioluminescence01 * 0.35f);
                _radialFernMultiMesh.SetInstanceColor(fernIdx++, fCol);
                continue;
            }

            // Trunk for Home-Tree, Spiral Palm, and Mushroom
            Basis trunkBasis = orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ));
            _radialTreeTrunkMultiMesh!.SetInstanceTransform(trunkIdx, new Transform3D(trunkBasis, rootPos));
            GColor trunkCol = t.Archetype == RadialFloraArchetype.BioluminescentMushroom
                ? new GColor(0.45f, 0.72f, 0.85f)
                : new GColor(0.36f, 0.24f, 0.16f);
            _radialTreeTrunkMultiMesh.SetInstanceColor(trunkIdx++, trunkCol);

            if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                Basis capBasis = orient.ScaledLocal(new GVector3(canopyR, canopyR * 0.36f, canopyR));
                GVector3 capPos = rootPos + up * trunkHeight;
                _radialMushroomCapMultiMesh!.SetInstanceTransform(mushIdx, new Transform3D(capBasis, capPos));
                GColor mCol = t.ColorHue01 switch
                {
                    < 0.33f => new GColor(0.14f, 0.92f, 1.0f),   // Electric cyan
                    < 0.66f => new GColor(0.92f, 0.26f, 0.88f),  // Bioluminescent magenta
                    _ => new GColor(1.0f, 0.76f, 0.22f)          // Warm amber-gold
                };
                _radialMushroomCapMultiMesh.SetInstanceColor(mushIdx++, mCol);
            }
            else if (t.Archetype == RadialFloraArchetype.MegafaunaHomeTree)
            {
                // 3-tier wide Avatar Home-Tree canopy + hanging glowing tendrils
                GColor cCol = new GColor(0.10f + t.ColorHue01 * 0.14f, 0.56f + t.Bioluminescence01 * 0.24f, 0.32f + t.ColorHue01 * 0.28f);
                for (int tier = 0; tier < 3 && canopyIdx < safeCanopies; tier++)
                {
                    float tierScale = 1.0f - (tier * 0.24f);
                    float tierY = trunkHeight * (0.72f + tier * 0.22f);
                    Basis tierBasis = orient.ScaledLocal(new GVector3(canopyR * tierScale, canopyR * 0.32f * tierScale, canopyR * tierScale));
                    _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, new Transform3D(tierBasis, rootPos + up * tierY));
                    _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, cCol);
                }

                for (int v = 0; v < 2 && vineIdx < safeVines; v++)
                {
                    GVector3 radialOff = (v == 0 ? right : -orthoFwd) * (canopyR * 0.55f);
                    float vineLen = trunkHeight * 0.48f;
                    GVector3 vineBase = rootPos + up * (trunkHeight * 0.74f - vineLen) + radialOff;
                    Basis vineBasis = orient.ScaledLocal(new GVector3(1.2f, vineLen, 1.2f));
                    _radialHangingVineMultiMesh!.SetInstanceTransform(vineIdx, new Transform3D(vineBasis, vineBase));
                    _radialHangingVineMultiMesh.SetInstanceColor(vineIdx++, new GColor(0.28f, 0.96f, 0.88f));
                }
            }
            else
            {
                Basis canopyBasis = orient.ScaledLocal(new GVector3(canopyR, canopyR * 0.52f, canopyR));
                GVector3 canopyPos = new(t.CanopyCenter.X, t.CanopyCenter.Y, t.CanopyCenter.Z);
                _radialTreeCanopyMultiMesh!.SetInstanceTransform(canopyIdx, new Transform3D(canopyBasis, canopyPos));
                GColor pCol = new GColor(0.14f + t.ColorHue01 * 0.16f, 0.58f + t.ColorHue01 * 0.22f, 0.22f + t.Bioluminescence01 * 0.25f);
                _radialTreeCanopyMultiMesh.SetInstanceColor(canopyIdx++, pCol);
            }
        }

        _radialTreeTrunkMultiMesh!.VisibleInstanceCount = trunkIdx;
        _radialTreeCanopyMultiMesh!.VisibleInstanceCount = canopyIdx;
        _radialMushroomCapMultiMesh!.VisibleInstanceCount = mushIdx;
        _radialFernMultiMesh!.VisibleInstanceCount = fernIdx;
        _radialHangingVineMultiMesh!.VisibleInstanceCount = vineIdx;
    }

    private static ArrayMesh BuildCwTaperedTrunkArrayMesh(float baseRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < radialSegs; i++)
        {
            float a0 = (2.0f * MathF.PI * i) / radialSegs;
            float a1 = (2.0f * MathF.PI * (i + 1)) / radialSegs;
            GVector3 b0 = new(MathF.Cos(a0) * baseRadius, 0f, MathF.Sin(a0) * baseRadius);
            GVector3 b1 = new(MathF.Cos(a1) * baseRadius, 0f, MathF.Sin(a1) * baseRadius);
            GVector3 t0 = new(MathF.Cos(a0) * topRadius, height, MathF.Sin(a0) * topRadius);
            GVector3 t1 = new(MathF.Cos(a1) * topRadius, height, MathF.Sin(a1) * topRadius);
            GVector3 n0 = new GVector3(MathF.Cos(a0), 0.12f, MathF.Sin(a0)).Normalized();
            GVector3 n1 = new GVector3(MathF.Cos(a1), 0.12f, MathF.Sin(a1)).Normalized();

            st.SetNormal(n0); st.AddVertex(b0);
            st.SetNormal(n1); st.AddVertex(b1);
            st.SetNormal(n1); st.AddVertex(t1);

            st.SetNormal(n0); st.AddVertex(b0);
            st.SetNormal(n1); st.AddVertex(t1);
            st.SetNormal(n0); st.AddVertex(t0);
        }
        return st.Commit();
    }

    private void EnsureRadialWaterfallsInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;
        if (_radialWaterfallMultiMeshInst != null && IsInstanceValid(_radialWaterfallMultiMeshInst)) return;

        Span<HollowWaterfallAnchor> anchors = stackalloc HollowWaterfallAnchor[96];
        int count = HollowSphereGenerator.GenerateWaterfallAnchors(in _radialHollowConfig, anchors);
        if (count <= 0) return;

        var wfShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_disabled, unshaded;
                void fragment() {
                    float scroll = fract(UV.y * 3.0 - TIME * 1.45);
                    float streak = sin(UV.x * 26.0 + TIME * 2.2) * 0.5 + 0.5;
                    float foam = smoothstep(0.65, 1.0, scroll) * 0.55 + smoothstep(0.75, 1.0, UV.y) * 0.45;
                    vec3 deepCyan = vec3(0.10, 0.62, 0.88);
                    vec3 foamWhite = vec3(0.76, 0.96, 1.0);
                    ALBEDO = mix(deepCyan, foamWhite, clamp(foam + streak * 0.25, 0.0, 1.0));
                    ALPHA = clamp(0.52 + foam * 0.36 + streak * 0.12, 0.38, 0.92);
                }
                """
        };
        var wfMat = new ShaderMaterial { Shader = wfShader };

        _radialWaterfallMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = count,
            VisibleInstanceCount = count,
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

        var mistMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new GColor(0.58f, 0.92f, 1.0f, 0.28f),
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _radialWaterfallMistMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = count,
            VisibleInstanceCount = count,
            Mesh = BuildCwUvSphereArrayMesh(1.0f, 6, 10)
        };
        _radialWaterfallMistMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialHollowWaterfallMist",
            Multimesh = _radialWaterfallMistMultiMesh,
            MaterialOverride = mistMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialWaterfallMistMultiMeshInst);

        for (int i = 0; i < count; i++)
        {
            ref readonly var wf = ref anchors[i];
            GVector3 up = new GVector3(wf.UpDirection.X, wf.UpDirection.Y, wf.UpDirection.Z).Normalized();
            GVector3 fwd = new GVector3(wf.ForwardDirection.X, wf.ForwardDirection.Y, wf.ForwardDirection.Z);
            fwd = (fwd - up * fwd.Dot(up)).Normalized();
            if (fwd.LengthSquared() < 1e-6f) fwd = GVector3.Forward;
            GVector3 right = fwd.Cross(up).Normalized();
            Basis orient = new(right, up, fwd);

            GVector3 topPos = new(wf.TopPosition.X, wf.TopPosition.Y, wf.TopPosition.Z);
            Basis wfBasis = orient.ScaledLocal(new GVector3(wf.WidthMeters, wf.DropHeightMeters, 1.0f));
            _radialWaterfallMultiMesh.SetInstanceTransform(i, new Transform3D(wfBasis, topPos));

            GVector3 plungePos = topPos - up * wf.DropHeightMeters + fwd * 1.1f;
            float mistR = wf.WidthMeters * 0.72f;
            Basis mistBasis = orient.ScaledLocal(new GVector3(mistR, mistR * 0.55f, mistR));
            _radialWaterfallMistMultiMesh.SetInstanceTransform(i, new Transform3D(mistBasis, plungePos));
        }
    }

    private static ArrayMesh BuildWaterfallCurtainMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // Curtain hangs from Y=0 (lip) down to Y=-1 (plunge), arcing slightly forward (+Z)
        const int segs = 4;
        for (int i = 0; i < segs; i++)
        {
            float v0 = (float)i / segs;
            float v1 = (float)(i + 1) / segs;
            float y0 = -v0;
            float y1 = -v1;
            float z0 = MathF.Sin(v0 * MathF.PI * 0.5f) * 1.1f;
            float z1 = MathF.Sin(v1 * MathF.PI * 0.5f) * 1.1f;

            GVector3 a = new(-0.5f, y0, z0);
            GVector3 b = new(0.5f, y0, z0);
            GVector3 c = new(0.5f, y1, z1);
            GVector3 d = new(-0.5f, y1, z1);

            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(0f, v0)); st.AddVertex(a);
            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(1f, v0)); st.AddVertex(b);
            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(1f, v1)); st.AddVertex(c);

            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(0f, v0)); st.AddVertex(a);
            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(1f, v1)); st.AddVertex(c);
            st.SetNormal(GVector3.Forward); st.SetUV(new global::Godot.Vector2(0f, v1)); st.AddVertex(d);
        }
        return st.Commit();
    }
}
