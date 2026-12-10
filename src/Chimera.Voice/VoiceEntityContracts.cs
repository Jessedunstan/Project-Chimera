using Chimera.Core.MathEngine;

namespace Chimera.Voice;

/// <summary>The kind of game thing that a spoken phrase names.</summary>
public enum VoiceEntityKind : byte
{
    None = 0,
    Item = 1,      // Id = SimItemArchetypeId
    Material = 2,  // Id = MaterialId
    BodyPart = 3,  // Id = PawnBodyPartIndex
    Blueprint = 4, // Id = index in BlueprintCatalog.AllBlueprints
    Place = 5,     // Id = place number in the synonym table; the key is a /teleport destination
    Actor = 6      // Id = VoiceActor
}

/// <summary>Bit masks of <see cref="VoiceEntityKind"/>, to prefer some kinds for a verb.</summary>
public static class VoiceKindMask
{
    public const uint All = 0;
    public const uint Item = 1u << (int)VoiceEntityKind.Item;
    public const uint Material = 1u << (int)VoiceEntityKind.Material;
    public const uint BodyPart = 1u << (int)VoiceEntityKind.BodyPart;
    public const uint Blueprint = 1u << (int)VoiceEntityKind.Blueprint;
    public const uint Place = 1u << (int)VoiceEntityKind.Place;
    public const uint Actor = 1u << (int)VoiceEntityKind.Actor;

    public static bool Allows(uint mask, VoiceEntityKind kind) => mask == All || (mask & (1u << (int)kind)) != 0;
}

/// <summary>The actors that the game already names.</summary>
public enum VoiceActor : ushort
{
    Hero = 0,
    Colonist = 1,
    Elf = 2,
    ForgottenBeast = 3,
    Troglodyte = 4
}

/// <summary>A state word that changes a body part or an item, for example "severed ear".</summary>
public enum VoiceEntityState : byte
{
    None = 0,
    Severed = 1,
    Broken = 2,
    Bleeding = 3,
    Burned = 4
}

/// <summary>A side word for a paired body part.</summary>
public enum VoiceSide : byte
{
    None = 0,
    Left = 1,
    Right = 2
}

/// <summary>The class of action that a sentence asks for.</summary>
public enum VoiceVerbClass : byte
{
    Unknown = 0,
    Go = 1,
    Equip = 2,
    Give = 3,
    Dig = 4,
    Build = 5,
    Tell = 6,
    Status = 7,
    Pledge = 8 // ask a companion for the oath (MainWorld.Companions.cs)
}

/// <summary>A typed reference to one game thing, with the resolver confidence (0 to 1).</summary>
public readonly record struct VoiceEntityRef(VoiceEntityKind Kind, ushort Id, int EntryIndex, float Confidence)
{
    public bool IsNone => Kind == VoiceEntityKind.None;
}

/// <summary>The result of one resolver lookup. The ranked candidates are in the span that the caller gives.</summary>
public readonly record struct VoiceResolveResult(int CandidateCount, bool IsAmbiguous, VoiceEntityState State, VoiceSide Side)
{
    public bool IsMiss => CandidateCount == 0;
}

/// <summary>Tuning values of the resolver. They come from sliders 720 to 724.</summary>
public readonly struct VoiceResolverSettings
{
    /// <summary>Candidates with a score in this distance of the best score are a tie, and the resolver asks back.</summary>
    public float AmbiguityMargin { get; }
    /// <summary>A best score below this value is not sure, and the resolver asks back.</summary>
    public float MinimumConfidence { get; }
    /// <summary>Score lost for each typing error (edit) in a word.</summary>
    public float TypoPenaltyPerEdit { get; }
    /// <summary>One typing error is accepted for each this many characters of a word.</summary>
    public float CharactersPerTypoEdit { get; }
    /// <summary>Part of the score that comes from how much of the spoken phrase a name uses.</summary>
    public float QueryCoverageWeight { get; }

    public VoiceResolverSettings(float ambiguityMargin, float minimumConfidence, float typoPenaltyPerEdit, float charactersPerTypoEdit, float queryCoverageWeight)
    {
        AmbiguityMargin = ambiguityMargin;
        MinimumConfidence = minimumConfidence;
        TypoPenaltyPerEdit = typoPenaltyPerEdit;
        CharactersPerTypoEdit = charactersPerTypoEdit;
        QueryCoverageWeight = queryCoverageWeight;
    }

    public static VoiceResolverSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new VoiceResolverSettings(
            bank.GetSliderValue(SliderId.VoiceAmbiguityMargin),
            bank.GetSliderValue(SliderId.VoiceMinimumConfidence),
            bank.GetSliderValue(SliderId.VoiceTypoPenaltyPerEdit),
            bank.GetSliderValue(SliderId.VoiceCharactersPerTypoEdit),
            bank.GetSliderValue(SliderId.VoiceQueryCoverageWeight));
    }
}
