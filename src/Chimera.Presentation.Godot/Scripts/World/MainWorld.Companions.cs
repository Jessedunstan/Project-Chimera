using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Director;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Presentation;
using Chimera.Core.Micro.Thoughts;
using Chimera.Narrative;
using Chimera.Voice;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The 7 pledged companions: the builders of the crew as people (<see cref="PledgedCompanionRoster"/>). Builder slot i
/// is companion i. The simulation worker steps the roster and the places of the finished buildings; the main thread
/// reads a published copy. Chat: /companions, /pledge &lt;name&gt;; a sentence such as "will you follow me, Kadol" asks too.
/// </summary>
public partial class MainWorld
{
    private const float CompanionLabelHeight = 2.3f;      // UI offset above the rig feet
    private const int AllCompanions = -1;                 // event queue index: each companion sees it
    private const int CompanionsNearAltarOrHero = -2;     // event queue index: within the altar reach of the altar or the Hero

    private PledgedCompanionRoster? _companionRoster;                        // simulation worker steps it; names are read-only
    private readonly CompanionSettlementPlaces _companionPlaces = new();     // simulation worker
    private bool _companionColonistWasAlive = true;                          // simulation worker: death watch of colonist slot 4
    private Label3D[]? _companionLabels;                                     // main thread: name and oath above each builder rig
    private readonly (CompanionOathState Oath, CompanionActivity Activity)[] _companionLabelState = new (CompanionOathState, CompanionActivity)[PledgedCompanionRoster.MaxCompanions]; // main thread: text cache
    private readonly CompanionActivity[] _companionLastActivity = new CompanionActivity[PledgedCompanionRoster.MaxCompanions]; // simulation worker
    private bool _companionHeroWasDead;                                      // simulation worker
    /// <summary>The crew seam SetBuilderEnabled. StepCompanions binds it to the crew.</summary>
    private Action<int, bool>? _companionBuilderGate;
    private readonly PublishedValue<CompanionStatus>[] _companionStatus = CreateCompanionStatusSlots();
    private readonly ConcurrentQueue<int> _pendingPledgeRequests = new();           // main thread -> worker: roster index
    private readonly ConcurrentQueue<(int Index, CompanionEvent Event)> _pendingCompanionEvents = new(); // any thread -> worker; index -1 = all
    private readonly CommanderChoreBarnEngine _choreBarnEngine = new();
    private readonly object _choreBarnLock = new();

    private static PublishedValue<CompanionStatus>[] CreateCompanionStatusSlots()
    {
        var slots = new PublishedValue<CompanionStatus>[PledgedCompanionRoster.MaxCompanions];
        for (int i = 0; i < slots.Length; i++) slots[i] = new PublishedValue<CompanionStatus>();
        return slots;
    }

    /// <summary>_Ready: makes the roster from the seed. The talking colonist keeps their own name.</summary>
    private void SetupCompanions()
    {
        string colonist = ColonistName;
        var names = VoiceParser.Index.PersonNames.Where(n => !string.Equals(n, colonist, StringComparison.OrdinalIgnoreCase)).ToArray();
        var settings = PledgedCompanionSettings.FromBank(_commandLineSliderBank);
        _companionRoster = new PledgedCompanionRoster(_config.Seed, names, in settings);
        GD.Print($"[MainWorld] Companions: {_companionRoster.Count} ({settings.PledgedAtStart} pledged at start): {string.Join(", ", Enumerable.Range(0, _companionRoster.Count).Select(_companionRoster.GetName))}");
    }

    /// <summary>Any thread: a real game event that all companions see (for example a faith blessing).</summary>
    private void NotifyCompanions(CompanionEvent e) => _pendingCompanionEvents.Enqueue((AllCompanions, e));

    /// <summary>
    /// Any thread: a faith blessing. Only a Serenity blessing reaches companions (Mending heals only the Hero and the
    /// colonist), and only those within the altar reach (slider FaithAltarReach) of the altar or the Hero.
    /// The roster has no faith value, so the faith of a companion is not checked.
    /// </summary>
    private void NotifyCompanionsOfBlessing(FaithBlessingKind kind)
    {
        if (kind == FaithBlessingKind.Serenity) _pendingCompanionEvents.Enqueue((CompanionsNearAltarOrHero, CompanionEvent.Blessed));
    }

