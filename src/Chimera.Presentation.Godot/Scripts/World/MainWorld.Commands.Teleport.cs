using Godot;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Physics;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Camera;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: teleport, cavern biome travel and test scenarios.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for teleport, cavern biome travel and test scenarios. Returns true when the verb was one of them.</summary>
    private bool TryHandleTeleportCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/cavern":
            case "/cavern-biome":
                if (_cavernBiomeTensor != null)
                {
                    if (parts.Length >= 3 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase) && _voxelWorld != null)
                    {
                        int targetBiome = parts[2].ToLowerInvariant() switch
                        {
                            "silt" or "upper" or "0" => 0,
                            "fungi" or "fungal" or "grotto" or "1" => 1,
                            "geode" or "crystal" or "crystalline" or "2" => 2,
                            "magma" or "hydrothermal" or "lava" or "3" => 3,
                            _ => -1
                        };

                        if (targetBiome < 0)
                        {
                            _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /cavern tp <silt|fungi|geode|magma>");
                            break;
                        }

                        int ox = (int)MathF.Floor(_heroKinematicBody.Position.X);
                        int oz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(_shelterCenterPos.Y);

                        var anchor = _cavernBiomeTensor.FindSafeExpeditionAnchor(_voxelWorld, ox, oz, surfY, targetBiome, searchRadius: 24);
                        if (anchor.RequiresPocketCarve)
                        {
                            CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(_voxelWorld, in anchor);
                            _needsRemesh = true;
                        }

                        TeleportHero(new Vector3(anchor.X + 0.5f, anchor.Y + 0.1f, anchor.Z + 0.5f));
                        var bs = anchor.BiomeSample;
                        string pocketTag = anchor.RequiresPocketCarve ? "Karst Pocket Carved" : "Natural Cavern Pocket";
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 /cavern tp {parts[2]}:[/color] Teleported to ({anchor.X}, {anchor.Y}, {anchor.Z}) [{pocketTag}] | {bs.Weights.DominantBiomeName} (Affinity {anchor.BiomeAffinity:P0}) | Temp: {bs.AmbientTemperatureK - 273.15f:F1}°C | Reverb: {bs.AcousticReverbScale:F2}x");
                    }
                    else
                    {
                        var b = _currentCavernBiomeBlend;
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 Gaussian Cavern Tensor:[/color] {b.Weights.DominantBiomeName} [Silt:{b.Weights.UpperSilt:P0} Fungi:{b.Weights.AbyssalFungi:P0} Geode:{b.Weights.CrystallineGeode:P0} Magma:{b.Weights.HydrothermalMagma:P0}] | Temp: {b.AmbientTemperatureK - 273.15f:F1}°C | Tip: /cavern tp <silt|fungi|geode|magma>");
                    }
                }
                break;

            case "/teleport":
            case "teleport":
            case "/goto":
            case "goto":
            case "/tp":
            case "tp":
                if (IsRadialHollowEarthActive)
                {
                    HandleRadialHollowEarthTeleportCommand(parts);
                    break;
                }
                if (parts.Length >= 4 && float.TryParse(parts[1], out float tx) && float.TryParse(parts[2], out float ty) && float.TryParse(parts[3], out float tz))
                {
                    TeleportHero(new Vector3(tx, ty, tz));
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to ({tx:F1}, {ty:F1}, {tz:F1})[/color]");
                    TriggerAlertBanner($"★ Teleported to ({tx:F0}, {ty:F0}, {tz:F0})", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                }
                else if (parts.Length > 1)
                {
                    string targetName = parts[1].ToLowerInvariant();
                    var spawn = ResolveTestScenarioSpawn(targetName);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        _activeFluidVfxSiteId = targetName is "fluid_vfx" or "fluid" or "vfx" or "flux" ? "fluid_vfx" : string.Empty;
                        if (targetName is "sky" or "spires" or "leviathan" or "46")
                        {
                            EnsureSkyIslandActiveForSkyScenario();
                        }
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to {targetName.ToUpperInvariant()} at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})[/color]");
                        TriggerAlertBanner($"★ Teleported to {targetName.ToUpperInvariant()}", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown destination '{targetName}'. Usage: /teleport <x y z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                    }
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage: /teleport <x> <y> <z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                }
                break;

            case "/fluvial":
            case "fluvial":
                _commandChat?.AddLogMessage("[color=#00e676]🌊 Fluvial Hydrology:[/color] Navigating to authentic procedural river gorge waypoint (Seed 1337).");
                TeleportHero(ResolveTestScenarioSpawn("fluvial") ?? _shelterCenterPos);
                break;

            case "/geyser":
            case "geyser":
                _commandChat?.AddLogMessage("[color=#ff7043]♨️ Geothermal Geyser:[/color] Navigating to subterranean geothermal steam vent & eruption chamber.");
                TeleportHero(ResolveTestScenarioSpawn("geyser") ?? _shelterCenterPos);
                break;

            case "/test":
            case "test":
            case "/scenario":
            case "scenario":
                if (parts.Length > 1)
                {
                    string target = parts[1].ToLowerInvariant();
                    if (target is "follow_bot" or "follow-bot" or "followbot" or "follow_simbot")
                    {
                        bool nextState = parts.Length > 2
                            ? !parts[2].Equals("off", StringComparison.OrdinalIgnoreCase) && !parts[2].Equals("false", StringComparison.OrdinalIgnoreCase)
                            : !_thirdPersonSimBotFollow;
                        if (!nextState) _observedSimBotIndex = -1;
                        SetThirdPersonSimBotFollow(nextState);
                        ReportSimBotObserverChatStatus(nextState);
                        break;
                    }
                    if (target is "bots" or "simbots" or "bot")
                    {
                        if (_simBotSquadHarnesses.Count == 0)
                        {
                            SpawnLiveSimBotSquad(5);
                        }
                        var viewPos = _shelterCenterPos + new Vector3(12f, 6f, 12f);
                        TeleportHero(viewPos);
                        TriggerAlertBanner($"🤖 Live SimBot Squad Active ({_simBotSquadHarnesses.Count + 1} Bots on TEST SEED)", 4.0f, new Color(0.18f, 0.92f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]🤖 /test bots:[/color] {_simBotSquadHarnesses.Count + 1} autonomous SimBots patrolling TEST SEED {_config.SeedString} via 60Hz AabbVoxelCollider.Step (0-Byte GC).");
                        break;
                    }
                    var spawn = ResolveTestScenarioSpawn(target);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        _activeFluidVfxSiteId = target is "fluid_vfx" or "fluid" or "vfx" or "flux" ? "fluid_vfx" : string.Empty;
                        if (target is "sky" or "spires" or "leviathan" or "46")
                        {
                            EnsureSkyIslandActiveForSkyScenario();
                        }
                        if (target is "smooth" or "dualcontour" or "dc" or "mesher" or "44")
                        {
                            SwitchToMesher(true);
                        }
                        TriggerAlertBanner($"★ Teleported to {target.ToUpperInvariant()} ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})", 4.0f, new Color(0.18f, 0.85f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Proving Ground:[/color] Teleported to [b]{target}[/b] at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0}).");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown test scenario '{target}'.[/color] Opening Visual Scenario Navigator [F4]...");
                        _scenarioNavigator?.Open();
                    }
                }
                else
                {
                    _scenarioNavigator?.Open();
                    _commandChat?.AddLogMessage("[color=#00e5ff]★ Opening Visual Scenario Navigator [F4]... Click any card to teleport directly![/color]");
                }
                break;

            default:
                return false;
        }

        return true;
    }

    private void HandleRadialHollowEarthTeleportCommand(string[] parts)
    {
        if (parts.Length >= 4 &&
            float.TryParse(parts[1], out float tx) &&
            float.TryParse(parts[2], out float ty) &&
            float.TryParse(parts[3], out float tz))
        {
            TeleportRadialHollowEarthToPosition(new SVector3(tx, ty, tz));
            _commandChat?.AddLogMessage($"[color=#00e676]★ Hollow Earth Teleported to ({tx:F1}, {ty:F1}, {tz:F1})[/color]");
            TriggerAlertBanner($"★ Hollow Earth ({tx:F0}, {ty:F0}, {tz:F0})", 3.0f, new Color(0.28f, 0.90f, 1.0f));
            return;
        }

        if (parts.Length <= 1)
        {
            _commandChat?.AddLogMessage("[color=#ffeb3b]Usage: /teleport <x> <y> <z> OR /teleport <floor|wall|ceiling|mesa|volcanic|amethyst|jungle|redwood|alpine|planetoid 0..17>[/color]");
            return;
        }

        string targetName = parts[1].ToLowerInvariant();
        if (targetName is "planetoid" or "planet" ||
            (targetName.StartsWith("planetoid", StringComparison.Ordinal) && targetName.Length > "planetoid".Length))
        {
            int pIdx = 0;
            bool hasIdx = false;
            if (parts.Length >= 3 && int.TryParse(parts[2], out int argIdx))
            {
                pIdx = argIdx;
                hasIdx = true;
            }
            else if (targetName.Length > "planetoid".Length && int.TryParse(targetName["planetoid".Length..], out int suffixIdx))
            {
                pIdx = suffixIdx;
                hasIdx = true;
            }
            else if (targetName is "planetoid" or "planet")
            {
                hasIdx = true;
            }

            if (hasIdx)
            {
                int maxIdx = Math.Max(0, _radialPlanetoidField.Count - 1);
                int clamped = Math.Clamp(pIdx, 0, maxIdx);
                TeleportRadialHollowEarthToPlanetoid(clamped);
                SVector3 pPos = _radialHollowSnapshot.PlayerBody.Position;
                _commandChat?.AddLogMessage($"[color=#69f0ae]🪐 Teleported to Planetoid #{clamped} at ({pPos.X:F0}, {pPos.Y:F0}, {pPos.Z:F0})[/color]");
                TriggerAlertBanner($"★ Planetoid #{clamped}", 3.0f, new Color(0.41f, 0.94f, 0.68f));
                return;
            }
        }

        SVector3? targetDir = targetName switch
        {
            "floor" => -SVector3.UnitY,
            "wall" => SVector3.UnitX,
            "ceiling" => SVector3.UnitY,
            "mesa" or "sunlit_mesa" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.SunlitMesa),
            "volcanic" or "basalt" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.VolcanicBasalt),
            "amethyst" or "crystal" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.AmethystCrystalGrove),
            "jungle" or "emerald" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.EmeraldJungle),
            "redwood" or "highlands" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.RedwoodHighlands),
            "alpine" or "peaks" => FindSunlitBiomeDirection(in _radialHollowConfig, HollowBiomeKind.AlpinePeaks),
            _ => null
        };

        if (targetDir.HasValue)
        {
            TeleportRadialHollowEarthToDirection(targetDir.Value);
            SVector3 pos = _radialHollowSnapshot.PlayerBody.Position;
            _commandChat?.AddLogMessage($"[color=#00e676]★ Hollow Earth Teleported to {targetName.ToUpperInvariant()} at ({pos.X:F0}, {pos.Y:F0}, {pos.Z:F0})[/color]");
            TriggerAlertBanner($"★ Hollow Earth: {targetName.ToUpperInvariant()}", 3.0f, new Color(0.28f, 0.90f, 1.0f));
        }
        else
        {
            _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown Hollow Earth target '{targetName}'. Usage: /teleport <x> <y> <z> OR /teleport <floor|wall|ceiling|mesa|volcanic|amethyst|jungle|redwood|alpine|planetoid 0..17>[/color]");
        }
    }

    public void TeleportRadialHollowEarthToDirection(SVector3 targetDir)
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized) InitRadialHollowEarth();
        SVector3 spawnPos = ComputeRadialShellSpawnPosition(in _radialHollowConfig, targetDir);
        TeleportRadialHollowEarthBody(new RadialBodyState(spawnPos, _radialHollowConfig.SphereCenter, gravitySign: 1.0f)
        {
            Velocity = SVector3.Zero,
            Flags = RadialCollisionFlags.Grounded
        });
    }

    public void TeleportRadialHollowEarthToPosition(SVector3 targetPos)
    {
        TeleportRadialHollowEarthBody(new RadialBodyState(targetPos, _radialHollowConfig.SphereCenter, gravitySign: 1.0f)
        {
            Velocity = SVector3.Zero
        });
    }

    public void TeleportRadialHollowEarthToPlanetoid(int planetoidIndex)
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized) InitRadialHollowEarth();
        int clamped = Math.Clamp(planetoidIndex, 0, Math.Max(0, _radialPlanetoidField.Count - 1));
        lock (_radialInputLock) { _radialPendingHemisphereSpawn = null; _radialPendingPlanetoidIndex = -1; }
        RadialHollowSnapshotState snap;
        lock (_radialHollowLock)
        {
            if (_radialHollowLoop == null) return;
            _radialPlanetoidField.ComputePlanetoidSpawnPoint(_radialHollowLoop.World, clamped, SVector3.Zero, out _, out _, out RadialBodyState pBody);
            FinalizeRadialTeleportUnsafe(in pBody, out snap);
        }
        SyncRadialPresentationAfterTeleport(in snap);
    }

    private void TeleportRadialHollowEarthBody(RadialBodyState body)
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized) InitRadialHollowEarth();
        lock (_radialInputLock) { _radialPendingHemisphereSpawn = null; _radialPendingPlanetoidIndex = -1; }
        RadialHollowSnapshotState snap;
        lock (_radialHollowLock)
        {
            if (_radialHollowLoop == null) return;
            FinalizeRadialTeleportUnsafe(in body, out snap);
        }
        SyncRadialPresentationAfterTeleport(in snap);
    }

    private void FinalizeRadialTeleportUnsafe(in RadialBodyState body, out RadialHollowSnapshotState snap)
    {
        _radialHollowLoop!.SetPlayerBody(in body);
        _radialStreamRingComplete = false;
        _radialLastStreamRadius = -1;
        _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
        FindNearestPlanetoidRetentionBounds(body.Position, out SVector3 pCenter, out float pKeepR);
        PruneFarRadialChunksUnsafe(body.Position, pCenter, pKeepR, maxPrune: 128);
        CarveImmediateTeleportBubbleUnsafe(body.Position, maxCarves: RadialTeleportImmediateCarves);
        StreamRadialChunksAroundUnsafe(body.Position, RadialTeleportStreamChunkRadius, maxCarves: RadialMaxStreamCarvesPerTick);
        _radialHollowMeshDirty = true;
        EnsureRadialInitialMeshesUnsafe(maxChunks: RadialTeleportMaxRemeshChunks);
        _grassAndDetailDirty = true;
        _radialGrassDirty0 = true;
        _radialGrassDirty1 = true;
        _radialGrassDirty2 = true;
        _radialUnderstoryDirty = true;
        _radialCarveGrassPending = false;
        _radialCarvedSinceGrassDirty = 0;
        _lastRadialMutationPos = body.Position;
        System.Threading.Interlocked.Increment(ref _radialVoxelMutationEpoch);
        CopyRadialSnapshotUnsafe(_radialHollowSnapshot.LastTick);
        snap = _radialHollowSnapshot;
    }

    private void SyncRadialPresentationAfterTeleport(in RadialHollowSnapshotState snap)
    {
        EnsureRadialHollowVisualNodes();
        if (_radialHollowConfig.InnerRadius >= 1500.0f && !_autoCaptureRadialBiomeProof && _radialInitialTreesBuilt)
        {
            // Trigger non-blocking ThreadPool flora recenter + budgeted cluster upload on next frame
            // rather than stalling the main thread or racing with an in-flight background flora build.
            SVector3 offset = snap.PlayerBody.Position - _radialHollowConfig.SphereCenter;
            float lenSq = offset.LengthSquared();
            SVector3 dir = lenSq > 1e-8f ? offset / MathF.Sqrt(lenSq) : -SVector3.UnitY;
            _radialFloraActiveDir = -dir;
            _radialFloraLastRecenterMs = 0UL;
            _radialFloraCullDirty = true;
            _grassAndDetailDirty = true;
            _radialGrassDirty0 = true;
            _radialGrassDirty1 = true;
            _radialGrassDirty2 = true;
            _radialUnderstoryDirty = true;
        }
        else if (!_radialFloraAsyncInFlight)
        {
            if (_radialHollowLoop != null && _radialFloraField != null)
            {
                _radialFloraField.RecenterHollowTreesAround(
                    in _radialHollowConfig,
                    in _radialPlanetoidField,
                    _radialHollowLoop.DragonSun,
                    snap.PlayerBody.Position - _radialHollowConfig.SphereCenter,
                    minArcMoveMeters: 0.0f,
                    microTickIndex: snap.LastTick);
            }
            EnsureRadialTreesInitializedUnsafe(forceRebuild: true);
        }
        UpdateRadialFloraFx(snap.PlayerBody.Position);
        _cameraController?.SetRadialFrameActive(true);
        _cameraController?.ApplyAuthoritativeRadialBody(in snap.PlayerBody, snap.LastTick);
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: snap.PlayerBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = snap.PlayerBody.Velocity,
            Flags = snap.PlayerBody.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None
        };
    }
}
