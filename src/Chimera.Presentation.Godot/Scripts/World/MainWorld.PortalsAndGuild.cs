using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Society;
using Chimera.Core.Physics;
using Chimera.Core.Portals;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for M3A (`REQ-PRT-01` .. `REQ-PRT-03`):
/// - REQ-PRT-01: Midnight-Gospel-style <see cref="AlienPhysicsPortalHubEngine"/> (<c>AlienPhysicsPortal</c> / <c>BookshelfPortalHub</c> / <c>PublishPortal</c>).
/// - REQ-PRT-02: Birth <see cref="OriginPortal"/>, age-16 relative quest, bonded traversal, and 2 km <see cref="ProtectedPortalZone"/> <see cref="CentralPortalColumn"/>.
/// - REQ-PRT-03: Live settlement-driven <see cref="CitizenQuestGuildEngine"/> (<c>CitizenQuestGuild</c> / <c>QuestGuild</c> / <c>PostFarmRequest</c>).
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated buffers (0-byte steady-state GC),
/// real voxel masonry + strict CW <c>cull_back</c> procedural <see cref="ArrayMesh"/> geometry (zero BoxMesh/SphereMesh).
/// </summary>
public partial class MainWorld
{
    private const ulong LocalHeroPlayerId = 1UL;

    private enum PortalsGuildRequestKind : byte
    {
        SpawnWildPortal = 0,
        CreateCommunityPortal = 1,
        PublishPortal = 2,
        SendFriendInvite = 3,
        AcceptFriendInvite = 4,
        EnterPortal = 5,
        ReturnHomeUniverse = 6,
        MeetOriginRelative = 7,
        PostFarmRequest = 8,
        AcceptQuest = 9,
        StrikeNearestPest = 10,
        CompleteQuest = 11,
        TestProtectedEdit = 12,
        ToggleHudPanel = 13
    }

    private readonly record struct PortalsGuildRequest(
        PortalsGuildRequestKind Kind,
        uint TargetId = 0,
        ulong EntityId = 0,
        float FloatA = 0.0f,
        float FloatB = 0.0f,
        int IntA = 0,
        PortalVisibilityScope Scope = PortalVisibilityScope.PublicServer,
        GuildQuestKind QuestKind = GuildQuestKind.ClearFarmPests,
        string? TextA = null,
        string? TextB = null);

    private sealed class PortalsAndGuildSnapshotFrame
    {
        public AlienPhysicsPortalHubSnapshot Hub;
        public OriginPortalAndColumnSnapshot OriginAndColumn;
        public CitizenQuestGuildSnapshot Guild;
        public readonly AlienPhysicsPortal[] Portals = new AlienPhysicsPortal[AlienPhysicsPortalHubEngine.MaxPortals];
        public readonly BookshelfHubEntry[] BookshelfSlots = new BookshelfHubEntry[AlienPhysicsPortalHubEngine.MaxPortals];
        public readonly CitizenQuestEntry[] Quests = new CitizenQuestEntry[CitizenQuestGuildEngine.MaxQuests];
        public readonly FarmPestTarget[] Pests = new FarmPestTarget[CitizenQuestGuildEngine.MaxFarmPests];
        public int PortalCount;
        public int BookshelfSlotCount;
        public int QuestCount;
        public int PestCount;
        public bool HudVisible;
        public bool Initialized;
    }

    // Pure C# Core engines & lock-free DoubleBufferedSnapshot
    private readonly AlienPhysicsPortalHubEngine _alienPortalHubEngine = new();
    private readonly OriginPortalAndColumnEngine _originPortalColumnEngine = new();
    private readonly CitizenQuestGuildEngine _citizenQuestGuildEngine = new();
    private readonly ConcurrentQueue<PortalsGuildRequest> _pendingPortalsAndGuildRequests = new();

    private readonly PortalsAndGuildSnapshotFrame[] _portalsAndGuildSnapshotBuffers =
    {
        new PortalsAndGuildSnapshotFrame(),
        new PortalsAndGuildSnapshotFrame()
    };
    private DoubleBufferedSnapshot<PortalsAndGuildSnapshotFrame>? _portalsAndGuildSnapshotBuffer;
    private int _portalsAndGuildSnapshotBufIdx;
    private bool _portalsAndGuildInitialized;
    private bool _portalsAndGuildVoxelsStamped;
    private bool _portalsAndGuildHudVisible;
    private ulong _lastSyncedColumnSyncTick;

    // Main-thread procedural Godot presentation nodes (strict CW winding + cull_back, zero BoxMesh/SphereMesh)
    private MeshInstance3D? _originPortalRingMesh;
    private StandardMaterial3D? _originPortalRingMaterial;
    private OmniLight3D? _originPortalLight;
    private MeshInstance3D? _originRelativeBeaconMesh;
    private StandardMaterial3D? _originRelativeBeaconMaterial;

    private MultiMeshInstance3D? _alienPortalsMultiMeshInstance;
    private MultiMesh? _alienPortalsMultiMesh;
    private MultiMeshInstance3D? _bookshelfHubMultiMeshInstance;
    private MultiMesh? _bookshelfHubMultiMesh;
    private MultiMeshInstance3D? _farmPestsMultiMeshInstance;
    private MultiMesh? _farmPestsMultiMesh;

    private CanvasLayer? _portalsGuildCanvas;
    private PanelContainer? _portalsGuildPanel;
    private Label? _portalsGuildHeaderLabel;
    private Label? _portalsGuildOriginLabel;
    private Label? _portalsGuildHubLabel;
    private Label? _portalsGuildQuestLabel;
    private ulong _lastHudRefreshTick;

    /// <summary>True if the given world voxel coordinate lies inside the 2 km <see cref="ProtectedPortalZone"/>.</summary>
    public bool IsVoxelInProtectedPortalZone(int worldX, int worldY, int worldZ)
    {
        return !_originPortalColumnEngine.TryEditVoxelInWorld(worldX, worldY, worldZ);
    }

