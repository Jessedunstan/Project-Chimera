using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using SQuat = System.Numerics.Quaternion;
using CoreVoxel = Chimera.Core.Voxels.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Giant crab: a <see cref="GiantCrabWalker"/> with a real voxel deck (<see cref="MobileVoxelPlatform"/>), driven by a
/// <see cref="NomadRouteFollower"/>. Simulation worker: spawn, deck edits, step, publish a <see cref="GiantCrabPose"/>.
/// Main thread: a replica of the deck grid gets the published pose; the Hero rides on the replica
/// (<see cref="MobilePlatformRider"/>) and the presenter draws it. Commands: <c>/crab</c>, <c>/crab go</c>,
/// <c>/crab status</c>, <c>/crab build</c>, <c>/crab remove</c>.
/// </summary>
public partial class MainWorld
{
    private readonly PublishedValue<GiantCrabPose> _publishedCrabPose = new();
    private readonly ConcurrentQueue<(int X, int Y, int Z)> _pendingCrabDeckBlocks = new();
    private readonly ConcurrentQueue<SVector3> _pendingCrabGoals = new(); // /crab goto: the worker sets the walk goal

    // Spawn request, main thread -> simulation worker. The volatile flag is written last.
    private SVector3 _crabSpawnHip;
    private float _crabSpawnHeading;
    private ulong _crabSpawnSeed;
    private int _crabSpawnWidth, _crabSpawnLength;
    private volatile bool _crabSpawnRequested;
    private volatile bool _crabRemoveRequested;
    private int _crabSpawnCount;

    private NomadRouteFollower? _crabNomad;              // simulation worker only
    private MobileVoxelPlatform? _crabDeckReplica;       // main thread only
    private MobileVoxelPlatformPresenter? _crabPresenter;
    private GiantCrabPose _crabLatestPose;               // main thread copy of the last published pose
    private ulong _crabPhysicsSyncFrame;
    private MobilePlatformRide _heroCrabRide;            // Hero on the deck, carried, and the carry after a jump off

    /// <summary>Main thread, at world start: spawns a crab only when the slider <c>CrabSpawnAtStart</c> is on.</summary>
    private void SetupCrab()
    {
        if (_commandLineSliderBank.GetSliderValue(SliderId.CrabSpawnAtStart) >= 0.5f) SpawnCrabNearHero();
    }

