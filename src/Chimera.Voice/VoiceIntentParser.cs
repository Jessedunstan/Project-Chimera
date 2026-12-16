namespace Chimera.Voice;

/// <summary>
/// A sentence after the intent parser reads it: a verb class, the resolved entities and the numbers.
/// The ranked candidates of <see cref="Primary"/> are in the candidate buffer that the caller gives to the parser.
/// </summary>
public readonly record struct VoiceDirective(
    VoiceVerbClass Verb,
    VoiceVerbClass SubVerb,          // the second verb, for "tell the colonists to build ..."
    VoiceEntityRef Primary,          // the thing to act on (item, material, place, blueprint, body part)
    int PrimaryCandidateCount,       // number of ranked candidates of Primary in the candidate buffer
    bool IsPrimaryAmbiguous,         // true when the resolver must ask "which one?"
    VoiceEntityRef Target,           // who or where gets the action (an actor or a place)
    VoiceEntityState State,
    VoiceSide Side,
    int Quantity,                    // 0 when the sentence gives no quantity
    bool HasCoordinates,
    int X,
    int Y,
    int Z,
    VoiceCommandAction LegacyAction) // the keyword action of VoiceCommandParser when no verb phrase matched
{
    public bool IsUnderstood => Verb != VoiceVerbClass.Unknown;
}

/// <summary>
/// Intent parser: a typed or spoken sentence becomes a <see cref="VoiceDirective"/>.
/// It finds the verb phrase, the state and side words, the numbers, and then the entities with <see cref="VoiceEntityIndex"/>.
/// Each verb class prefers some entity kinds ("go to the forge" is the place, "build a forge" is the blueprint).
/// When no verb phrase matches, it asks the keyword parser <see cref="VoiceCommandParser"/>.
/// </summary>
public sealed class VoiceIntentParser
{
    private const int MaxNumbers = 3; // buffer capacity: x, y, z
    private readonly VoiceEntityIndex _index;
    private readonly VoiceTranscriptCleaner _cleaner;
    private readonly VoiceCommandParser _legacy;
    private readonly VoiceEntityRef[] _targetScratch = new VoiceEntityRef[4]; // buffer capacity: target candidates

    public VoiceIntentParser(VoiceEntityIndex index, VoiceTranscriptCleaner? cleaner = null)
    {
        _index = index ?? throw new ArgumentNullException(nameof(index));
        _cleaner = cleaner ?? VoiceTranscriptCleaner.Default;
        _legacy = new VoiceCommandParser(_cleaner);
    }

    public VoiceEntityIndex Index => _index;
    public VoiceTranscriptCleaner Cleaner => _cleaner;

    /// <summary>Parses one sentence. Writes the ranked candidates of the primary entity into <paramref name="candidates"/>.</summary>
    public VoiceDirective Parse(string sentence, Span<VoiceEntityRef> candidates)
        => Parse((sentence ?? string.Empty).AsSpan(), candidates);