    /// <summary>Filters damage through the 2 km <see cref="ProtectedPortalZone"/> (returns 0 inside sanctuary).</summary>
    public float FilterProtectedPortalZoneDamage(SVector3 targetPos, float incomingDamage)
    {
        return _originPortalColumnEngine.EvaluateDamageAtPosition(targetPos, incomingDamage);
    }

    /// <summary>
    /// Startup hook: initializes REQ-PRT-01 (<see cref="AlienPhysicsPortalHubEngine"/>),
    /// REQ-PRT-02 (<see cref="OriginPortalAndColumnEngine"/>), and REQ-PRT-03 (<see cref="CitizenQuestGuildEngine"/>),
    /// binds live settlement/birth coordinates, and publishes the initial lock-free snapshot.
    /// </summary>
    public void InitPortalsAndGuild()
    {
        ulong worldSeed = _config.Seed == 0 ? 0x3249654F4F44954UL : _config.Seed;
        float ageBond = _birthAgeUpSettings.AgeBond > 0.0f ? _birthAgeUpSettings.AgeBond : 16.0f;

        SVector3 birthplace;
        lock (_heroInputLock)
        {
            birthplace = _heroKinematicBody.Position;
        }
        if (birthplace == SVector3.Zero && _stratigraphy != null)
        {
            int sy = _stratigraphy.GetSurfaceElevation(0, 0);
            birthplace = new SVector3(0.5f, sy + 1.0f, 0.5f);
        }

        int colSurfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(0, 0) : (int)MathF.Floor(birthplace.Y);
        SVector3 columnCenter = new(0.5f, colSurfaceY + 1.0f, 0.5f);

        _originPortalColumnEngine.Reset(
            worldSeed,
            LocalHeroPlayerId,
            birthplace,
            columnCenter,
            ageBondThreshold: ageBond,
            protectedZoneRadiusMeters: OriginPortalAndColumnEngine.DefaultProtectedZoneRadiusMeters);

        // Interstellar-style BookshelfPortalHub sits inside the CentralPortalColumn sanctuary chamber
        _alienPortalHubEngine.Reset(worldSeed ^ 0x4D49444EUL, columnCenter + new SVector3(0.0f, 2.0f, 0.0f));
        SyncHubPortalsIntoCentralColumn();

        SettlementNeedSample initialNeeds = BuildLiveSettlementNeedSample(birthplace);
        _citizenQuestGuildEngine.Reset(worldSeed ^ 0x51554553UL, in initialNeeds);

        _portalsAndGuildSnapshotBuffer ??= new DoubleBufferedSnapshot<PortalsAndGuildSnapshotFrame>(_portalsAndGuildSnapshotBuffers[0]);
        PublishPortalsAndGuildSnapshot(0UL);
        _portalsAndGuildInitialized = true;
        _portalsAndGuildVoxelsStamped = false;
    }

