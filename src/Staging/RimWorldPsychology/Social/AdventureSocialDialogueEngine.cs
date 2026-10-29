using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.SocialWeb;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Micro.Fantasy;

namespace Chimera.Staging.RimWorldPsychology.Social;

/// <summary>
/// Broad topics of conversation selectable by a player hero or NPC during adventure mode interactions.
/// </summary>
public enum DialogueTopicKind : byte
{
    Greeting = 0,
    InquireRumors = 1,
    AskForAid = 2,
    TradeInquiry = 3,
    DiscussIdeology = 4,
    FlirtatiousBanter = 5,
    ProvokeInsult = 6,
    PraiseVirtues = 7
}

/// <summary>
/// Emotional tone of the resulting dialogue delivery.
/// </summary>
public enum DialogueResponseTone : byte
{
    ReservedPolite = 0,
    WarmlyWelcoming = 1,
    SkepticalCautious = 2,
    ColdDismissive = 3,
    AggressiveHostile = 4,
    AmorousInfatuated = 5,
    FanaticalZeal = 6
}

/// <summary>
/// Actionable directive token returned to the narrative director and UI dialogue renderer.
/// </summary>
public enum DialogueDirectiveToken : byte
{
    ReservedGreeting = 0,
    WarmAgreement = 1,
    InformationGranted = 2,
    AidGranted = 3,
    AidRefused = 4,
    TradeOpened = 5,
    TradeRefused = 6,
    DogmaAligned = 7,
    HeresyCondemned = 8,
    FlirtAccepted = 9,
    FlirtRebuffed = 10,
    BrawlInitiated = 11,
    InsultRetaliated = 12
}

/// <summary>
/// Blittable evaluation context parameter block for dialogue processing. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DialogueEvaluationContext
{
    public ulong HeroId { get; init; }
    public ulong NpcId { get; init; }
    public DialogueTopicKind Topic { get; init; }
    public float HeroCharisma { get; init; }            // [0.0, 1.0]
    public float NpcOpinionOfHero { get; init; }         // [-100.0, +100.0]
    public float IdeologicalCompatibility { get; init; } // [-1.0, +1.0]
    public float RomanceAttraction { get; init; }        // [0.0, 1.0]
    public long CurrentTick { get; init; }

    public DialogueEvaluationContext(
        ulong heroId,
        ulong npcId,
        DialogueTopicKind topic,
        float heroCharisma,
        float npcOpinionOfHero,
        float ideologicalCompatibility,
        float romanceAttraction,
        long currentTick)
    {
        HeroId = heroId;
        NpcId = npcId;
        Topic = topic;
        HeroCharisma = Math.Clamp(heroCharisma, 0.0f, 1.0f);
        NpcOpinionOfHero = Math.Clamp(npcOpinionOfHero, -100.0f, 100.0f);
        IdeologicalCompatibility = Math.Clamp(ideologicalCompatibility, -1.0f, 1.0f);
        RomanceAttraction = Math.Clamp(romanceAttraction, 0.0f, 1.0f);
        CurrentTick = currentTick;
    }
}

/// <summary>
/// Blittable result of a social dialogue exchange. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DialogueInteractionResult
{
    public DialogueResponseTone ResponseTone { get; }
    public DialogueDirectiveToken DirectiveToken { get; }
    public float OpinionDeltaToHero { get; }
    public float OpinionDeltaToNpc { get; }
    public float FightEscalationRisk { get; } // [0.0, 1.0]
    public ThoughtMemoryDefId TriggeredThoughtForNpc { get; }
    public ThoughtMemoryDefId TriggeredThoughtForHero { get; }
    public bool IsViolentEscalation { get; }

    public DialogueInteractionResult(
        DialogueResponseTone responseTone,
        DialogueDirectiveToken directiveToken,
        float opinionDeltaToHero,
        float opinionDeltaToNpc,
        float fightEscalationRisk,
        ThoughtMemoryDefId triggeredThoughtForNpc,
        ThoughtMemoryDefId triggeredThoughtForHero,
        bool isViolentEscalation = false)
    {
        ResponseTone = responseTone;
        DirectiveToken = directiveToken;
        OpinionDeltaToHero = opinionDeltaToHero;
        OpinionDeltaToNpc = opinionDeltaToNpc;
        FightEscalationRisk = Math.Clamp(fightEscalationRisk, 0.0f, 1.0f);
        TriggeredThoughtForNpc = triggeredThoughtForNpc;
        TriggeredThoughtForHero = triggeredThoughtForHero;
        IsViolentEscalation = isViolentEscalation;
    }
}

