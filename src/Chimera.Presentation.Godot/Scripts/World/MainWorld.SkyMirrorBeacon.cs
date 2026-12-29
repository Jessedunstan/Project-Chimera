using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Telemetry;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for <see cref="SkyMirrorBeaconEngine"/>.
/// Couples Fortress, Skyship/Airship, and Hero receivers to real <see cref="VoxelWorld"/> RF occlusion,
/// exposes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders sculpted micro-voxel
/// beacon pylons via <see cref="VoxelToolMeshBuilder"/> + <see cref="Label3D"/>, and handles <c>/skymirror</c>.
/// </summary>
public partial class MainWorld
{
    public const uint FortressReceiverId = 1u;
    public const uint SkyshipReceiverId = 2u;
    public const uint HeroReceiverId = 3u;

    private enum SkyMirrorBeaconRequestKind : byte
    {
        AddBeacon = 0,
        ToggleBeacon = 1
    }

    private readonly record struct SkyMirrorBeaconRequest(
        SkyMirrorBeaconRequestKind Kind,
        uint BeaconId,
        SVector3 Position,
        float TransmitPowerW,
        float FrequencyHz,
        bool StampVoxelPad);

    public sealed class SkyMirrorBeaconSnapshotFrame
    {
        public readonly SkyMirrorBeaconNode[] Beacons = new SkyMirrorBeaconNode[SkyMirrorBeaconEngine.DefaultMaxBeacons];
        public readonly BeaconReceiverState[] Receivers = new BeaconReceiverState[SkyMirrorBeaconEngine.DefaultMaxReceivers];
        public int BeaconCount;
        public int ReceiverCount;
        public ulong MicroTickIndex;
        public bool Initialized;
    }

    private readonly object _skyMirrorBeaconLock = new();
    private readonly SkyMirrorBeaconEngine _skyMirrorBeaconEngine = new();
    private readonly ConcurrentQueue<SkyMirrorBeaconRequest> _pendingSkyMirrorBeaconRequests = new();
    private readonly SkyMirrorBeaconSnapshotFrame[] _skyMirrorBeaconSnapshotBuffers =
    {
        new SkyMirrorBeaconSnapshotFrame(),
        new SkyMirrorBeaconSnapshotFrame()
    };
    private DoubleBufferedSnapshot<SkyMirrorBeaconSnapshotFrame>? _skyMirrorBeaconSnapshotBuffer;
    private int _skyMirrorBeaconSnapshotBufIdx;
    private bool _skyMirrorBeaconInitialized;
    private uint _nextCustomBeaconId = 100u;
    private SVector3[] _orbitalBaseOffsets = Array.Empty<SVector3>();

    // Main-thread procedural micro-voxel visuals (0B steady-state GC)
    private Node3D? _skyMirrorBeaconRoot;
    private ArrayMesh? _skyMirrorBeaconPylonMesh;
    private readonly MeshInstance3D?[] _skyMirrorBeaconMeshes = new MeshInstance3D?[SkyMirrorBeaconEngine.DefaultMaxBeacons];
    private readonly StandardMaterial3D?[] _skyMirrorBeaconMats = new StandardMaterial3D?[SkyMirrorBeaconEngine.DefaultMaxBeacons];
    private readonly Label3D?[] _skyMirrorBeaconLabels = new Label3D?[SkyMirrorBeaconEngine.DefaultMaxBeacons];
    private Label3D? _fortressTelemetryLabel;
    private Label3D? _skyshipTelemetryLabel;
    private ulong _lastBeaconLabelRefreshTick = ulong.MaxValue;

    /// <summary>Lock-free latest published orbital beacon &amp; receiver telemetry snapshot.</summary>
    public SkyMirrorBeaconSnapshotFrame LatestSkyMirrorBeaconSnapshot =>
        _skyMirrorBeaconSnapshotBuffer?.Current ?? _skyMirrorBeaconSnapshotBuffers[0];