    /// <summary>
    /// 60Hz simulation worker hook: drains player/UI portal &amp; guild commands, steps alien physics,
    /// origin portal age-16 relative meeting, bonded companion portal permissions, and live-need guild quests.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepPortalsAndGuild(ulong microTick)
    {
        if (!_portalsAndGuildInitialized)
        {
            InitPortalsAndGuild();
        }

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        if (!_portalsAndGuildVoxelsStamped && _voxelWorld != null)
        {
            StampOriginPortalAndColumnVoxels();
            _portalsAndGuildVoxelsStamped = true;
        }

        DrainPortalsAndGuildRequests(microTick, heroPos);

        // Sync bonded companions from PledgedCompanionRoster so bonded NPCs can traverse portals (REQ-PRT-02)
        if (_companionRoster != null && (microTick == 0UL || (microTick - _lastSyncedColumnSyncTick) >= 120UL))
        {
            _lastSyncedColumnSyncTick = microTick;
            for (int i = 0; i < _companionRoster.Count; i++)
            {
                if (_companionRoster.GetOath(i) == CompanionOathState.Pledged)
                {
                    ulong compId = 9001UL + (ulong)i;
                    _originPortalColumnEngine.RegisterBondedNpc(
                        compId,
                        LocalHeroPlayerId,
                        new FixedString64(_companionRoster.GetName(i)));
                }
            }
            SyncHubPortalsIntoCentralColumn();
        }

        float currentAge = _birthAgeUpEngine.CurrentAgeYears;
        _originPortalColumnEngine.StepMicroTick(microTick, currentAge, heroPos);
        _alienPortalHubEngine.StepMicroTick(microTick, heroPos);

        // Apply altered alien physics laws (e.g., inverted gravity & bouncing ball) when inside a portal universe
        if (_alienPortalHubEngine.IsInAlienUniverse)
        {
            lock (_heroInputLock)
            {
                SVector3 p = _heroKinematicBody.Position;
                SVector3 v = _heroKinematicBody.Velocity;
                bool grounded = _heroKinematicBody.IsGrounded;
                float floorY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)) + 1.0f : 32.0f;
                float ceilingY = floorY + 64.0f;
                _alienPortalHubEngine.StepAlienKinematics(ref p, ref v, ref grounded, floorY, ceilingY, 1.0f / 60.0f);
                _heroKinematicBody.Position = p;
                _heroKinematicBody.Velocity = v;
                if (grounded) _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                else _heroKinematicBody.Flags &= ~KinematicCollisionFlags.Grounded;
            }
        }

        SettlementNeedSample liveNeeds = BuildLiveSettlementNeedSample(heroPos);
        _citizenQuestGuildEngine.StepMicroTick(microTick, in liveNeeds);

        PublishPortalsAndGuildSnapshot(microTick);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): updates OriginPortal ring, Nearest Relative beacon,
    /// AlienPhysicsPortal rings, Interstellar BookshelfPortalHub lattice, Farm Pest critters, and Guild HUD.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RenderPortalsAndGuild()
    {
        if (_portalsAndGuildSnapshotBuffer == null) return;
        PortalsAndGuildSnapshotFrame snap = _portalsAndGuildSnapshotBuffer.Current;
        if (!snap.Initialized) return;

        EnsurePortalsAndGuildVisualNodes();
        UpdateOriginPortalVisuals(in snap.OriginAndColumn);
        UpdateAlienPortalsMultiMesh(snap);
        UpdateBookshelfHubMultiMesh(snap);
        UpdateFarmPestsMultiMesh(snap);
        UpdatePortalsAndGuildHud(snap);
    }

    /// <summary>
    /// Command Chat router for <c>/portal</c> and <c>/guild</c> directives.
    /// </summary>
    public bool TryHandlePortalsAndGuildCommand(string verb, string[] parts)
    {
        if (verb == "/portal")
        {
            string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "spawn":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.SpawnWildPortal));
                    _commandChat?.AddLogMessage("[color=#ba68c8]🌀 AlienPhysicsPortal:[/color] Spawning Midnight-Gospel procedural portal nearby.");
                    return true;

                case "create":
                {
                    string title = parts.Length >= 3 ? parts[2] : "Custom-Tesseract";
                    float grav = parts.Length >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) ? g : -9.81f;
                    float bounce = parts.Length >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float b) ? b : 0.88f;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
                        PortalsGuildRequestKind.CreateCommunityPortal,
                        FloatA: grav,
                        FloatB: bounce,
                        TextA: title));
                    _commandChat?.AddLogMessage($"[color=#ce93d8]📚 BookshelfPortalHub:[/color] Creating community portal '{title}' (g={grav:F2}, bounce={bounce:F2}).");
                    return true;
                }

                case "publish":
                {
                    uint pid = parts.Length >= 3 && uint.TryParse(parts[2], out uint p) ? p : 1u;
                    PortalVisibilityScope scope = parts.Length >= 4 && parts[3].Equals("friends", StringComparison.OrdinalIgnoreCase)
                        ? PortalVisibilityScope.FriendsOnly
                        : PortalVisibilityScope.PublicServer;
                    string? slug = parts.Length >= 5 ? parts[4] : null;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
                        PortalsGuildRequestKind.PublishPortal,
                        TargetId: pid,
                        Scope: scope,
                        TextA: slug));
                    _commandChat?.AddLogMessage($"[color=#80deea]🌐 PublishPortal:[/color] Portal #{pid} published ({scope}).");
                    return true;
                }

                case "invite":
                {
                    uint pid = parts.Length >= 3 && uint.TryParse(parts[2], out uint p) ? p : 1u;
                    ulong friendId = parts.Length >= 4 && ulong.TryParse(parts[3], out ulong f) ? f : 2002UL;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
                        PortalsGuildRequestKind.SendFriendInvite,
                        TargetId: pid,
                        EntityId: friendId));
                    _commandChat?.AddLogMessage($"[color=#80cbc4]✉ PortalInvite:[/color] Invited friend #{friendId} to portal #{pid}.");
                    return true;
                }

                case "enter":
                {
                    uint pid = parts.Length >= 3 && uint.TryParse(parts[2], out uint p) ? p : 1u;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.EnterPortal, TargetId: pid));
                    _commandChat?.AddLogMessage($"[color=#f48fb1]🌀 PortalTraverse:[/color] Entering AlienPhysicsPortal #{pid}.");
                    return true;
                }

                case "return":
                case "home":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.ReturnHomeUniverse));
                    _commandChat?.AddLogMessage("[color=#81d4fa]🏠 PortalReturn:[/color] Returned to home universe physics.");
                    return true;

                case "meet":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.MeetOriginRelative));
                    _commandChat?.AddLogMessage("[color=#ffe082]🫂 OriginPortal:[/color] Attempting age-16 relative meeting.");
                    return true;

                case "protect_test":
                {
                    int tx = parts.Length >= 3 && int.TryParse(parts[2], out int x) ? x : 0;
                    int tz = parts.Length >= 4 && int.TryParse(parts[3], out int z) ? z : 0;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
                        PortalsGuildRequestKind.TestProtectedEdit,
                        IntA: tx,
                        FloatA: tz));
                    return true;
                }

                case "hub":
                case "hud":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.ToggleHudPanel));
                    return true;

                default:
                    LogPortalsAndGuildStatus();
                    return true;
            }
        }

        if (verb == "/guild")
        {
            string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
            switch (sub)
            {
                case "post":
                {
                    GuildQuestKind qkind = parts.Length >= 3 ? ParseGuildQuestKind(parts[2]) : GuildQuestKind.ClearFarmPests;
                    int count = parts.Length >= 4 && int.TryParse(parts[3], out int c) ? c : 4;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(
                        PortalsGuildRequestKind.PostFarmRequest,
                        IntA: count,
                        QuestKind: qkind));
                    _commandChat?.AddLogMessage($"[color=#aed581]📜 QuestGuild:[/color] Citizen posting {qkind} (target={count}).");
                    return true;
                }

                case "accept":
                {
                    uint qid = parts.Length >= 3 && uint.TryParse(parts[2], out uint q) ? q : 1u;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.AcceptQuest, TargetId: qid));
                    return true;
                }

                case "clear":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.StrikeNearestPest));
                    _commandChat?.AddLogMessage("[color=#ffab91]⚔ QuestGuild:[/color] Striking nearest settlement farm pest.");
                    return true;

                case "complete":
                {
                    uint qid = parts.Length >= 3 && uint.TryParse(parts[2], out uint q) ? q : 1u;
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.CompleteQuest, TargetId: qid));
                    return true;
                }

                case "board":
                case "hud":
                    _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.ToggleHudPanel));
                    return true;

                default:
                    LogPortalsAndGuildStatus();
                    return true;
            }
        }

        return false;
    }

    private void DrainPortalsAndGuildRequests(ulong microTick, SVector3 heroPos)
    {
        while (_pendingPortalsAndGuildRequests.TryDequeue(out PortalsGuildRequest req))
        {
            switch (req.Kind)
            {
                case PortalsGuildRequestKind.SpawnWildPortal:
                    if (_alienPortalHubEngine.SpawnRandomWildPortal(microTick, heroPos, out uint wildId))
                    {
                        _originPortalColumnEngine.HousePortalInColumn(wildId, 0UL, out _);
                    }
                    break;

                case PortalsGuildRequestKind.CreateCommunityPortal:
                {
                    var rules = AlienPhysicsRules.MidnightGospelBouncingBall((ulong)microTick ^ 0xBEEF1234UL);
                    rules.GravityMetersPerSec2 = req.FloatA != 0.0f ? req.FloatA : -9.81f;
                    rules.Restitution01 = Math.Clamp(req.FloatB, 0.0f, 0.98f);
                    FixedString64 title = new(string.IsNullOrWhiteSpace(req.TextA) ? "Community Dimension" : req.TextA);
                    if (_alienPortalHubEngine.CreateCommunityPortal(LocalHeroPlayerId, title, in rules, heroPos + new SVector3(4.0f, 0.0f, 4.0f), microTick, out uint cId))
                    {
                        _originPortalColumnEngine.HousePortalInColumn(cId, LocalHeroPlayerId, out _);
                    }
                    break;
                }

                case PortalsGuildRequestKind.PublishPortal:
                    _alienPortalHubEngine.PublishPortal(
                        req.TargetId,
                        req.Scope,
                        string.IsNullOrWhiteSpace(req.TextA) ? default : new FixedString64(req.TextA));
                    break;

                case PortalsGuildRequestKind.SendFriendInvite:
                    _alienPortalHubEngine.SendFriendInvite(req.TargetId, LocalHeroPlayerId, req.EntityId, microTick, out uint invId);
                    _originPortalColumnEngine.RegisterFriendedPlayer(req.EntityId, LocalHeroPlayerId, new FixedString64($"Friend-{req.EntityId}"));
                    _alienPortalHubEngine.AcceptFriendInvite(invId, req.EntityId);
                    break;

                case PortalsGuildRequestKind.AcceptFriendInvite:
                    _alienPortalHubEngine.AcceptFriendInvite(req.TargetId, req.EntityId);
                    break;

                case PortalsGuildRequestKind.EnterPortal:
                    _alienPortalHubEngine.TryTraversePortal(req.TargetId, LocalHeroPlayerId, isBondedNpc: false, microTick, out _);
                    break;

                case PortalsGuildRequestKind.ReturnHomeUniverse:
                    _alienPortalHubEngine.ReturnToHomeUniverse();
                    break;

                case PortalsGuildRequestKind.MeetOriginRelative:
                    _originPortalColumnEngine.TryCompleteRelativeMeeting(heroPos, microTick);
                    break;

                case PortalsGuildRequestKind.PostFarmRequest:
                {
                    SettlementNeedSample sample = BuildLiveSettlementNeedSample(heroPos);
                    _citizenQuestGuildEngine.PostFarmRequest(
                        0xC1712E99UL,
                        new FixedString64("Settlement Citizen"),
                        req.QuestKind,
                        sample.FarmCenter,
                        0.75f,
                        req.IntA > 0 ? req.IntA : 4,
                        microTick,
                        out _);
                    break;
                }

                case PortalsGuildRequestKind.AcceptQuest:
                    _citizenQuestGuildEngine.AcceptQuest(req.TargetId, LocalHeroPlayerId);
                    break;

                case PortalsGuildRequestKind.StrikeNearestPest:
                {
                    Span<FarmPestTarget> pestScratch = stackalloc FarmPestTarget[CitizenQuestGuildEngine.MaxFarmPests];
                    int pestCount = _citizenQuestGuildEngine.CopyActivePests(pestScratch);
                    if (pestCount > 0)
                    {
                        _citizenQuestGuildEngine.TryStrikeFarmPestAt(pestScratch[0].Position, 2.5f, 1.2f, microTick, out _);
                    }
                    break;
                }

                case PortalsGuildRequestKind.CompleteQuest:
                    _citizenQuestGuildEngine.ReportQuestProgress(req.TargetId, 16, microTick);
                    break;

                case PortalsGuildRequestKind.TestProtectedEdit:
                {
                    int wx = req.IntA;
                    int wz = (int)MathF.Round(req.FloatA);
                    bool allowed = _originPortalColumnEngine.TryEditVoxelInWorld(wx, 64, wz);
                    _commandChat?.AddLogMessage(allowed
                        ? $"[color=#81c784]🛡 ProtectedPortalZone:[/color] Edit at ({wx},{wz}) outside 2km zone."
                        : $"[color=#ff8a65]🛡 ProtectedPortalZone:[/color] Edit at ({wx},{wz}) BLOCKED (2 km indestructible zone).");
                    break;
                }

                case PortalsGuildRequestKind.ToggleHudPanel:
                    _portalsAndGuildHudVisible = !_portalsAndGuildHudVisible;
                    break;
            }
        }
    }

    private SettlementNeedSample BuildLiveSettlementNeedSample(SVector3 heroPos)
    {
        SVector3 settlementCenter = _shelterCenterPos != Vector3.Zero
            ? new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z)
            : heroPos;

        SVector3 farmCenter = settlementCenter + new SVector3(10.0f, 0.0f, 10.0f);
        int farmPlots = 0;

        if (_colonyRegistry != null)
        {
            var zones = _colonyRegistry.Zones;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i].Kind == ColonyZoneKind.FarmPlotPlumpHelmet)
                {
                    farmPlots++;
                    farmCenter = new SVector3(
                        (zones[i].MinX + zones[i].MaxX) * 0.5f,
                        zones[i].MaxY + 0.5f,
                        (zones[i].MinZ + zones[i].MaxZ) * 0.5f);
                }
            }
        }

        if (_stratigraphy != null)
        {
            int fy = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(farmCenter.X), (int)MathF.Floor(farmCenter.Z));
            farmCenter.Y = fy + 1.0f;
        }

        float foodSat = _colonistNeeds != null ? _colonistNeeds.FoodSaturation : 0.78f;
        float restEnergy = _colonistNeeds != null ? _colonistNeeds.RestEnergy : 0.85f;
        float medicalNeed = Math.Clamp(_colonistHealth.Pain, 0.0f, 1.0f);

        // Live pest pressure derives from hostile/scavenger creatures roaming near the farm/shelter
        int nearbyPests = 0;
        if (_creatureAgents != null)
        {
            for (int i = 0; i < _creatureAgents.Length; i++)
            {
                if (!_creatureAgents[i].IsAlive) continue;
                if (_creatureAgents[i].Trophic is TrophicLevel.PrimaryConsumer or TrophicLevel.SecondaryConsumer or TrophicLevel.ApexPredator or TrophicLevel.Scavenger)
                {
                    if (SVector3.DistanceSquared(_creatureAgents[i].Position, farmCenter) <= (48.0f * 48.0f))
                    {
                        nearbyPests++;
                    }
                }
            }
        }

        float pestPressure = Math.Clamp(nearbyPests * 0.18f + (farmPlots > 0 ? 0.25f : 0.0f), 0.0f, 1.0f);
        float crateStock = _shelterStorageCrate != null ? Math.Clamp(_shelterStorageCrate.ItemCount / 8.0f, 0.0f, 1.0f) : 0.6f;

        return new SettlementNeedSample
        {
            SettlementId = 1u,
            FoodSaturation01 = foodSat,
            FarmPestPressure01 = pestPressure,
            WaterSupply01 = Math.Clamp(restEnergy * 0.9f, 0.1f, 1.0f),
            ShelterIntegrity01 = 0.85f,
            MedicalNeed01 = medicalNeed,
            FuelAndOreNeed01 = 1.0f - crateStock,
            ActiveFarmPlots = Math.Max(1, farmPlots),
            FarmCenter = farmCenter,
            SettlementCenter = settlementCenter
        };
    }

    private void SyncHubPortalsIntoCentralColumn()
    {
        Span<AlienPhysicsPortal> scratch = stackalloc AlienPhysicsPortal[AlienPhysicsPortalHubEngine.MaxPortals];
        int count = _alienPortalHubEngine.CopyActivePortals(scratch);
        for (int i = 0; i < count; i++)
        {
            _originPortalColumnEngine.HousePortalInColumn(scratch[i].PortalId, scratch[i].AuthorEntityId, out _);
        }
    }

    private void StampOriginPortalAndColumnVoxels()
    {
        if (_voxelWorld == null) return;

        // 1. Stamp OriginPortal stone/obsidian/crystal archway near birthplace
        SVector3 op = _originPortalColumnEngine.OriginPortal.PortalPosition;
        int ox = (int)MathF.Floor(op.X);
        int oy = (int)MathF.Floor(op.Y);
        int oz = (int)MathF.Floor(op.Z);
        if (_stratigraphy != null)
        {
            oy = _stratigraphy.GetSurfaceElevation(ox, oz) + 1;
        }

        for (int dx = -2; dx <= 2; dx++)
        {
            _voxelWorld.SetVoxel(ox + dx, oy - 1, oz, CoreVoxel.CreateSolid(MaterialId.RockMarble));
        }
        for (int dy = 0; dy <= 3; dy++)
        {
            _voxelWorld.SetVoxel(ox - 2, oy + dy, oz, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
            _voxelWorld.SetVoxel(ox + 2, oy + dy, oz, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
        }
        for (int dx = -1; dx <= 1; dx++)
        {
            _voxelWorld.SetVoxel(ox + dx, oy + 4, oz, CoreVoxel.CreateSolid(MaterialId.GemCrystal, 12));
        }

        // 2. Stamp CentralPortalColumn spire + Interstellar Bookshelf oak plinth at central map (0, colY, 0)
        SVector3 col = _originPortalColumnEngine.Column.Center;
        int cx = (int)MathF.Floor(col.X);
        int cy = (int)MathF.Floor(col.Y);
        int cz = (int)MathF.Floor(col.Z);
        for (int dy = 0; dy < 24; dy++)
        {
            MaterialId mat = (dy % 4 == 0) ? MaterialId.GemCrystal : MaterialId.RockMarble;
            byte lum = mat == MaterialId.GemCrystal ? (byte)10 : (byte)0;
            _voxelWorld.SetVoxel(cx, cy + dy, cz, CoreVoxel.CreateSolid(mat, lum));
            _voxelWorld.SetVoxel(cx + 1, cy + dy, cz, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
            _voxelWorld.SetVoxel(cx - 1, cy + dy, cz, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
            _voxelWorld.SetVoxel(cx, cy + dy, cz + 1, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
            _voxelWorld.SetVoxel(cx, cy + dy, cz - 1, CoreVoxel.CreateSolid(MaterialId.RockObsidian));
        }

        // Ring of oak Interstellar bookshelf piers around the column base
        for (int i = 0; i < 8; i++)
        {
            float a = i * (MathF.Tau / 8.0f);
            int bx = cx + (int)MathF.Round(MathF.Cos(a) * 4.0f);
            int bz = cz + (int)MathF.Round(MathF.Sin(a) * 4.0f);
            for (int dy = 0; dy < 5; dy++)
            {
                _voxelWorld.SetVoxel(bx, cy + dy, bz, CoreVoxel.CreateSolid(MaterialId.WoodOak));
            }
        }
    }

    private void PublishPortalsAndGuildSnapshot(ulong microTick)
    {
        _portalsAndGuildSnapshotBufIdx ^= 1;
        PortalsAndGuildSnapshotFrame frame = _portalsAndGuildSnapshotBuffers[_portalsAndGuildSnapshotBufIdx];
        _alienPortalHubEngine.CopySnapshotTo(ref frame.Hub, microTick);
        _originPortalColumnEngine.CopySnapshotTo(ref frame.OriginAndColumn, microTick);
        _citizenQuestGuildEngine.CopySnapshotTo(ref frame.Guild, microTick);
        frame.PortalCount = _alienPortalHubEngine.CopyActivePortals(frame.Portals);
        frame.BookshelfSlotCount = _alienPortalHubEngine.CopyBookshelfSlots(frame.BookshelfSlots);
        frame.QuestCount = _citizenQuestGuildEngine.CopyQuests(frame.Quests);
        frame.PestCount = _citizenQuestGuildEngine.CopyActivePests(frame.Pests);
        frame.HudVisible = _portalsAndGuildHudVisible;
        frame.Initialized = true;
        _portalsAndGuildSnapshotBuffer?.Publish(frame);
    }

    private void EnsurePortalsAndGuildVisualNodes()
    {
        if (_originPortalRingMesh == null)
        {
            _originPortalRingMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.32f, 0.88f, 1.0f, 0.90f),
                EmissionEnabled = true,
                Emission = new Color(0.32f, 0.88f, 1.0f),
                EmissionEnergyMultiplier = 2.6f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _originPortalRingMesh = new MeshInstance3D
            {
                Name = "OriginPortalVortexRing",
                Mesh = BuildProceduralTorusCwMesh(1.35f, 0.14f, 24, 10),
                MaterialOverride = _originPortalRingMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _originPortalLight = new OmniLight3D
            {
                Name = "OriginPortalLight",
                LightColor = new Color(0.38f, 0.90f, 1.0f),
                LightEnergy = 1.8f,
                OmniRange = 9.0f
            };
            _originPortalRingMesh.AddChild(_originPortalLight);
            AddChild(_originPortalRingMesh);
        }

        if (_originRelativeBeaconMesh == null)
        {
            _originRelativeBeaconMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.84f, 0.32f, 0.92f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.84f, 0.32f),
                EmissionEnergyMultiplier = 2.4f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _originRelativeBeaconMesh = new MeshInstance3D
            {
                Name = "OriginRelativePresenceBeacon",
                Mesh = BuildProceduralCrystalPrismCwMesh(0.28f, 0.95f, 6),
                MaterialOverride = _originRelativeBeaconMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(_originRelativeBeaconMesh);
        }

        if (_alienPortalsMultiMesh == null)
        {
            var alienMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _alienPortalsMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = AlienPhysicsPortalHubEngine.MaxPortals,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralTorusCwMesh(1.4f, 0.16f, 20, 8)
            };
            _alienPortalsMultiMeshInstance = new MultiMeshInstance3D
            {
                Name = "AlienPhysicsPortalsMultiMesh",
                Multimesh = _alienPortalsMultiMesh,
                MaterialOverride = alienMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_alienPortalsMultiMeshInstance);
        }

        if (_bookshelfHubMultiMesh == null)
        {
            var shelfMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _bookshelfHubMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = AlienPhysicsPortalHubEngine.MaxPortals,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralCrystalPrismCwMesh(0.22f, 0.92f, 4)
            };
            _bookshelfHubMultiMeshInstance = new MultiMeshInstance3D
            {
                Name = "BookshelfPortalHubMultiMesh",
                Multimesh = _bookshelfHubMultiMesh,
                MaterialOverride = shelfMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_bookshelfHubMultiMeshInstance);
        }

        if (_farmPestsMultiMesh == null)
        {
            var pestMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _farmPestsMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = CitizenQuestGuildEngine.MaxFarmPests,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralCrystalPrismCwMesh(0.28f, 0.34f, 6)
            };
            _farmPestsMultiMeshInstance = new MultiMeshInstance3D
            {
                Name = "CitizenQuestGuildFarmPests",
                Multimesh = _farmPestsMultiMesh,
                MaterialOverride = pestMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_farmPestsMultiMeshInstance);
        }
    }

    private void UpdateOriginPortalVisuals(in OriginPortalAndColumnSnapshot snap)
    {
        if (_originPortalRingMesh != null && _originPortalRingMaterial != null)
        {
            _originPortalRingMesh.Visible = snap.Origin.IsOpen;
            if (snap.Origin.IsOpen)
            {
                SVector3 p = snap.Origin.PortalPosition;
                _originPortalRingMesh.Position = new Vector3(p.X, p.Y + 1.6f, p.Z);
                float spin = (snap.MicroTick % 240UL) * (MathF.Tau / 240.0f);
                _originPortalRingMesh.Rotation = new Vector3(MathF.PI * 0.5f, spin, 0.0f);
                Color c = snap.Origin.QuestStage == OriginPortalQuestStage.RelativeMetQuestComplete
                    ? new Color(0.42f, 1.0f, 0.68f, 0.92f)
                    : new Color(0.32f, 0.88f, 1.0f, 0.90f);
                _originPortalRingMaterial.AlbedoColor = c;
                _originPortalRingMaterial.Emission = c;
            }
        }

        if (_originRelativeBeaconMesh != null)
        {
            _originRelativeBeaconMesh.Visible = snap.Relative.IsPresentAtPortal;
            if (snap.Relative.IsPresentAtPortal)
            {
                SVector3 rp = snap.Relative.Position;
                float bob = 0.25f * MathF.Sin((snap.MicroTick % 120UL) * (MathF.Tau / 120.0f));
                _originRelativeBeaconMesh.Position = new Vector3(rp.X, rp.Y + 1.8f + bob, rp.Z);
                _originRelativeBeaconMesh.Rotation = new Vector3(0.0f, (snap.MicroTick % 180UL) * (MathF.Tau / 180.0f), 0.0f);
            }
        }
    }

    private void UpdateAlienPortalsMultiMesh(PortalsAndGuildSnapshotFrame snap)
    {
        if (_alienPortalsMultiMesh == null) return;
        int vis = 0;
        float spin = (snap.Hub.MicroTick % 300UL) * (MathF.Tau / 300.0f);
        Basis rot = new Basis(Vector3.Right, MathF.PI * 0.5f) * new Basis(Vector3.Up, spin);

        for (int i = 0; i < snap.PortalCount && vis < AlienPhysicsPortalHubEngine.MaxPortals; i++)
        {
            ref readonly AlienPhysicsPortal portal = ref snap.Portals[i];
            if (!portal.IsActive) continue;
            SVector3 p = portal.WorldPosition;
            _alienPortalsMultiMesh.SetInstanceTransform(vis, new Transform3D(rot, new Vector3(p.X, p.Y + 1.7f, p.Z)));
            _alienPortalsMultiMesh.SetInstanceColor(vis, new Color(portal.Physics.PrimaryHueR, portal.Physics.PrimaryHueG, portal.Physics.PrimaryHueB, 1.0f));
            vis++;
        }
        _alienPortalsMultiMesh.VisibleInstanceCount = vis;
    }

    private void UpdateBookshelfHubMultiMesh(PortalsAndGuildSnapshotFrame snap)
    {
        if (_bookshelfHubMultiMesh == null) return;
        int vis = 0;
        SVector3 center = snap.Hub.Hub.HubCenter;
        for (int i = 0; i < snap.BookshelfSlotCount && vis < AlienPhysicsPortalHubEngine.MaxPortals; i++)
        {
            ref readonly BookshelfHubEntry entry = ref snap.BookshelfSlots[i];
            if (!entry.IsOccupied) continue;
            Vector3 pos = new(center.X + entry.LocalOffset.X, center.Y + entry.LocalOffset.Y, center.Z + entry.LocalOffset.Z);
            _bookshelfHubMultiMesh.SetInstanceTransform(vis, new Transform3D(Basis.Identity, pos));
            _bookshelfHubMultiMesh.SetInstanceColor(vis, new Color(entry.SpineColorR, entry.SpineColorG, entry.SpineColorB, 1.0f));
            vis++;
        }
        _bookshelfHubMultiMesh.VisibleInstanceCount = vis;
    }

    private void UpdateFarmPestsMultiMesh(PortalsAndGuildSnapshotFrame snap)
    {
        if (_farmPestsMultiMesh == null) return;
        int vis = 0;
        for (int i = 0; i < snap.PestCount && vis < CitizenQuestGuildEngine.MaxFarmPests; i++)
        {
            ref readonly FarmPestTarget pest = ref snap.Pests[i];
            if (!pest.IsAlive) continue;
            float yaw = MathF.Atan2(pest.Velocity.X, pest.Velocity.Z);
            Basis b = new(Vector3.Up, yaw);
            _farmPestsMultiMesh.SetInstanceTransform(vis, new Transform3D(b, new Vector3(pest.Position.X, pest.Position.Y, pest.Position.Z)));
            _farmPestsMultiMesh.SetInstanceColor(vis, new Color(0.95f, 0.28f, 0.22f, 1.0f));
            vis++;
        }
        _farmPestsMultiMesh.VisibleInstanceCount = vis;
    }

    private void UpdatePortalsAndGuildHud(PortalsAndGuildSnapshotFrame snap)
    {
        if (!snap.HudVisible)
        {
            if (_portalsGuildCanvas != null) _portalsGuildCanvas.Visible = false;
            return;
        }

        EnsurePortalsGuildHudInitialized();
        if (_portalsGuildCanvas == null) return;
        _portalsGuildCanvas.Visible = true;

        if (snap.Hub.MicroTick != 0 && (snap.Hub.MicroTick - _lastHudRefreshTick) < 15UL) return;
        _lastHudRefreshTick = snap.Hub.MicroTick;

        if (_portalsGuildHeaderLabel != null)
        {
            string dimStatus = snap.Hub.IsInAlienUniverse
                ? $"IN ALIEN PORTAL #{snap.Hub.ActivePortalId} ({snap.Hub.ActivePhysics.BodyForm}, g={snap.Hub.ActivePhysics.GravityMetersPerSec2:F2})"
                : "Home Dimension (Standard Physics)";
            _portalsGuildHeaderLabel.Text = $"Portals & Citizen Quest Guild  |  {dimStatus}";
        }

        if (_portalsGuildOriginLabel != null)
        {
            _portalsGuildOriginLabel.Text =
                $"OriginPortal: {snap.OriginAndColumn.Origin.QuestStage} | Age {snap.OriginAndColumn.CurrentAgeYears:F1}/{snap.OriginAndColumn.AgeBondThreshold:F0} | " +
                $"Column Portals: {snap.OriginAndColumn.Column.HousedPortalCount} | ProtectedZone: {snap.OriginAndColumn.ProtectedZone.RadiusMeters:F0}m (Blocked Edits: {snap.OriginAndColumn.BlockedEditAttempts})";
        }

        if (_portalsGuildHubLabel != null)
        {
            _portalsGuildHubLabel.Text =
                $"BookshelfPortalHub: {snap.Hub.Hub.OccupiedSlotCount}/{snap.Hub.Hub.TotalSlots} slots | Wild: {snap.Hub.WildPortalCount} | Community: {snap.Hub.CommunityPortalCount} | Published: {snap.Hub.PublishedPortalCount}";
        }

        if (_portalsGuildQuestLabel != null)
        {
            _portalsGuildQuestLabel.Text =
                $"CitizenQuestGuild: Open {snap.Guild.QuestGuild.OpenQuestCount} | Active {snap.Guild.QuestGuild.AcceptedQuestCount} | Done {snap.Guild.QuestGuild.CompletedQuestCount} | " +
                $"Farm Pests: {snap.Guild.QuestGuild.ActivePestCount} | Food: {snap.Guild.LatestNeeds.FoodSaturation01:P0} | PestPressure: {snap.Guild.LatestNeeds.FarmPestPressure01:P0}";
        }
    }

    private void EnsurePortalsGuildHudInitialized()
    {
        if (_portalsGuildCanvas != null) return;

        _portalsGuildCanvas = new CanvasLayer { Name = "PortalsAndGuildCanvas", Layer = 28 };
        _portalsGuildPanel = new PanelContainer
        {
            Name = "PortalsAndGuildPanel",
            AnchorLeft = 0.02f,
            AnchorTop = 0.14f,
            OffsetRight = 560f,
            OffsetBottom = 340f
        };

        var vbox = new VBoxContainer { Name = "PortalsGuildLayout" };
        vbox.AddThemeConstantOverride("separation", 6);

        _portalsGuildHeaderLabel = new Label { Text = "Portals & Citizen Quest Guild" };
        _portalsGuildOriginLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _portalsGuildHubLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _portalsGuildQuestLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };

        var btnRow = new HBoxContainer();
        btnRow.AddThemeConstantOverride("separation", 6);

        var enterBtn = new Button { Text = "Enter Portal #1" };
        enterBtn.Pressed += () => _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.EnterPortal, TargetId: 1u));
        btnRow.AddChild(enterBtn);

        var homeBtn = new Button { Text = "Return Home" };
        homeBtn.Pressed += () => _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.ReturnHomeUniverse));
        btnRow.AddChild(homeBtn);

        var postBtn = new Button { Text = "Post Farm Request" };
        postBtn.Pressed += () => _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.PostFarmRequest, IntA: 4));
        btnRow.AddChild(postBtn);

        var strikeBtn = new Button { Text = "Clear Farm Pest" };
        strikeBtn.Pressed += () => _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.StrikeNearestPest));
        btnRow.AddChild(strikeBtn);

        var closeBtn = new Button { Text = "Close" };
        closeBtn.Pressed += () => _pendingPortalsAndGuildRequests.Enqueue(new PortalsGuildRequest(PortalsGuildRequestKind.ToggleHudPanel));
        btnRow.AddChild(closeBtn);

        vbox.AddChild(_portalsGuildHeaderLabel);
        vbox.AddChild(_portalsGuildOriginLabel);
        vbox.AddChild(_portalsGuildHubLabel);
        vbox.AddChild(_portalsGuildQuestLabel);
        vbox.AddChild(btnRow);

        _portalsGuildPanel.AddChild(vbox);
        _portalsGuildCanvas.AddChild(_portalsGuildPanel);
        AddChild(_portalsGuildCanvas);
    }

    private void LogPortalsAndGuildStatus()
    {
        if (_portalsAndGuildSnapshotBuffer == null) return;
        PortalsAndGuildSnapshotFrame snap = _portalsAndGuildSnapshotBuffer.Current;
        _commandChat?.AddLogMessage(
            $"[color=#80deea]🌀 Portals:[/color] Active={snap.Hub.ActivePortalCount} (Published={snap.Hub.PublishedPortalCount}), " +
            $"OriginStage={snap.OriginAndColumn.Origin.QuestStage}, ColumnPortals={snap.OriginAndColumn.Column.HousedPortalCount}, " +
            $"Protected={snap.OriginAndColumn.ProtectedZone.RadiusMeters:F0}m.");
        _commandChat?.AddLogMessage(
            $"[color=#aed581]📜 QuestGuild:[/color] Open={snap.Guild.QuestGuild.OpenQuestCount}, Done={snap.Guild.QuestGuild.CompletedQuestCount}, " +
            $"ActivePests={snap.Guild.QuestGuild.ActivePestCount}, Food={snap.Guild.LatestNeeds.FoodSaturation01:P0}.");
    }

    private static GuildQuestKind ParseGuildQuestKind(string raw) => raw.ToLowerInvariant() switch
    {
        "food" or "harvest" => GuildQuestKind.HarvestAndRestockFarm,
        "water" or "irrigation" => GuildQuestKind.RepairFarmIrrigation,
        "shelter" or "wall" => GuildQuestKind.ReinforceShelterWall,
        "med" or "herbs" => GuildQuestKind.DeliverMedicalHerbs,
        "ore" or "forge" => GuildQuestKind.MineAndSmeltOre,
        _ => GuildQuestKind.ClearFarmPests
    };

    private static ArrayMesh BuildProceduralTorusCwMesh(float majorRadius, float minorRadius, int majorSegs, int minorSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < majorSegs; i++)
        {
            float u0 = MathF.Tau * i / majorSegs;
            float u1 = MathF.Tau * (i + 1) / majorSegs;

            for (int j = 0; j < minorSegs; j++)
            {
                float v0 = MathF.Tau * j / minorSegs;
                float v1 = MathF.Tau * (j + 1) / minorSegs;

                Vector3 p00 = EvalTorusVertex(majorRadius, minorRadius, u0, v0, out Vector3 c00);
                Vector3 p10 = EvalTorusVertex(majorRadius, minorRadius, u1, v0, out Vector3 c10);
                Vector3 p11 = EvalTorusVertex(majorRadius, minorRadius, u1, v1, out Vector3 c11);
                Vector3 p01 = EvalTorusVertex(majorRadius, minorRadius, u0, v1, out Vector3 c01);

                EmitCwTri(st, p00, p01, p11, (c00 + c01 + c11) / 3.0f);
                EmitCwTri(st, p00, p11, p10, (c00 + c11 + c10) / 3.0f);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralCrystalPrismCwMesh(float radius, float halfHeight, int sides)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 topApex = new(0.0f, halfHeight, 0.0f);
        Vector3 bottomApex = new(0.0f, -halfHeight, 0.0f);
        Vector3 center = Vector3.Zero;

        for (int i = 0; i < sides; i++)
        {
            float a0 = MathF.Tau * i / sides;
            float a1 = MathF.Tau * (i + 1) / sides;
            Vector3 p0 = new(MathF.Cos(a0) * radius, 0.0f, MathF.Sin(a0) * radius);
            Vector3 p1 = new(MathF.Cos(a1) * radius, 0.0f, MathF.Sin(a1) * radius);

            EmitCwTri(st, topApex, p1, p0, center);
            EmitCwTri(st, bottomApex, p0, p1, center);
        }

        return st.Commit();
    }

    private static Vector3 EvalTorusVertex(float R, float r, float u, float v, out Vector3 tubeCenter)
    {
        float cosU = MathF.Cos(u);
        float sinU = MathF.Sin(u);
        tubeCenter = new Vector3(R * cosU, 0.0f, R * sinU);
        float radial = R + r * MathF.Cos(v);
        return new Vector3(radial * cosU, r * MathF.Sin(v), radial * sinU);
    }

    private static void EmitCwTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 interiorRef)
    {
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        Vector3 outwardHint = (a + b + c) / 3.0f - interiorRef;
        if (cross.Dot(outwardHint) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        Vector3 n = (-cross).Normalized();
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(a);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(b);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(c);
    }
}
