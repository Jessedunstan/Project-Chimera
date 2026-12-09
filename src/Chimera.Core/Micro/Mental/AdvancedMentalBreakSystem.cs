using System;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Micro.Mental;

/// <summary>
/// Advanced, deterministic Poisson hazard accumulator and state machine modeling RimWorld's mental break mechanics.
/// Integrates trait-driven break thresholds, MTBDays hazard accumulation, actionable behavioral directives,
/// and variable catharsis recovery. Zero steady-state heap allocations.
/// </summary>
public sealed class AdvancedMentalBreakSystem
{
    // Thresholds
    public float MinorThreshold { get; private set; } = MoodConstants.BaseBreakThresholdMinor;
    public float MajorThreshold { get; private set; } = MoodConstants.BaseBreakThresholdMajor;
    public float ExtremeThreshold { get; private set; } = MoodConstants.BaseBreakThresholdExtreme;

    // Hazard accumulation state
    public float HazardAccumulator { get; private set; } = 0.0f;
    public StagedBreakTier ThreatenedTier { get; private set; } = StagedBreakTier.None;

    // Active directive
    public MentalBreakDirective CurrentDirective { get; private set; } = MentalBreakDirective.None;
    public bool IsInMentalBreak => CurrentDirective.IsActive;

    // MTBDays baseline in ticks (1 day = 60,000 ticks)
    public const long MinorMTBTicks = 3L * NeedConstants.TicksPerDay;      // 180,000 ticks (3 days)
    public const long MajorMTBTicks = (long)(1.5f * NeedConstants.TicksPerDay); // 90,000 ticks (1.5 days)
    public const long ExtremeMTBTicks = (long)(0.6f * NeedConstants.TicksPerDay); // 36,000 ticks (~14.4 hours)

    public event Action<MentalBreakDirective>? OnBreakStarted;
    public event Action<MentalBreakDirective>? OnBreakEnded;

    /// <summary>
    /// Recalculates break thresholds from trait profile and continuous neuroticism.
    /// </summary>
    public void UpdateThresholds(in TraitPsychologyProfile profile)
    {
        float offset = profile.CalculateThresholdOffset();

        MinorThreshold = Math.Clamp(MoodConstants.BaseBreakThresholdMinor + offset, 0.05f, 0.90f);
        MajorThreshold = Math.Clamp(MoodConstants.BaseBreakThresholdMajor + offset, 0.03f, MinorThreshold - 0.05f);
        ExtremeThreshold = Math.Clamp(MoodConstants.BaseBreakThresholdExtreme + offset, 0.01f, MajorThreshold - 0.03f);
    }

    /// <summary>
    /// Advances mental state evaluation for elapsed simulation ticks (1Hz).
    /// </summary>
    public void StepMentalState(
        long currentTick,
        float currentMood,
        in TraitPsychologyProfile profile,
        ThoughtMemoryPool? memoryPool,
        long elapsedTicks = 1,
        float pseudoRandomRoll01 = 0.5f)
    {
        // 1. If already broken, count down remaining ticks
        if (IsInMentalBreak)
        {
            var directive = CurrentDirective;
            directive.RemainingTicks -= elapsedTicks;
            CurrentDirective = directive;

            if (directive.RemainingTicks <= 0)
            {
                RecoverFromBreak(currentTick, memoryPool);
            }
            return;
        }

        // 2. Determine threatened tier based on current mood vs thresholds
        ThreatenedTier = StagedBreakTier.None;
        float depth = 0.0f;
        float baseThreshold = 0.0f;
        long baseMTBTicks = MinorMTBTicks;

        if (currentMood < ExtremeThreshold)
        {
            ThreatenedTier = StagedBreakTier.Extreme;
            depth = ExtremeThreshold - currentMood;
            baseThreshold = ExtremeThreshold;
            baseMTBTicks = ExtremeMTBTicks;
        }
        else if (currentMood < MajorThreshold)
        {
            ThreatenedTier = StagedBreakTier.Major;
            depth = MajorThreshold - currentMood;
            baseThreshold = MajorThreshold;
            baseMTBTicks = MajorMTBTicks;
        }
        else if (currentMood < MinorThreshold)
        {
            ThreatenedTier = StagedBreakTier.Minor;
            depth = MinorThreshold - currentMood;
            baseThreshold = MinorThreshold;
            baseMTBTicks = MinorMTBTicks;
        }

        // If mood is above MinorThreshold, hazard accumulator rapidly drains back to 0
        if (ThreatenedTier == StagedBreakTier.None)
        {
            HazardAccumulator = MathF.Max(0.0f, HazardAccumulator - (0.001f * elapsedTicks));
            return;
        }

        // 3. Poisson risk calculation: depth below threshold amplifies break hazard rate
        float depthRatio = depth / MathF.Max(0.01f, baseThreshold);
        float lambda = (1.0f + 2.5f * depthRatio) / baseMTBTicks;

        // Accumulate risk
        HazardAccumulator += lambda * elapsedTicks;

        // 4. Trigger check: deterministic threshold or probabilistic roll
        if (HazardAccumulator >= 1.0f || pseudoRandomRoll01 < (HazardAccumulator * 0.15f))
        {
            TriggerMentalBreak(ThreatenedTier, currentTick, in profile);
            HazardAccumulator = 0.0f;
        }
    }

