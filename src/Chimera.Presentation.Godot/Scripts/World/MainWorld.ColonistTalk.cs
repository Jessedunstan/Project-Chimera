using Godot;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Narrative;
using Chimera.Voice;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Colonist talk: a sentence to the colonist (by name, "ask the colonist ...", or "hello" / "you ..." near them) gets an
/// answer from that colonist. The answer comes from their real state (ColonistAnswerComposer). A local Ollama model
/// can say it again in their voice (ColonistDialogueHumanizer) on a background task; offline, the composed answer stays.
/// </summary>
public partial class MainWorld
{
    private const int TalkingColonistSlot = 4;            // _creatureAgents slot of the colonist with the full psychology
    private const float ColonistAnswerBubbleSeconds = 6.0f; // UI display time
    private string? _colonistName;
    private ColonistDialogueHumanizer? _colonistHumanizer;
    private readonly ColonistAnswerSequence _colonistAnswerSequence = new();
    // Simulation worker -> main thread: the colonist state that the composer reads (needs, mood, job, health, memory).
    private readonly PublishedValue<ColonistSpeechState> _colonistSpeechState = new();
    private int _colonistAnswersSent;      // main thread
    private int _colonistHumanizerResults; // background tasks: humanized lines + fallbacks (Interlocked)

    private string ColonistName
    {
        get
        {
            if (_colonistName != null) return _colonistName;
            var names = VoiceParser.Index.PersonNames;
            _colonistName = names.Count == 0 ? "Colonist" : names[(int)(_config.Seed % (ulong)names.Count)];
            return _colonistName;
        }
    }

    /// <summary>Answers as the colonist when the sentence speaks to them. Returns false when the sentence is for something else.</summary>
    private bool TryHandleColonistConversation(string sentence, in VoiceDirective d)
    {
        if (TryHandleCompanionTalk(sentence, in d)) return true;
        if (_creatureAgents.Length <= TalkingColonistSlot || !_creatureAgents[TalkingColonistSlot].IsAlive || _colonistNeeds == null) return false;

        if (VoiceIntentParser.IsSpeakerStatusQuestion(in d, sentence)) return false; // "can you check my health": the Hero health report
        ColonistQuestion question = ColonistAnswerComposer.Classify(sentence);
        bool toColonistActor = d.Verb == VoiceVerbClass.Tell && d.Target.Kind == VoiceEntityKind.Actor
            && (VoiceActor)d.Target.Id == VoiceActor.Colonist && d.SubVerb is not (VoiceVerbClass.Build or VoiceVerbClass.Give);
        bool byName = ContainsWord(sentence, ColonistName);
        var colonistPos = _creatureAgents[TalkingColonistSlot].Position;
        float distance = _cameraController.HeroPosition.DistanceTo(new Vector3(colonistPos.X, colonistPos.Y, colonistPos.Z));
        float talkDistance = _voiceParameterBank.GetSliderValue(SliderId.VoiceColonistTalkDistance);
        bool spokenNear = distance <= talkDistance
            && (question == ColonistQuestion.Greeting || ContainsWord(sentence, "you") || ContainsWord(sentence, "your"))
            && d.Verb is VoiceVerbClass.Unknown or VoiceVerbClass.Status or VoiceVerbClass.Tell;
        if (!toColonistActor && !byName && !spokenNear) return false;
        if (TryComposePhase4RumorReply(sentence, _creatureAgents[TalkingColonistSlot].EntityId, ColonistName)) return true;

        if (!_colonistSpeechState.TryRead(out var published)) return false; // the worker has not stepped the colonist yet
        var state = published with { Name = ColonistName };

        ColonistAnswer answer = ColonistAnswerComposer.Compose(in state, question);
        string facts = ColonistAnswerComposer.DescribeFacts(in state, question);
        ulong colonistId = _creatureAgents[TalkingColonistSlot].EntityId;
        _commandChat?.AddLogMessage($"[color=#ffcc80]💬 {ChatMarkup.EscapeBbcode(ColonistName)} ({answer.Tone}):[/color] \"{ChatMarkup.EscapeBbcode(answer.Text)}\"");
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(colonistId, $"💬 \"{answer.Text}\"", answer.Tone, ColonistAnswerBubbleSeconds));
        _colonistAnswersSent++;
        GD.Print($"[MainWorld] Colonist talk: '{sentence}' -> {ColonistName} ({question}, {answer.Tone}, {distance:F1} m): \"{answer.Text}\" | {facts}");