    /// <summary>
    /// Any thread: a social interaction of the Hero, as the slot-4 colonist path raises it (MainWorld.Colonists.cs).
    /// Only the kinds that have a companion event count.
    /// </summary>
    private void NotifyCompanionsOfSocialTalk(SocialInteractionType type)
    {
        CompanionEvent? e = type switch
        {
            SocialInteractionType.Chitchat => CompanionEvent.Chitchat,
            SocialInteractionType.DeepTalk => CompanionEvent.DeepTalk,
            SocialInteractionType.KindWords => CompanionEvent.KindWords,
            SocialInteractionType.Slight => CompanionEvent.Slighted,
            SocialInteractionType.Insult => CompanionEvent.Insulted,
            SocialInteractionType.SocialFightTriggered => CompanionEvent.SocialFight,
            _ => null
        };
        if (e.HasValue) NotifyCompanions(e.Value);
    }

    /// <summary>
    /// Main thread: a sentence to a companion by name ("Kadol, how are you?") is talk: a Chitchat event for that
    /// companion, and an answer from their published state. The Voice feature has no tone classes, so kind words
    /// and insults are not told apart. Returns false when the sentence names no companion or has another verb.
    /// </summary>
    private bool TryHandleCompanionTalk(string sentence, in VoiceDirective d)
    {
        var roster = _companionRoster;
        if (roster == null || d.Verb is not (VoiceVerbClass.Unknown or VoiceVerbClass.Tell or VoiceVerbClass.Status)) return false;
        int index = roster.FindNameIn(sentence);
        if (index < 0 || !_companionStatus[index].TryRead(out var s)) return false;
        if (PledgedCompanionRoster.AsksToFollow(sentence))
        {
            ExecuteVoicePledge(sentence, in d); // "Kadol, will you follow me": the oath question
            return true;
        }
        _pendingCompanionEvents.Enqueue((index, CompanionEvent.Chitchat));
        string answer = s.Activity switch
        {
            CompanionActivity.Resting => "Let me sleep. We talk tomorrow.",
            CompanionActivity.WalkingToRest => "I am tired. I go to my bed.",
            CompanionActivity.WalkingToMeal => "I am hungry. I go to eat.",
            CompanionActivity.WalkingToWork => "I go back to work.",
            CompanionActivity.WalkingToForage => "I am hungry. I go to pick a Plump Helmet.",
            CompanionActivity.Idle when s.Oath == CompanionOathState.OathBroken => "I swore once. You broke that, not me.",
            CompanionActivity.Idle => "I do not work for you. Not yet.",
            _ => s.Opinion >= s.PledgeThreshold ? "Good to see you. The work goes well." : "I work. That is all."
        };
        GD.Print($"[MainWorld] Companions: talk -> {s.Name} ({s.Oath}, {s.Activity}, opinion {s.Opinion:F1}): \"{answer}\"");
        _commandChat?.AddLogMessage($"[color=#ffcc80]💬 {ChatMarkup.EscapeBbcode(s.Name)}:[/color] \"{answer}\" [color=#b0bec5]({s.Oath}, opinion {s.Opinion:F0})[/color]");
        return true;
    }

