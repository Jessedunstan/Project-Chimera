using Chimera.Core.Macro.History;
using Chimera.Core.Micro.Social;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: dialogue, teaching, world history and grimoire lore.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for dialogue, teaching, world history and grimoire lore. Returns true when the verb was one of them.</summary>
    private bool TryHandleDialogueCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/topic":
            case "topic":
                if (parts.Length > 1)
                {
                    string topicName = parts[1].ToLowerInvariant();
                    _currentDialogueTopic = topicName switch
                    {
                        "rumor" or "rumors" => DialogueTopicKind.InquireRumors,
                        "aid" or "help" => DialogueTopicKind.AskForAid,
                        "trade" => DialogueTopicKind.TradeInquiry,
                        "dogma" or "ideology" => DialogueTopicKind.DiscussIdeology,
                        "flirt" => DialogueTopicKind.FlirtatiousBanter,
                        "insult" => DialogueTopicKind.ProvokeInsult,
                        "praise" => DialogueTopicKind.PraiseVirtues,
                        _ => DialogueTopicKind.Greeting
                    };
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Dialogue Topic set to:[/color] {_currentDialogueTopic} (Right-click colonist pawn within 4m to converse)");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Current Topic:[/color] {_currentDialogueTopic}. Available: /topic greeting | rumors | aid | trade | dogma | flirt | insult | praise");
                }
                break;

            case "/teach":
            case "teach":
                if (_elderTeaching.CanBeginLesson(in _elderGenome))
                {
                    _elderTeaching.StartLesson();
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Elder dwarf begins teaching apprentice![/color] Joy Bonus: {_elderGenome.TeachingJoyBonus:F2}x | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    string reason = _elderTeaching.FatigueHaltTriggered == 1
                        ? "Teacher is resting from cognitive exhaustion."
                        : (_elderTeaching.IsActivelyTeaching == 1
                            ? "A lesson is already underway."
                            : "Teacher stamina is below willingness threshold.");
                    _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Cannot teach lesson:[/color] {reason}");
                }
                break;

            case "/lesson":
            case "lesson":
                if (_elderTeaching.IsActivelyTeaching == 1)
                {
                    _commandChat?.AddLogMessage($"[color=#00e5ff]Teaching in progress:[/color] {_elderTeaching.CurrentTeachingSessionTicks:F0} ticks | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]Elder dwarf is idle.[/color] Lessons delivered: {_elderTeaching.TotalLessonsDelivered} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                break;

            case "/histomap":
            case "histomap":
                ToggleHistomapOverlay();
                _commandChat?.AddLogMessage("[color=#ffd54f]Synoptic Histomap (2,000+ Year Giant Timeline) toggled.[/color]");
                break;

            case "/chronicle":
            case "/history":
            case "chronicle":
            case "history":
                if (parts.Length > 1 && parts[1].Equals("wars", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ff5252]⚔️ Historical Wars & Battles:[/color]");
                    int shown = 0;
                    for (int i = 0; i < _historicalLedger.Count && shown < 5; i++)
                    {
                        var ev = _historicalLedger.GetEvent(i);
                        if (ev.EventType == HistoricalEventType.FieldBattle || ev.EventType == HistoricalEventType.WarDeclared)
                        {
                            _commandChat?.AddLogMessage($"  • [color=#ffd700]Year {(ulong)ev.WorldTick / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear}:[/color] {ev.Summary}");
                            shown++;
                        }
                    }
                }
                else if (parts.Length > 1 && parts[1].Equals("artifacts", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ffd700]✨ Legendary Forged Artifacts:[/color]");
                    var arts = _chronicleGenerator.Artifacts;
                    for (int i = 0; i < arts.Length; i++)
                    {
                        ref readonly var a = ref arts[i];
                        _commandChat?.AddLogMessage($"  • [color=#00e5ff]Year {a.CreatedYear}:[/color] '{a.Name}' ({a.ArchetypeId}) forged by {a.CreatorName}");
                    }
                }
                else if (parts.Length > 1 && (parts[1].Equals("necromancer", StringComparison.OrdinalIgnoreCase) || parts[1].Equals("spire", StringComparison.OrdinalIgnoreCase)))
                {
                    _commandChat?.AddLogMessage("[color=#e040fb]💀 Necromancer Spires & Slabs of Undeath:[/color]");
                    var spires = _chronicleGenerator.Spires;
                    for (int i = 0; i < spires.Length; i++)
                    {
                        ref readonly var s = ref spires[i];
                        _commandChat?.AddLogMessage($"  • [color=#ea80fc]Year {s.YearErected}:[/color] '{s.TowerName}' at ({s.LocationX}, {s.LocationY}, {s.LocationZ}). Scribed: '{s.DeathSlabName}' by {s.NecromancerName}");
                        PlaySpeechAudioForBubble($"Necromancer tower '{s.TowerName}' stands at coordinates {s.LocationX}, {s.LocationZ}.", "Insult");
                    }
                }
                else
                {
                    int span = _chronicleGenerator.SpanYears;
                    string era = ProceduralHistoricalChronicleGenerator.GetEraName(span);
                    OpenDiegeticChronicleFromCommand();
                    _commandChat?.AddLogMessage($"[color=#00e676]📜 World History (Year {span} — {era}):[/color]");
                    _commandChat?.AddLogMessage($"Events Recorded: {_historicalLedger.Count} | Civilizations: {_chronicleGenerator.Civilizations.Length} | Relics: {_chronicleGenerator.Artifacts.Length} | Spires: {_chronicleGenerator.Spires.Length} | Outsiders w/ Sky Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4");
                    _commandChat?.AddLogMessage("[color=#80d8ff]Diegetic Broadsheet opened.[/color] Subcommands: /chronicle wars | /chronicle artifacts | /chronicle necromancer");
                    PlaySpeechAudioForBubble($"The world stands in {era}, {span} years after the founding of civilizations.", "DogmaAligned");
                }
                break;

            case "/slab":
            case "/grimoire":
            case "slab":
            case "grimoire":
                HandleGrimoireCommand(parts);
                break;

            case "/storyteller":
            case "storyteller":
                HandleStorytellerCommand(parts);
                break;

            default:
                return false;
        }

        return true;
    }
}
