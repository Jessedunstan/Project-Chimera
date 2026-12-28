using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Simulation;

namespace Chimera.Core.Micro.Psychology;

/// <summary>
/// Biological species lineage governing spatial psychological acclimation and claustrophobia triggers.
/// </summary>
public enum SubterraneanSpeciesKind : byte
{
    Dwarf = 0,
    Human = 1,
    Elf = 2
}

/// <summary>
/// Discrete psychological states driven by spatial enclosure and subterranean exposure.
/// </summary>
public enum SpatialPsychologyState : byte
{
    Content = 0,
    DeepStoneJoy = 1,          // Dwarfs in cavernous halls / vaulted stone chambers (+3 Joy of Deep Stone)
    CrampedConfinement = 2,    // Species confined to < 3x3 quarters or 1-block crawlways
    ClaustrophobicPanic = 3,   // Humans/Elves under low ceilings (<= 2 blocks) or prolonged sky deprivation (> 1,200 ticks)
    DesperateTunneling = 4     // Extreme mental break: frantically digging toward sky / cavern exits
}

/// <summary>
/// Unmanaged psychological profile tracking spatial comfort, mood offsets, and continuous Poisson mental break hazards.
/// Pure C#, zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SpatialComfortProfile
{
    public SubterraneanSpeciesKind Species;
    public float ContinuousMoodOffset;
    public float PoissonBreakHazardRate;      // Hazard rate per second (evaluated continuously against fixed-tick delta)
    public long UndergroundTicks;             // Continuous ticks without sky access (@ 60Hz)
    public SpatialPsychologyState State;
    public bool IsConfined;
    public bool IsDeprivedOfSky;
    public float AcuteClaustrophobiaSeverity; // [0.0, 1.0]
    public float CircadianMelatoninLevel;     // [0.0, 1.0] continuous photon/circadian deprivation ODE slider

    public static SpatialComfortProfile Create(SubterraneanSpeciesKind species)
    {
        return new SpatialComfortProfile
        {
            Species = species,
            ContinuousMoodOffset = 0.0f,
            PoissonBreakHazardRate = 0.0f,
            UndergroundTicks = 0,
            State = SpatialPsychologyState.Content,
            IsConfined = false,
            IsDeprivedOfSky = false,
            AcuteClaustrophobiaSeverity = 0.0f,
            CircadianMelatoninLevel = 0.0f
        };
    }
}

/// <summary>
/// Authoritative simulation engine for subterranean spatial psychology, Dwarf acclimation, and Human/Elf cavern claustrophobia.
/// Enforces:
/// 1. Dwarf Subterranean Acclimation: Vaulted stone caverns grant +3 "Joy of Deep Stone". Dwarfs NEVER suffer
///    claustrophobia from open underground spaces; only when confined to quarters &lt; 3x3 or 1-block crawlways.
/// 2. Human &amp; Elf Cavern Claustrophobia: Triggers under &lt;= 2 blocks headroom or prolonged sky deprivation (&gt; 1,200 ticks / 20s).
///    Accumulates continuous Poisson break hazard rate triggering panic fleeing or frantic pickaxe tunneling.
/// </summary>
public static class SubterraneanPsychologyEngine
{
    public const long SkyDeprivationThresholdTicks = 1200L; // 20 seconds at 60Hz
    public const float DwarfDeepStoneJoyMood = 3.0f;
    public const float CrampedCellPenaltyMood = -10.0f;
    public const float TightCrawlwayPenaltyMood = -15.0f;
    public const float AcuteLowHeadroomPenaltyMood = -15.0f;
    public const float BasePoissonBreakHazardRate = 0.04f;