    /// <summary>Simulation worker: new finished buildings, queued events and oath requests, then one roster tick.</summary>
    private void StepCompanions(ulong microTick)
    {
        lock (_choreBarnLock)
        {
            _choreBarnEngine.Step(SimulationConstants.FixedMicroDeltaTime);
        }
        var roster = _companionRoster;
        if (roster == null || !_builderCrewReady) return; // the stockpile (ground place) is known when the crew is mustered

        if (_companionPlaces.TrackFinishedSites(_constructionLedger) > 0)
        {
            string line = $"Companions: a building is finished; the settlement has {_companionPlaces.Count} places in {_companionPlaces.BuildingCount} buildings.";
            GD.Print($"[MainWorld] {line}");
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🏠 {line}[/color]");
        }

        long tick = (long)microTick;
        WatchCompanionWitnessedEvents(tick);
        while (_pendingCompanionEvents.TryDequeue(out var pending))
        {
            if (pending.Index == AllCompanions) roster.RecordEventForAll(pending.Event, tick);
            else if (pending.Index == CompanionsNearAltarOrHero) roster.RecordEventWithin(pending.Event, tick, _faithAltarPlaced ? _faithAltarCenter : _heroKinematicBody.Position, _heroKinematicBody.Position, _faithSettings.AltarReachMeters);
            else roster.RecordEvent(pending.Index, pending.Event, tick);
        }
        while (_pendingPledgeRequests.TryDequeue(out int index))
        {
            var answer = roster.AskForOath(index, tick);
            string name = roster.GetName(index);
            string text = PledgedCompanionRoster.ComposeAnswerLine(in answer);
            GD.Print($"[MainWorld] Companions: /pledge {name} -> {answer.Kind} (opinion {answer.Opinion:F1}, threshold {answer.Threshold:F1}, strongest memory {answer.StrongestMemory} {answer.StrongestMemoryOpinion:+0.0;-0.0}): \"{text}\"");
            _commandChat?.AddLogMessage($"[color=#ffcc80]💬 {ChatMarkup.EscapeBbcode(name)}:[/color] \"{ChatMarkup.EscapeBbcode(text)}\" [color=#b0bec5]({roster.GetOath(index)})[/color]");
        }

        var crew = _builderCrew!;
        for (int b = 0; b < crew.BuilderCount; b++)
        {
            int c = roster.BuilderToCompanion(b);
            if (c >= 0) roster.SyncCrewBuilder(c, crew.GetPosition(b), crew.GetCarriedUnits(b));
        }
        roster.Step(microTick, _companionPlaces, _constructionStockpile.Position, _voxelWorld, _constructionStockpile, _constructionLedger, _cavernFloraEngine);
        _companionBuilderGate ??= crew.SetBuilderEnabled;
        roster.SyncBuilderGate(crew.BuilderCount, _companionBuilderGate, sendAll: microTick % 60 == 0); // each second: a new crew gets the gate too
        HoldPossessedHost(roster, crew); // a spirit in a companion walks it (MainWorld.Afterlife.cs)
        ServiceCompanionsProof(roster);
        for (int i = 0; i < roster.Count; i++)
        {
            var activity = roster.GetActivity(i);
            if (activity == CompanionActivity.Hungry && _companionLastActivity[i] != CompanionActivity.Hungry)
            {
                string line = $"{roster.GetName(i)} is starving: the stockpile has no spare {PledgedCompanionRoster.FoodMaterial} and no mature crop is within {PledgedCompanionRoster.ForageRangeMeters:F0} m. They stop work until food comes (plant Plump Helmets on silt, or /stockpile add {PledgedCompanionRoster.FoodMaterial} 5).";
                GD.Print($"[MainWorld] Companions: {line}");
                _commandChat?.AddLogMessage($"[color=#ffb74d]🍄 {ChatMarkup.EscapeBbcode(line)}[/color]");
            }
            _companionLastActivity[i] = activity;
        }

        for (int i = 0; i < roster.Count; i++) _companionStatus[i].Publish(roster.GetStatus(i, _companionPlaces));
    }

    /// <summary>
    /// Simulation worker: deaths and falls that the companions see. The death of the slot-4 colonist is a witnessed
    /// death; the Hero's fall and return give grief and relief.
    /// </summary>
    private void WatchCompanionWitnessedEvents(long tick)
    {
        // HeroDefended comes from the Hero strike path (MainWorld.Mining.cs): a beast that a bridge or a siege engine kills
        // is not credited to the Hero. A death is seen only within talk distance and with a line of sight.
        bool colonistAlive = _creatureAgents.Length > TalkingColonistSlot && _creatureAgents[TalkingColonistSlot].IsAlive;
        if (_companionColonistWasAlive && !colonistAlive && _companionRoster != null)
        {
            float reach = _voiceParameterBank.GetSliderValue(SliderId.VoiceColonistTalkDistance);
            int saw = _companionRoster.RecordEventSeenFrom(CompanionEvent.WitnessedDeath, tick, _creatureAgents[TalkingColonistSlot].Position, _voxelWorld, reach);
            GD.Print($"[MainWorld] Companions: {ColonistName} is dead -> WitnessedDeath for {saw} companions within {reach:F0} m.");
        }
        _companionColonistWasAlive = colonistAlive;

        // The Hero falls and comes back (MainWorld.Combat.cs: _heroHealth, StepRespawn). Grief and relief, no blame.
        bool heroDead = _heroHealth.IsDead;
        if (heroDead != _companionHeroWasDead && _companionRoster != null)
        {
            var e = heroDead ? CompanionEvent.HeroFell : CompanionEvent.HeroReturned;
            int saw = _companionRoster.RecordEventSeenFrom(e, tick, _heroKinematicBody.Position, _voxelWorld);
            GD.Print($"[MainWorld] Companions: {e}: {saw} companions saw it.");
        }
        _companionHeroWasDead = heroDead;
    }

