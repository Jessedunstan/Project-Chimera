using System;
using System.Collections.Concurrent;
using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Chimera.Narrative;
using Chimera.Presentation.Godot.Voxel;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using CoreVoxel = Chimera.Core.Voxels.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Sailing sky island: a free Malachor V island (<see cref="SkyIslandSailer"/>) with a woven vine sail and a helm.
/// Simulation worker: spawn, sail and helm settings, deck edits, step, publish a <see cref="SkyIslandPose"/>.
/// Main thread: a replica of the island grid gets the published pose; the Hero rides on the replica with the crab deck
/// rule (<see cref="MobilePlatformRider.TryStepOnPlatform"/>), steers at the helm, and the presenter draws the grid.
/// Commands: <c>/island</c>, <c>/island board</c>, <c>/island sail &lt;0..1&gt;</c>, <c>/island helm &lt;degrees&gt;</c>,
/// <c>/island anchor</c>, <c>/island build</c>, <c>/island status</c>.
/// </summary>
public partial class MainWorld
{
    private readonly PublishedValue<SkyIslandPose> _publishedSkyIslandPose = new();
    private readonly PublishedValue<SVector2> _publishedSkyIslandWind = new();
    private readonly object _orographicWeatherLock = new();
    private readonly record struct SkyIslandBlockPlacement(int X, int Y, int Z, MaterialId Material, SimItemArchetypeId Archetype);
    private readonly ConcurrentQueue<SkyIslandBlockPlacement> _pendingSkyIslandBlocks = new();
    private readonly ConcurrentQueue<(int X, int Y, int Z)> _pendingSkyIslandBlockRollbacks = new();

    // Spawn request and helm settings, main thread -> simulation worker. The volatile spawn flag is written last.
    private SkyIslandSpawn _skyIslandSpawn;
    private volatile bool _skyIslandSpawnRequested;
    private volatile float _skyIslandSailTarget;
    private volatile float _skyIslandRudderTarget;
    private volatile bool _skyIslandAnchorTarget;
    private volatile float _skyIslandLoadKg;

    private SkyIslandSailer? _skyIslandSim;                // simulation worker only
    private SeededSkyObstacleField? _skyObstacleField;     // simulation worker only (built once)
    private SkyIslandSailer? _skyIslandReplica;            // main thread only: its Body is the replica grid
    private MobileVoxelPlatformPresenter? _skyIslandPresenter;
    private SkyIslandPose _skyIslandLatestPose;            // main thread copy of the last published pose
    private int _skyIslandReplicaSailRows;
    private ulong _skyIslandPhysicsSyncFrame;
    private MobilePlatformRide _heroIslandRide;
    private bool _heroAtHelm;

    private SkyIslandSettings SkyIslandSettingsNow => SkyIslandSettings.FromBank(_commandLineSliderBank);

    /// <summary>Ensures the sailing sky island and volumetric cloud sea are active when travelling to the sky.</summary>
    private void EnsureSkyIslandActiveForSkyScenario()
    {
        _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
        if (_skyIslandReplica == null)
        {
            SpawnSkyIslandNearHero(out _);
        }
    }

