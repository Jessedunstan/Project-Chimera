using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreSpbFrame = Chimera.Core.Physics.StarlightPrismaticBeaconSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="StarlightPrismaticBeaconEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, renders CW-wound procedural
/// <see cref="ArrayMesh"/> stone-runed plinths, rotating faceted moonstone crowns, and split prismatic
/// ward beams (strict <see cref="BaseMaterial3D.CullModeEnum.Back"/>, zero BoxMesh/SphereMesh/CylinderMesh),
/// displays per-beacon <see cref="Label3D"/> ward telemetry, exposes an F3 debug line, and handles
/// <c>/starbeacon [status|place|tune|aim|pulse|dusk|reset]</c>.
/// </summary>
public partial class MainWorld
{
    private enum SpbCommandKind : byte
    {
        Place = 0,
        Tune = 1,
        Aim = 2,
        Pulse = 3,
        SetDuskBias = 4,
        Reset = 5
    }

    private readonly record struct SpbCommandRequest(
        SpbCommandKind Kind,
        uint NodeId,
        SVector3 Vec,
        float FloatA,
        float FloatB,
        int IntVal);

    private readonly object _spbLock = new();
    private StarlightPrismaticBeaconEngine? _spbEngine;
    private DoubleBufferedSnapshot<StarlightPrismaticBeaconSnapshotBuffer>? _spbSnapshotBuffer;
    private StarlightPrismaticBeaconSnapshotBuffer? _spbBackBufferA;
    private StarlightPrismaticBeaconSnapshotBuffer? _spbBackBufferB;
    private bool _spbUseBufferA = true;
    private readonly ConcurrentQueue<SpbCommandRequest> _pendingSpbRequests = new();
    private bool _spbInitialized;

    private Node3D? _spbRoot;
    private ArrayMesh? _spbPlinthMesh;
    private ArrayMesh? _spbCrystalMesh;
    private ArrayMesh? _spbRayMesh;

    private StandardMaterial3D? _spbMatPlinth;
    private StandardMaterial3D? _spbMatDormant;
    private StandardMaterial3D? _spbMatAligned;
    private StandardMaterial3D? _spbMatPrismaticSplit;
    private StandardMaterial3D? _spbMatDuskAttenuated;
    private StandardMaterial3D? _spbMatOccluded;
    private StandardMaterial3D? _spbMatSporePurge;

    private StandardMaterial3D? _spbRayMatSilver;
    private StandardMaterial3D? _spbRayMatCerulean;
    private StandardMaterial3D? _spbRayMatViolet;
    private StandardMaterial3D? _spbRayMatAmber;
    private StandardMaterial3D? _spbRayMatOccluded;

    private readonly Node3D?[] _spbNodeRoots = new Node3D?[StarlightPrismaticBeaconEngine.MaxBeacons];
    private readonly MeshInstance3D?[] _spbPlinthMeshes = new MeshInstance3D?[StarlightPrismaticBeaconEngine.MaxBeacons];
    private readonly MeshInstance3D?[] _spbCrystalMeshes = new MeshInstance3D?[StarlightPrismaticBeaconEngine.MaxBeacons];
    private readonly Label3D?[] _spbNodeLabels = new Label3D?[StarlightPrismaticBeaconEngine.MaxBeacons];
    private readonly StarlightBeaconStatus[] _lastRenderedSpbStatus =
        new StarlightBeaconStatus[StarlightPrismaticBeaconEngine.MaxBeacons];

    private readonly MeshInstance3D?[] _spbRayMeshes = new MeshInstance3D?[StarlightPrismaticBeaconEngine.MaxTotalRays];
    private readonly PrismaticFacetBand[] _lastRenderedSpbRayBand =
        new PrismaticFacetBand[StarlightPrismaticBeaconEngine.MaxTotalRays];
    private readonly byte[] _lastRenderedSpbRayOccluded =
        new byte[StarlightPrismaticBeaconEngine.MaxTotalRays];

    private ulong _lastSpbLabelRefreshTick = ulong.MaxValue;

