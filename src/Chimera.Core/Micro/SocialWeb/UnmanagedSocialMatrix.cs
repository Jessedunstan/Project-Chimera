using System;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Micro.SocialWeb;

/// <summary>
/// Fixed-capacity, zero-allocation social web managing an entity's relationships with peers.
/// Stores unmanaged contiguous struct records and evaluates dynamic opinions, romance chances,
/// and social fight triggers with zero heap churn.
/// </summary>
public sealed class UnmanagedSocialMatrix
{
    public const int MaxRelationships = 32;

    private readonly SocialRelationshipRecord[] _records = new SocialRelationshipRecord[MaxRelationships];
    private int _recordCount = 0;

    public int Count => _recordCount;

    public ReadOnlySpan<SocialRelationshipRecord> ActiveRecords => _records.AsSpan(0, _recordCount);

    /// <summary>
    /// Gets or creates a relationship record for a target entity.
    /// </summary>
    public ref SocialRelationshipRecord GetOrCreateRecord(ulong targetEntityId)
    {
        for (int i = 0; i < _recordCount; i++)
        {
            if (_records[i].TargetEntityId == targetEntityId)
            {
                return ref _records[i];
            }
        }

        if (_recordCount < MaxRelationships)
        {
            int index = _recordCount++;
            _records[index] = SocialRelationshipRecord.Create(targetEntityId);
            return ref _records[index];
        }

        // Pool overflow fallback: reuse slot 0
        _records[0] = SocialRelationshipRecord.Create(targetEntityId);
        return ref _records[0];
    }

    /// <summary>
    /// Evaluates net opinion towards a target entity [-100.0, +100.0] combining
    /// base relationship, ideological compatibility, chitchat saturation, and active thought memories.
    /// </summary>
    public float EvaluateOpinion(
        ulong targetEntityId,
        long currentTick,
        ThoughtMemoryPool? memoryPool,
        in TraitPsychologyProfile observerProfile)
    {
        int foundIndex = -1;
        for (int i = 0; i < _recordCount; i++)
        {
            if (_records[i].TargetEntityId == targetEntityId)
            {
                foundIndex = i;
                break;
            }
        }

        if (foundIndex < 0) return 0.0f;

        ref readonly var record = ref _records[foundIndex];
        float opinion = record.BaseOpinion;

        // Ideology compatibility contributes up to +/- 30
        opinion += record.IdeologicalCompatibility * 30.0f;

        // Personality compatibility contributes up to +/- 20
        opinion += record.PersonalityCompatibility * 20.0f;

        // Chitchat buffer: Diminishing returns after many chats (up to +20)
        float chitchatPoints = MathF.Min(20.0f, record.ChitchatCount * 0.66f);
        opinion += chitchatPoints;

        // Deep talk contributes up to +30
        float deepTalkPoints = MathF.Min(30.0f, record.DeepTalkCount * 10.0f);
        opinion += deepTalkPoints;

        // Insults subtract opinion
        float insultPenalty = record.InsultCount * 15.0f;
        // Neurotic pawns feel insults even more deeply
        if (observerProfile.Neuroticism > 0.50f)
        {
            insultPenalty *= (1.0f + (observerProfile.Neuroticism - 0.50f));
        }
        opinion -= insultPenalty;

        // Add memory pool social offsets if available
        if (memoryPool != null)
        {
            opinion += memoryPool.GetAggregateOpinionOffset(targetEntityId, currentTick);
        }

        return Math.Clamp(opinion, -100.0f, 100.0f);
    }

    /// <summary>
    /// Computes continuous romance success probability [0.0, 1.0].
    /// In RimWorld, romance chance depends on opinion, physical attraction, existing romantic bonds, and compatibility.
    /// </summary>
    public float EvaluateRomanceAttemptChance(
        ulong targetEntityId,
        float netOpinion,
        bool initiatorHasPartner,
        bool targetHasPartner)
    {
        // Must have positive opinion (opinion < 5 gives 0% chance)
        if (netOpinion < 5.0f) return 0.0f;

        int idx = -1;
        for (int i = 0; i < _recordCount; i++)
        {
            if (_records[i].TargetEntityId == targetEntityId)
            {
                idx = i;
                break;
            }
        }

        float attraction = (idx >= 0) ? _records[idx].RomanceAttraction : 0.5f;
        float compatibility = (idx >= 0) ? _records[idx].PersonalityCompatibility : 0.0f;

        // Base probability scales with opinion [5, 100] -> [0.05, 0.80]
        float opinionFactor = (netOpinion - 5.0f) / 95.0f;
        float baseChance = 0.05f + (opinionFactor * 0.75f);

        // Attraction multiplier [0.0, 1.0] -> [0.2x, 1.8x]
        float attractionFactor = 0.2f + (attraction * 1.6f);

        // Compatibility modifier [-1.0, 1.0] -> [0.5x, 1.5x]
        float compatibilityFactor = 1.0f + (compatibility * 0.5f);

        float chance = baseChance * attractionFactor * compatibilityFactor;

        // Existing partner penalties (monogamy resistance)
        if (initiatorHasPartner) chance *= 0.15f;
        if (targetHasPartner) chance *= 0.10f;

        return Math.Clamp(chance, 0.0f, 1.0f);
    }

    /// <summary>
    /// Computes probability [0.0, 1.0] of an interaction escalating into a physical social fight.
    /// High probability if an insult occurs and target has low opinion or traits: Abrasive, Volatile, Bloodlust.
    /// </summary>
    public static float EvaluateSocialFightRisk(
        float receiverOpinionOfInsulter,
        in TraitPsychologyProfile receiverProfile)
    {
        // Social fights rarely occur if opinion is positive
        if (receiverOpinionOfInsulter >= 10.0f) return 0.001f;

        // Escalates as opinion drops below 0 to -100
        float hostility = Math.Clamp(-receiverOpinionOfInsulter / 100.0f, 0.0f, 1.0f);
        float baseRisk = 0.05f + (hostility * 0.35f); // 5% to 40% base

        // Trait amplifications
        float multiplier = 1.0f;
        if (receiverProfile.HasTrait(PawnTraitFlags.Abrasive)) multiplier += 0.50f;
        if (receiverProfile.HasTrait(PawnTraitFlags.Volatile)) multiplier += 0.40f;
        if (receiverProfile.HasTrait(PawnTraitFlags.Bloodlust)) multiplier += 0.60f;
        if (receiverProfile.HasTrait(PawnTraitFlags.Kind)) multiplier *= 0.20f; // Kind pawns rarely fight back

        return Math.Clamp(baseRisk * multiplier, 0.0f, 0.95f);
    }
}
