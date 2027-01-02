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
    private readonly MeshInstance3D?[] _radialPlanetoidImpostors = new MeshInstance3D?[FloatingPlanetoidField.MaxPlanetoids];
    private MultiMesh? _radialFloatingMonolithRockMultiMesh;
    private MultiMeshInstance3D? _radialFloatingMonolithRockInst;
    private MultiMesh? _radialFloatingMonolithMossMultiMesh;
    private MultiMeshInstance3D? _radialFloatingMonolithMossInst;
    private MultiMesh? _radialMonolithVineMultiMesh;
    private MultiMeshInstance3D? _radialMonolithVineInst;
    private MultiMesh? _radialSporeMoteMultiMesh;
    private MultiMeshInstance3D? _radialSporeMoteInst;
    private readonly GVector3[] _radialSporeMotePositions = new GVector3[320];
    private readonly GColor[] _radialSporeMoteColors = new GColor[320];
    private int _radialSporeMoteCount;
    private MultiMesh? _radialCloudStrataMultiMesh;
    private MultiMeshInstance3D? _radialCloudStrataInst;
    private MeshInstance3D? _radialDragonSunHeatWaveMesh;
    private ShaderMaterial? _radialDragonSunHeatWaveMat;
    private ShaderMaterial? _radialBossCrystalMat;

    // Sprint 4 & 5: Sky-Manta herds, Planetoid Waterfalls, Mana Sea Breaches, Hydro-Puzzles & Crystal Boss Arena
    private readonly RadialSkyMantaState[] _radialSkyMantaSnap = new RadialSkyMantaState[HollowEarthSimulationLoop.MaxSkyMantas];
    private readonly RadialPlanetoidWaterfallEmitter[] _radialPlanetoidWfSnap = new RadialPlanetoidWaterfallEmitter[RadialFluidSimulator.MaxWaterfallEmitters];
    private readonly OuterManaSeaBreachState[] _radialBreachSnap = new OuterManaSeaBreachState[RadialFluidSimulator.MaxManaSeaBreaches];
    private readonly AbyssalHydroPuzzleNode[] _radialHydroPuzzleSnap = new AbyssalHydroPuzzleNode[RadialFluidSimulator.MaxHydroPuzzles];
    private readonly RadialCrystalBossNode[] _radialBossNodesSnap = new RadialCrystalBossNode[HollowEarthSimulationLoop.MaxCrystalBossWeakpoints];
    private RadialCrystalBossState _radialBossSnap;
    private RadialCrystalBossShockwave _radialBossShockwaveSnap;
    private int _radialSkyMantaSnapCount, _radialPlanetoidWfSnapCount, _radialBreachSnapCount, _radialHydroPuzzleSnapCount;
    private ulong _radialSprint4And5SyncedTick;
    private bool _radialSprint4And5HasSynced;
    private ulong _lastMantaHash, _lastWfHash, _lastBreachHash, _lastPuzzleHash, _lastBossCrystalHash, _lastBossCoreHash, _lastShockwaveHash;

    private MultiMesh? _radialSkyMantaMultiMesh;
    private MultiMeshInstance3D? _radialSkyMantaInst;
    private MultiMesh? _radialPlanetoidWfMultiMesh;
    private MultiMeshInstance3D? _radialPlanetoidWfInst;
    private MultiMesh? _radialManaBreachJetMultiMesh;
    private MultiMeshInstance3D? _radialManaBreachJetInst;
    private MultiMesh? _radialSluiceGateMultiMesh;
    private MultiMeshInstance3D? _radialSluiceGateInst;
    private MultiMesh? _radialHydroPlateMultiMesh;
    private MultiMeshInstance3D? _radialHydroPlateInst;
    private MultiMesh? _radialBossCrystalMultiMesh;
    private MultiMeshInstance3D? _radialBossCrystalInst;
    private MeshInstance3D? _radialBossCoreInst;
    private MeshInstance3D? _radialBossShockwaveInst;

    // Planetoid Shadows, Rim Mist, Volumetric God Rays, Shade-Snow, Avalanches, Glacial Ice & Frozen Rivers
    private MeshInstance3D? _radialPlanetoidShadowMeshInst;
    private MeshInstance3D? _radialPlanetoidShadeSnowMeshInst;
    private MeshInstance3D? _radialPlanetoidGlacialIceMeshInst;
    private MeshInstance3D? _radialPlanetoidFrozenRiverMeshInst;
    private ShaderMaterial? _radialPlanetoidShadowMat;
    private ShaderMaterial? _radialPlanetoidShadeSnowMat;
    private ShaderMaterial? _radialPlanetoidGlacialIceMat;
    private ShaderMaterial? _radialPlanetoidFrozenRiverMat;
    private MultiMesh? _radialPlanetoidRimMistMultiMesh;
    private MultiMeshInstance3D? _radialPlanetoidRimMistInst;
    private ShaderMaterial? _radialPlanetoidRimMistMat;
    private MultiMesh? _radialPlanetoidGodRayMultiMesh;
    private MultiMeshInstance3D? _radialPlanetoidGodRayInst;
    private ShaderMaterial? _radialPlanetoidGodRayMat;
    private MultiMesh? _radialAvalancheRibbonMultiMesh;
    private MultiMeshInstance3D? _radialAvalancheRibbonInst;
    private ShaderMaterial? _radialAvalancheRibbonMat;
    private MultiMesh? _radialAvalanchePowderMultiMesh;
    private MultiMeshInstance3D? _radialAvalanchePowderInst;
    private ShaderMaterial? _radialAvalanchePowderMat;
    private int _radialPlanetoidShadowCryoBuiltCount = -1;

    private void EnsureRadialPlanetoidsAndMountNodes()
    {
        if (_radialHollowRoot == null) return;

        ArrayMesh? planetoidWorldMesh = null;
        ShaderMaterial? planetoidWorldMat = null;
        GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);

        for (int i = 0; i < _radialPlanetoidField.Count && i < _radialPlanetoidImpostors.Length; i++)
        {
            if (_radialPlanetoidImpostors[i] != null && IsInstanceValid(_radialPlanetoidImpostors[i])) continue;
            var p = _radialPlanetoidField.GetEntry(i);
            planetoidWorldMesh ??= BuildSculptedPlanetoidMesh();
            planetoidWorldMat ??= CreatePlanetoidAtmosphereRockMaterial();

            GVector3 pCenter = new(p.Center.X, p.Center.Y, p.Center.Z);
            GVector3 toCenter = sphereCenter - pCenter;
            GVector3 up = toCenter.LengthSquared() > 1e-4f ? toCenter.Normalized() : GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, i * 1.57f + 0.45f);

            float r = p.EffectiveOuterRadius;
            var inst = new MeshInstance3D
            {
                Name = $"FloatingPlanetoidImpostor_{i}",
                Transform = new Transform3D(orient.ScaledLocal(new GVector3(r, r, r)), pCenter),
                Mesh = planetoidWorldMesh,
                MaterialOverride = planetoidWorldMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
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
        EnsureRadialSprint4And5VisualNodes();
        EnsureRadialPlanetoidShadowAndCryoNodes();
    }

    private const int RadialFloatingMonolithCount = 64;
    private const int RadialVinesPerMonolith = 9;

    private static GVector3 NudgeRadialDirClearOfProofAxes(GVector3 dir, float innerR)
    {
        float maxChord = MathF.Min(0.65f, 220.0f / MathF.Max(1.0f, innerR));
        float maxChordSq = maxChord * maxChord, targetChord = maxChord * 1.05f;
        float cosTheta = 1.0f - 0.5f * targetChord * targetChord;
        float sinTheta = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosTheta * cosTheta));
        ReadOnlySpan<GVector3> axes = stackalloc GVector3[] { GVector3.Down, GVector3.Right, GVector3.Up };
        for (int a = 0; a < axes.Length; a++)
        {
            GVector3 axis = axes[a];
            if (dir.DistanceSquaredTo(axis) >= maxChordSq) continue;
            GVector3 tangent = dir - axis * dir.Dot(axis);
            tangent = tangent.LengthSquared() < 1e-6f
                ? (MathF.Abs(axis.Z) < 0.9f ? GVector3.Back : GVector3.Right).Cross(axis).Normalized()
                : tangent.Normalized();
            return (axis * cosTheta + tangent * sinTheta).Normalized();
        }
        return dir;
    }

    private static void EvaluateFloatingMonolithPlacement(in HollowSphereConfig config, int index, ref ulong mSeed,
        out GVector3 dir, out float orbitDist, out float width, out float height, out float yawOrEdge)
    {
        const float goldenAngle = 2.39996323f;
        mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
        float t = (index + 0.5f) / RadialFloatingMonolithCount;
        float y = 1.0f - (2.0f * t);
        float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
        float phi = index * goldenAngle + ((mSeed & 0xFFUL) * 0.02f);
        dir = NudgeRadialDirClearOfProofAxes(
            new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized(),
            config.InnerRadius);

        float distFrac = (mSeed & 0xFFFFUL) / 65535.0f;
        float widthFrac = ((mSeed >> 16) & 0xFFFFUL) / 65535.0f;
        float heightFrac = ((mSeed >> 32) & 0xFFFFUL) / 65535.0f;
        yawOrEdge = (((mSeed >> 48) & 0xFFFFUL) / 65535.0f) * MathF.Tau;

        if (config.InnerRadius >= 1500.0f)
        {
            float minOrbit = MathF.Max(1450.0f, config.InnerRadius * 0.34f);
            float maxOrbit = MathF.Max(minOrbit + 200.0f, config.InnerRadius * 0.88f);
            orbitDist = minOrbit + distFrac * (maxOrbit - minOrbit);
            float scale3x = Math.Clamp(MathF.Sqrt(config.InnerRadius / 5000.0f), 0.75f, 1.5f);
            width = (75.0f + widthFrac * 145.0f) * scale3x;
            height = Math.Clamp(width * (1.85f + heightFrac * 1.30f), 140.0f * scale3x, 480.0f * scale3x);
        }
        else
        {
            orbitDist = 135.0f + distFrac * 205.0f;
            width = 6.5f + widthFrac * 14.0f;
            height = width * (1.75f + heightFrac * 1.15f);
        }
    }

    private void EnsureRadialDragonSunNodes()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;

        SVector3 c = _radialHollowConfig.SphereCenter;
        float sunCoreRadius;
        float sunHaloRadius;
        if (_radialHollowConfig.InnerRadius >= 1500.0f)
        {
            float refRadius = _radialHollowLoop?.DragonSun.Config.ReferenceRadius ?? 1000.0f;
            sunCoreRadius = Math.Clamp(refRadius, 120.0f, _radialHollowConfig.InnerRadius * 0.35f);
            sunHaloRadius = sunCoreRadius * 3.8f;
        }
        else
        {
            float sunMeshScale = _radialHollowConfig.InnerRadius > 160.0f
                ? Math.Clamp(_radialHollowConfig.InnerRadius / 56.0f, 1.0f, 48.0f)
                : 1.0f;
            sunCoreRadius = 1.65f * sunMeshScale;
            sunHaloRadius = sunCoreRadius * 3.8f;
        }

        if (_radialDragonSunCoreMesh == null || !IsInstanceValid(_radialDragonSunCoreMesh))
        {
            _radialDragonSunCoreMesh = new MeshInstance3D { Name = "RadialDragonSunCore", Position = new GVector3(c.X, c.Y, c.Z), Mesh = BuildProceduralDragonEggCwMesh(sunCoreRadius, sunCoreRadius, 36, 24), MaterialOverride = CreateRadialDragonSunCoreShaderMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _radialHollowRoot.AddChild(_radialDragonSunCoreMesh);
        }

        if (_radialDragonSunCoronaMesh == null || !IsInstanceValid(_radialDragonSunCoronaMesh))
        {
            _radialDragonSunCoronaMesh = new MeshInstance3D { Name = "RadialDragonSunCorona", Position = new GVector3(c.X, c.Y, c.Z), Mesh = BuildCwSoftSporeSphereMesh(sunHaloRadius, latSegs: 24, lonSegs: 48), MaterialOverride = CreateRadialDragonSunCoronaShaderMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _radialHollowRoot.AddChild(_radialDragonSunCoronaMesh);
        }

        if (_radialDragonSunHeatWaveMesh == null || !IsInstanceValid(_radialDragonSunHeatWaveMesh))
        {
            float fadeStart = MathF.Max(1200.0f, _radialHollowConfig.InnerRadius * 1.4f);
            float fadeEnd = MathF.Max(2600.0f, _radialHollowConfig.InnerRadius * 2.6f);
            _radialDragonSunHeatWaveMat = CreateRadialHeatWaveShaderMaterial(fadeStart, fadeEnd, 1.15f, 0.006f, 1.35f);
            _radialDragonSunHeatWaveMesh = new MeshInstance3D { Name = "RadialDragonSunHeatWave", Position = new GVector3(c.X, c.Y, c.Z), Mesh = BuildCwSoftSporeSphereMesh(sunCoreRadius * 1.48f, latSegs: 24, lonSegs: 48), MaterialOverride = _radialDragonSunHeatWaveMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _radialHollowRoot.AddChild(_radialDragonSunHeatWaveMesh);
        }
    }

    private void EnsureRadialFloatingMonolithsAndSpores()
    {
        if (_radialHollowRoot == null || _radialHollowConfig.InnerRadius < 100.0f) return;
        if (_radialFloatingMonolithRockInst != null && IsInstanceValid(_radialFloatingMonolithRockInst)) return;

        const int monolithCount = RadialFloatingMonolithCount;
        const int vinesPerMonolith = RadialVinesPerMonolith;
        ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);

        var rockMat = CreateCraggyRockMaterial(cyanEmeraldOnly: false, emissionEnergy: 0.65f);
        _radialFloatingMonolithRockMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = monolithCount, VisibleInstanceCount = monolithCount, Mesh = BuildCraggyMonolithMesh() };
        _radialFloatingMonolithRockInst = new MultiMeshInstance3D { Name = "RadialFloatingMonolithRocks", Multimesh = _radialFloatingMonolithRockMultiMesh, MaterialOverride = rockMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        _radialHollowRoot.AddChild(_radialFloatingMonolithRockInst);

        var mossMat = CreateCraggyMossMaterial();
        _radialFloatingMonolithMossMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = monolithCount, VisibleInstanceCount = monolithCount, Mesh = BuildCraggyMossCrownMesh() };
        _radialFloatingMonolithMossInst = new MultiMeshInstance3D { Name = "RadialFloatingMonolithMoss", Multimesh = _radialFloatingMonolithMossMultiMesh, MaterialOverride = mossMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        _radialHollowRoot.AddChild(_radialFloatingMonolithMossInst);

        var vineMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    void vertex() {
                        vec3 anchor = MODEL_MATRIX[3].xyz;
                        float phase = dot(anchor, vec3(0.37, 0.53, 0.71));
                        float gust = 0.55 + 0.45 * sin(TIME * 0.42 + dot(anchor, vec3(0.09, 0.13, 0.11)));
                        float weight = pow(UV.y, 1.35);
                        float sx = (sin(TIME * 1.25 + phase + UV.y * 3.4) * 0.065 + sin(TIME * 2.75 + phase * 1.618 + UV.y * 6.8) * 0.028 + sin(TIME * 5.40 + phase * 2.31 + UV.y * 11.5) * 0.011) * gust * weight;
                        float sz = (cos(TIME * 1.05 + phase * 1.3 + UV.y * 3.1) * 0.052 + cos(TIME * 2.45 + phase * 1.9 + UV.y * 6.1) * 0.022 + cos(TIME * 4.95 + phase * 2.7 + UV.y * 10.2) * 0.009) * gust * weight;
                        VERTEX.x += sx;
                        VERTEX.z += sz;
                        VERTEX.y += (abs(sx) + abs(sz)) * 0.14;
                    }
                    void fragment() {
                        float node = UV.x, tip = smoothstep(0.35, 1.0, UV.y);
                        vec3 barkTint = COLOR.rgb * vec3(0.76, 0.70, 0.58);
                        vec3 leafTint = COLOR.rgb * vec3(0.96, 1.18, 0.88);
                        ALBEDO = mix(barkTint, leafTint, clamp(node * 0.85 + tip * 0.25, 0.0, 1.0));
                        EMISSION = ALBEDO * (0.015 + 0.045 * node * tip);
                        ROUGHNESS = mix(0.92, 0.62, node);
                        SPECULAR = mix(0.08, 0.22, node);
                    }
                    """
            }
        };
        _radialMonolithVineMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = monolithCount * vinesPerMonolith, VisibleInstanceCount = monolithCount * vinesPerMonolith, Mesh = BuildCwRootVineMesh() };
        _radialMonolithVineInst = new MultiMeshInstance3D { Name = "RadialFloatingMonolithRootVines", Multimesh = _radialMonolithVineMultiMesh, MaterialOverride = vineMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        _radialHollowRoot.AddChild(_radialMonolithVineInst);

        GVector3 center = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        int vineIdx = 0;
        for (int i = 0; i < monolithCount; i++)
        {
            EvaluateFloatingMonolithPlacement(in _radialHollowConfig, i, ref mSeed,
                out GVector3 dir, out float orbitDist, out float width, out float height, out float yawJitter);

            GVector3 up = -dir;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis orient = new Basis(right, up, fwd).Rotated(up, yawJitter);

            GVector3 pos = center + dir * orbitDist;
            _radialFloatingMonolithRockMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width, height, width)), pos - up * (height * 0.5f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width * 1.12f, width * 0.42f, width * 1.12f)), pos + up * (height * 0.44f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceColor(i, (i & 1) == 0 ? new GColor(0.32f, 0.68f, 0.42f) : new GColor(0.26f, 0.60f, 0.46f));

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
                float hueVar = (((mSeed >> 40) & 0xFFUL) / 255.0f) * 0.14f - 0.07f;
                GColor baseTint = (v % 3) == 0 ? new GColor(0.84f, 0.90f, 0.72f) : ((v % 3) == 1 ? new GColor(0.94f, 0.98f, 0.84f) : new GColor(0.74f, 0.78f, 0.62f));
                _radialMonolithVineMultiMesh.SetInstanceColor(vineIdx, new GColor(Math.Clamp(baseTint.R + hueVar, 0.5f, 1f), Math.Clamp(baseTint.G + hueVar * 0.6f, 0.5f, 1f), Math.Clamp(baseTint.B - hueVar * 0.5f, 0.45f, 1f)));
                vineIdx++;
            }
        }

        EnsureRadialSporeMotes(center, mSeed);
        EnsureRadialCloudStrata();
    }

    private void EnsureRadialSporeMotes(GVector3 center, ulong mSeed)
    {
        if (_radialHollowRoot == null) return;
        const int sporeCount = 320;
        const float goldenAngle = 2.39996323f;
        var sporeMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_add, depth_draw_never, cull_back, unshaded;
                    void fragment() {
                        float rim = pow(clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0), 2.5);
                        float pulse = 0.76 + 0.24 * sin(TIME * 2.2 + UV.x * 12.0 + UV.y * 7.0);
                        float camDist = length(VERTEX);
                        float camFade = smoothstep(6.0, 12.0, camDist);
                        ALBEDO = COLOR.rgb * rim * 0.90 * pulse * camFade;
                        ALPHA = rim * camFade * 0.25;
                    }
                    """
            }
        };
        _radialSporeMoteMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = sporeCount, VisibleInstanceCount = sporeCount, Mesh = BuildCwSoftSporeSphereMesh(radius: 0.09f, latSegs: 6, lonSegs: 10) };
        _radialSporeMoteInst = new MultiMeshInstance3D { Name = "RadialBioluminescentSporeMotes", Multimesh = _radialSporeMoteMultiMesh, MaterialOverride = sporeMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialSporeMoteInst);

        float maxSporeDist = MathF.Max(80.0f, _radialHollowConfig.InnerRadius - 14.0f);
        float minSporeDist = _radialHollowConfig.InnerRadius >= 1500.0f ? MathF.Max(1350.0f, _radialHollowConfig.InnerRadius - 220.0f) : 42.0f;
        float shellBandStart = MathF.Max(minSporeDist, _radialHollowConfig.InnerRadius - 90.0f);
        for (int i = 0; i < sporeCount; i++)
        {
            mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
            float t = (i + 0.5f) / sporeCount, y = 1.0f - (2.0f * t), radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle + ((mSeed & 0xFFUL) * 0.015f);
            GVector3 dir = new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized();
            float distFrac = ((mSeed >> 8) & 0xFFFFUL) / 65535.0f;
            float dist = (i % 3 == 0) ? shellBandStart + distFrac * (maxSporeDist - shellBandStart) : minSporeDist + distFrac * (maxSporeDist - minSporeDist);
            float s = 0.55f + (((mSeed >> 24) & 0xFFFFUL) / 65535.0f) * 0.45f;
            GVector3 sporePos = center + dir * dist;
            GColor sporeCol = (i % 3) switch { 0 => new GColor(0.24f, 1.0f, 0.90f), 1 => new GColor(0.72f, 0.44f, 1.0f), _ => new GColor(0.34f, 1.0f, 0.56f) };
            _radialSporeMoteMultiMesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new GVector3(s, s, s)), sporePos));
            _radialSporeMoteMultiMesh.SetInstanceColor(i, sporeCol);
            _radialSporeMotePositions[i] = sporePos;
            _radialSporeMoteColors[i] = sporeCol;
        }
        _radialSporeMoteCount = sporeCount;
    }

    private void EnsureRadialCloudStrata()
    {
        if (_radialHollowRoot == null || _radialHollowConfig.InnerRadius < 100.0f) return;
        if (_radialCloudStrataInst != null && IsInstanceValid(_radialCloudStrataInst)) return;

        const int cloudCount = 144;
        const int maxCandidates = 720;
        ulong cSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_cloud_strata"u8);
        _radialCloudStrataMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = cloudCount, VisibleInstanceCount = cloudCount, Mesh = BuildCwEllipsoidUvMesh(1.0f, 0.28f, 1.0f, latSegs: 12, lonSegs: 28, radialUv: true) };
        _radialCloudStrataInst = new MultiMeshInstance3D { Name = "RadialAtmosphericCloudStrata", Multimesh = _radialCloudStrataMultiMesh, MaterialOverride = CreateRadialCloudStrataShaderMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialCloudStrataInst);

        const float goldenAngle = 2.39996323f;
        GVector3 center = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        bool fullScale = _radialHollowConfig.InnerRadius >= 1500.0f;
        float cloudRadiusMul = fullScale ? Math.Clamp(_radialHollowConfig.InnerRadius / 2400.0f, 1.0f, 2.8f) : 1.0f;
        float probeSpanMeters = fullScale ? 85.0f : 18.0f;
        float tanStep = probeSpanMeters / MathF.Max(60.0f, _radialHollowConfig.InnerRadius);

        int placed = 0;
        for (int pass = 0; pass < 2 && placed < cloudCount; pass++)
        {
            for (int c = 0; c < maxCandidates && placed < cloudCount; c++)
            {
                cSeed = HollowEarthSeedMirror.SplitMix64(cSeed);
                float t = (c + 0.5f) / maxCandidates, y = 1.0f - (2.0f * t), radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
                float phi = c * goldenAngle + ((cSeed & 0xFFUL) * 0.025f) + pass * 0.37f;
                GVector3 dir = NudgeRadialDirClearOfProofAxes(new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized(), _radialHollowConfig.InnerRadius);

                GVector3 up = -dir, refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 right = refFwd.Cross(up).Normalized(), fwd = right.Cross(up).Normalized();
                SVector3 sCenter = new(dir.X, dir.Y, dir.Z), sRight = new(right.X, right.Y, right.Z), sFwd = new(fwd.X, fwd.Y, fwd.Z);

                float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, sCenter);
                float rPosX = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, SVector3.Normalize(sCenter + sRight * tanStep));
                float rNegX = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, SVector3.Normalize(sCenter - sRight * tanStep));
                float rPosZ = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, SVector3.Normalize(sCenter + sFwd * tanStep));
                float rNegZ = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, SVector3.Normalize(sCenter - sFwd * tanStep));

                // Larger radius = deeper outward valley; smaller radius = mountain peak poking inward toward center
                float minPeakR = MathF.Min(MathF.Min(rPosX, rNegX), MathF.Min(rPosZ, rNegZ));
                float avgNeighborR = (rPosX + rNegX + rPosZ + rNegZ) * 0.25f;
                bool isValley = localR >= avgNeighborR - 3.5f && (avgNeighborR - minPeakR) > (fullScale ? 10.0f : 2.5f);
                if (pass == 0 && !isValley) continue;

                // Orient cloud ribbon along the winding valley axis (perpendicular to local elevation gradient)
                float gradX = rPosX - rNegX;
                float gradZ = rPosZ - rNegZ;
                GVector3 valleyFlow = (right * (-gradZ) + fwd * gradX);
                if (valleyFlow.LengthSquared() < 1e-5f) valleyFlow = fwd;
                valleyFlow = (valleyFlow - up * valleyFlow.Dot(up)).Normalized();
                GVector3 valleyCross = valleyFlow.Cross(up).Normalized();

                int band = placed % 3;
                float valleyHover = fullScale ? (16.0f + band * 14.0f + (((cSeed >> 8) & 0xFFFFUL) / 65535.0f) * 10.0f) : (5.0f + band * 4.5f);
                float orbitDist = MathF.Max(20.0f, localR - valleyHover);
                // Keep cloud band below nearby mountain peaks so peaks poke visibly through the valley cloud sea
                if (minPeakR < orbitDist - 4.0f) orbitDist = MathF.Min(orbitDist, localR - (fullScale ? 12.0f : 4.0f));

                float width = (18.0f + (((cSeed >> 24) & 0xFFFFUL) / 65535.0f) * 16.0f) * cloudRadiusMul;
                float length = width * (1.45f + (((cSeed >> 40) & 0xFFFFUL) / 65535.0f) * 0.65f);
                float thickness = width * 0.85f;
                Basis orient = new Basis(valleyCross, up, valleyFlow).ScaledLocal(new GVector3(width, thickness, length));
                _radialCloudStrataMultiMesh.SetInstanceTransform(placed, new Transform3D(orient, center + dir * orbitDist));
                _radialCloudStrataMultiMesh.SetInstanceColor(placed, band switch { 0 => new GColor(0.84f, 0.90f, 0.92f), 1 => new GColor(0.76f, 0.88f, 0.94f), _ => new GColor(0.70f, 0.86f, 0.94f) });
                placed++;
            }
        }
        _radialCloudStrataMultiMesh.VisibleInstanceCount = placed;
    }

    private static ShaderMaterial CreateCraggyMossMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back;
                void fragment() {
                    ALBEDO = COLOR.rgb * 0.74;
                    EMISSION = COLOR.rgb * 0.015;
                    ROUGHNESS = 0.86;
                    SPECULAR = 0.12;
                }
                """
        }
    };

    private static ArrayMesh BuildSculptedPlanetoidMesh()
    {
        const int latSegs = 16;
        const int lonSegs = 28;
        var pts = new GVector3[latSegs + 1, lonSegs];
        var cols = new GColor[latSegs + 1, lonSegs];
        var uvs = new global::Godot.Vector2[latSegs + 1, lonSegs];
        for (int lat = 0; lat <= latSegs; lat++)
        {
            float theta = MathF.PI * lat / latSegs;
            float sinT = MathF.Sin(theta), cosT = MathF.Cos(theta);
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float phi = 2.0f * MathF.PI * lon / lonSegs;
                GVector3 u = new(sinT * MathF.Cos(phi), cosT, sinT * MathF.Sin(phi));
                float n = CraggyFbm3D(u * 2.35f + new GVector3(1.7f, 3.1f, 2.3f));
                float terrace = MathF.Floor((n + 0.6f) * 3.5f) / 3.5f - 0.6f;
                float elev = n * 0.62f + terrace * 0.38f;
                float r = 1.0f + Math.Clamp(elev * 0.14f, -0.10f, 0.14f);
                pts[lat, lon] = u * r;
                float vein = MathF.Pow(Math.Clamp(1.0f - MathF.Abs(CraggyNoise3D(u * 4.4f)), 0f, 1f), 5.0f);
                GColor sea = new(0.08f, 0.24f, 0.34f), rock = new(0.24f, 0.26f, 0.30f), jungle = new(0.08f, 0.36f, 0.22f);
                GColor baseCol = elev < -0.12f ? sea : (elev < 0.14f ? jungle : rock);
                cols[lat, lon] = baseCol.Lerp(new GColor(0.18f, 0.88f, 0.94f), vein * 0.65f);
                uvs[lat, lon] = new global::Godot.Vector2(Math.Clamp(vein, 0f, 1f), (float)lat / latSegs);
            }
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int lat = 0; lat < latSegs; lat++)
        {
            for (int lon = 0; lon < lonSegs; lon++)
            {
                int lonNext = (lon + 1) % lonSegs;
                GVector3 a = pts[lat, lon], b = pts[lat + 1, lon], c = pts[lat + 1, lonNext], d = pts[lat, lonNext];
                if (lat > 0) EmitFacetedTriCw(st, a, d, c, cols[lat, lon], cols[lat, lonNext], cols[lat + 1, lonNext], uvs[lat, lon], uvs[lat, lonNext], uvs[lat + 1, lonNext], ((a + d + c) / 3.0f).Normalized());
                if (lat < latSegs - 1) EmitFacetedTriCw(st, a, c, b, cols[lat, lon], cols[lat + 1, lonNext], cols[lat + 1, lon], uvs[lat, lon], uvs[lat + 1, lonNext], uvs[lat + 1, lon], ((a + c + b) / 3.0f).Normalized());
            }
        }
        return st.Commit();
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
                float veinIntensity = Math.Clamp((veinRaw - 0.24f) * 1.65f, 0.0f, 1.0f);
                float hueMix = CraggyNoise3D(probe * 1.7f + new GVector3(9.0f, 2.0f, 4.0f)) * 0.5f + 0.5f;

                float rockVal = 0.14f + 0.06f * (n1 * 0.5f + 0.5f) + 0.04f * t;
                GColor basalt = new(rockVal * 0.92f, rockVal * 0.95f, rockVal * 1.08f);
                GColor veinCol = new GColor(0.14f, 0.92f, 1.0f).Lerp(new GColor(0.70f, 0.28f, 1.0f), Math.Clamp(hueMix, 0.0f, 1.0f));

                cols[r, s] = basalt.Lerp(veinCol, veinIntensity * 0.72f);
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
        GColor tipCol = new(0.14f, 0.15f, 0.18f);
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
        GColor topCol = new(0.18f, 0.20f, 0.24f);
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
                    GColor deepMoss = new(0.03f, 0.16f, 0.08f);
                    GColor lushMoss = new(0.06f, 0.30f, 0.14f);
                    GColor sunlitFern = new(0.10f, 0.42f, 0.20f);
                    GColor baseCol = heightFactor < 0.5f
                        ? deepMoss.Lerp(lushMoss, heightFactor * 2.0f)
                        : lushMoss.Lerp(sunlitFern, (heightFactor - 0.5f) * 2.0f);
                    cols[lat, lon] = baseCol.Lerp(new GColor(0.08f, 0.44f, 0.30f), glowSpec * 0.30f);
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
        const int segs = 8, sides = 5;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var ringVerts = new GVector3[segs + 1, sides];
        var ringCols = new GColor[segs + 1];
        var ringUvs = new global::Godot.Vector2[segs + 1];

        GColor rootBark = new(0.16f, 0.15f, 0.10f), midMoss = new(0.13f, 0.28f, 0.13f), leafNode = new(0.20f, 0.44f, 0.18f), rootTip = new(0.24f, 0.48f, 0.26f);

        for (int i = 0; i <= segs; i++)
        {
            float t = (float)i / segs;
            float nodePulse = MathF.Pow(MathF.Max(0.0f, MathF.Sin(t * MathF.PI * 4.0f)), 2.0f);
            float baseR = 0.30f * MathF.Pow(1.0f - t, 0.68f) + 0.032f;
            float cx = MathF.Sin(t * 4.2f) * 0.065f;
            float cz = MathF.Cos(t * 3.6f) * 0.055f - 0.055f;
            float cy = -t;

            GColor stemCol = t < 0.45f ? rootBark.Lerp(midMoss, t / 0.45f) : midMoss.Lerp(rootTip, (t - 0.45f) / 0.55f);
            ringCols[i] = stemCol.Lerp(leafNode, nodePulse * 0.72f);
            ringUvs[i] = new global::Godot.Vector2(nodePulse, t);
            for (int s = 0; s < sides; s++)
            {
                float a = (2.0f * MathF.PI * s) / sides + t * 0.85f;
                float r = baseR * (1.0f + nodePulse * (((s & 1) == 0) ? 0.58f : 0.16f));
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
                GVector3 a = ringVerts[i, s], b = ringVerts[i, sNext], c = ringVerts[i + 1, sNext], d = ringVerts[i + 1, s];
                GVector3 out1 = ((a + b + c) / 3.0f) - spine; out1.Y = 0f;
                EmitFacetedTriCw(st, a, b, c, ringCols[i], ringCols[i], ringCols[i + 1], ringUvs[i], ringUvs[i], ringUvs[i + 1], out1.Normalized());
                GVector3 out2 = ((a + c + d) / 3.0f) - spine; out2.Y = 0f;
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

    private static void EmitFacetedTriCw(SurfaceTool st, GVector3 a, GVector3 b, GVector3 c, GColor ca, GColor cb, GColor cc,
        global::Godot.Vector2 uva, global::Godot.Vector2 uvb, global::Godot.Vector2 uvc, GVector3 outwardRef)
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
            lock (_radialSnapshotLock) { m = _radialFlyingMountSnapshot; }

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

        float sunSimTime = _radialHollowSnapshot.LastTick * Chimera.Core.Common.SimulationConstants.FixedMicroDeltaTime;
        _radialDragonSunHeatWaveMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        _radialBossCrystalMat?.SetShaderParameter(UniformSimTime, sunSimTime);
        UpdateRadialPlanetoidShadowAndCryoVisuals(sunSimTime);
        UpdateRadialSprint4And5Visuals();
    }

    private void EnsureRadialPlanetoidShadowAndCryoNodes()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        int pCount = _radialPlanetoidField.Count;
        if (_radialPlanetoidShadowCryoBuiltCount == pCount &&
            _radialPlanetoidRimMistInst != null && IsInstanceValid(_radialPlanetoidRimMistInst))
        {
            return;
        }
        _radialPlanetoidShadowCryoBuiltCount = pCount;
        _radialSwampErdtreeDirty = true;

        GVector3 sc = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        _radialPlanetoidShadowMat ??= CreatePlanetoidShadowVeilShaderMaterial();
        _radialPlanetoidShadeSnowMat ??= CreatePlanetoidShadeSnowShaderMaterial(sc);
        _radialPlanetoidGlacialIceMat ??= CreatePlanetoidGlacialIceShaderMaterial(sc);
        _radialPlanetoidFrozenRiverMat ??= CreatePlanetoidFrozenRiverShaderMaterial(sc);
        _radialPlanetoidRimMistMat ??= CreatePlanetoidRimMistShaderMaterial();
        _radialPlanetoidGodRayMat ??= CreatePlanetoidGodRayShaderMaterial();
        _radialAvalancheRibbonMat ??= CreateAvalancheRibbonShaderMaterial();
        _radialAvalanchePowderMat ??= CreateAvalanchePowderShaderMaterial();

        static (MultiMesh, MultiMeshInstance3D) EnsureMm(Node3D root, MultiMesh? mm, MultiMeshInstance3D? inst, string name, int cap, ArrayMesh mesh, ShaderMaterial mat)
        {
            if (mm != null && inst != null && IsInstanceValid(inst)) return (mm, inst);
            mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = cap, VisibleInstanceCount = 0, Mesh = mesh };
            inst = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            root.AddChild(inst);
            return (mm, inst);
        }

        (_radialPlanetoidRimMistMultiMesh, _radialPlanetoidRimMistInst) = EnsureMm(_radialHollowRoot, _radialPlanetoidRimMistMultiMesh, _radialPlanetoidRimMistInst, "RadialPlanetoidRimMist", FloatingPlanetoidField.MaxPlanetoids * 12, BuildPlanetoidRimMistPlumeMesh(), _radialPlanetoidRimMistMat);
        (_radialPlanetoidGodRayMultiMesh, _radialPlanetoidGodRayInst) = EnsureMm(_radialHollowRoot, _radialPlanetoidGodRayMultiMesh, _radialPlanetoidGodRayInst, "RadialPlanetoidGodRays", FloatingPlanetoidField.MaxPlanetoids * 10, BuildPlanetoidGodRayShaftMesh(), _radialPlanetoidGodRayMat);
        (_radialAvalancheRibbonMultiMesh, _radialAvalancheRibbonInst) = EnsureMm(_radialHollowRoot, _radialAvalancheRibbonMultiMesh, _radialAvalancheRibbonInst, "RadialPlanetoidAvalancheRibbons", FloatingPlanetoidField.MaxPlanetoids * 24, BuildAvalancheSnowRibbonMesh(), _radialAvalancheRibbonMat);
        (_radialAvalanchePowderMultiMesh, _radialAvalanchePowderInst) = EnsureMm(_radialHollowRoot, _radialAvalanchePowderMultiMesh, _radialAvalanchePowderInst, "RadialPlanetoidAvalanchePowder", FloatingPlanetoidField.MaxPlanetoids * 24, BuildAvalanchePowderPuffMesh(), _radialAvalanchePowderMat);

        BuildPlanetoidShadowAndCryoConformalMeshes(
            out ArrayMesh? shadowMesh,
            out ArrayMesh? snowMesh,
            out ArrayMesh? iceMesh,
            out ArrayMesh? riverMesh,
            _radialPlanetoidRimMistMultiMesh,
            _radialPlanetoidGodRayMultiMesh,
            _radialAvalancheRibbonMultiMesh,
            _radialAvalanchePowderMultiMesh);

        static MeshInstance3D EnsureConformalMesh(Node3D root, MeshInstance3D? inst, string name, ArrayMesh? mesh, ShaderMaterial mat)
        {
            if (inst == null || !IsInstanceValid(inst))
            {
                inst = new MeshInstance3D { Name = name, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                root.AddChild(inst);
            }
            inst.Mesh = mesh;
            inst.Visible = mesh != null;
            return inst;
        }

        _radialPlanetoidShadowMeshInst = EnsureConformalMesh(_radialHollowRoot, _radialPlanetoidShadowMeshInst, "RadialPlanetoidSunShadows", shadowMesh, _radialPlanetoidShadowMat);
        _radialPlanetoidShadeSnowMeshInst = EnsureConformalMesh(_radialHollowRoot, _radialPlanetoidShadeSnowMeshInst, "RadialPlanetoidShadeSnow", snowMesh, _radialPlanetoidShadeSnowMat);
        _radialPlanetoidGlacialIceMeshInst = EnsureConformalMesh(_radialHollowRoot, _radialPlanetoidGlacialIceMeshInst, "RadialPlanetoidGlacialIce", iceMesh, _radialPlanetoidGlacialIceMat);
        _radialPlanetoidFrozenRiverMeshInst = EnsureConformalMesh(_radialHollowRoot, _radialPlanetoidFrozenRiverMeshInst, "RadialPlanetoidFrozenRivers", riverMesh, _radialPlanetoidFrozenRiverMat);
        _radialPlanetoidCryoStaticPowderCount = _radialAvalanchePowderMultiMesh?.VisibleInstanceCount ?? 0;
    }

    private void UpdateRadialPlanetoidShadowAndCryoVisuals(float sunSimTime)
        => StepAndSyncRadialPlanetoidCryoVisuals(_radialHollowSnapshot.LastTick, sunSimTime);

    private void EnsureRadialSprint4And5VisualNodes()
    {
        if (_radialHollowRoot == null) return;
        if (_radialSkyMantaInst != null && IsInstanceValid(_radialSkyMantaInst)) return;

        var mantaShader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                varying vec4 v_custom;
                void vertex() {
                    v_custom = INSTANCE_CUSTOM;
                    float wingSpan = abs(VERTEX.x);
                    VERTEX.y += sin(INSTANCE_CUSTOM.x - wingSpan * 1.65) * 0.28 * wingSpan;
                }
                void fragment() {
                    ALBEDO = COLOR.rgb;
                    EMISSION = COLOR.rgb * (0.28 + 0.45 * v_custom.y);
                    ROUGHNESS = 0.42;
                }
                """
        };
        _radialSkyMantaMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = HollowEarthSimulationLoop.MaxSkyMantas, VisibleInstanceCount = 0, Mesh = BuildCwSkyMantaArrayMesh() };
        _radialSkyMantaInst = new MultiMeshInstance3D { Name = "RadialSkyMantaHerds", Multimesh = _radialSkyMantaMultiMesh, MaterialOverride = new ShaderMaterial { Shader = mantaShader }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialSkyMantaInst);

        var jetShader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                varying vec4 v_custom;
                {{RadialWaterDepthAndAaGlsl}}
                void vertex() {
                    v_custom = INSTANCE_CUSTOM;
                }
                void fragment() {
                    float camDist = length(VERTEX);
                    float hfDamp = 1.0 - smoothstep(350.0, 1400.0, camDist) * 0.85;
                    float streakWave = sin(UV.x * 16.0 + sin(UV.y * 6.0 - TIME * 4.2)) * cos(UV.y * 10.0 - TIME * 5.8);
                    float streak = 0.68 + 0.32 * streakWave * hfDamp;
                    float edge = smoothstep(0.0, 0.36, UV.x) * smoothstep(1.0, 0.64, UV.x);
                    float ends = smoothstep(0.0, 0.10, UV.y) * smoothstep(1.0, 0.80, UV.y);
                    float depthDiff = eval_scene_depth_diff(SCREEN_UV, VERTEX, INV_PROJECTION_MATRIX, 32.0);
                    float terrainFade = smoothstep(0.0, 2.0, depthDiff);
                    float nearFade = smoothstep(3.5, 10.0, camDist);
                    vec3 col = mix(COLOR.rgb, vec3(0.86, 0.98, 1.0), clamp(streak * 0.60, 0.0, 1.0));
                    ALBEDO = col;
                    ALPHA = clamp((0.30 + 0.32 * streak) * edge * ends * max(0.35, v_custom.x), 0.0, 0.68) * terrainFade * nearFade;
                }
                """
        };
        ArrayMesh jetMesh = BuildCwWaterfallJetMesh();
        var jetMat = new ShaderMaterial { Shader = jetShader };
        _radialPlanetoidWfMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = RadialFluidSimulator.MaxWaterfallEmitters, VisibleInstanceCount = 0, Mesh = jetMesh };
        _radialPlanetoidWfInst = new MultiMeshInstance3D { Name = "RadialPlanetoidWaterfalls", Multimesh = _radialPlanetoidWfMultiMesh, MaterialOverride = jetMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialPlanetoidWfInst);

        _radialManaBreachJetMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = RadialFluidSimulator.MaxManaSeaBreaches, VisibleInstanceCount = 0, Mesh = jetMesh };
        _radialManaBreachJetInst = new MultiMeshInstance3D { Name = "RadialOuterManaSeaBreachJets", Multimesh = _radialManaBreachJetMultiMesh, MaterialOverride = jetMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialManaBreachJetInst);

        var runicMat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.45f, Metallic = 0.25f, EmissionEnabled = true, Emission = new GColor(0.18f, 0.78f, 0.92f), EmissionEnergyMultiplier = 0.55f, CullMode = BaseMaterial3D.CullModeEnum.Back };
        _radialSluiceGateMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = RadialFluidSimulator.MaxHydroPuzzles, VisibleInstanceCount = 0, Mesh = BuildCwHexPrismArrayMesh(0.55f, 0.48f, 1.0f, false) };
        _radialSluiceGateInst = new MultiMeshInstance3D { Name = "RadialAbyssalSluiceGates", Multimesh = _radialSluiceGateMultiMesh, MaterialOverride = runicMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialSluiceGateInst);

        _radialHydroPlateMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = RadialFluidSimulator.MaxHydroPuzzles, VisibleInstanceCount = 0, Mesh = BuildCwHexPrismArrayMesh(0.65f, 0.58f, 1.0f, false) };
        _radialHydroPlateInst = new MultiMeshInstance3D { Name = "RadialHydroPuzzlePlates", Multimesh = _radialHydroPlateMultiMesh, MaterialOverride = runicMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialHydroPlateInst);

        _radialBossCrystalMat = CreateRadialCrystalShaderMaterial(allCrystal: true);
        ArrayMesh spireMesh = BuildCwHexPrismArrayMesh(0.52f, 0.34f, 1.0f, true);
        _radialBossCrystalMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = HollowEarthSimulationLoop.MaxCrystalBossWeakpoints, VisibleInstanceCount = 0, Mesh = spireMesh };
        _radialBossCrystalInst = new MultiMeshInstance3D { Name = "RadialCrystalBossWeakpoints", Multimesh = _radialBossCrystalMultiMesh, MaterialOverride = _radialBossCrystalMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialBossCrystalInst);

        _radialBossCoreInst = new MeshInstance3D { Name = "RadialCrystalBossCore", Mesh = spireMesh, MaterialOverride = _radialBossCrystalMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialBossCoreInst);

        var shockMat = new StandardMaterial3D { AlbedoColor = new GColor(0.74f, 0.35f, 1.0f, 0.62f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, EmissionEnabled = true, Emission = new GColor(0.65f, 0.28f, 1.0f), EmissionEnergyMultiplier = 1.4f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        _radialBossShockwaveInst = new MeshInstance3D { Name = "RadialCrystalBossShockwave", Mesh = BuildCwShockwaveRingMesh(), MaterialOverride = shockMat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot.AddChild(_radialBossShockwaveInst);
    }

    private static ulong MixSprintHash(ulong h, ulong v) => (h ^ v) * 1099511628211UL;
    private static ulong MixFloatHash(ulong h, float f) => MixSprintHash(h, (uint)BitConverter.SingleToInt32Bits(f));

    private void UpdateRadialSprint4And5Visuals()
    {
        if (_radialHollowLoop == null) return;
        ulong currentTick;
        lock (_radialSnapshotLock)
        {
            currentTick = _radialHollowSnapshot.LastTick;
        }
        if (_radialSprint4And5HasSynced && _radialSprint4And5SyncedTick == currentTick) return;
        _radialSprint4And5SyncedTick = currentTick;
        bool firstSync = !_radialSprint4And5HasSynced;
        _radialSprint4And5HasSynced = true;

        var mantas = _radialHollowLoop.SkyMantas;
        _radialSkyMantaSnapCount = Math.Clamp(mantas.Length, 0, _radialSkyMantaSnap.Length);
        mantas[.._radialSkyMantaSnapCount].CopyTo(_radialSkyMantaSnap);
        var wfs = _radialHollowLoop.PlanetoidWaterfalls;
        _radialPlanetoidWfSnapCount = Math.Clamp(wfs.Length, 0, _radialPlanetoidWfSnap.Length);
        wfs[.._radialPlanetoidWfSnapCount].CopyTo(_radialPlanetoidWfSnap);
        var breaches = _radialHollowLoop.ManaSeaBreaches;
        _radialBreachSnapCount = Math.Clamp(breaches.Length, 0, _radialBreachSnap.Length);
        breaches[.._radialBreachSnapCount].CopyTo(_radialBreachSnap);
        var puzzles = _radialHollowLoop.HydroPuzzles;
        _radialHydroPuzzleSnapCount = Math.Clamp(puzzles.Length, 0, _radialHydroPuzzleSnap.Length);
        puzzles[.._radialHydroPuzzleSnapCount].CopyTo(_radialHydroPuzzleSnap);
        _radialBossSnap = _radialHollowLoop.CrystalBoss;
        var nodes = _radialHollowLoop.CrystalBossNodes;
        int nCopy = Math.Clamp(nodes.Length, 0, _radialBossNodesSnap.Length);
        nodes[..nCopy].CopyTo(_radialBossNodesSnap);
        _radialBossShockwaveSnap = _radialHollowLoop.CrystalBossShockwave;

        const ulong basisHash = 14695981039346656037UL;
        if (_radialSkyMantaMultiMesh != null)
        {
            ulong h = basisHash;
            for (int i = 0; i < _radialSkyMantaSnapCount; i++)
            {
                ref readonly var m = ref _radialSkyMantaSnap[i];
                if (m.Alive == 0) continue;
                h = MixFloatHash(MixFloatHash(MixFloatHash(MixFloatHash(MixSprintHash(h, (ulong)(m.IsRidden + (m.FlockRole << 4) + i)), m.Position.X), m.Position.Y), m.Position.Z), m.WingPhase);
            }
            if (firstSync || h != _lastMantaHash)
            {
                _lastMantaHash = h;
                int vis = 0;
                for (int i = 0; i < _radialSkyMantaSnapCount; i++)
                {
                    ref readonly var m = ref _radialSkyMantaSnap[i];
                    if (m.Alive == 0) continue;
                    _radialSkyMantaMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(new GVector3(m.Up.X, m.Up.Y, m.Up.Z), new GVector3(m.Forward.X, m.Forward.Y, m.Forward.Z), new GVector3(m.Scale, m.Scale, m.Scale)), new GVector3(m.Position.X, m.Position.Y, m.Position.Z)));
                    _radialSkyMantaMultiMesh.SetInstanceColor(vis, m.IsRidden != 0 ? new GColor(0.32f, 1.0f, 0.88f) : (m.FlockRole == 0 ? new GColor(0.28f, 0.82f, 1.0f) : new GColor(0.18f, 0.62f, 0.88f)));
                    _radialSkyMantaMultiMesh.SetInstanceCustomData(vis++, new GColor(m.WingPhase, m.Bioluminescence01, 0f, 0f));
                }
                _radialSkyMantaMultiMesh.VisibleInstanceCount = vis;
            }
        }

        if (_radialPlanetoidWfMultiMesh != null)
        {
            ulong h = basisHash;
            for (int i = 0; i < _radialPlanetoidWfSnapCount; i++)
            {
                ref readonly var wf = ref _radialPlanetoidWfSnap[i];
                if (wf.Active != 0) h = MixFloatHash(MixFloatHash(MixSprintHash(h, (ulong)(i + 1)), wf.SourcePosition.X), wf.PlumePhase);
            }
            if (firstSync || h != _lastWfHash)
            {
                _lastWfHash = h;
                int vis = 0;
                for (int i = 0; i < _radialPlanetoidWfSnapCount; i++)
                {
                    ref readonly var wf = ref _radialPlanetoidWfSnap[i];
                    if (wf.Active == 0) continue;
                    _radialPlanetoidWfMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(-new GVector3(wf.RadialOutwardDir.X, wf.RadialOutwardDir.Y, wf.RadialOutwardDir.Z), GVector3.Forward, new GVector3(wf.WidthMeters * 1.8f, wf.DropDistanceMeters, wf.WidthMeters * 0.9f)), new GVector3(wf.SourcePosition.X, wf.SourcePosition.Y, wf.SourcePosition.Z)));
                    _radialPlanetoidWfMultiMesh.SetInstanceColor(vis, new GColor(0.24f, 0.82f, 0.96f));
                    _radialPlanetoidWfMultiMesh.SetInstanceCustomData(vis++, new GColor(0.85f, wf.PlumePhase, 0f, 0f));
                }
                _radialPlanetoidWfMultiMesh.VisibleInstanceCount = vis;
            }
        }

        if (_radialManaBreachJetMultiMesh != null)
        {
            ulong h = basisHash;
            for (int i = 0; i < _radialBreachSnapCount; i++)
            {
                ref readonly var b = ref _radialBreachSnap[i];
                if (b.IsActive != 0 || b.SurgeIntensity01 > 0.02f) h = MixFloatHash(MixFloatHash(MixSprintHash(h, (ulong)(i + 1)), b.SurgeIntensity01), b.JetLengthMeters);
            }
            if (firstSync || h != _lastBreachHash)
            {
                _lastBreachHash = h;
                int vis = 0;
                for (int i = 0; i < _radialBreachSnapCount; i++)
                {
                    ref readonly var b = ref _radialBreachSnap[i];
                    if (b.IsActive == 0 && b.SurgeIntensity01 <= 0.02f) continue;
                    _radialManaBreachJetMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(-new GVector3(b.InwardJetDirection.X, b.InwardJetDirection.Y, b.InwardJetDirection.Z), GVector3.Forward, new GVector3(b.JetRadiusMeters * 2.0f, b.JetLengthMeters, b.JetRadiusMeters * 2.0f)), new GVector3(b.BreachPosition.X, b.BreachPosition.Y, b.BreachPosition.Z)));
                    _radialManaBreachJetMultiMesh.SetInstanceColor(vis, new GColor(0.26f, 0.54f, 1.0f));
                    _radialManaBreachJetMultiMesh.SetInstanceCustomData(vis++, new GColor(Math.Clamp(b.SurgeIntensity01, 0.1f, 1.0f), 0f, 0f, 0f));
                }
                _radialManaBreachJetMultiMesh.VisibleInstanceCount = vis;
            }
        }

        if (_radialSluiceGateMultiMesh != null && _radialHydroPlateMultiMesh != null)
        {
            ulong h = basisHash;
            for (int i = 0; i < _radialHydroPuzzleSnapCount; i++)
            {
                ref readonly var p = ref _radialHydroPuzzleSnap[i];
                h = MixFloatHash(MixFloatHash(MixSprintHash(h, (ulong)((p.IsUnlocked << 1) | p.IsPressurized)), p.GateOpenProgress01), p.PlateDepress01);
            }
            if (firstSync || h != _lastPuzzleHash)
            {
                _lastPuzzleHash = h;
                int vis = 0;
                for (int i = 0; i < _radialHydroPuzzleSnapCount; i++)
                {
                    ref readonly var p = ref _radialHydroPuzzleSnap[i];
                    GVector3 nUp = new(p.NormalUp.X, p.NormalUp.Y, p.NormalUp.Z), flow = new(p.FlowDirection.X, p.FlowDirection.Y, p.FlowDirection.Z);
                    GColor col = p.IsUnlocked != 0 ? new GColor(0.20f, 0.96f, 0.72f) : (p.IsPressurized != 0 ? new GColor(0.95f, 0.76f, 0.24f) : new GColor(0.32f, 0.42f, 0.54f));
                    _radialSluiceGateMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(nUp, flow, new GVector3(2.8f, 3.4f, 0.8f)), new GVector3(p.SluiceGatePosition.X, p.SluiceGatePosition.Y, p.SluiceGatePosition.Z) + nUp * (p.GateOpenProgress01 * 3.2f)));
                    _radialSluiceGateMultiMesh.SetInstanceColor(vis, col);
                    _radialHydroPlateMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(nUp, flow, new GVector3(2.2f, 0.35f, 2.2f)), new GVector3(p.PlatePosition.X, p.PlatePosition.Y, p.PlatePosition.Z) - nUp * (p.PlateDepress01 * 0.22f)));
                    _radialHydroPlateMultiMesh.SetInstanceColor(vis++, col);
                }
                _radialSluiceGateMultiMesh.VisibleInstanceCount = vis;
                _radialHydroPlateMultiMesh.VisibleInstanceCount = vis;
            }
        }

        if (_radialBossCrystalInst != null && IsInstanceValid(_radialBossCrystalInst))
        {
            _radialBossCrystalInst.Visible = !_autoCaptureRadialBiomeProof;
        }
        if (_radialBossCrystalMultiMesh != null)
        {
            ulong h = basisHash;
            int nLen = Math.Min(_radialBossSnap.TotalWeakpoints, _radialBossNodesSnap.Length);
            for (int i = 0; i < nLen; i++)
            {
                ref readonly var node = ref _radialBossNodesSnap[i];
                if (node.Destroyed == 0) h = MixFloatHash(MixSprintHash(h, (ulong)(i + 1)), node.ResonanceCharge01);
            }
            if (firstSync || h != _lastBossCrystalHash)
            {
                _lastBossCrystalHash = h;
                int vis = 0;
                for (int i = 0; i < nLen; i++)
                {
                    ref readonly var node = ref _radialBossNodesSnap[i];
                    if (node.Destroyed != 0) continue;
                    _radialBossCrystalMultiMesh.SetInstanceTransform(vis, new Transform3D(BuildRightHandedBasis(new GVector3(node.UpDirection.X, node.UpDirection.Y, node.UpDirection.Z), GVector3.Forward, new GVector3(1.8f, node.CrystalHeightMeters, 1.8f)), new GVector3(node.Position.X, node.Position.Y, node.Position.Z)));
                    _radialBossCrystalMultiMesh.SetInstanceColor(vis++, new GColor(0.62f, 0.28f + 0.45f * node.ResonanceCharge01, 1.0f));
                }
                _radialBossCrystalMultiMesh.VisibleInstanceCount = vis;
            }
        }

        if (_radialBossCoreInst != null && IsInstanceValid(_radialBossCoreInst))
        {
            bool vis = !_autoCaptureRadialBiomeProof && _radialBossSnap.TotalWeakpoints > 0 && _radialBossSnap.BossDefeated == 0;
            ulong ch = vis ? MixFloatHash(MixSprintHash(basisHash, 1UL), _radialBossSnap.PulsePhase) : 0UL;
            if (firstSync || ch != _lastBossCoreHash || (!vis && _radialBossCoreInst.Visible))
            {
                _lastBossCoreHash = ch;
                _radialBossCoreInst.Visible = vis;
                if (vis)
                {
                    float ps = 2.4f + 0.35f * MathF.Sin(_radialBossSnap.PulsePhase * 2.0f);
                    _radialBossCoreInst.Transform = new Transform3D(BuildRightHandedBasis(new GVector3(_radialBossSnap.ArenaUp.X, _radialBossSnap.ArenaUp.Y, _radialBossSnap.ArenaUp.Z), new GVector3(MathF.Cos(_radialBossSnap.PulsePhase), 0f, MathF.Sin(_radialBossSnap.PulsePhase)), new GVector3(ps, ps * 1.6f, ps)), new GVector3(_radialBossSnap.CorePosition.X, _radialBossSnap.CorePosition.Y, _radialBossSnap.CorePosition.Z));
                }
            }
        }

        if (_radialBossShockwaveInst != null && IsInstanceValid(_radialBossShockwaveInst))
        {
            bool vis = !_autoCaptureRadialBiomeProof && _radialBossShockwaveSnap.Active != 0;
            ulong sh = vis ? MixFloatHash(MixSprintHash(basisHash, 1UL), _radialBossShockwaveSnap.CurrentRadiusMeters) : 0UL;
            if (firstSync || sh != _lastShockwaveHash || (!vis && _radialBossShockwaveInst.Visible))
            {
                _lastShockwaveHash = sh;
                _radialBossShockwaveInst.Visible = vis;
                if (vis)
                {
                    GVector3 up = new(_radialBossShockwaveSnap.NormalUp.X, _radialBossShockwaveSnap.NormalUp.Y, _radialBossShockwaveSnap.NormalUp.Z);
                    float r = Math.Max(0.5f, _radialBossShockwaveSnap.CurrentRadiusMeters);
                    _radialBossShockwaveInst.Transform = new Transform3D(BuildRightHandedBasis(up, GVector3.Forward, new GVector3(r, 1.0f, r)), new GVector3(_radialBossShockwaveSnap.Origin.X, _radialBossShockwaveSnap.Origin.Y, _radialBossShockwaveSnap.Origin.Z) + up * 0.25f);
                }
            }
        }
    }

    private static Basis BuildRightHandedBasis(GVector3 up, GVector3 fwd, GVector3 scale)
    {
        GVector3 u = up.LengthSquared() > 1e-6f ? up.Normalized() : GVector3.Up;
        GVector3 f = fwd - u * fwd.Dot(u);
        if (f.LengthSquared() < 1e-6f)
        {
            GVector3 seed = MathF.Abs(u.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            f = seed - u * seed.Dot(u);
        }
        f = f.Normalized();
        GVector3 r = f.Cross(u).Normalized();
        return new Basis(r, u, r.Cross(u).Normalized()).ScaledLocal(scale);
    }

    private static ArrayMesh BuildCwSkyMantaArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GVector3 nose = new(0f, 0.04f, -0.95f), topMid = new(0f, 0.22f, -0.10f), botMid = new(0f, -0.14f, -0.10f), tailBase = new(0f, 0.02f, 0.72f), tailTip = new(0f, 0.0f, 1.95f);
        GVector3 lWing = new(-1.85f, 0.04f, 0.22f), rWing = new(1.85f, 0.04f, 0.22f), lHorn = new(-0.34f, 0.02f, -1.12f), rHorn = new(0.34f, 0.02f, -1.12f);
        GColor cCore = new(0.16f, 0.44f, 0.74f), cTip = new(0.32f, 0.96f, 0.94f), cBelly = new(0.76f, 0.94f, 0.98f);
        var u0 = new global::Godot.Vector2(0f, 0f);
        EmitFacetedTriCw(st, nose, topMid, lWing, cCore, cCore, cTip, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, nose, rWing, topMid, cCore, cTip, cCore, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, topMid, tailBase, lWing, cCore, cCore, cTip, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, topMid, rWing, tailBase, cCore, cTip, cCore, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, nose, botMid, lWing, cBelly, cBelly, cTip, u0, u0, u0, GVector3.Down);
        EmitFacetedTriCw(st, nose, rWing, botMid, cBelly, cTip, cBelly, u0, u0, u0, GVector3.Down);
        EmitFacetedTriCw(st, botMid, tailBase, lWing, cBelly, cBelly, cTip, u0, u0, u0, GVector3.Down);
        EmitFacetedTriCw(st, botMid, rWing, tailBase, cBelly, cTip, cBelly, u0, u0, u0, GVector3.Down);
        EmitFacetedTriCw(st, nose, lHorn, lWing, cCore, cTip, cTip, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, nose, rWing, rHorn, cCore, cTip, cTip, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, topMid, tailTip, lWing * 0.25f + tailBase * 0.75f, cCore, cTip, cCore, u0, u0, u0, GVector3.Up);
        EmitFacetedTriCw(st, topMid, rWing * 0.25f + tailBase * 0.75f, tailTip, cCore, cCore, cTip, u0, u0, u0, GVector3.Up);
        return st.Commit();
    }

    private static ArrayMesh BuildCwWaterfallJetMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segsY = 6, segsX = 4;
        var col = new GColor(0.32f, 0.88f, 1.0f);
        for (int iy = 0; iy < segsY; iy++)
        {
            float v0 = iy / (float)segsY, v1 = (iy + 1) / (float)segsY;
            for (int ix = 0; ix < segsX; ix++)
            {
                float u0 = ix / (float)segsX, u1 = (ix + 1) / (float)segsX;
                GVector3 a = new(u0 - 0.5f, -v0, MathF.Sin(u0 * MathF.PI) * 0.18f), b = new(u1 - 0.5f, -v0, MathF.Sin(u1 * MathF.PI) * 0.18f);
                GVector3 c = new(u1 - 0.5f, -v1, MathF.Sin(u1 * MathF.PI) * 0.18f), d = new(u0 - 0.5f, -v1, MathF.Sin(u0 * MathF.PI) * 0.18f);
                var uva = new global::Godot.Vector2(u0, v0); var uvb = new global::Godot.Vector2(u1, v0);
                var uvc = new global::Godot.Vector2(u1, v1); var uvd = new global::Godot.Vector2(u0, v1);
                EmitFacetedTriCw(st, a, b, c, col, col, col, uva, uvb, uvc, GVector3.Back);
                EmitFacetedTriCw(st, a, c, d, col, col, col, uva, uvc, uvd, GVector3.Back);
            }
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwHexPrismArrayMesh(float bottomR, float topR, float height, bool pointedApex)
    {
        const int sides = 6;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float wallH = pointedApex ? height * 0.72f : height;
        GColor cBot = new(0.28f, 0.34f, 0.44f), cTop = new(0.72f, 0.92f, 1.0f);
        var u0 = global::Godot.Vector2.Zero;
        GVector3 botCenter = GVector3.Zero, topCenter = new(0f, height, 0f);
        for (int s = 0; s < sides; s++)
        {
            float a0 = (s / (float)sides) * MathF.Tau, a1 = ((s + 1) / (float)sides) * MathF.Tau;
            GVector3 b0 = new(MathF.Cos(a0) * bottomR, 0f, MathF.Sin(a0) * bottomR), b1 = new(MathF.Cos(a1) * bottomR, 0f, MathF.Sin(a1) * bottomR);
            GVector3 t0 = new(MathF.Cos(a0) * topR, wallH, MathF.Sin(a0) * topR), t1 = new(MathF.Cos(a1) * topR, wallH, MathF.Sin(a1) * topR);
            GVector3 outward = ((b0 + b1 + t0 + t1) * 0.25f) - new GVector3(0f, wallH * 0.5f, 0f);
            EmitFacetedTriCw(st, b0, b1, t1, cBot, cBot, cTop, u0, u0, u0, outward);
            EmitFacetedTriCw(st, b0, t1, t0, cBot, cTop, cTop, u0, u0, u0, outward);
            EmitFacetedTriCw(st, botCenter, b1, b0, cBot, cBot, cBot, u0, u0, u0, GVector3.Down);
            EmitFacetedTriCw(st, topCenter, t0, t1, cTop, cTop, cTop, u0, u0, u0, pointedApex ? outward + GVector3.Up : GVector3.Up);
        }
        return st.Commit();
    }

    private static ArrayMesh BuildCwShockwaveRingMesh()
    {
        const int segs = 24;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        GColor col = new(0.84f, 0.45f, 1.0f);
        var u0 = global::Godot.Vector2.Zero;
        for (int s = 0; s < segs; s++)
        {
            float a0 = (s / (float)segs) * MathF.Tau, a1 = ((s + 1) / (float)segs) * MathF.Tau;
            GVector3 i0 = new(MathF.Cos(a0) * 0.88f, 0f, MathF.Sin(a0) * 0.88f), i1 = new(MathF.Cos(a1) * 0.88f, 0f, MathF.Sin(a1) * 0.88f);
            GVector3 o0 = new(MathF.Cos(a0), 0f, MathF.Sin(a0)), o1 = new(MathF.Cos(a1), 0f, MathF.Sin(a1));
            EmitFacetedTriCw(st, i0, o0, o1, col, col, col, u0, u0, u0, GVector3.Up);
            EmitFacetedTriCw(st, i0, o1, i1, col, col, col, u0, u0, u0, GVector3.Up);
        }
        return st.Commit();
    }

    private bool TryHandleRadialHollowEarthCommand(string verb, string[] parts)
    {
        if (!IsRadialHollowEarthActive) return false;

        if (verb is "/summon_mount" or "summon_mount")
        {
            lock (_radialInputLock) { _radialQueuedSummonMount = true; }
            _commandChat?.AddLogMessage("[color=#4fc3f7]ðŸ‰ Summoning Hollow Earth Flying Mount ahead of you! Press [F] to mount/dismount.[/color]");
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
            _commandChat?.AddLogMessage($"[color=#69f0ae]ðŸª Teleporting to Floating Planetoid #{clamped}...[/color]");
            return true;
        }

        if (verb is "/manta" or "manta" && _radialHollowLoop != null)
        {
            bool mounted;
            lock (_radialHollowLock) { mounted = _radialHollowLoop.TryMountOrDismountSkyManta(18.0f); }
            _commandChat?.AddLogMessage(mounted ? "[color=#4fc3f7]ðŸŒŠ Mounted/dismounted Sky-Manta![/color]" : "[color=#ffb74d]No rideable Sky-Manta within 18m.[/color]");
            return true;
        }

        if (verb is "/breach" or "breach" && _radialHollowLoop != null)
        {
            int bIdx = parts.Length > 1 && int.TryParse(parts[1], out int parsedB) ? parsedB : 0;
            bool ok;
            lock (_radialHollowLock) { ok = _radialHollowLoop.TryTriggerManaSeaBreach(bIdx, _radialHollowSnapshot.LastTick); }
            _commandChat?.AddLogMessage(ok ? $"[color=#4fc3f7]ðŸ’¥ Outer Mana Sea Breach #{bIdx} surge triggered![/color]" : $"[color=#ef5350]Invalid breach #{bIdx}.[/color]");
            return true;
        }

        if (verb is "/sluice" or "sluice" && _radialHollowLoop != null)
        {
            int pIdx = parts.Length > 1 && int.TryParse(parts[1], out int parsedP) ? parsedP : 0;
            bool ok;
            lock (_radialHollowLock) { ok = _radialHollowLoop.TryPressurizeHydroPuzzle(pIdx, 24.0f); }
            _commandChat?.AddLogMessage(ok ? $"[color=#69f0ae]âš™ï¸ Abyssal Hydro-Puzzle #{pIdx} pressurized![/color]" : $"[color=#ef5350]Invalid hydro-puzzle #{pIdx}.[/color]");
            return true;
        }

        if (verb is "/boss" or "boss" && _radialHollowLoop != null)
        {
            lock (_radialHollowLock)
            {
                var boss = _radialHollowLoop.CrystalBoss;
                _radialHollowLoop.SetPlayerBody(new RadialBodyState(boss.ArenaCenter + boss.ArenaUp * 1.5f, _radialHollowConfig.SphereCenter, gravitySign: 1.0f));
            }
            _commandChat?.AddLogMessage("[color=#ce93d8]ðŸ’Ž Teleported to Cavern Crystal Boss Arena![/color]");
            return true;
        }

        return false;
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

}