    public DoubleBufferedSnapshot<StarlightPrismaticBeaconSnapshotBuffer>? StarlightPrismaticBeaconSnapshotBuffer =>
        _spbSnapshotBuffer;

    public StarlightPrismaticBeaconSnapshotBuffer? LatestStarlightPrismaticBeaconSnapshot =>
        _spbSnapshotBuffer?.Current;

    public void InitializeStarlightPrismaticBeacons()
    {
        SVector3 anchorA = ResolveProceduralSpbAnchor(_shelterCenterPos.X + 8.0f, _shelterCenterPos.Z - 11.0f);
        SVector3 anchorB = ResolveProceduralSpbAnchor(_shelterCenterPos.X + 13.0f, _shelterCenterPos.Z - 9.0f);

        lock (_spbLock)
        {
            _spbEngine ??= new StarlightPrismaticBeaconEngine();
            _spbEngine.Reset();
            _spbEngine.AttachFluxBus(_causalFluxBus);
            _spbEngine.AttachUnifiedField(_unifiedPotentialField);

            _spbEngine.RegisterBeacon(
                anchorA,
                SVector3.Normalize(new SVector3(0.85f, -0.10f, 0.50f)),
                lensApertureMeters: 0.85f,
                crystalCutAngleRad: 0.28f,
                facetCount: 3);
            _spbEngine.RegisterBeacon(
                anchorB,
                SVector3.Normalize(new SVector3(-0.65f, -0.18f, 0.72f)),
                lensApertureMeters: 1.05f,
                crystalCutAngleRad: 0.34f,
                facetCount: 4);

            _spbEngine.Step(0UL, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            _spbBackBufferA ??= new StarlightPrismaticBeaconSnapshotBuffer();
            _spbBackBufferB ??= new StarlightPrismaticBeaconSnapshotBuffer();
            _spbSnapshotBuffer ??= new DoubleBufferedSnapshot<StarlightPrismaticBeaconSnapshotBuffer>(_spbBackBufferA);
            _spbEngine.CaptureSnapshot(_spbBackBufferB);
            _spbSnapshotBuffer.Publish(_spbBackBufferB);
            _spbUseBufferA = true;
            _spbInitialized = true;
        }
    }

    public void StepStarlightPrismaticBeacons(ulong microTick)
    {
        if (!_spbInitialized)
        {
            InitializeStarlightPrismaticBeacons();
        }

        lock (_spbLock)
        {
            if (_spbEngine == null || _spbSnapshotBuffer == null) return;

            while (_pendingSpbRequests.TryDequeue(out var req))
            {
                ApplySpbCommand(req);
            }

            _spbEngine.Step(microTick, _voxelWorld, _causalFluxBus, _unifiedPotentialField);

            var targetBuf = _spbUseBufferA ? _spbBackBufferA! : _spbBackBufferB!;
            _spbUseBufferA = !_spbUseBufferA;
            _spbEngine.CaptureSnapshot(targetBuf);
            _spbSnapshotBuffer.Publish(targetBuf);
        }
    }

    public void UpdateStarlightPrismaticBeaconsPresentation()
    {
        var snap = _spbSnapshotBuffer?.Current;
        if (snap == null) return;

        EnsureSpbVisualRoot();
        if (_spbRoot == null || _spbPlinthMesh == null || _spbCrystalMesh == null || _spbRayMesh == null)
        {
            return;
        }

        bool refreshLabels = _lastSpbLabelRefreshTick == ulong.MaxValue ||
                             snap.Frame.MicroTickIndex - _lastSpbLabelRefreshTick >= 15UL;
        if (refreshLabels)
        {
            _lastSpbLabelRefreshTick = snap.Frame.MicroTickIndex;
        }

        for (int i = 0; i < StarlightPrismaticBeaconEngine.MaxBeacons; i++)
        {
            bool active = i < snap.BeaconCount && snap.Beacons[i].IsActive != 0;
            if (!active)
            {
                if (_spbNodeRoots[i] != null) _spbNodeRoots[i]!.Visible = false;
                continue;
            }

            ref readonly var beacon = ref snap.Beacons[i];
            EnsureSpbBeaconVisual(i);
            var root = _spbNodeRoots[i]!;
            root.Visible = true;
            root.GlobalPosition = new GVector3(beacon.Position.X, beacon.Position.Y, beacon.Position.Z);

            var crystal = _spbCrystalMeshes[i]!;
            if (_lastRenderedSpbStatus[i] != beacon.Status)
            {
                crystal.MaterialOverride = SelectSpbBeaconMaterial(beacon.Status);
                _lastRenderedSpbStatus[i] = beacon.Status;
            }

            float aimYaw = MathF.Atan2(beacon.PrimaryAimDirection.X, beacon.PrimaryAimDirection.Z);
            float phaseSpin = snap.Frame.GlobalMoonstonePhaseRad * 0.5f;
            crystal.Rotation = new GVector3(beacon.CrystalCutAngleRad * 0.35f, aimYaw + phaseSpin, 0.0f);

            if (refreshLabels && _spbNodeLabels[i] != null)
            {
                _spbNodeLabels[i]!.Text =
                    $"STARLIGHT BEACON #{beacon.NodeId} [{beacon.Status}]\n" +
                    $"Phase={beacon.PhaseBand} | Align={beacon.MoonstoneAlignment01:P0} | DuskAtten={beacon.DuskAttenuation01:P0}\n" +
                    $"Facets={beacon.FacetCount} | Occluded={beacon.OcclusionRatio01:P0} | Flux={beacon.TransmittedWardFlux:F1} | SporesPurged={beacon.SporesDispersedKg:F3}kg";
            }
        }

        for (int r = 0; r < StarlightPrismaticBeaconEngine.MaxTotalRays; r++)
        {
            bool activeRay = r < snap.RayCount && snap.Rays[r].IsActive != 0;
            if (!activeRay)
            {
                if (_spbRayMeshes[r] != null) _spbRayMeshes[r]!.Visible = false;
                continue;
            }

            ref readonly var ray = ref snap.Rays[r];
            EnsureSpbRayVisual(r);
            var rayMesh = _spbRayMeshes[r]!;
            rayMesh.Visible = true;

            if (_lastRenderedSpbRayBand[r] != ray.FacetBand ||
                _lastRenderedSpbRayOccluded[r] != ray.IsOccluded)
            {
                rayMesh.MaterialOverride = SelectSpbRayMaterial(ray.FacetBand, ray.IsOccluded != 0);
                _lastRenderedSpbRayBand[r] = ray.FacetBand;
                _lastRenderedSpbRayOccluded[r] = ray.IsOccluded;
            }

            var origin = new GVector3(ray.Origin.X, ray.Origin.Y, ray.Origin.Z);
            var dir = new GVector3(ray.Direction.X, ray.Direction.Y, ray.Direction.Z);
            if (dir.LengthSquared() < 1e-6f) dir = GVector3.Forward;
            else dir = dir.Normalized();

            GVector3 refUp = MathF.Abs(dir.Y) < 0.92f ? GVector3.Up : GVector3.Forward;
            GVector3 right = refUp.Cross(dir).Normalized();
            GVector3 up = dir.Cross(right).Normalized();

            float thickness = 0.38f + (0.95f * ray.Intensity01);
            float length = MathF.Max(0.15f, ray.HitDistanceMeters);
            var basis = new Basis(right * thickness, up * thickness, dir * length);
            rayMesh.Transform = new Transform3D(basis, origin);
        }
    }

    public string GetStarlightPrismaticBeaconDebugText()
    {
        var snap = LatestStarlightPrismaticBeaconSnapshot;
        if (snap == null) return "Starlight Prismatic Beacons: Offline";
        CoreSpbFrame f = snap.Frame;
        return $"Starlight Prismatic Beacons: {f.ActiveBeaconCount} (Rays:{f.ActiveRayCount} Occl:{f.OccludedRayCount} Purge:{f.SporePurgeBeaconCount}) | " +
               $"Align={f.MeanMoonstoneAlignment01:P0} | Dusk={f.MeanDuskAttenuation01:P0} | " +
               $"Flux={f.TotalTransmittedWardFlux:F1} | Spores={f.TotalSporesDispersedKg:F3}kg [/starbeacon]";
    }

    public bool HandleStarlightPrismaticBeaconCommand(string[] parts)
    {
        if (parts.Length == 0) return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "status";
        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color=#a8d8ff]{GetStarlightPrismaticBeaconDebugText()}[/color]");
                return true;
            case "place":
                SVector3 p = _cameraController != null
                    ? ResolveProceduralSpbAnchor(_cameraController.HeroPosition.X + 2.5f, _cameraController.HeroPosition.Z + 2.5f)
                    : ResolveProceduralSpbAnchor(_shelterCenterPos.X + 10.0f, _shelterCenterPos.Z - 10.0f);
                int facets = parts.Length >= 3 && int.TryParse(parts[2], out int parsedFacets) ? parsedFacets : 3;
                float cutDeg = parts.Length >= 4 && float.TryParse(parts[3], out float parsedCutDeg) ? parsedCutDeg : 16.0f;
                float cutRad = Math.Clamp(cutDeg * (MathF.PI / 180.0f),
                    StarlightPrismaticBeaconEngine.MinCrystalCutAngleRad,
                    StarlightPrismaticBeaconEngine.MaxCrystalCutAngleRad);
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.Place, 0u, p, StarlightPrismaticBeaconEngine.DefaultLensApertureMeters, cutRad, facets));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued starlight prismatic beacon placement (facets={facets}, cut={cutDeg:F1} deg).[/color]");
                return true;
            case "tune":
                uint tid = parts.Length >= 3 && uint.TryParse(parts[2], out uint parsedId) ? parsedId : 1u;
                float targetCutDeg = parts.Length >= 4 && float.TryParse(parts[3], out float pCutDeg) ? pCutDeg : 14.0f;
                float targetAp = parts.Length >= 5 && float.TryParse(parts[4], out float pAp) ? pAp : -1.0f;
                float targetCutRad = Math.Clamp(targetCutDeg * (MathF.PI / 180.0f),
                    StarlightPrismaticBeaconEngine.MinCrystalCutAngleRad,
                    StarlightPrismaticBeaconEngine.MaxCrystalCutAngleRad);
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.Tune, tid, SVector3.Zero, targetCutRad, targetAp, -1));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued moonstone facet tune (cut={targetCutDeg:F1} deg) for beacon #{tid}.[/color]");
                return true;
            case "aim":
                uint aid = parts.Length >= 3 && uint.TryParse(parts[2], out uint pAid) ? pAid : 1u;
                float dx = parts.Length >= 4 && float.TryParse(parts[3], out float px) ? px : 1.0f;
                float dy = parts.Length >= 5 && float.TryParse(parts[4], out float py) ? py : -0.15f;
                float dz = parts.Length >= 6 && float.TryParse(parts[5], out float pz) ? pz : 0.0f;
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.Aim, aid, new SVector3(dx, dy, dz), 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued starlight beacon #{aid} aim ({dx:F2}, {dy:F2}, {dz:F2}).[/color]");
                return true;
            case "pulse":
                uint pid = parts.Length >= 3 && uint.TryParse(parts[2], out uint pPid) ? pPid : 1u;
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.Pulse, pid, SVector3.Zero, 0.35f, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#88ff88]Queued moonstone lens resonance pulse for beacon #{pid}.[/color]");
                return true;
            case "dusk":
                float bias = parts.Length >= 3 && float.TryParse(parts[2], out float pBias) ? pBias : 0.5f;
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.SetDuskBias, 0u, SVector3.Zero, bias, 0.0f, 0));
                _commandChat?.AddLogMessage($"[color=#ffd27d]Queued dusk-ward attenuation shift ({Math.Clamp(bias, 0.0f, 1.0f):P0}).[/color]");
                return true;
            case "reset":
                _pendingSpbRequests.Enqueue(new SpbCommandRequest(
                    SpbCommandKind.Reset, 0u, SVector3.Zero, 0.0f, 0.0f, 0));
                _commandChat?.AddLogMessage("[color=#ffaa44]Queued starlight prismatic beacons reset.[/color]");
                return true;
        }
        _commandChat?.AddLogMessage("[color=#aaaaaa]Usage: /starbeacon [status|place [facets] [cut_deg]|tune [id] [cut_deg] [aperture]|aim [id] [dx dy dz]|pulse [id]|dusk [0..1]|reset][/color]");
        return true;
    }

    private void ApplySpbCommand(SpbCommandRequest req)
    {
        if (_spbEngine == null) return;
        switch (req.Kind)
        {
            case SpbCommandKind.Place:
                _spbEngine.RegisterBeacon(
                    req.Vec,
                    SVector3.Normalize(new SVector3(0.85f, -0.10f, 0.50f)),
                    req.FloatA,
                    req.FloatB,
                    req.IntVal);
                break;
            case SpbCommandKind.Tune:
                _spbEngine.TryTuneBeacon(req.NodeId, req.FloatA, req.FloatB, req.IntVal);
                break;
            case SpbCommandKind.Aim:
                _spbEngine.TryRotateBeacon(req.NodeId, req.Vec);
                break;
            case SpbCommandKind.Pulse:
                _spbEngine.TryPulseMoonstoneLens(req.NodeId, req.FloatA);
                break;
            case SpbCommandKind.SetDuskBias:
                _spbEngine.SetDuskBias(req.FloatA);
                break;
            case SpbCommandKind.Reset:
                _spbEngine.Reset();
                break;
        }
    }

    private SVector3 ResolveProceduralSpbAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;
        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private void EnsureSpbVisualRoot()
    {
        if (_spbRoot == null)
        {
            _spbRoot = new Node3D { Name = "StarlightPrismaticBeaconsRoot" };
            AddChild(_spbRoot);
        }

        _spbPlinthMesh ??= BuildSpbCwPrismArrayMesh(0.34f, 0.72f, 8);
        _spbCrystalMesh ??= BuildSpbCwCrystalArrayMesh(0.24f, 0.62f, 6);
        _spbRayMesh ??= BuildSpbCwRayShaftMesh(0.055f, 0.028f);

        _spbMatPlinth ??= MakeSpbMaterial(new GColor(0.24f, 0.28f, 0.36f), 0.10f, 0.55f, 0.42f);
        _spbMatDormant ??= MakeSpbMaterial(new GColor(0.36f, 0.40f, 0.48f), 0.05f, 0.30f, 0.35f);
        _spbMatAligned ??= MakeSpbMaterial(new GColor(0.58f, 0.84f, 0.98f), 0.85f, 0.20f, 0.18f);
        _spbMatPrismaticSplit ??= MakeSpbMaterial(new GColor(0.76f, 0.92f, 1.00f), 1.35f, 0.15f, 0.12f);
        _spbMatDuskAttenuated ??= MakeSpbMaterial(new GColor(0.74f, 0.48f, 0.82f), 0.55f, 0.25f, 0.28f);
        _spbMatOccluded ??= MakeSpbMaterial(new GColor(0.92f, 0.44f, 0.26f), 0.65f, 0.35f, 0.38f);
        _spbMatSporePurge ??= MakeSpbMaterial(new GColor(0.54f, 0.98f, 0.86f), 1.55f, 0.10f, 0.14f);

        _spbRayMatSilver ??= MakeSpbRayMaterial(new GColor(0.84f, 0.94f, 1.00f, 0.72f), 1.40f);
        _spbRayMatCerulean ??= MakeSpbRayMaterial(new GColor(0.38f, 0.78f, 1.00f, 0.70f), 1.35f);
        _spbRayMatViolet ??= MakeSpbRayMaterial(new GColor(0.74f, 0.50f, 1.00f, 0.68f), 1.30f);
        _spbRayMatAmber ??= MakeSpbRayMaterial(new GColor(1.00f, 0.82f, 0.42f, 0.68f), 1.25f);
        _spbRayMatOccluded ??= MakeSpbRayMaterial(new GColor(0.95f, 0.46f, 0.28f, 0.55f), 0.80f);
    }

    private void EnsureSpbBeaconVisual(int idx)
    {
        if (_spbNodeRoots[idx] != null) return;

        var nodeRoot = new Node3D { Name = $"SpbNode_{idx}" };
        _spbRoot!.AddChild(nodeRoot);

        var plinth = new MeshInstance3D
        {
            Name = "MoonstonePlinth",
            Mesh = _spbPlinthMesh,
            MaterialOverride = _spbMatPlinth
        };
        nodeRoot.AddChild(plinth);

        var crystal = new MeshInstance3D
        {
            Name = "PrismaticCrystalCrown",
            Mesh = _spbCrystalMesh,
            MaterialOverride = _spbMatDormant,
            Position = new GVector3(0.0f, 0.95f, 0.0f)
        };
        nodeRoot.AddChild(crystal);

        var label = new Label3D
        {
            Position = new GVector3(0.0f, 1.85f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 24,
            OutlineSize = 4,
            Modulate = new GColor(0.84f, 0.94f, 1.0f)
        };
        nodeRoot.AddChild(label);

        _spbNodeRoots[idx] = nodeRoot;
        _spbPlinthMeshes[idx] = plinth;
        _spbCrystalMeshes[idx] = crystal;
        _spbNodeLabels[idx] = label;
        _lastRenderedSpbStatus[idx] = (StarlightBeaconStatus)255;
    }

    private void EnsureSpbRayVisual(int rayIdx)
    {
        if (_spbRayMeshes[rayIdx] != null) return;

        var rayMesh = new MeshInstance3D
        {
            Name = $"SpbFacetRay_{rayIdx}",
            Mesh = _spbRayMesh,
            MaterialOverride = _spbRayMatSilver,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _spbRoot!.AddChild(rayMesh);

        _spbRayMeshes[rayIdx] = rayMesh;
        _lastRenderedSpbRayBand[rayIdx] = (PrismaticFacetBand)255;
        _lastRenderedSpbRayOccluded[rayIdx] = 255;
    }

    private StandardMaterial3D? SelectSpbBeaconMaterial(StarlightBeaconStatus status) => status switch
    {
        StarlightBeaconStatus.Aligned => _spbMatAligned,
        StarlightBeaconStatus.PrismaticSplit => _spbMatPrismaticSplit,
        StarlightBeaconStatus.DuskAttenuated => _spbMatDuskAttenuated,
        StarlightBeaconStatus.Occluded => _spbMatOccluded,
        StarlightBeaconStatus.SporePurge => _spbMatSporePurge,
        _ => _spbMatDormant
    };

    private StandardMaterial3D? SelectSpbRayMaterial(PrismaticFacetBand band, bool isOccluded)
    {
        if (isOccluded) return _spbRayMatOccluded;
        return band switch
        {
            PrismaticFacetBand.CeruleanStar => _spbRayMatCerulean,
            PrismaticFacetBand.VioletAstral => _spbRayMatViolet,
            PrismaticFacetBand.AmberDawnward => _spbRayMatAmber,
            _ => _spbRayMatSilver
        };
    }

    private static StandardMaterial3D MakeSpbMaterial(
        GColor albedo,
        float emissionEnergy,
        float metallic,
        float roughness) => new()
    {
        AlbedoColor = albedo,
        Metallic = metallic,
        Roughness = roughness,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = emissionEnergy > 0.0f,
        Emission = albedo,
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static StandardMaterial3D MakeSpbRayMaterial(GColor albedo, float emissionEnergy) => new()
    {
        AlbedoColor = albedo,
        Metallic = 0.0f,
        Roughness = 0.15f,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        CullMode = BaseMaterial3D.CullModeEnum.Back,
        EmissionEnabled = true,
        Emission = new GColor(albedo.R, albedo.G, albedo.B),
        EmissionEnergyMultiplier = emissionEnergy
    };

    private static ArrayMesh BuildSpbCwPrismArrayMesh(float radius, float height, int segments)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var topCenter = new GVector3(0.0f, height, 0.0f);
        var botCenter = new GVector3(0.0f, 0.0f, 0.0f);

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var b0 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var b1 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);
            var t0 = new GVector3(MathF.Cos(a0) * radius * 0.86f, height, MathF.Sin(a0) * radius * 0.86f);
            var t1 = new GVector3(MathF.Cos(a1) * radius * 0.86f, height, MathF.Sin(a1) * radius * 0.86f);
            var sideNormal = new GVector3(MathF.Cos(mid), 0.14f, MathF.Sin(mid)).Normalized();

            AddSpbCwQuad(st, b0, t0, t1, b1, sideNormal);
            AddSpbCwTriangle(st, topCenter, t0, t1, GVector3.Up);
            AddSpbCwTriangle(st, botCenter, b1, b0, GVector3.Down);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSpbCwCrystalArrayMesh(float radius, float halfHeight, int facets)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var apex = new GVector3(0.0f, halfHeight, 0.0f);
        var nadir = new GVector3(0.0f, -halfHeight * 0.65f, 0.0f);

        for (int i = 0; i < facets; i++)
        {
            float a0 = (i / (float)facets) * MathF.Tau;
            float a1 = ((i + 1) / (float)facets) * MathF.Tau;
            float mid = (a0 + a1) * 0.5f;

            var p0 = new GVector3(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            var p1 = new GVector3(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);

            var upperNormal = new GVector3(MathF.Cos(mid), 0.45f, MathF.Sin(mid)).Normalized();
            var lowerNormal = new GVector3(MathF.Cos(mid), -0.55f, MathF.Sin(mid)).Normalized();

            AddSpbCwTriangle(st, apex, p0, p1, upperNormal);
            AddSpbCwTriangle(st, nadir, p1, p0, lowerNormal);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildSpbCwRayShaftMesh(float nearRadius, float farRadius)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int sides = 4;
        for (int i = 0; i < sides; i++)
        {
            float a0 = (i / (float)sides) * MathF.Tau + (MathF.PI * 0.25f);
            float a1 = ((i + 1) / (float)sides) * MathF.Tau + (MathF.PI * 0.25f);
            float mid = (a0 + a1) * 0.5f;

            var n0 = new GVector3(MathF.Cos(a0) * nearRadius, MathF.Sin(a0) * nearRadius, 0.0f);
            var n1 = new GVector3(MathF.Cos(a1) * nearRadius, MathF.Sin(a1) * nearRadius, 0.0f);
            var f0 = new GVector3(MathF.Cos(a0) * farRadius, MathF.Sin(a0) * farRadius, 1.0f);
            var f1 = new GVector3(MathF.Cos(a1) * farRadius, MathF.Sin(a1) * farRadius, 1.0f);
            var outward = new GVector3(MathF.Cos(mid), MathF.Sin(mid), 0.0f).Normalized();

            AddSpbCwQuad(st, n0, n1, f1, f0, outward);
        }

        return st.Commit();
    }

    private static void AddSpbCwQuad(
        SurfaceTool st,
        GVector3 v0,
        GVector3 v1,
        GVector3 v2,
        GVector3 v3,
        GVector3 outwardNormal)
    {
        AddSpbCwTriangle(st, v0, v1, v2, outwardNormal);
        AddSpbCwTriangle(st, v0, v2, v3, outwardNormal);
    }

    private static void AddSpbCwTriangle(
        SurfaceTool st,
        GVector3 a,
        GVector3 b,
        GVector3 c,
        GVector3 outwardNormal)
    {
        // Strict Godot CW front-face winding: (b - a).Cross(c - a).Dot(outwardNormal) < 0
        bool isCw = (b - a).Cross(c - a).Dot(outwardNormal) < 0.0f;
        st.SetNormal(outwardNormal);
        st.AddVertex(a);
        st.SetNormal(outwardNormal);
        st.AddVertex(isCw ? b : c);
        st.SetNormal(outwardNormal);
        st.AddVertex(isCw ? c : b);
    }
}