    /// <summary>Main thread: finds a free island near the Hero, builds the replica and asks the worker for the island.</summary>
    private bool SpawnSkyIslandNearHero(out SkyIslandSpawn spawn)
    {
        var settings = SkyIslandSettingsNow;
        var platformSettings = MobilePlatformSettings.FromBank(_commandLineSliderBank);
        SVector3 hero;
        lock (_heroInputLock) hero = _heroKinematicBody.Position;
        var field = new SeededSkyObstacleField(_stratigraphy);
        ulong t0 = Time.GetTicksUsec();
        if (!SkyIslandSailer.TryFindFreeIsland(_config.Seed, hero.X, hero.Z, in settings, in platformSettings, field, out spawn))
        {
            GD.Print($"[SkyIsland] No free island floats within {settings.SpawnSearchRings} sky cells of the Hero.");
            return false;
        }

        _skyIslandReplica = SkyIslandSailer.Create(_config.Seed, in spawn, in settings, in platformSettings);
        _skyIslandPresenter?.QueueFree();
        _skyIslandPresenter = new MobileVoxelPlatformPresenter { Name = "SkyIslandPresenter" };
        AddChild(_skyIslandPresenter);
        _skyIslandPresenter.Initialize(_skyIslandReplica.Body, _voxelPresentation.TerrainMaterial, 0, 1f);
        _skyIslandLatestPose = default;
        _skyIslandReplicaSailRows = 0;
        _heroIslandRide = default;
        _heroAtHelm = false;
        _skyIslandSailTarget = 0f;
        _skyIslandRudderTarget = 0f;
        _skyIslandAnchorTarget = false;

        _skyIslandSpawn = spawn;
        _skyIslandSpawnRequested = true;
        SVector3 c = spawn.CenterOfMassWorld;
        GD.Print($"[SkyIsland] Spawn requested: sky cell ({spawn.CellX}, {spawn.CellZ}) after {spawn.CellsTried} cells, centre of mass ({c.X:F1}, {c.Y:F1}, {c.Z:F1}), {Horizontal(c - hero):F0} m from the Hero, radius {spawn.Shape.Radius:F1} m, keel {spawn.Shape.SpireHeight:F1} m, mass {spawn.MassKg:F0} kg, Malachor V {spawn.MalachorKg:F0} kg, heading {spawn.HeadingRad * 180f / MathF.PI:F0} deg, search {(Time.GetTicksUsec() - t0) / 1000f:F1} ms.");
        return true;
    }

    /// <summary>Simulation worker, each tick.</summary>
    private void StepSkyIsland(ulong microTick)
    {
        if (_skyIslandSpawnRequested)
        {
            var settings = SkyIslandSettingsNow;
            _skyObstacleField ??= new SeededSkyObstacleField(_stratigraphy);
            _skyIslandSim = SkyIslandSailer.Create(_config.Seed, in _skyIslandSpawn, in settings, MobilePlatformSettings.FromBank(_commandLineSliderBank));
            _pendingSkyIslandBlocks.Clear();
            _pendingSkyIslandBlockRollbacks.Clear();
            _skyIslandSpawnRequested = false;
            GD.Print($"[SkyIsland] Island spawned on the worker: grid {_skyIslandSim.Body.SizeX}x{_skyIslandSim.Body.SizeY}x{_skyIslandSim.Body.SizeZ}, {_skyIslandSim.Body.SolidVoxelCount} voxels, float height {_skyIslandSim.EquilibriumAltitudeM:F1} m.");
        }

        var island = _skyIslandSim;
        if (island == null || _skyObstacleField == null) return;
        while (_pendingSkyIslandBlocks.TryDequeue(out var b))
        {
            if (_heroBackpack == null || !_heroBackpack.TryExtractFirstOf(b.Archetype, out _))
            {
                _pendingSkyIslandBlockRollbacks.Enqueue((b.X, b.Y, b.Z));
                _commandChat?.AddLogMessage($"[color=#ef5350]⛵ Cannot place {MaterialRegistry.GetMaterialName(b.Material)} on the island: no {b.Archetype} left in backpack.[/color]");
                continue;
            }
            island.Body.SetVoxel(b.X, b.Y, b.Z, CoreVoxel.CreateArchitectural(b.Material));
        }
        if (island.Anchored != _skyIslandAnchorTarget) island.SetAnchored(_skyIslandAnchorTarget);
        island.SetSail(_skyIslandSailTarget);
        island.SetRudder(_skyIslandRudderTarget);
        island.LoadKg = _skyIslandLoadKg;
        _publishedSkyIslandWind.TryRead(out SVector2 wind);
        island.Step(wind, _skyObstacleField);
        _publishedSkyIslandPose.Publish(SkyIslandPose.Capture(island, microTick + 1)); // tick 0 means "no pose yet"
    }

