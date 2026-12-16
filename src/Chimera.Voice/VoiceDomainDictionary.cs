using System;
using System.Collections.Generic;
using System.Text;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Voice;

/// <summary>Domain category for a normalized Chimera term.</summary>
public enum VoiceDomainCategory : byte
{
    None = 0,
    Material = 1,
    Item = 2,
    Anatomy = 3
}

/// <summary>Immutable dictionary entry mapping a domain alias to its canonical Chimera term.</summary>
public readonly record struct VoiceDomainEntry(VoiceDomainCategory Category, ushort Id, string CanonicalTerm);

/// <summary>
/// Pure-C# domain dictionary indexing canonical materials (<see cref="MaterialRegistry.AllMaterials"/>),
/// item archetypes (<see cref="SimItemArchetypeRegistry.AllArchetypes"/>), and anatomical body parts / tissues
/// (<see cref="DfBodyPartAnatomy"/>, <see cref="DfTissueType"/>, <see cref="PawnBodyPartIndex"/>).
/// Built once; all steady-state lookups on <see cref="ReadOnlySpan{T}"/> allocate 0 bytes.
/// </summary>
public sealed class VoiceDomainDictionary
{
    private readonly List<string> _aliases = new();
    private readonly List<VoiceDomainEntry> _entries = new();
    private readonly List<int> _nextInBucket = new();
    private readonly Dictionary<ulong, int> _buckets = new();

    private readonly List<string> _normKeys = new();
    private readonly List<string> _normValues = new();
    private readonly List<int> _normNext = new();
    private readonly Dictionary<ulong, int> _normBuckets = new();

    public static VoiceDomainDictionary Default { get; } = BuildDefault();

    public int MaterialCount { get; private set; }
    public int ItemCount { get; private set; }
    public int AnatomyCount { get; private set; }
    public int EntryCount { get; private set; }
    public int NormalizationRuleCount => _normKeys.Count;

    private VoiceDomainDictionary()
    {
    }

    /// <summary>
    /// Looks up a single-word or space-separated multi-word domain term without heap allocations.
    /// Matching is case-insensitive and ignores underscores/hyphens.
    /// </summary>
    public bool TryLookup(ReadOnlySpan<char> term, out VoiceDomainEntry entry)
    {
        if (term.IsEmpty)
        {
            entry = default;
            return false;
        }

        ulong hash = HashNormalized(term);
        if (_buckets.TryGetValue(hash, out int idx))
        {
            while (idx >= 0)
            {
                if (EqualsNormalized(term, _aliases[idx]))
                {
                    entry = _entries[idx];
                    return true;
                }
                idx = _nextInBucket[idx];
            }
        }

        entry = default;
        return false;
    }

    /// <summary>
    /// Normalizes a single token against the domain dictionary without heap allocations.
    /// </summary>
    public bool TryNormalizeToken(ReadOnlySpan<char> token, out ReadOnlySpan<char> canonical)
    {
        if (token.IsEmpty)
        {
            canonical = default;
            return false;
        }

        ulong hash = HashNormalized(token);
        if (_normBuckets.TryGetValue(hash, out int idx))
        {
            while (idx >= 0)
            {
                if (EqualsNormalized(token, _normKeys[idx]))
                {
                    canonical = _normValues[idx].AsSpan();
                    return true;
                }
                idx = _normNext[idx];
            }
        }

        canonical = default;
        return false;
    }

    /// <summary>
    /// Normalizes a two-token sequence (separated by a single space) without heap allocations.
    /// </summary>
    public bool TryNormalizePair(ReadOnlySpan<char> first, ReadOnlySpan<char> second, out ReadOnlySpan<char> canonical)
    {
        if (first.IsEmpty || second.IsEmpty)
        {
            canonical = default;
            return false;
        }

        ulong hash = HashNormalizedPair(first, second);
        if (_normBuckets.TryGetValue(hash, out int idx))
        {
            while (idx >= 0)
            {
                if (EqualsNormalizedPair(first, second, _normKeys[idx]))
                {
                    canonical = _normValues[idx].AsSpan();
                    return true;
                }
                idx = _normNext[idx];
            }
        }

        canonical = default;
        return false;
    }