    /// <summary>
    /// Simulation worker, after the crew writes its builder pawns: a companion that is off work (walking to rest or
    /// to a meal, or resting) is drawn at its own position and limb swing.
    /// </summary>
    private void OverrideCompanionPawns(PawnRenderState[] pawns)
    {
        var roster = _companionRoster;
        if (roster == null) return;
        int first = pawns.Length - BlueprintBuilderCrew.MaxBuilders;
        for (int b = 0; b < BlueprintBuilderCrew.MaxBuilders; b++)
        {
            if (!roster.TryGetOffWorkPose(b, out var position, out float leg, out float arm)) continue;
            pawns[first + b] = pawns[first + b] with { Position = position, LegSwingAngleRad = leg, ArmSwingAngleRad = arm };
        }
        OverridePossessedHostPawn(pawns);
    }

    /// <summary>Main thread, each frame: a label with the name and oath state above each companion.</summary>
    private void UpdateCompanionLabels()
    {
        var roster = _companionRoster;
        if (roster == null || !_companionStatus[0].TryRead(out _)) return;
        if (_companionLabels == null)
        {
            _companionLabels = new Label3D[roster.Count];
            for (int i = 0; i < _companionLabels.Length; i++)
            {
                _companionLabels[i] = new Label3D
                {
                    Name = $"CompanionLabel{i}",
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    FontSize = 40,           // UI size
                    PixelSize = 0.006f,      // UI size
                    OutlineSize = 8,         // UI size
                    NoDepthTest = false
                };
                AddChild(_companionLabels[i]);
            }
        }
        for (int i = 0; i < _companionLabels.Length; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) { _companionLabels[i].Visible = false; continue; }
            _companionLabels[i].Visible = true;
            if (_companionLabels[i].Text.Length == 0 || _companionLabelState[i] != (s.Oath, s.Activity))
            {
                _companionLabelState[i] = (s.Oath, s.Activity); // build the text only when the state changes
                _companionLabels[i].Text = s.Activity is CompanionActivity.Working or CompanionActivity.Idle
                    ? $"{s.Name}\n{s.Oath}"
                    : $"{s.Name}\n{s.Oath} · {DescribeCompanionActivityShort(s.Activity)}";
            }
            _companionLabels[i].Modulate = s.Oath switch
            {
                CompanionOathState.Pledged => new Color(0.65f, 0.84f, 0.65f),
                CompanionOathState.OathBroken => new Color(0.94f, 0.5f, 0.45f),
                _ => new Color(0.8f, 0.8f, 0.8f)
            };
            _companionLabels[i].Position = new Vector3(s.Position.X, s.Position.Y + CompanionLabelHeight, s.Position.Z);
        }
    }

    /// <summary>/companions, /pledge &lt;name&gt;, /council, /chore &lt;index&gt; &lt;chore&gt;.</summary>
    private bool TryHandleCompanionCommand(string verb, string[] parts)
    {
        if (verb == "/council")
        {
            string briefing;
            lock (_choreBarnLock)
            {
                var pos = _heroKinematicBody.Position;
                briefing = _choreBarnEngine.SummonCouncil(pos.X, pos.Y, pos.Z);
            }
            _commandChat?.AddLogMessage($"[color=#81d4fa]🏛 {ChatMarkup.EscapeBbcode(briefing)}[/color]");
            return true;
        }
        if (verb == "/chore")
        {
            if (parts.Length >= 3 &&
                int.TryParse(parts[1], out int slotIdx) &&
                Enum.TryParse<CompanionChoreType>(parts[2], ignoreCase: true, out var chore))
            {
                bool ok;
                string briefing;
                lock (_choreBarnLock)
                {
                    ok = _choreBarnEngine.AssignChore(slotIdx, chore);
                    briefing = _choreBarnEngine.FormatBriefing();
                }
                _commandChat?.AddLogMessage(ok
                    ? $"[color=#a5d6a7]🛠 Assigned slot {slotIdx} -> {chore}. {ChatMarkup.EscapeBbcode(briefing)}[/color]"
                    : $"[color=#ffb74d]Invalid companion slot {slotIdx} (0..6).[/color]");
            }
            else
            {
                _commandChat?.AddLogMessage("[color=#ffb74d]Usage: /chore <0..6> <Idle|Mine|Haul|Forge|Farm|Patrol|CouncilBriefing>[/color]");
            }
            return true;
        }
        if (verb == "/companions")
        {
            ListCompanions();
            return true;
        }
        if (verb != "/pledge") return false;

        var roster = _companionRoster;
        if (roster == null)
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]Companions: the roster is not ready yet.[/color]");
            return true;
        }
        int index = parts.Length > 1 ? roster.FindByName(parts[1]) : -1;
        if (index < 0)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]Ask whom?[/color] Use /pledge <name>. Names: {CompanionNames(roster)}.");
            return true;
        }
        _commandChat?.AddLogMessage($"[color=#b0bec5]You ask {ChatMarkup.EscapeBbcode(roster.GetName(index))} for the oath.[/color]");
        _pendingPledgeRequests.Enqueue(index);
        return true;
    }

    /// <summary>A sentence with the Pledge verb ("will you follow me, Kadol", "pledge to me"): asks the named companion.</summary>
    private void ExecuteVoicePledge(string sentence, in VoiceDirective d)
    {
        var roster = _companionRoster;
        int index = roster?.FindNameIn(sentence) ?? -1;
        if (roster == null || index < 0)
        {
            if (TryHandleColonistConversation(sentence, in d)) return; // no companion named: maybe the talking colonist
            _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: pledge. Who do you ask?[/color] Say the name, for example [b]will you follow me, {(roster == null ? "Urist" : roster.GetName(0))}[/b].");
            return;
        }
        VoiceUnderstood("pledge", roster.GetName(index));
        HandleChatCommand($"/pledge {roster.GetName(index)}");
    }

    private void ListCompanions()
    {
        var roster = _companionRoster;
        if (roster == null || !_companionStatus[0].TryRead(out _))
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]Companions: the crew is not mustered yet.[/color]");
            return;
        }
        var sb = new StringBuilder();
        sb.Append($"[color=#a5d6a7]🛡 Companions ({_companionPlaces.Count} places in the settlement):[/color]");
        for (int i = 0; i < roster.Count; i++)
        {
            if (!_companionStatus[i].TryRead(out var s)) continue;
            sb.Append($"\n[b]{ChatMarkup.EscapeBbcode(s.Name)}[/b] {s.Oath} | opinion {s.Opinion:F0} (pledges at {s.PledgeThreshold:F0}) | {s.Traits} | lives: {s.Home} | {DescribeCompanionActivity(in s)}");
        }
        _commandChat?.AddLogMessage(sb.ToString());
    }

    private static string DescribeCompanionActivityShort(CompanionActivity a) => a switch
    {
        CompanionActivity.WalkingToRest => "to bed",
        CompanionActivity.Resting => "sleeps",
        CompanionActivity.WalkingToMeal => "to eat",
        CompanionActivity.WalkingToWork => "to work",
        CompanionActivity.WalkingToForage => "to forage",
        CompanionActivity.Hungry => "starving",
        _ => ""
    };

    private static string DescribeCompanionActivity(in CompanionStatus s)
    {
        string now = s.Activity switch
        {
            CompanionActivity.Working => "builds",
            CompanionActivity.WalkingToRest => "walks to rest",
            CompanionActivity.Resting => "sleeps",
            CompanionActivity.WalkingToMeal => "walks to eat",
            CompanionActivity.WalkingToWork => "walks back to work",
            CompanionActivity.WalkingToForage => "walks to a crop to forage",
            CompanionActivity.Hungry => "starving, no work",
            _ => "does no work for you"
        };
        string thought = s.LastRestThought == StagedThoughtDefId.None ? "" : $", last sleep: {ThoughtDefRegistry.GetMetadata(s.LastRestThought).Name}";
        return $"{now} (rest {s.Rest:P0}, food {s.Food:P0}{thought})";
    }

    private static string CompanionNames(PledgedCompanionRoster roster) =>
        string.Join(", ", Enumerable.Range(0, roster.Count).Select(roster.GetName));
}