    /// <summary>
    /// Startup hook (`_Ready`): initializes the orbital &amp; surface beacon constellation relative to
    /// procedural world terrain and registers Fortress, Skyship, and Hero telemetry receivers.
    /// </summary>
    public void InitSkyMirrorBeacon()
    {
        _skyMirrorBeaconSnapshotBuffer ??= new DoubleBufferedSnapshot<SkyMirrorBeaconSnapshotFrame>(_skyMirrorBeaconSnapshotBuffers[0]);

        float surfBase = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(_shelterCenterPos.X + 18f), (int)MathF.Floor(_shelterCenterPos.Z + 16f))
            : _shelterCenterPos.Y;

        SVector3 center = new(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
        _orbitalBaseOffsets = new[]
        {
            new SVector3(85.0f, 95.0f, -65.0f),
            new SVector3(-85.0f, 115.0f, -55.0f),
            new SVector3(12.0f, 75.0f, 92.0f)
        };

        lock (_skyMirrorBeaconLock)
        {
            _skyMirrorBeaconEngine.RegisterBeacon(1u, new SVector3(center.X + 18.0f, surfBase + 1.0f, center.Z + 16.0f), 4500.0f, 2.40e9f, 0.0f, true);
            _skyMirrorBeaconEngine.RegisterBeacon(2u, center + _orbitalBaseOffsets[0], 9000.0f, 2.42e9f, 0.8f, true);
            _skyMirrorBeaconEngine.RegisterBeacon(3u, center + _orbitalBaseOffsets[1], 9500.0f, 2.44e9f, 1.6f, true);
            _skyMirrorBeaconEngine.RegisterBeacon(4u, center + _orbitalBaseOffsets[2], 8500.0f, 2.46e9f, 2.4f, true);

            _skyMirrorBeaconEngine.RegisterReceiver(FortressReceiverId, center + new SVector3(0.5f, 2.0f, 0.5f));
            _skyMirrorBeaconEngine.RegisterReceiver(SkyshipReceiverId, ResolveLiveSkyshipPosition(center));
            _skyMirrorBeaconEngine.RegisterReceiver(HeroReceiverId, center + new SVector3(0.0f, 1.2f, 0.0f));

            _skyMirrorBeaconEngine.Tick(0UL, _voxelWorld);
            PublishSkyMirrorBeaconSnapshotLocked(0UL);
        }

        _skyMirrorBeaconInitialized = true;
    }

    /// <summary>
    /// 60Hz simulation worker hook: updates Skyship/Airship, Fortress, and Hero receiver positions,
    /// raymarches <see cref="VoxelWorld"/> RF line-of-sight occlusion, and publishes a lock-free snapshot.
    /// </summary>
    public void StepSkyMirrorBeacon(ulong microTick)
    {
        if (!_skyMirrorBeaconInitialized)
        {
            InitSkyMirrorBeacon();
        }

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        SVector3 center = new(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z);
        SVector3 skyshipPos = ResolveLiveSkyshipPosition(center);
        double simTimeSec = microTick * (double)SimulationConstants.FixedMicroDeltaTime;
        float orbitTheta = (float)(simTimeSec * 0.03);
        float cosO = MathF.Cos(orbitTheta);
        float sinO = MathF.Sin(orbitTheta);

        lock (_skyMirrorBeaconLock)
        {
            DrainSkyMirrorBeaconRequestsLocked();

            // Deterministic orbital precession for high-altitude relay beacons 2..4
            for (int i = 0; i < _orbitalBaseOffsets.Length; i++)
            {
                SVector3 baseOff = _orbitalBaseOffsets[i];
                SVector3 orbPos = new(
                    center.X + (baseOff.X * cosO) - (baseOff.Z * sinO),
                    center.Y + baseOff.Y,
                    center.Z + (baseOff.X * sinO) + (baseOff.Z * cosO));
                _skyMirrorBeaconEngine.UpdateBeaconPosition((uint)(i + 2), orbPos);
            }

            _skyMirrorBeaconEngine.UpdateReceiverPosition(FortressReceiverId, center + new SVector3(0.5f, 2.0f, 0.5f));
            _skyMirrorBeaconEngine.UpdateReceiverPosition(SkyshipReceiverId, skyshipPos);
            _skyMirrorBeaconEngine.UpdateReceiverPosition(HeroReceiverId, heroPos + new SVector3(0.0f, 1.2f, 0.0f));

            _skyMirrorBeaconEngine.Tick(microTick, _voxelWorld);
            PublishSkyMirrorBeaconSnapshotLocked(microTick);
        }
    }

