using System;

namespace Chimera.Core.Micro.Thoughts;

/// <summary>
/// Unmanaged snapshot of an entity's physical environment and equipment state.
/// </summary>
public struct PawnEnvironmentContext
{
    public bool AteWithoutTable;
    public bool IsNaked;
    public bool HasTatteredApparel;
    public float AmbientLux;          // [0.0, 1.0]; < 0.15 is Darkness
    public bool IsRaining;
    public bool IsSheltered;
    public bool IsSleeping;
    public bool SleptInBarracks;
    public bool SleptOutside;
    public bool SleptOnGround;
    public float BedroomImpressiveness01; // [0.0, 1.0]
    public float DayHour;                 // [0.0, 24.0]
    public float Outdoors01;              // [0.0, 1.0]
    public bool IsPeerRoomBetter;         // For Jealous trait evaluation
}

/// <summary>
/// High-speed, zero-allocation evaluator for continuous and situational environmental thoughts.
/// </summary>
public static class SituationalThoughtEvaluator
{
    public static float EvaluateSituationalMoodOffset(
        in PawnEnvironmentContext context,
        in TraitPsychologyProfile profile)
    {
        float totalOffset = 0.0f;

        // 1. Table eating
        if (context.AteWithoutTable)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.AteWithoutTable).BaseMoodOffset;
        }

        // 2. Apparel
        if (context.IsNaked)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.ApparelNaked).BaseMoodOffset;
        }
        else if (context.HasTatteredApparel)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.ApparelTattered).BaseMoodOffset;
        }

        // 3. Darkness (only when awake)
        if (!context.IsSleeping && context.AmbientLux < 0.15f)
        {
            // Darkness penalty scales smoothly as light fades from 0.15 to 0.0
            float darknessFactor = (0.15f - context.AmbientLux) / 0.15f;
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.InDarkness).BaseMoodOffset * darknessFactor;
        }

        // 4. Soaked in rain (only if outdoors in rain without shelter)
        if (context.IsRaining && !context.IsSheltered)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.SoakedInRain).BaseMoodOffset;
        }

        // 5. Sleeping conditions
        if (context.SleptOnGround)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.SleptOnGround).BaseMoodOffset;
        }
        else if (context.SleptOutside)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.SleptOutside).BaseMoodOffset;
        }
        else if (context.SleptInBarracks)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.SleptInBarracks).BaseMoodOffset;
        }

        // 6. Bedroom quality
        if (context.BedroomImpressiveness01 >= 0.75f)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.ImpressiveBedroom).BaseMoodOffset;
        }
        else if (context.BedroomImpressiveness01 >= 0.40f)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.DecentBedroom).BaseMoodOffset;
        }
        else if (context.BedroomImpressiveness01 < 0.20f)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.AwfulBedroom).BaseMoodOffset;
        }

        // 7. Trait-specific situational reactions:
        // Night Owl: daylight (11:00 to 18:00) vs night (23:00 to 06:00)
        if (profile.HasTrait(PawnTraitFlags.NightOwl) && !context.IsSleeping)
        {
            if (context.DayHour >= 11.0f && context.DayHour <= 18.0f)
            {
                totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.NightOwlInDaylight).BaseMoodOffset;
            }
            else if (context.DayHour >= 23.0f || context.DayHour <= 6.0f)
            {
                totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.NightOwlAtNight).BaseMoodOffset;
            }
        }

        // Undergrounder: prefers indoors, dislikes being outdoors
        if (profile.HasTrait(PawnTraitFlags.Undergrounder))
        {
            if (context.Outdoors01 < 0.15f)
            {
                totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.UndergrounderIndoors).BaseMoodOffset;
            }
            else if (context.Outdoors01 > 0.70f)
            {
                totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.UndergrounderOutdoors).BaseMoodOffset;
            }
        }

        // Greedy: demands impressive bedroom
        if (profile.HasTrait(PawnTraitFlags.Greedy) && context.BedroomImpressiveness01 < 0.60f)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.GreedyDiscontent).BaseMoodOffset;
        }

        // Jealous: demands bedroom better than everyone else's
        if (profile.HasTrait(PawnTraitFlags.Jealous) && context.IsPeerRoomBetter)
        {
            totalOffset += ThoughtDefRegistry.GetMetadata(StagedThoughtDefId.JealousDiscontent).BaseMoodOffset;
        }

        return totalOffset;
    }
}