    /// <summary>Main thread: asks the worker for a new crab near the Hero and builds the main-thread deck replica.</summary>
    private void SpawnCrabNearHero()
    {
        var platformSettings = MobilePlatformSettings.FromBank(_commandLineSliderBank);
        var crabSettings = GiantCrabSettings.FromBank(_commandLineSliderBank);
        int width = (int)MathF.Round(_commandLineSliderBank.GetSliderValue(SliderId.CrabDeckWidth));
        int length = (int)MathF.Round(_commandLineSliderBank.GetSliderValue(SliderId.CrabDeckLength));
        float legLength = crabSettings.LegLengthRatio * width;

        // The spawn point: of seeded directions & rings around the Hero, pick the driest, flattest walkable ground
        // (never spawning in water or on a cliff) so the crab can stride freely.
        _crabSpawnCount++;
        ulong seed = _config.Seed ^ (0x9E3779B97F4A7C15UL * (ulong)_crabSpawnCount);
        var rng = new DeterministicPrng(seed);
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        float distance = (2f * width) + legLength;
        float reachX = (0.5f * width) + legLength, reachZ = 0.5f * length;
        float angle = 0f, bestRange = float.MaxValue, bestScore = float.MaxValue;
        int x = 0, z = 0;
        const int spawnCandidates = 48;
        for (int c = 0; c < spawnCandidates; c++)
        {
            float a = rng.NextFloat01() * MathF.Tau;
            float ringMult = (c & 3) switch { 0 => 0.8f, 1 => 1.2f, 2 => 1.6f, _ => 2.0f };
            float ringDist = distance * ringMult;
            int cx = (int)MathF.Floor(hero.X + (MathF.Sin(a) * ringDist));
            int cz = (int)MathF.Floor(hero.Z + (MathF.Cos(a) * ringDist));
            float lo = float.MaxValue, hi = float.MinValue;
            bool hasWater = false;
            for (int i = -2; i <= 2; i++)
                for (int k = -2; k <= 2; k++)
                {
                    int sx = cx + (int)(i * 0.5f * reachX);
                    int sz = cz + (int)(k * 0.5f * reachZ);
                    float h = _stratigraphy.GetSurfaceElevation(sx, sz);
                    lo = MathF.Min(lo, h);
                    hi = MathF.Max(hi, h);
                    if (h <= _config.WaterSeaLevelY ||
                        (_voxelWorld != null && (_voxelWorld.GetVoxel(sx, (int)MathF.Floor(h), sz).IsFluid || _voxelWorld.GetVoxel(sx, (int)MathF.Floor(h) + 1, sz).IsFluid)))
                    {
                        hasWater = true;
                    }
                }
            float range = hi - lo;
            float score = range + (hasWater ? 100f : 0f);
            if (score < bestScore)
            {
                bestScore = score;
                bestRange = range;
                angle = a;
                x = cx;
                z = cz;
            }
        }
        float surface = _stratigraphy.GetSurfaceElevation(x, z);

        _crabDeckReplica = GiantCrabWalker.BuildDeck(width, length, in platformSettings);
        _crabPresenter?.QueueFree();
        _crabPresenter = new MobileVoxelPlatformPresenter { Name = "GiantCrabPresenter" };
        AddChild(_crabPresenter);
        _crabPresenter.Initialize(_crabDeckReplica, _voxelPresentation.TerrainMaterial, crabSettings.LegCount, legLength);
        _crabLatestPose = default;
        _heroCrabRide = default;

        _crabSpawnHip = new SVector3(x + 0.5f, surface + legLength, z + 0.5f);
        _crabSpawnHeading = angle + MathF.PI; // it first faces the Hero
        _crabSpawnSeed = seed;
        _crabSpawnWidth = width;
        _crabSpawnLength = length;
        _crabSpawnRequested = true;
        GD.Print($"[MainWorld] Crab spawn requested at ({x}, {surface}, {z}), {distance:F0} m from the Hero, footprint height range {bestRange:F0} m, deck {width}x{length}, leg {legLength:F1} m, seed {seed:X}.");
    }

    /// <summary>Simulation worker, each tick.</summary>
    private void StepCrab(ulong microTick)
    {
        if (_crabRemoveRequested)
        {
            _crabNomad = null;
            _pendingCrabDeckBlocks.Clear();
            _crabRemoveRequested = false;
            GD.Print("[MainWorld] Crab removed.");
        }
        if (_crabSpawnRequested)
        {
            var platformSettings = MobilePlatformSettings.FromBank(_commandLineSliderBank);
            var crabSettings = GiantCrabSettings.FromBank(_commandLineSliderBank);
            MobileVoxelPlatform deck = GiantCrabWalker.BuildDeck(_crabSpawnWidth, _crabSpawnLength, in platformSettings);
            var crab = new GiantCrabWalker(deck, in crabSettings, _voxelWorld, _crabSpawnHip, _crabSpawnHeading);
            _crabNomad = new NomadRouteFollower(crab, _voxelWorld, _crabSpawnSeed, NomadRouteSettings.FromBank(_commandLineSliderBank));
            _crabSpawnRequested = false;
            GD.Print($"[MainWorld] Crab spawned: body {crab.BodyCenter}, mass {deck.MassKg:F0} kg, speed {crab.Speed:F2} m/s, stride {crab.StrideLength:F2} m, {_crabNomad.WaypointCount} waypoints, first {_crabNomad.Waypoints[0]}.");
        }

        var nomad = _crabNomad;
        if (nomad == null) return;
        while (_pendingCrabDeckBlocks.TryDequeue(out var b))
        {
            nomad.Crab.Deck.SetVoxel(b.X, b.Y, b.Z, CoreVoxel.CreateArchitectural(MaterialId.WoodOak));
        }

        bool steerActive, steerJump;
        float steerX, steerZ, steerCamYaw, steerSpeedScale;
        lock (_crabSteerLock)
        {
            steerActive = _crabSteerActive;
            steerX = _crabSteerMoveX;
            steerZ = _crabSteerMoveZ;
            steerCamYaw = _crabSteerCamYaw;
            steerJump = _crabSteerJump;
            steerSpeedScale = _crabSteerSpeedScale;
        }

        if (steerActive)
        {
            // Camera forward in world XZ is (-sin(camYaw), -cos(camYaw)); GiantCrabWalker Heading defines
            // crab forward as (+sin(Heading), +cos(Heading)), so camera-aligned heading is atan2(-sin, -cos).
            float camTargetHeading = MathF.Atan2(-MathF.Sin(steerCamYaw), -MathF.Cos(steerCamYaw));
            var worldMoveXZ = new System.Numerics.Vector2(steerX, steerZ);
            nomad.Crab.SetDirectSteer2D(worldMoveXZ, camTargetHeading, jumpSurge: steerJump, speedScale: steerSpeedScale);
        }
        else if (nomad.Crab.IsDirectSteering)
        {
            nomad.Crab.ClearDirectSteer();
            nomad.Crab.SetGoal(nomad.Waypoints[nomad.CurrentWaypoint]);
        }

        while (_pendingCrabGoals.TryDequeue(out SVector3 goal))
        {
            if (!steerActive) nomad.Crab.SetGoal(goal);
        }
        nomad.Step(_voxelWorld);
        PushTreeWithCrab(nomad.Crab);
        _publishedCrabPose.Publish(GiantCrabPose.Capture(nomad, microTick + 1)); // tick 0 means "no pose yet"
    }

