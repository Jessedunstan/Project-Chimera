using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Presentation.Godot.UI;
using Chimera.Voice;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Voice-to-Sim: a Command Chat line that does not start with "/" is a sentence. The intent parser and the synonym
/// resolver (Chimera.Voice) read it, and the directive runs through the existing chat commands and hotbar path.
/// Typed text is the input for now; speech-to-text is not in the game yet.
/// </summary>
public partial class MainWorld
{
    private const int VoiceCandidateCapacity = 6; // buffer capacity: candidates in one "which one?" question
    private VoiceIntentParser? _voiceIntentParser;
    private readonly ContinuousParameterBank _voiceParameterBank = new(); // sliders 720-726 (defaults)
    private readonly VoiceEntityRef[] _voiceCandidates = new VoiceEntityRef[VoiceCandidateCapacity];
    private readonly VoiceEntityRef[] _voiceHotbarScratch = new VoiceEntityRef[2]; // buffer capacity: best hotbar name match

    /// <summary>The parser, made on first use (the synonym table is read once).</summary>
    private VoiceIntentParser VoiceParser =>
        _voiceIntentParser ??= new VoiceIntentParser(VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(_voiceParameterBank)));

    /// <summary>Reads a sentence and runs the directive. Returns false when the sentence has no known verb (other handlers can try it).</summary>
    private bool TryHandleVoiceDirective(string sentence)
    {
        var index = VoiceParser.Index;
        VoiceDirective d = VoiceParser.Parse(sentence, _voiceCandidates);
        GD.Print($"[MainWorld] Voice: '{sentence}' -> {d.Verb}/{d.SubVerb} primary {d.Primary.Kind}:{index.GetDisplayName(d.Primary)} ({d.Primary.Confidence:F2}, {d.PrimaryCandidateCount} candidates, ambiguous {d.IsPrimaryAmbiguous}) target {d.Target.Kind}:{index.GetDisplayName(d.Target)} state {d.State} side {d.Side} quantity {d.Quantity}");
        if (TryHandleColonistConversation(sentence, in d)) return true;
        if (!d.IsUnderstood) return false;

        switch (d.Verb)
        {
            case VoiceVerbClass.Go: ExecuteVoiceGo(in d); break;
            case VoiceVerbClass.Equip: ExecuteVoiceEquip(in d); break;
            case VoiceVerbClass.Give: ExecuteVoiceGive(in d); break;
            case VoiceVerbClass.Dig: ExecuteVoiceDig(in d); break;
            case VoiceVerbClass.Build: ExecuteVoiceBuild(in d); break;
            case VoiceVerbClass.Tell: ExecuteVoiceTell(in d); break;
            case VoiceVerbClass.Status: ExecuteVoiceStatus(in d); break;
            case VoiceVerbClass.Pledge: ExecuteVoicePledge(sentence, in d); break;
        }
        return true;
    }

    /// <summary>The answer to a sentence that no handler understood.</summary>
    private bool TryAnswerUnknownVoiceLine(string line)
    {
        if (line.StartsWith('/')) return false;
        _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 I did not understand '{line}'.[/color] Try: [b]go to the shelter[/b], [b]equip the pick[/b], [b]how hurt am I[/b], [b]give the stockpile 20 granite[/b], or type /help.");
        return true;
    }

    private void ExecuteVoiceGo(in VoiceDirective d)
    {
        if (d.HasCoordinates)
        {
            VoiceUnderstood("go", $"({d.X}, {d.Y}, {d.Z})");
            HandleChatCommand($"/teleport {d.X} {d.Y} {d.Z}");
            return;
        }
        if (d.Primary.IsNone && d.LegacyAction == VoiceCommandAction.OrderRetreatToShelter)
        {
            VoiceUnderstood("retreat", "Shelter");
            HandleChatCommand("/teleport shelter");
            return;
        }
        if (VoiceAskedBack(in d, "Go where")) return;

        string name = _voiceIntentParser!.Index.GetDisplayName(d.Primary);
        string key = _voiceIntentParser.Index.GetKey(d.Primary);
        string? command = d.Primary.Kind switch
        {
            VoiceEntityKind.Place => $"/teleport {key}",
            VoiceEntityKind.Actor => (VoiceActor)d.Primary.Id switch
            {
                VoiceActor.Elf => "/elves go",
                VoiceActor.Colonist => "/teleport colony",
                VoiceActor.ForgottenBeast => "/beast tp 0",
                VoiceActor.Troglodyte => "/teleport troglodytes",
                _ => null
            },
            _ => null
        };
        if (command == null)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: go -> {name} ({KindWord(d.Primary.Kind)}). That is not a place I can go to.[/color]");
            return;
        }
        VoiceUnderstood("go", name);
        HandleChatCommand(command);
    }

    private void ExecuteVoiceEquip(in VoiceDirective d)
    {
        if (d.PrimaryCandidateCount == 0)
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]🗣 Equip what?[/color] Say the name of a hotbar item, for example [b]equip the pick[/b].");
            return;
        }
        // Use the first ranked candidate that is on the hotbar. This also settles a tie such as item "plump helmet" or material "plump helmet".
        for (int c = 0; c < d.PrimaryCandidateCount; c++)
        {
            if (TryFindHotbarSlot(in _voiceCandidates[c], out int slot, out bool tier2))
            {
                SelectHotbarSlotByVoice(slot, tier2);
                VoiceUnderstood("equip", $"{_tactileHotbarHud.ActiveItem.Name} (hotbar {slot + 1}{(tier2 ? "B" : string.Empty)})");
                return;
            }
        }
        if (VoiceAskedBack(in d, "Equip which one")) return;
        string name = _voiceIntentParser!.Index.GetDisplayName(d.Primary);
        _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: equip -> {name}. It is not on the hotbar.[/color] Open the inventory [I] or the creative menu to get it.");
    }

    private void ExecuteVoiceGive(in VoiceDirective d)
    {
        if (VoiceAskedBack(in d, "Give what")) return;
        var index = _voiceIntentParser!.Index;
        string name = index.GetDisplayName(d.Primary);
        int units = d.Quantity > 0 ? d.Quantity : 1;
        switch (d.Primary.Kind)
        {
            case VoiceEntityKind.Material:
                VoiceUnderstood("give", $"{units} {name} -> colony stockpile");
                HandleChatCommand($"/stockpile add {index.GetKey(d.Primary)} {units}");
                break;
            case VoiceEntityKind.Blueprint:
                VoiceUnderstood("give", $"materials for one {name} -> colony stockpile");
                HandleChatCommand($"/stockpile kit {index.GetKey(d.Primary)}");
                break;
            default:
                _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: give -> {name} ({KindWord(d.Primary.Kind)}). No chat command gives this kind of thing yet; only block materials go to the colony stockpile.[/color]");
                break;
        }
    }

    private void ExecuteVoiceDig(in VoiceDirective d)
    {
        // Law IX: excavation needs a strike. The voice equips the digging tool; the player strikes with [LMB].
        var index = _voiceIntentParser!.Index;
        string target = d.Primary.Kind == VoiceEntityKind.Material ? index.GetDisplayName(d.Primary) : "the rock";
        Span<VoiceEntityRef> pick = stackalloc VoiceEntityRef[1];
        if (index.Resolve(SimItemArchetypeRegistry.GetCanonicalKey(SimItemArchetypeId.IronPickaxe).Replace('_', ' '), pick, VoiceKindMask.Item).CandidateCount > 0
            && TryFindHotbarSlot(in pick[0], out int slot, out bool tier2))
        {
            SelectHotbarSlotByVoice(slot, tier2);
        }
        VoiceUnderstood("dig", $"{target} with {_tactileHotbarHud.ActiveItem.Name}");
        _commandChat?.AddLogMessage($"  Strike {target} with [b][LMB][/b]. Mining needs a strike; the voice does not remove blocks.");
    }

    private void ExecuteVoiceBuild(in VoiceDirective d)
    {
        if (d.PrimaryCandidateCount == 0)
        {
            VoiceUnderstood("build", "list of blueprints");
            HandleChatCommand("/blueprint list");
            return;
        }
        if (VoiceAskedBack(in d, "Build which one")) return;
        if (d.Primary.Kind != VoiceEntityKind.Blueprint)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: build -> {_voiceIntentParser!.Index.GetDisplayName(d.Primary)}. That is not a blueprint.[/color] Say [b]build[/b] to see the list.");
            return;
        }
        VoiceUnderstood("build", _voiceIntentParser!.Index.GetDisplayName(d.Primary));
        HandleChatCommand($"/blueprint {_voiceIntentParser.Index.GetKey(d.Primary)}");
    }

    private void ExecuteVoiceTell(in VoiceDirective d)
    {
        if (d.Target.Kind != VoiceEntityKind.Actor)
        {
            _commandChat?.AddLogMessage("[color=#ffb74d]🗣 Tell whom?[/color] Say [b]colonists[/b], [b]elves[/b] or [b]forgotten beast[/b].");
            return;
        }
        var actor = (VoiceActor)d.Target.Id;
        if (actor == VoiceActor.Colonist && d.SubVerb is VoiceVerbClass.Build or VoiceVerbClass.Give)
        {
            // An order to the builder crew: the same blueprint and stockpile commands as the Commander uses.
            if (d.SubVerb == VoiceVerbClass.Build) ExecuteVoiceBuild(in d);
            else ExecuteVoiceGive(in d);
            if (d.SubVerb == VoiceVerbClass.Build && d.Primary.Kind == VoiceEntityKind.Blueprint)
            {
                _commandChat?.AddLogMessage("  The builder crew builds it from the colony stockpile after you place it.");
            }
            return;
        }
        string? command = actor switch
        {
            VoiceActor.Colonist => "/logistics",
            VoiceActor.Elf => "/elves status",
            VoiceActor.ForgottenBeast => "/beasts",
            _ => null
        };
        if (command == null)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 Understood: tell -> {_voiceIntentParser!.Index.GetDisplayName(d.Target)}. They do not take orders.[/color]");
            return;
        }
        VoiceUnderstood("ask", _voiceIntentParser!.Index.GetDisplayName(d.Target));
        HandleChatCommand(command);
    }

    private void ExecuteVoiceStatus(in VoiceDirective d)
    {
        var index = _voiceIntentParser!.Index;
        if (d.Primary.Kind == VoiceEntityKind.BodyPart)
        {
            // "Severed ear" names both ears: report each candidate part.
            VoiceUnderstood("status", d.PrimaryCandidateCount > 1 ? $"{d.PrimaryCandidateCount} body parts" : index.GetDisplayName(d.Primary));
            for (int c = 0; c < d.PrimaryCandidateCount; c++)
            {
                if (_voiceCandidates[c].Kind == VoiceEntityKind.BodyPart) ReportHeroBodyPart((PawnBodyPartIndex)_voiceCandidates[c].Id, index.GetDisplayName(_voiceCandidates[c]));
            }
            return;
        }
        string? command = d.Primary.Kind switch
        {
            VoiceEntityKind.Actor when (VoiceActor)d.Primary.Id == VoiceActor.Colonist => "/logistics",
            VoiceEntityKind.Actor when (VoiceActor)d.Primary.Id == VoiceActor.Elf => "/elves status",
            VoiceEntityKind.Actor when (VoiceActor)d.Primary.Id == VoiceActor.ForgottenBeast => "/beasts",
            VoiceEntityKind.Place when index.GetKey(d.Primary) == "colony" => "/stockpile",
            _ => null
        };
        if (command != null)
        {
            VoiceUnderstood("status", index.GetDisplayName(d.Primary));
            HandleChatCommand(command);
            return;
        }
        VoiceUnderstood("status", "Hero health");
        ReportHeroHealth();
    }

    private void ReportHeroHealth()
    {
        var health = _heroHealth; // OPEN: the simulation worker writes _heroHealth and _heroCombatAnatomy; this main-thread read has no lock
        float bleedMlPerSecond = _heroCombatAnatomy.ActiveBleedMlPerTick / FixedTimeStep.MicroTickDeltaTime;
        var lost = new System.Text.StringBuilder();
        int wounded = 0;
        for (int p = 0; p < (int)PawnBodyPartIndex.Count; p++)
        {
            ref readonly var part = ref _heroCombatAnatomy.GetPart((PawnBodyPartIndex)p);
            if (part.IsAmputated) lost.Append(lost.Length > 0 ? ", " : string.Empty).Append((PawnBodyPartIndex)p);
            else if (part.AccumulatedDamage > 0.0f) wounded++;
        }
        string state = health.IsDead ? "dead" : health.BloodLoss <= 0.0f && health.Pain <= 0.0f && wounded == 0 && lost.Length == 0 ? "not hurt" : "hurt";
        _commandChat?.AddLogMessage($"[color=#ef9a9a]❤ Hero:[/color] {state}. Health {health.GetOverallHealthFraction():P0} | blood loss {health.BloodLoss:P0} | pain {health.Pain:P0} | bleeding {bleedMlPerSecond:F1} ml/s | wounded parts {wounded} | lost: {(lost.Length > 0 ? lost.ToString() : "none")}");
        GD.Print($"[MainWorld] Voice status: Hero {state}, health {health.GetOverallHealthFraction():P0}, blood loss {health.BloodLoss:P0}, bleeding {bleedMlPerSecond:F1} ml/s, wounded parts {wounded}, lost {(lost.Length > 0 ? lost.ToString() : "none")}.");
    }

    private void ReportHeroBodyPart(PawnBodyPartIndex partIndex, string name)
    {
        ref readonly var part = ref _heroCombatAnatomy.GetPart(partIndex);
        string state = part.IsAmputated ? "severed" : part.AccumulatedDamage > 0.0f ? "wounded" : "whole";
        float bleedMlPerSecond = part.CurrentBleedRateMlPerTick / FixedTimeStep.MicroTickDeltaTime;
        _commandChat?.AddLogMessage($"[color=#ef9a9a]❤ {name}:[/color] {state} | damage {part.AccumulatedDamage:F1} | pain {part.PainLevel:F2} | bleeding {bleedMlPerSecond:F1} ml/s");
    }

    /// <summary>Finds the hotbar slot whose item name resolves to the same entity. A material also finds its voxel block item.</summary>
    private bool TryFindHotbarSlot(in VoiceEntityRef wanted, out int slot, out bool tier2)
    {
        var index = _voiceIntentParser!.Index;
        for (int t = 0; t < 2; t++)
        {
            for (int s = 0; s < TactileHotbarHud.SlotCount; s++)
            {
                var item = _tactileHotbarHud.GetSlotItem(s, t == 1);
                if (index.Resolve(item.Name, _voiceHotbarScratch, VoiceKindMask.Item | VoiceKindMask.Material).CandidateCount == 0) continue;
                var onBar = _voiceHotbarScratch[0];
                bool same = onBar.Kind == wanted.Kind && onBar.Id == wanted.Id;
                bool blockOfMaterial = wanted.Kind == VoiceEntityKind.Material && onBar.Kind == VoiceEntityKind.Item
                    && SimItemArchetypeRegistry.GetDefinition((SimItemArchetypeId)onBar.Id) is var def
                    && def.Classification.HasFlag(SimItemClassification.SolidVoxelBlock) && (ushort)def.DefaultMaterial == wanted.Id;
                if (same || blockOfMaterial)
                {
                    slot = s;
                    tier2 = t == 1;
                    return true;
                }
            }
        }
        slot = -1;
        tier2 = false;
        return false;
    }

    /// <summary>The same path as the hotbar keys 1 to 9; a second select is the double-tap that shows the tier 2 item.</summary>
    private void SelectHotbarSlotByVoice(int slot, bool tier2)
    {
        var wantedKey = _tactileHotbarHud.GetSlotItem(slot, tier2).Key;
        _tactileHotbarHud.SelectSlot(slot);
        if (_tactileHotbarHud.GetSlotItem(slot).Key != wantedKey) _tactileHotbarHud.SelectSlot(slot);
        _activeHotbarSlot = slot + 1;
        _lastMiningFeedback = $"Selected Hotbar [{_activeHotbarSlot}]: {_tactileHotbarHud.ActiveItem.Name} (voice)";
    }

    /// <summary>Asks "which one?" when the phrase names more than one thing or the match is not sure. Returns true when it asked.</summary>
    private bool VoiceAskedBack(in VoiceDirective d, string question)
    {
        var index = _voiceIntentParser!.Index;
        if (d.PrimaryCandidateCount == 0)
        {
            _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 {question}? I know no game thing with that name.[/color]");
            return true;
        }
        if (!d.IsPrimaryAmbiguous) return false;
        var names = new System.Text.StringBuilder();
        for (int c = 0; c < d.PrimaryCandidateCount; c++)
        {
            names.Append(c > 0 ? ", " : string.Empty).Append(index.GetDisplayName(_voiceCandidates[c]));
        }
        _commandChat?.AddLogMessage($"[color=#ffb74d]🗣 {question}: {names}?[/color]");
        GD.Print($"[MainWorld] Voice asked back: {question}: {names}?");
        return true;
    }

    private void VoiceUnderstood(string verb, string what)
    {
        _commandChat?.AddLogMessage($"[color=#b388ff]🗣 Understood:[/color] {verb} -> {what}");
        GD.Print($"[MainWorld] Voice understood: {verb} -> {what}");
    }

    private static string KindWord(VoiceEntityKind kind) => kind switch
    {
        VoiceEntityKind.Item => "item",
        VoiceEntityKind.Material => "material",
        VoiceEntityKind.BodyPart => "body part",
        VoiceEntityKind.Blueprint => "blueprint",
        VoiceEntityKind.Place => "place",
        VoiceEntityKind.Actor => "actor",
        _ => "nothing"
    };
}