    /// <summary>
    /// Triggers a mental break corresponding to the threatened tier, respecting pawn traits.
    /// </summary>
    public void TriggerMentalBreak(
        StagedBreakTier tier,
        long currentTick,
        in TraitPsychologyProfile profile,
        ulong targetEntityId = 0)
    {
        StagedBreakKind selectedKind = StagedBreakKind.None;
        long durationTicks = 0;
        bool isViolent = false;
        bool allowsArrest = true;
        float catharsis = 40.0f;

        switch (tier)
        {
            case StagedBreakTier.Minor:
                catharsis = 40.0f;
                durationTicks = 40_000L; // ~16 hours
                if (profile.HasTrait(PawnTraitFlags.Gourmand))
                {
                    selectedKind = StagedBreakKind.BingingFood;
                }
                else if (profile.HasTrait(PawnTraitFlags.Abrasive) || profile.Agreeableness < 0.30f)
                {
                    selectedKind = StagedBreakKind.InsultingSpree;
                }
                else
                {
                    selectedKind = StagedBreakKind.WanderingSad;
                }
                break;

            case StagedBreakTier.Major:
                catharsis = 50.0f;
                durationTicks = 60_000L; // 1 day
                if (profile.HasTrait(PawnTraitFlags.Volatile) || profile.HasTrait(PawnTraitFlags.Bloodlust))
                {
                    selectedKind = StagedBreakKind.Tantrum;
                    isViolent = true;
                }
                else
                {
                    selectedKind = StagedBreakKind.WanderingPsychotic;
                }
                break;

            case StagedBreakTier.Extreme:
                catharsis = 60.0f;
                durationTicks = 50_000L;
                if (profile.HasTrait(PawnTraitFlags.Pyromaniac))
                {
                    selectedKind = StagedBreakKind.FireStartingSpree;
                    durationTicks = 8_000L; // ~3.2 hours
                    isViolent = true;
                }
                else if (profile.HasTrait(PawnTraitFlags.Wimp))
                {
                    selectedKind = StagedBreakKind.Catatonia;
                    durationTicks = 120_000L; // 2 days
                    allowsArrest = false;
                }
                else if (profile.HasTrait(PawnTraitFlags.Bloodlust) || profile.Neuroticism > 0.80f)
                {
                    selectedKind = StagedBreakKind.Berserk;
                    isViolent = true;
                    allowsArrest = false;
                }
                else
                {
                    selectedKind = StagedBreakKind.Berserk;
                    isViolent = true;
                    allowsArrest = false;
                }
                break;
        }

        CurrentDirective = new MentalBreakDirective
        {
            Kind = selectedKind,
            Tier = tier,
            TargetEntityId = targetEntityId,
            StartTick = currentTick,
            DurationTicks = durationTicks,
            RemainingTicks = durationTicks,
            IsViolent = isViolent,
            AllowsArrest = allowsArrest,
            CatharsisBonus = catharsis
        };

        OnBreakStarted?.Invoke(CurrentDirective);
    }

    /// <summary>
    /// Recovers from the mental break and grants Catharsis mood memory.
    /// </summary>
    public void RecoverFromBreak(long currentTick, ThoughtMemoryPool? memoryPool)
    {
        if (CurrentDirective.Kind == StagedBreakKind.None) return;

        var endingDirective = CurrentDirective;
        CurrentDirective = MentalBreakDirective.None;
        ThreatenedTier = StagedBreakTier.None;
        HazardAccumulator = 0.0f;

        // Apply Catharsis memory
        if (memoryPool != null && endingDirective.CatharsisBonus > 0.0f)
        {
            long duration = (long)(2.5f * NeedConstants.TicksPerDay); // 150,000 ticks
            float halfLife = 100_000.0f;
            memoryPool.AddMemory(
                ThoughtMemoryDefId.Catharsis,
                endingDirective.CatharsisBonus,
                0.0f,
                currentTick,
                duration,
                halfLife);
        }

        OnBreakEnded?.Invoke(endingDirective);
    }
}