    /// <summary>Main thread: moves the replica to the last published pose and mirrors the sail rows.</summary>
    private void SyncSkyIslandReplica()
    {
        var replica = _skyIslandReplica;
        if (replica == null) return;
        MobileVoxelPlatform body = replica.Body;
        while (_pendingSkyIslandBlockRollbacks.TryDequeue(out var rb))
        {
            if (body.IsInBounds(rb.X, rb.Y, rb.Z)) body.SetVoxel(rb.X, rb.Y, rb.Z, CoreVoxel.Air);
        }
        if (_publishedSkyIslandPose.TryRead(out SkyIslandPose pose) && pose.Tick != _skyIslandLatestPose.Tick)
        {
            _skyIslandLatestPose = pose;
            if (pose.SailRows != _skyIslandReplicaSailRows)
            {
                SkyIslandBuilder.ApplySailRows(body, replica.Layout, pose.SailRows);
                _skyIslandReplicaSailRows = pose.SailRows;
            }
            body.MoveKinematic(pose.Position, pose.Orientation);
        }
        else
        {
            body.MoveKinematic(body.Position, body.Orientation);
        }

        // Wind at the island for the next worker tick: the weather model cell at the island, plus the seeded sky current.
        SVector3 c = pose.Tick != 0 ? pose.CenterOfMass : body.CenterOfMassWorld;
        SVector3 cellWind = default;
        if (_orographicWeatherEngine != null)
        {
            lock (_orographicWeatherLock)
            {
                int ox = Math.Clamp((int)MathF.Floor(c.X / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimX / 2), 0, _orographicWeatherEngine.DimX - 1);
                int oy = Math.Clamp((int)MathF.Floor(c.Y / AtmosphericWeatherEngine.CellHeightM), 0, _orographicWeatherEngine.DimY - 1);
                int oz = Math.Clamp((int)MathF.Floor(c.Z / AtmosphericWeatherEngine.CellWidthM) + (_orographicWeatherEngine.DimZ / 2), 0, _orographicWeatherEngine.DimZ - 1);
                cellWind = _orographicWeatherEngine.GetCell(ox, oy, oz).WindVelocity;
            }
        }
        _publishedSkyIslandWind.Publish(new SVector2(cellWind.X, cellWind.Z) + SkyIslandSettingsNow.SkyCurrent(_config.Seed));
    }

    /// <summary>
    /// Main thread, in the Hero physics step (under the Hero lock). Near the island the Hero steps against the island grid
    /// and the method returns true; else it returns false and the caller steps the Hero against the world.
    /// </summary>
    private bool TryStepHeroOnSkyIsland(in KinematicInput intent)
    {
        var replica = _skyIslandReplica;
        if (replica == null) return false;
        SyncSkyIslandReplica();
        _skyIslandPhysicsSyncFrame = Engine.GetPhysicsFrames();
        if (_skyIslandLatestPose.Tick == 0) return false;

        KinematicInput step = intent;
        if (_heroAtHelm)
        {
            // Hands on the helm: the movement keys steer and set the sail; the Hero stands. Space lets go.
            ApplyHelmInput(intent, AabbVoxelCollider.Dt);
            step = new KinematicInput(SVector2.Zero, false, intent.Dive, 0f, intent.JumpVelocity, intent.Gravity, intent.TerminalVelocity);
            if (intent.Jump) ReleaseHelm("You let go of the helm.");
        }
        bool onIsland = MobilePlatformRider.TryStepOnPlatform(replica.Body, _voxelWorld, ref _heroKinematicBody, in step, ref _heroIslandRide);
        _skyIslandLoadKg = _heroIslandRide.OnDeck ? _combatSettings.HumanoidBodyMassKg : 0f;
        if (_heroAtHelm && HeroDistanceToHelm() > SkyIslandSettingsNow.HelmReachM) ReleaseHelm("You are out of reach of the helm.");
        return onIsland;
    }

    /// <summary>Helm input from the movement keys: forward/back raise/lower the sail, left/right set the rudder.</summary>
    private void ApplyHelmInput(in KinematicInput intent, float dt)
    {
        SkyIslandSettings s = SkyIslandSettingsNow;
        float yaw = _cameraController?.HeroYaw ?? 0f;
        var forward = new SVector2(-MathF.Sin(yaw), -MathF.Cos(yaw));
        var right = new SVector2(MathF.Cos(yaw), -MathF.Sin(yaw));
        float throttle = SVector2.Dot(intent.MoveDirection, forward) + _skyIslandProofThrottle;
        float steer = SVector2.Dot(intent.MoveDirection, right) + _skyIslandProofSteer;
        _skyIslandSailTarget = Math.Clamp(_skyIslandSailTarget + (throttle * s.HelmSailRatePerSecond * dt), 0f, 1f);
        float rudderGoal = Math.Clamp(steer, -1f, 1f) * s.MaxRudderRadians;
        float maxChange = s.HelmRudderRateRadPerSecond * dt;
        _skyIslandRudderTarget += Math.Clamp(rudderGoal - _skyIslandRudderTarget, -maxChange, maxChange);
        if (throttle > 0f && _skyIslandAnchorTarget) _skyIslandAnchorTarget = false; // setting sail weighs the anchor
    }

