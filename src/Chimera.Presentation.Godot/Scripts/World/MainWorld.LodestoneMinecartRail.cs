using System;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Transport;
using Chimera.Presentation.Godot.Voxel;
using CoreLodestoneMinecartRailSnapshot = Chimera.Core.Transport.LodestoneMinecartRailSnapshotFrame;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for <see cref="LodestoneMinecartRailCouplerEngine"/>.
/// Renders sculpted micro-voxel monorail bogies via <see cref="VoxelToolMeshBuilder.BuildMesh"/>,
/// procedural CW <see cref="ArrayMesh"/> guideway beams, magnetic coupler tension links,
/// and <see cref="Label3D"/> telemetry. Zero <c>BoxMesh</c>/<c>SphereMesh</c>, zero steady-state GC.
/// </summary>
public partial class MainWorld
{
    public sealed class LodestoneMinecartRailSnapshotFrame
    {
        public CoreLodestoneMinecartRailSnapshot Summary;
        public readonly LodestoneMinecartRailTrackNode[] TrackNodes = new LodestoneMinecartRailTrackNode[LodestoneMinecartRailCouplerEngine.MaxTrackNodes];
        public readonly LodestoneMinecartRailCarState[] Cars = new LodestoneMinecartRailCarState[LodestoneMinecartRailCouplerEngine.MaxCars];
        public int TrackNodeCount;
        public int CarCount;
        public bool Initialized;
    }

    private readonly object _monorailLock = new();
    private readonly LodestoneMinecartRailCouplerEngine _monorailEngine = new();
    private readonly LodestoneMinecartRailSnapshotFrame[] _monorailSnapshotFrames =
    {
        new LodestoneMinecartRailSnapshotFrame(),
        new LodestoneMinecartRailSnapshotFrame(),
    };
    private DoubleBufferedSnapshot<LodestoneMinecartRailSnapshotFrame>? _monorailSnapshotBuffer;
    private int _monorailBufIdx;
    private bool _monorailInitialized;

    private Node3D? _monorailRoot;
    private MeshInstance3D? _monorailRailMeshInstance;
    private StandardMaterial3D? _monorailRailMaterial;
    private MeshInstance3D? _monorailCouplerMeshInstance;
    private ImmediateMesh? _monorailCouplerImmediateMesh;
    private StandardMaterial3D? _monorailCouplerMaterial;
    private ArrayMesh? _monorailLeadBogieMesh;
    private ArrayMesh? _monorailCargoBogieMesh;
    private int _lastRenderedLodestoneMinecartRailTrackHash;

    private readonly MeshInstance3D?[] _monorailCarNodes = new MeshInstance3D?[LodestoneMinecartRailCouplerEngine.MaxCars];
    private readonly Label3D?[] _monorailCarLabels = new Label3D?[LodestoneMinecartRailCouplerEngine.MaxCars];
    private readonly int[] _monorailCarLabelCache = new int[LodestoneMinecartRailCouplerEngine.MaxCars];

    /// <summary>Lock-free double-buffered snapshot of the magnetic monorail network.</summary>
    public LodestoneMinecartRailSnapshotFrame? LatestLodestoneMinecartRailSnapshot => _monorailSnapshotBuffer?.Current;

    public void InitLodestoneMinecartRail()
    {
        _monorailSnapshotBuffer ??= new DoubleBufferedSnapshot<LodestoneMinecartRailSnapshotFrame>(_monorailSnapshotFrames[0]);

        lock (_monorailLock)
        {
            if (_monorailInitialized) return;

            _monorailEngine.Clear();
            float anchorX = _heroKinematicBody.Position.X + 8.0f;
            float anchorZ = _heroKinematicBody.Position.Z - 12.0f;

            const int nodeCount = 9;
            const float stepM = 7.5f;
            for (int i = 0; i < nodeCount; i++)
            {
                float nx = anchorX + (i * stepM);
                float nz = anchorZ + (MathF.Sin(i * 0.48f) * 5.0f);
                int ix = (int)MathF.Floor(nx);
                int iz = (int)MathF.Floor(nz);
                float groundY = _stratigraphy != null
                    ? _stratigraphy.GetSurfaceElevation(ix, iz)
                    : _heroKinematicBody.Position.Y;
                float railY = groundY + 2.6f;

                // Middle segment (nodes 4..5) acts as unpowered coast zone to exercise eddy/inertia physics
                bool powered = i != 4 && i != 5;
                _monorailEngine.AddTrackNode(new SVector3(nx, railY, nz), default, powered);
            }

            uint leadId = _monorailEngine.SpawnCar(12.0f, massKg: 460.0f, loadMassKg: 85.0f, isPoweredCar: true);
            uint pod1Id = _monorailEngine.SpawnCar(8.8f, massKg: 260.0f, loadMassKg: 190.0f, isPoweredCar: false);
            uint pod2Id = _monorailEngine.SpawnCar(5.6f, massKg: 250.0f, loadMassKg: 140.0f, isPoweredCar: false);

            _monorailEngine.TryCoupleCars(leadId, pod1Id);
            _monorailEngine.TryCoupleCars(pod1Id, pod2Id);
            _monorailEngine.SetCarThrottle(leadId, 0.35f);

            ProjectLodestoneMinecartRailSnapshotLocked((ulong)_currentSimMicroTick);
            _monorailInitialized = true;
        }
    }

