using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using CoreStormSailFrame = Chimera.Core.Physics.AetherStormSailSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="AetherStormSailEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> gale-emitter masts, billowing storm-sails, and stormfire arc rings
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> rune-charge/thrust telemetry, exposes an F3 debug line, and
/// handles <c>/stormsail [status|place|charge|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum AetherStormSailCommandKind : byte
    {
        Place = 0,
        SetRuneCharge = 1,
        SetGlobalScale = 2,
        SetRigMode = 3,
        Reset = 4
    }

    private readonly record struct AetherStormSailCommandRequest(
        AetherStormSailCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        SVector3 Direction,
        float FloatValue,
        AetherStormSailRigMode RigMode);

    private readonly object _stormSailLock = new();
    private AetherStormSailEngine? _stormSailEngine;
    private DoubleBufferedSnapshot<AetherStormSailSnapshotBuffer>? _stormSailSnapshotBuffer;
    private AetherStormSailSnapshotBuffer? _stormSailBackBufferA;
    private AetherStormSailSnapshotBuffer? _stormSailBackBufferB;
    private bool _stormSailUseBufferA = true;
    private readonly ConcurrentQueue<AetherStormSailCommandRequest> _pendingStormSailRequests = new();
    private bool _stormSailInitialized;

    private Node3D? _stormSailRoot;
    private ArrayMesh? _stormSailMastMesh;
    private ArrayMesh? _stormSailWingMesh;
    private ArrayMesh? _stormSailArcRingMesh;

    private StandardMaterial3D? _stormSailMatDormant;
    private StandardMaterial3D? _stormSailMatPrimed;
    private StandardMaterial3D? _stormSailMatGaleThrusting;
    private StandardMaterial3D? _stormSailMatPurgeDrafting;
    private StandardMaterial3D? _stormSailMatStormfireArc;
    private StandardMaterial3D? _stormSailMatMastBronze;

    private readonly Node3D?[] _stormSailNodeRoots = new Node3D?[AetherStormSailEngine.MaxNodes];
    private readonly MeshInstance3D?[] _stormSailMastMeshes = new MeshInstance3D?[AetherStormSailEngine.MaxNodes];
    private readonly MeshInstance3D?[] _stormSailWingMeshes = new MeshInstance3D?[AetherStormSailEngine.MaxNodes];
    private readonly MeshInstance3D?[] _stormSailArcMeshes = new MeshInstance3D?[AetherStormSailEngine.MaxNodes];
    private readonly Label3D?[] _stormSailNodeLabels = new Label3D?[AetherStormSailEngine.MaxNodes];
    private readonly AetherStormSailStatus[] _lastRenderedStormSailStatus =
        new AetherStormSailStatus[AetherStormSailEngine.MaxNodes];
    private ulong _lastStormSailLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<AetherStormSailSnapshotBuffer>? AetherStormSailSnapshotBuffer =>
        _stormSailSnapshotBuffer;

    public AetherStormSailSnapshotBuffer? LatestAetherStormSailSnapshot =>
        _stormSailSnapshotBuffer?.Current;

    public void InitAetherStormSails()
    {
        SVector3 anchorA = ResolveProceduralStormSailAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z + 8.0f);
        SVector3 anchorB = ResolveProceduralStormSailAnchor(_shelterCenterPos.X + 15.0f, _shelterCenterPos.Z + 8.0f);

        lock (_stormSailLock)
        {
            _stormSailEngine ??= new AetherStormSailEngine();
            _stormSailEngine.Reset();
            _stormSailEngine.AttachFluxBus(_causalFluxBus);
            _stormSailEngine.AttachUnifiedField(_unifiedPotentialField);

            _stormSailEngine.RegisterStormSail(
                anchorA,
                SVector3.UnitX,
                targetRuneCharge: 22.0f,
                rigMode: AetherStormSailRigMode.GaleEmitterMast);

            _stormSailEngine.RegisterStormSail(
                anchorB,
                SVector3.UnitZ,
                targetRuneCharge: 28.0f,
                rigMode: AetherStormSailRigMode.AirCurtainBlower);

            _stormSailEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _stormSailBackBufferA ??= new AetherStormSailSnapshotBuffer();
            _stormSailBackBufferB ??= new AetherStormSailSnapshotBuffer();
            _stormSailSnapshotBuffer ??= new DoubleBufferedSnapshot<AetherStormSailSnapshotBuffer>(_stormSailBackBufferA);
            _stormSailEngine.CaptureSnapshot(_stormSailBackBufferB);
            _stormSailSnapshotBuffer.Publish(_stormSailBackBufferB);
            _stormSailUseBufferA = true;
            _stormSailInitialized = true;
        }
    }

    public void StepAetherStormSails(ulong microTick)
    {
        if (!_stormSailInitialized)
        {
            InitAetherStormSails();
        }

        lock (_stormSailLock)
        {
            if (_stormSailEngine == null || _stormSailSnapshotBuffer == null)
            {
                return;
            }

            while (_pendingStormSailRequests.TryDequeue(out var req))
            {
                ApplyStormSailCommand(req);
            }

            _stormSailEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _stormSailUseBufferA ? _stormSailBackBufferA! : _stormSailBackBufferB!;
            _stormSailUseBufferA = !_stormSailUseBufferA;
            _stormSailEngine.CaptureSnapshot(targetBuf);
            _stormSailSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderAetherStormSails()
    {
        var snap = _stormSailSnapshotBuffer?.Current;
        if (snap == null)
        {
            return;
        }

        EnsureStormSailVisualRoot();
        if (_stormSailRoot == null || _stormSailMastMesh == null || _stormSailWingMesh == null || _stormSailArcRingMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastStormSailLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastStormSailLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastStormSailLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < AetherStormSailEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_stormSailNodeRoots[i] != null)
                {
                    _stormSailNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureStormSailNodeVisual(i);
            var root = _stormSailNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            float yaw = MathF.Atan2(node.ThrustDirection.X, node.ThrustDirection.Z);
            root.Rotation = new GVector3(0.0f, yaw, 0.0f);

            var wing = _stormSailWingMeshes[i]!;
            wing.Rotation = new GVector3(node.SailDeflectionAngleRad, 0.0f, 0.0f);
            if (_lastRenderedStormSailStatus[i] != node.Status)
            {
                wing.MaterialOverride = SelectStormSailMaterial(node.Status);
                _lastRenderedStormSailStatus[i] = node.Status;
            }

            var arcRing = _stormSailArcMeshes[i]!;
            arcRing.Visible = node.IsStormfireArcing;
            if (arcRing.Visible)
            {
                arcRing.Rotation = new GVector3(0.0f, snap.Frame.MicroTickIndex * 0.14f, 0.0f);
            }

            if (refreshLabels && _stormSailNodeLabels[i] != null)
            {
                _stormSailNodeLabels[i]!.Text =
                    $"STORM-SAIL #{node.NodeId} [{node.Status}]\n" +
                    $"RuneCharge={node.RuneCharge:F1} | GaleThrust={node.GaleThrustNewtons:F1} N\n" +
                    $"PurgeDraft={node.PurgeDraftFlowM3PerS:F2} m3/s | T={node.SailTempC:F1}°C";
            }
        }
    }

    public string GetAetherStormSailsDebugLine()
    {
        var snap = LatestAetherStormSailSnapshot;
        if (snap == null)
        {
            return "Aether Storm-Sails: Offline";
        }
        CoreStormSailFrame f = snap.Frame;
        return $"Aether Storm-Sails: {f.ActiveNodeCount} (Gale:{f.GaleThrustingCount} Purge:{f.PurgeDraftingCount} Arc:{f.StormfireArcingCount}) | " +
               $"GaleThrust: {f.TotalGaleThrustNewtons:F1} N | PurgeDraft: {f.TotalPurgeDraftFlowM3PerS:F2} m3/s | " +
               $"DustCleared: {f.TotalDustPurgedMassKg:F1} kg | T: {SimulationConstants.KelvinToCelsius(f.MeanSailTempK):F1}°C [/stormsail]";
    }

    public bool HandleAetherStormSailsCommand(string[] parts)
    {
        if (parts.Length == 0)
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetAetherStormSailsDebugLine()}[/color]");
                return true;

            case "place":
                SVector3 pos = _cameraController != null
                    ? ResolveProceduralStormSailAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralStormSailAnchor(_shelterCenterPos.X + 16.0f, _shelterCenterPos.Z + 8.0f);
                AetherStormSailRigMode rigMode = parts.Length >= 3 && parts[2].Equals("blower", StringComparison.OrdinalIgnoreCase)
                    ? AetherStormSailRigMode.AirCurtainBlower
                    : AetherStormSailRigMode.GaleEmitterMast;
                _pendingStormSailRequests.Enqueue(new AetherStormSailCommandRequest(
                    AetherStormSailCommandKind.Place, 0u, pos, SVector3.UnitX, 22.0f, rigMode));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued aether storm-sail placement ({rigMode}).[/color]");
                return true;

            case "charge":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float charge))
                {
                    uint id = parts.Length >= 4 && uint.TryParse(parts[3], out uint parsedId) ? parsedId : 0u;
                    _pendingStormSailRequests.Enqueue(new AetherStormSailCommandRequest(
                        id == 0u ? AetherStormSailCommandKind.SetGlobalScale : AetherStormSailCommandKind.SetRuneCharge,
                        id, SVector3.Zero, SVector3.UnitX, charge, AetherStormSailRigMode.GaleEmitterMast));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued storm-sail rune-charge update ({charge:F2}).[/color]");
                    return true;
                }
                break;

            case "reset":
                _pendingStormSailRequests.Enqueue(new AetherStormSailCommandRequest(
                    AetherStormSailCommandKind.Reset, 0u, SVector3.Zero, SVector3.UnitX, 0.0f, AetherStormSailRigMode.GaleEmitterMast));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued aether storm-sails reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /stormsail [status|place [mast|blower]|charge <value> [id]|reset][/color]");
        return true;
    }

    private void ApplyStormSailCommand(AetherStormSailCommandRequest req)
    {
        if (_stormSailEngine == null) return;
        switch (req.Kind)
        {
            case AetherStormSailCommandKind.Place:
                _stormSailEngine.RegisterStormSail(req.Position, req.Direction, req.FloatValue, req.RigMode);
                break;
            case AetherStormSailCommandKind.SetRuneCharge:
                _stormSailEngine.TrySetRuneCharge(req.NodeId, req.FloatValue);
                break;
            case AetherStormSailCommandKind.SetGlobalScale:
                _stormSailEngine.SetGlobalChargeScale(req.FloatValue);
                break;
            case AetherStormSailCommandKind.SetRigMode:
                _stormSailEngine.TrySetRigMode(req.NodeId, req.RigMode);
                break;
            case AetherStormSailCommandKind.Reset:
                _stormSailEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralStormSailAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureStormSailVisualRoot()
    {
        if (_stormSailRoot == null)
        {
            _stormSailRoot = new Node3D { Name = "AetherStormSailsRoot" };
            AddChild(_stormSailRoot);
        }

        _stormSailMastMesh ??= BuildCwMastArrayMesh(0.11f, 2.20f, 10);
        _stormSailWingMesh ??= BuildCwSailWingArrayMesh(1.35f, 1.45f, 0.06f);
        _stormSailArcRingMesh ??= BuildCwArcHaloArrayMesh(0.55f, 0.72f, 0.08f, 14);

        _stormSailMatDormant ??= MakeStormSailMaterial(new GColor(0.30f, 0.36f, 0.44f), 0.1f);
        _stormSailMatPrimed ??= MakeStormSailMaterial(new GColor(0.24f, 0.72f, 0.94f), 0.55f);
        _stormSailMatGaleThrusting ??= MakeStormSailMaterial(new GColor(0.20f, 0.92f, 0.85f), 0.95f);
        _stormSailMatPurgeDrafting ??= MakeStormSailMaterial(new GColor(0.45f, 0.96f, 0.52f), 1.05f);
        _stormSailMatStormfireArc ??= MakeStormSailMaterial(new GColor(0.92f, 0.35f, 0.98f), 1.45f);
        _stormSailMatMastBronze ??= MakeStormSailMaterial(new GColor(0.68f, 0.56f, 0.36f), 0.05f);
    }

    private void EnsureStormSailNodeVisual(int idx)
    {
        if (_stormSailNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"StormSail_{idx}" };
        _stormSailRoot!.AddChild(nodeRoot);

        var mast = new MeshInstance3D
        {
            Name = "GaleMast",
            Mesh = _stormSailMastMesh,
            MaterialOverride = _stormSailMatMastBronze
        };
        nodeRoot.AddChild(mast);

        var wing = new MeshInstance3D
        {
            Name = "StormSailWing",
            Mesh = _stormSailWingMesh,
            MaterialOverride = _stormSailMatDormant,
            Position = new GVector3(0.0f, 1.40f, 0.08f)
        };
        nodeRoot.AddChild(wing);

        var arcRing = new MeshInstance3D
        {
            Name = "StormfireArcHalo",
            Mesh = _stormSailArcRingMesh,
            MaterialOverride = _stormSailMatStormfireArc,
            Position = new GVector3(0.0f, 2.15f, 0.0f),
            Visible = false
        };
        nodeRoot.AddChild(arcRing);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 2.75f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.82f, 0.96f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _stormSailNodeRoots[idx] = nodeRoot;
        _stormSailMastMeshes[idx] = mast;
        _stormSailWingMeshes[idx] = wing;
        _stormSailArcMeshes[idx] = arcRing;
        _stormSailNodeLabels[idx] = label;
        _lastRenderedStormSailStatus[idx] = (AetherStormSailStatus)255;
    }

    private StandardMaterial3D? SelectStormSailMaterial(AetherStormSailStatus status) => status switch
    {
        AetherStormSailStatus.AetherPrimed => _stormSailMatPrimed,
        AetherStormSailStatus.GaleThrusting => _stormSailMatGaleThrusting,
        AetherStormSailStatus.PurgeDrafting => _stormSailMatPurgeDrafting,
        AetherStormSailStatus.StormfireArcing => _stormSailMatStormfireArc,
        _ => _stormSailMatDormant
    };

    private static StandardMaterial3D MakeStormSailMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.45f,
        Roughness = 0.36f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static void AddCwTriangle(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 outwardNormal)
    {
        GVector3 n = outwardNormal.LengthSquared() > 1e-6f ? outwardNormal.Normalized() : GVector3.Up;
        st.SetNormal(n);
        if ((v1 - v0).Cross(v2 - v0).Dot(n) < 0.0f)
        {
            st.AddVertex(v0);
            st.AddVertex(v1);
            st.AddVertex(v2);
        }
        else
        {
            st.AddVertex(v0);
            st.AddVertex(v2);
            st.AddVertex(v1);
        }
    }

    private static void AddCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal)
    {
        AddCwTriangle(st, v0, v1, v2, outwardNormal);
        AddCwTriangle(st, v0, v2, v3, outwardNormal);
    }

    private static ArrayMesh BuildCwMastArrayMesh(float radius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var bottomCenter = GVector3.Zero;
        var topCenter = new GVector3(0.0f, height, 0.0f);
        float topRadius = radius * 0.65f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * radius, 0.0f, s0 * radius);
            var b1 = new GVector3(c1 * radius, 0.0f, s1 * radius);
            var t0 = new GVector3(c0 * topRadius, height, s0 * topRadius);
            var t1 = new GVector3(c1 * topRadius, height, s1 * topRadius);

            GVector3 sideNormal = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            AddCwQuad(st, b0, t0, t1, b1, sideNormal);
            AddCwTriangle(st, topCenter, t0, t1, GVector3.Up);
            AddCwTriangle(st, bottomCenter, b1, b0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwSailWingArrayMesh(float width, float height, float thickness)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float hw = width * 0.5f;
        float hh = height * 0.5f;
        float ht = thickness * 0.5f;
        float bow = 0.22f;

        // Front & back cambered storm-sail surfaces (solid closed shell for CullModeEnum.Back)
        var flt = new GVector3(-hw * 0.85f, hh, ht);
        var frt = new GVector3(hw * 0.85f, hh, ht);
        var flb = new GVector3(-hw, -hh, ht);
        var frb = new GVector3(hw, -hh, ht);
        var fCenter = new GVector3(0.0f, 0.0f, ht + bow);

        var blt = new GVector3(-hw * 0.85f, hh, -ht);
        var brt = new GVector3(hw * 0.85f, hh, -ht);
        var blb = new GVector3(-hw, -hh, -ht);
        var brb = new GVector3(hw, -hh, -ht);
        var bCenter = new GVector3(0.0f, 0.0f, -ht + bow);

        // Front convex face (+Z)
        AddCwTriangle(st, fCenter, flt, frt, GVector3.Back);
        AddCwTriangle(st, fCenter, frt, frb, GVector3.Back);
        AddCwTriangle(st, fCenter, frb, flb, GVector3.Back);
        AddCwTriangle(st, fCenter, flb, flt, GVector3.Back);

        // Back concave face (-Z)
        AddCwTriangle(st, bCenter, brt, blt, GVector3.Forward);
        AddCwTriangle(st, bCenter, brb, brt, GVector3.Forward);
        AddCwTriangle(st, bCenter, blb, brb, GVector3.Forward);
        AddCwTriangle(st, bCenter, blt, blb, GVector3.Forward);

        // Perimeter edge thickness quads
        AddCwQuad(st, flt, blt, brt, frt, GVector3.Up);
        AddCwQuad(st, flb, frb, brb, blb, GVector3.Down);
        AddCwQuad(st, flb, blb, blt, flt, GVector3.Left);
        AddCwQuad(st, frt, brt, brb, frb, GVector3.Right);

        return st.Commit();
    }

    private static ArrayMesh BuildCwArcHaloArrayMesh(float innerRadius, float outerRadius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float hh = height * 0.5f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var ib0 = new GVector3(c0 * innerRadius, -hh, s0 * innerRadius);
            var ib1 = new GVector3(c1 * innerRadius, -hh, s1 * innerRadius);
            var it0 = new GVector3(c0 * innerRadius, hh, s0 * innerRadius);
            var it1 = new GVector3(c1 * innerRadius, hh, s1 * innerRadius);

            var ob0 = new GVector3(c0 * outerRadius, -hh, s0 * outerRadius);
            var ob1 = new GVector3(c1 * outerRadius, -hh, s1 * outerRadius);
            var ot0 = new GVector3(c0 * outerRadius, hh, s0 * outerRadius);
            var ot1 = new GVector3(c1 * outerRadius, hh, s1 * outerRadius);

            GVector3 outN = new GVector3(c0 + c1, 0.0f, s0 + s1).Normalized();
            GVector3 inN = -outN;

            AddCwQuad(st, ob0, ot0, ot1, ob1, outN);
            AddCwQuad(st, ib1, it1, it0, ib0, inN);
            AddCwQuad(st, it0, ot0, ot1, it1, GVector3.Up);
            AddCwQuad(st, ib0, ib1, ob1, ob0, GVector3.Down);
        }

        return st.Commit();
    }
}
