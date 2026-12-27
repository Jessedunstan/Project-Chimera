using System;
using System.Globalization;
using Godot;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Multiplayer;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Vehicles;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GQuat = Godot.Quaternion;
using GVector3 = Godot.Vector3;
using SQuat = System.Numerics.Quaternion;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz simulation bridge for Co-op Airship Crew Stations (helm, sail trim, ballast,
/// broadside reload, relative-frame deck walking) and Deterministic Multiverse Portal Caravan Sync.
/// Ready for Integrator hookup in CommandChat and SimulationWorker; zero steady-state GC.
/// </summary>
public partial class MainWorld
{
    public sealed class CoopAirshipAndGateSnapshotFrame
    {
        public const int MaxHullCells = 16 * 12 * 24;

        public readonly CrewStationState[] Stations = new CrewStationState[AirshipCrewStationEngine.MaxStations];
        public readonly CrewMemberDeckState[] Crew = new CrewMemberDeckState[AirshipCrewStationEngine.MaxCrew];
        public readonly PortalCaravanGoodEntry[] LocalGoods = new PortalCaravanGoodEntry[PortalCaravanSyncEngine.MaxLocalGoods];
        public readonly PortalCaravanColonistEntry[] LocalColonists = new PortalCaravanColonistEntry[PortalCaravanSyncEngine.MaxLocalColonists];
        public readonly MaterialId[] HullCells = new MaterialId[MaxHullCells];

        public int StationCount;
        public int CrewCount;
        public int LocalGoodCount;
        public int LocalColonistCount;
        public int HullSizeX;
        public int HullSizeY;
        public int HullSizeZ;
        public int HullIntactCount;
        public uint HullChecksum;
        public AirshipDeckTransform DeckTransform;
        public AirshipAggregateControlOutput AirshipControl;
        public PortalCaravanSyncSnapshot CaravanSync;
        public ulong MicroTickIndex;
        public bool Initialized;
    }

    private readonly object _coopAirshipAndGateLock = new();
    private readonly AirshipCrewStationEngine _airshipCrewEngine = new();
    private readonly PortalCaravanSyncEngine _portalCaravanSyncEngine = new();
    private readonly CoopAirshipAndGateSnapshotFrame[] _coopAirshipAndGateFrames =
    {
        new CoopAirshipAndGateSnapshotFrame(),
        new CoopAirshipAndGateSnapshotFrame(),
    };
    private DoubleBufferedSnapshot<CoopAirshipAndGateSnapshotFrame>? _coopAirshipAndGateSnapshotBuffer;
    private int _coopAirshipAndGateBufIdx;
    private bool _coopAirshipAndGateInitialized;

    private Node3D? _coopAirshipRoot;
    private MeshInstance3D? _coopAirshipHullMeshInstance;
    private StandardMaterial3D? _coopAirshipHullMaterial;
    private uint _lastRenderedCoopHullChecksum;
    private readonly HumanoidVoxelRigNode?[] _coopCrewRigs = new HumanoidVoxelRigNode?[AirshipCrewStationEngine.MaxCrew];
    private readonly Label3D?[] _coopCrewLabels = new Label3D?[AirshipCrewStationEngine.MaxCrew];
    private readonly ulong[] _coopCrewLastIds = new ulong[AirshipCrewStationEngine.MaxCrew];
    private readonly float[] _coopCrewWalkPhases = new float[AirshipCrewStationEngine.MaxCrew];
    private readonly Label3D?[] _coopStationLabels = new Label3D?[AirshipCrewStationEngine.MaxStations];
    private readonly int[] _coopStationLastCacheKey = new int[AirshipCrewStationEngine.MaxStations];

    /// <summary>Lock-free snapshot of co-op airship crew stations and portal caravan ledger.</summary>
    public CoopAirshipAndGateSnapshotFrame? LatestCoopAirshipAndGateSnapshot =>
        _coopAirshipAndGateSnapshotBuffer?.Current;

    public void InitializeCoopAirshipAndGateSync()
    {
        _coopAirshipAndGateSnapshotBuffer ??=
            new DoubleBufferedSnapshot<CoopAirshipAndGateSnapshotFrame>(_coopAirshipAndGateFrames[0]);

        lock (_coopAirshipAndGateLock)
        {
            if (_coopAirshipAndGateInitialized) return;

            ulong seed = _config.Seed != 0UL ? _config.Seed : 0x3249654F4F44954UL;
            int ax = (int)MathF.Floor(_heroKinematicBody.Position.X);
            int az = (int)MathF.Floor(_heroKinematicBody.Position.Z);
            float groundY = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation(ax, az)
                : _heroKinematicBody.Position.Y;

            var airshipCenter = new SVector3(ax, groundY + 42.0f, az);
            _airshipCrewEngine.InitializeDefaultStations(airshipCenter);
            _airshipCrewEngine.TryBoardCrew(1UL, new SVector3(3.5f, 1.0f, 11.0f), out _);

            _portalCaravanSyncEngine.Initialize(seed);
            _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.MetalIron, 24);
            _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.MetalSteel, 12);
            _portalCaravanSyncEngine.TrySeedLocalGood(MaterialId.WoodOak, 32);
            _portalCaravanSyncEngine.TryRegisterLocalColonist(101UL, new FixedString64("Urist Gatewarden"), 78.0f, 0.96f, seed ^ 0xA11CEUL);
            _portalCaravanSyncEngine.TryRegisterLocalColonist(102UL, new FixedString64("Kogan Skyrigger"), 72.5f, 0.92f, seed ^ 0xB0B0UL);

            ProjectCoopAirshipAndGateSnapshotLocked((ulong)_currentSimMicroTick);
            _coopAirshipAndGateInitialized = true;
        }
    }

    public void StepCoopAirshipAndGateSync(ulong microTickIndex)
    {
        if (!_coopAirshipAndGateInitialized)
        {
            InitializeCoopAirshipAndGateSync();
        }

        SVector3 windVelocity = SampleDeterministicAirshipWind(microTickIndex);
        lock (_coopAirshipAndGateLock)
        {
            _airshipCrewEngine.Tick(microTickIndex, windVelocity, seaLevelY: 0.0f);
            _portalCaravanSyncEngine.Tick(microTickIndex);
            ProjectCoopAirshipAndGateSnapshotLocked(microTickIndex);
        }
    }

    public void ProjectCoopAirshipAndGateSnapshot(ulong microTickIndex)
    {
        lock (_coopAirshipAndGateLock)
        {
            ProjectCoopAirshipAndGateSnapshotLocked(microTickIndex);
        }
    }

    private void ProjectCoopAirshipAndGateSnapshotLocked(ulong microTickIndex)
    {
        if (_coopAirshipAndGateSnapshotBuffer == null)
        {
            _coopAirshipAndGateSnapshotBuffer =
                new DoubleBufferedSnapshot<CoopAirshipAndGateSnapshotFrame>(_coopAirshipAndGateFrames[0]);
        }

        _coopAirshipAndGateBufIdx ^= 1;
        CoopAirshipAndGateSnapshotFrame frame = _coopAirshipAndGateFrames[_coopAirshipAndGateBufIdx];

        ReadOnlySpan<CrewStationState> stations = _airshipCrewEngine.Stations;
        int stCount = Math.Min(stations.Length, frame.Stations.Length);
        stations[..stCount].CopyTo(frame.Stations);
        frame.StationCount = stCount;

        ReadOnlySpan<CrewMemberDeckState> crew = _airshipCrewEngine.Crew;
        int crCount = Math.Min(crew.Length, frame.Crew.Length);
        crew[..crCount].CopyTo(frame.Crew);
        frame.CrewCount = crCount;

        ReadOnlySpan<PortalCaravanGoodEntry> goods = _portalCaravanSyncEngine.LocalGoods;
        int gCount = Math.Min(goods.Length, frame.LocalGoods.Length);
        goods[..gCount].CopyTo(frame.LocalGoods);
        frame.LocalGoodCount = gCount;

        ReadOnlySpan<PortalCaravanColonistEntry> colonists = _portalCaravanSyncEngine.LocalColonists;
        int cCount = Math.Min(colonists.Length, frame.LocalColonists.Length);
        colonists[..cCount].CopyTo(frame.LocalColonists);
        frame.LocalColonistCount = cCount;

        ObbVehicleHullGrid hull = _airshipCrewEngine.HullGrid;
        frame.HullSizeX = hull.SizeX;
        frame.HullSizeY = hull.SizeY;
        frame.HullSizeZ = hull.SizeZ;
        int hullCellCount = Math.Min(hull.Cells.Length, frame.HullCells.Length);
        hull.Cells.AsSpan(0, hullCellCount).CopyTo(frame.HullCells);
        int intactVoxels = 0;
        uint hullChecksum = (uint)((hull.SizeX * 73856093) ^ (hull.SizeY * 19349663) ^ (hull.SizeZ * 83492791));
        for (int i = 0; i < hullCellCount; i++)
        {
            MaterialId m = hull.Cells[i];
            if (m != MaterialId.None) intactVoxels++;
            hullChecksum = (hullChecksum * 16777619u) ^ (uint)m;
        }
        frame.HullIntactCount = intactVoxels;
        frame.HullChecksum = hullChecksum;

        frame.DeckTransform = _airshipCrewEngine.DeckTransform;
        frame.AirshipControl = _airshipCrewEngine.LastOutput;
        frame.CaravanSync = _portalCaravanSyncEngine.GetTelemetrySnapshot();
        frame.MicroTickIndex = microTickIndex;
        frame.Initialized = true;

        _coopAirshipAndGateSnapshotBuffer.Publish(frame);
    }

    /// <summary>
    /// Renders the co-op airship's <see cref="ObbVehicleHullGrid"/> exposed voxel faces as a true CW
    /// <see cref="ArrayMesh"/>, plus <see cref="HumanoidVoxelRigNode"/> boarded crew and <see cref="Label3D"/>
    /// station markers (<c>Helm</c>, <c>SailTrim</c>, <c>Ballast</c>, <c>Broadside</c>). Zero steady-state GC.
    /// </summary>
    public void RenderCoopAirshipAndGateSync()
    {
        CoopAirshipAndGateSnapshotFrame? frame = LatestCoopAirshipAndGateSnapshot;
        if (frame == null || !frame.Initialized || frame.HullSizeX <= 0) return;

        EnsureCoopAirshipNodes();

        ref readonly AirshipDeckTransform xf = ref frame.DeckTransform;
        _coopAirshipRoot!.Position = new GVector3(xf.WorldCenter.X, xf.WorldCenter.Y, xf.WorldCenter.Z);
        _coopAirshipRoot.Quaternion = new GQuat(xf.Orientation.X, xf.Orientation.Y, xf.Orientation.Z, xf.Orientation.W);

        if (frame.HullChecksum != _lastRenderedCoopHullChecksum && _coopAirshipHullMeshInstance != null)
        {
            _coopAirshipHullMeshInstance.Mesh = BuildCoopAirshipHullArrayMesh(frame);
            _lastRenderedCoopHullChecksum = frame.HullChecksum;
        }

        // Station Label3D markers (Helm, SailTrim, Ballast, Broadside)
        SVector3 origin = xf.DeckLocalOrigin;
        int stCount = Math.Min(frame.StationCount, _coopStationLabels.Length);
        for (int i = 0; i < _coopStationLabels.Length; i++)
        {
            Label3D? lbl = _coopStationLabels[i];
            if (i >= stCount)
            {
                if (lbl != null) lbl.Visible = false;
                continue;
            }

            ref readonly CrewStationState st = ref frame.Stations[i];
            if (lbl == null)
            {
                lbl = new Label3D
                {
                    Name = $"CoopStationMarker_{i}",
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    FontSize = 36,
                    PixelSize = 0.006f,
                    OutlineSize = 8,
                    NoDepthTest = false,
                };
                _coopAirshipRoot.AddChild(lbl);
                _coopStationLabels[i] = lbl;
                _coopStationLastCacheKey[i] = int.MinValue;
            }

            lbl.Visible = true;
            lbl.Position = new GVector3(
                st.LocalPosition.X + origin.X,
                st.LocalPosition.Y + origin.Y + 1.45f,
                st.LocalPosition.Z + origin.Z);

            int pct = st.Role == StationRole.BroadsideReload
                ? (int)MathF.Round(st.ReloadProgress01 * 100.0f)
                : (int)MathF.Round(st.Effort01 * 100.0f);
            int mannedBit = st.IsManned ? 1 : 0;
            int cacheKey = mannedBit | ((int)st.Role << 2) | (pct << 6);
            if (_coopStationLastCacheKey[i] != cacheKey)
            {
                _coopStationLastCacheKey[i] = cacheKey;
                string roleName = st.Role switch
                {
                    StationRole.Helm => "Helm",
                    StationRole.SailTrim => "SailTrim",
                    StationRole.Ballast => "Ballast",
                    StationRole.BroadsideReload => "Broadside",
                    _ => "Station",
                };
                lbl.Text = st.IsManned
                    ? $"{roleName} [Manned {pct}%]"
                    : $"{roleName} [Open]";
                lbl.Modulate = st.IsManned
                    ? new GColor(0.45f, 0.96f, 0.62f)
                    : new GColor(0.95f, 0.84f, 0.42f);
            }
        }

        // Boarded crew HumanoidVoxelRigNodes in deck-local relative frame
        int crCount = Math.Min(frame.CrewCount, _coopCrewRigs.Length);
        const float frameDt = 1.0f / 60.0f;
        for (int i = 0; i < _coopCrewRigs.Length; i++)
        {
            if (i >= crCount || frame.Crew[i].IsBoarded == 0)
            {
                if (_coopCrewRigs[i] != null) _coopCrewRigs[i]!.Visible = false;
                continue;
            }

            ref readonly CrewMemberDeckState crew = ref frame.Crew[i];
            HumanoidVoxelRigNode rig = GetOrCreateCoopCrewRig(i);
            rig.Visible = true;

            SVector3 localPos = crew.LocalBody.Position + origin;
            float horizSpeed = MathF.Sqrt(
                (crew.LocalBody.Velocity.X * crew.LocalBody.Velocity.X) +
                (crew.LocalBody.Velocity.Z * crew.LocalBody.Velocity.Z));
            _coopCrewWalkPhases[i] = (_coopCrewWalkPhases[i] + horizSpeed * frameDt * 4.2f) % MathF.Tau;
            float legSwing = horizSpeed > 0.12f ? MathF.Sin(_coopCrewWalkPhases[i]) * (MathF.PI / 6.0f) : 0.0f;
            float armSwing = crew.IsAssignedToStation != 0
                ? -0.65f + MathF.Sin(frame.MicroTickIndex * 0.12f + i) * 0.25f
                : -legSwing;
            float facingYaw = horizSpeed > 0.12f
                ? MathF.Atan2(crew.LocalBody.Velocity.X, crew.LocalBody.Velocity.Z)
                : 0.0f;

            var pawnState = new PawnRenderState(
                EntityId: 950000UL + crew.CrewId,
                Position: localPos,
                RotationEuler: new SVector3(0.0f, facingYaw, 0.0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new SVector4(0.32f, 0.68f, 0.92f, 1.0f),
                BioluminescenceIntensity: 0.0f,
                StressLevel: crew.Fatigue01,
                IsInMentalBreak: false,
                LegSwingAngleRad: legSwing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 0);

            rig.UpdateFromRenderState(in pawnState);

            if (_coopCrewLabels[i] != null && _coopCrewLastIds[i] != crew.CrewId)
            {
                _coopCrewLastIds[i] = crew.CrewId;
                _coopCrewLabels[i]!.Text = $"Crew #{crew.CrewId}";
            }
        }
    }

    /// <summary>
    /// 0-byte GC relative-frame swept AABB deck &amp; hull collision between the Hero and the
    /// co-op airship's <see cref="ObbVehicleHullGrid"/> / <see cref="AirshipDeckTransform"/>.
    /// Applies deck carry (translation + yaw rotation), floor support, step-up, and solid hull wall push-out.
    /// </summary>
    public void ResolveCoopAirshipDeckCollision()
    {
        CoopAirshipAndGateSnapshotFrame? frame = LatestCoopAirshipAndGateSnapshot;
        if (frame == null || !frame.Initialized || frame.HullSizeX <= 0 || frame.HullSizeY <= 0 || frame.HullSizeZ <= 0)
        {
            return;
        }

        ref readonly AirshipDeckTransform xf = ref frame.DeckTransform;
        int sx = frame.HullSizeX;
        int sy = frame.HullSizeY;
        int sz = frame.HullSizeZ;

        // Broadphase bounding sphere reject when Hero is far away from the skyship
        float maxRadius = MathF.Sqrt((sx * sx) + (sy * sy) + (sz * sz)) * 0.5f + 3.5f;
        if (SVector3.DistanceSquared(_heroKinematicBody.Position, xf.WorldCenter) > maxRadius * maxRadius)
        {
            return;
        }

        SVector3 localFeet = xf.WorldToLocalPoint(_heroKinematicBody.Position);
        SVector3 deckPointVel = xf.ComputeDeckPointWorldVelocity(localFeet);
        SVector3 localVel = xf.WorldToLocalDirection(_heroKinematicBody.Velocity - deckPointVel);

        SVector3 h = _heroKinematicBody.HalfExtents;
        float heroHeight = h.Y * 2.0f;

        int x0 = (int)MathF.Floor(localFeet.X - h.X + AabbVoxelCollider.Skin);
        int x1 = (int)MathF.Floor(localFeet.X + h.X - AabbVoxelCollider.Skin);
        int z0 = (int)MathF.Floor(localFeet.Z - h.Z + AabbVoxelCollider.Skin);
        int z1 = (int)MathF.Floor(localFeet.Z + h.Z - AabbVoxelCollider.Skin);

        // Quick deck-local AABB reject
        if (x1 < 0 || x0 >= sx || z1 < 0 || z0 >= sz || localFeet.Y + heroHeight < -0.5f || localFeet.Y > sy + 2.0f)
        {
            return;
        }

        bool localModified = false;
        bool groundedOnDeck = false;
        bool velModified = false;

        // 1. Floor support & <= StepHeight step-up onto intact hull cells
        int yFloorMin = Math.Max(0, (int)MathF.Floor(localFeet.Y - 0.15f));
        int yFloorMax = Math.Min(sy - 1, (int)MathF.Floor(localFeet.Y + AabbVoxelCollider.StepHeight));
        float bestFloorTop = float.NegativeInfinity;

        int cx0 = Math.Max(0, x0);
        int cx1 = Math.Min(sx - 1, x1);
        int cz0 = Math.Max(0, z0);
        int cz1 = Math.Min(sz - 1, z1);

        for (int z = cz0; z <= cz1; z++)
        {
            for (int x = cx0; x <= cx1; x++)
            {
                for (int y = yFloorMax; y >= yFloorMin; y--)
                {
                    if (!IsSnapshotHullSolid(frame, x, y, z)) continue;
                    if (IsSnapshotHullSolid(frame, x, y + 1, z)) continue;
                    if (IsSnapshotHullSolid(frame, x, y + 2, z)) continue;

                    float top = y + 1.0f;
                    if (top > bestFloorTop) bestFloorTop = top;
                    break;
                }
            }
        }

        if (bestFloorTop > float.NegativeInfinity
            && (bestFloorTop - localFeet.Y) <= AabbVoxelCollider.StepHeight + 0.05f
            && localVel.Y <= 0.65f)
        {
            if (localFeet.Y < bestFloorTop)
            {
                localFeet.Y = bestFloorTop;
                localModified = true;
            }
            if (localVel.Y < 0.0f)
            {
                localVel.Y = 0.0f;
                velModified = true;
            }
            groundedOnDeck = true;
            _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
            _heroGroundedOnExternalPlatform = true;
        }

        // 2. Ceiling check when rising inside hull geometry
        if (localVel.Y > 0.0f)
        {
            int ceilY = (int)MathF.Floor(localFeet.Y + heroHeight - AabbVoxelCollider.Skin);
            if ((uint)ceilY < (uint)sy)
            {
                for (int z = cz0; z <= cz1; z++)
                {
                    for (int x = cx0; x <= cx1; x++)
                    {
                        if (IsSnapshotHullSolid(frame, x, ceilY, z))
                        {
                            if (localFeet.Y + heroHeight > ceilY)
                            {
                                localFeet.Y = ceilY - heroHeight;
                                localModified = true;
                            }
                            localVel.Y = 0.0f;
                            velModified = true;
                            goto DoneAirshipCeiling;
                        }
                    }
                }
            }
        }
        DoneAirshipCeiling:

        // 3. Horizontal hull wall push-out (gunwales & bulkheads)
        int yWallMin = Math.Max(0, (int)MathF.Floor(localFeet.Y + 0.05f));
        int yWallMax = Math.Min(sy - 1, (int)MathF.Floor(localFeet.Y + heroHeight - 0.05f));
        for (int y = yWallMin; y <= yWallMax; y++)
        {
            x0 = Math.Max(0, (int)MathF.Floor(localFeet.X - h.X + AabbVoxelCollider.Skin));
            x1 = Math.Min(sx - 1, (int)MathF.Floor(localFeet.X + h.X - AabbVoxelCollider.Skin));
            z0 = Math.Max(0, (int)MathF.Floor(localFeet.Z - h.Z + AabbVoxelCollider.Skin));
            z1 = Math.Min(sz - 1, (int)MathF.Floor(localFeet.Z + h.Z - AabbVoxelCollider.Skin));

            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    if (!IsSnapshotHullSolid(frame, x, y, z)) continue;

                    float penNegX = (localFeet.X + h.X) - x;
                    float penPosX = (x + 1.0f) - (localFeet.X - h.X);
                    float penNegZ = (localFeet.Z + h.Z) - z;
                    float penPosZ = (z + 1.0f) - (localFeet.Z - h.Z);

                    float minPenX = penNegX < penPosX ? -penNegX : penPosX;
                    float minPenZ = penNegZ < penPosZ ? -penNegZ : penPosZ;
                    if (MathF.Abs(minPenX) <= MathF.Abs(minPenZ))
                    {
                        localFeet.X += minPenX;
                        localModified = true;
                        if ((minPenX > 0.0f && localVel.X < 0.0f) || (minPenX < 0.0f && localVel.X > 0.0f))
                        {
                            localVel.X = 0.0f;
                            velModified = true;
                        }
                    }
                    else
                    {
                        localFeet.Z += minPenZ;
                        localModified = true;
                        if ((minPenZ > 0.0f && localVel.Z < 0.0f) || (minPenZ < 0.0f && localVel.Z > 0.0f))
                        {
                            localVel.Z = 0.0f;
                            velModified = true;
                        }
                    }
                }
            }
        }

        if (localModified || groundedOnDeck)
        {
            SVector3 resolvedWorld = xf.LocalToWorldPoint(localFeet);
            if (groundedOnDeck)
            {
                SVector3 carryVel = xf.ComputeDeckPointWorldVelocity(localFeet);
                resolvedWorld.X += carryVel.X * AabbVoxelCollider.Dt;
                resolvedWorld.Z += carryVel.Z * AabbVoxelCollider.Dt;
                if (_heroKinematicBody.Velocity.Y < carryVel.Y)
                {
                    _heroKinematicBody.Velocity.Y = carryVel.Y;
                }
            }
            _heroKinematicBody.Position = resolvedWorld;
        }

        if (velModified)
        {
            _heroKinematicBody.Velocity = deckPointVel + xf.LocalToWorldDirection(localVel);
        }
    }

    private static bool IsSnapshotHullSolid(CoopAirshipAndGateSnapshotFrame frame, int x, int y, int z)
    {
        if ((uint)x >= (uint)frame.HullSizeX || (uint)y >= (uint)frame.HullSizeY || (uint)z >= (uint)frame.HullSizeZ)
        {
            return false;
        }
        int idx = (y * frame.HullSizeZ + z) * frame.HullSizeX + x;
        return (uint)idx < (uint)frame.HullCells.Length && frame.HullCells[idx] != MaterialId.None;
    }

    private void EnsureCoopAirshipNodes()
    {
        if (_coopAirshipRoot != null && IsInstanceValid(_coopAirshipRoot)) return;

        _coopAirshipRoot = new Node3D { Name = "CoopAirshipRoot" };
        AddChild(_coopAirshipRoot);

        _coopAirshipHullMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.65f,
            Metallic = 0.12f,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };

        _coopAirshipHullMeshInstance = new MeshInstance3D
        {
            Name = "CoopAirshipHullVoxelMesh",
            MaterialOverride = _coopAirshipHullMaterial,
        };
        _coopAirshipRoot.AddChild(_coopAirshipHullMeshInstance);
    }

    private HumanoidVoxelRigNode GetOrCreateCoopCrewRig(int slot)
    {
        HumanoidVoxelRigNode? existing = _coopCrewRigs[slot];
        if (existing != null && IsInstanceValid(existing)) return existing;

        var rig = new HumanoidVoxelRigNode { Name = $"CoopAirshipCrewRig_{slot}" };
        var lbl = new Label3D
        {
            Name = $"CoopAirshipCrewLabel_{slot}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 36,
            PixelSize = 0.0055f,
            OutlineSize = 8,
            Position = new GVector3(0.0f, 2.20f, 0.0f),
            Modulate = new GColor(0.55f, 0.90f, 1.0f),
        };
        rig.AddChild(lbl);
        _coopAirshipRoot!.AddChild(rig);

        _coopCrewRigs[slot] = rig;
        _coopCrewLabels[slot] = lbl;
        _coopCrewLastIds[slot] = 0UL;
        return rig;
    }

    /// <summary>
    /// Builds an exposed-face-culled Godot <see cref="ArrayMesh"/> from <see cref="ObbVehicleHullGrid"/>
    /// using strict Godot 4 Clockwise (CW) winding and authoritative <see cref="VoxelColorPalette"/> colors.
    /// Zero <c>BoxMesh</c>/<c>SphereMesh</c> primitives.
    /// </summary>
    private static ArrayMesh BuildCoopAirshipHullArrayMesh(CoopAirshipAndGateSnapshotFrame frame)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        int sx = frame.HullSizeX;
        int sy = frame.HullSizeY;
        int sz = frame.HullSizeZ;
        SVector3 origin = frame.DeckTransform.DeckLocalOrigin;

        for (int y = 0; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    int idx = (y * sz + z) * sx + x;
                    MaterialId mat = frame.HullCells[idx];
                    if (mat == MaterialId.None) continue;

                    System.Numerics.Vector3 rgb = VoxelColorPalette.GetBaseColor(mat);
                    GColor baseCol = new(rgb.X, rgb.Y, rgb.Z, 1.0f);
                    GVector3 center = new(x + 0.5f + origin.X, y + 0.5f + origin.Y, z + 0.5f + origin.Z);

                    if (!IsSnapshotHullSolid(frame, x, y + 1, z))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(-0.5f, 0.5f, 0.5f), new GVector3(0.5f, 0.5f, 0.5f),
                            new GVector3(0.5f, 0.5f, -0.5f), new GVector3(-0.5f, 0.5f, -0.5f),
                            GVector3.Up, ScaleHullColor(baseCol, 1.15f));
                    }
                    if (!IsSnapshotHullSolid(frame, x, y - 1, z))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(-0.5f, -0.5f, -0.5f), new GVector3(0.5f, -0.5f, -0.5f),
                            new GVector3(0.5f, -0.5f, 0.5f), new GVector3(-0.5f, -0.5f, 0.5f),
                            GVector3.Down, ScaleHullColor(baseCol, 0.65f));
                    }
                    if (!IsSnapshotHullSolid(frame, x, y, z + 1))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(-0.5f, -0.5f, 0.5f), new GVector3(0.5f, -0.5f, 0.5f),
                            new GVector3(0.5f, 0.5f, 0.5f), new GVector3(-0.5f, 0.5f, 0.5f),
                            GVector3.Back, ScaleHullColor(baseCol, 1.00f));
                    }
                    if (!IsSnapshotHullSolid(frame, x, y, z - 1))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(0.5f, -0.5f, -0.5f), new GVector3(-0.5f, -0.5f, -0.5f),
                            new GVector3(-0.5f, 0.5f, -0.5f), new GVector3(0.5f, 0.5f, -0.5f),
                            GVector3.Forward, ScaleHullColor(baseCol, 0.88f));
                    }
                    if (!IsSnapshotHullSolid(frame, x + 1, y, z))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(0.5f, -0.5f, 0.5f), new GVector3(0.5f, -0.5f, -0.5f),
                            new GVector3(0.5f, 0.5f, -0.5f), new GVector3(0.5f, 0.5f, 0.5f),
                            GVector3.Right, ScaleHullColor(baseCol, 0.88f));
                    }
                    if (!IsSnapshotHullSolid(frame, x - 1, y, z))
                    {
                        EmitAirshipVoxelFaceCw(st, center,
                            new GVector3(-0.5f, -0.5f, -0.5f), new GVector3(-0.5f, -0.5f, 0.5f),
                            new GVector3(-0.5f, 0.5f, 0.5f), new GVector3(-0.5f, 0.5f, -0.5f),
                            GVector3.Left, ScaleHullColor(baseCol, 0.88f));
                    }
                }
            }
        }

        return st.Commit();
    }

    private static GColor ScaleHullColor(GColor c, float mult) =>
        new(Mathf.Clamp(c.R * mult, 0f, 1f), Mathf.Clamp(c.G * mult, 0f, 1f), Mathf.Clamp(c.B * mult, 0f, 1f), 1.0f);

    private static void EmitAirshipVoxelFaceCw(
        SurfaceTool st,
        GVector3 center,
        GVector3 p0, GVector3 p1, GVector3 p2, GVector3 p3,
        GVector3 normal,
        GColor color)
    {
        st.SetNormal(normal);
        st.SetColor(color);

        GVector3 v0 = center + p0;
        GVector3 v1 = center + p1;
        GVector3 v2 = center + p2;
        GVector3 v3 = center + p3;

        st.AddVertex(v0);
        st.AddVertex(v2);
        st.AddVertex(v1);

        st.AddVertex(v0);
        st.AddVertex(v3);
        st.AddVertex(v2);
    }

    /// <summary>
    /// Public Command Chat handler for <c>/airshipcrew</c> (co-op deck boarding &amp; crew stations).
    /// </summary>
    public bool HandleCoopAirshipCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        if (!_coopAirshipAndGateInitialized) InitializeCoopAirshipAndGateSync();

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        ulong tick = (ulong)_currentSimMicroTick;

        lock (_coopAirshipAndGateLock)
        {
            switch (sub)
            {
                case "board":
                {
                    ulong crewId = parts.Length >= 3 && ulong.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedId)
                        ? parsedId
                        : 2UL;
                    bool ok = _airshipCrewEngine.TryBoardCrew(crewId, new SVector3(3.5f, 1.0f, 7.5f), out int idx);
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#4fc3f7]⛵ Airship Crew:[/color] Crew #{crewId} boarded deck slot {idx} at local (3.5, 1.0, 7.5)."
                        : $"[color=#ff8a65]⛵ Airship Crew:[/color] Could not board crew #{crewId}.");
                    return true;
                }

                case "man":
                {
                    ulong crewId = parts.Length >= 3 && ulong.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedId)
                        ? parsedId
                        : 1UL;
                    StationRole role = parts.Length >= 4 ? ParseStationRole(parts[3]) : StationRole.Helm;
                    bool ok = _airshipCrewEngine.TryMoveAndAssignCrewToStation(crewId, role, out uint stId);
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#81c784]⛵ Airship Station:[/color] Crew #{crewId} manned {role} (Station #{stId})."
                        : $"[color=#ff8a65]⛵ Airship Station:[/color] No free {role} station for crew #{crewId}.");
                    return true;
                }

                case "steer":
                case "sail":
                case "ballast":
                {
                    float val = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedVal)
                        ? parsedVal
                        : 0.5f;
                    StationRole targetRole = sub switch
                    {
                        "steer" => StationRole.Helm,
                        "sail" => StationRole.SailTrim,
                        _ => StationRole.Ballast,
                    };
                    if (_airshipCrewEngine.TryMoveAndAssignCrewToStation(1UL, targetRole, out _))
                    {
                        _airshipCrewEngine.SetCrewInput(1UL, new CrewDeckControlInput
                        {
                            StationControlSigned = Math.Clamp(val, -1.0f, 1.0f),
                        });
                    }
                    _airshipCrewEngine.Tick(tick, SampleDeterministicAirshipWind(tick));
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);
                    var outCtrl = _airshipCrewEngine.LastOutput;
                    _commandChat?.AddLogMessage($"[color=#4fc3f7]⛵ Airship {targetRole}:[/color] Helm={outCtrl.HelmYawTorque01:F2}, Sail={outCtrl.SailTrim01:F2}, Ballast={outCtrl.BallastTarget01:F2}.");
                    return true;
                }

                case "fire":
                {
                    if (_airshipCrewEngine.TryMoveAndAssignCrewToStation(1UL, StationRole.BroadsideReload, out _))
                    {
                        _airshipCrewEngine.SetCrewInput(1UL, new CrewDeckControlInput { FireOrTrigger = 1 });
                    }
                    var res = _airshipCrewEngine.Tick(tick, SampleDeterministicAirshipWind(tick));
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);
                    _commandChat?.AddLogMessage($"[color=#ffb74d]💥 Airship Broadside:[/color] Fired={res.BroadsidesFiredThisTick}, Ready={res.BroadsideReadyRatio01:P0}.");
                    return true;
                }

                case "leave":
                {
                    ulong crewId = parts.Length >= 3 && ulong.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedId)
                        ? parsedId
                        : 1UL;
                    bool ok = _airshipCrewEngine.TryDisembarkCrew(crewId);
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);
                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#b0bec5]⛵ Airship Crew:[/color] Crew #{crewId} disembarked."
                        : $"[color=#ff8a65]⛵ Airship Crew:[/color] Crew #{crewId} not found.");
                    return true;
                }

                default:
                {
                    var ctrl = _airshipCrewEngine.LastOutput;
                    var xf = _airshipCrewEngine.DeckTransform;
                    _commandChat?.AddLogMessage(
                        $"[color=#4fc3f7]⛵ Co-op Airship Status:[/color] Boarded={ctrl.BoardedCrewCount} | Manned={ctrl.MannedStationCount}/{_airshipCrewEngine.Stations.Length} | " +
                        $"Center=({xf.WorldCenter.X:F1},{xf.WorldCenter.Y:F1},{xf.WorldCenter.Z:F1}) | Sail={ctrl.SailTrim01:F2} | Ballast={ctrl.BallastTarget01:F2} | Broadside={ctrl.BroadsideReadyRatio01:P0}.");
                    return true;
                }
            }
        }
    }

    /// <summary>
    /// Public Command Chat handler for <c>/gatesync</c> (deterministic multiverse caravan ledger).
    /// </summary>
    public bool HandleGateSyncCommand(string[] parts)
    {
        if (parts == null || parts.Length == 0) return false;
        if (!_coopAirshipAndGateInitialized) InitializeCoopAirshipAndGateSync();

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        ulong tick = (ulong)_currentSimMicroTick;

        lock (_coopAirshipAndGateLock)
        {
            switch (sub)
            {
                case "dispatch":
                {
                    ulong destSeed = parts.Length >= 3 && TryParseSeedHex(parts[2], out ulong parsedDest)
                        ? parsedDest
                        : (_portalCaravanSyncEngine.LocalWorldSeed ^ 0x5A5A5A5AUL);
                    MaterialId mat = parts.Length >= 4 && Enum.TryParse(parts[3], true, out MaterialId parsedMat)
                        ? parsedMat
                        : MaterialId.MetalIron;
                    int qty = parts.Length >= 5 && int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedQty)
                        ? parsedQty
                        : 4;

                    Span<PortalCaravanGoodEntry> goodsReq = stackalloc PortalCaravanGoodEntry[1];
                    goodsReq[0] = new PortalCaravanGoodEntry { Material = mat, QuantityUnits = qty };

                    Span<ulong> colonistReq = stackalloc ulong[1];
                    int colonistCount = 0;
                    if (parts.Length >= 6 && ulong.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong cid) && cid != 0UL)
                    {
                        colonistReq[0] = cid;
                        colonistCount = 1;
                    }

                    bool ok = _portalCaravanSyncEngine.TryDispatchCaravan(
                        destSeed,
                        goodsReq,
                        colonistReq[..colonistCount],
                        tick,
                        out PortalCaravanManifest manifest);
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);

                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#ce93d8]🌀 Gate Sync Dispatch:[/color] Seq #{manifest.SequenceNumber} -> {manifest.DestinationSeed:X} | Mass={manifest.TotalMassKg:F1}kg | Hash={manifest.ManifestHash:X16}."
                        : "[color=#ff8a65]🌀 Gate Sync Dispatch:[/color] Rejected (insufficient local goods/colonist or invalid destination seed).");
                    return true;
                }

                case "receive":
                {
                    ulong srcSeed = parts.Length >= 3 && TryParseSeedHex(parts[2], out ulong parsedSrc)
                        ? parsedSrc
                        : (_portalCaravanSyncEngine.LocalWorldSeed ^ 0xBEEFCAFEUL);
                    ulong seq = parts.Length >= 4 && ulong.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsedSeq)
                        ? parsedSeq
                        : 1UL;
                    MaterialId mat = parts.Length >= 5 && Enum.TryParse(parts[4], true, out MaterialId parsedMat)
                        ? parsedMat
                        : MaterialId.MetalCopper;
                    int qty = parts.Length >= 6 && int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedQty)
                        ? parsedQty
                        : 4;

                    float mass = PortalCaravanSyncEngine.ComputeDefaultUnitMassKg(mat) * Math.Max(1, qty);
                    var manifest = new PortalCaravanManifest
                    {
                        SequenceNumber = seq,
                        SourceSeed = srcSeed,
                        DestinationSeed = _portalCaravanSyncEngine.LocalWorldSeed,
                        DispatchedMicroTick = tick,
                        GoodCount = 1,
                        ColonistCount = 0,
                        TotalGoodsMassKg = mass,
                        TotalColonistMassKg = 0.0f,
                        Status = CaravanSyncStatus.InTransit,
                    };
                    manifest.Goods[0] = new PortalCaravanGoodEntry
                    {
                        Material = mat,
                        QuantityUnits = Math.Max(1, qty),
                        MassKg = mass,
                    };
                    manifest.ManifestHash = PortalCaravanSyncEngine.ComputeSeedManifestHash(
                        manifest.SourceSeed,
                        manifest.DestinationSeed,
                        manifest.SequenceNumber,
                        in manifest);

                    bool ok = _portalCaravanSyncEngine.TryReceiveCaravan(in manifest, tick, out CaravanSyncStatus status);
                    ProjectCoopAirshipAndGateSnapshotLocked(tick);

                    _commandChat?.AddLogMessage(ok
                        ? $"[color=#80cbc4]🌀 Gate Sync Receive:[/color] Accepted Seq #{seq} from {srcSeed:X} (+{mass:F1}kg {mat})."
                        : $"[color=#ffb74d]🌀 Gate Sync Receive:[/color] Rejected ({status}) for Seq #{seq} from {srcSeed:X}.");
                    return true;
                }

                default:
                {
                    PortalCaravanSyncSnapshot snap = _portalCaravanSyncEngine.GetTelemetrySnapshot();
                    _commandChat?.AddLogMessage(
                        $"[color=#ce93d8]🌀 Portal Caravan Sync:[/color] Seed={snap.LocalWorldSeed:X} | LocalHash={snap.LocalManifestHash:X16} | " +
                        $"LocalMass={snap.TotalLocalMassKg:F1}kg ({snap.LocalGoodSlotCount} goods, {snap.LocalColonistCount} colonists) | " +
                        $"InTransit={snap.TotalInTransitMassKg:F1}kg | Settled={snap.SettledInboundCount} | DupRejected={snap.RejectedDuplicateCount}.");
                    return true;
                }
            }
        }
    }

    private SVector3 SampleDeterministicAirshipWind(ulong microTickIndex)
    {
        float phase = (microTickIndex % 3600UL) * 0.0017453292f;
        return new SVector3(MathF.Cos(phase) * 3.5f, 0.0f, MathF.Sin(phase) * 3.5f);
    }

    private static StationRole ParseStationRole(string token) => token.ToLowerInvariant() switch
    {
        "sail" or "sailtrim" => StationRole.SailTrim,
        "ballast" => StationRole.Ballast,
        "broadside" or "cannon" or "reload" => StationRole.BroadsideReload,
        _ => StationRole.Helm,
    };

    private static bool TryParseSeedHex(string text, out ulong seed)
    {
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (span.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            span = span[2..];
        }
        return ulong.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out seed) && seed != 0UL;
    }
}
