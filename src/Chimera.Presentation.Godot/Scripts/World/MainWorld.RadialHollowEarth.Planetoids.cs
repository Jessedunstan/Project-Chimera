using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Presentation.Godot.Camera;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Floating Planetoids, Cavern Wyvern Flying Mount Spell, and Planetoid Spawn/Command Chat hooks
/// for <c>--radial-hollow-earth</c>. Keeps <see cref="MainWorld"/> partials under 1,500 lines.
/// </summary>
public partial class MainWorld
{
    private int _radialSpawnPlanetoidIndex = -1;
    private int _radialPendingPlanetoidIndex = -1;
    private FloatingPlanetoidField _radialPlanetoidField;
    private RadialFlyingMountState _radialFlyingMountSnapshot;
    private bool _radialQueuedSummonMount;
    private bool _radialQueuedToggleMount;

    private Node3D? _radialFlyingMountNode;
    private MeshInstance3D? _radialFlyingMountLeftWing;
    private MeshInstance3D? _radialFlyingMountRightWing;
    private readonly MeshInstance3D?[] _radialPlanetoidImpostors = new MeshInstance3D?[4];
    private MultiMesh? _radialFloatingMonolithRockMultiMesh;
    private MultiMeshInstance3D? _radialFloatingMonolithRockInst;
    private MultiMesh? _radialFloatingMonolithMossMultiMesh;
    private MultiMeshInstance3D? _radialFloatingMonolithMossInst;
    private MultiMesh? _radialMonolithVineMultiMesh;
    private MultiMeshInstance3D? _radialMonolithVineInst;
    private MultiMesh? _radialSporeMoteMultiMesh;
    private MultiMeshInstance3D? _radialSporeMoteInst;
    private MultiMesh? _radialCloudStrataMultiMesh;
    private MultiMeshInstance3D? _radialCloudStrataInst;

