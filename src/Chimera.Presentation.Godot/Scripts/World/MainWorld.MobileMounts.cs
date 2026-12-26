using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using SQuat = System.Numerics.Quaternion;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase E2 — Pillar 5 integration in <see cref="MainWorld"/>:
/// wires <see cref="MobileCrabPlatformEngine"/> (buildable moving voxel carapace + articulated legs)
/// and <see cref="FlyingMountEngine"/> (nomad soaring mounts, thermal updrafts, rider mount/dismount)
/// using real <see cref="DualContourMesher"/> + <see cref="CreatureMicroVoxelSculptor"/> +
/// <see cref="VoxelToolMeshBuilder"/> meshes (<c>cull_back</c>, zero primitive mockups, 0-byte worker GC).
/// </summary>
public partial class MainWorld
{
    private const int PhaseEMaxMountsRendered = 4;

    private sealed class PhaseEMobileMountsPacket
    {
        public bool Active;
        public MobileCrabPlatformSnapshot Crab;
        public int MountCount;
        public readonly FlyingMountState[] Mounts = new FlyingMountState[PhaseEMaxMountsRendered];
    }

    private readonly object _phaseEMountsLock = new();
    private MobileCrabPlatformEngine? _phaseECrabEngine;
    private FlyingMountEngine? _phaseEFlyingMountEngine;

    private readonly PhaseEMobileMountsPacket[] _phaseEMountsPackets =
    {
        new PhaseEMobileMountsPacket(),
        new PhaseEMobileMountsPacket()
    };
    private int _phaseEMountsWriteIdx;
    private DoubleBufferedSnapshot<PhaseEMobileMountsPacket>? _phaseEMountsSnapshotBuffer;

    // Main-thread -> worker command queues
    private readonly ConcurrentQueue<(int X, int Y, int Z, MaterialId Mat)> _phaseECrabPlaceQueue = new();
    private readonly ConcurrentQueue<(int X, int Y, int Z)> _phaseECrabRemoveQueue = new();
    private readonly ConcurrentQueue<SVector3> _phaseECrabGoalQueue = new();

    // Main-thread presentation nodes (real DualContourMesher + CreatureMicroVoxelSculptor + VoxelToolMeshBuilder)
    private Node3D? _phaseEMountsRoot;
    private Node3D? _phaseECrabNode;
    private VoxelChunkNode? _phaseECrabCarapaceNode;
    private DualContourMesher? _phaseECrabMesher;
    private CopyOnWriteMicroBrickPool? _phaseECrabBrickPool;
    private readonly ChunkMeshData _phaseECrabMeshData = new();
    private int _phaseECrabMeshedVersion = -1;
    private float _phaseECrabLegSegmentLen;
    private MeshInstance3D[] _phaseECrabUpperLegs = Array.Empty<MeshInstance3D>();
    private MeshInstance3D[] _phaseECrabLowerLegs = Array.Empty<MeshInstance3D>();
    private MeshInstance3D? _phaseECrabHeadCluster;

    private readonly Node3D?[] _phaseEFlyerRoots = new Node3D?[PhaseEMaxMountsRendered];
    private readonly MeshInstance3D?[] _phaseEFlyerBodies = new MeshInstance3D?[PhaseEMaxMountsRendered];
    private readonly MeshInstance3D?[] _phaseEFlyerLeftWings = new MeshInstance3D?[PhaseEMaxMountsRendered];
    private readonly MeshInstance3D?[] _phaseEFlyerRightWings = new MeshInstance3D?[PhaseEMaxMountsRendered];
    private int _phaseERenderedMountCount;

    /// <summary>
    /// Initializes Phase E2 Mobile Giant Crab Platform and Flying Mounts in the Core simulation
    /// and prepares real micro-voxel / Dual Contouring Godot presenters.
    /// </summary>
    public void InitPhaseEMobileMounts()
    {
        _phaseEMountsSnapshotBuffer ??= new DoubleBufferedSnapshot<PhaseEMobileMountsPacket>(_phaseEMountsPackets[0]);

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        float spawnOffsetX = 14.0f;
        float spawnOffsetZ = 10.0f;
        float crabGroundY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(heroPos.X + spawnOffsetX), (int)MathF.Floor(heroPos.Z + spawnOffsetZ)) + 1.0f
            : heroPos.Y;

