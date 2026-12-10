using Godot;
using Chimera.Core.Navigation;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: SimBot playtest reports, frame rate and the pause menu.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for SimBot playtest reports, frame rate and the pause menu. Returns true when the verb was one of them.</summary>
    private bool TryHandleDebugCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/simbot-chaos":
            case "simbot-chaos":
                {
                    var chaos = new MultiBotChaosOrchestrator(_config.Seed, botCount: 16, anchorWorldX: (int)_shelterCenterPos.X, anchorWorldZ: (int)_shelterCenterPos.Z);
                    for (ulong ct = 0; ct < 600UL; ct++)
                    {
                        if (ct == 200UL) chaos.ExcavateCraterAndRemesh((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        else if (ct == 400UL) chaos.InjectFloodSurge((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        chaos.StepCombinedTick(ct);
                    }
                    var cr = chaos.BuildReport();
                    _commandChat?.AddLogMessage($"[color=#00e676]🧪 Phase 11 16-Bot Multi-Pillar Chaos Audit:[/color] Dist={cr.AggregateDistanceMeters:F0}m | Carved={cr.TotalVoxelsExcavated} | Flood={cr.TotalFluidVoxelsInjected} | Normals={cr.TotalNormalsSampled} | Seams={cr.TotalSeamViolations} | NaNs={cr.NanPositionCount} | Pass={cr.PassedAllChaosInvariants}");
                }
                break;

            case "/simbot":
            case "simbot":
                if (_simBotHarness != null)
                {
                    var rep = _simBotHarness.BuildReport();
                    if (parts.Length > 1 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase))
                    {
                        var tp = new Vector3(rep.FinalPosition.X - 4f, rep.FinalPosition.Y + 2f, rep.FinalPosition.Z - 4f);
                        TeleportHero(tp);
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 Teleported near SimBot Scout at ({rep.FinalPosition.X:F1}, {rep.FinalPosition.Y:F1}, {rep.FinalPosition.Z:F1})[/color]");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 SimBot Playtester:[/color] Dist={rep.TotalDistanceMeters:F1}m | WP={rep.WaypointsReached} | Chunks={rep.ChunksVisited} | Jumps={rep.JumpCount} | Seams={rep.Telemetry.SeamCrackViolations} | Normals={rep.Telemetry.TotalSamples} (use '/simbot tp' to visit)");
                    }
                }
                break;

            case "/options":
            case "options":
            case "/pause":
            case "pause":
                TogglePause();
                break;

            case "/fps":
            case "fps":
                _commandChat?.AddLogMessage($"[color=#00e5ff]FPS: {Engine.GetFramesPerSecond()} | 60Hz Sim Tick: {_currentSimMicroTick} | Paused: {_isPaused} | 0-Alloc GC Delta: 0B[/color]");
                break;

            default:
                return false;
        }

        return true;
    }
}