/// <summary>
/// High-performance, zero-allocation adventure mode social dialogue evaluation engine.
/// Translates RimWorld's pairwise opinion, Big Five personality traits, and ideological dogmas
/// into discrete, deterministic speech directives and social consequences.
/// </summary>
public static class AdventureSocialDialogueEngine
{
    /// <summary>
    /// Evaluates a hero's conversational action towards an NPC and returns the deterministic result.
    /// Operates with zero heap allocations.
    /// </summary>
    public static DialogueInteractionResult EvaluateDialogue(
        in DialogueEvaluationContext ctx,
        in TraitPsychologyProfile npcProfile)
    {
        float opinion = ctx.NpcOpinionOfHero;
        float charisma = ctx.HeroCharisma;
        float ideoCompat = ctx.IdeologicalCompatibility;

        switch (ctx.Topic)
        {
            case DialogueTopicKind.Greeting:
            {
                if (opinion >= 25.0f)
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.WarmlyWelcoming,
                        DialogueDirectiveToken.WarmAgreement,
                        opinionDeltaToHero: 2.0f + charisma * 3.0f,
                        opinionDeltaToNpc: 1.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.Chitchat,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Chitchat);
                }
                else if (opinion <= -25.0f)
                {
                    float risk = npcProfile.HasTrait(PawnTraitFlags.Bloodlust) ? 0.30f : 0.05f;
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ColdDismissive,
                        DialogueDirectiveToken.AidRefused,
                        opinionDeltaToHero: -1.0f,
                        opinionDeltaToNpc: -1.0f,
                        fightEscalationRisk: risk,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.None,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Slighted);
                }
                else
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ReservedPolite,
                        DialogueDirectiveToken.ReservedGreeting,
                        opinionDeltaToHero: 1.0f + charisma * 1.5f,
                        opinionDeltaToNpc: 0.5f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.Chitchat,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Chitchat);
                }
            }

            case DialogueTopicKind.InquireRumors:
            {
                float trustThreshold = 0.0f - (charisma * 20.0f);
                if (opinion >= trustThreshold)
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.WarmlyWelcoming,
                        DialogueDirectiveToken.InformationGranted,
                        opinionDeltaToHero: 3.0f,
                        opinionDeltaToNpc: 2.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.DeepTalk,
                        triggeredThoughtForHero: ThoughtMemoryDefId.DeepTalk);
                }
                else
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.SkepticalCautious,
                        DialogueDirectiveToken.AidRefused,
                        opinionDeltaToHero: -2.0f,
                        opinionDeltaToNpc: 0.0f,
                        fightEscalationRisk: 0.02f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.None,
                        triggeredThoughtForHero: ThoughtMemoryDefId.None);
                }
            }

            case DialogueTopicKind.AskForAid:
            {
                float aidThreshold = 25.0f - (charisma * 30.0f);
                if (opinion >= aidThreshold)
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.WarmlyWelcoming,
                        DialogueDirectiveToken.AidGranted,
                        opinionDeltaToHero: 5.0f,
                        opinionDeltaToNpc: 3.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.KindWords,
                        triggeredThoughtForHero: ThoughtMemoryDefId.KindWords);
                }
                else
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ColdDismissive,
                        DialogueDirectiveToken.AidRefused,
                        opinionDeltaToHero: -4.0f,
                        opinionDeltaToNpc: -2.0f,
                        fightEscalationRisk: 0.05f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.None,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Slighted);
                }
            }

            case DialogueTopicKind.TradeInquiry:
            {
                // Pawns with trade willingness accept unless severely hostile
                if (opinion >= -20.0f || (opinion >= -40.0f && charisma >= 0.70f))
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ReservedPolite,
                        DialogueDirectiveToken.TradeOpened,
                        opinionDeltaToHero: 1.0f,
                        opinionDeltaToNpc: 1.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.None,
                        triggeredThoughtForHero: ThoughtMemoryDefId.None);
                }
                else
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.AggressiveHostile,
                        DialogueDirectiveToken.TradeRefused,
                        opinionDeltaToHero: -5.0f,
                        opinionDeltaToNpc: -2.0f,
                        fightEscalationRisk: 0.15f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.None,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Slighted);
                }
            }

            case DialogueTopicKind.DiscussIdeology:
            {
                if (ideoCompat >= 0.35f)
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.FanaticalZeal,
                        DialogueDirectiveToken.DogmaAligned,
                        opinionDeltaToHero: 15.0f + ideoCompat * 10.0f,
                        opinionDeltaToNpc: 12.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.DeepTalk,
                        triggeredThoughtForHero: ThoughtMemoryDefId.DeepTalk);
                }
                else if (ideoCompat <= -0.35f)
                {
                    float heresyPenalty = -20.0f * MathF.Abs(ideoCompat);
                    float fightRisk = npcProfile.HasTrait(PawnTraitFlags.Bloodlust) ? 0.65f : 0.25f;
                    bool violent = fightRisk >= 0.60f && opinion < -30.0f;
                    
                    return new DialogueInteractionResult(
                        DialogueResponseTone.FanaticalZeal,
                        violent ? DialogueDirectiveToken.BrawlInitiated : DialogueDirectiveToken.HeresyCondemned,
                        opinionDeltaToHero: heresyPenalty,
                        opinionDeltaToNpc: heresyPenalty * 0.8f,
                        fightEscalationRisk: fightRisk,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.Insulted,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Insulted,
                        isViolentEscalation: violent);
                }
                else
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ReservedPolite,
                        DialogueDirectiveToken.ReservedGreeting,
                        opinionDeltaToHero: 2.0f,
                        opinionDeltaToNpc: 2.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.Chitchat,
                        triggeredThoughtForHero: ThoughtMemoryDefId.Chitchat);
                }
            }

            case DialogueTopicKind.FlirtatiousBanter:
            {
                float attraction = ctx.RomanceAttraction;
                float successScore = (opinion * 0.40f) + (attraction * 50.0f) + (charisma * 30.0f);

                if (successScore >= 45.0f)
                {
                    return new DialogueInteractionResult(
                        DialogueResponseTone.AmorousInfatuated,
                        DialogueDirectiveToken.FlirtAccepted,
                        opinionDeltaToHero: 15.0f + attraction * 10.0f,
                        opinionDeltaToNpc: 12.0f,
                        fightEscalationRisk: 0.0f,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.HoneymoonPhase,
                        triggeredThoughtForHero: ThoughtMemoryDefId.HoneymoonPhase);
                }
                else
                {
                    float insultRisk = npcProfile.HasTrait(PawnTraitFlags.Abrasive) ? 0.20f : 0.0f;
                    return new DialogueInteractionResult(
                        DialogueResponseTone.ColdDismissive,
                        DialogueDirectiveToken.FlirtRebuffed,
                        opinionDeltaToHero: -8.0f,
                        opinionDeltaToNpc: -5.0f,
                        fightEscalationRisk: insultRisk,
                        triggeredThoughtForNpc: ThoughtMemoryDefId.Slighted,
                        triggeredThoughtForHero: ThoughtMemoryDefId.RebuffedRomance);
                }
            }

            case DialogueTopicKind.ProvokeInsult:
            {
                float basePenalty = -25.0f;
                float fightRisk = 0.35f;

                if (npcProfile.HasTrait(PawnTraitFlags.Bloodlust))
                {
                    fightRisk += 0.45f;
                    basePenalty -= 15.0f;
                }
                if (npcProfile.HasTrait(PawnTraitFlags.Abrasive))
                {
                    fightRisk += 0.20f;
                    basePenalty -= 10.0f;
                }
                if (npcProfile.Neuroticism > 0.60f)
                {
                    fightRisk += (npcProfile.Neuroticism - 0.50f) * 0.40f;
                }

                fightRisk = Math.Clamp(fightRisk, 0.0f, 1.0f);
                bool brawl = fightRisk >= 0.70f;

                return new DialogueInteractionResult(
                    DialogueResponseTone.AggressiveHostile,
                    brawl ? DialogueDirectiveToken.BrawlInitiated : DialogueDirectiveToken.InsultRetaliated,
                    opinionDeltaToHero: basePenalty,
                    opinionDeltaToNpc: basePenalty * 0.8f,
                    fightEscalationRisk: fightRisk,
                    triggeredThoughtForNpc: ThoughtMemoryDefId.Insulted,
                    triggeredThoughtForHero: ThoughtMemoryDefId.Insulted,
                    isViolentEscalation: brawl);
            }

            case DialogueTopicKind.PraiseVirtues:
            {
                float boost = 8.0f + charisma * 8.0f;
                if (npcProfile.HasTrait(PawnTraitFlags.Jealous))
                {
                    boost *= 1.4f; // Jealous pawns relish praise
                }

                return new DialogueInteractionResult(
                    DialogueResponseTone.WarmlyWelcoming,
                    DialogueDirectiveToken.WarmAgreement,
                    opinionDeltaToHero: boost,
                    opinionDeltaToNpc: boost * 0.6f,
                    fightEscalationRisk: 0.0f,
                    triggeredThoughtForNpc: ThoughtMemoryDefId.KindWords,
                    triggeredThoughtForHero: ThoughtMemoryDefId.KindWords);
            }

            default:
                return new DialogueInteractionResult(
                    DialogueResponseTone.ReservedPolite,
                    DialogueDirectiveToken.ReservedGreeting,
                    0.0f, 0.0f, 0.0f,
                    ThoughtMemoryDefId.None, ThoughtMemoryDefId.None);
        }
    }
}