        SVector3 crabStart = new(heroPos.X + spawnOffsetX, crabGroundY + 3.5f, heroPos.Z + spawnOffsetZ);
        SVector3 flyerAnchor = new(heroPos.X, crabGroundY + 26.0f, heroPos.Z);

        lock (_phaseEMountsLock)
        {
            _phaseECrabEngine = new MobileCrabPlatformEngine(
                _config.Seed,
                crabStart,
                startHeadingRad: MathF.PI * 0.25f,
                _commandLineSliderBank,
                _voxelWorld,
                _stratigraphy);

            _phaseEFlyingMountEngine = new FlyingMountEngine(_config.Seed, flyerAnchor, _commandLineSliderBank);
            _phaseEFlyingMountEngine.SpawnMount(FlyingMountKind.NomadSkyRay, flyerAnchor + new SVector3(-12f, 4f, 8f), 0.4f);
            _phaseEFlyingMountEngine.SpawnMount(FlyingMountKind.CavernWyvern, flyerAnchor + new SVector3(16f, 10f, -10f), -1.1f);
            _phaseEFlyingMountEngine.SpawnMount(FlyingMountKind.ThermalGlider, flyerAnchor + new SVector3(4f, 14f, 18f), 2.1f);

            PublishPhaseEMobileMountsSnapshot(0UL);
        }

