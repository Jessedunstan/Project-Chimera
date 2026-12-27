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
    private MultiMesh? _radialSporeMoteMultiMesh;
    private MultiMeshInstance3D? _radialSporeMoteInst;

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
        ulong mSeed = HollowEarthSeedMirror.DeriveSubSeed(_radialHollowConfig.Seed, "hollow_floating_monoliths"u8);

        var rockMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.32f, 0.30f, 0.34f),
            Roughness = 0.92f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _radialFloatingMonolithRockMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = monolithCount,
            VisibleInstanceCount = monolithCount,
            Mesh = BuildCwTaperedTrunkArrayMesh(baseRadius: 0.12f, topRadius: 1.0f, height: 1.0f, radialSegs: 7)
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
                        ALBEDO = COLOR.rgb;
                        EMISSION = COLOR.rgb * 0.25;
                        ROUGHNESS = 0.72;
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
            Mesh = BuildCwUvSphereArrayMesh(1.0f, 6, 10)
        };
        _radialFloatingMonolithMossInst = new MultiMeshInstance3D
        {
            Name = "RadialFloatingMonolithMoss",
            Multimesh = _radialFloatingMonolithMossMultiMesh,
            MaterialOverride = mossMat
        };
        _radialHollowRoot.AddChild(_radialFloatingMonolithMossInst);

        const float goldenAngle = 2.39996323f;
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

            GVector3 up = -dir;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = up.Cross(right).Normalized();
            Basis orient = new(right, up, fwd);

            GVector3 pos = new GVector3(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z) + dir * orbitDist;
            _radialFloatingMonolithRockMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width, height, width)), pos - up * (height * 0.5f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceTransform(i, new Transform3D(orient.ScaledLocal(new GVector3(width * 1.04f, width * 0.28f, width * 1.04f)), pos + up * (height * 0.48f)));
            _radialFloatingMonolithMossMultiMesh.SetInstanceColor(i, (i & 1) == 0 ? new GColor(0.14f, 0.72f, 0.42f) : new GColor(0.18f, 0.78f, 0.68f));
        }

        const int sporeCount = 220;
        var sporeMat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_add, depth_draw_never, cull_back, unshaded;
                    void fragment() {
                        float pulse = 0.65 + 0.35 * sin(TIME * 2.5 + UV.x * 12.0);
                        ALBEDO = COLOR.rgb * pulse;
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
            Mesh = BuildCwUvSphereArrayMesh(0.32f, 4, 6)
        };
        _radialSporeMoteInst = new MultiMeshInstance3D
        {
            Name = "RadialBioluminescentSporeMotes",
            Multimesh = _radialSporeMoteMultiMesh,
            MaterialOverride = sporeMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialSporeMoteInst);

        for (int i = 0; i < sporeCount; i++)
        {
            mSeed = HollowEarthSeedMirror.SplitMix64(mSeed);
            float t = (i + 0.5f) / sporeCount;
            float y = 1.0f - (2.0f * t);
            float radXZ = MathF.Sqrt(MathF.Max(0.0f, 1.0f - y * y));
            float phi = i * goldenAngle;
            GVector3 dir = new GVector3(MathF.Cos(phi) * radXZ, y, MathF.Sin(phi) * radXZ).Normalized();
            float dist = 48.0f + ((mSeed & 0xFFFFUL) / 65535.0f) * (_radialHollowConfig.InnerRadius - 62.0f);
            GVector3 pos = new GVector3(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z) + dir * dist;
            float s = 0.65f + (((mSeed >> 16) & 0xFFFFUL) / 65535.0f) * 1.45f;
            _radialSporeMoteMultiMesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new GVector3(s, s, s)), pos));
            GColor sCol = (i % 3) switch
            {
                0 => new GColor(0.22f, 0.96f, 0.88f),
                1 => new GColor(0.65f, 0.42f, 1.0f),
                _ => new GColor(0.32f, 1.0f, 0.52f)
            };
            _radialSporeMoteMultiMesh.SetInstanceColor(i, sCol);
        }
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