    /// <summary>Main thread: moves the deck replica to the last published pose (no motion when no new pose).</summary>
    private void SyncCrabReplica()
    {
        var deck = _crabDeckReplica;
        if (deck == null) return;
        if (_publishedCrabPose.TryRead(out GiantCrabPose pose) && pose.Tick != _crabLatestPose.Tick)
        {
            _crabLatestPose = pose;
            deck.MoveKinematic(pose.DeckPosition, pose.DeckOrientation);
        }
        else
        {
            deck.MoveKinematic(deck.Position, deck.Orientation);
        }
    }

    /// <summary>
    /// Main thread, in the Hero physics step (under the Hero lock). When the Hero feet are near the deck, steps the Hero
    /// against the deck and returns true. Else returns false and the caller steps the Hero against the world.
    /// </summary>
    private bool TryStepHeroOnCrabDeck(in KinematicInput intent)
    {
        if (_phaseEMountedFlyerIndex >= 0)
        {
            return TryStepPhaseEMountedRider(ref _heroKinematicBody, in intent);
        }
        if (_phaseESteeringCrab)
        {
            return TryStepHeroSteeringPhaseECrab(in intent);
        }
        if (_heroSteeringCrab && Engine.GetPhysicsFrames() != _lastCrabSteerPhysicsFrame)
        {
            // Player released steering or paused: zero movement while remaining mounted
            UpdateCrabSteerState(active: true, System.Numerics.Vector2.Zero, jump: false, speedScale: 1f);
        }

        var deck = _crabDeckReplica;
        if (deck == null) return false;
        SyncCrabReplica();
        _crabPhysicsSyncFrame = Engine.GetPhysicsFrames();
        if (_crabLatestPose.Tick == 0) return false;

        bool steppedOnDeck = MobilePlatformRider.TryStepOnPlatform(deck, _voxelWorld, ref _heroKinematicBody, in intent, ref _heroCrabRide);
        if (_heroSteeringCrab && !steppedOnDeck && !_heroCrabRide.OnDeck &&
            SVector3.DistanceSquared(_heroKinematicBody.Position, CrabDeckCenterFloorWorld()) > 144.0f)
        {
            _heroSteeringCrab = false;
            UpdateCrabSteerState(active: false, System.Numerics.Vector2.Zero, jump: false, speedScale: 1f);
            _commandChat?.AddLogMessage("[color=#ffab40]🦀 Disembarked from Giant Crab steering saddle.[/color]");
        }
        return steppedOnDeck;
    }