    private void EnsureRadialPlanetoidsAndMountNodes()
    {
        if (_radialHollowRoot == null) return;

        for (int i = 0; i < _radialPlanetoidField.Count && i < _radialPlanetoidImpostors.Length; i++)
        {
            if (_radialPlanetoidImpostors[i] != null && IsInstanceValid(_radialPlanetoidImpostors[i])) continue;
            var p = _radialPlanetoidField.GetEntry(i);
            var mat = new StandardMaterial3D
            {
                AlbedoColor = i switch
                {
                    0 => new GColor(0.32f, 0.62f, 0.42f),
                    1 => new GColor(0.38f, 0.52f, 0.78f),
                    2 => new GColor(0.68f, 0.45f, 0.30f),
                    _ => new GColor(0.55f, 0.38f, 0.72f)
                },
                Roughness = 0.85f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            var inst = new MeshInstance3D
            {
                Name = $"FloatingPlanetoidImpostor_{i}",
                Position = new GVector3(p.Center.X, p.Center.Y, p.Center.Z),
                Mesh = BuildCwUvSphereArrayMesh(p.EffectiveOuterRadius, 12, 18),
                MaterialOverride = mat
            };
            _radialHollowRoot.AddChild(inst);
            _radialPlanetoidImpostors[i] = inst;
        }

        if (_radialFlyingMountNode == null || !IsInstanceValid(_radialFlyingMountNode))
        {
            var bodyMat = new StandardMaterial3D { AlbedoColor = new GColor(0.24f, 0.74f, 0.88f), EmissionEnabled = true, Emission = new GColor(0.10f, 0.45f, 0.65f), EmissionEnergyMultiplier = 0.7f };
            var wingMat = new StandardMaterial3D { AlbedoColor = new GColor(0.16f, 0.48f, 0.68f), Roughness = 0.6f };
            var root = new Node3D { Name = "RadialFlyingMountWyvern", Visible = false };
            root.AddChild(new MeshInstance3D { Mesh = BuildCwEllipsoidArrayMesh(0.42f, 0.34f, 1.15f, 8, 12), MaterialOverride = bodyMat });
            root.AddChild(new MeshInstance3D { Mesh = BuildCwEllipsoidArrayMesh(0.24f, 0.22f, 0.38f, 8, 10), Position = new GVector3(0f, 0.30f, -1.25f), MaterialOverride = bodyMat });
            root.AddChild(new MeshInstance3D { Mesh = BuildCwEllipsoidArrayMesh(0.18f, 0.16f, 0.95f, 6, 10), Position = new GVector3(0f, 0.04f, 1.35f), MaterialOverride = wingMat });
            _radialFlyingMountLeftWing = new MeshInstance3D { Mesh = BuildCwTaperedWingArrayMesh(2.2f, 0.08f, 1.0f, -1.0f), Position = new GVector3(-0.35f, 0.15f, 0f), MaterialOverride = wingMat };
            _radialFlyingMountRightWing = new MeshInstance3D { Mesh = BuildCwTaperedWingArrayMesh(2.2f, 0.08f, 1.0f, 1.0f), Position = new GVector3(0.35f, 0.15f, 0f), MaterialOverride = wingMat };
            root.AddChild(_radialFlyingMountLeftWing);
            root.AddChild(_radialFlyingMountRightWing);
            _radialHollowRoot.AddChild(root);
            _radialFlyingMountNode = root;
        }

        EnsureRadialFloatingMonolithsAndSpores();
    }

    private void EnsureRadialFloatingMonolithsAndSpores()
    {
        if (_radialHollowRoot == null || _radialHollowConfig.InnerRadius < 100.0f) return;
        if (_radialFloatingMonolithRockInst != null && IsInstanceValid(_radialFloatingMonolithRockInst)) return;

        const int monolithCount = 28;
        const int vinesPerMonolith = 9;
        ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);

        var rockMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.88f,
            Metallic = 0.08f,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly,
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 1.0f, 1.0f),
            EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply,
            EmissionEnergyMultiplier = 0.85f,
            EmissionTexture = BuildMonolithVeinEmissionTexture()
        };
        _radialFloatingMonolithRockMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = monolithCount,
            VisibleInstanceCount = monolithCount,
            Mesh = BuildCraggyMonolithMesh()
        };
        _radialFloatingMonolithRockInst = new MultiMeshInstance3D
        {
            Name = "RadialFloatingMonolithRocks",
            Multimesh = _radialFloatingMonolithRockMultiMesh,
            MaterialOverride = rockMat
        };
        _radialHollowRoot.AddChild(_radialFloatingMonolithRockInst);

        var mossMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back;
                    void fragment() {
                        ALBEDO = COLOR.rgb * 0.75;
                        EMISSION = COLOR.rgb * 0.08;
                        ROUGHNESS = 0.82;
                    }
                    """
            }
        };
        _radialFloatingMonolithMossMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = monolithCount,
            VisibleInstanceCount = monolithCount,
            Mesh = BuildCraggyMossCrownMesh()
        };
        _radialFloatingMonolithMossInst = new MultiMeshInstance3D
        {
            Name = "RadialFloatingMonolithMoss",
            Multimesh = _radialFloatingMonolithMossMultiMesh,
            MaterialOverride = mossMat
        };
        _radialHollowRoot.AddChild(_radialFloatingMonolithMossInst);

        var vineMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back;
                    void vertex() {
                        float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.37, 0.53, 0.71));
                        float sway = sin(TIME * 1.45 + phase + UV.y * 4.5) * 0.07 * UV.y;
                        VERTEX.x += sway;
                        VERTEX.z += cos(TIME * 1.15 + phase * 1.3 + UV.y * 3.8) * 0.05 * UV.y;
                    }
                    void fragment() {
                        ALBEDO = COLOR.rgb;
                        float tipGlow = smoothstep(0.45, 1.0, UV.y);
                        EMISSION = COLOR.rgb * (0.12 + tipGlow * 0.85);
                        ROUGHNESS = 0.74;
                    }
                    """
            }
        };
        _radialMonolithVineMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = monolithCount * vinesPerMonolith,
            VisibleInstanceCount = monolithCount * vinesPerMonolith,
            Mesh = BuildCwRootVineMesh()
        };
        _radialMonolithVineInst = new MultiMeshInstance3D
        {
            Name = "RadialFloatingMonolithRootVines",
            Multimesh = _radialMonolithVineMultiMesh,
            MaterialOverride = vineMat
        };
        _radialHollowRoot.AddChild(_radialMonolithVineInst);

        const float goldenAngle = 2.39996323f;
        GVector3 center = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        int vineIdx = 0;
        for (int i = 0; i < monolithCount; i++)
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
            float yawJitter = (((mSeed >> 48) & 0xFFFFUL) / 65535.0f) * MathF.Tau;

            GVector3 up = -dir;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = up.Cross(right).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter);

            GVector3 pos = center + dir * orbitDist;
            _radialFloatingMonolithRockMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width, height, width)), pos - up * (height * 0.5f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width * 1.12f, width * 0.42f, width * 1.12f)), pos + up * (height * 0.44f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceColor(i, (i & 1) == 0 ? new GColor(0.88f, 1.0f, 0.88f) : new GColor(0.76f, 0.98f, 1.0f));

            // Drape 9 hanging root-vine beards from rim ledges & jagged underside
            for (int v = 0; v < vinesPerMonolith; v++)
            {
                mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
                float vAngle = (v / (float)vinesPerMonolith) * MathF.Tau + ((mSeed & 0xFFUL) / 255.0f) * 0.55f;
                bool isUndersideBeard = v >= 5;
                float radialFrac = isUndersideBeard
                    ? 0.08f + (((mSeed >> 8) & 0xFFUL) / 255.0f) * 0.34f
                    : 0.62f + (((mSeed >> 8) & 0xFFUL) / 255.0f) * 0.36f;
                float startY = isUndersideBeard
                    ? -height * (0.28f + (((mSeed >> 16) & 0xFFUL) / 255.0f) * 0.22f)
                    : height * (0.30f + (((mSeed >> 16) & 0xFFUL) / 255.0f) * 0.14f);
                float vineLen = height * (isUndersideBeard
                    ? (0.42f + (((mSeed >> 24) & 0xFFUL) / 255.0f) * 0.55f)
                    : (0.62f + (((mSeed >> 24) & 0xFFUL) / 255.0f) * 0.68f));
                float vineThick = width * (0.09f + (((mSeed >> 32) & 0xFFUL) / 255.0f) * 0.07f);

                GVector3 localOffset = (orient.X * MathF.Cos(vAngle) + orient.Z * MathF.Sin(vAngle)) * (width * radialFrac) + up * startY;
                Basis vBasis = orient.Rotated(up, vAngle).ScaledLocal(new GVector3(vineThick, vineLen, vineThick));
                _radialMonolithVineMultiMesh.SetInstanceTransform(vineIdx, new Transform3D(vBasis, pos + localOffset));
                _radialMonolithVineMultiMesh.SetInstanceColor(vineIdx, (v % 3) == 0 ? new GColor(0.80f, 1.0f, 0.94f) : new GColor(0.92f, 1.0f, 0.84f));
                vineIdx++;
            }
        }

        const int sporeCount = 320;
        var sporeMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_add, depth_draw_never, cull_back, unshaded;
                    void fragment() {
                        float ndotv = max(dot(normalize(NORMAL), normalize(VIEW)), 0.0);
                        float softRadial = pow(ndotv, 2.2);
                        float hotCore = smoothstep(0.62, 0.98, ndotv) * 0.22;
                        float pulse = 0.76 + 0.24 * sin(TIME * 2.2 + UV.x * 12.0 + UV.y * 7.0);
                        float hdr = (softRadial * 0.78 + hotCore) * 1.15 * pulse;
                        ALBEDO = COLOR.rgb * hdr;
                    }
                    """
            }
        };
        _radialSporeMoteMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = sporeCount,
            VisibleInstanceCount = sporeCount,
            Mesh = BuildCwSoftSporeSphereMesh(radius: 0.40f, latSegs: 6, lonSegs: 10)
        };
        _radialSporeMoteInst = new MultiMeshInstance3D
        {
            Name = "RadialBioluminescentSporeMotes",
            Multimesh = _radialSporeMoteMultiMesh,
            MaterialOverride = sporeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialSporeMoteInst);

        float maxSporeDist = MathF.Max(80.0f, _radialHollowConfig.InnerRadius - 14.0f);
        float shellBandStart = MathF.Max(52.0f, _radialHollowConfig.InnerRadius - 90.0f);
        for (int i = 0; i < sporeCount; i++)
        {
            mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
            float t = (i + 0.5f) / sporeCount;
            float y = 1.0f - (2.0f * t);
            float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle + ((mSeed & 0xFFUL) * 0.015f);
            GVector3 dir = new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized();
            float distFrac = ((mSeed >> 8) & 0xFFFFUL) / 65535.0f;
            // Spread 35% of spores in the foreground forest-canopy airspace band, 65% throughout the cavity
            float dist = (i % 3 == 0)
                ? shellBandStart + distFrac * (maxSporeDist - shellBandStart)
                : 42.0f + distFrac * (maxSporeDist - 42.0f);
            GVector3 pos = center + dir * dist;
            float s = 0.85f + (((mSeed >> 24) & 0xFFFFUL) / 65535.0f) * 1.55f;
            _radialSporeMoteMultiMesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new GVector3(s, s, s)), pos));
            GColor sCol = (i % 3) switch
            {
                0 => new GColor(0.24f, 1.0f, 0.90f),
                1 => new GColor(0.72f, 0.44f, 1.0f),
                _ => new GColor(0.34f, 1.0f, 0.56f)
            };
            _radialSporeMoteMultiMesh.SetInstanceColor(i, sCol);
        }

        EnsureRadialCloudStrata();
    }

    private void EnsureRadialCloudStrata()
    {
        if (_radialHollowRoot == null || _radialHollowConfig.InnerRadius < 100.0f) return;
        if (_radialCloudStrataInst != null && IsInstanceValid(_radialCloudStrataInst)) return;

        const int cloudCount = 48;
        ulong cSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_cloud_strata"u8);
        var cloudMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_never, cull_back, unshaded;
                    void vertex() {
                        float phase = dot(MODEL_MATRIX[3].xyz, vec3(0.031, 0.047, 0.059));
                        VERTEX.x += sin(TIME * 0.18 + phase) * 0.14;
                        VERTEX.z += cos(TIME * 0.14 + phase * 1.31) * 0.14;
                        VERTEX.y += sin(TIME * 0.22 + phase * 0.87) * 0.03;
                    }
                    void fragment() {
                        float ndotv = max(dot(normalize(NORMAL), normalize(VIEW)), 0.0);
                        float fresnelFade = pow(ndotv, 1.35);
                        float radialFade = smoothstep(1.0, 0.15, UV.x);
                        float wisp = 0.72 + 0.28 * sin(UV.y * 12.56637 + TIME * 0.26 + UV.x * 4.5) * cos(UV.x * 6.28318 - TIME * 0.18);
                        ALPHA = clamp(fresnelFade * radialFade * wisp * 0.18, 0.0, 0.18);
                        ALBEDO = COLOR.rgb;
                    }
                    """
            }
        };
        _radialCloudStrataMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = cloudCount,
            VisibleInstanceCount = cloudCount,
            Mesh = BuildCwEllipsoidUvMesh(1.0f, 0.14f, 1.0f, latSegs: 6, lonSegs: 16, radialUv: true)
        };
        _radialCloudStrataInst = new MultiMeshInstance3D
        {
            Name = "RadialAtmosphericCloudStrata",
            Multimesh = _radialCloudStrataMultiMesh,
            MaterialOverride = cloudMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialCloudStrataInst);

        const float goldenAngle = 2.39996323f;
        GVector3 center = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        float maxDist = MathF.Min(320.0f, MathF.Max(165.0f, _radialHollowConfig.InnerRadius - 18.0f));
        float minDist = MathF.Min(160.0f, maxDist - 10.0f);
        float bandSpan = (maxDist - minDist) / 3.0f;

        for (int i = 0; i < cloudCount; i++)
        {
            cSeed = HollowEarthSeedMirror.SplitMix64(cSeed);
            float t = (i + 0.5f) / cloudCount;
            float y = 1.0f - (2.0f * t);
            float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle + ((cSeed & 0xFFUL) * 0.025f);
            GVector3 dir = new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized();

            int band = i % 3;
            float bandFrac = ((cSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float orbitDist = minDist + (band + bandFrac) * bandSpan;
            float radius = 18.0f + (((cSeed >> 24) & 0xFFFFUL) / 65535.0f) * 24.0f;
            float yawJitter = (((cSeed >> 40) & 0xFFFFUL) / 65535.0f) * MathF.Tau;

            GVector3 up = -dir;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = up.Cross(right).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter).ScaledLocal(new GVector3(radius, radius, radius));

            _radialCloudStrataMultiMesh.SetInstanceTransform(i, new Transform3D(orient, center + dir * orbitDist));
            GColor mistCol = band switch
            {
                0 => new GColor(0.84f, 0.93f, 0.96f),
                1 => new GColor(0.70f, 0.88f, 0.98f),
                _ => new GColor(0.64f, 0.88f, 0.86f)
            };
            _radialCloudStrataMultiMesh.SetInstanceColor(i, mistCol);
        }
    }

    private static ImageTexture BuildMonolithVeinEmissionTexture()
    {
        const int w = 64;
        const int h = 16;
        var img = global::Godot.Image.CreateEmpty(w, h, false, global::Godot.Image.Format.Rgba8);
        for (int py = 0; py < h; py++)
        {
            float v = py / (float)(h - 1);
            GColor veinHue = v < 0.5f
                ? new GColor(0.14f, 0.92f, 1.0f)
                : new GColor(0.68f, 0.28f, 1.0f);
            for (int px = 0; px < w; px++)
            {
                float u = px / (float)(w - 1);
                float mask = Math.Clamp((u - 0.46f) / 0.54f, 0.0f, 1.0f);
                mask = mask * mask * (3.0f - 2.0f * mask);
                img.SetPixel(px, py, new GColor(veinHue.R * mask, veinHue.G * mask, veinHue.B * mask, 1.0f));
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static ArrayMesh BuildCraggyMonolithMesh()
    {
        const int rings = 12;
        const int sectors = 16;
        var verts = new GVector3[rings, sectors];
        var cols = new GColor[rings, sectors];
        var uvs = new global::Godot.Vector2[rings, sectors];

        for (int r = 0; r < rings; r++)
        {
            float t = (float)r / (rings - 1);
            float terrace = MathF.Floor(t * 4.5f) / 4.5f;
            float steppedT = t * 0.62f + terrace * 0.38f;
            float shelfBoost = MathF.Sin(Math.Clamp((t - 0.58f) / 0.38f, 0.0f, 1.0f) * MathF.PI) * 0.22f;
            float topBevel = t > 0.91f ? 0.92f : 1.0f;
            float profileR = (0.09f + 0.90f * MathF.Pow(steppedT, 0.68f) + shelfBoost) * topBevel;

            for (int s = 0; s < sectors; s++)
            {
                float a = (2.0f * MathF.PI * s) / sectors;
                float ca = MathF.Cos(a);
                float sa = MathF.Sin(a);
                GVector3 probe = new(ca * (0.55f + t), t * 1.85f, sa * (0.55f + t));

                float n1 = CraggyFbm3D(probe * 2.1f);
                float ridge = 1.0f - MathF.Abs(CraggyNoise3D(probe * 3.4f + new GVector3(4.1f, 1.7f, 2.9f)));
                float flute = MathF.Sin(a * 3.0f + t * 2.4f) * 0.14f + MathF.Cos(a * 5.0f - t * 1.6f) * 0.09f;
                float rDisp = MathF.Max(0.06f, profileR * (1.0f + n1 * 0.26f + (ridge - 0.5f) * 0.22f + flute));

                // Strictly monotonic vertical progression so overhangs never self-fold
                float yBase = t;
                float yJitter = (r == rings - 1)
                    ? n1 * 0.024f
                    : (r == 0 ? ((s & 1) == 0 ? -0.02f : 0.03f) + n1 * 0.025f : n1 * 0.028f);
                float yPos = yBase + yJitter;
                verts[r, s] = new GVector3(ca * rDisp, yPos, sa * rDisp);

                float vein1 = 1.0f - MathF.Abs(CraggyNoise3D(probe * 3.9f + new GVector3(7.3f, 3.1f, 5.8f)));
                float vein2 = 1.0f - MathF.Abs(CraggyNoise3D(probe * 5.2f + new GVector3(1.4f, 8.6f, 2.2f)));
                float veinRaw = MathF.Max(MathF.Pow(Math.Clamp(vein1, 0f, 1f), 6.0f), MathF.Pow(Math.Clamp(vein2, 0f, 1f), 7.0f) * 0.85f);
                float veinIntensity = Math.Clamp((veinRaw - 0.18f) * 1.55f, 0.0f, 1.0f);
                float hueMix = CraggyNoise3D(probe * 1.7f + new GVector3(9.0f, 2.0f, 4.0f)) * 0.5f + 0.5f;

                float rockVal = 0.055f + 0.045f * (n1 * 0.5f + 0.5f) + 0.035f * t;
                GColor basalt = new(rockVal * 0.90f, rockVal * 0.94f, rockVal * 1.16f);
                GColor veinCol = new GColor(0.14f, 0.92f, 1.0f).Lerp(new GColor(0.70f, 0.28f, 1.0f), Math.Clamp(hueMix, 0.0f, 1.0f));

                cols[r, s] = basalt.Lerp(veinCol, veinIntensity);
                uvs[r, s] = new global::Godot.Vector2(Math.Clamp(veinIntensity * 0.92f + 0.04f, 0.04f, 0.96f), hueMix < 0.5f ? 0.2f : 0.8f);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int r = 0; r < rings - 1; r++)
        {
            for (int s = 0; s < sectors; s++)
            {
                int sNext = (s + 1) % sectors;
                GVector3 v00 = verts[r, s];
                GVector3 v10 = verts[r, sNext];
                GVector3 v11 = verts[r + 1, sNext];
                GVector3 v01 = verts[r + 1, s];

                GVector3 c0 = (v00 + v10 + v11) / 3.0f;
                EmitFacetedTriCw(st, v00, v10, v11, cols[r, s], cols[r, sNext], cols[r + 1, sNext],
                    uvs[r, s], uvs[r, sNext], uvs[r + 1, sNext], new GVector3(c0.X, 0f, c0.Z).Normalized());

                GVector3 c1 = (v00 + v11 + v01) / 3.0f;
                EmitFacetedTriCw(st, v00, v11, v01, cols[r, s], cols[r + 1, sNext], cols[r + 1, s],
                    uvs[r, s], uvs[r + 1, sNext], uvs[r + 1, s], new GVector3(c1.X, 0f, c1.Z).Normalized());
            }
        }

        // Jagged stalactite underside cap
        GVector3 bottomTip = new(0.06f, -0.16f, -0.04f);
        GColor tipCol = new(0.05f, 0.06f, 0.09f);
        var tipUv = new global::Godot.Vector2(0.04f, 0.2f);
        for (int s = 0; s < sectors; s++)
        {
            int sNext = (s + 1) % sectors;
            GVector3 v0 = verts[0, s];
            GVector3 v1 = verts[0, sNext];
            GVector3 outward = (((v0 + v1 + bottomTip) / 3.0f) - new GVector3(0f, 0.35f, 0f)).Normalized();
            EmitFacetedTriCw(st, bottomTip, v1, v0, tipCol, cols[0, sNext], cols[0, s], tipUv, uvs[0, sNext], uvs[0, s], outward);
        }

        // Craggy top plateau cap
        GVector3 topCenter = new(0f, 1.02f, 0f);
        GColor topCol = new(0.09f, 0.11f, 0.13f);
        var topUv = new global::Godot.Vector2(0.04f, 0.2f);
        int topRing = rings - 1;
        for (int s = 0; s < sectors; s++)
        {
            int sNext = (s + 1) % sectors;
            EmitFacetedTriCw(st, topCenter, verts[topRing, s], verts[topRing, sNext],
                topCol, cols[topRing, s], cols[topRing, sNext], topUv, uvs[topRing, s], uvs[topRing, sNext], GVector3.Up);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCraggyMossCrownMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 1 central canopy + 5 billowing rim overhang moss pads + 2 upper jungle turf tufts
        ReadOnlySpan<(GVector3 Center, GVector3 Radii, float Seed)> lobes = stackalloc (GVector3, GVector3, float)[]
        {
            (new GVector3(0.00f, 0.22f, 0.00f), new GVector3(0.84f, 0.62f, 0.84f), 1.1f),
            (new GVector3(0.62f, -0.04f, 0.12f), new GVector3(0.54f, 0.56f, 0.52f), 2.3f),
            (new GVector3(-0.58f, -0.08f, 0.24f), new GVector3(0.56f, 0.58f, 0.50f), 3.7f),
            (new GVector3(0.18f, -0.06f, 0.62f), new GVector3(0.52f, 0.54f, 0.54f), 4.9f),
            (new GVector3(-0.16f, -0.10f, -0.60f), new GVector3(0.55f, 0.60f, 0.52f), 6.1f),
            (new GVector3(0.46f, 0.02f, -0.44f), new GVector3(0.48f, 0.50f, 0.50f), 7.4f),
            (new GVector3(-0.22f, 0.52f, 0.16f), new GVector3(0.42f, 0.44f, 0.42f), 8.6f),
            (new GVector3(0.24f, 0.56f, -0.14f), new GVector3(0.38f, 0.46f, 0.38f), 9.8f)
        };

        const int latSegs = 5;
        const int lonSegs = 8;
        var pts = new GVector3[latSegs + 1, lonSegs];
        var cols = new GColor[latSegs + 1, lonSegs];

        for (int l = 0; l < lobes.Length; l++)
        {
            var (lCenter, lRad, lSeed) = lobes[l];
            for (int lat = 0; lat <= latSegs; lat++)
            {
                float theta = MathF.PI * lat / latSegs;
                float sinT = MathF.Sin(theta);
                float cosT = MathF.Cos(theta);
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    float phi = 2.0f * MathF.PI * lon / lonSegs;
                    GVector3 unit = new(sinT * MathF.Cos(phi), cosT, sinT * MathF.Sin(phi));
                    float n = CraggyFbm3D(unit * 2.4f + new GVector3(lSeed, lSeed * 0.7f, lSeed * 1.3f));
                    float disp = 1.0f + n * 0.34f;
                    // Sag underside edges slightly for dripping moss pad silhouette
                    float overhangDrop = cosT < -0.15f ? (cosT + 0.15f) * 0.25f : 0.0f;
                    GVector3 p = lCenter + new GVector3(unit.X * lRad.X * disp, (unit.Y * lRad.Y * disp) + overhangDrop, unit.Z * lRad.Z * disp);
                    pts[lat, lon] = p;

                    float heightFactor = Math.Clamp((p.Y + 0.35f) / 1.15f, 0.0f, 1.0f);
                    float glowSpec = Math.Clamp((n - 0.32f) * 2.5f, 0.0f, 1.0f);
                    GColor deepMoss = new(0.05f, 0.26f, 0.12f);
                    GColor lushMoss = new(0.14f, 0.62f, 0.26f);
                    GColor sunlitFern = new(0.28f, 0.88f, 0.48f);
                    GColor baseCol = heightFactor < 0.5f
                        ? deepMoss.Lerp(lushMoss, heightFactor * 2.0f)
                        : lushMoss.Lerp(sunlitFern, (heightFactor - 0.5f) * 2.0f);
                    cols[lat, lon] = baseCol.Lerp(new GColor(0.22f, 0.94f, 0.78f), glowSpec * 0.45f);
                }
            }

            var uvZero = global::Godot.Vector2.Zero;
            for (int lat = 0; lat < latSegs; lat++)
            {
                for (int lon = 0; lon < lonSegs; lon++)
                {
                    int lonNext = (lon + 1) % lonSegs;
                    GVector3 a = pts[lat, lon];
                    GVector3 b = pts[lat + 1, lon];
                    GVector3 c = pts[lat + 1, lonNext];
                    GVector3 d = pts[lat, lonNext];

                    if (lat > 0)
                    {
                        GVector3 out1 = (((a + d + c) / 3.0f) - lCenter).Normalized();
                        EmitFacetedTriCw(st, a, d, c, cols[lat, lon], cols[lat, lonNext], cols[lat + 1, lonNext], uvZero, uvZero, uvZero, out1);
                    }
                    if (lat < latSegs - 1)
                    {
                        GVector3 out2 = (((a + c + b) / 3.0f) - lCenter).Normalized();
                        EmitFacetedTriCw(st, a, c, b, cols[lat, lon], cols[lat + 1, lonNext], cols[lat + 1, lon], uvZero, uvZero, uvZero, out2);
                    }
                }
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwRootVineMesh()
    {
        const int segs = 6;
        const int sides = 4;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var ringVerts = new GVector3[segs + 1, sides];
        var ringCols = new GColor[segs + 1];
        var ringUvs = new global::Godot.Vector2[segs + 1];

        GColor rootDark = new(0.11f, 0.24f, 0.13f);
        GColor midMoss = new(0.16f, 0.52f, 0.28f);
        GColor glowTip = new(0.24f, 0.96f, 0.78f);

        for (int i = 0; i <= segs; i++)
        {
            float t = (float)i / segs;
            float r = 0.085f * (1.0f - t * 0.78f);
            float cx = MathF.Sin(t * 4.2f) * 0.065f;
            float cz = MathF.Cos(t * 3.6f) * 0.055f - 0.055f;
            float cy = -t;

            ringCols[i] = t < 0.55f ? rootDark.Lerp(midMoss, t / 0.55f) : midMoss.Lerp(glowTip, (t - 0.55f) / 0.45f);
            ringUvs[i] = new global::Godot.Vector2(0.0f, t);
            for (int s = 0; s < sides; s++)
            {
                float a = (2.0f * MathF.PI * s) / sides + t * 0.7f;
                ringVerts[i, s] = new GVector3(cx + MathF.Cos(a) * r, cy, cz + MathF.Sin(a) * r);
            }
        }

        for (int i = 0; i < segs; i++)
        {
            float tMid = (i + 0.5f) / segs;
            GVector3 spine = new(MathF.Sin(tMid * 4.2f) * 0.065f, -tMid, MathF.Cos(tMid * 3.6f) * 0.055f - 0.055f);
            for (int s = 0; s < sides; s++)
            {
                int sNext = (s + 1) % sides;
                GVector3 a = ringVerts[i, s];
                GVector3 b = ringVerts[i, sNext];
                GVector3 c = ringVerts[i + 1, sNext];
                GVector3 d = ringVerts[i + 1, s];
                GVector3 out1 = ((a + b + c) / 3.0f) - spine;
                out1.Y = 0f;
                EmitFacetedTriCw(st, a, b, c, ringCols[i], ringCols[i], ringCols[i + 1], ringUvs[i], ringUvs[i], ringUvs[i + 1], out1.Normalized());

                GVector3 out2 = ((a + c + d) / 3.0f) - spine;
                out2.Y = 0f;
                EmitFacetedTriCw(st, a, c, d, ringCols[i], ringCols[i + 1], ringCols[i + 1], ringUvs[i], ringUvs[i + 1], ringUvs[i + 1], out2.Normalized());
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwSoftSporeSphereMesh(float radius, int latSegs, int lonSegs)
        => BuildCwEllipsoidUvMesh(radius, radius, radius, latSegs, lonSegs, radialUv: false);

    private static ArrayMesh BuildCwEllipsoidUvMesh(float rx, float ry, float rz, int latSegs, int lonSegs, bool radialUv)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float invRx2 = 1.0f / (rx * rx), invRy2 = 1.0f / (ry * ry), invRz2 = 1.0f / (rz * rz);
        for (int lat = 0; lat < latSegs; lat++)
        {
            float v0 = (float)lat / latSegs, v1 = (float)(lat + 1) / latSegs;
            float t0 = MathF.PI * v0, t1 = MathF.PI * v1;
            float st0 = MathF.Sin(t0), ct0 = MathF.Cos(t0);
            float st1 = MathF.Sin(t1), ct1 = MathF.Cos(t1);
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float u0 = (float)lon / lonSegs, u1 = (float)(lon + 1) / lonSegs;
                float p0 = 2f * MathF.PI * u0, p1 = 2f * MathF.PI * u1;
                GVector3 a = new(st0 * MathF.Cos(p0) * rx, ct0 * ry, st0 * MathF.Sin(p0) * rz);
                GVector3 b = new(st1 * MathF.Cos(p0) * rx, ct1 * ry, st1 * MathF.Sin(p0) * rz);
                GVector3 c = new(st1 * MathF.Cos(p1) * rx, ct1 * ry, st1 * MathF.Sin(p1) * rz);
                GVector3 d = new(st0 * MathF.Cos(p1) * rx, ct0 * ry, st0 * MathF.Sin(p1) * rz);
                var uvA = radialUv ? new global::Godot.Vector2(st0, u0) : new global::Godot.Vector2(u0, v0);
                var uvB = radialUv ? new global::Godot.Vector2(st1, u0) : new global::Godot.Vector2(u0, v1);
                var uvC = radialUv ? new global::Godot.Vector2(st1, u1) : new global::Godot.Vector2(u1, v1);
                var uvD = radialUv ? new global::Godot.Vector2(st0, u1) : new global::Godot.Vector2(u1, v0);
                if (lat > 0) EmitSmoothTriCw(st, a, d, c, uvA, uvD, uvC, invRx2, invRy2, invRz2);
                if (lat < latSegs - 1) EmitSmoothTriCw(st, a, c, b, uvA, uvC, uvB, invRx2, invRy2, invRz2);
            }
        }
        return st.Commit();
    }

    private static void EmitSmoothTriCw(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, global::Godot.Vector2 uvA, global::Godot.Vector2 uvB, global::Godot.Vector2 uvC, float invRx2 = 1.0f, float invRy2 = 1.0f, float invRz2 = 1.0f)
    {
        GVector3 outward = (a + b + c) / 3.0f;
        if ((b - a).Cross(c - a).Dot(outward) > 0.0f)
        {
            (b, c) = (c, b);
            (uvB, uvC) = (uvC, uvB);
        }
        st.SetNormal(new GVector3(a.X * invRx2, a.Y * invRy2, a.Z * invRz2).Normalized()); st.SetUV(uvA); st.AddVertex(a);
        st.SetNormal(new GVector3(b.X * invRx2, b.Y * invRy2, b.Z * invRz2).Normalized()); st.SetUV(uvB); st.AddVertex(b);
        st.SetNormal(new GVector3(c.X * invRx2, c.Y * invRy2, c.Z * invRz2).Normalized()); st.SetUV(uvC); st.AddVertex(c);
    }

    private static void EmitFacetedTriCw(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GColor ca, GColor cb, GColor cc,
        global::Godot.Vector2 uva, global::Godot.Vector2 uvb, global::Godot.Vector2 uvc,
        GVector3 outwardRef)
    {
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        if (cross.Dot(outwardRef) > 0.0f)
        {
            (b, c) = (c, b);
            (cb, cc) = (cc, cb);
            (uvb, uvc) = (uvc, uvb);
        }
        GVector3 faceNormal = (c - a).Cross(b - a);
        if (faceNormal.LengthSquared() < 1e-10f) return;
        faceNormal = faceNormal.Normalized();

        st.SetColor(ca); st.SetNormal(faceNormal); st.SetUV(uva); st.AddVertex(a);
        st.SetColor(cb); st.SetNormal(faceNormal); st.SetUV(uvb); st.AddVertex(b);
        st.SetColor(cc); st.SetNormal(faceNormal); st.SetUV(uvc); st.AddVertex(c);
    }

    private static float CraggyFbm3D(GVector3 p)
    {
        float v = CraggyNoise3D(p) * 0.56f;
        v += CraggyNoise3D(p * 2.13f + new GVector3(3.7f, 1.9f, 5.1f)) * 0.29f;
        v += CraggyNoise3D(p * 4.41f + new GVector3(7.1f, 4.3f, 2.7f)) * 0.15f;
        return v;
    }

    private static float CraggyNoise3D(GVector3 p)
    {
        float a = MathF.Sin(p.X * 1.73f + MathF.Cos(p.Y * 2.19f + p.Z * 1.41f));
        float b = MathF.Cos(p.Y * 1.91f - MathF.Sin(p.Z * 2.37f - p.X * 1.63f));
        float c = MathF.Sin(p.Z * 2.07f + MathF.Cos(p.X * 1.83f + p.Y * 1.57f));
        return (a + b + c) / 3.0f;
    }

    private void RenderRadialPlanetoidsAndMount()
    {
        EnsureRadialPlanetoidsAndMountNodes();

        // Hide distant planetoid shell impostor when player is close enough that DualContour chunks are carved around it
        var playerPos = _radialHollowSnapshot.PlayerBody.Position;
        for (int i = 0; i < _radialPlanetoidField.Count && i < _radialPlanetoidImpostors.Length; i++)
        {
            var inst = _radialPlanetoidImpostors[i];
            if (inst == null || !IsInstanceValid(inst)) continue;
            var p = _radialPlanetoidField.GetEntry(i);
            float dist = System.Numerics.Vector3.Distance(playerPos, p.Center);
            inst.Visible = dist > p.EffectiveOuterRadius + 38.0f;
        }

        if (_radialFlyingMountNode != null && IsInstanceValid(_radialFlyingMountNode))
        {
            RadialFlyingMountState m;
            lock (_radialHollowLock) { m = _radialFlyingMountSnapshot; }

            _radialFlyingMountNode.Visible = m.IsSummoned;
            if (m.IsSummoned)
            {
                _radialFlyingMountNode.Position = new GVector3(m.Position.X, m.Position.Y, m.Position.Z);
                GVector3 up = new(m.Up.X, m.Up.Y, m.Up.Z);
                GVector3 fwd = new(m.Forward.X, m.Forward.Y, m.Forward.Z);
                if (up.LengthSquared() > 0.01f && fwd.LengthSquared() > 0.01f)
                {
                    GVector3 right = fwd.Cross(up).Normalized();
                    GVector3 orthoFwd = up.Cross(right).Normalized();
                    _radialFlyingMountNode.Basis = new Basis(right, up, -orthoFwd);
                }
                float flap = MathF.Sin(m.WingPhase) * 0.42f;
                if (_radialFlyingMountLeftWing != null) _radialFlyingMountLeftWing.Rotation = new GVector3(0, 0, flap);
                if (_radialFlyingMountRightWing != null) _radialFlyingMountRightWing.Rotation = new GVector3(0, 0, -flap);
            }
        }
    }

    private bool TryHandleRadialHollowEarthCommand(string verb, string[] parts)
    {
        if (!IsRadialHollowEarthActive) return false;

        if (verb is "/summon_mount" or "summon_mount")
        {
            lock (_radialInputLock) { _radialQueuedSummonMount = true; }
            _commandChat?.AddLogMessage("[color=#4fc3f7]🐉 Summoning Hollow Earth Flying Mount ahead of you! Press [F] to mount/dismount.[/color]");
            return true;
        }

        if (verb is "/mount" or "mount")
        {
            lock (_radialInputLock) { _radialQueuedToggleMount = true; }
            return true;
        }

        if (verb is "/planetoid" or "planetoid" && parts.Length > 1 && int.TryParse(parts[1], out int idx))
        {
            int clamped = Math.Clamp(idx, 0, Math.Max(0, _radialPlanetoidField.Count - 1));
            lock (_radialInputLock) { _radialPendingPlanetoidIndex = clamped; }
            _commandChat?.AddLogMessage($"[color=#69f0ae]🪐 Teleporting to Floating Planetoid #{clamped}...[/color]");
            return true;
        }

        return false;
    }

    private static ArrayMesh BuildCwUvSphereArrayMesh(float radius, int latSegs, int lonSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int lat = 0; lat < latSegs; lat++)
        {
            float t0 = MathF.PI * lat / latSegs;
            float t1 = MathF.PI * (lat + 1) / latSegs;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float p0 = 2f * MathF.PI * lon / lonSegs;
                float p1 = 2f * MathF.PI * (lon + 1) / lonSegs;
                GVector3 a = new(MathF.Sin(t0) * MathF.Cos(p0) * radius, MathF.Cos(t0) * radius, MathF.Sin(t0) * MathF.Sin(p0) * radius);
                GVector3 b = new(MathF.Sin(t1) * MathF.Cos(p0) * radius, MathF.Cos(t1) * radius, MathF.Sin(t1) * MathF.Sin(p0) * radius);
                GVector3 c = new(MathF.Sin(t1) * MathF.Cos(p1) * radius, MathF.Cos(t1) * radius, MathF.Sin(t1) * MathF.Sin(p1) * radius);
                GVector3 d = new(MathF.Sin(t0) * MathF.Cos(p1) * radius, MathF.Cos(t0) * radius, MathF.Sin(t0) * MathF.Sin(p1) * radius);
                st.SetNormal(a.Normalized()); st.AddVertex(a);
                st.SetNormal(d.Normalized()); st.AddVertex(d);
                st.SetNormal(c.Normalized()); st.AddVertex(c);
                st.SetNormal(a.Normalized()); st.AddVertex(a);
                st.SetNormal(c.Normalized()); st.AddVertex(c);
                st.SetNormal(b.Normalized()); st.AddVertex(b);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwEllipsoidArrayMesh(float rx, float ry, float rz, int latSegs, int lonSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int lat = 0; lat < latSegs; lat++)
        {
            float t0 = MathF.PI * lat / latSegs;
            float t1 = MathF.PI * (lat + 1) / latSegs;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float p0 = 2f * MathF.PI * lon / lonSegs;
                float p1 = 2f * MathF.PI * (lon + 1) / lonSegs;
                GVector3 a = new(MathF.Sin(t0) * MathF.Cos(p0) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p0) * rz);
                GVector3 b = new(MathF.Sin(t1) * MathF.Cos(p0) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p0) * rz);
                GVector3 c = new(MathF.Sin(t1) * MathF.Cos(p1) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p1) * rz);
                GVector3 d = new(MathF.Sin(t0) * MathF.Cos(p1) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p1) * rz);
                st.SetNormal(a.Normalized()); st.AddVertex(a);
                st.SetNormal(d.Normalized()); st.AddVertex(d);
                st.SetNormal(c.Normalized()); st.AddVertex(c);
                st.SetNormal(a.Normalized()); st.AddVertex(a);
                st.SetNormal(c.Normalized()); st.AddVertex(c);
                st.SetNormal(b.Normalized()); st.AddVertex(b);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwTaperedWingArrayMesh(float span, float thickness, float chord, float dirSign)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hy = thickness * 0.5f;
        GVector3 rLe = new(0f, hy, -chord * 0.5f);
        GVector3 rTe = new(0f, 0f, chord * 0.5f);
        GVector3 tTip = new(dirSign * span, hy * 0.3f, chord * 0.15f);
        GVector3 rBot = new(0f, -hy, -chord * 0.2f);
        static void Tri(SurfaceTool s, GVector3 a, GVector3 b, GVector3 c)
        {
            GVector3 n = (b - a).Cross(c - a);
            if (n.LengthSquared() < 1e-8f) return;
            n = n.Normalized();
            s.SetNormal(n); s.AddVertex(a);
            s.SetNormal(n); s.AddVertex(b);
            s.SetNormal(n); s.AddVertex(c);
        }
        if (dirSign > 0f)
        {
            Tri(st, rLe, tTip, rTe);
            Tri(st, rBot, rTe, tTip);
            Tri(st, rLe, rBot, tTip);
        }
        else
        {
            Tri(st, rLe, rTe, tTip);
            Tri(st, rBot, tTip, rTe);
            Tri(st, rLe, tTip, rBot);
        }
        return st.Commit();
    }

    // ------------------------------------------------------------------
    // Automated Proof Capture: --capture-radial-hollow-earth-proof
    // Captures floor (-Y), wall (+X), and ceiling (+Y) in TESTS/proofs/51_radial_hollow_earth/
    // ------------------------------------------------------------------

    private void ProcessRadialHollowEarthProofCapture()
    {
        const int done = 99;
        if (_cameraController == null || _radialProofStep >= done) return;

        ulong now = Time.GetTicksMsec();
        if (_radialProofWaitStartMs == 0) _radialProofWaitStartMs = now;
        if (now - _radialProofWaitStartMs > 60_000UL)
        {
            GD.PrintErr($"[RadialHollowEarthProof] Timed out at step {_radialProofStep}.");
            _radialProofStep = done;
            SafeQuitAutomatedCapture("[RadialHollowEarthProof] Timed out. Quitting.");
            return;
        }

        switch (_radialProofStep)
        {
            case -1:
                if (_commandChat != null) _commandChat.Visible = false;
                if (_alertBanner != null) { _alertBanner.Visible = false; _alertBannerTimer = 0f; }
                if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
                if (_cameraController.Mode != CameraMode.HeroFirstPerson)
                {
                    _cameraController.Mode = CameraMode.HeroFirstPerson;
                }
                if (_heroArm != null) _heroArm.Visible = true;
                _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                _radialProofSettleFrames = 0;
                _radialProofStep = 0;
                break;

            case 0: // Stage 0: Floor (-Y)
                if (++_radialProofSettleFrames < 20) return;
                VerifyAndCaptureRadialStage(
                    stageName: "floor",
                    expectedUp: GVector3.Up,
                    fileName: "radial_hollow_earth_floor.png");
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = SVector3.UnitX;
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 1;
                break;

            case 1: // Stage 1: Wall (+X)
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "wall",
                    expectedUp: GVector3.Left,
                    fileName: "radial_hollow_earth_wall.png");
                lock (_radialInputLock)
                {
                    _radialPendingHemisphereSpawn = SVector3.UnitY;
                }
                _radialProofSettleFrames = 0;
                _radialProofStep = 2;
                break;

            case 2: // Stage 2: Ceiling (+Y)
                if (++_radialProofSettleFrames == 18)
                {
                    _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
                    if (_cameraController.Camera != null) _cameraController.Camera.Fov = 92.0f;
                }
                if (_radialProofSettleFrames < 28) return;
                VerifyAndCaptureRadialStage(
                    stageName: "ceiling",
                    expectedUp: GVector3.Down,
                    fileName: "radial_hollow_earth_ceiling.png");
                GD.Print($"[RadialHollowEarthProof] SUMMARY: passed={_radialProofPassed}, failed={_radialProofFailed}");
                _radialProofStep = done;
                SafeQuitAutomatedCapture("[RadialHollowEarthProof] Automated floor/wall/ceiling capture complete. Quitting.");
                break;
        }
    }

    private void VerifyAndCaptureRadialStage(string stageName, GVector3 expectedUp, string fileName)
    {
        if (_cameraController == null || _cameraController.Camera == null) return;

        // Frame ~53 deg above tangent so foreground terrain, oriented viewmodel, and central Dragon Sun all frame cleanly
        _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.92f);
        _cameraController.Camera.Fov = 92.0f;

        RadialHollowSnapshotState snap;
        bool inwardClear2Blocks = true;
        lock (_radialHollowLock)
        {
            snap = _radialHollowSnapshot;
            if (_radialHollowLoop != null)
            {
                SVector3 feet = snap.PlayerBody.Position;
                SVector3 up = snap.PlayerBody.Up;
                for (int k = 1; k <= 4; k++)
                {
                    SVector3 probe = feet + (up * (k * 0.5f));
                    int wx = (int)MathF.Floor(probe.X);
                    int wy = (int)MathF.Floor(probe.Y);
                    int wz = (int)MathF.Floor(probe.Z);
                    if (_radialHollowLoop.World.GetVoxel(wx, wy, wz).IsSolid)
                    {
                        inwardClear2Blocks = false;
                    }
                }
            }
        }

        GVector3 camUp = _cameraController.RadialUp;
        float upAlignment = camUp.Dot(expectedUp.Normalized());
        float basisDet = _cameraController.Camera.GlobalBasis.Determinant();
        bool viewmodelAligned = _heroArm != null && _heroArm.Visible &&
            _heroArm.GlobalBasis.Determinant() > 0.5f;

        bool pass = snap.PlayerBody.IsGrounded &&
                    inwardClear2Blocks &&
                    upAlignment > 0.90f &&
                    basisDet > 0.90f &&
                    viewmodelAligned;

        if (pass) _radialProofPassed++; else _radialProofFailed++;

        GD.Print($"[RadialHollowEarthProof] {(pass ? "PASS" : "FAIL")} {stageName}: " +
                 $"pos=({snap.PlayerBody.Position.X:F2},{snap.PlayerBody.Position.Y:F2},{snap.PlayerBody.Position.Z:F2}), " +
                 $"up=({camUp.X:F2},{camUp.Y:F2},{camUp.Z:F2}), upAlign={upAlignment:F3}, grounded={snap.PlayerBody.IsGrounded}, " +
                 $"inward2mClear={inwardClear2Blocks}, camDet={basisDet:F3}, viewmodelOk={viewmodelAligned}, sunDot={snap.PlayerSun.SunDot:F2}");

        SaveRadialHollowEarthProofScreenshot(fileName);
    }

    private void SaveRadialHollowEarthProofScreenshot(string fileName)
    {
        try
        {
            var img = GetViewport()?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("51_radial_hollow_earth");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            if (img.SavePng(targetFile) == Error.Ok)
            {
                GD.Print($"[RadialHollowEarthProof] Saved screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[RadialHollowEarthProof] Screenshot error: {ex.Message}");
        }
    }
}