    public void StepLodestoneMinecartRail(ulong microTick)
    {
        if (!_monorailInitialized)
        {
            InitLodestoneMinecartRail();
        }

        lock (_monorailLock)
        {
            _monorailEngine.Tick(microTick, _voxelWorld);
            ProjectLodestoneMinecartRailSnapshotLocked(microTick);
        }
    }

    private void ProjectLodestoneMinecartRailSnapshotLocked(ulong microTick)
    {
        _monorailSnapshotBuffer ??= new DoubleBufferedSnapshot<LodestoneMinecartRailSnapshotFrame>(_monorailSnapshotFrames[0]);
        _monorailBufIdx ^= 1;
        LodestoneMinecartRailSnapshotFrame frame = _monorailSnapshotFrames[_monorailBufIdx];

        ReadOnlySpan<LodestoneMinecartRailTrackNode> nodes = _monorailEngine.TrackNodes;
        int nCount = Math.Min(nodes.Length, frame.TrackNodes.Length);
        nodes[..nCount].CopyTo(frame.TrackNodes);
        frame.TrackNodeCount = nCount;

        ReadOnlySpan<LodestoneMinecartRailCarState> cars = _monorailEngine.Cars;
        int cCount = Math.Min(cars.Length, frame.Cars.Length);
        cars[..cCount].CopyTo(frame.Cars);
        frame.CarCount = cCount;

        frame.Summary = _monorailEngine.GetSnapshot(microTick);
        frame.Initialized = true;
        _monorailSnapshotBuffer.Publish(frame);
    }

    public void RenderLodestoneMinecartRail()
    {
        LodestoneMinecartRailSnapshotFrame? frame = LatestLodestoneMinecartRailSnapshot;
        if (frame == null || !frame.Initialized || frame.TrackNodeCount <= 0) return;

        EnsureLodestoneMinecartRailNodes();

        int trackHash = ComputeTrackChecksum(frame);
        if (trackHash != _lastRenderedLodestoneMinecartRailTrackHash && _monorailRailMeshInstance != null)
        {
            _monorailRailMeshInstance.Mesh = BuildLodestoneMinecartRailGuidewayMesh(frame);
            _lastRenderedLodestoneMinecartRailTrackHash = trackHash;
        }

        int cCount = Math.Min(frame.CarCount, _monorailCarNodes.Length);
        for (int i = 0; i < _monorailCarNodes.Length; i++)
        {
            if (i >= cCount)
            {
                if (_monorailCarNodes[i] != null) _monorailCarNodes[i]!.Visible = false;
                continue;
            }

            ref readonly LodestoneMinecartRailCarState car = ref frame.Cars[i];
            MeshInstance3D carNode = GetOrCreateLodestoneMinecartRailCarNode(i, car.IsPoweredCar != 0);
            carNode.Visible = true;

            float visualGapY = 0.24f + (car.MagneticLevitationGapMm * 0.0045f);
            GVector3 pos = new(car.WorldPosition.X, car.WorldPosition.Y + visualGapY, car.WorldPosition.Z);
            carNode.Position = pos;
            carNode.Basis = BuildTangentBasis(car.WorldTangent);

            UpdateCarTelemetryLabel(i, in car);
        }

        UpdateCouplerTensionLines(frame);
    }

    public bool HandleLodestoneMinecartRailCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        if (!_monorailInitialized) InitLodestoneMinecartRail();

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        ulong tick = (ulong)_currentSimMicroTick;

        lock (_monorailLock)
        {
            switch (sub)
            {
                case "spawn":
                {
                    float dist = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float d) ? d : float.NaN;
                    float mass = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float m) ? m : 260.0f;
                    float load = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float l) ? l : 150.0f;
                    bool powered = parts.Length >= 6 && bool.TryParse(parts[5], out bool p) && p;
                    uint newId = _monorailEngine.SpawnCar(dist, mass, load, powered);
                    _monorailEngine.Tick(tick, _voxelWorld);
                    ProjectLodestoneMinecartRailSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(newId != 0
                        ? $"[color=#4fc3f7]🚝 Lodestone Minecart Rail Spawn:[/color] Car #{newId} spawned (Mass={mass:F0}kg + {load:F0}kg, Warded={powered})."
                        : "[color=#ff8a65]🚝 Lodestone Minecart Rail Spawn:[/color] Car buffer full.");
                    return true;
                }
                case "couple":
                {
                    uint lead = parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint lId) ? lId : 1u;
                    uint trail = parts.Length >= 4 && uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint tId) ? tId : 2u;
                    bool ok = _monorailEngine.TryCoupleCars(lead, trail);
                    _monorailEngine.Tick(tick, _voxelWorld);
                    ProjectLodestoneMinecartRailSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#81c784]🚝 Lodestone Rail Coupler:[/color] Coupled Car #{trail} -> Lead Car #{lead}."
                        : $"[color=#ff8a65]🚝 Lodestone Rail Coupler:[/color] Failed to couple #{trail} to #{lead} (check IDs/range/cycles).");
                    return true;
                }
                case "uncouple":
                {
                    uint carId = parts.Length >= 3 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint cId) ? cId : 2u;
                    bool ok = _monorailEngine.TryUncoupleCar(carId);
                    _monorailEngine.Tick(tick, _voxelWorld);
                    ProjectLodestoneMinecartRailSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#ffd54f]🚝 Lodestone Rail Coupler:[/color] Uncoupled Car #{carId}."
                        : $"[color=#ff8a65]🚝 Lodestone Rail Coupler:[/color] Car #{carId} is not coupled or not found.");
                    return true;
                }
                case "throttle":
                {
                    uint carId = 1u;
                    float throttle = 0.0f;
                    if (parts.Length >= 4 && uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint cId))
                    {
                        carId = cId;
                        float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out throttle);
                    }
                    else if (parts.Length >= 3)
                    {
                        float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out throttle);
                    }
                    bool ok = _monorailEngine.SetCarThrottle(carId, throttle);
                    _monorailEngine.Tick(tick, _voxelWorld);
                    ProjectLodestoneMinecartRailSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#4fc3f7]🚝 Lodestone Rail Throttle:[/color] Car #{carId} throttle = {Math.Clamp(throttle, -1f, 1f):F2}."
                        : $"[color=#ff8a65]🚝 Lodestone Rail Throttle:[/color] Car #{carId} not found.");
                    return true;
                }
                default:
                {
                    CoreLodestoneMinecartRailSnapshot s = _monorailEngine.LastSnapshot;
                    _commandChat?.AddLogMessage(
                        $"[color=#4fc3f7]🚝 Lodestone Minecart Rail:[/color] Cars={s.CarCount} | Coupled={s.CoupledPairCount} | " +
                        $"Track={s.TotalTrackLengthM:F1}m ({s.PoweredNodeCount}/{s.TrackNodeCount} warded) | " +
                        $"LeadSpeed={s.LeadCarSpeedMps:F2} m/s | MeanGap={s.MeanLevitationGapMm:F1} mm | " +
                        $"PeakCoupler={s.PeakCouplerForceN:F0} N | Blocked={s.AnyClearanceBlocked != 0}.");
                    return true;
                }
            }
        }
    }

    private void EnsureLodestoneMinecartRailNodes()
    {
        if (_monorailRoot != null && IsInstanceValid(_monorailRoot)) return;

        _monorailRoot = new Node3D { Name = "LodestoneMinecartRailRoot" };
        AddChild(_monorailRoot);
        _monorailRailMaterial = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.50f, Metallic = 0.35f, CullMode = BaseMaterial3D.CullModeEnum.Back };
        _monorailRailMeshInstance = new MeshInstance3D { Name = "LodestoneMinecartRailGuidewayMesh", MaterialOverride = _monorailRailMaterial };
        _monorailRoot.AddChild(_monorailRailMeshInstance);

        _monorailCouplerImmediateMesh = new ImmediateMesh();
        _monorailCouplerMaterial = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = false };
        _monorailCouplerMeshInstance = new MeshInstance3D { Name = "LodestoneMinecartRailCouplerBeams", Mesh = _monorailCouplerImmediateMesh, MaterialOverride = _monorailCouplerMaterial };
        _monorailRoot.AddChild(_monorailCouplerMeshInstance);

        _monorailLeadBogieMesh = BuildSculptedBogieMesh(isLeadLocomotive: true);
        _monorailCargoBogieMesh = BuildSculptedBogieMesh(isLeadLocomotive: false);
    }

    private MeshInstance3D GetOrCreateLodestoneMinecartRailCarNode(int slot, bool isLead)
    {
        MeshInstance3D? existing = _monorailCarNodes[slot];
        if (existing != null && IsInstanceValid(existing)) return existing;

        var meshNode = new MeshInstance3D
        {
            Name = $"LodestoneMinecartRailCar_{slot}",
            Mesh = isLead ? _monorailLeadBogieMesh : _monorailCargoBogieMesh,
        };
        var lbl = new Label3D
        {
            Name = $"LodestoneMinecartRailCarLabel_{slot}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 32,
            PixelSize = 0.0055f,
            OutlineSize = 8,
            Position = new GVector3(0.0f, 1.35f, 0.0f),
        };
        meshNode.AddChild(lbl);
        _monorailRoot!.AddChild(meshNode);

        _monorailCarNodes[slot] = meshNode;
        _monorailCarLabels[slot] = lbl;
        _monorailCarLabelCache[slot] = int.MinValue;
        return meshNode;
    }

    private void UpdateCarTelemetryLabel(int slot, in LodestoneMinecartRailCarState car)
    {
        Label3D? lbl = _monorailCarLabels[slot];
        if (lbl == null) return;

        int speedDec = (int)MathF.Round(car.Speed * 10.0f);
        int gapDec = (int)MathF.Round(car.MagneticLevitationGapMm);
        int flags = (car.IsDocked != 0 ? 1 : 0)
                  | (car.CoupledParentCarId != 0 ? 2 : 0)
                  | (car.IsBlockedByVoxel != 0 ? 4 : 0);
        int key = (int)(car.CarId & 0xFF) ^ (speedDec << 8) ^ (gapDec << 16) ^ (flags << 24);
        if (_monorailCarLabelCache[slot] == key) return;

        _monorailCarLabelCache[slot] = key;
        string stateTag = car.IsBlockedByVoxel != 0 ? "BLOCKED"
                        : car.IsDocked != 0 ? "DOCKED"
                        : car.CoupledParentCarId != 0 ? $"CPL->{car.CoupledParentCarId}" : "LEAD";
        lbl.Text = $"#{car.CarId} [{stateTag}]\n{car.Speed:F1}m/s | Gap {car.MagneticLevitationGapMm:F0}mm";
        lbl.Modulate = car.IsBlockedByVoxel != 0
            ? new GColor(1.0f, 0.38f, 0.38f)
            : car.IsDocked != 0
                ? new GColor(0.96f, 0.85f, 0.40f)
                : new GColor(0.45f, 0.94f, 1.0f);
    }

    private void UpdateCouplerTensionLines(LodestoneMinecartRailSnapshotFrame frame)
    {
        if (_monorailCouplerImmediateMesh == null) return;
        _monorailCouplerImmediateMesh.ClearSurfaces();

        bool began = false;
        int cCount = frame.CarCount;
        for (int i = 0; i < cCount; i++)
        {
            ref readonly LodestoneMinecartRailCarState car = ref frame.Cars[i];
            if (car.CoupledParentCarId == 0) continue;

            for (int j = 0; j < cCount; j++)
            {
                if (frame.Cars[j].CarId != car.CoupledParentCarId) continue;

                if (!began)
                {
                    _monorailCouplerImmediateMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
                    began = true;
                }

                float tension01 = Math.Clamp(MathF.Abs(car.CouplerForceN) / 8000.0f, 0.0f, 1.0f);
                GColor col = new(0.25f + (0.75f * tension01), 0.92f - (0.50f * tension01), 0.98f - (0.65f * tension01));
                _monorailCouplerImmediateMesh.SurfaceSetColor(col);
                _monorailCouplerImmediateMesh.SurfaceAddVertex(new GVector3(car.WorldPosition.X, car.WorldPosition.Y + 0.35f, car.WorldPosition.Z));
                _monorailCouplerImmediateMesh.SurfaceAddVertex(new GVector3(frame.Cars[j].WorldPosition.X, frame.Cars[j].WorldPosition.Y + 0.35f, frame.Cars[j].WorldPosition.Z));
                break;
            }
        }

        if (began)
        {
            _monorailCouplerImmediateMesh.SurfaceEnd();
        }
    }

    private static ArrayMesh BuildSculptedBogieMesh(bool isLeadLocomotive)
    {
        // Law X sculpted micro-voxel bogie/car using VoxelToolMeshBuilder.BuildMesh (CW + CullBack)
        const uint steelLight = 0xFF8FA2B8;
        const uint steelBody  = 0xFF4B5566;
        const uint steelDark  = 0xFF282E38;
        const uint skyStone   = 0xFF45E6FF;
        const uint brass      = 0xFFD49A3A;
        const uint cargoOre   = 0xFF8C5332;

        if (isLeadLocomotive)
        {
            return VoxelToolMeshBuilder.BuildMesh(new[]
            {
                new ToolMicroVoxel(new SVector3(0.0f, 0.02f, 0.0f),  new SVector3(0.68f, 0.14f, 1.80f), steelDark,  MaterialId.MetalSteel),
                new ToolMicroVoxel(new SVector3(0.0f, -0.09f, 0.55f), new SVector3(0.42f, 0.10f, 0.40f), skyStone,  MaterialId.OreSkyStone),
                new ToolMicroVoxel(new SVector3(0.0f, -0.09f, -0.55f), new SVector3(0.42f, 0.10f, 0.40f), skyStone, MaterialId.OreSkyStone),
                new ToolMicroVoxel(new SVector3(0.0f, 0.28f, 0.05f), new SVector3(0.84f, 0.38f, 1.56f), steelBody,  MaterialId.MetalIron),
                new ToolMicroVoxel(new SVector3(0.0f, 0.56f, 0.32f), new SVector3(0.72f, 0.28f, 0.68f), steelLight, MaterialId.MetalSteel),
                new ToolMicroVoxel(new SVector3(0.0f, 0.08f, -0.98f), new SVector3(0.24f, 0.14f, 0.22f), brass,     MaterialId.MetalBrass),
                new ToolMicroVoxel(new SVector3(0.0f, 0.08f, 0.98f),  new SVector3(0.24f, 0.14f, 0.22f), brass,     MaterialId.MetalBrass),
            });
        }

        return VoxelToolMeshBuilder.BuildMesh(new[]
        {
            new ToolMicroVoxel(new SVector3(0.0f, 0.02f, 0.0f),   new SVector3(0.64f, 0.12f, 1.65f), steelDark, MaterialId.MetalSteel),
            new ToolMicroVoxel(new SVector3(0.0f, -0.08f, 0.50f), new SVector3(0.38f, 0.08f, 0.35f), skyStone,  MaterialId.OreSkyStone),
            new ToolMicroVoxel(new SVector3(0.0f, -0.08f, -0.50f), new SVector3(0.38f, 0.08f, 0.35f), skyStone, MaterialId.OreSkyStone),
            new ToolMicroVoxel(new SVector3(0.0f, 0.24f, 0.0f),   new SVector3(0.78f, 0.32f, 1.42f), steelBody, MaterialId.MetalIron),
            new ToolMicroVoxel(new SVector3(0.0f, 0.44f, 0.0f),   new SVector3(0.62f, 0.18f, 1.15f), cargoOre,  MaterialId.OreHematite),
            new ToolMicroVoxel(new SVector3(0.0f, 0.08f, 0.90f),  new SVector3(0.22f, 0.12f, 0.22f), brass,     MaterialId.MetalBrass),
            new ToolMicroVoxel(new SVector3(0.0f, 0.08f, -0.90f), new SVector3(0.22f, 0.12f, 0.22f), brass,     MaterialId.MetalBrass),
        });
    }

    private static ArrayMesh BuildLodestoneMinecartRailGuidewayMesh(LodestoneMinecartRailSnapshotFrame frame)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < frame.TrackNodeCount - 1; i++)
        {
            SVector3 a = frame.TrackNodes[i].Position;
            SVector3 b = frame.TrackNodes[i + 1].Position;
            bool powered = frame.TrackNodes[i].IsPowered != 0;
            bool blocked = frame.TrackNodes[i].ClearanceBlocked != 0 || frame.TrackNodes[i + 1].ClearanceBlocked != 0;

            GColor beamCol = blocked
                ? new GColor(0.88f, 0.28f, 0.25f)
                : powered
                    ? new GColor(0.26f, 0.78f, 0.92f)
                    : new GColor(0.45f, 0.48f, 0.54f);

            EmitGuidewayBeamCw(st, new GVector3(a.X, a.Y, a.Z), new GVector3(b.X, b.Y, b.Z), 0.22f, 0.16f, beamCol);
        }

        return st.Commit();
    }

    private static void EmitGuidewayBeamCw(SurfaceTool st, GVector3 a, GVector3 b, float halfW, float halfH, GColor col)
    {
        GVector3 dir = b - a;
        if (dir.LengthSquared() < 1e-5f) return;
        GVector3 fwd = dir.Normalized();
        GVector3 right = GVector3.Up.Cross(fwd);
        if (right.LengthSquared() < 1e-5f) right = GVector3.Right;
        right = right.Normalized() * halfW;
        GVector3 up = fwd.Cross(right).Normalized() * halfH;

        GVector3 a0 = a - right + up; GVector3 a1 = a + right + up;
        GVector3 a2 = a + right - up; GVector3 a3 = a - right - up;
        GVector3 b0 = b - right + up; GVector3 b1 = b + right + up;
        GVector3 b2 = b + right - up; GVector3 b3 = b - right - up;

        EmitLodestoneMinecartRailQuadCw(st, a0, a1, b1, b0, GVector3.Up, col);
        EmitLodestoneMinecartRailQuadCw(st, a3, b3, b2, a2, GVector3.Down, col * 0.65f);
        EmitLodestoneMinecartRailQuadCw(st, a1, a2, b2, b1, right.Normalized(), col * 0.88f);
        EmitLodestoneMinecartRailQuadCw(st, b0, b3, a3, a0, -right.Normalized(), col * 0.88f);
    }

    private static void EmitLodestoneMinecartRailQuadCw(SurfaceTool st, GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3, GVector3 n, GColor c)
    {
        if ((p2 - p0).Cross(p1 - p0).Dot(n) > 0f)
        {
            (p1, p3) = (p3, p1);
        }
        st.SetNormal(n);
        st.SetColor(new GColor(Mathf.Clamp(c.R, 0f, 1f), Mathf.Clamp(c.G, 0f, 1f), Mathf.Clamp(c.B, 0f, 1f), 1.0f));
        st.AddVertex(p0); st.AddVertex(p2); st.AddVertex(p1);
        st.AddVertex(p0); st.AddVertex(p3); st.AddVertex(p2);
    }

    private static Basis BuildTangentBasis(SVector3 tangent)
    {
        GVector3 fwd = tangent.LengthSquared() > 1e-6f
            ? new GVector3(tangent.X, tangent.Y, tangent.Z).Normalized()
            : GVector3.Back;
        GVector3 right = GVector3.Up.Cross(fwd);
        if (right.LengthSquared() < 1e-5f) right = GVector3.Right;
        right = right.Normalized();
        GVector3 up = fwd.Cross(right).Normalized();
        return new Basis(right, up, fwd);
    }

    private static int ComputeTrackChecksum(LodestoneMinecartRailSnapshotFrame frame)
    {
        int h = frame.TrackNodeCount;
        for (int i = 0; i < frame.TrackNodeCount; i++)
        {
            ref readonly LodestoneMinecartRailTrackNode n = ref frame.TrackNodes[i];
            h = (h * 397) ^ n.IsPowered ^ (n.ClearanceBlocked << 1) ^ (int)(n.Position.X * 10f);
        }
        return h;
    }
}
