using System.Text;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Voice;

/// <summary>One word of a sentence after the resolver reads it. An unmanaged struct, so a caller can use stackalloc.</summary>
public struct VoiceToken
{
    public int Start;      // first character in the sentence
    public int Length;     // number of characters in the sentence
    public int VocabId;    // the word in the vocabulary, or -1
    public int FuzzyId0;   // the nearest vocabulary word for a typing error, or -1
    public float FuzzyQ0;  // match quality of FuzzyId0 (1 = exact)
    public int FuzzyId1;   // the second nearest vocabulary word, or -1
    public float FuzzyQ1;
    public int Number;     // the value of a number word, or VoiceEntityIndex.NoNumber
    public bool Claimed;   // true when a verb, a modifier or an entity already uses the word

    public readonly bool HasWord => VocabId >= 0 || FuzzyId0 >= 0;
}

/// <summary>
/// Semantic Synonym and Entity Resolver. It indexes the names in the game registries (items, materials, body parts,
/// blueprints) and the synonym table (places, actors, extra words). A phrase resolves to ranked typed entity references.
/// Matching ignores case, word order and plural "s", and accepts small typing errors.
/// Build the index one time. A lookup after the build does not allocate. An instance is not thread-safe (scratch arrays).
/// </summary>
public sealed class VoiceEntityIndex
{
    public const int MaxTokens = 32;           // buffer capacity: words in one sentence
    public const int MaxWordLength = 32;       // buffer capacity: characters in one word
    public const int NoNumber = int.MinValue;  // marker: the token is not a number
    private const string TableResourceName = "Chimera.Voice.VoiceSynonyms.txt";

    private readonly struct Entry
    {
        public readonly VoiceEntityKind Kind;
        public readonly ushort Id;
        public readonly VoiceSide Side;
        public readonly string Key;
        public readonly string Display;

        public Entry(VoiceEntityKind kind, ushort id, VoiceSide side, string key, string display)
        {
            Kind = kind;
            Id = id;
            Side = side;
            Key = key;
            Display = display;
        }
    }

    private enum PhraseKind : byte { Verb, State, Side }

    private readonly VoiceResolverSettings _settings;

    // Vocabulary: one id for each normalised word. A "word" table line points more hashes to one id.
    private readonly Dictionary<ulong, int> _vocabByHash = new();
    private readonly List<string> _vocab = new();
    private readonly List<string> _fuzzyWords = new();
    private readonly List<int> _fuzzyTargets = new();
    private readonly List<bool> _isStop = new();
    private readonly List<int> _numberValue = new();

    // Phrases: verbs, states and sides (one or more words).
    private readonly List<int[]> _phraseTokens = new();
    private readonly List<PhraseKind> _phraseKinds = new();
    private readonly List<byte> _phraseValues = new();

    // Entities and their names (aliases). An alias is a list of vocabulary ids.
    private readonly List<Entry> _entries = new();
    private readonly Dictionary<string, int> _entryByKindKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<int> _aliasEntry = new();
    private readonly List<int> _aliasStart = new();
    private readonly List<int> _aliasCount = new();
    private readonly List<int> _aliasTokens = new();
    private readonly HashSet<string> _aliasSeen = new(StringComparer.Ordinal);
    private int _placeCount;
    private readonly List<string> _personNames = new();

    // Built once by Seal(); used by each lookup.
    private float[] _weight = Array.Empty<float>();
    private float[] _entryScore = Array.Empty<float>();
    private int[] _entryAlias = Array.Empty<int>();

    private VoiceEntityIndex(VoiceResolverSettings settings) => _settings = settings;

    public int EntryCount => _entries.Count;
    /// <summary>The colonist given names of the synonym table ("name" lines).</summary>
    public IReadOnlyList<string> PersonNames => _personNames;
    public VoiceResolverSettings Settings => _settings;

