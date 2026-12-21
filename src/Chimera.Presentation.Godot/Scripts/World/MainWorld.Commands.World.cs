using Godot;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.WorldGen.CavernBiomes;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: weather, chasms, detonation, tornadoes and the plank deck.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for weather, chasms, detonation, tornadoes and the plank deck. Returns true when the verb was one of them.</summary>
    private bool TryHandleWorldCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/chasm":
            case "/karst":
                if (_voxelWorld != null)
                {
                    int cx = (int)MathF.Floor(_shelterCenterPos.X) + 18;
                    int cz = (int)MathF.Floor(_shelterCenterPos.Z) - 24;
                    int rimY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(cx, cz) : (int)MathF.Floor(_shelterCenterPos.Y);
                    int floorY = rimY - 28;
                    var chasm = new KarstChasmDescriptor(cx, cz, rimY, floorY, radiusMeters: 6.0f, roughness: 0.30f, seed: _config.Seed);

                    int carved = 0;
                    for (int y = floorY; y <= rimY + 2; y++)
                    {
                        for (int dz = -11; dz <= 11; dz++)
                        {
                            for (int dx = -11; dx <= 11; dx++)
                            {
                                var sample = KarstChasmErosionEngine.SamplePoint(in chasm, cx + dx, y, cz + dz);
                                if (sample.IsVoid)
                                {
                                    _voxelWorld.SetVoxel(cx + dx, y, cz + dz, Chimera.Core.Voxels.Voxel.Air);
                                    carved++;
                                }
                            }
                        }
                    }

                    // Ensure solid cavern landing floor at chasm bottom
                    for (int dz = -6; dz <= 6; dz++)
                        for (int dx = -6; dx <= 6; dx++)
                            if (dx * dx + dz * dz <= 36)
                                _voxelWorld.SetVoxel(cx + dx, floorY - 1, cz + dz, new Chimera.Core.Voxels.Voxel(MaterialId.RockLimestone, 293));

                    _needsRemesh = true;
                    float overlookX = cx + 10.5f;
                    float overlookZ = cz + 0.5f;
                    float overlookY = rimY + 1.5f;
                    if (_stratigraphy != null)
                    {
                        // A sea or lake column moves to the nearest dry standable column (the start position rule).
                        var overlook = Chimera.Core.Voxels.SpawnPointResolver.ResolveDrySurfaceArrival(_stratigraphy, overlookX, overlookZ, 0.5f);
                        (overlookX, overlookY, overlookZ) = (overlook.X, overlook.Y, overlook.Z);
                    }
                    TeleportHero(new Vector3(overlookX, overlookY, overlookZ));
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🕳️ /chasm (Phase 14.2 Karst Sinkhole):[/color] Eroded natural tortuous shaft at ({cx}, {floorY}..{rimY}, {cz}) — {carved:N0} void voxels carved with rim flare & scree ledge.");
                }
                break;

            case "/weather":
            case "weather":
                if (_weatherEngine != null)
                {
                    ref var w = ref _weatherEngine.GetCell(8, 8);
                    w.Precipitation = w.Precipitation == DfPrecipitationType.None ? DfPrecipitationType.Rain : DfPrecipitationType.None;
                    _commandChat?.AddLogMessage($"[System] Precipitation toggled to: {w.Precipitation}");
                }
                break;

            case "/detonate":
            case "detonate":
            case "/blast":
                {
                    var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
                    _pendingBlastShockwaves.Enqueue((blastCenter, 8500.0f, 2.2f));
                    _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
                    _lastMiningFeedback = $"DETONATE BLAST QUEUED! (Total broken: {_detonateEngine.BrokenJointCount}) | 12.5cm Voxels carved: {_detonateEngine.TotalMicroVoxelsCarved}";
                    _commandChat?.AddLogMessage($"[color=#ff7043]💥 Detonate x Teardown Blast:[/color] Shockwave dispatched to simulation worker at {blastCenter}.");
                    TriggerAlertBanner($"💥 DETONATE! Shockwave dispatched | {_detonateEngine.TotalMicroVoxelsCarved} micro-voxels carved", 3.0f, new Color(1.0f, 0.55f, 0.2f));
                    GD.Print($"[Chimera.Detonate] Blast queued for sim thread at {blastCenter}.");
                }
                break;

            case "/barn":
            case "barn":
            case "/resetbarn":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int bx = (int)MathF.Floor(hp.X) + 7;
                    int bz = (int)MathF.Floor(hp.Z);
                    int by = _stratigraphy.GetSurfaceElevation(bx, bz) + 1;
                    _showcaseBarnOrigin = new System.Numerics.Vector3(bx, by, bz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(by);
                    _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, weatherMoisture);
                    _plankDeckOrigin = new System.Numerics.Vector3(bx + 8, _stratigraphy.GetSurfaceElevation(bx + 8, bz) + 1, bz);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Showcase Barn + Commander Plank Deck respawned at ({bx}, {by}, {bz})! Run /detonate or /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🏚️ Showcase Barn + 1x4x40 Plank Deck:[/color] Respawned at ({bx}, {by}, {bz}). Use [color=#ffab91]/detonate[/color] or [color=#80deea]/tornado[/color].");
                    GD.Print($"[Chimera.Detonate] Respawned Showcase Barn + Plank Deck at {_showcaseBarnOrigin}.");
                }
                break;

            case "/tornado":
            case "tornado":
            case "/vortex":
                if (_detonateEngine.IsTornadoActive)
                {
                    _detonateEngine.StopTornado();
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ Rankine Vortex Tornado stopped.[/color] Intact planks lifted: {_detonateEngine.IntactPlanksDetachedCount} | Center-flex splits: {_detonateEngine.CenterFlexSplitCount}.");
                    TriggerAlertBanner("🌪️ Tornado Dissipated", 2.5f, new Color(0.6f, 0.85f, 0.95f));
                }
                else
                {
                    // Start 6m east of the Commander Plank Deck and sweep straight across the deck & Showcase Barn!
                    var startPos = _plankDeckOrigin + new System.Numerics.Vector3(6.0f, 0.0f, -0.8f);
                    var sweepVel = new System.Numerics.Vector3(-1.45f, 0.0f, 0.10f);
                    _detonateEngine.StartTornado(startPos, sweepVel, coreRadiusM: 4.0f, peakWindSpeedMs: 82.0f, updraftSpeedMs: 42.0f, durationSeconds: 18.0f);
                    _lastMiningFeedback = "TORNADO VORTEX ACTIVE! Watch nailed 1x4x40 planks rip free intact vs damp/bolted planks snap at mid-span!";
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ EF4 Rankine Vortex Tornado spawned![/color] Sweeping across Commander Plank Deck & Showcase Barn (run [color=#80deea]/tornado[/color] again to stop, or [color=#ffd54f]/deck[/color] to reset).");
                    TriggerAlertBanner("🌪️ TORNADO VORTEX INBOUND! Watch Plank Flex & Nail Rip-Out", 3.5f, new Color(0.55f, 0.88f, 1.0f));
                    GD.Print($"[Chimera.Detonate] Rankine Tornado started at {startPos} sweeping across {_plankDeckOrigin} -> {_showcaseBarnOrigin}.");
                }
                break;

            case "/deck":
            case "deck":
            case "/plankdeck":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int dx = (int)MathF.Floor(hp.X) + 6;
                    int dz = (int)MathF.Floor(hp.Z);
                    int dy = _stratigraphy.GetSurfaceElevation(dx, dz) + 1;
                    _plankDeckOrigin = new System.Numerics.Vector3(dx, dy, dz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.StopTornado();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(dy);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Commander Plank Deck (10x isotropic 4x1x40 planks: Oak/Pine/Redwood/TowerCap, live moisture) spawned at ({dx}, {dy}, {dz})! Run /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🪵 Commander Plank Deck (4x1x40 = 160 isotropic 12.5cm voxels):[/color] Spawned 10 planks across all 4 woods (Oak, Pine, Redwood, Tower-Cap) with live world/weather moisture at ({dx}, {dy}, {dz}). Run [color=#80deea]/tornado[/color]!");
                    GD.Print($"[Chimera.Detonate] Spawned Commander Plank Deck at {_plankDeckOrigin}.");
                }
                break;

            case "/sheath":
            case "sheath":
                HandleSheathCommand(parts);
                break;

            default:
                return false;
        }

        return true;
    }
}