    private static VoiceDomainDictionary BuildDefault()
    {
        var dict = new VoiceDomainDictionary();

        // 1. Index Materials from MaterialRegistry.AllMaterials
        foreach (var mat in MaterialRegistry.AllMaterials)
        {
            dict.MaterialCount++;
            dict.EntryCount++;

            string display = MaterialRegistry.GetMaterialName(mat.Id).ToLowerInvariant();
            string enumName = mat.Id.ToString();
            string spacedEnum = SplitCamelCase(enumName).ToLowerInvariant();
            string joinedEnum = enumName.ToLowerInvariant();

            var entry = new VoiceDomainEntry(VoiceDomainCategory.Material, (ushort)mat.Id, display);
            dict.AddEntryAlias(display, entry);
            dict.AddEntryAlias(spacedEnum, entry);
            dict.AddEntryAlias(joinedEnum, entry);

            dict.AddNormalization(display, display);
            dict.AddNormalization(spacedEnum, display);
            dict.AddNormalization(joinedEnum, display);

            // Plural forms for single-word materials that safely stem with trailing 's'
            if (!display.Contains(' ') && !display.EndsWith('s') && display.Length > 3)
            {
                if (display.EndsWith('y') && !display.EndsWith("ay") && !display.EndsWith("ey"))
                {
                    string pluralIes = string.Concat(display.AsSpan(0, display.Length - 1), "ies");
                    dict.AddEntryAlias(pluralIes, entry);
                    dict.AddNormalization(pluralIes, display);
                }
                else
                {
                    string pluralS = display + "s";
                    dict.AddEntryAlias(pluralS, entry);
                    dict.AddNormalization(pluralS, display);
                }
            }
        }

        // 2. Index Items from SimItemArchetypeRegistry.AllArchetypes
        foreach (var item in SimItemArchetypeRegistry.AllArchetypes)
        {
            dict.ItemCount++;
            dict.EntryCount++;

            string canonicalKey = SimItemArchetypeRegistry.GetCanonicalKey(item.ArchetypeId);
            string canonicalSpaced = canonicalKey.Replace('_', ' ').ToLowerInvariant();
            string enumName = item.ArchetypeId.ToString();
            string spacedEnum = SplitCamelCase(enumName).ToLowerInvariant();
            string joinedEnum = enumName.ToLowerInvariant();
            string joinedKey = canonicalKey.Replace("_", string.Empty).ToLowerInvariant();

            var entry = new VoiceDomainEntry(VoiceDomainCategory.Item, (ushort)item.ArchetypeId, canonicalSpaced);
            dict.AddEntryAlias(canonicalSpaced, entry);
            dict.AddEntryAlias(canonicalKey, entry);
            dict.AddEntryAlias(spacedEnum, entry);
            dict.AddEntryAlias(joinedEnum, entry);
            dict.AddEntryAlias(joinedKey, entry);

            dict.AddNormalization(canonicalSpaced, canonicalSpaced);
            dict.AddNormalization(canonicalKey, canonicalSpaced);
            dict.AddNormalization(joinedEnum, canonicalSpaced);
            dict.AddNormalization(joinedKey, canonicalSpaced);
            if (!spacedEnum.Equals(canonicalSpaced, StringComparison.Ordinal))
            {
                dict.AddNormalization(spacedEnum, canonicalSpaced);
            }
        }

        // 3. Index Anatomy & Tissue Layers from Chimera.Core.Macro.Anatomy (DfBodyPartAnatomy / DfTissueType)
        //    and Chimera.Core.Micro.Anatomy (PawnBodyPartIndex)
        foreach (DfTissueType tissue in Enum.GetValues<DfTissueType>())
        {
            dict.AnatomyCount++;
            dict.EntryCount++;

            string name = tissue.ToString().ToLowerInvariant();
            ushort tissueId = (ushort)(1000 + (byte)tissue);
            var entry = new VoiceDomainEntry(VoiceDomainCategory.Anatomy, tissueId, name);
            dict.AddEntryAlias(name, entry);
            dict.AddNormalization(name, name);

            if (name == "artery")
            {
                dict.AddEntryAlias("arteries", entry);
                dict.AddNormalization("arteries", name);
            }
            else if (!name.EndsWith('s') && name.Length > 3)
            {
                string plural = name + "s";
                dict.AddEntryAlias(plural, entry);
                dict.AddNormalization(plural, name);
            }
        }

        // DfBodyPartAnatomy structural/physiological concepts (Appendage, Limb, Sensory, Grasper, Amputated, Hemorrhage)
        RegisterAnatomyConcept(dict, 1100, "limb", "limbs");
        RegisterAnatomyConcept(dict, 1101, "appendage", "appendages");
        RegisterAnatomyConcept(dict, 1102, "cartilage", "cartilages");
        RegisterAnatomyConcept(dict, 1103, "hemorrhage", "bleed", "bleeding");
        RegisterAnatomyConcept(dict, 1104, "amputated", "severed");
        RegisterAnatomyConcept(dict, 1105, "grasper", "graspers");
        RegisterAnatomyConcept(dict, 1106, "sensory", "sensory organ");

        for (int p = 0; p < (int)PawnBodyPartIndex.Count; p++)
        {
            dict.AnatomyCount++;
            dict.EntryCount++;

            var part = (PawnBodyPartIndex)p;
            string enumName = part.ToString();
            string spaced = SplitCamelCase(enumName).ToLowerInvariant();
            string joined = enumName.ToLowerInvariant();
            string underscored = spaced.Replace(' ', '_');

            var entry = new VoiceDomainEntry(VoiceDomainCategory.Anatomy, (ushort)p, spaced);
            dict.AddEntryAlias(spaced, entry);
            dict.AddEntryAlias(joined, entry);
            dict.AddEntryAlias(underscored, entry);

            dict.AddNormalization(spaced, spaced);
            dict.AddNormalization(joined, spaced);
            dict.AddNormalization(underscored, spaced);

            if (!spaced.Contains(' ') && !spaced.EndsWith('s'))
            {
                string plural = spaced + "s";
                dict.AddEntryAlias(plural, entry);
                dict.AddNormalization(plural, spaced);
            }
            else if (spaced.Contains(' '))
            {
                string plural = spaced + "s";
                if (spaced.EndsWith("foot", StringComparison.Ordinal))
                {
                    plural = string.Concat(spaced.AsSpan(0, spaced.Length - 4), "feet");
                }
                dict.AddEntryAlias(plural, entry);
                dict.AddNormalization(plural, spaced);
            }
        }

        // 4. Common STT / compound / spelling normalizations anchored to registry items & anatomy
        dict.AddNormalization("pickax", "pickaxe");
        dict.AddNormalization("pickaxes", "pickaxe");
        dict.AddNormalization("pick axe", "pickaxe");
        dict.AddNormalization("pick ax", "pickaxe");

        dict.AddNormalization("battle axe", "battleaxe");
        dict.AddNormalization("battleaxes", "battleaxe");
        dict.AddNormalization("war hammer", "warhammer");
        dict.AddNormalization("warhammers", "warhammer");
        dict.AddNormalization("cross bow", "crossbow");
        dict.AddNormalization("crossbows", "crossbow");
        dict.AddNormalization("back pack", "backpack");
        dict.AddNormalization("backpacks", "backpack");

        dict.AddNormalization("swords", "sword");
        dict.AddNormalization("daggers", "dagger");
        dict.AddNormalization("shields", "shield");
        dict.AddNormalization("spears", "spear");
        dict.AddNormalization("shovels", "shovel");
        dict.AddNormalization("spades", "spade");
        dict.AddNormalization("torches", "torch");
        dict.AddNormalization("lanterns", "lantern");
        dict.AddNormalization("buckets", "bucket");
        dict.AddNormalization("poultices", "poultice");
        dict.AddNormalization("crucibles", "crucible");
        dict.AddNormalization("scalpels", "scalpel");
        dict.AddNormalization("hammers", "hammer");
        dict.AddNormalization("plump helmets", "plump helmet");
        dict.AddNormalization("granite blocks", "granite block");
        dict.AddNormalization("basalt blocks", "basalt block");
        dict.AddNormalization("limestone blocks", "limestone block");

        dict.AddNormalization("rib cage", "ribcage");
        dict.AddNormalization("ribs", "ribcage");
        dict.AddNormalization("rib", "ribcage");
        dict.AddNormalization("guts", "stomach");
        dict.AddNormalization("gut", "stomach");
        dict.AddNormalization("tummy", "stomach");
        dict.AddNormalization("cranium", "skull");
        dict.AddNormalization("ears", "ear");
        dict.AddNormalization("eyes", "eye");
        dict.AddNormalization("lungs", "lung");
        dict.AddNormalization("kidneys", "kidney");
        dict.AddNormalization("arms", "arm");
        dict.AddNormalization("hands", "hand");
        dict.AddNormalization("legs", "leg");
        dict.AddNormalization("feet", "foot");
        dict.AddNormalization("clavicles", "clavicle");
        dict.AddNormalization("teeth", "tooth");

        return dict;
    }

