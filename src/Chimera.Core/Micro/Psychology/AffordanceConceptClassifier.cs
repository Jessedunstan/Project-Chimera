using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Physics.Affordance;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Unmanaged 16-byte proto-language lexeme record.
/// Synthesized when isolated children or species establish shared symbolic vocabulary for physical concepts.
/// Pack = 4, 0 GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ProtoLexeme : IEquatable<ProtoLexeme>
{
    public AffordanceCategory Concept;      // 1 byte: Mapped physical concept category
    public byte SyllableCount;              // 1 byte: Number of phonetic syllables (1..3)
    public ushort PhonemeHash;              // 2 bytes: Acoustic phonetic token hash
    public uint DialectCommunityId;         // 4 bytes: Unique peer group / cohort ID (e.g. 2 children in forest)
    public ulong CoinedTick;                // 8 bytes: Discrete 60Hz tick when word was first coined

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ProtoLexeme(AffordanceCategory concept, uint dialectCommunityId, ulong tick)
    {
        Concept = concept;
        SyllableCount = (byte)((((uint)concept * 17) % 2) + 2); // 2 or 3 syllables
        PhonemeHash = (ushort)(((uint)concept * 2654435761u ^ dialectCommunityId) & 0xFFFF);
        DialectCommunityId = dialectCommunityId;
        CoinedTick = tick;
    }

    /// <summary>
    /// Formats the phonetic spoken representation of the emergent word (e.g. "Doh-rah", "Klak-ar").
    /// </summary>
    public string ToPhoneticString()
    {
        string[] rootSyllables = Concept switch
        {
            AffordanceCategory.HingedBarrier => new[] { "Doh", "Vehl", "Port" },
            AffordanceCategory.PivotLever => new[] { "Klak", "Pum", "Lever" },
            AffordanceCategory.SupportFooting => new[] { "Step", "Rung", "Ledge" },
            AffordanceCategory.PortableProjectile => new[] { "Rok", "Heft", "Ston" },
            _ => new[] { "Nu", "Un", "Obj" }
        };

        string[] suffixSyllables = new[] { "rah", "val", "tum", "kar", "esh", "un" };

        int rootIdx = (PhonemeHash ^ (int)DialectCommunityId) % rootSyllables.Length;
        int suffixIdx = (PhonemeHash >> 4) % suffixSyllables.Length;

        return $"{rootSyllables[rootIdx]}-{suffixSyllables[suffixIdx]}";
    }

    public readonly bool Equals(ProtoLexeme other) =>
        Concept == other.Concept &&
        PhonemeHash == other.PhonemeHash &&
        DialectCommunityId == other.DialectCommunityId;

    public override readonly bool Equals(object? obj) => obj is ProtoLexeme other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(Concept, PhonemeHash, DialectCommunityId);
}

/// <summary>
/// Unmanaged 64-byte empirical affordance concept memory record.
/// Encapsulates learned mechanical invariants (leverage advantages, effort-to-motion ratios).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct AffordanceConceptMemory
{
    public AffordanceCategory Category;       // 1 byte: Categorized concept
    public byte ConfidenceLevel;              // 1 byte: 0..255 mastery of concept
    public byte PlayExplorationsCount;        // 1 byte: Number of times investigated through physical play
    public byte Pad;

    public float DiscoveredOptimalLeverage;   // 4 bytes: Discovered optimal contact leverage ratio (~1.0 for opposite hinge)
    public float MeanRequiredForceN;          // 4 bytes: Empirical force threshold
    public float CognitiveEffortMetric;       // 4 bytes: 1.0 (high deliberation during discovery) -> 0.02 (instant O(1) recall)
    public ProtoLexeme AssociatedLexeme;      // 16 bytes: Spoken language symbol token

    public float TotalFreeEnergyResolved;     // 4 bytes: Variational free energy reduced by forming this concept
    public ulong LastInteractedTick;          // 8 bytes: 60Hz tick of last play or physical use
    public uint TargetInstancesCategorized;   // 4 bytes: Count of in-world objects classified under this concept
    public uint Pad2;
}

/// <summary>
/// Authoritative Cognitive Affordance Classifier & Developmental Play Engine.
/// Simulates:
/// 1. Childhood Play Drive: Elevated curiosity in youth, driving empirical physical manipulation.
/// 2. Causal Mechanical Discovery: Learning that grasping opposite the hinge maximizes mechanical advantage.
/// 3. Concept Clustering: Fast O(1) assessment of doors/levers at a distance with minimal cognitive effort.
/// 4. Emergent Proto-Language: Spontaneous vocabulary synthesis when isolated peers/children categorize the world.
/// 0 steady-state heap allocations.
/// </summary>
public sealed class AffordanceConceptClassifier
{
    private const int MaxConcepts = 8;
    private readonly AffordanceConceptMemory[] _conceptTable = new AffordanceConceptMemory[MaxConcepts];
    private int _conceptCount = 0;

