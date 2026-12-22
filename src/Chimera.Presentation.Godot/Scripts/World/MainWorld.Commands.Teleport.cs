using Godot;
using Chimera.Core.WorldGen.CavernBiomes;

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
                        if (targetName is "sky" or "atmosfar" or "malachor" or "leviathan" or "46")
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
                        if (target is "sky" or "atmosfar" or "malachor" or "leviathan" or "46")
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
}