    private float HeroDistanceToHelm()
    {
        var replica = _skyIslandReplica;
        if (replica == null) return float.MaxValue;
        SkyIslandLayout l = replica.Layout;
        SVector3 helm = replica.Body.LocalToWorld(new SVector3(l.HelmX + 0.5f, l.HelmY - 1f, l.HelmZ + 0.5f));
        return SVector3.Distance(helm, _heroKinematicBody.Position);
    }

    /// <summary>Main thread: the Hero puts a hand on the helm (contact within reach, Law IX) or lets go.</summary>
    private bool TryToggleHelm()
    {
        if (_heroAtHelm)
        {
            ReleaseHelm("You let go of the helm.");
            return true;
        }
        float d;
        lock (_heroInputLock) d = HeroDistanceToHelm();
        float reach = SkyIslandSettingsNow.HelmReachM;
        if (!_heroIslandRide.OnDeck || d > reach)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]The helm is {d:F1} m away. Stand on the island within {reach:F1} m of it.[/color]");
            return false;
        }
        _heroAtHelm = true;
        GD.Print($"[SkyIsland] Hero takes the helm at {d:F2} m (reach {reach:F1} m).");
        _commandChat?.AddLogMessage("[color=#80deea]⛵ Your hands are on the helm. W/S raise and lower the sail, A/D turn the island. Space or right-click lets go.[/color]");
        return true;
    }

    private void ReleaseHelm(string message)
    {
        if (!_heroAtHelm) return;
        _heroAtHelm = false;
        _skyIslandRudderTarget = 0f;
        _commandChat?.AddLogMessage($"[color=#80deea]⛵ {message}[/color]");
    }

    /// <summary>
    /// Main thread, right mouse button: a ray that hits the island grid before the world hits the helm (take or let go)
    /// or places the held block item on the island. Returns true when the island took the click.
    /// </summary>
    private bool TryHandleSkyIslandClick(SVector3 origin, SVector3 dir, float maxDist)
    {
        var replica = _skyIslandReplica;
        if (replica == null || _skyIslandLatestPose.Tick == 0) return false;
        MobileVoxelPlatform body = replica.Body;
        SVector3 localOrigin = body.WorldToLocal(origin);
        SVector3 localDir = body.WorldDirectionToLocal(dir);
        if (!VoxelRaycast.Cast(body, localOrigin, localDir, maxDistance: maxDist, out var hit)) return false;
        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var worldHit) && worldHit.Distance < hit.Distance) return false;
        if (replica.Layout.IsHelmCell(hit.VoxelX, hit.VoxelY, hit.VoxelZ)) return TryToggleHelm();
        var (px, py, pz) = hit.PlacementVoxel;
        return PlaceSkyIslandBlock(px, py, pz);
    }

    /// <summary>
    /// Main thread: resolves the Hero's active held hotbar item via <see cref="MicroVoxelItemCatalog"/> /
    /// <see cref="SimItemArchetypeRegistry"/>, verifies the Hero carries one in <c>_heroBackpackView</c>,
    /// places it on the replica, and enqueues consumption + placement on the simulation worker.
    /// </summary>
    private bool PlaceSkyIslandBlock(int x, int y, int z)
    {
        var replica = _skyIslandReplica;
        if (replica == null || !replica.Body.IsInBounds(x, y, z) || !replica.Body.GetVoxel(x, y, z).IsAir) return false;
        if (replica.Layout.IsSailCell(x, y, z)) return false;

        var activeItem = _tactileHotbarHud?.ActiveItem;
        if (activeItem == null || string.IsNullOrWhiteSpace(activeItem.Key))
        {
            _commandChat?.AddLogMessage("[color=#ef5350]Hold a placeable block item in your hotbar to build on the island.[/color]");
            return false;
        }

        SimItemArchetypeId archetype = MicroVoxelItemCatalog.ResolveHotbarArchetype(activeItem.Key);
        if (archetype == SimItemArchetypeId.None)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]{activeItem.Name} is not a placeable block item.[/color]");
            return false;
        }

        var simDef = SimItemArchetypeRegistry.GetDefinition(archetype);
        var catalogDef = MicroVoxelItemCatalog.Get(activeItem.Key);
        MaterialId material = simDef.DefaultMaterial != MaterialId.None
            ? simDef.DefaultMaterial
            : (catalogDef?.Material ?? MaterialId.None);

        bool isPlaceable = (simDef.Classification & SimItemClassification.SolidVoxelBlock) != 0
            && (simDef.Capabilities & SimItemCapabilityFlags.VoxelPlacer) != 0
            && material != MaterialId.None;
        if (!isPlaceable)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]{activeItem.Name} cannot be placed as a voxel block on the island.[/color]");
            return false;
        }

        int available = CountBackpackArchetype(archetype);
        int pendingSame = 0;
        foreach (var req in _pendingSkyIslandBlocks)
        {
            if (req.Archetype == archetype) pendingSame++;
        }
        if (available - pendingSame < 1)
        {
            _commandChat?.AddLogMessage($"[color=#ef5350]You carry no {activeItem.Name} ({archetype}) in your backpack.[/color]");
            return false;
        }

        replica.Body.SetVoxel(x, y, z, CoreVoxel.CreateArchitectural(material));
        _pendingSkyIslandBlocks.Enqueue(new SkyIslandBlockPlacement(x, y, z, material, archetype));
        string matName = MaterialRegistry.GetMaterialName(material);
        _commandChat?.AddLogMessage($"[color=#80deea]⛵ {matName} placed on the island at local ({x}, {y}, {z}).[/color]");
        return true;
    }

    /// <summary>Main thread, each frame.</summary>
    private void UpdateSkyIslandPresentation()
    {
        if (_skyIslandReplica == null || _skyIslandPresenter == null) return;
        // The physics step syncs the replica. When it does not run (pause, a mount), the frame syncs it.
        if (Engine.GetPhysicsFrames() - _skyIslandPhysicsSyncFrame > 1) SyncSkyIslandReplica();
        if (_skyIslandLatestPose.Tick == 0) return;
        _skyIslandPresenter.Visible = true;
        _skyIslandPresenter.UpdateDeck();
    }

    /// <summary>World point of the boarding cell (Hero feet on the deck soil).</summary>
    private SVector3 SkyIslandBoardPointWorld()
    {
        var replica = _skyIslandReplica!;
        SkyIslandLayout l = replica.Layout;
        return replica.Body.LocalToWorld(new SVector3(l.DeckX + 0.5f, l.DeckY + 0.05f, l.DeckZ + 0.5f));
    }

    /// <summary>Command Chat: <c>/island</c> and its sub-commands (see the class summary).</summary>
    private bool TryHandleSkyIslandCommand(string verb, string[] parts)
    {
        if (verb != "/island") return false;
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "find";
        if (sub != "find" && _skyIslandReplica == null)
        {
            _commandChat?.AddLogMessage("[color=#ef5350]No sailing island yet. Type /island to find one.[/color]");
            return true;
        }

        var inv = System.Globalization.CultureInfo.InvariantCulture;
        switch (sub)
        {
            case "find":
                if (_skyIslandReplica == null)
                {
                    if (!SpawnSkyIslandNearHero(out SkyIslandSpawn spawn))
                    {
                        _commandChat?.AddLogMessage("[color=#ef5350]No free island floats near you. Move to another place and try again.[/color]");
                        break;
                    }
                    SVector3 c = spawn.CenterOfMassWorld;
                    _commandChat?.AddLogMessage($"[color=#80deea]⛵ A free sky island floats at ({c.X:F0}, {c.Y:F0}, {c.Z:F0}). /island board puts you on its deck.[/color]");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#80deea]⛵ {SkyIslandStatusLine()}[/color]");
                }
                break;
            case "board":
                if (_skyIslandLatestPose.Tick == 0)
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]The island is not ready yet. Try again in a moment.[/color]");
                    break;
                }
                SVector3 p = SkyIslandBoardPointWorld();
                TeleportHero(new Vector3(p.X, p.Y + 0.2f, p.Z));
                _commandChat?.AddLogMessage("[color=#80deea]⛵ You stand on the sky island. The helm is behind the mast: right-click it to steer.[/color]");
                break;
            case "sail":
                if (parts.Length < 3 || !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, inv, out float sail))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]Usage: /island sail <0..1>[/color]");
                    break;
                }
                _skyIslandSailTarget = Math.Clamp(sail, 0f, 1f);
                if (_skyIslandSailTarget > 0f) _skyIslandAnchorTarget = false;
                _commandChat?.AddLogMessage($"[color=#80deea]⛵ Sail set to {_skyIslandSailTarget:F2}.[/color]");
                break;
            case "helm":
                if (parts.Length < 3 || !float.TryParse(parts[2], System.Globalization.NumberStyles.Float, inv, out float deg))
                {
                    _commandChat?.AddLogMessage("[color=#ef5350]Usage: /island helm <degrees> (positive turns to starboard)[/color]");
                    break;
                }
                float max = SkyIslandSettingsNow.MaxRudderRadians;
                _skyIslandRudderTarget = Math.Clamp(deg * MathF.PI / 180f, -max, max);
                _commandChat?.AddLogMessage($"[color=#80deea]⛵ Rudder at {_skyIslandRudderTarget * 180f / MathF.PI:F0} degrees.[/color]");
                break;
            case "anchor":
                _skyIslandAnchorTarget = !_skyIslandAnchorTarget;
                _commandChat?.AddLogMessage(_skyIslandAnchorTarget
                    ? "[color=#80deea]⛵ Anchor down: the sail is furled and the island stops.[/color]"
                    : "[color=#80deea]⛵ Anchor up. Set the sail to move.[/color]");
                break;
            case "build":
            {
                var replica = _skyIslandReplica!;
                SkyIslandLayout l = replica.Layout;
                bool placed = false;
                for (int r = 1; r <= 3 && !placed; r++)
                    for (int dz = -r; dz <= r && !placed; dz++)
                        for (int dx = -r; dx <= r && !placed; dx++)
                        {
                            int x = l.DeckX + dx, z = l.DeckZ + dz, y = DeckTop(replica.Body, x, z);
                            if (y < 0 || (dx == 0 && dz == 0) || replica.Layout.IsHelmCell(x, y, z) || (x == l.MastX && z == l.MastZ)) continue;
                            placed = PlaceSkyIslandBlock(x, y, z);
                        }
                if (!placed) _commandChat?.AddLogMessage("[color=#ef5350]No free deck cell near the boarding place.[/color]");
                break;
            }
            default:
                _commandChat?.AddLogMessage($"[color=#80deea]⛵ {SkyIslandStatusLine()}[/color]");
                break;
        }
        return true;
    }

    /// <summary>First air cell above the highest solid voxel of a column below the sail, or -1.</summary>
    private static int DeckTop(MobileVoxelPlatform body, int x, int z)
    {
        int top = -1;
        for (int y = 0; y < body.SizeY; y++) if (body.GetVoxel(x, y, z).IsSolid && body.GetVoxel(x, y + 1, z).IsAir && body.GetVoxel(x, y + 2, z).IsAir) { top = y + 1; break; }
        return top;
    }

    private string SkyIslandStatusLine()
    {
        SkyIslandPose p = _skyIslandLatestPose;
        if (p.Tick == 0) return "The sky island is not ready yet.";
        string ground = p.AgroundTicks > 0 ? $"AGROUND on {(p.LastBlockOnTerrain ? "the terrain" : "an anchored island")} ({p.Flags})" : "free";
        float windDeg = MathF.Atan2(p.Wind.X, p.Wind.Y) * 180f / MathF.PI;
        return $"Sky island at ({p.CenterOfMass.X:F0}, {p.CenterOfMass.Y:F1}, {p.CenterOfMass.Z:F0}) | speed {p.HorizontalSpeed:F2} m/s (terminal {p.TerminalSpeedMs:F2}) | heading {p.HeadingRad * 180f / MathF.PI:F0} deg | wind {p.Wind.Length():F1} m/s toward {windDeg:F0} deg | sail {p.Sail01:F2} ({p.SailRows} rows, {p.SailAreaM2:F0} m2) | rudder {p.RudderRad * 180f / MathF.PI:F0} deg | anchored {p.Anchored} | mass {p.MassKg:F0} kg (load {p.LoadKg:F0}), Malachor V {p.MalachorKg:F0} kg | float height {p.EquilibriumAltitudeM:F1} m | {ground} | Hero on deck {_heroIslandRide.OnDeck}, at helm {_heroAtHelm}";
    }
}