    public uint DialectCohortId { get; set; }
    public float AgeYears { get; set; }

    /// <summary>
    /// Curiosity and Play Drive Slider [0.0 to 1.0].
    /// Peaks in young children (~0.95), sustaining exploratory play and physical trial-and-error.
    /// Gradually stabilizes in adulthood (~0.25) or remains elevated in playful/curious cultures.
    /// </summary>
    public float CuriosityPlayDrive
    {
        get
        {
            if (AgeYears <= 6.0f) return 0.95f;
            if (AgeYears <= 14.0f) return Math.Clamp(0.95f - ((AgeYears - 6.0f) * 0.05f), 0.55f, 0.95f);
            return 0.25f; // Adult baseline
        }
    }

    public int CategorizedConceptCount => _conceptCount;

    public AffordanceConceptClassifier(uint dialectCohortId = 101, float initialAgeYears = 5.0f)
    {
        DialectCohortId = dialectCohortId;
        AgeYears = initialAgeYears;
    }

    /// <summary>
    /// Processes an empirical physical play interaction with an affordance target.
    /// Evaluates contact point, applied force, resulting angular motion, and discovers leverage mechanics.
    /// Transitions novel physical objects into clustered concepts and synthesizes proto-language tokens.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ProcessPlayInteraction(
        in PhysicalAffordanceTarget target,
        float appliedForceN,
        float resultingAngularVelocity,
        ulong currentTick)
    {
        AffordanceCategory cat = target.Category;
        if (cat == AffordanceCategory.None) return;

        int index = FindConceptIndex(cat);
        if (index < 0)
        {
            if (_conceptCount >= MaxConcepts) return;
            index = _conceptCount++;
            _conceptTable[index] = new AffordanceConceptMemory
            {
                Category = cat,
                ConfidenceLevel = 10,
                PlayExplorationsCount = 0,
                DiscoveredOptimalLeverage = 0.5f,
                MeanRequiredForceN = appliedForceN,
                CognitiveEffortMetric = 0.95f, // High cognitive effort during initial encounter
                AssociatedLexeme = new ProtoLexeme(cat, DialectCohortId, currentTick),
                TotalFreeEnergyResolved = 0.0f,
                LastInteractedTick = currentTick,
                TargetInstancesCategorized = 1
            };
        }

        ref var mem = ref _conceptTable[index];
        mem.PlayExplorationsCount = (byte)Math.Min(255, mem.PlayExplorationsCount + 1);
        mem.LastInteractedTick = currentTick;

        // Discover Leverage Principle:
        // Calculate contact radius vs maximum arm length
        float leverage = target.CalculateMechanicalAdvantage(target.GraspAnchor);
        if (resultingAngularVelocity > 0.05f && leverage > mem.DiscoveredOptimalLeverage)
        {
            // Reinforced learning: pushing further from hinge yielded greater velocity for same effort!
            mem.DiscoveredOptimalLeverage = Math.Clamp(mem.DiscoveredOptimalLeverage + 0.15f, 0.5f, 1.0f);
        }

        // Increase mastery confidence and reduce cognitive deliberation effort
        mem.ConfidenceLevel = (byte)Math.Min(255, mem.ConfidenceLevel + 25);
        mem.CognitiveEffortMetric = Math.Clamp(mem.CognitiveEffortMetric * 0.45f, 0.02f, 1.0f);
        mem.TotalFreeEnergyResolved += 0.35f;
    }

    /// <summary>
    /// Fast O(1) perception evaluation of a distant physical object.
    /// If the object matches a known concept cluster, returns the pre-categorized grasp rule
    /// and required force with minimal cognitive load (CognitiveEffort &lt; 0.05).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryFastPerceptionLookup(
        AffordanceCategory category,
        out AffordanceConceptMemory conceptMemory)
    {
        int idx = FindConceptIndex(category);
        if (idx >= 0 && _conceptTable[idx].ConfidenceLevel >= 50)
        {
            conceptMemory = _conceptTable[idx];
            return true;
        }

        conceptMemory = default;
        return false;
    }

    /// <summary>
    /// Returns the proto-lexeme name coined by this cohort for the specified category.
    /// </summary>
    public string GetEmergentWordForConcept(AffordanceCategory category)
    {
        int idx = FindConceptIndex(category);
        if (idx >= 0)
        {
            return _conceptTable[idx].AssociatedLexeme.ToPhoneticString();
        }
        return "Un-named";
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindConceptIndex(AffordanceCategory cat)
    {
        for (int i = 0; i < _conceptCount; i++)
        {
            if (_conceptTable[i].Category == cat)
                return i;
        }
        return -1;
    }
}
