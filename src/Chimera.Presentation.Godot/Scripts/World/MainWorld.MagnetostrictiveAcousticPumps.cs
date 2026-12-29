using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using CorePumpFrame = Chimera.Core.Physics.MagnetostrictivePumpSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="MagnetostrictiveAcousticPumpEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> Terfenol-D driver barrels and exponential acoustic horns
/// (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-unit <see cref="Label3D"/> head-pressure/cavitation telemetry, exposes an F3 debug line,
/// and handles <c>/magnetopump [status|place|drive|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum MagnetoPumpCommandKind : byte
    {
        Place = 0,
        SetDrive = 1,
        SetGlobalScale = 2,
        Reset = 3
    }

    private readonly record struct MagnetoPumpCommandRequest(
        MagnetoPumpCommandKind Kind,
        uint NodeId,
        SVector3 Position,
        float CurrentAmps,
        float FrequencyHz,
        MagnetostrictiveAlloyMode AlloyMode);

    private readonly object _magnetoPumpLock = new();
    private MagnetostrictiveAcousticPumpEngine? _magnetoPumpEngine;
    private DoubleBufferedSnapshot<MagnetostrictiveAcousticPumpSnapshotBuffer>? _magnetoPumpSnapshotBuffer;
    private MagnetostrictiveAcousticPumpSnapshotBuffer? _magnetoPumpBackBufferA;
    private MagnetostrictiveAcousticPumpSnapshotBuffer? _magnetoPumpBackBufferB;
    private bool _magnetoPumpUseBufferA = true;
    private readonly ConcurrentQueue<MagnetoPumpCommandRequest> _pendingMagnetoPumpRequests = new();
    private bool _magnetoPumpInitialized;

    private Node3D? _magnetoPumpRoot;
    private ArrayMesh? _magnetoDriverBarrelMesh;
    private ArrayMesh? _magnetoAcousticHornMesh;

    private StandardMaterial3D? _magnetoMatStandby;
    private StandardMaterial3D? _magnetoMatPumping;
    private StandardMaterial3D? _magnetoMatResonant;
    private StandardMaterial3D? _magnetoMatCavitating;
    private StandardMaterial3D? _magnetoMatCurieDerated;
    private StandardMaterial3D? _magnetoMatHornBrass;

    private readonly Node3D?[] _magnetoNodeRoots = new Node3D?[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    private readonly MeshInstance3D?[] _magnetoDriverMeshes = new MeshInstance3D?[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    private readonly MeshInstance3D?[] _magnetoHornMeshes = new MeshInstance3D?[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    private readonly Label3D?[] _magnetoNodeLabels = new Label3D?[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    private readonly MagnetostrictivePumpStatus[] _lastRenderedMagnetoStatus =
        new MagnetostrictivePumpStatus[MagnetostrictiveAcousticPumpEngine.MaxNodes];
    private ulong _lastMagnetoLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<MagnetostrictiveAcousticPumpSnapshotBuffer>? MagnetostrictiveAcousticPumpSnapshotBuffer =>
        _magnetoPumpSnapshotBuffer;

    public MagnetostrictiveAcousticPumpSnapshotBuffer? LatestMagnetostrictiveAcousticPumpSnapshot =>
        _magnetoPumpSnapshotBuffer?.Current;

    public void InitMagnetostrictiveAcousticPumps()
    {
        SVector3 anchorA = ResolveProceduralMagnetoPumpAnchor(_shelterCenterPos.X - 9.0f, _shelterCenterPos.Z - 12.0f);
        SVector3 anchorB = ResolveProceduralMagnetoPumpAnchor(_shelterCenterPos.X - 5.0f, _shelterCenterPos.Z - 12.0f);

        lock (_magnetoPumpLock)
        {
            _magnetoPumpEngine ??= new MagnetostrictiveAcousticPumpEngine();
            _magnetoPumpEngine.Reset();
            _magnetoPumpEngine.AttachFluxBus(_causalFluxBus);
            _magnetoPumpEngine.AttachUnifiedField(_unifiedPotentialField);

            _magnetoPumpEngine.RegisterPump(
                anchorA,
                SVector3.UnitY,
                targetDriveCurrentAmps: 4.8f,
                targetDriveFrequencyHz: MagnetostrictiveAcousticPumpEngine.ResonantCenterFreqHz,
                alloyMode: MagnetostrictiveAlloyMode.TerfenolD);

            _magnetoPumpEngine.RegisterPump(
                anchorB,
                SVector3.UnitY,
                targetDriveCurrentAmps: 6.2f,
                targetDriveFrequencyHz: 8_400.0f,
                alloyMode: MagnetostrictiveAlloyMode.Galfenol);

            _magnetoPumpEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _magnetoPumpBackBufferA ??= new MagnetostrictiveAcousticPumpSnapshotBuffer();
            _magnetoPumpBackBufferB ??= new MagnetostrictiveAcousticPumpSnapshotBuffer();
            _magnetoPumpSnapshotBuffer ??= new DoubleBufferedSnapshot<MagnetostrictiveAcousticPumpSnapshotBuffer>(_magnetoPumpBackBufferA);
            _magnetoPumpEngine.CaptureSnapshot(_magnetoPumpBackBufferB);
            _magnetoPumpSnapshotBuffer.Publish(_magnetoPumpBackBufferB);
            _magnetoPumpUseBufferA = true;
            _magnetoPumpInitialized = true;
        }
    }

    public void StepMagnetostrictiveAcousticPumps(ulong microTick)
    {
        if (!_magnetoPumpInitialized)
        {
            InitMagnetostrictiveAcousticPumps();
        }

        lock (_magnetoPumpLock)
        {
            if (_magnetoPumpEngine == null || _magnetoPumpSnapshotBuffer == null)
            {
                return;
            }

            while (_pendingMagnetoPumpRequests.TryDequeue(out var req))
            {
                ApplyMagnetoPumpCommand(req);
            }

            _magnetoPumpEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);
            var targetBuf = _magnetoPumpUseBufferA ? _magnetoPumpBackBufferA! : _magnetoPumpBackBufferB!;
            _magnetoPumpUseBufferA = !_magnetoPumpUseBufferA;
            _magnetoPumpEngine.CaptureSnapshot(targetBuf);
            _magnetoPumpSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void RenderMagnetostrictiveAcousticPumps()
    {
        var snap = _magnetoPumpSnapshotBuffer?.Current;
        if (snap == null)
        {
            return;
        }

        EnsureMagnetoPumpVisualRoot();
        if (_magnetoPumpRoot == null || _magnetoDriverBarrelMesh == null || _magnetoAcousticHornMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastMagnetoLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastMagnetoLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastMagnetoLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < MagnetostrictiveAcousticPumpEngine.MaxNodes; i++)
        {
            bool active = i < snap.NodeCount && snap.Nodes[i].IsActive != 0;
            if (!active)
            {
                if (_magnetoNodeRoots[i] != null)
                {
                    _magnetoNodeRoots[i]!.Visible = false;
                }
                continue;
            }

            ref readonly var node = ref snap.Nodes[i];
            EnsureMagnetoPumpNodeVisual(i);
            var root = _magnetoNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(node.Position.X, node.Position.Y, node.Position.Z);

            var driver = _magnetoDriverMeshes[i]!;
            if (_lastRenderedMagnetoStatus[i] != node.Status)
            {
                driver.MaterialOverride = SelectMagnetoPumpMaterial(node.Status);
                _lastRenderedMagnetoStatus[i] = node.Status;
            }

            // Subtle axial magnetostrictive excursion of the acoustic horn throat
            var horn = _magnetoHornMeshes[i]!;
            float osc = MathF.Sin(snap.Frame.MicroTickIndex * 0.45f + i) *
                        Math.Clamp(node.JouleStrainPpm * 0.000018f, 0.0f, 0.035f);
            horn.Position = new GVector3(0.0f, 0.62f + osc, 0.0f);

            if (refreshLabels && _magnetoNodeLabels[i] != null)
            {
                _magnetoNodeLabels[i]!.Text =
                    $"Pump #{node.NodeId} [{node.Status}]\n" +
                    $"Head={node.AcousticHeadKpa:F1}kPa | λ={node.JouleStrainPpm:F0}ppm\n" +
                    $"I={node.DriveCurrentAmps:F1}A @ {node.DriveFrequencyHz * 0.001f:F1}kHz | T={node.RodTempC:F1}°C";
            }
        }
    }

    public string GetMagnetostrictiveAcousticPumpsDebugLine()
    {
        var snap = LatestMagnetostrictiveAcousticPumpSnapshot;
        if (snap == null)
        {
            return "Magneto Pumps: Offline";
        }
        CorePumpFrame f = snap.Frame;
        return $"Magneto Pumps: {f.ActiveNodeCount} (Pump:{f.PumpingCount} Res:{f.ResonantPeakCount} Cav:{f.CavitatingCount} Curie:{f.CurieDeratedCount}) | " +
               $"Head: {f.TotalAcousticHeadKpa:F1}kPa | Q: {f.TotalVolumetricFlowLps:F2}L/s | λ: {f.MeanJouleStrainPpm:F0}ppm | T: {SimulationConstants.KelvinToCelsius(f.MeanRodTempK):F1}°C [/magnetopump]";
    }

    public bool HandleMagnetostrictiveAcousticPumpsCommand(string[] parts)
    {
        if (parts.Length == 0)
        {
            return false;
        }

        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#66d9ef]{GetMagnetostrictiveAcousticPumpsDebugLine()}[/color]");
                return true;

            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralMagnetoPumpAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralMagnetoPumpAnchor(_shelterCenterPos.X - 3.0f, _shelterCenterPos.Z - 12.0f);
                _pendingMagnetoPumpRequests.Enqueue(new MagnetoPumpCommandRequest(
                    MagnetoPumpCommandKind.Place,
                    0u,
                    p,
                    5.0f,
                    MagnetostrictiveAcousticPumpEngine.ResonantCenterFreqHz,
                    MagnetostrictiveAlloyMode.TerfenolD));
                _commandChat?.AddLogMessage("[color=#88ff88]Queued magnetostrictive acoustic pump placement.[/color]");
                return true;

            case "drive":
                if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float amps))
                {
                    float freqHz = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFreq)
                        ? parsedFreq
                        : float.NaN;
                    uint id = parts.Length >= 5 && uint.TryParse(parts[4], out uint parsedId) ? parsedId : 0u;
                    _pendingMagnetoPumpRequests.Enqueue(new MagnetoPumpCommandRequest(
                        id == 0u ? MagnetoPumpCommandKind.SetGlobalScale : MagnetoPumpCommandKind.SetDrive,
                        id,
                        SVector3.Zero,
                        amps,
                        freqHz,
                        MagnetostrictiveAlloyMode.TerfenolD));
                    _commandChat?.AddLogMessage($"[color=#88ff88]Queued magnetostrictive pump drive update ({amps:F2}).[/color]");
                    return true;
                }
                break;

            case "reset":
                _pendingMagnetoPumpRequests.Enqueue(new MagnetoPumpCommandRequest(
                    MagnetoPumpCommandKind.Reset,
                    0u,
                    SVector3.Zero,
                    0.0f,
                    0.0f,
                    MagnetostrictiveAlloyMode.TerfenolD));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued magnetostrictive acoustic pumps reset.[/color]");
                return true;
        }

        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /magnetopump [status|place|drive <amps|scale> [freqHz] [id]|reset][/color]");
        return true;
    }

    private void ApplyMagnetoPumpCommand(MagnetoPumpCommandRequest req)
    {
        if (_magnetoPumpEngine == null) return;
        switch (req.Kind)
        {
            case MagnetoPumpCommandKind.Place:
                _magnetoPumpEngine.RegisterPump(
                    req.Position,
                    SVector3.UnitY,
                    req.CurrentAmps,
                    req.FrequencyHz,
                    req.AlloyMode);
                break;
            case MagnetoPumpCommandKind.SetDrive:
                _magnetoPumpEngine.TrySetDrive(req.NodeId, req.CurrentAmps, req.FrequencyHz);
                break;
            case MagnetoPumpCommandKind.SetGlobalScale:
                _magnetoPumpEngine.SetGlobalDriveScale(req.CurrentAmps);
                break;
            case MagnetoPumpCommandKind.Reset:
                _magnetoPumpEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralMagnetoPumpAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureMagnetoPumpVisualRoot()
    {
        if (_magnetoPumpRoot == null)
        {
            _magnetoPumpRoot = new Node3D { Name = "MagnetostrictiveAcousticPumpsRoot" };
            AddChild(_magnetoPumpRoot);
        }

        _magnetoDriverBarrelMesh ??= BuildCwDriverBarrelArrayMesh(0.22f, 0.62f, 12);
        _magnetoAcousticHornMesh ??= BuildCwAcousticHornArrayMesh(0.14f, 0.38f, 0.58f, 12);

        _magnetoMatStandby ??= MakeMagnetoMaterial(new GColor(0.26f, 0.32f, 0.38f), 0.1f);
        _magnetoMatPumping ??= MakeMagnetoMaterial(new GColor(0.16f, 0.72f, 0.90f), 0.6f);
        _magnetoMatResonant ??= MakeMagnetoMaterial(new GColor(0.24f, 0.95f, 0.64f), 0.95f);
        _magnetoMatCavitating ??= MakeMagnetoMaterial(new GColor(0.92f, 0.32f, 0.84f), 1.05f);
        _magnetoMatCurieDerated ??= MakeMagnetoMaterial(new GColor(0.96f, 0.25f, 0.14f), 1.15f);
        _magnetoMatHornBrass ??= MakeMagnetoMaterial(new GColor(0.84f, 0.66f, 0.32f), 0.0f);
    }

    private void EnsureMagnetoPumpNodeVisual(int idx)
    {
        if (_magnetoNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"MagnetoPump_{idx}" };
        _magnetoPumpRoot!.AddChild(nodeRoot);

        var driver = new MeshInstance3D
        {
            Name = "DriverBarrel",
            Mesh = _magnetoDriverBarrelMesh,
            MaterialOverride = _magnetoMatStandby
        };
        nodeRoot.AddChild(driver);

        var horn = new MeshInstance3D
        {
            Name = "AcousticHorn",
            Mesh = _magnetoAcousticHornMesh,
            MaterialOverride = _magnetoMatHornBrass,
            Position = new GVector3(0.0f, 0.62f, 0.0f)
        };
        nodeRoot.AddChild(horn);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.75f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.85f, 0.95f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _magnetoNodeRoots[idx] = nodeRoot;
        _magnetoDriverMeshes[idx] = driver;
        _magnetoHornMeshes[idx] = horn;
        _magnetoNodeLabels[idx] = label;
        _lastRenderedMagnetoStatus[idx] = (MagnetostrictivePumpStatus)255;
    }

    private StandardMaterial3D? SelectMagnetoPumpMaterial(MagnetostrictivePumpStatus status) => status switch
    {
        MagnetostrictivePumpStatus.Pumping => _magnetoMatPumping,
        MagnetostrictivePumpStatus.ResonantPeak => _magnetoMatResonant,
        MagnetostrictivePumpStatus.Cavitating => _magnetoMatCavitating,
        MagnetostrictivePumpStatus.CurieDerated => _magnetoMatCurieDerated,
        _ => _magnetoMatStandby
    };

    private static StandardMaterial3D MakeMagnetoMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.78f,
        Roughness = 0.28f,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildCwDriverBarrelArrayMesh(float radius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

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

            // Side quad (CW winding for Godot CullModeEnum.Back)
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(t0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);

            st.SetNormal(new GVector3(MathF.Cos(a0), 0.0f, MathF.Sin(a0)));
            st.AddVertex(b0);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(t1);
            st.SetNormal(new GVector3(MathF.Cos(a1), 0.0f, MathF.Sin(a1)));
            st.AddVertex(b1);

            // Top cap (CW when viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);

            // Bottom cap (CW when viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildCwAcousticHornArrayMesh(
        float throatRadius,
        float mouthRadius,
        float height,
        int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float slope = (mouthRadius - throatRadius) / MathF.Max(1e-4f, height);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0);
            float s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1);
            float s1 = MathF.Sin(a1);

            var b0 = new GVector3(c0 * throatRadius, 0.0f, s0 * throatRadius);
            var b1 = new GVector3(c1 * throatRadius, 0.0f, s1 * throatRadius);
            var t0 = new GVector3(c0 * mouthRadius, height, s0 * mouthRadius);
            var t1 = new GVector3(c1 * mouthRadius, height, s1 * mouthRadius);

            var n0 = new GVector3(c0, -slope, s0).Normalized();
            var n1 = new GVector3(c1, -slope, s1).Normalized();

            // Flared exterior wall (CW winding for Godot CullModeEnum.Back)
            st.SetNormal(n0);
            st.AddVertex(b0);
            st.SetNormal(n0);
            st.AddVertex(t0);
            st.SetNormal(n1);
            st.AddVertex(t1);

            st.SetNormal(n0);
            st.AddVertex(b0);
            st.SetNormal(n1);
            st.AddVertex(t1);
            st.SetNormal(n1);
            st.AddVertex(b1);

            // Mouth cap (CW when viewed from +Y)
            st.SetNormal(GVector3.Up);
            st.AddVertex(new GVector3(0.0f, height, 0.0f));
            st.SetNormal(GVector3.Up);
            st.AddVertex(t1);
            st.SetNormal(GVector3.Up);
            st.AddVertex(t0);

            // Throat cap (CW when viewed from -Y)
            st.SetNormal(GVector3.Down);
            st.AddVertex(new GVector3(0.0f, 0.0f, 0.0f));
            st.SetNormal(GVector3.Down);
            st.AddVertex(b0);
            st.SetNormal(GVector3.Down);
            st.AddVertex(b1);
        }

        return st.Commit();
    }
}
