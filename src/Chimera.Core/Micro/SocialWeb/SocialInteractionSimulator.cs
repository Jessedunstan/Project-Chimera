using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Micro.SocialWeb;

public enum SocialInteractionType : byte
{
    None = 0,
    Chitchat = 1,
    DeepTalk = 2,
    KindWords = 3,
    Slight = 4,
    Insult = 5,
    RomanceAttempt = 6,
    MarriageProposal = 7,
    Breakup = 8,
    SocialFightTriggered = 9
}

public struct SocialInteractionResult
{
    public SocialInteractionType Type;
    public ulong InitiatorId;
    public ulong TargetId;
    public bool WasSuccess;
    public float OpinionDelta;
    public float MoodDeltaTarget;
    public bool TriggeredSocialFight;
}

/// <summary>
/// Deterministic fixed-step interaction engine governing co-located pawns.
/// Evaluates psychological biases, personality traits, and mood levels to select and execute social interactions.
/// </summary>
public static class SocialInteractionSimulator
{
    /// <summary>
    /// Evaluates and executes a social interaction between two adjacent pawns.
    /// </summary>
    public static SocialInteractionResult ExecuteInteraction(
        ulong initiatorId,
        ulong targetId,
        float initiatorMood,
        in TraitPsychologyProfile initiatorProfile,
        in TraitPsychologyProfile targetProfile,
        UnmanagedSocialMatrix initiatorSocial,
        UnmanagedSocialMatrix targetSocial,
        ulong currentTick,
        float pseudoRandomRoll01) // Deterministic random seed [0.0, 1.0]
    {
        ref var relInit = ref initiatorSocial.GetOrCreateRecord(targetId);
        ref var relTarget = ref targetSocial.GetOrCreateRecord(initiatorId);

        float currentOpinion = relInit.BaseOpinion;

        // Determine interaction probability weights based on traits and mood
        // Bad mood (< 0.35) or low agreeableness (< 0.30) or Abrasive trait increases negative interaction probability
        float hostilityBias = (1.0f - initiatorProfile.Agreeableness) * 0.4f;
        if (initiatorMood < 0.30f) hostilityBias += 0.30f;
        if (initiatorProfile.HasTrait(PawnTraitFlags.Abrasive)) hostilityBias += 0.35f;

        // Romance check: if romantic attraction is high and not related
        if (!relInit.IsKin && relInit.RomanceAttraction > 0.65f && !relInit.IsRomanticPartner && pseudoRandomRoll01 < 0.15f)
        {
            float targetOpinionOfInit = targetSocial.EvaluateOpinion(initiatorId, (long)currentTick, null, in targetProfile);
            float romanceSuccessChance = initiatorSocial.EvaluateRomanceAttemptChance(
                targetId,
                targetOpinionOfInit,
                initiatorHasPartner: false,
                targetHasPartner: false);

            bool romanceSuccess = (pseudoRandomRoll01 / 0.15f) < romanceSuccessChance;
            if (romanceSuccess)
            {
                relInit.Relationship |= SocialRelationshipKind.Lover;
                relTarget.Relationship |= SocialRelationshipKind.Lover;
                relInit.BaseOpinion = Math.Clamp(relInit.BaseOpinion + 35.0f, -100.0f, 100.0f);
                relTarget.BaseOpinion = Math.Clamp(relTarget.BaseOpinion + 35.0f, -100.0f, 100.0f);

                return new SocialInteractionResult
                {
                    Type = SocialInteractionType.RomanceAttempt,
                    InitiatorId = initiatorId,
                    TargetId = targetId,
                    WasSuccess = true,
                    OpinionDelta = 35.0f,
                    MoodDeltaTarget = 15.0f,
                    TriggeredSocialFight = false
                };
            }
            else
            {
                // Rebuffed romance penalty
                relInit.BaseOpinion = Math.Clamp(relInit.BaseOpinion - 5.0f, -100.0f, 100.0f);
                return new SocialInteractionResult
                {
                    Type = SocialInteractionType.RomanceAttempt,
                    InitiatorId = initiatorId,
                    TargetId = targetId,
                    WasSuccess = false,
                    OpinionDelta = -5.0f,
                    MoodDeltaTarget = 0.0f,
                    TriggeredSocialFight = false
                };
            }
        }

        // Hostile interaction path: Insult or Slight
        if (pseudoRandomRoll01 < hostilityBias)
        {
            bool isFullInsult = pseudoRandomRoll01 < (hostilityBias * 0.5f);
            if (isFullInsult)
            {
                // Only the target records having received an insult (prevents initiator self-penalty and double-counting with BaseOpinion)
                relTarget.InsultCount++;

                // Check social fight risk
                float fightRisk = UnmanagedSocialMatrix.EvaluateSocialFightRisk(targetSocial.EvaluateOpinion(initiatorId, (long)currentTick, null, in targetProfile), in targetProfile);
                bool fightErupts = (pseudoRandomRoll01 / MathF.Max(0.01f, hostilityBias)) < fightRisk;

                return new SocialInteractionResult
                {
                    Type = fightErupts ? SocialInteractionType.SocialFightTriggered : SocialInteractionType.Insult,
                    InitiatorId = initiatorId,
                    TargetId = targetId,
                    WasSuccess = true,
                    OpinionDelta = -15.0f,
                    MoodDeltaTarget = -5.0f,
                    TriggeredSocialFight = fightErupts
                };
            }
            else
            {
                // Slight: directly adjusts base opinion without dedicated counter
                relTarget.BaseOpinion = Math.Clamp(relTarget.BaseOpinion - 5.0f, -100.0f, 100.0f);
                return new SocialInteractionResult
                {
                    Type = SocialInteractionType.Slight,
                    InitiatorId = initiatorId,
                    TargetId = targetId,
                    WasSuccess = true,
                    OpinionDelta = -5.0f,
                    MoodDeltaTarget = 0.0f,
                    TriggeredSocialFight = false
                };
            }
        }

        // Friendly interaction: Deep Talk or Chitchat (counters tracked; BaseOpinion preserved without double-counting)
        if (initiatorProfile.HasTrait(PawnTraitFlags.Kind) || (currentOpinion > 20.0f && pseudoRandomRoll01 > 0.70f))
        {
            relInit.DeepTalkCount++;
            relTarget.DeepTalkCount++;

            return new SocialInteractionResult
            {
                Type = SocialInteractionType.DeepTalk,
                InitiatorId = initiatorId,
                TargetId = targetId,
                WasSuccess = true,
                OpinionDelta = 10.0f,
                MoodDeltaTarget = 4.0f,
                TriggeredSocialFight = false
            };
        }

        // Standard Chitchat
        relInit.ChitchatCount++;
        relTarget.ChitchatCount++;

        return new SocialInteractionResult
        {
            Type = SocialInteractionType.Chitchat,
            InitiatorId = initiatorId,
            TargetId = targetId,
            WasSuccess = true,
            OpinionDelta = 0.66f,
            MoodDeltaTarget = 0.5f,
            TriggeredSocialFight = false
        };
    }

    /// <summary>
    /// Resolves a triggered social fight strike through <see cref="AnatomicalCombatResolver"/> so brawl wounds
    /// use full tissue layers, pain, bleeding, and amputation rather than fixed damage.
    /// </summary>
    public static AnatomicalStrikeReport ResolveSocialBrawlStrike(
        in BrawlStrikeAttempt strike,
        ulong strikeSeed,
        in AnatomicalCombatSettings combatSettings,
        HumanoidCombatAnatomy defenderAnatomy,
        ref PawnHealthSet defenderHealth,
        bool victimPinned = false) =>
        AnatomicalCombatResolver.ResolveSocialBrawlStrike(in strike, strikeSeed, in combatSettings, defenderAnatomy, ref defenderHealth, victimPinned);
}