        StartColonistHumanizer(answer, facts, sentence, colonistId);
        return true;
    }

    /// <summary>Simulation worker, after the colonist step: publishes the state that the colonist talk reads.</summary>
    private void PublishColonistSpeechState(ulong microTick)
    {
        if (_colonistNeeds == null) return;
        _colonistMemoryPool.TryGetStrongestMemory((long)microTick, out var thought, out float thoughtMood);
        ColonistSpeechState.CountParts(in _colonistHealth, out int lost, out int wounded);
        _colonistSpeechState.Publish(new ColonistSpeechState(
            string.Empty, _colonistProfile, _colonistCurrentMood, _colonistMental?.IsInMentalBreak ?? false,
            _colonistNeeds.FoodSaturation, _colonistNeeds.RestEnergy, _colonistNeeds.JoyLevel, _colonistNeeds.ComfortLevel,
            _colonistJobDriver?.CurrentJob ?? PawnJobKind.Idle, _colonistHealth.GetOverallHealthFraction(), _colonistHealth.Pain,
            lost, wounded, _colonistOpinionOfHero, thought, thoughtMood));
    }

    /// <summary>Asks Ollama on a background task. The main thread and the simulation worker never wait for it.</summary>
    private void StartColonistHumanizer(ColonistAnswer answer, string facts, string sentence, ulong colonistId)
    {
        _colonistHumanizer ??= new ColonistDialogueHumanizer(new OllamaClient(), TimeSpan.FromSeconds(_voiceParameterBank.GetSliderValue(SliderId.VoiceHumanizerTimeout)));
        var humanizer = _colonistHumanizer;
        string name = ColonistName;
        int number = _colonistAnswerSequence.Begin();
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            string? line = await humanizer.HumanizeAsync(answer, facts, sentence).ConfigureAwait(false);
            System.Threading.Interlocked.Increment(ref _colonistHumanizerResults);
            if (line == null)
            {
                GD.Print($"[MainWorld] Colonist talk: no humanized line (Ollama offline, slow or bad output). The composed answer stays.");
                return;
            }
            if (!_colonistAnswerSequence.IsCurrent(number, _creatureAgents[TalkingColonistSlot].IsAlive))
            {
                GD.Print($"[MainWorld] Colonist talk: humanized line dropped (a newer question came, or the colonist is dead).");
                return;
            }
            // The queue and AddLogMessage are safe from any thread; the main thread shows the bubble.
            _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(colonistId, $"💬 \"{line}\"", answer.Tone, ColonistAnswerBubbleSeconds));
            _commandChat?.AddLogMessage($"[color=#ffcc80]💬 {ChatMarkup.EscapeBbcode(name)}:[/color] \"{ChatMarkup.EscapeBbcode(line)}\"");
            GD.Print($"[MainWorld] Colonist talk humanized: \"{line}\"");
        });
    }

    private static bool ContainsWord(string sentence, string word)
    {
        int i = 0;
        while ((i = sentence.IndexOf(word, i, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            bool startOk = i == 0 || !char.IsLetter(sentence[i - 1]);
            int end = i + word.Length;
            bool endOk = end >= sentence.Length || !char.IsLetter(sentence[end]);
            if (startOk && endOk) return true;
            i = end;
        }
        return false;
    }
}