    /// <summary>Builds the index from the game registries and the synonym table in this assembly (VoiceSynonyms.txt).</summary>
    public static VoiceEntityIndex CreateDefault(VoiceResolverSettings settings)
    {
        using var stream = typeof(VoiceEntityIndex).Assembly.GetManifestResourceStream(TableResourceName)
            ?? throw new InvalidOperationException($"The synonym table resource '{TableResourceName}' is missing. Check the EmbeddedResource line in Chimera.Voice.csproj.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Build(reader.ReadToEnd(), settings);
    }

    /// <summary>Builds the index from the game registries and the given synonym table text.</summary>
    public static VoiceEntityIndex Build(string synonymTable, VoiceResolverSettings settings)
    {
        ArgumentNullException.ThrowIfNull(synonymTable);
        var index = new VoiceEntityIndex(settings);
        var entityLines = new List<(string Kind, string Key, string[] Words, int LineNumber)>();

        // Pass 1: the word lines, because the registry names use the stop words and the word rewrites.
        string[] lines = synonymTable.Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n].Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] cells = line.Split('|');
            if (cells.Length != 3)
            {
                throw new FormatException($"Synonym table line {n + 1}: write 'kind | key | words'. Found: '{line}'.");
            }
            string kind = cells[0].Trim().ToLowerInvariant();
            string key = cells[1].Trim();
            string[] words = cells[2].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            switch (kind)
            {
                case "name":
                    index._personNames.AddRange(words);
                    break;
                case "stop":
                    foreach (string w in words) index._isStop[index.AddWord(w)] = true;
                    break;
                case "word":
                    foreach (string w in words) index.AddRewrite(w, key);
                    break;
                case "number":
                    int value = int.Parse(key, System.Globalization.CultureInfo.InvariantCulture);
                    foreach (string w in words) index._numberValue[index.AddWord(w)] = value;
                    break;
                case "verb":
                    index.AddPhrases(PhraseKind.Verb, (byte)ParseEnum<VoiceVerbClass>(key, n), words);
                    break;
                case "state":
                    index.AddPhrases(PhraseKind.State, (byte)ParseEnum<VoiceEntityState>(key, n), words);
                    break;
                case "side":
                    index.AddPhrases(PhraseKind.Side, (byte)ParseEnum<VoiceSide>(key, n), words);
                    break;
                case "item":
                case "material":
                case "bodypart":
                case "blueprint":
                case "place":
                case "actor":
                    entityLines.Add((kind, key, words, n + 1));
                    break;
                default:
                    throw new FormatException($"Synonym table line {n + 1}: unknown kind '{kind}'. Use item, material, bodypart, blueprint, place, actor, word, verb, state, side, number, name or stop.");
            }
        }

        // Pass 2: the registry names. A new registry entry needs no table line.
        foreach (var def in SimItemArchetypeRegistry.AllArchetypes)
        {
            string enumName = def.ArchetypeId.ToString();
            int e = index.AddEntry(VoiceEntityKind.Item, (ushort)def.ArchetypeId, VoiceSide.None, enumName, SimItemArchetypeRegistry.GetCanonicalKey(def.ArchetypeId), SplitCamelCase(enumName));
            index.AddAlias(e, SplitCamelCase(enumName));
            index.AddAlias(e, SimItemArchetypeRegistry.GetCanonicalKey(def.ArchetypeId).Replace('_', ' '));
        }
        foreach (var props in MaterialRegistry.AllMaterials)
        {
            string enumName = props.Id.ToString();
            string display = MaterialRegistry.GetMaterialName(props.Id);
            int e = index.AddEntry(VoiceEntityKind.Material, (ushort)props.Id, VoiceSide.None, enumName, enumName, display);
            index.AddAlias(e, SplitCamelCase(enumName));
            index.AddAlias(e, display);
        }
        for (int p = 0; p < (int)PawnBodyPartIndex.Count; p++)
        {
            string enumName = ((PawnBodyPartIndex)p).ToString();
            string spaced = SplitCamelCase(enumName);
            VoiceSide side = spaced.StartsWith("Left ", StringComparison.Ordinal) ? VoiceSide.Left
                : spaced.StartsWith("Right ", StringComparison.Ordinal) ? VoiceSide.Right : VoiceSide.None;
            int e = index.AddEntry(VoiceEntityKind.BodyPart, (ushort)p, side, enumName, enumName, spaced);
            index.AddAlias(e, side == VoiceSide.None ? spaced : spaced[(spaced.IndexOf(' ') + 1)..]);
        }
        var blueprints = BlueprintCatalog.AllBlueprints;
        for (int b = 0; b < blueprints.Count; b++)
        {
            int e = index.AddEntry(VoiceEntityKind.Blueprint, (ushort)b, VoiceSide.None, blueprints[b].Id, blueprints[b].Id, blueprints[b].DisplayName);
            index.AddAlias(e, blueprints[b].Id.Replace('_', ' '));
            index.AddAlias(e, blueprints[b].DisplayName);
        }

        // Pass 3: the entity lines of the table.
        foreach (var (kind, key, words, lineNumber) in entityLines)
        {
            int e = index.FindOrAddTableEntry(kind, key, lineNumber);
            foreach (string w in words) index.AddAlias(e, w);
        }

        index.Seal();
        return index;
    }

    // ---------------------------------------------------------------- lookup (no allocation)

    /// <summary>
    /// Resolves one phrase (for example "severed ear" or "pick") to ranked candidates of the best entity in it.
    /// <paramref name="kindMask"/> limits the kinds (<see cref="VoiceKindMask"/>; 0 = all kinds).
    /// </summary>
    public VoiceResolveResult Resolve(ReadOnlySpan<char> phrase, Span<VoiceEntityRef> ranked, uint kindMask = VoiceKindMask.All)
    {
        Span<VoiceToken> tokens = stackalloc VoiceToken[MaxTokens];
        int count = Tokenize(phrase, tokens);
        tokens = tokens[..count];
        ClaimModifiers(tokens, out VoiceEntityState state, out VoiceSide side);
        ClaimStopWords(tokens);
        int found = ResolveMention(tokens, kindMask, side, ranked, out bool ambiguous);
        return new VoiceResolveResult(found, ambiguous, state, side);
    }

    /// <summary>Splits a sentence into normalised words. Returns the number of tokens (at most <see cref="MaxTokens"/>).</summary>
    public int Tokenize(ReadOnlySpan<char> text, Span<VoiceToken> tokens)
    {
        int count = 0;
        int i = 0;
        Span<char> word = stackalloc char[MaxWordLength];
        while (i < text.Length && count < tokens.Length)
        {
            while (i < text.Length && !IsWordChar(text[i]) && !(text[i] == '-' && i + 1 < text.Length && char.IsDigit(text[i + 1]))) i++;
            if (i >= text.Length) break;
            int start = i;
            if (text[i] == '-') i++;
            while (i < text.Length && IsWordChar(text[i])) i++;
            ReadOnlySpan<char> raw = text[start..i];

            ref VoiceToken t = ref tokens[count];
            t = new VoiceToken { Start = start, Length = raw.Length, VocabId = -1, FuzzyId0 = -1, FuzzyId1 = -1, Number = NoNumber };
            if (int.TryParse(raw, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int number))
            {
                t.Number = number;
                count++;
                continue;
            }
            int len = Normalize(raw, word);
            if (len == 0) continue;
            ReadOnlySpan<char> norm = word[..len];
            if (_vocabByHash.TryGetValue(Hash(norm), out int id))
            {
                t.VocabId = id;
                t.FuzzyId0 = id;
                t.FuzzyQ0 = 1.0f;
                if (_numberValue[id] != NoNumber) t.Number = _numberValue[id];
            }
            else
            {
                FindNearWords(norm, ref t);
            }
            count++;
        }
        return count;
    }

    /// <summary>Marks the state words ("severed") and side words ("left") as used, and returns them.</summary>
    public void ClaimModifiers(Span<VoiceToken> tokens, out VoiceEntityState state, out VoiceSide side)
    {
        state = VoiceEntityState.None;
        side = VoiceSide.None;
        for (int i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Claimed) continue;
            if (TryMatchPhrase(tokens, i, PhraseKind.State, out byte value, out int length))
            {
                state = (VoiceEntityState)value;
                Claim(tokens, i, length);
            }
            else if (TryMatchPhrase(tokens, i, PhraseKind.Side, out value, out length))
            {
                side = (VoiceSide)value;
                Claim(tokens, i, length);
            }
        }
    }

    /// <summary>Marks the stop words and the number words as used.</summary>
    public void ClaimStopWords(Span<VoiceToken> tokens)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Number != NoNumber || (tokens[i].VocabId >= 0 && _isStop[tokens[i].VocabId])) tokens[i].Claimed = true;
        }
    }

    /// <summary>
    /// Finds the verb phrase that starts first in the sentence (the longest at that position), and marks it as used.
    /// With <paramref name="only"/>, it finds only a phrase of that class.
    /// Returns <see cref="VoiceVerbClass.Unknown"/> when the sentence has no verb phrase.
    /// </summary>
    public VoiceVerbClass ClaimFirstVerb(Span<VoiceToken> tokens, out int position, VoiceVerbClass only = VoiceVerbClass.Unknown)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Claimed) continue;
            if (TryMatchPhrase(tokens, i, PhraseKind.Verb, out byte value, out int length, (byte)only))
            {
                Claim(tokens, i, length);
                position = i;
                return (VoiceVerbClass)value;
            }
        }
        position = -1;
        return VoiceVerbClass.Unknown;
    }

    /// <summary>Returns true when a verb phrase of the given class is in the sentence (the words stay unused).</summary>
    public bool ContainsVerb(ReadOnlySpan<VoiceToken> tokens, VoiceVerbClass verb)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            if (!tokens[i].Claimed && TryMatchPhrase(tokens, i, PhraseKind.Verb, out _, out _, (byte)verb)) return true;
        }
        return false;
    }

    /// <summary>
    /// Finds the best entity in the unused words, writes the ranked candidates, and marks the words of the best name as used.
    /// Returns the number of candidates written (0 = no entity).
    /// </summary>
    public int ResolveMention(Span<VoiceToken> tokens, uint kindMask, VoiceSide side, Span<VoiceEntityRef> ranked, out bool ambiguous)
    {
        ambiguous = false;
        int content = 0;
        for (int j = 0; j < tokens.Length; j++)
        {
            if (!tokens[j].Claimed && tokens[j].HasWord) content++;
        }
        if (content == 0 || ranked.Length == 0) return 0;

        Array.Clear(_entryScore);
        float beta = _settings.QueryCoverageWeight;
        float top = 0.0f;
        int topEntry = -1;
        for (int a = 0; a < _aliasEntry.Count; a++)
        {
            int e = _aliasEntry[a];
            Entry entry = _entries[e];
            if (!VoiceKindMask.Allows(kindMask, entry.Kind)) continue;
            if (side != VoiceSide.None && entry.Side != VoiceSide.None && entry.Side != side) continue;

            float sumWeight = 0.0f, sumMatch = 0.0f;
            int matchedWords = 0;
            int start = _aliasStart[a], end = start + _aliasCount[a];
            for (int k = start; k < end; k++)
            {
                int vocab = _aliasTokens[k];
                float w = _weight[vocab];
                sumWeight += w;
                float q = BestQuality(tokens, vocab, out _);
                if (q > 0.0f)
                {
                    sumMatch += w * q;
                    matchedWords++;
                }
            }
            if (sumMatch <= 0.0f) continue;
            float score = (sumMatch / sumWeight) * (1.0f - beta) + beta * MathF.Min(1.0f, (float)matchedWords / content);
            if (score > _entryScore[e])
            {
                _entryScore[e] = score;
                _entryAlias[e] = a;
            }
            if (score > top)
            {
                top = score;
                topEntry = e;
            }
        }
        if (topEntry < 0) return 0;

        // Rank the candidates in the margin of the best score (stable order: registry order).
        int written = 0, ties = 0;
        float floor = top - _settings.AmbiguityMargin;
        for (int e = 0; e < _entries.Count; e++)
        {
            float s = _entryScore[e];
            if (s <= 0.0f || s < floor) continue;
            ties++;
            var candidate = new VoiceEntityRef(_entries[e].Kind, _entries[e].Id, e, s);
            int pos = written < ranked.Length ? written : ranked.Length - 1;
            if (written == ranked.Length && s <= ranked[pos].Confidence) continue;
            while (pos > 0 && ranked[pos - 1].Confidence < s)
            {
                ranked[pos] = ranked[pos - 1];
                pos--;
            }
            ranked[pos] = candidate;
            if (written < ranked.Length) written++;
        }
        ambiguous = ties > 1 || top < _settings.MinimumConfidence;

        // Mark the words of the best name as used.
        int bestAlias = _entryAlias[ranked[0].EntryIndex];
        for (int k = _aliasStart[bestAlias], end = k + _aliasCount[bestAlias]; k < end; k++)
        {
            if (BestQuality(tokens, _aliasTokens[k], out int j) > 0.0f) tokens[j].Claimed = true;
        }
        return written;
    }

    public string GetDisplayName(in VoiceEntityRef entity) => entity.Kind != VoiceEntityKind.None && entity.EntryIndex >= 0 && entity.EntryIndex < _entries.Count ? _entries[entity.EntryIndex].Display : string.Empty;

    /// <summary>The key of the entity: item canonical key, MaterialId name, body part name, blueprint id, /teleport place key or actor name.</summary>
    public string GetKey(in VoiceEntityRef entity) => entity.Kind != VoiceEntityKind.None && entity.EntryIndex >= 0 && entity.EntryIndex < _entries.Count ? _entries[entity.EntryIndex].Key : string.Empty;

    public VoiceSide GetSide(in VoiceEntityRef entity) => entity.Kind != VoiceEntityKind.None && entity.EntryIndex >= 0 && entity.EntryIndex < _entries.Count ? _entries[entity.EntryIndex].Side : VoiceSide.None;

    // ---------------------------------------------------------------- lookup helpers

    private float BestQuality(ReadOnlySpan<VoiceToken> tokens, int vocab, out int bestToken)
    {
        float best = 0.0f;
        bestToken = -1;
        for (int j = 0; j < tokens.Length; j++)
        {
            ref readonly VoiceToken t = ref tokens[j];
            if (t.Claimed) continue;
            float q = t.FuzzyId0 == vocab ? t.FuzzyQ0 : t.FuzzyId1 == vocab ? t.FuzzyQ1 : 0.0f;
            if (q > best)
            {
                best = q;
                bestToken = j;
            }
        }
        return best;
    }

    private bool TryMatchPhrase(ReadOnlySpan<VoiceToken> tokens, int start, PhraseKind kind, out byte value, out int length, byte onlyValue = 0)
    {
        value = 0;
        length = 0;
        for (int p = 0; p < _phraseTokens.Count; p++)
        {
            if (_phraseKinds[p] != kind || (onlyValue != 0 && _phraseValues[p] != onlyValue)) continue;
            int[] phrase = _phraseTokens[p];
            if (phrase.Length <= length || start + phrase.Length > tokens.Length) continue;
            bool match = true;
            for (int k = 0; k < phrase.Length && match; k++)
            {
                ref readonly VoiceToken t = ref tokens[start + k];
                match = !t.Claimed && t.FuzzyId0 == phrase[k];
            }
            if (match)
            {
                value = _phraseValues[p];
                length = phrase.Length;
            }
        }
        return length > 0;
    }

    private static void Claim(Span<VoiceToken> tokens, int start, int length)
    {
        for (int k = start; k < start + length; k++) tokens[k].Claimed = true;
    }

    private void FindNearWords(ReadOnlySpan<char> word, ref VoiceToken token)
    {
        int maxEdits = (int)(word.Length / MathF.Max(1.0f, _settings.CharactersPerTypoEdit));
        if (maxEdits <= 0) return;
        int best0 = int.MaxValue, best1 = int.MaxValue;
        for (int f = 0; f < _fuzzyWords.Count; f++)
        {
            string candidate = _fuzzyWords[f];
            if (Math.Abs(candidate.Length - word.Length) > maxEdits) continue;
            int d = EditDistance(word, candidate, maxEdits);
            if (d > maxEdits) continue;
            int target = _fuzzyTargets[f];
            if (target == token.FuzzyId0)
            {
                best0 = Math.Min(best0, d);
                continue;
            }
            if (d < best0)
            {
                if (token.FuzzyId0 >= 0)
                {
                    best1 = best0;
                    token.FuzzyId1 = token.FuzzyId0;
                }
                best0 = d;
                token.FuzzyId0 = target;
            }
            else if (d < best1)
            {
                best1 = d;
                token.FuzzyId1 = target;
            }
        }
        float penalty = _settings.TypoPenaltyPerEdit;
        if (token.FuzzyId0 >= 0) token.FuzzyQ0 = MathF.Max(0.0f, 1.0f - penalty * best0);
        if (token.FuzzyId1 >= 0) token.FuzzyQ1 = MathF.Max(0.0f, 1.0f - penalty * best1);
    }

    /// <summary>Optimal string alignment distance (Levenshtein plus swapped neighbours). Returns maxEdits + 1 when the words are further apart.</summary>
    private static int EditDistance(ReadOnlySpan<char> a, string b, int maxEdits)
    {
        int n = a.Length, m = b.Length;
        if (n > MaxWordLength || m > MaxWordLength) return maxEdits + 1;
        Span<int> prev2 = stackalloc int[MaxWordLength + 1];
        Span<int> prev = stackalloc int[MaxWordLength + 1];
        Span<int> cur = stackalloc int[MaxWordLength + 1];
        for (int j = 0; j <= m; j++) prev[j] = j;
        for (int i = 1; i <= n; i++)
        {
            cur[0] = i;
            int rowMin = cur[0];
            for (int j = 1; j <= m; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int v = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, prev2[j - 2] + 1);
                cur[j] = v;
                if (v < rowMin) rowMin = v;
            }
            if (rowMin > maxEdits) return maxEdits + 1;
            prev.CopyTo(prev2);
            cur.CopyTo(prev);
        }
        return prev[m];
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '\'';

    /// <summary>Lower case, no apostrophes, and a simple plural stem ("pickaxes" -> "pickaxe", "berries" -> "berry").</summary>
    private static int Normalize(ReadOnlySpan<char> raw, Span<char> dest)
    {
        int len = 0;
        for (int i = 0; i < raw.Length && len < dest.Length; i++)
        {
            char c = raw[i];
            if (c == '\'') continue;
            dest[len++] = char.ToLowerInvariant(c);
        }
        if (len > 4 && dest[len - 1] == 's' && dest[len - 2] == 'e' && dest[len - 3] == 'i')
        {
            dest[len - 3] = 'y';
            len -= 2;
        }
        else if (len > 3 && dest[len - 1] == 's' && dest[len - 2] != 's')
        {
            len--;
        }
        return len;
    }

    private static ulong Hash(ReadOnlySpan<char> word)
    {
        ulong h = 14695981039346656037UL; // FNV-1a 64-bit offset basis
        for (int i = 0; i < word.Length; i++)
        {
            h ^= word[i];
            h *= 1099511628211UL; // FNV-1a 64-bit prime
        }
        return h;
    }

    // ---------------------------------------------------------------- build helpers

    private int AddWord(string word)
    {
        Span<char> buffer = stackalloc char[MaxWordLength];
        int len = Normalize(word.AsSpan(), buffer);
        ulong hash = Hash(buffer[..len]);
        if (_vocabByHash.TryGetValue(hash, out int id)) return id;
        id = _vocab.Count;
        string norm = new string(buffer[..len]);
        _vocab.Add(norm);
        _isStop.Add(false);
        _numberValue.Add(NoNumber);
        _vocabByHash[hash] = id;
        _fuzzyWords.Add(norm);
        _fuzzyTargets.Add(id);
        return id;
    }

    private void AddRewrite(string from, string to)
    {
        int target = AddWord(to);
        Span<char> buffer = stackalloc char[MaxWordLength];
        int len = Normalize(from.AsSpan(), buffer);
        _vocabByHash[Hash(buffer[..len])] = target;
        _fuzzyWords.Add(new string(buffer[..len]));
        _fuzzyTargets.Add(target);
    }

    private List<int> WordsOf(string phrase)
    {
        var ids = new List<int>();
        foreach (string w in SplitWords(phrase)) ids.Add(AddWord(w));
        return ids;
    }

    private void AddPhrases(PhraseKind kind, byte value, string[] phrases)
    {
        foreach (string phrase in phrases)
        {
            List<int> ids = WordsOf(phrase);
            if (ids.Count == 0) continue;
            _phraseTokens.Add(ids.ToArray());
            _phraseKinds.Add(kind);
            _phraseValues.Add(value);
        }
    }

    private int AddEntry(VoiceEntityKind kind, ushort id, VoiceSide side, string lookupName, string key, string display)
    {
        int e = _entries.Count;
        _entries.Add(new Entry(kind, id, side, key, display));
        _entryByKindKey[$"{kind}:{lookupName}"] = e;
        return e;
    }

    private void AddAlias(int entry, string name)
    {
        var ids = new List<int>();
        foreach (string w in SplitWords(name))
        {
            int id = AddWord(w);
            if (!_isStop[id] && !ids.Contains(id)) ids.Add(id);
        }
        if (ids.Count == 0) return;
        if (!_aliasSeen.Add($"{entry}:{string.Join(',', ids)}")) return;
        _aliasEntry.Add(entry);
        _aliasStart.Add(_aliasTokens.Count);
        _aliasCount.Add(ids.Count);
        _aliasTokens.AddRange(ids);
    }

    private int FindOrAddTableEntry(string kind, string key, int lineNumber)
    {
        VoiceEntityKind entityKind = kind switch
        {
            "item" => VoiceEntityKind.Item,
            "material" => VoiceEntityKind.Material,
            "bodypart" => VoiceEntityKind.BodyPart,
            "blueprint" => VoiceEntityKind.Blueprint,
            "place" => VoiceEntityKind.Place,
            _ => VoiceEntityKind.Actor
        };
        if (_entryByKindKey.TryGetValue($"{entityKind}:{key}", out int e)) return e;
        switch (entityKind)
        {
            case VoiceEntityKind.Place:
                e = AddEntry(VoiceEntityKind.Place, (ushort)_placeCount++, VoiceSide.None, key, key, TitleCase(key.Replace('_', ' ')));
                AddAlias(e, key.Replace('_', ' '));
                return e;
            case VoiceEntityKind.Actor:
                VoiceActor actor = ParseEnum<VoiceActor>(key, lineNumber - 1);
                e = AddEntry(VoiceEntityKind.Actor, (ushort)actor, VoiceSide.None, key, actor.ToString(), SplitCamelCase(actor.ToString()));
                AddAlias(e, SplitCamelCase(actor.ToString()));
                return e;
            default:
                throw new FormatException($"Synonym table line {lineNumber}: no {kind} with the key '{key}' is in the game registry. Check the spelling of the key.");
        }
    }

    private void Seal()
    {
        int entryCount = _entries.Count;
        var documentFrequency = new int[_vocab.Count];
        var lastEntry = new int[_vocab.Count];
        Array.Fill(lastEntry, -1);
        for (int a = 0; a < _aliasEntry.Count; a++)
        {
            int e = _aliasEntry[a];
            for (int k = _aliasStart[a]; k < _aliasStart[a] + _aliasCount[a]; k++)
            {
                int v = _aliasTokens[k];
                if (lastEntry[v] == e) continue;
                lastEntry[v] = e;
                documentFrequency[v]++;
            }
        }
        _weight = new float[_vocab.Count];
        for (int v = 0; v < _vocab.Count; v++)
        {
            // Inverse document frequency: a rare word ("granite") tells more than a common word ("rock").
            _weight[v] = MathF.Log(1.0f + (float)entryCount / Math.Max(1, documentFrequency[v]));
        }
        _entryScore = new float[entryCount];
        _entryAlias = new int[entryCount];
    }

    private static IEnumerable<string> SplitWords(string phrase)
    {
        var sb = new StringBuilder();
        foreach (char c in phrase)
        {
            if (IsWordChar(c))
            {
                sb.Append(c);
            }
            else if (sb.Length > 0)
            {
                yield return sb.ToString();
                sb.Clear();
            }
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    private static string SplitCamelCase(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]))) sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string TitleCase(string text)
    {
        var chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (i == 0 || chars[i - 1] == ' ') chars[i] = char.ToUpperInvariant(chars[i]);
        }
        return new string(chars);
    }

    private static T ParseEnum<T>(string key, int lineIndex) where T : struct, Enum =>
        Enum.TryParse(key, ignoreCase: true, out T value)
            ? value
            : throw new FormatException($"Synonym table line {lineIndex + 1}: '{key}' is not a {typeof(T).Name}. Use one of: {string.Join(", ", Enum.GetNames<T>())}.");
}