        EnsurePhaseEMountsPresentationBuilt();
    }

    /// <summary>
    /// Steps <see cref="MobileCrabPlatformEngine"/> and <see cref="FlyingMountEngine"/> on the 60 Hz simulation loop
    /// and publishes a lock-free snapshot packet to the main thread. Zero steady-state GC.
    /// </summary>
    public void StepPhaseEMobileMounts(ulong microTick)
    {
        if (_phaseECrabEngine == null || _phaseEFlyingMountEngine == null || _phaseEMountsSnapshotBuffer == null)
        {
            return;
        }

        lock (_phaseEMountsLock)
        {
            while (_phaseECrabPlaceQueue.TryDequeue(out var place))
            {
                _phaseECrabEngine.TryPlaceCarapaceVoxel(place.X, place.Y, place.Z, place.Mat);
            }
            while (_phaseECrabRemoveQueue.TryDequeue(out var rem))
            {
                _phaseECrabEngine.TryRemoveCarapaceVoxel(rem.X, rem.Y, rem.Z);
            }
            while (_phaseECrabGoalQueue.TryDequeue(out var goal))
            {
                _phaseECrabEngine.SetRoamingTarget(goal);
            }

            _phaseECrabEngine.Step(microTick, _voxelWorld, _stratigraphy);
            _phaseEFlyingMountEngine.Step(microTick, _voxelWorld, _stratigraphy, _weatherEngine);

            PublishPhaseEMobileMountsSnapshot(microTick);
        }
    }

    /// <summary>
    /// Updates the Godot scene graph from the latest lock-free snapshot using real <see cref="DualContourMesher"/>
    /// carapace chunk meshes and <see cref="CreatureMicroVoxelSculptor"/> / <see cref="VoxelToolMeshBuilder"/> limbs/wings.
    /// </summary>
    public void RenderPhaseEMobileMounts()
    {
        if (_phaseEMountsSnapshotBuffer == null) return;

        PhaseEMobileMountsPacket packet = _phaseEMountsSnapshotBuffer.Current;
        if (!packet.Active) return;

        EnsurePhaseEMountsPresentationBuilt();
        if (_phaseECrabNode == null || _phaseECrabCarapaceNode == null) return;

        // 1. Update Crab Carapace VoxelChunk mesh on edit (DualContourMesher + optional 12.5cm MicroVoxelBrick8x8x8)
        ref readonly MobileCrabPlatformSnapshot crab = ref packet.Crab;
        if (crab.EditVersion != _phaseECrabMeshedVersion && _phaseECrabEngine != null && _phaseECrabMesher != null && _voxelPresentation != null)
        {
            lock (_phaseEMountsLock)
            {
                if (_phaseECrabBrickPool != null)
                {
                    _phaseECrabEngine.SyncCarvedBricksToPool(_phaseECrabBrickPool);
                }
                _phaseECrabMesher.GenerateMesh(_phaseECrabEngine.CarapaceChunk, _phaseECrabMeshData);
                _phaseECrabMeshedVersion = _phaseECrabEngine.EditVersion;
            }

            _phaseECrabCarapaceNode.UpdateMesh(_phaseECrabMeshData, _voxelPresentation.TerrainMaterial);
        }

        SQuat q = crab.Orientation;
        SVector3 origin = crab.CarapaceOriginWorld;
        _phaseECrabCarapaceNode.Transform = new Transform3D(
            new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)),
            new Vector3(origin.X, origin.Y, origin.Z));

        // Position articulated crab head/mandible micro-voxel cluster at carapace bow
        if (_phaseECrabHeadCluster != null)
        {
            Vector3 fwd = new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)).Z;
            Vector3 bowPos = new Vector3(crab.BodyCenterWorld.X, crab.BodyCenterWorld.Y + 0.65f, crab.BodyCenterWorld.Z)
                + fwd * (crab.DeckLength * 0.48f);
            _phaseECrabHeadCluster.Transform = new Transform3D(
                new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)),
                bowPos);
        }

        // 2. Place two-bone micro-voxel crab legs between hips and planted/swinging world feet
        Vector3 bodyCenter = new(crab.BodyCenterWorld.X, crab.BodyCenterWorld.Y, crab.BodyCenterWorld.Z);
        int legCount = Math.Min(crab.LegCount, _phaseECrabUpperLegs.Length);
        for (int i = 0; i < legCount; i++)
        {
            SVector3 hw = crab.HipsWorld[i];
            SVector3 fw = crab.FeetWorld[i];
            Vector3 hip = new(hw.X, hw.Y, hw.Z);
            Vector3 foot = new(fw.X, fw.Y, fw.Z);

            Vector3 toFoot = foot - hip;
            float dist = toFoot.Length();
            if (dist < 1e-4f) continue;

            Vector3 dir = toFoot / dist;
            float reach = MathF.Min(dist, 2.0f * _phaseECrabLegSegmentLen * 0.998f);
            Vector3 outward = new Vector3(hip.X - bodyCenter.X, 0f, hip.Z - bodyCenter.Z);
            outward = outward.LengthSquared() > 1e-6f ? outward.Normalized() : Vector3.Right;

            Vector3 bend = (Vector3.Up + outward);
            bend -= dir * bend.Dot(dir);
            bend = bend.LengthSquared() > 1e-6f ? bend.Normalized() : Vector3.Up;

            float rise = MathF.Sqrt(MathF.Max(0f, (_phaseECrabLegSegmentLen * _phaseECrabLegSegmentLen) - (0.25f * reach * reach)));
            Vector3 knee = hip + (dir * (0.5f * reach)) + (bend * rise);
            Vector3 end = hip + (dir * reach);

            _phaseECrabUpperLegs[i].Transform = AlignMicroLimbSegment(hip, knee);
            _phaseECrabLowerLegs[i].Transform = AlignMicroLimbSegment(knee, end);
        }

        // 3. Render Flying Mounts with articulated micro-voxel bodies and flapping wings
        int count = Math.Min(packet.MountCount, _phaseERenderedMountCount);
        for (int i = 0; i < count; i++)
        {
            Node3D? root = _phaseEFlyerRoots[i];
            MeshInstance3D? leftWing = _phaseEFlyerLeftWings[i];
            MeshInstance3D? rightWing = _phaseEFlyerRightWings[i];
            if (root == null) continue;

            ref readonly FlyingMountState m = ref packet.Mounts[i];
            Basis mountBasis = Basis.FromEuler(new Vector3(-m.PitchRad, m.HeadingRad, m.BankRad));
            root.Transform = new Transform3D(mountBasis, new Vector3(m.Position.X, m.Position.Y, m.Position.Z));

            float flapAngle = MathF.Sin(m.WingPhaseRad) * (MathF.PI * 0.24f);
            if (leftWing != null)
            {
                leftWing.Rotation = new Vector3(0f, 0f, flapAngle);
            }
            if (rightWing != null)
            {
                rightWing.Rotation = new Vector3(0f, 0f, -flapAngle);
            }
        }
    }

    private void PublishPhaseEMobileMountsSnapshot(ulong microTick)
    {
        if (_phaseECrabEngine == null || _phaseEFlyingMountEngine == null || _phaseEMountsSnapshotBuffer == null)
        {
            return;
        }

        _phaseEMountsWriteIdx ^= 1;
        PhaseEMobileMountsPacket packet = _phaseEMountsPackets[_phaseEMountsWriteIdx];
        packet.Active = true;
        packet.Crab = _phaseECrabEngine.CurrentSnapshot;

        ReadOnlySpan<FlyingMountState> mounts = _phaseEFlyingMountEngine.Mounts;
        int count = Math.Min(mounts.Length, PhaseEMaxMountsRendered);
        packet.MountCount = count;
        for (int i = 0; i < count; i++)
        {
            packet.Mounts[i] = mounts[i];
        }

        _phaseEMountsSnapshotBuffer.Publish(packet);
    }

    /// <summary>
    /// Exposes the latest Phase E2 Mobile Giant Crab carapace platform bounds (lock-free snapshot, 0-byte GC)
    /// so <see cref="MainWorld"/> Hero physics can resolve standing/walking and horizontal solid separation against it.
    /// </summary>
    private bool TryGetPhaseECrabCarapaceBounds(
        out SVector3 centerWorld,
        out SQuat orientation,
        out SVector3 halfExtents,
        out SVector3 velocity)
    {
        if (_phaseECrabEngine == null || _phaseEMountsSnapshotBuffer == null)
        {
            centerWorld = default;
            orientation = SQuat.Identity;
            halfExtents = default;
            velocity = default;
            return false;
        }

        PhaseEMobileMountsPacket packet = _phaseEMountsSnapshotBuffer.Current;
        if (!packet.Active || packet.Crab.DeckWidth <= 0 || packet.Crab.DeckLength <= 0)
        {
            centerWorld = default;
            orientation = SQuat.Identity;
            halfExtents = default;
            velocity = default;
            return false;
        }

        ref readonly MobileCrabPlatformSnapshot crab = ref packet.Crab;
        centerWorld = crab.BodyCenterWorld;
        orientation = crab.Orientation;
        halfExtents = new SVector3(crab.DeckWidth * 0.5f, 1.0f, crab.DeckLength * 0.5f);
        velocity = crab.Velocity;
        return true;
    }

    private void EnsurePhaseEMountsPresentationBuilt()
    {
        if (_phaseEMountsRoot != null || _phaseECrabEngine == null || _phaseEFlyingMountEngine == null)
        {
            return;
        }

        _phaseEMountsRoot = new Node3D { Name = "PhaseEMobileMountsRoot" };
        AddChild(_phaseEMountsRoot);

        // Build Giant Crab Carapace (DualContourMesher + VoxelChunkNode) and micro-voxel articulated legs
        _phaseECrabBrickPool = new CopyOnWriteMicroBrickPool(64);
        _phaseECrabMesher = new DualContourMesher(null)
        {
            EnableMicroVoxelDetail = true,
            MicroBrickPool = _phaseECrabBrickPool
        };

        _phaseECrabNode = new Node3D { Name = "MobileCrabPlatform" };
        _phaseEMountsRoot.AddChild(_phaseECrabNode);

        _phaseECrabCarapaceNode = new VoxelChunkNode { Name = "CrabCarapaceChunk" };
        _phaseECrabNode.AddChild(_phaseECrabCarapaceNode);

        int legCount = _phaseECrabEngine.LegCount;
        float legLength = _phaseECrabEngine.LegLengthMeters;
        _phaseECrabLegSegmentLen = 0.5f * MobileCrabPlatformEngine.MaxLegReachRatio * legLength;

        float legThickness = MathF.Max(0.18f, 0.075f * legLength);
        ToolMicroVoxel[] upperVoxels = CreatureMicroVoxelSculptor.BuildArticulatedLimb(
            legThickness, _phaseECrabLegSegmentLen, legThickness, 142, 60, 36, hasClawTip: false);
        ToolMicroVoxel[] lowerVoxels = CreatureMicroVoxelSculptor.BuildArticulatedLimb(
            legThickness * 0.78f, _phaseECrabLegSegmentLen, legThickness * 0.78f, 178, 86, 46, hasClawTip: true);
        ShiftMicroVoxelsToOriginBottomY(upperVoxels, _phaseECrabLegSegmentLen * 0.5f);
        ShiftMicroVoxelsToOriginBottomY(lowerVoxels, _phaseECrabLegSegmentLen * 0.5f);

        ArrayMesh upperMesh = VoxelToolMeshBuilder.BuildMesh(upperVoxels);
        ArrayMesh lowerMesh = VoxelToolMeshBuilder.BuildMesh(lowerVoxels);
        StandardMaterial3D crabLimbMat = VoxelToolMeshBuilder.CreateMaterial(); // CullMode.Back

        _phaseECrabUpperLegs = new MeshInstance3D[legCount];
        _phaseECrabLowerLegs = new MeshInstance3D[legCount];
        for (int i = 0; i < legCount; i++)
        {
            _phaseECrabUpperLegs[i] = new MeshInstance3D { Name = $"CrabLegUpper{i}", Mesh = upperMesh, MaterialOverride = crabLimbMat };
            _phaseECrabLowerLegs[i] = new MeshInstance3D { Name = $"CrabLegLower{i}", Mesh = lowerMesh, MaterialOverride = crabLimbMat };
            _phaseECrabNode.AddChild(_phaseECrabUpperLegs[i]);
            _phaseECrabNode.AddChild(_phaseECrabLowerLegs[i]);
        }

        // Micro-voxel carved crab mandibles / sensory cluster (CreatureMicroVoxelSculptor.BuildCavernQuadruped)
        ToolMicroVoxel[] headVoxels = CreatureMicroVoxelSculptor.BuildCavernQuadruped(isPredator: true);
        _phaseECrabHeadCluster = new MeshInstance3D
        {
            Name = "CrabCephalonMicroMesh",
            Mesh = VoxelToolMeshBuilder.BuildMesh(headVoxels),
            MaterialOverride = crabLimbMat,
            Scale = Vector3.One * 1.6f
        };
        _phaseECrabNode.AddChild(_phaseECrabHeadCluster);

        // Build Flying Mount micro-voxel rigs (body from CreatureMicroVoxelSculptor + sculpted wing membranes)
        int mountCount = Math.Min(_phaseEFlyingMountEngine.MountCount, PhaseEMaxMountsRendered);
        _phaseERenderedMountCount = mountCount;
        for (int i = 0; i < mountCount; i++)
        {
            FlyingMountState m = _phaseEFlyingMountEngine.Mounts[i];
            var flyerRoot = new Node3D { Name = $"FlyingMount{i}" };
            _phaseEMountsRoot.AddChild(flyerRoot);

            ToolMicroVoxel[] bodyVoxels = m.Kind == FlyingMountKind.CavernWyvern
                ? CreatureMicroVoxelSculptor.BuildCavernLizard(CreatureSpeciesId.CyanLizard)
                : CreatureMicroVoxelSculptor.BuildBatfly();

            float bodyScale = m.Kind == FlyingMountKind.CavernWyvern ? 2.4f : 4.2f;
            var bodyMeshInst = new MeshInstance3D
            {
                Name = "MountBodyMicroMesh",
                Mesh = VoxelToolMeshBuilder.BuildMesh(bodyVoxels),
                MaterialOverride = crabLimbMat,
                Scale = Vector3.One * bodyScale
            };
            flyerRoot.AddChild(bodyMeshInst);

            float halfSpan = m.WingspanMeters * 0.5f;
            ArrayMesh leftWingMesh = VoxelToolMeshBuilder.BuildMesh(BuildMicroVoxelWing(halfSpan, isRight: false, m.Kind));
            ArrayMesh rightWingMesh = VoxelToolMeshBuilder.BuildMesh(BuildMicroVoxelWing(halfSpan, isRight: true, m.Kind));

            var leftWing = new MeshInstance3D
            {
                Name = "LeftWingMicroMesh",
                Mesh = leftWingMesh,
                MaterialOverride = crabLimbMat,
                Position = new Vector3(-0.35f, 0.25f, 0f)
            };
            var rightWing = new MeshInstance3D
            {
                Name = "RightWingMicroMesh",
                Mesh = rightWingMesh,
                MaterialOverride = crabLimbMat,
                Position = new Vector3(0.35f, 0.25f, 0f)
            };
            flyerRoot.AddChild(leftWing);
            flyerRoot.AddChild(rightWing);

            _phaseEFlyerRoots[i] = flyerRoot;
            _phaseEFlyerBodies[i] = bodyMeshInst;
            _phaseEFlyerLeftWings[i] = leftWing;
            _phaseEFlyerRightWings[i] = rightWing;
        }
    }

    private static void ShiftMicroVoxelsToOriginBottomY(ToolMicroVoxel[] voxels, float shiftY)
    {
        for (int i = 0; i < voxels.Length; i++)
        {
            ToolMicroVoxel v = voxels[i];
            voxels[i] = new ToolMicroVoxel(
                new SVector3(v.LocalPosition.X, v.LocalPosition.Y + shiftY, v.LocalPosition.Z),
                v.Size,
                v.ColorRgba,
                v.Material,
                v.Flags);
        }
    }

    private static ToolMicroVoxel[] BuildMicroVoxelWing(float halfSpanMeters, bool isRight, FlyingMountKind kind)
    {
        const float cell = 0.14f;
        int spanCells = Math.Max(4, (int)MathF.Round(halfSpanMeters / cell));
        int chordCells = Math.Max(3, (int)MathF.Round((halfSpanMeters * 0.42f) / cell));
        var list = new System.Collections.Generic.List<ToolMicroVoxel>(spanCells * chordCells);

        uint sparColor = kind == FlyingMountKind.CavernWyvern ? 0xFF3E788E : 0xFF426A9A;
        uint membraneColor = kind == FlyingMountKind.CavernWyvern ? 0xFF66C8D8 : 0xFF7FAEE0;
        float dirSign = isRight ? 1.0f : -1.0f;

        for (int ix = 0; ix < spanCells; ix++)
        {
            float t = ix / (float)Math.Max(1, spanCells - 1);
            int localChord = Math.Max(1, (int)MathF.Round(chordCells * (1.0f - 0.55f * t)));
            float sweepZ = -t * halfSpanMeters * 0.25f;
            for (int iz = 0; iz < localChord; iz++)
            {
                bool isLeadingSpar = iz == localChord - 1;
                float px = dirSign * ((ix + 0.5f) * cell);
                float pz = sweepZ + ((iz - localChord * 0.4f) * cell);
                float py = MathF.Sin(t * MathF.PI * 0.5f) * 0.12f;
                list.Add(new ToolMicroVoxel(
                    new SVector3(px, py, pz),
                    new SVector3(cell, isLeadingSpar ? cell * 0.8f : cell * 0.35f, cell),
                    isLeadingSpar ? sparColor : membraneColor,
                    MaterialId.Bone));
            }
        }
        return list.ToArray();
    }

    private static Transform3D AlignMicroLimbSegment(Vector3 start, Vector3 end)
    {
        Vector3 delta = end - start;
        float len = delta.Length();
        if (len < 1e-4f) return new Transform3D(Basis.Identity, start);
        Vector3 y = delta / len;
        Vector3 helper = MathF.Abs(y.Dot(Vector3.Up)) > 0.95f ? Vector3.Right : Vector3.Up;
        Vector3 x = helper.Cross(y).Normalized();
        Vector3 z = x.Cross(y);
        return new Transform3D(new Basis(x, y, z), start);
    }

    private bool TryHandlePhaseEMobileMountsCommand(string verb, string[] parts)
    {
        if (verb != "/mounts")
        {
            return false;
        }

        if (parts.Length >= 4 && parts[1].Equals("goal", StringComparison.OrdinalIgnoreCase)
            && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gx)
            && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gz))
        {
            float gy = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(gx), (int)MathF.Floor(gz)) + 3.5f
                : _shelterCenterPos.Y + 3.5f;
            _phaseECrabGoalQueue.Enqueue(new SVector3(gx, gy, gz));
            _commandChat?.AddLogMessage($"[color=#ffab40]🦀 Phase E2 Crab Platform:[/color] Queued roaming goal ({gx:F1}, {gy:F1}, {gz:F1}).");
            return true;
        }

        PhaseEMobileMountsPacket? packet = _phaseEMountsSnapshotBuffer?.Current;
        if (packet == null || !packet.Active)
        {
            _commandChat?.AddLogMessage("[color=#ff9800]🦀 Phase E2 Mobile Mounts:[/color] Snapshot not active yet.");
            return true;
        }

        _commandChat?.AddLogMessage(
            $"[color=#ffab40]🦀 Phase E2 Mobile Mounts:[/color] CrabPos=({packet.Crab.BodyCenterWorld.X:F1}, {packet.Crab.BodyCenterWorld.Y:F1}, {packet.Crab.BodyCenterWorld.Z:F1}) | " +
            $"Legs={packet.Crab.LegCount} | FlyingMounts={packet.MountCount}");
        return true;
    }
}