    /// <summary>Main thread, each frame.</summary>
    private void UpdateCrabPresentation()
    {
        if (_crabDeckReplica == null || _crabPresenter == null) return;
        // The physics step syncs the replica. When it does not run (pause, a mount), the frame syncs it.
        if (Engine.GetPhysicsFrames() - _crabPhysicsSyncFrame > 1) SyncCrabReplica();
        _crabPresenter.UpdateDeck();
        _crabPresenter.UpdateLegs(in _crabLatestPose);
    }

    private bool _heroSteeringCrab;
    private ulong _lastCrabSteerPhysicsFrame;
    private readonly object _crabSteerLock = new();
    private bool _crabSteerActive;
    private float _crabSteerMoveX;
    private float _crabSteerMoveZ;
    private float _crabSteerCamYaw;
    private bool _crabSteerJump;
    private float _crabSteerSpeedScale = 1f;

    private void UpdateCrabSteerState(bool active, System.Numerics.Vector2 moveDir, bool jump = false, float speedScale = 1f)
    {
        float camYaw = _cameraController?.HeroYaw ?? 0f;
        lock (_crabSteerLock)
        {
            _crabSteerActive = active;
            _crabSteerMoveX = moveDir.X;
            _crabSteerMoveZ = moveDir.Y;
            _crabSteerCamYaw = camYaw;
            _crabSteerJump = jump;
            _crabSteerSpeedScale = speedScale;
        }
    }