    /// <summary>Zero-allocation <see cref="ReadOnlySpan{T}"/> overload parsing one sentence after pre-parser cleanup.</summary>
    public VoiceDirective Parse(ReadOnlySpan<char> sentence, Span<VoiceEntityRef> candidates)
    {
        Span<char> cleanBuffer = stackalloc char[VoiceTranscriptCleaner.DefaultBufferCapacity];
        int cleanLen = sentence.Length <= cleanBuffer.Length
            ? _cleaner.CleanInto(sentence, cleanBuffer)
            : _cleaner.CleanInto(sentence[..cleanBuffer.Length], cleanBuffer);
        ReadOnlySpan<char> clean = cleanBuffer[..cleanLen];

        Span<VoiceToken> tokens = stackalloc VoiceToken[VoiceEntityIndex.MaxTokens];
        int count = _index.Tokenize(clean, tokens);
        tokens = tokens[..count];

        // 1. Verb: a status word wins ("tell me how hurt I am"); otherwise the first verb phrase.
        VoiceVerbClass verb;
        if (_index.ContainsVerb(tokens, VoiceVerbClass.Status) && !_index.ContainsVerb(tokens, VoiceVerbClass.Tell))
        {
            verb = _index.ClaimFirstVerb(tokens, out _, VoiceVerbClass.Status);
        }
        else
        {
            verb = _index.ClaimFirstVerb(tokens, out _);
        }
        VoiceVerbClass subVerb = verb == VoiceVerbClass.Unknown ? VoiceVerbClass.Unknown : _index.ClaimFirstVerb(tokens, out _);

        // 2. Modifiers and numbers.
        _index.ClaimModifiers(tokens, out VoiceEntityState state, out VoiceSide side);
        Span<int> numbers = stackalloc int[MaxNumbers];
        int numberCount = 0;
        for (int i = 0; i < tokens.Length && numberCount < MaxNumbers; i++)
        {
            if (!tokens[i].Claimed && tokens[i].Number != VoiceEntityIndex.NoNumber) numbers[numberCount++] = tokens[i].Number;
        }
        _index.ClaimStopWords(tokens);

        // 3. Entities: the target (who or where) of Tell and Give first, then the primary thing.
        VoiceEntityRef target = default;
        if (verb == VoiceVerbClass.Tell)
        {
            target = ResolveOne(tokens, VoiceKindMask.Actor, side);
            if (target.IsNone && subVerb != VoiceVerbClass.Unknown)
            {
                // "Tell me how hurt I am": no actor gets the order, so the second verb is the request.
                verb = subVerb;
                subVerb = VoiceVerbClass.Unknown;
            }
        }
        else if (verb == VoiceVerbClass.Give)
        {
            target = ResolveOne(tokens, VoiceKindMask.Actor | VoiceKindMask.Place, side);
        }

        uint primaryMask = PrimaryKinds(verb == VoiceVerbClass.Tell ? subVerb : verb, verb == VoiceVerbClass.Tell);
        int candidateCount = _index.ResolveMention(tokens, primaryMask, side, candidates, out bool ambiguous);
        if (candidateCount == 0 && primaryMask != VoiceKindMask.All)
        {
            // Nothing of the preferred kinds: show what the words name, so the game can say why it cannot act.
            candidateCount = _index.ResolveMention(tokens, VoiceKindMask.All, side, candidates, out ambiguous);
        }
        VoiceEntityRef primary = candidateCount > 0 ? candidates[0] : default;


        // 4. A sentence with no verb phrase: a body part or a state asks for status; else ask the keyword parser.
        VoiceCommandAction legacy = VoiceCommandAction.Unknown;
        if (verb == VoiceVerbClass.Unknown)
        {
            if (state != VoiceEntityState.None || primary.Kind == VoiceEntityKind.BodyPart)
            {
                verb = VoiceVerbClass.Status;
            }
            else
            {
                legacy = _legacy.ParsePreCleaned(clean, string.Empty).Action;
                verb = FromLegacy(legacy);
                if (verb == VoiceVerbClass.Tell && primary.Kind == VoiceEntityKind.Actor)
                {
                    target = primary;
                    primary = default;
                    candidateCount = 0;
                }
            }
        }

        bool hasCoordinates = numberCount == MaxNumbers;
        int quantity = !hasCoordinates && numberCount > 0 ? numbers[0] : 0;
        return new VoiceDirective(
            verb, subVerb, primary, candidateCount, ambiguous && candidateCount > 0, target, state, side, quantity,
            hasCoordinates, hasCoordinates ? numbers[0] : 0, hasCoordinates ? numbers[1] : 0, hasCoordinates ? numbers[2] : 0, legacy);
    }

    private static readonly string[] SpeakerWords = { "i", "me", "my", "myself", "mine" };

    /// <summary>
    /// True when the sentence is a status question about the speaker ("can you check my health", "how hurt am I").
    /// Such a question goes to the Hero health report, also when a colonist is near.
    /// </summary>
    public static bool IsSpeakerStatusQuestion(in VoiceDirective d, string sentence)
    {
        if (d.Verb != VoiceVerbClass.Status) return false;
        foreach (string word in SpeakerWords)
        {
            if (ContainsWord(sentence, word)) return true;
        }
        return false;
    }

    private static bool ContainsWord(string sentence, string word)
    {
        int i = 0;
        while ((i = sentence.IndexOf(word, i, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = i + word.Length;
            bool startOk = i == 0 || !char.IsLetter(sentence[i - 1]);
            bool endOk = end >= sentence.Length || !char.IsLetter(sentence[end]);
            if (startOk && endOk) return true;
            i = end;
        }
        return false;
    }

    /// <summary>The entity kinds that a verb class acts on. Tell uses the kinds of its second verb.</summary>
    public static uint PrimaryKinds(VoiceVerbClass verb, bool isTellObject = false) => verb switch
    {
        VoiceVerbClass.Go => VoiceKindMask.Place | VoiceKindMask.Actor,
        VoiceVerbClass.Equip => VoiceKindMask.Item | VoiceKindMask.Material,
        VoiceVerbClass.Give => VoiceKindMask.Item | VoiceKindMask.Material | VoiceKindMask.Blueprint,
        VoiceVerbClass.Dig => VoiceKindMask.Material,
        VoiceVerbClass.Build => VoiceKindMask.Blueprint,
        VoiceVerbClass.Status => VoiceKindMask.BodyPart | VoiceKindMask.Actor | VoiceKindMask.Place,
        _ => isTellObject ? VoiceKindMask.Blueprint | VoiceKindMask.Material | VoiceKindMask.Place : VoiceKindMask.All
    };

    private VoiceEntityRef ResolveOne(Span<VoiceToken> tokens, uint mask, VoiceSide side)
    {
        int n = _index.ResolveMention(tokens, mask, side, _targetScratch, out _);
        return n > 0 ? _targetScratch[0] : default;
    }

    private static VoiceVerbClass FromLegacy(VoiceCommandAction action) => action switch
    {
        VoiceCommandAction.MineVoxelArea => VoiceVerbClass.Dig,
        VoiceCommandAction.ConstructWall => VoiceVerbClass.Build,
        VoiceCommandAction.OrderRetreatToShelter => VoiceVerbClass.Go,
        VoiceCommandAction.DraftColonist or VoiceCommandAction.ReleaseDraft => VoiceVerbClass.Tell,
        VoiceCommandAction.RequestTacticalReport => VoiceVerbClass.Status,
        _ => VoiceVerbClass.Unknown
    };
}
