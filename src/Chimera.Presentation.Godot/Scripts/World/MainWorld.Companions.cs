using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using Godot;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.Thoughts;
using Chimera.Narrative;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// The 7 pledged companions: the builders of the crew as people (<see cref="PledgedCompanionRoster"/>). Builder slot i
/// is companion i. The simulation worker steps the roster and the places of the finished buildings; the main thread
/// reads a published copy. Chat: /companions, /pledge &lt;name&gt;; a sentence such as "will you follow me, Kadol" asks too.
/// </summary>
public partial class MainWorld
{
    private const int CompanionPublishIntervalTicks = 60; // one copy for the main thread each simulation second

    private readonly ContinuousParameterBank _companionParameterBank = new(); // sliders 890-909 (defaults)
    private PledgedCompanionRoster? _companionRoster;                        // simulation worker steps it; names are read-only
    private readonly CompanionSettlementPlaces _companionPlaces = new();     // simulation worker
    private int _companionSitesSeen;                                         // simulation worker
    private readonly PublishedValue<CompanionStatus>[] _companionStatus = CreateCompanionStatusSlots();
    private readonly ConcurrentQueue<int> _pendingPledgeRequests = new();           // main thread -> worker: roster index
    private readonly ConcurrentQueue<CompanionEvent> _pendingCompanionEvents = new(); // any thread -> worker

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
        var settings = PledgedCompanionSettings.FromBank(_companionParameterBank);
        _companionRoster = new PledgedCompanionRoster(_config.Seed, names, in settings);
        GD.Print($"[MainWorld] Companions: {_companionRoster.Count} ({settings.PledgedAtStart} pledged at start): {string.Join(", ", Enumerable.Range(0, _companionRoster.Count).Select(_companionRoster.GetName))}");
    }

    /// <summary>Any thread: a real game event that all companions see (for example a faith blessing).</summary>
    private void NotifyCompanions(CompanionEvent e) => _pendingCompanionEvents.Enqueue(e);

    /// <summary>Simulation worker: new finished buildings, queued events and oath requests, then one roster tick.</summary>
    private void StepCompanions(ulong microTick)
    {
        var roster = _companionRoster;
        if (roster == null || !_builderCrewReady) return; // the stockpile (ground place) is known when the crew is mustered

        if (_constructionLedger.CompletedSiteCount > _companionSitesSeen)
        {
            _companionSitesSeen = _constructionLedger.CompletedSiteCount;
            var site = _constructionLedger.LastCompletedSite;
            if (site != null)
            {
                int added = _companionPlaces.AddFinishedSite(site);
                string line = $"Companions: the {site.Layout.Blueprint.DisplayName} is finished and offers {added} places ({_companionPlaces.Count} in the settlement).";
                GD.Print($"[MainWorld] {line}");
                _commandChat?.AddLogMessage($"[color=#a5d6a7]🏠 {line}[/color]");
            }
        }

        long tick = (long)microTick;
        while (_pendingCompanionEvents.TryDequeue(out var e)) roster.RecordEventForAll(e, tick);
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
            if (c >= 0) roster.SetWorkPosition(c, crew.GetPosition(b));
        }
        roster.Step(microTick, _companionPlaces, _constructionStockpile.Position);

        if (microTick % CompanionPublishIntervalTicks != 0) return;
        for (int i = 0; i < roster.Count; i++) _companionStatus[i].Publish(roster.GetStatus(i, _companionPlaces));
    }

    /// <summary>/companions, /pledge &lt;name&gt;.</summary>
    private bool TryHandleCompanionCommand(string verb, string[] parts)
    {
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
    private void ExecuteVoicePledge(string sentence)
    {
        var roster = _companionRoster;
        int index = roster?.FindNameIn(sentence) ?? -1;
        if (roster == null || index < 0)
        {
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

    private static string DescribeCompanionActivity(in CompanionStatus s)
    {
        string now = s.Activity switch
        {
            CompanionActivity.Working => "builds",
            CompanionActivity.WalkingToRest => "walks to rest",
            CompanionActivity.Resting => "sleeps",
            CompanionActivity.WalkingToMeal => "walks to eat",
            _ => "does no work for you"
        };
        string thought = s.LastRestThought == StagedThoughtDefId.None ? "" : $", last sleep: {ThoughtDefRegistry.GetMetadata(s.LastRestThought).Name}";
        return $"{now} (rest {s.Rest:P0}, food {s.Food:P0}{thought})";
    }

    private static string CompanionNames(PledgedCompanionRoster roster) =>
        string.Join(", ", Enumerable.Range(0, roster.Count).Select(roster.GetName));
}