    /// <summary>Right-click on the Giant Crab's buildable platform: places the held block item onto the deck.</summary>
    private bool TryHandleCrabDeckClick(SVector3 origin, SVector3 dir, float maxDist)
    {
        var deck = _crabDeckReplica;
        if (deck == null || _crabLatestPose.Tick == 0) return false;

        SVector3 localOrigin = deck.WorldToLocal(origin);
        SVector3 localDir = deck.WorldDirectionToLocal(dir);
        if (!VoxelRaycast.Cast(deck, localOrigin, localDir, maxDistance: maxDist, out var hit)) return false;
        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var worldHit) && worldHit.Distance < hit.Distance) return false;

        var (px, py, pz) = hit.PlacementVoxel;
        if (!deck.IsInBounds(px, py, pz) || !deck.GetVoxel(px, py, pz).IsAir) return false;

        var activeItem = _tactileHotbarHud?.ActiveItem;
        if (activeItem == null || string.IsNullOrWhiteSpace(activeItem.Key)) return false;
        var archetype = Chimera.Presentation.Godot.Voxel.MicroVoxelItemCatalog.ResolveHotbarArchetype(activeItem.Key);
        if (archetype == Chimera.Core.Macro.Items.SimItemArchetypeId.None) return false;

        var simDef = Chimera.Core.Macro.Items.SimItemArchetypeRegistry.GetDefinition(archetype);
        var catalogDef = Chimera.Presentation.Godot.Voxel.MicroVoxelItemCatalog.Get(activeItem.Key);
        MaterialId mat = simDef.DefaultMaterial != MaterialId.None
            ? simDef.DefaultMaterial
            : (catalogDef?.Material ?? MaterialId.WoodOak);
        deck.SetVoxel(px, py, pz, CoreVoxel.CreateArchitectural(mat));
        _pendingCrabDeckBlocks.Enqueue((px, py, pz));
        _placementAudioPlayer?.Play();
        _lastMiningFeedback = $"Built {mat} block on Giant Crab platform at local ({px}, {py}, {pz})";
        return true;
    }

    /// <summary>[F] Interact: mount/dismount or take the steering saddle of the Giant Crab, Phase E2 Crab, SkyLeviathan, or Flying Mount.</summary>
    private bool TryToggleRideOrSteerWithF()
    {
        if (_mountedSkyCreatureId >= 0)
        {
            _mountedSkyCreatureId = -1;
            _commandChat?.AddLogMessage("[color=#80deea]🦅 Dismounted SkyLeviathan.[/color]");
            return true;
        }

        if (_heroSteeringCrab)
        {
            _heroSteeringCrab = false;
            UpdateCrabSteerState(active: false, System.Numerics.Vector2.Zero);
            _commandChat?.AddLogMessage("[color=#ffab40]🦀 Released Giant Crab steering saddle.[/color]");
            return true;
        }

        if (TryToggleActivePhaseEMountDismount())
        {
            return true;
        }

        SVector3 heroPos;
        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

        if (_phaseECrabEngine != null &&
            TryGetPhaseECrabCarapaceBounds(out SVector3 pCrabCenter, out SQuat pCrabOrient, out SVector3 pCrabHalfExtents, out _) &&
            IsHeroOnPhaseECrabCarapace(heroPos, pCrabCenter, pCrabOrient, pCrabHalfExtents))
        {
            return TryMountNearestPhaseEMountWithF(heroPos);
        }

        if (_crabDeckReplica != null && _crabLatestPose.Tick != 0)
        {
            SVector3 crabCenter = CrabDeckCenterFloorWorld();
            if (_heroCrabRide.OnDeck || SVector3.DistanceSquared(heroPos, crabCenter) <= 36.0f)
            {
                if (!_heroCrabRide.OnDeck)
                {
                    TeleportHero(new Vector3(crabCenter.X, crabCenter.Y + 0.2f, crabCenter.Z));
                }
                _heroSteeringCrab = true;
                _lastCrabSteerPhysicsFrame = Engine.GetPhysicsFrames();
                UpdateCrabSteerState(active: true, System.Numerics.Vector2.Zero);
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 Mounted Giant Crab steering saddle! Use WASD to steer, [F] to release.[/color]");
                return true;
            }
        }

        if (TryMountNearestPhaseEMountWithF(heroPos))
        {
            return true;
        }

        if (_skyCreaturePresenter != null)
        {
            int leviCount = _skyCreaturePresenter.LeviathanDeckCount;
            for (int i = 0; i < leviCount; i++)
            {
                if (_skyCreaturePresenter.TryGetLeviathanDeckBounds(i, out var deck) &&
                    SVector3.DistanceSquared(heroPos, deck.CenterWorld) <= 64.0f)
                {
                    _mountedSkyCreatureId = i;
                    _commandChat?.AddLogMessage("[color=#80deea]🦅 Mounted SkyLeviathan! Press [F] to dismount.[/color]");
                    return true;
                }
            }
        }

        return false;
    }

    private void SteerCrabFromRider(in KinematicInput intent)
    {
        if (_crabDeckReplica == null) return;
        _lastCrabSteerPhysicsFrame = Engine.GetPhysicsFrames();
        float baseMove = _cameraController?.HeroMoveSpeed ?? KinematicInput.DefaultMoveSpeed;
        float speedScale = intent.MoveSpeed > baseMove * 1.15f ? 1.35f : 1.0f;
        UpdateCrabSteerState(active: true, intent.MoveDirection, intent.Jump, speedScale);
    }

    private void SteerCrabFromRider(System.Numerics.Vector2 moveDir)
    {
        if (_crabDeckReplica == null) return;
        _lastCrabSteerPhysicsFrame = Engine.GetPhysicsFrames();
        UpdateCrabSteerState(active: true, moveDir);
    }

    /// <summary>World point on the deck floor at the deck centre (local floor top is y = 2).</summary>
    private SVector3 CrabDeckCenterFloorWorld()
    {
        var deck = _crabDeckReplica!;
        return deck.LocalToWorld(new SVector3(0.5f * deck.SizeX, 2.05f, 0.5f * deck.SizeZ));
    }

    /// <summary>Command Chat: <c>/crab</c> (spawn), <c>/crab go</c>, <c>/crab goto &lt;x&gt; &lt;z&gt;</c>, <c>/crab status</c>, <c>/crab build</c>, <c>/crab remove</c>.</summary>
    private bool TryHandleCrabCommand(string verb, string[] parts)
    {
        if (verb != "/crab") return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "spawn";
        if (sub != "spawn" && _crabDeckReplica == null)
        {
            _commandChat?.AddLogMessage("[color=#ef5350]No giant crab yet. Type /crab to spawn one.[/color]");
            return true;
        }

        switch (sub)
        {
            case "spawn":
                SpawnCrabNearHero();
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 A giant crab comes out near you. /crab go puts you on its deck; /crab status tells its state; /crab remove removes it.[/color]");
                break;
            case "remove":
                // Main thread: the replica and the presenter. The worker drops its walker at its next step.
                _heroSteeringCrab = false;
                UpdateCrabSteerState(active: false, System.Numerics.Vector2.Zero);
                _crabPresenter?.QueueFree();
                _crabPresenter = null;
                _crabDeckReplica = null;
                _crabLatestPose = default;
                _heroCrabRide = default;
                _crabRemoveRequested = true;
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 The giant crab is gone. Type /crab to spawn a new one.[/color]");
                break;
            case "go":
                if (_crabLatestPose.Tick == 0)
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]The crab is not ready yet. Try again in a moment.[/color]");
                    break;
                }
                SVector3 p = CrabDeckCenterFloorWorld();
                TeleportHero(new Vector3(p.X, p.Y + 0.2f, p.Z));
                _commandChat?.AddLogMessage("[color=#ffab40]🦀 You stand on the deck of the giant crab. It carries you.[/color]");
                break;
            case "goto":
            {
                if (parts.Length < 4 || !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gx)
                    || !float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gz))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]Usage: /crab goto <x> <z>[/color]");
                    break;
                }
                _pendingCrabGoals.Enqueue(new SVector3(gx, 0f, gz)); // the walker steers in x and z only
                _commandChat?.AddLogMessage($"[color=#ffab40]🦀 The crab walks toward ({gx:F0}, {gz:F0}). It goes on with its route when it arrives.[/color]");
                break;
            }
            case "build":
            {
                var deck = _crabDeckReplica!;
                if (!TryFindFreeDeckCell(deck, out int bx, out int bz))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]The deck has no free cell.[/color]");
                    break;
                }
                deck.SetVoxel(bx, 2, bz, CoreVoxel.CreateArchitectural(MaterialId.WoodOak)); // main-thread replica
                _pendingCrabDeckBlocks.Enqueue((bx, 2, bz));                          // worker deck (mass)
                _commandChat?.AddLogMessage($"[color=#ffab40]🦀 Oak block placed on the deck at local ({bx}, 2, {bz}).[/color]");
                break;
            }
            default:
                _commandChat?.AddLogMessage($"[color=#ffab40]🦀 {CrabStatusLine()}[/color]");
                break;
        }
        return true;
    }

    private static bool TryFindFreeDeckCell(MobileVoxelPlatform deck, out int x, out int z)
    {
        // Search from the deck corner (inside the rail) so that a build does not land where the Hero stands (centre).
        for (z = 1; z < deck.SizeZ - 1; z++)
            for (x = 1; x < deck.SizeX - 1; x++)
                if (deck.GetVoxel(x, 2, z).IsAir) return true;
        x = z = 0;
        return false;
    }

    private string CrabStatusLine()
    {
        GiantCrabPose p = _crabLatestPose;
        return $"Giant crab at ({p.BodyCenter.X:F0}, {p.BodyCenter.Y:F0}, {p.BodyCenter.Z:F0}) | speed {p.ActualSpeedMs:F2}/{p.Speed:F2} m/s | gait phase {p.GaitPhase01:F2}, {p.PlantedFootCount}/{p.LegCount} feet planted | traction {p.MeanTraction01:F2} | tilt {p.DeckTiltRadians * 180f / MathF.PI:F1} deg | need {p.Need:F2}{(p.IsResting ? " (resting)" : string.Empty)} | waypoint {p.CurrentWaypoint}, reached {p.WaypointsReached}, skipped {p.WaypointsSkipped} | blocked {p.Blocked} ({p.BlockReason}) | mass {p.MassKg:F0} kg | Hero on deck: {_heroCrabRide.OnDeck} | steering: {_heroSteeringCrab}";
    }
}