    private static void RegisterAnatomyConcept(VoiceDomainDictionary dict, ushort id, string canonical, params string[] aliases)
    {
        var entry = new VoiceDomainEntry(VoiceDomainCategory.Anatomy, id, canonical);
        dict.AddEntryAlias(canonical, entry);
        dict.AddNormalization(canonical, canonical);
        foreach (string alias in aliases)
        {
            dict.AddEntryAlias(alias, entry);
            dict.AddNormalization(alias, canonical);
        }
    }

    private void AddEntryAlias(string alias, VoiceDomainEntry entry)
    {
        string normalizedKey = CanonicalizeStorageKey(alias);
        if (normalizedKey.Length == 0) return;

        ulong hash = HashNormalized(normalizedKey.AsSpan());
        if (_buckets.TryGetValue(hash, out int existing))
        {
            int cur = existing;
            while (cur >= 0)
            {
                if (_aliases[cur].Equals(normalizedKey, StringComparison.Ordinal)) return;
                cur = _nextInBucket[cur];
            }
        }
        else
        {
            existing = -1;
        }

        int newIdx = _aliases.Count;
        _aliases.Add(normalizedKey);
        _entries.Add(entry);
        _nextInBucket.Add(existing);
        _buckets[hash] = newIdx;
    }

    private void AddNormalization(string alias, string canonical)
    {
        string normalizedKey = CanonicalizeStorageKey(alias);
        if (normalizedKey.Length == 0) return;

        ulong hash = HashNormalized(normalizedKey.AsSpan());
        if (_normBuckets.TryGetValue(hash, out int existing))
        {
            int cur = existing;
            while (cur >= 0)
            {
                if (_normKeys[cur].Equals(normalizedKey, StringComparison.Ordinal)) return;
                cur = _normNext[cur];
            }
        }
        else
        {
            existing = -1;
        }

        int newIdx = _normKeys.Count;
        _normKeys.Add(normalizedKey);
        _normValues.Add(canonical);
        _normNext.Add(existing);
        _normBuckets[hash] = newIdx;
    }