    /// <summary>
    /// Frame presentation hook (`_Process`): renders real micro-voxel beacon pylons via
    /// <see cref="VoxelToolMeshBuilder"/> + <see cref="Label3D"/> live telemetry.
    /// </summary>
    public void RenderSkyMirrorBeacon()
    {
        if (!_skyMirrorBeaconInitialized || _skyMirrorBeaconSnapshotBuffer == null) return;
        SkyMirrorBeaconSnapshotFrame snap = _skyMirrorBeaconSnapshotBuffer.Current;
        if (!snap.Initialized) return;

        EnsureSkyMirrorBeaconVisuals();
        bool refreshLabels = _lastBeaconLabelRefreshTick == ulong.MaxValue || (snap.MicroTickIndex - _lastBeaconLabelRefreshTick) >= 15UL;
        if (refreshLabels) _lastBeaconLabelRefreshTick = snap.MicroTickIndex;

        for (int i = 0; i < SkyMirrorBeaconEngine.DefaultMaxBeacons; i++)
        {
            MeshInstance3D? mesh = _skyMirrorBeaconMeshes[i];
            StandardMaterial3D? mat = _skyMirrorBeaconMats[i];
            Label3D? label = _skyMirrorBeaconLabels[i];
            if (mesh == null || mat == null || label == null) continue;

            if (i >= snap.BeaconCount)
            {
                mesh.Visible = false;
                label.Visible = false;
                continue;
            }

            ref readonly SkyMirrorBeaconNode tx = ref snap.Beacons[i];
            mesh.Visible = true;
            label.Visible = true;
            mesh.Position = new GVector3(tx.Position.X, tx.Position.Y, tx.Position.Z);
            label.Position = new GVector3(tx.Position.X, tx.Position.Y + 2.8f, tx.Position.Z);

            float pulse = tx.IsActive ? 0.55f + (0.45f * MathF.Sin(tx.PhaseRad)) : 0.05f;
            mat.Emission = tx.IsActive ? new GColor(0.20f, 0.85f, 1.0f) : new GColor(0.35f, 0.12f, 0.12f);
            mat.EmissionEnergyMultiplier = pulse * 1.6f;

            if (refreshLabels)
            {
                string stateText = tx.IsActive ? "ACTIVE" : "OFFLINE";
                label.Text = $"AETHER-BEAM #{tx.BeaconId} [{stateText}]\n{tx.TransmitPowerW:F0} gleam | {tx.FrequencyHz * 1e-9f:F2} glint | arc={tx.PhaseRad:F2}";
                label.Modulate = tx.IsActive ? new GColor(0.45f, 0.95f, 1.0f) : new GColor(0.75f, 0.45f, 0.45f);
            }
        }

        UpdateReceiverTelemetryLabel(_fortressTelemetryLabel, snap, FortressReceiverId, "Watchtower", refreshLabels);
        UpdateReceiverTelemetryLabel(_skyshipTelemetryLabel, snap, SkyshipReceiverId, "Sky-Galley", refreshLabels);
    }

