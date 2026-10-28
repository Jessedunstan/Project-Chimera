using System;

namespace Chimera.Core.Micro.SocialWeb;

[Flags]
public enum SocialRelationshipKind : ushort
{
    None = 0,
    Acquaintance = 1 << 0,
    Friend = 1 << 1,
    Rival = 1 << 2,
    Nemesis = 1 << 3,
    Lover = 1 << 4,
    Fiance = 1 << 5,
    Spouse = 1 << 6,
    ExSpouse = 1 << 7,
    Parent = 1 << 8,
    Child = 1 << 9,
    Sibling = 1 << 10
}

/// <summary>
/// Blittable unmanaged record tracking pairwise social dynamics between two entities.
/// Zero GC allocations.
/// </summary>
public struct SocialRelationshipRecord
{
    public ulong TargetEntityId;
    public float BaseOpinion;                  // [-100.0, 100.0]
    public float RomanceAttraction;             // [0.0, 1.0] Physical & chemical attraction
    public float IdeologicalCompatibility;      // [-1.0, 1.0] Dogmatic alignment
    public float PersonalityCompatibility;      // [-1.0, 1.0] Complementary traits
    public ushort ChitchatCount;
    public ushort DeepTalkCount;
    public ushort InsultCount;
    public ulong LastInteractionTick;
    public SocialRelationshipKind Relationship;

    public static SocialRelationshipRecord Create(ulong targetId) => new()
    {
        TargetEntityId = targetId,
        BaseOpinion = 0.0f,
        RomanceAttraction = 0.50f,
        IdeologicalCompatibility = 0.0f,
        PersonalityCompatibility = 0.0f,
        ChitchatCount = 0,
        DeepTalkCount = 0,
        InsultCount = 0,
        LastInteractionTick = 0,
        Relationship = SocialRelationshipKind.Acquaintance
    };

    public readonly bool IsKin => (Relationship & (SocialRelationshipKind.Parent | SocialRelationshipKind.Child | SocialRelationshipKind.Sibling)) != 0;
    public readonly bool IsRomanticPartner => (Relationship & (SocialRelationshipKind.Lover | SocialRelationshipKind.Fiance | SocialRelationshipKind.Spouse)) != 0;
}
