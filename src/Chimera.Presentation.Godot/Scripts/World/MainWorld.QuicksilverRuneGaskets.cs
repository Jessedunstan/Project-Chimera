using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using CoreMrFrame = Chimera.Core.Physics.QuicksilverRuneGasketSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="QuicksilverRuneGasketEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> hydraulic cylinders, Bingham-coil sleeves, and reciprocating piston rods
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> yield/force telemetry, exposes an F3 debug line, and
/// handles <c>/gasket [status|place|current|impulse|mode|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MrArrestorCommandKind : byte
    {
        Place = 0,
        SetCurrent = 1,
        SetGlobalScale = 2,
        InjectImpulse = 3,
        SetMode = 4,
        Reset = 5
    }

    private readonly record struct MrArrestorCommandRequest(
        MrArrestorCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float FloatValue,
        QuicksilverRuneGasketFluidMode FluidMode);

    private readonly object _mrArrestorLock = new();
    private QuicksilverRuneGasketEngine? _mrArrestorEngine;
    private DoubleBufferedSnapshot<QuicksilverRuneGasketSnapshotBuffer>? _mrArrestorSnapshotBuffer;
    private QuicksilverRuneGasketSnapshotBuffer? _mrBackBufferA;
    private QuicksilverRuneGasketSnapshotBuffer? _mrBackBufferB;
    private bool _mrUseBufferA = true;
    private readonly ConcurrentQueue<MrArrestorCommandRequest> _pendingMrArrestorRequests = new();
    private bool _mrArrestorInitialized;

    private Node3D? _mrArrestorRoot;
    private ArrayMesh? _mrCylinderMesh;
    private ArrayMesh? _mrPistonRodMesh;

    private StandardMaterial3D? _mrMatStandby;
    private StandardMaterial3D? _mrMatDamping;
    private StandardMaterial3D? _mrMatYieldLocked;
    private StandardMaterial3D? _mrMatCavitation;
    private StandardMaterial3D? _mrMatThermalDerated;
    private StandardMaterial3D? _mrMatPistonSteel;

    private readonly Node3D?[] _mrNodeRoots = new Node3D?[QuicksilverRuneGasketEngine.MaxNodes];
    private readonly MeshInstance3D?[] _mrCylinderMeshes = new MeshInstance3D?[QuicksilverRuneGasketEngine.MaxNodes];
    private readonly MeshInstance3D?[] _mrPistonMeshes = new MeshInstance3D?[QuicksilverRuneGasketEngine.MaxNodes];
    private readonly Label3D?[] _mrNodeLabels = new Label3D?[QuicksilverRuneGasketEngine.MaxNodes];
    private readonly QuicksilverRuneGasketStatus[] _lastRenderedMrStatus =
        new QuicksilverRuneGasketStatus[QuicksilverRuneGasketEngine.MaxNodes];
    private ulong _lastMrLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<QuicksilverRuneGasketSnapshotBuffer>? QuicksilverRuneGasketSnapshotBuffer =>
        _mrArrestorSnapshotBuffer;

    public QuicksilverRuneGasketSnapshotBuffer? LatestQuicksilverRuneGasketSnapshot =>
        _mrArrestorSnapshotBuffer?.Current;

    public void InitQuicksilverRuneGaskets()
    {
        SVector3 anchorA = ResolveProceduralMrAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 10.0f);
        SVector3 anchorB = ResolveProceduralMrAnchor(_shelterCenterPos.X + 12.0f, _shelterCenterPos.Z - 10.0f);

        lock (_mrArrestorLock)
        {
            _mrArrestorEngine ??= new QuicksilverRuneGasketEngine();
            _mrArrestorEngine.Reset();
            _mrArrestorEngine.AttachFluxBus(_causalFluxBus);
            _mrArrestorEngine.AttachUnifiedField(_unifiedPotentialField);

            _mrArrestorEngine.RegisterArrestor(
                anchorA,
                SVector3.UnitY,
                targetCoilCurrentAmps: 2.4f,
                fluidMode: QuicksilverRuneGasketFluidMode.QuicksilverTallow);

            _mrArrestorEngine.RegisterArrestor(
                anchorB,
                SVector3.UnitY,
                targetCoilCurrentAmps: 3.1f,
                fluidMode: QuicksilverRuneGasketFluidMode.LodestoneOil);

            _mrArrestorEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _mrBackBufferA ??= new QuicksilverRuneGasketSnapshotBuffer();
            _mrBackBufferB ??= new QuicksilverRuneGasketSnapshotBuffer();
            _mrArrestorSnapshotBuffer ??= new DoubleBufferedSnapshot<QuicksilverRuneGasketSnapshotBuffer>(_mrBackBufferA);
            _mrArrestorEngine.CaptureSnapshot(_mrBackBufferB);
            _mrArrestorSnapshotBuffer.Publish(_mrBackBufferB);
            _mrUseBufferA = true;
            _mrArrestorInitialized = true;
        }
    }

    public void StepQuicksilverRuneGaskets(ulong microTick)
    {
        if (!_mrArrestorInitialized)
        {
            InitQuicksilverRuneGaskets();
        }

        lock (_mrArrestorLock)
        {
            if (_mrArrestorEngine == null || _mrArrestorSnapshotBuffer == null)
            {
                return;
            }

            while (_pendingMrArrestorRequests.TryDequeue(out var req))
            {
                ApplyMrCommand(req);
            }

            _mrArrestorEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _mrUseBufferA ? _mrBackBufferA! : _mrBackBufferB!;
            _mrUseBufferA = !_mrUseBufferA;
            _mrArrestorEngine.CaptureSnapshot(targetBuf);
            _mrArrestorSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderQuicksilverRuneGaskets()
    {
        var snap = _mrArrestorSnapshotBuffer?.Current;
        if (snap == null)
        {
            return;
        }

        EnsureMrVisualRoot();
        if (_mrArrestorRoot == null || _mrCylinderMesh == null || _mrPistonRodMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastMrLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastMrLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastMrLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < QuicksilverRuneGasketEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_mrNodeRoots[i] != null)
                {
                    _mrNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureMrNodeVisual(i);
            var root = _mrNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var cyl = _mrCylinderMeshes[i]!;
            if (_lastRenderedMrStatus[i] != node.Status)
            {
                cyl.MaterialOverride = SelectMrMaterial(node.Status);
                _lastRenderedMrStatus[i] = node.Status;
            }

            var rod = _mrPistonMeshes[i]!;
            rod.Position = new GVector3(0.0f, 0.72f + (node.PistonStrokeM * 0.45f), 0.0f);

            if (refreshLabels && _mrNodeLabels[i] != null)
            {
                _mrNodeLabels[i]!.Text =
                    $"GASKET #{node.NodeId} [{node.Status}]\n" +
                    $"Force={node.TotalArrestForceKn:F1} | Stiffness={node.DynamicYieldStressPa * 0.001f:F1} kPa\n" +
                    $"Charge={node.CoilCurrentAmps:F2} | T={node.FluidTempC:F1}°C";
            }
        }
    }

    public string GetQuicksilverRuneGasketsDebugLine()
    {
        var snap = LatestQuicksilverRuneGasketSnapshot;
        if (snap == null)
        {
            return "Quicksilver Rune Gaskets: Offline";
        }
        CoreMrFrame f = snap.Frame;
        return $"Quicksilver Rune Gaskets: {f.ActiveNodeCount} (Damp:{f.DampingCount} Lock:{f.YieldLockedCount} Cav:{f.CavitationCount} Warm:{f.ThermalDeratedCount}) | " +
               $"Force: {f.TotalArrestForceKn:F1} | Stiffness: {f.MeanYieldStressKpa:F1} kPa | Drop: {f.MeanOrificeDropMpa:F2} | T: {SimulationConstants.KelvinToCelsius(f.MeanFluidTempK):F1}°C [/gasket]";
    }

    public bool HandleQuicksilverRuneGasketsCommand(string[] parts)
    {
        if (parts.Length == 0)
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetQuicksilverRuneGasketsDebugLine()}[/color]");
                return true;

            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralMrAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralMrAnchor(_shelterCenterPos.X + 14.0f, _shelterCenterPos.Z - 10.0f);
                _pendingMrArrestorRequests.Enqueue(new MrArrestorCommandRequest(
                    MrArrestorCommandKind.Place, 0u, p, 2.5f, QuicksilverRuneGasketFluidMode.QuicksilverTallow));
                _commandChat?.AddLogMessage("[color=#88ff88]Queued quicksilver rune gasket placement.[/color]");
                return true;

            case "current":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float amps))
                {
                    uint id = parts.Length >= 4 && uint.TryParse(parts[3], out uint parsedId) ? parsedId : 0u;
                    _pendingMrArrestorRequests.Enqueue(new MrArrestorCommandRequest(
                        id == 0u ? MrArrestorCommandKind.SetGlobalScale : MrArrestorCommandKind.SetCurrent,
                        id, SVector3.Zero, amps, QuicksilverRuneGasketFluidMode.QuicksilverTallow));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued gasket rune-charge update ({amps:F2}).[/color]");
                    return true;
                }
                break;

            case "impulse":
                float imp = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedImp)
                    ? parsedImp
                    : 3_500.0f;
                uint targetId = parts.Length >= 4 && uint.TryParse(parts[3], out uint pid) ? pid : 1u;
                _pendingMrArrestorRequests.Enqueue(new MrArrestorCommandRequest(
                    MrArrestorCommandKind.InjectImpulse, targetId, SVector3.Zero, imp, QuicksilverRuneGasketFluidMode.QuicksilverTallow));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued gasket impact impulse {imp:F0} on #{targetId}.[/color]");
                return true;

            case "reset":
                _pendingMrArrestorRequests.Enqueue(new MrArrestorCommandRequest(
                    MrArrestorCommandKind.Reset, 0u, SVector3.Zero, 0.0f, QuicksilverRuneGasketFluidMode.QuicksilverTallow));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued quicksilver rune gaskets reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /gasket [status|place|current <charge> [id]|impulse [force] [id]|reset][/color]");
        return true;
    }

    private void ApplyMrCommand(MrArrestorCommandRequest req)
    {
        if (_mrArrestorEngine == null) return;
        switch (req.Kind)
        {
            case MrArrestorCommandKind.Place:
                _mrArrestorEngine.RegisterArrestor(req.Position, SVector3.UnitY, req.FloatValue, req.FluidMode);
                break;
            case MrArrestorCommandKind.SetCurrent:
                _mrArrestorEngine.TrySetCoilCurrent(req.NodeId, req.FloatValue);
                break;
            case MrArrestorCommandKind.SetGlobalScale:
                _mrArrestorEngine.SetGlobalCurrentScale(req.FloatValue);
                break;
            case MrArrestorCommandKind.InjectImpulse:
                _mrArrestorEngine.TryInjectImpactImpulse(req.NodeId, req.FloatValue);
                break;
            case MrArrestorCommandKind.SetMode:
                _mrArrestorEngine.TrySetFluidMode(req.NodeId, req.FluidMode);
                break;
            case MrArrestorCommandKind.Reset:
                _mrArrestorEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralMrAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureMrVisualRoot()
    {
        if (_mrArrestorRoot == null)
        {
            _mrArrestorRoot = new Node3D { Name = "QuicksilverRuneGasketsRoot" };
            AddChild(_mrArrestorRoot);
        }

        _mrCylinderMesh ??= BuildCwPrismArrayMesh(0.24f, 0.90f, 12);
        _mrPistonRodMesh ??= BuildCwPrismArrayMesh(0.10f, 0.70f, 10);

        _mrMatStandby ??= MakeMrMaterial(new GColor(0.28f, 0.34f, 0.42f), 0.1f);
        _mrMatDamping ??= MakeMrMaterial(new GColor(0.18f, 0.75f, 0.92f), 0.6f);
        _mrMatYieldLocked ??= MakeMrMaterial(new GColor(0.95f, 0.78f, 0.18f), 0.8f);
        _mrMatCavitation ??= MakeMrMaterial(new GColor(0.92f, 0.28f, 0.75f), 1.0f);
        _mrMatThermalDerated ??= MakeMrMaterial(new GColor(0.96f, 0.24f, 0.16f), 1.1f);
        _mrMatPistonSteel ??= MakeMrMaterial(new GColor(0.76f, 0.80f, 0.86f), 0.0f);
    }

    private void EnsureMrNodeVisual(int idx)
    {
        if (_mrNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"MrArrestor_{idx}" };
        _mrArrestorRoot!.AddChild(nodeRoot);

        var cyl = new MeshInstance3D
        {
            Name = "Cylinder",
            Mesh = _mrCylinderMesh,
            MaterialOverride = _mrMatStandby
        };
        nodeRoot.AddChild(cyl);

        var rod = new MeshInstance3D
        {
            Name = "PistonRod",
            Mesh = _mrPistonRodMesh,
            MaterialOverride = _mrMatPistonSteel,
            Position = new GVector3(0.0f, 0.72f, 0.0f)
        };
        nodeRoot.AddChild(rod);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.85f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.85f, 0.95f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _mrNodeRoots[idx] = nodeRoot;
        _mrCylinderMeshes[idx] = cyl;
        _mrPistonMeshes[idx] = rod;
        _mrNodeLabels[idx] = label;
        _lastRenderedMrStatus[idx] = (QuicksilverRuneGasketStatus)255;
    }

    private StandardMaterial3D? SelectMrMaterial(QuicksilverRuneGasketStatus status) => status switch
    {
        QuicksilverRuneGasketStatus.Damping => _mrMatDamping,
        QuicksilverRuneGasketStatus.YieldLocked => _mrMatYieldLocked,
        QuicksilverRuneGasketStatus.Cavitation => _mrMatCavitation,
        QuicksilverRuneGasketStatus.ThermalDerated => _mrMatThermalDerated,
        _ => _mrMatStandby
    };

    private static StandardMaterial3D MakeMrMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.72f,
        Roughness = 0.32f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildCwPrismArrayMesh(float radius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        float halfH = height * 0.5f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float x0 = MathF.Cos(a0) * radius;
            float z0 = MathF.Sin(a0) * radius;
            float x1 = MathF.Cos(a1) * radius;
            float z1 = MathF.Sin(a1) * radius;

            var b0 = new GVector3(x0, 0.0f, z0);
            var b1 = new GVector3(x1, 0.0f, z1);
            var t0 = new GVector3(x0, height, z0);
            var t1 = new GVector3(x1, height, z1);

            // Side quad (CW winding for Godot front-face)
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(t0);

            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(b1);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);

            // Top cap (CW when viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);

            // Bottom cap (CW when viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
        }

        _ = halfH;
        return st.Commit();
    }
}