    private static string CanonicalizeStorageKey(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        bool prevSpace = true;
        foreach (char c in raw)
        {
            char mapped = c is '_' or '-' ? ' ' : char.ToLowerInvariant(c);
            if (mapped == ' ')
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else if (char.IsLetterOrDigit(mapped))
            {
                sb.Append(mapped);
                prevSpace = false;
            }
        }
        if (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
        return sb.ToString();
    }

    private static ulong HashNormalized(ReadOnlySpan<char> term)
    {
        term = TrimEdgeSeparators(term);
        ulong h = 14695981039346656037UL;
        bool prevSpace = true;
        for (int i = 0; i < term.Length; i++)
        {
            char c = term[i];
            if (c is '_' or '-' or ' ')
            {
                if (!prevSpace)
                {
                    h = StepHash(h, ' ');
                    prevSpace = true;
                }
                continue;
            }
            if (!char.IsLetterOrDigit(c)) continue;
            h = StepHash(h, char.ToLowerInvariant(c));
            prevSpace = false;
        }
        return h;
    }

    private static ReadOnlySpan<char> TrimEdgeSeparators(ReadOnlySpan<char> span)
    {
        int start = 0;
        int end = span.Length;
        while (start < end && !char.IsLetterOrDigit(span[start])) start++;
        while (end > start && !char.IsLetterOrDigit(span[end - 1])) end--;
        return span[start..end];
    }

    private static ulong HashNormalizedPair(ReadOnlySpan<char> first, ReadOnlySpan<char> second)
    {
        ulong h = 14695981039346656037UL;
        for (int i = 0; i < first.Length; i++)
        {
            char c = first[i];
            if (char.IsLetterOrDigit(c)) h = StepHash(h, char.ToLowerInvariant(c));
        }
        h = StepHash(h, ' ');
        for (int i = 0; i < second.Length; i++)
        {
            char c = second[i];
            if (char.IsLetterOrDigit(c)) h = StepHash(h, char.ToLowerInvariant(c));
        }
        return h;
    }

    private static bool EqualsNormalized(ReadOnlySpan<char> input, string stored)
    {
        input = TrimEdgeSeparators(input);
        int j = 0;
        bool prevSpace = true;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (c is '_' or '-' or ' ')
            {
                if (!prevSpace)
                {
                    if (j >= stored.Length || stored[j] != ' ') return false;
                    j++;
                    prevSpace = true;
                }
                continue;
            }
            if (!char.IsLetterOrDigit(c)) continue;
            if (j >= stored.Length || char.ToLowerInvariant(c) != stored[j]) return false;
            j++;
            prevSpace = false;
        }
        return j == stored.Length;
    }

    private static bool EqualsNormalizedPair(ReadOnlySpan<char> first, ReadOnlySpan<char> second, string stored)
    {
        int j = 0;
        for (int i = 0; i < first.Length; i++)
        {
            char c = first[i];
            if (!char.IsLetterOrDigit(c)) continue;
            if (j >= stored.Length || char.ToLowerInvariant(c) != stored[j]) return false;
            j++;
        }
        if (j >= stored.Length || stored[j] != ' ') return false;
        j++;
        for (int i = 0; i < second.Length; i++)
        {
            char c = second[i];
            if (!char.IsLetterOrDigit(c)) continue;
            if (j >= stored.Length || char.ToLowerInvariant(c) != stored[j]) return false;
            j++;
        }
        return j == stored.Length;
    }

    private static ulong StepHash(ulong h, char c)
    {
        h ^= c;
        h *= 1099511628211UL;
        return h;
    }

    private static string SplitCamelCase(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (i > 0 && char.IsUpper(c) && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
            {
                sb.Append(' ');
            }
            sb.Append(c);
        }
        return sb.ToString();
    }
}