    /// <summary>
    /// Updates an entity's psychological state given their current spatial enclosure scan and elapsed tick duration.
    /// Pure C#, 0-byte steady-state GC allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UpdatePsychology(
        in EnclosureVoxelScan scan,
        ref SpatialComfortProfile profile,
        ulong tickDelta = 1)
    {
        // 1. Update Sky Deprivation Tracker & Continuous Circadian Photon Decay
        if (scan.HasSkyAccess)
        {
            profile.IsDeprivedOfSky = false;
            // Decay underground exposure when back under open sky
            if (profile.UndergroundTicks > (long)tickDelta * 4)
            {
                profile.UndergroundTicks -= (long)tickDelta * 4;
            }
            else
            {
                profile.UndergroundTicks = 0;
            }
            profile.CircadianMelatoninLevel = MathF.Max(0.0f, profile.CircadianMelatoninLevel - (0.003f * (float)tickDelta));
        }
        else
        {
            profile.IsDeprivedOfSky = true;
            profile.UndergroundTicks += (long)tickDelta;
            profile.CircadianMelatoninLevel = MathF.Min(1.0f, profile.CircadianMelatoninLevel + (0.0008f * (float)tickDelta));
        }

        // 2. Evaluate Species-Specific Spatial Invariants
        switch (profile.Species)
        {
            case SubterraneanSpeciesKind.Dwarf:
                EvaluateDwarfPsychology(in scan, ref profile);
                break;

            case SubterraneanSpeciesKind.Human:
                EvaluateHumanElfPsychology(in scan, ref profile, speciesMultiplier: 1.0f);
                break;

            case SubterraneanSpeciesKind.Elf:
                EvaluateHumanElfPsychology(in scan, ref profile, speciesMultiplier: 1.5f);
                break;
        }
    }

    /// <summary>
    /// Updates spatial psychology and projects comfort offset, Poisson break hazard, and enclosure flags
    /// directly onto <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void UpdatePsychology(
        in EnclosureVoxelScan scan,
        ref SpatialComfortProfile profile,
        ref UnifiedSomaticState somatic,
        ulong tickDelta = 1)
    {
        UpdatePsychology(in scan, ref profile, tickDelta);
        ApplyToSomatic(in profile, ref somatic);
    }

    /// <summary>
    /// Projects <see cref="SpatialComfortProfile"/> fields onto <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ApplyToSomatic(
        in SpatialComfortProfile profile,
        ref UnifiedSomaticState somatic)
    {
        somatic.Species = profile.Species;
        somatic.SpatialComfortOffset = profile.ContinuousMoodOffset;
        somatic.PoissonBreakHazardRate = profile.PoissonBreakHazardRate;

        if (profile.IsConfined)
        {
            somatic.Flags |= UnifiedSomaticState.FlagConfined;
        }
        else
        {
            somatic.Flags &= unchecked((ushort)~UnifiedSomaticState.FlagConfined);
        }

        if (profile.IsDeprivedOfSky)
        {
            somatic.Flags |= UnifiedSomaticState.FlagDeprivedOfSky;
        }
        else
        {
            somatic.Flags &= unchecked((ushort)~UnifiedSomaticState.FlagDeprivedOfSky);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateDwarfPsychology(
        in EnclosureVoxelScan scan,
        ref SpatialComfortProfile profile)
    {
        // Dwarf Rule A: Tight 1-block crawlways (headroom <= 1)
        if (scan.IsTightCrawlway)
        {
            profile.IsConfined = true;
            profile.ContinuousMoodOffset = TightCrawlwayPenaltyMood;
            profile.PoissonBreakHazardRate = BasePoissonBreakHazardRate * 1.5f;
            profile.State = SpatialPsychologyState.CrampedConfinement;
            profile.AcuteClaustrophobiaSeverity = 0.75f;
            return;
        }

        // Dwarf Rule B: Cramped quarters (< 3x3 e.g. 2x2 prison cell)
        if (scan.IsCrampedQuarters)
        {
            profile.IsConfined = true;
            profile.ContinuousMoodOffset = CrampedCellPenaltyMood;
            profile.PoissonBreakHazardRate = BasePoissonBreakHazardRate;
            profile.State = SpatialPsychologyState.CrampedConfinement;
            profile.AcuteClaustrophobiaSeverity = 0.50f;
            return;
        }

        // Dwarf Rule C: Vaulted Subterranean Acclimation
        // Dwarfs in underground spaces with adequate room (>= 3x3) and headroom thrive in deep stone!
        profile.IsConfined = false;
        profile.AcuteClaustrophobiaSeverity = 0.0f;
        profile.PoissonBreakHazardRate = 0.0f;

        if (scan.HasOverheadSolid)
        {
            // Underground vaulted hall or grand cavern: +3 Joy of Deep Stone
            profile.ContinuousMoodOffset = DwarfDeepStoneJoyMood;
            profile.State = SpatialPsychologyState.DeepStoneJoy;
        }
        else
        {
            // Surface / open sky: neutral baseline for dwarfs
            profile.ContinuousMoodOffset = 0.0f;
            profile.State = SpatialPsychologyState.Content;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void EvaluateHumanElfPsychology(
        in EnclosureVoxelScan scan,
        ref SpatialComfortProfile profile,
        float speciesMultiplier)
    {
        // Human/Elf Rule A: Tight crawlway (headroom <= 1)
        if (scan.IsTightCrawlway)
        {
            profile.IsConfined = true;
            profile.ContinuousMoodOffset = TightCrawlwayPenaltyMood * speciesMultiplier - 5.0f;
            profile.PoissonBreakHazardRate = BasePoissonBreakHazardRate * 2.5f * speciesMultiplier;
            profile.State = SpatialPsychologyState.ClaustrophobicPanic;
            profile.AcuteClaustrophobiaSeverity = 1.0f;
            return;
        }

        // Human/Elf Rule B: Low ceiling headroom (<= 2 blocks headroom)
        if (scan.HeadroomY <= 2.0f && scan.HasOverheadSolid)
        {
            profile.IsConfined = scan.IsCrampedQuarters;
            float crampedPenalty = scan.IsCrampedQuarters ? -5.0f : 0.0f;
            profile.ContinuousMoodOffset = (AcuteLowHeadroomPenaltyMood + crampedPenalty) * speciesMultiplier;
            profile.PoissonBreakHazardRate = BasePoissonBreakHazardRate * 2.0f * speciesMultiplier;
            profile.State = SpatialPsychologyState.ClaustrophobicPanic;
            profile.AcuteClaustrophobiaSeverity = 0.85f;
            return;
        }

        // Human/Elf Rule C: Cramped cell even with high ceiling
        if (scan.IsCrampedQuarters)
        {
            profile.IsConfined = true;
            profile.ContinuousMoodOffset = CrampedCellPenaltyMood * speciesMultiplier;
            profile.PoissonBreakHazardRate = BasePoissonBreakHazardRate * 1.25f * speciesMultiplier;
            profile.State = SpatialPsychologyState.CrampedConfinement;
            profile.AcuteClaustrophobiaSeverity = 0.60f;
            return;
        }

        profile.IsConfined = false;

        // Human/Elf Rule D: Prolonged Underground Sky Deprivation (> 1,200 ticks / 20s)
        if (profile.IsDeprivedOfSky)
        {
            if (profile.UndergroundTicks > SkyDeprivationThresholdTicks)
            {
                long excessTicks = profile.UndergroundTicks - SkyDeprivationThresholdTicks;
                float overtimeRatio = Math.Clamp((float)excessTicks / 1200.0f, 0.0f, 3.0f);
                float melatoninFactor = MathF.Max(overtimeRatio, profile.CircadianMelatoninLevel * 0.9f);

                // Continuous gloom mood penalty: -4.0 base progressing down to -12.0
                float gloomPenalty = (-4.0f - (melatoninFactor * 2.5f)) * speciesMultiplier;
                profile.ContinuousMoodOffset = gloomPenalty;

                // Continuous Poisson hazard rate
                profile.PoissonBreakHazardRate = (0.02f + (melatoninFactor * 0.035f)) * speciesMultiplier;
                profile.AcuteClaustrophobiaSeverity = Math.Clamp(0.2f + (melatoninFactor * 0.25f), 0.0f, 1.0f);

                if (profile.PoissonBreakHazardRate >= 0.08f)
                {
                    profile.State = SpatialPsychologyState.DesperateTunneling;
                }
                else
                {
                    profile.State = SpatialPsychologyState.ClaustrophobicPanic;
                }
            }
            else
            {
                // Tolerating the cavern during initial exploration
                profile.ContinuousMoodOffset = 0.0f;
                profile.PoissonBreakHazardRate = 0.0f;
                profile.State = SpatialPsychologyState.Content;
                profile.AcuteClaustrophobiaSeverity = 0.0f;
            }
        }
        else
        {
            // Outdoors under open sky
            profile.ContinuousMoodOffset = 0.0f;
            profile.PoissonBreakHazardRate = 0.0f;
            profile.State = SpatialPsychologyState.Content;
            profile.AcuteClaustrophobiaSeverity = 0.0f;
        }
    }

    /// <summary>
    /// Deterministically checks if a continuous Poisson hazard rate triggers an acute mental break event
    /// during the current simulation step (60Hz discrete tick).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool RollPoissonBreak(in SpatialComfortProfile profile, float deterministicRoll01)
    {
        if (profile.PoissonBreakHazardRate <= 0.0f) return false;
        // Step probability: p = lambda * dt where dt = 1/60s
        float stepProbability = profile.PoissonBreakHazardRate * (1.0f / 60.0f);
        return deterministicRoll01 < stepProbability;
    }

    /// <summary>
    /// Applies active pharmacological suppression (e.g. Hearty Dwarven Ale intoxication) to subterranean
    /// spatial claustrophobia and adds warmth and camaraderie mood bonuses.
    /// Pure C#, 0-byte steady-state GC allocation (Law I, Law V, Law XI).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ApplyPharmacologicalSuppression(
        ref SpatialComfortProfile profile,
        float claustrophobiaSuppression,
        float warmthAndCamaraderieMood)
    {
        if (claustrophobiaSuppression > 0.001f)
        {
            float suppressionFactor = Math.Clamp(1.0f - claustrophobiaSuppression, 0.0f, 1.0f);
            profile.AcuteClaustrophobiaSeverity *= suppressionFactor;
            profile.PoissonBreakHazardRate *= suppressionFactor;

            // Suppress negative claustrophobic mood penalty
            if (profile.ContinuousMoodOffset < 0.0f)
            {
                profile.ContinuousMoodOffset *= suppressionFactor;
            }

            // High suppression soothes acute panic back to content
            if (profile.State == SpatialPsychologyState.ClaustrophobicPanic && claustrophobiaSuppression >= 0.50f)
            {
                profile.State = SpatialPsychologyState.Content;
            }
        }

        // Add warmth and camaraderie mood boost
        profile.ContinuousMoodOffset += warmthAndCamaraderieMood;
    }
}
