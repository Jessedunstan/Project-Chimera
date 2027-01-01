using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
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
        public readonly SVector3[] MountSeatPositions = new SVector3[PhaseEMaxMountsRendered];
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
    private readonly ConcurrentQueue<(int MountIndex, FlyingMountInput Input)> _phaseEFlyerInputQueue = new();
    private volatile int _phaseEMountedFlyerIndex = -1;
    private volatile bool _phaseESteeringCrab;
    private readonly object _phaseECrabSteerLock = new();
    private bool _phaseECrabSteerActive;
    private float _phaseECrabSteerMoveX;
    private float _phaseECrabSteerMoveZ;
    private float _phaseECrabSteerCamYaw;
    private int _phaseECrabObstacleTicks;
    private int _phaseECrabAvoidCooldownTicks;
    private int _phaseECrabAvoidTurnSign = 1;
    private int _phaseECrabSideLockTicks;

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
        if (_voxelWorld != null)
        {
            var crabHalf = new SVector3(2.5f, 1.5f, 2.5f);
            if (AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(crabStart, crabHalf)))
            {
                AabbVoxelCollider.MoveAlongAxis(_voxelWorld, ref crabStart, crabHalf, 1, 4.0f);
            }
        }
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
            while (_phaseEFlyerInputQueue.TryDequeue(out var fin))
            {
                _phaseEFlyingMountEngine.SetMountInput(fin.MountIndex, in fin.Input);
            }

            bool steerActive;
            float steerX, steerZ, steerCamYaw;
            lock (_phaseECrabSteerLock)
            {
                steerActive = _phaseECrabSteerActive;
                steerX = _phaseECrabSteerMoveX;
                steerZ = _phaseECrabSteerMoveZ;
                steerCamYaw = _phaseECrabSteerCamYaw;
            }

            if (steerActive)
            {
                _phaseECrabObstacleTicks = 0;
                _phaseECrabAvoidCooldownTicks = 0;
                float lenSq = steerX * steerX + steerZ * steerZ;
                if (lenSq > 0.001f)
                {
                    float camFwdX = -MathF.Sin(steerCamYaw);
                    float camFwdZ = -MathF.Cos(steerCamYaw);
                    float camRightX = MathF.Cos(steerCamYaw);
                    float camRightZ = -MathF.Sin(steerCamYaw);
                    float localFwd = steerX * camFwdX + steerZ * camFwdZ;
                    float localStrafe = steerX * camRightX + steerZ * camRightZ;

                    if (localFwd < -0.45f && MathF.Abs(localStrafe) < 0.35f)
                    {
                        _phaseECrabEngine.SetDirectSteer(-0.65f, 0f);
                    }
                    else
                    {
                        float targetHeading = MathF.Atan2(steerX, steerZ);
                        _phaseECrabEngine.SetDirectSteerDirection(1.0f, targetHeading);
                    }
                }
                else
                {
                    _phaseECrabEngine.SetDirectSteer(0f, 0f);
                }
            }
            else
            {
                if (_phaseECrabEngine.IsDirectSteering)
                {
                    _phaseECrabEngine.ClearDirectSteer();
                }

                if (_voxelWorld != null)
                {
                    if (_phaseECrabAvoidCooldownTicks > 0) _phaseECrabAvoidCooldownTicks--;
                    if (_phaseECrabSideLockTicks > 0) _phaseECrabSideLockTicks--;

                    SVector3 crabPos = _phaseECrabEngine.BodyCenterWorld;
                    float h = _phaseECrabEngine.HeadingRad;
                    SVector3 rayOrigin = crabPos + new SVector3(0f, 1.55f, 0f);
                    SVector3 crabFwd = new(MathF.Sin(h), 0f, MathF.Cos(h));
                    const float probeRange = 6.5f;

                    bool centerBlocked = VoxelRaycast.Cast(_voxelWorld, rayOrigin, crabFwd, maxDistance: probeRange, out _);
                    if (centerBlocked)
                    {
                        _phaseECrabObstacleTicks++;
                    }
                    else if (_phaseECrabObstacleTicks > 0)
                    {
                        _phaseECrabObstacleTicks--;
                    }

                    if (_phaseECrabObstacleTicks >= 10 && _phaseECrabAvoidCooldownTicks == 0)
                    {
                        const float whiskerAngle = 0.4886922f; // 28 deg
                        SVector3 leftDir = new(MathF.Sin(h + whiskerAngle), 0f, MathF.Cos(h + whiskerAngle));
                        SVector3 rightDir = new(MathF.Sin(h - whiskerAngle), 0f, MathF.Cos(h - whiskerAngle));
                        float leftClear = VoxelRaycast.Cast(_voxelWorld, rayOrigin, leftDir, maxDistance: probeRange, out var leftHit)
                            ? leftHit.Distance : probeRange;
                        float rightClear = VoxelRaycast.Cast(_voxelWorld, rayOrigin, rightDir, maxDistance: probeRange, out var rightHit)
                            ? rightHit.Distance : probeRange;

                        if (_phaseECrabSideLockTicks == 0)
                        {
                            _phaseECrabAvoidTurnSign = leftClear >= rightClear ? 1 : -1;
                            _phaseECrabSideLockTicks = 45;
                        }

                        float steerAngle = h + _phaseECrabAvoidTurnSign * 0.95f;
                        SVector3 clearanceDir = new(MathF.Sin(steerAngle), 0f, MathF.Cos(steerAngle));
                        _phaseECrabEngine.SetRoamingTarget(crabPos + clearanceDir * 14.0f);
                        _phaseECrabObstacleTicks = 0;
                        _phaseECrabAvoidCooldownTicks = 60;
                    }
                }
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
            packet.MountSeatPositions[i] = _phaseEFlyingMountEngine.GetRiderSeatWorldPosition(i);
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

    /// <summary>
    /// Raycasts the Phase E2 Giant Crab carapace chunk in local space via <see cref="VoxelRaycast.Cast"/>
    /// and rejects hits occluded by closer solid terrain in <see cref="VoxelWorld"/>.
    /// </summary>
    private bool TryRaycastPhaseECrabCarapace(SVector3 worldOrigin, SVector3 worldDir, float maxDist, out VoxelRaycastHit hit)
    {
        hit = VoxelRaycastHit.None;
        if (_phaseECrabEngine == null) return false;

        lock (_phaseEMountsLock)
        {
            SVector3 localOrigin = _phaseECrabEngine.WorldToLocal(worldOrigin);
            SVector3 localDir = SVector3.Transform(worldDir, SQuat.Conjugate(_phaseECrabEngine.Orientation));
            if (!VoxelRaycast.Cast(_phaseECrabEngine.CarapaceChunk, localOrigin, localDir, maxDistance: maxDist, out hit))
            {
                return false;
            }
        }

        if (_voxelWorld != null &&
            VoxelRaycast.Cast(_voxelWorld, worldOrigin, worldDir, maxDistance: maxDist, out var worldHit) &&
            worldHit.Distance < hit.Distance)
        {
            hit = VoxelRaycastHit.None;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Right-click interaction for Phase E2 Mobile Mounts: builds onto the Giant Crab carapace via
    /// <see cref="VoxelRaycast.Cast"/> or mounts/dismounts a <see cref="FlyingMountEngine"/> mount with
    /// unobstructed line-of-sight and <see cref="AabbVoxelCollider"/> clearance.
    /// </summary>
    private bool TryHandlePhaseEMobileMountsInteraction(
        SVector3 origin,
        SVector3 dir,
        float maxDist,
        SimItemArchetypeId heldArchetype)
    {
        if (_phaseECrabEngine == null || _phaseEFlyingMountEngine == null || _voxelWorld == null)
        {
            return false;
        }

        if (TryRaycastPhaseECrabCarapace(origin, dir, maxDist, out var crabHit) && heldArchetype != SimItemArchetypeId.None)
        {
            var simDef = SimItemArchetypeRegistry.GetDefinition(heldArchetype);
            MaterialId mat = simDef.DefaultMaterial != MaterialId.None ? simDef.DefaultMaterial : MaterialId.WoodOak;
            var (px, py, pz) = crabHit.PlacementVoxel;
            if ((uint)px < VoxelChunk.SizeX && (uint)py < VoxelChunk.SizeY && (uint)pz < VoxelChunk.SizeZ)
            {
                SVector3 worldCellMin;
                lock (_phaseEMountsLock)
                {
                    worldCellMin = _phaseECrabEngine.LocalToWorld(new SVector3(px + 0.5f, py, pz + 0.5f));
                }
                var cellBox = Chimera.Core.Physics.Aabb.FromFeetCenter(worldCellMin, new SVector3(0.45f, 0.45f, 0.45f));
                var heroBox = Chimera.Core.Physics.Aabb.FromFeetCenter(_heroKinematicBody.Position, _heroKinematicBody.HalfExtents);
                bool overlapsHero = cellBox.Intersects(in heroBox);
                if (!overlapsHero)
                {
                    _phaseECrabPlaceQueue.Enqueue((px, py, pz, mat));
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = $"Built {mat} block on Phase E2 Crab Carapace at ({px}, {py}, {pz})";
                    return true;
                }
            }
        }

        return TryTogglePhaseEFlyingMountRide(origin, dir, maxDist);
    }

    private bool TryTogglePhaseEFlyingMountRide(SVector3 origin, SVector3 dir, float maxDist)
    {
        if (_phaseEFlyingMountEngine == null || _voxelWorld == null) return false;

        if (_phaseEMountedFlyerIndex >= 0)
        {
            SVector3 dismountPos;
            bool ok;
            lock (_phaseEMountsLock)
            {
                ok = _phaseEFlyingMountEngine.TryDismountRider(_phaseEMountedFlyerIndex, out dismountPos);
            }
            _phaseEMountedFlyerIndex = -1;
            if (ok)
            {
                var safeBody = new KinematicBodyState(dismountPos, _heroKinematicBody.HalfExtents);
                AabbVoxelCollider.Step(_voxelWorld, ref safeBody, default, _stratigraphy);
                _heroKinematicBody.Position = safeBody.Position;
                _heroKinematicBody.Velocity = SVector3.Zero;
            }
            _commandChat?.AddLogMessage("[color=#80deea]🪽 Dismounted Phase E2 Flying Mount.[/color]");
            return true;
        }

        int targetMount = -1;
        SVector3 seatPos = default;
        lock (_phaseEMountsLock)
        {
            var mounts = _phaseEFlyingMountEngine.Mounts;
            float bestProj = maxDist;
            for (int i = 0; i < mounts.Length; i++)
            {
                SVector3 toMount = mounts[i].Position - origin;
                float proj = SVector3.Dot(toMount, dir);
                if (proj <= 0.0f || proj > bestProj) continue;
                SVector3 closest = origin + dir * proj;
                if (SVector3.DistanceSquared(closest, mounts[i].Position) <= 3.24f)
                {
                    bestProj = proj;
                    targetMount = i;
                    seatPos = _phaseEFlyingMountEngine.GetRiderSeatWorldPosition(i);
                }
            }
        }

        if (targetMount < 0) return false;

        SVector3 toSeat = seatPos - origin;
        float seatDist = toSeat.Length();
        if (seatDist > 0.1f &&
            VoxelRaycast.Cast(_voxelWorld, origin, toSeat / seatDist, maxDistance: seatDist, out var wallHit) &&
            wallHit.Distance + 0.35f < seatDist)
        {
            return false;
        }

        lock (_phaseEMountsLock)
        {
            if (!_phaseEFlyingMountEngine.TryMountRider(targetMount, riderEntityId: 1u))
            {
                return false;
            }
        }
        _phaseEMountedFlyerIndex = targetMount;
        _commandChat?.AddLogMessage($"[color=#80deea]🪽 Mounted Phase E2 Flying Mount #{targetMount + 1}![/color]");
        return true;
    }

    private void UpdatePhaseECrabSteerState(bool active, System.Numerics.Vector2 moveDir)
    {
        float camYaw = _cameraController?.HeroYaw ?? 0f;
        lock (_phaseECrabSteerLock)
        {
            _phaseECrabSteerActive = active;
            _phaseECrabSteerMoveX = moveDir.X;
            _phaseECrabSteerMoveZ = moveDir.Y;
            _phaseECrabSteerCamYaw = camYaw;
        }
    }

    private bool TryToggleActivePhaseEMountDismount()
    {
        if (_phaseEMountedFlyerIndex >= 0 && _phaseEFlyingMountEngine != null && _voxelWorld != null)
        {
            SVector3 dismountPos;
            bool ok;
            lock (_phaseEMountsLock)
            {
                ok = _phaseEFlyingMountEngine.TryDismountRider(_phaseEMountedFlyerIndex, out dismountPos);
            }
            _phaseEMountedFlyerIndex = -1;
            if (ok)
            {
                var safeBody = new KinematicBodyState(dismountPos, _heroKinematicBody.HalfExtents);
                AabbVoxelCollider.Step(_voxelWorld, ref safeBody, default, _stratigraphy);
                _heroKinematicBody.Position = safeBody.Position;
                _heroKinematicBody.Velocity = SVector3.Zero;
            }
            _commandChat?.AddLogMessage("[color=#80deea]🪽 Dismounted Phase E2 Flying Mount.[/color]");
            return true;
        }

        if (_phaseESteeringCrab)
        {
            _phaseESteeringCrab = false;
            UpdatePhaseECrabSteerState(active: false, System.Numerics.Vector2.Zero);
            _commandChat?.AddLogMessage("[color=#ffab40]🦀 Released Phase E2 Mobile Crab steering saddle.[/color]");
            return true;
        }

        return false;
    }

    private static bool IsHeroOnPhaseECrabCarapace(
        SVector3 heroPos,
        SVector3 crabCenter,
        SQuat crabOrient,
        SVector3 crabHalfExtents)
    {
        SVector3 localFeet = SVector3.Transform(heroPos - crabCenter, SQuat.Conjugate(crabOrient));
        return MathF.Abs(localFeet.X) <= crabHalfExtents.X + 0.35f &&
               MathF.Abs(localFeet.Z) <= crabHalfExtents.Z + 0.35f &&
               localFeet.Y >= crabHalfExtents.Y - 0.5f &&
               localFeet.Y <= crabHalfExtents.Y + 2.5f;
    }

    private void BoardPhaseECrabCarapaceIfOffDeck(
        SVector3 heroPos,
        SVector3 crabCenter,
        SQuat crabOrient,
        SVector3 crabHalfExtents)
    {
        if (!IsHeroOnPhaseECrabCarapace(heroPos, crabCenter, crabOrient, crabHalfExtents))
        {
            SVector3 deckTop = crabCenter + SVector3.Transform(new SVector3(0f, crabHalfExtents.Y + 0.15f, 0f), crabOrient);
            TeleportHero(new Vector3(deckTop.X, deckTop.Y, deckTop.Z));
        }
    }

    private bool TryMountNearestPhaseEMountWithF(SVector3 heroPos)
    {
        if (_phaseECrabEngine != null && TryGetPhaseECrabCarapaceBounds(out SVector3 crabCenter, out SQuat crabOrient, out SVector3 crabHalfExtents, out _))
        {
            if (SVector3.DistanceSquared(heroPos, crabCenter) <= 64.0f)
            {
                BoardPhaseECrabCarapaceIfOffDeck(heroPos, crabCenter, crabOrient, crabHalfExtents);
                _phaseESteeringCrab = true;
                UpdatePhaseECrabSteerState(active: true, System.Numerics.Vector2.Zero);
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 Mounted Phase E2 Mobile Crab! Use WASD to drive, [F] to release.[/color]");
                return true;
            }
        }

        if (_phaseEFlyingMountEngine != null && _voxelWorld != null)
        {
            int idx = _phaseEFlyingMountEngine.FindNearestMount(heroPos, 10.0f);
            if (idx >= 0)
            {
                lock (_phaseEMountsLock)
                {
                    if (_phaseEFlyingMountEngine.TryMountRider(idx, riderEntityId: 1u))
                    {
                        _phaseEMountedFlyerIndex = idx;
                        _commandChat?.AddLogMessage($"[color=#80deea]🪽 Mounted Phase E2 Flying Mount #{idx + 1}! Use WASD/Space/Ctrl to fly, [F] to dismount.[/color]");
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private bool TryStepHeroSteeringPhaseECrab(in KinematicInput intent)
    {
        if (!_phaseESteeringCrab || _phaseECrabEngine == null || _voxelWorld == null)
        {
            return false;
        }

        UpdatePhaseECrabSteerState(active: true, intent.MoveDirection);
        var rideIntent = new KinematicInput(System.Numerics.Vector2.Zero, intent.Jump, intent.Dive);
        AabbVoxelCollider.Step(_voxelWorld, ref _heroKinematicBody, in rideIntent, _stratigraphy);
        return true;
    }

    /// <summary>
    /// Steps mounted Phase E2 Flying Mount controls and enforces <see cref="AabbVoxelCollider"/> world-voxel
    /// clearance for the rider against <see cref="VoxelWorld"/> (0B steady-state GC).
    /// </summary>
    private bool TryStepPhaseEMountedRider(ref KinematicBodyState riderBody, in KinematicInput intent)
    {
        if (_phaseEMountedFlyerIndex < 0 || _phaseEFlyingMountEngine == null || _voxelWorld == null)
        {
            return false;
        }

        float yaw = _cameraController?.HeroYaw ?? 0f;
        var fwd = new System.Numerics.Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        var right = new System.Numerics.Vector2(MathF.Cos(yaw), -MathF.Sin(yaw));
        float throttle = System.Numerics.Vector2.Dot(intent.MoveDirection, fwd);
        float steer = System.Numerics.Vector2.Dot(intent.MoveDirection, right);

        var mountInput = new FlyingMountInput
        {
            SteerYaw = Math.Clamp(-steer, -1f, 1f),
            Pitch = Math.Clamp(throttle * 0.65f + (intent.Jump ? 0.45f : (intent.Dive ? -0.55f : 0f)), -1f, 1f),
            Flap = (byte)(intent.Jump || throttle > 0.1f ? 1 : 0),
            FoldWings = (byte)(intent.Dive && !intent.Jump ? 1 : 0),
            Boost = 0
        };
        _phaseEFlyerInputQueue.Enqueue((_phaseEMountedFlyerIndex, mountInput));

        PhaseEMobileMountsPacket packet = _phaseEMountsSnapshotBuffer!.Current;
        SVector3 seatPos = (uint)_phaseEMountedFlyerIndex < (uint)packet.MountCount
            ? packet.MountSeatPositions[_phaseEMountedFlyerIndex]
            : packet.Mounts[0].Position;

        SVector3 delta = seatPos - riderBody.Position;
        SVector3 feet = riderBody.Position;
        AabbVoxelCollider.MoveAlongAxis(_voxelWorld, ref feet, riderBody.HalfExtents, 1, delta.Y);
        AabbVoxelCollider.MoveAlongAxis(_voxelWorld, ref feet, riderBody.HalfExtents, 0, delta.X);
        AabbVoxelCollider.MoveAlongAxis(_voxelWorld, ref feet, riderBody.HalfExtents, 2, delta.Z);
        if (AabbVoxelCollider.Overlaps(_voxelWorld, Chimera.Core.Physics.Aabb.FromFeetCenter(feet, riderBody.HalfExtents)))
        {
            AabbVoxelCollider.Step(_voxelWorld, ref riderBody, in intent, _stratigraphy);
        }
        else
        {
            riderBody.Position = feet;
            riderBody.Velocity = SVector3.Zero;
        }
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

        if (parts.Length >= 2 && parts[1].Equals("dismount", StringComparison.OrdinalIgnoreCase))
        {
            if (TryToggleActivePhaseEMountDismount())
            {
                return true;
            }
            if (_phaseEMountedFlyerIndex >= 0 && _cameraController != null)
            {
                var cam = _cameraController.Camera;
                TryTogglePhaseEFlyingMountRide(
                    new SVector3(cam.GlobalPosition.X, cam.GlobalPosition.Y, cam.GlobalPosition.Z),
                    new SVector3(-cam.GlobalTransform.Basis.Z.X, -cam.GlobalTransform.Basis.Z.Y, -cam.GlobalTransform.Basis.Z.Z),
                    10.0f);
            }
            return true;
        }

        if (parts.Length >= 2 && parts[1].Equals("ride", StringComparison.OrdinalIgnoreCase))
        {
            bool wantsCrab = parts.Length >= 3 && parts[2].Equals("crab", StringComparison.OrdinalIgnoreCase);
            if (wantsCrab)
            {
                if (_phaseECrabEngine == null || !TryGetPhaseECrabCarapaceBounds(out SVector3 crabCenter, out SQuat crabOrient, out SVector3 crabHalfExtents, out _))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]Phase E2 Mobile Crab is not active yet.[/color]");
                    return true;
                }
                if (_phaseEMountedFlyerIndex >= 0)
                {
                    TryToggleActivePhaseEMountDismount();
                }
                SVector3 heroPos;
                lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
                BoardPhaseECrabCarapaceIfOffDeck(heroPos, crabCenter, crabOrient, crabHalfExtents);
                _phaseESteeringCrab = true;
                UpdatePhaseECrabSteerState(active: true, System.Numerics.Vector2.Zero);
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 Mounted Phase E2 Mobile Crab via /mounts ride crab! Use WASD to drive, [F] or /mounts dismount to release.[/color]");
                return true;
            }

            if (_phaseEFlyingMountEngine != null && _voxelWorld != null)
            {
                int idx = _phaseEFlyingMountEngine.FindNearestMount(_heroKinematicBody.Position, 64.0f);
                if (idx >= 0)
                {
                    lock (_phaseEMountsLock)
                    {
                        if (_phaseEFlyingMountEngine.TryMountRider(idx, 1u))
                        {
                            _phaseEMountedFlyerIndex = idx;
                        }
                    }
                    _commandChat?.AddLogMessage($"[color=#80deea]🪽 Mounted Phase E2 Flying Mount #{idx + 1} via /mounts ride.[/color]");
                }
                return true;
            }
        }

        if (parts.Length >= 4 && parts[1].Equals("goal", StringComparison.OrdinalIgnoreCase)
            && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gx)
            && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gz))
        {
            float gy = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(gx), (int)MathF.Floor(gz)) + 3.5f
                : _shelterCenterPos.Y + 3.5f;
            if (_voxelWorld != null &&
                VoxelRaycast.Cast(_voxelWorld, new SVector3(gx, gy + 12.0f, gz), -SVector3.UnitY, 24.0f, out var goalGround))
            {
                gy = goalGround.VoxelY + 4.5f;
            }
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
            $"Legs={packet.Crab.PlantedFootCount}/{packet.Crab.LegCount} | Traction={packet.Crab.Traction01:F2} | DrivingCrab={_phaseESteeringCrab} | FlyingMounts={packet.MountCount}");
        return true;
    }
}