    /// <summary>
    /// Command Chat handler for <c>/skymirror</c> (`status`, `place`, `toggle`, `triangulate`, `help`).
    /// </summary>
    public bool TryHandleSkyMirrorBeaconCommand(string verb, string[] parts)
    {
        if (!string.Equals(verb, "/skymirror", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        return HandleSkyMirrorBeaconCommand(parts);
    }

    /// <summary>Executes <c>/skymirror</c> subcommands on the Command Chat.</summary>
    public bool HandleSkyMirrorBeaconCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";

        switch (sub)
        {
            case "status":
            {
                SkyMirrorBeaconSnapshotFrame snap = LatestSkyMirrorBeaconSnapshot;
                if (!snap.Initialized)
                {
                    _commandChat?.AddLogMessage("[color=#ffcc80]📡 Sky Mirror Beacon:[/color] not yet initialized.");
                    return true;
                }

                _commandChat?.AddLogMessage($"[color=#4fc3f7]📡 Sky Mirror Beacon:[/color] {snap.BeaconCount} aether-beams, {snap.ReceiverCount} wayfinders @ tick {snap.MicroTickIndex}");
                for (int r = 0; r < snap.ReceiverCount; r++)
                {
                    ref readonly BeaconReceiverState rx = ref snap.Receivers[r];
                    float errM = rx.IsLocked ? SVector3.Distance(rx.Position, rx.TriangulatedPos) : float.NaN;
                    string lockTag = rx.IsLocked ? $"LOCKED→B#{rx.LockedBeaconId}" : "OCCLUDED/UNLOCKED";
                    _commandChat?.AddLogMessage(
                        $"[color=#b3e5fc]  Wayfinder #{rx.ReceiverId}:[/color] {lockTag} | Clarity={rx.SnrDb:F1} | Gleam={rx.SignalStrength01:F2} | Bind={rx.PhaseLockQuality01:F2} | Err={errM:F2}m");
                }
                return true;
            }

            case "place":
            case "add":
            {
                SVector3 targetPos;
                float powerW = 6000.0f;
                if (parts.Length >= 5 &&
                    float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                    float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float pz))
                {
                    targetPos = new SVector3(px, py, pz);
                }
                else
                {
                    SVector3 heroPos;
                    lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                    int hx = (int)MathF.Floor(heroPos.X + 2.0f);
                    int hz = (int)MathF.Floor(heroPos.Z);
                    float sy = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(hx, hz) + 1.0f : heroPos.Y;
                    targetPos = new SVector3(hx + 0.5f, sy, hz + 0.5f);
                    if (parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float customPwr))
                    {
                        powerW = MathF.Max(100.0f, customPwr);
                    }
                }

                uint id = _nextCustomBeaconId++;
                _pendingSkyMirrorBeaconRequests.Enqueue(new SkyMirrorBeaconRequest(
                    SkyMirrorBeaconRequestKind.AddBeacon, id, targetPos, powerW, 2.45e9f, StampVoxelPad: true));
                _commandChat?.AddLogMessage($"[color=#00e676]📡 Aether-Beam #{id} queued[/color] at ({targetPos.X:F1}, {targetPos.Y:F1}, {targetPos.Z:F1}), {powerW:F0} gleam.");
                return true;
            }

            case "toggle":
            {
                uint id = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : 1u;
                _pendingSkyMirrorBeaconRequests.Enqueue(new SkyMirrorBeaconRequest(
                    SkyMirrorBeaconRequestKind.ToggleBeacon, id, SVector3.Zero, 0.0f, 0.0f, StampVoxelPad: false));
                _commandChat?.AddLogMessage($"[color=#ffd54f]📡 Aether-Beam #{id}[/color] active state toggle queued.");
                return true;
            }

            case "triangulate":
            {
                uint rxId = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedRx) ? parsedRx : SkyshipReceiverId;
                bool ok;
                SVector3 est;
                BeaconReceiverState rxState = default;
                lock (_skyMirrorBeaconLock)
                {
                    ok = _skyMirrorBeaconEngine.TryTriangulateReceiver(rxId, out est);
                    _skyMirrorBeaconEngine.TryGetReceiver(rxId, out rxState);
                }

                if (ok)
                {
                    float err = SVector3.Distance(est, rxState.Position);
                    _commandChat?.AddLogMessage(
                        $"[color=#00e676]📐 Wayfinder #{rxId}:[/color] Est=({est.X:F2}, {est.Y:F2}, {est.Z:F2}) | True=({rxState.Position.X:F2}, {rxState.Position.Y:F2}, {rxState.Position.Z:F2}) | Δ={err:F3}m");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ff8a65]📐 Wayfinder #{rxId} failed[/color] (occluded or faint beam: Clarity={rxState.SnrDb:F1}).");
                }
                return true;
            }

            default:
                _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /skymirror status | /skymirror place [powerW | x y z] | /skymirror toggle <id> | /skymirror triangulate <rxId>");
                return true;
        }
    }

    private SVector3 ResolveLiveSkyshipPosition(SVector3 fallbackCenter)
    {
        if (TryGetCd5To10CollisionSnapshot(out var cdSnap) && cdSnap != null)
        {
            return cdSnap.AirshipPos;
        }
        if (_publishedSkyIslandPose.TryRead(out var skyPose) && skyPose.CenterOfMass.LengthSquared() > 1e-4f)
        {
            return skyPose.CenterOfMass;
        }
        return fallbackCenter + new SVector3(-26.0f, 42.0f, -28.0f);
    }

    private void DrainSkyMirrorBeaconRequestsLocked()
    {
        while (_pendingSkyMirrorBeaconRequests.TryDequeue(out SkyMirrorBeaconRequest req))
        {
            switch (req.Kind)
            {
                case SkyMirrorBeaconRequestKind.AddBeacon:
                    _skyMirrorBeaconEngine.RegisterBeacon(req.BeaconId, req.Position, req.TransmitPowerW, req.FrequencyHz, 0.0f, true);
                    if (req.StampVoxelPad && _voxelWorld != null)
                    {
                        int bx = (int)MathF.Floor(req.Position.X);
                        int by = (int)MathF.Floor(req.Position.Y);
                        int bz = (int)MathF.Floor(req.Position.Z);
                        _voxelWorld.SetVoxel(bx, by - 1, bz, CoreVoxel.CreateArchitectural(MaterialId.MetalSteel));
                        RequestRemesh(RemeshWriter.Construction);
                    }
                    break;

                case SkyMirrorBeaconRequestKind.ToggleBeacon:
                    if (_skyMirrorBeaconEngine.TryGetBeacon(req.BeaconId, out SkyMirrorBeaconNode current))
                    {
                        _skyMirrorBeaconEngine.SetBeaconActive(req.BeaconId, !current.IsActive);
                    }
                    break;
            }
        }
    }

    private void PublishSkyMirrorBeaconSnapshotLocked(ulong microTick)
    {
        _skyMirrorBeaconSnapshotBufIdx ^= 1;
        SkyMirrorBeaconSnapshotFrame frame = _skyMirrorBeaconSnapshotBuffers[_skyMirrorBeaconSnapshotBufIdx];

        ReadOnlySpan<SkyMirrorBeaconNode> beacons = _skyMirrorBeaconEngine.Beacons;
        int bCount = Math.Min(beacons.Length, SkyMirrorBeaconEngine.DefaultMaxBeacons);
        for (int i = 0; i < bCount; i++) frame.Beacons[i] = beacons[i];
        frame.BeaconCount = bCount;

        ReadOnlySpan<BeaconReceiverState> receivers = _skyMirrorBeaconEngine.Receivers;
        int rCount = Math.Min(receivers.Length, SkyMirrorBeaconEngine.DefaultMaxReceivers);
        for (int i = 0; i < rCount; i++) frame.Receivers[i] = receivers[i];
        frame.ReceiverCount = rCount;

        frame.MicroTickIndex = microTick;
        frame.Initialized = true;
        _skyMirrorBeaconSnapshotBuffer?.Publish(frame);
    }

    private void EnsureSkyMirrorBeaconVisuals()
    {
        if (_skyMirrorBeaconRoot != null && IsInstanceValid(_skyMirrorBeaconRoot)) return;

        _skyMirrorBeaconRoot = new Node3D { Name = "SkyMirrorBeaconRoot" };
        AddChild(_skyMirrorBeaconRoot);
        _skyMirrorBeaconPylonMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildBeaconPylonMicroVoxels());

        for (int i = 0; i < SkyMirrorBeaconEngine.DefaultMaxBeacons; i++)
        {
            var mat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new GColor(0.20f, 0.85f, 1.0f),
                EmissionEnergyMultiplier = 0.8f,
                Metallic = 0.35f,
                Roughness = 0.40f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            var mesh = new MeshInstance3D
            {
                Name = $"SkyMirrorBeaconPylon_{i}",
                Mesh = _skyMirrorBeaconPylonMesh,
                MaterialOverride = mat,
                Visible = false
            };
            var label = new Label3D
            {
                Name = $"SkyMirrorBeaconLabel_{i}",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.012f,
                FontSize = 24,
                OutlineSize = 4,
                NoDepthTest = false,
                Visible = false
            };
            _skyMirrorBeaconMats[i] = mat;
            _skyMirrorBeaconMeshes[i] = mesh;
            _skyMirrorBeaconLabels[i] = label;
            _skyMirrorBeaconRoot.AddChild(mesh);
            _skyMirrorBeaconRoot.AddChild(label);
        }

        _fortressTelemetryLabel = CreateReceiverLabel("FortressReceiverTelemetry");
        _skyshipTelemetryLabel = CreateReceiverLabel("SkyshipReceiverTelemetry");
        _skyMirrorBeaconRoot.AddChild(_fortressTelemetryLabel);
        _skyMirrorBeaconRoot.AddChild(_skyshipTelemetryLabel);
    }

    private static Label3D CreateReceiverLabel(string name) => new()
    {
        Name = name,
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
        PixelSize = 0.011f,
        FontSize = 22,
        OutlineSize = 4,
        Visible = false
    };

    private static void UpdateReceiverTelemetryLabel(
        Label3D? label,
        SkyMirrorBeaconSnapshotFrame snap,
        uint receiverId,
        string prefix,
        bool refreshText)
    {
        if (label == null) return;
        for (int i = 0; i < snap.ReceiverCount; i++)
        {
            ref readonly BeaconReceiverState rx = ref snap.Receivers[i];
            if (rx.ReceiverId != receiverId) continue;

            label.Visible = true;
            label.Position = new GVector3(rx.Position.X, rx.Position.Y + 2.4f, rx.Position.Z);
            if (refreshText)
            {
                string lockStr = rx.IsLocked ? $"LOCK B#{rx.LockedBeaconId}" : "OCCLUDED";
                label.Text = $"{prefix} [{lockStr}]\nClarity {rx.SnrDb:F1} | Gleam {rx.SignalStrength01 * 100f:F0}% | Bind {rx.PhaseLockQuality01 * 100f:F0}%";
                label.Modulate = rx.IsLocked ? new GColor(0.30f, 0.96f, 0.62f) : new GColor(0.98f, 0.52f, 0.30f);
            }
            return;
        }
        label.Visible = false;
    }

    private static ToolMicroVoxel[] BuildBeaconPylonMicroVoxels() => new[]
    {
        new ToolMicroVoxel(new SVector3(0.0f, 0.125f, 0.0f), new SVector3(0.75f, 0.25f, 0.75f), VoxelToolModelGenerator.SteelShadow, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.375f, 0.0f), new SVector3(0.50f, 0.25f, 0.50f), VoxelToolModelGenerator.SteelMidTone, MaterialId.MetalSteel),
        new ToolMicroVoxel(new SVector3(0.0f, 0.950f, 0.0f), new SVector3(0.18f, 0.90f, 0.18f), VoxelToolModelGenerator.BronzeBody, MaterialId.MetalCopper),
        new ToolMicroVoxel(new SVector3(0.0f, 1.500f, 0.0f), new SVector3(0.46f, 0.14f, 0.46f), VoxelToolModelGenerator.BronzeHighlight, MaterialId.MetalGold),
        new ToolMicroVoxel(new SVector3(0.0f, 1.750f, 0.0f), new SVector3(0.22f, 0.32f, 0.22f), 0xFF4AE6FFu, MaterialId.GemCrystal),
        new ToolMicroVoxel(new SVector3(0.0f, 2.100f, 0.0f), new SVector3(0.08f, 0.42f, 0.08f), VoxelToolModelGenerator.SteelHighlight, MaterialId.MetalSteel)
    };
}
