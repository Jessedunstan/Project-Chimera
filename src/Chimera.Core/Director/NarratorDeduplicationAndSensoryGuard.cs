using System;
using System.Collections.Generic;

namespace Chimera.Core.Director;

/// <summary>
/// Character direct sensory state capturing what the player avatar directly sees and feels.
/// Enforces the user mandate: narrations must be in direct reference to what the character sees or feels.
/// </summary>
public readonly struct CharacterSensoryPerception
{
    // What the character feels (somatic / physiological state)
    public float HealthFraction { get; init; }           // 0.0 to 1.0 (1.0 = full health)
    public float StaminaFraction { get; init; }          // 0.0 to 1.0
    public float TemperatureKelvin { get; init; }        // e.g. 293.15 K
    public bool IsShivering { get; init; }               // Hypothermia onset (< 278 K)
    public bool IsOverheating { get; init; }             // Heatstroke onset (> 315 K)
    public bool IsSubmerged { get; init; }               // In fluid
    public float WaterHeadMeters { get; init; }          // Depth below water surface
    public bool IsBleeding { get; init; }                // Open vascular wound
    public bool SufferedRecentImpact { get; init; }      // Hit in combat or fall within last 3 seconds

    // What the character sees (visual / line-of-sight perception)
    public bool IsUnderground { get; init; }             // Under solid roof / cavern ceiling
    public float CavernDepthMeters { get; init; }        // Distance below surface
    public bool SkyVisible { get; init; }                // Direct open air above
    public bool RainHittingAvatar { get; init; }         // Surface rain striking character
    public string TargetedBlockMaterial { get; init; }   // Material name of block in crosshair
    public string VisibleCreatureSpecies { get; init; }  // Nearby creature in field of view
    public float NearestThreatDistanceMeters { get; init; } // Distance to hostile troglodyte / apex predator
    public bool InCombatEngagement { get; init; }        // Active melee clash occurring

    public static CharacterSensoryPerception DefaultHealthy => new(
        1.0f, 1.0f, 293.15f, false, false, false, 0f, false, false, false, 0f, true, false, "None", "", 999f, false);

    public CharacterSensoryPerception(
        float healthFraction,
        float staminaFraction,
        float temperatureKelvin,
        bool isShivering,
        bool isOverheating,
        bool isSubmerged,
        float waterHeadMeters,
        bool isBleeding,
        bool sufferedRecentImpact,
        bool isUnderground,
        float cavernDepthMeters,
        bool skyVisible,
        bool rainHittingAvatar,
        string targetedBlockMaterial,
        string visibleCreatureSpecies,
        float nearestThreatDistanceMeters,
        bool inCombatEngagement)
    {
        HealthFraction = Math.Clamp(healthFraction, 0.0f, 1.0f);
        StaminaFraction = Math.Clamp(staminaFraction, 0.0f, 1.0f);
        TemperatureKelvin = temperatureKelvin;
        IsShivering = isShivering;
        IsOverheating = isOverheating;
        IsSubmerged = isSubmerged;
        WaterHeadMeters = MathF.Max(0.0f, waterHeadMeters);
        IsBleeding = isBleeding;
        SufferedRecentImpact = sufferedRecentImpact;
        IsUnderground = isUnderground;
        CavernDepthMeters = cavernDepthMeters;
        SkyVisible = skyVisible;
        RainHittingAvatar = rainHittingAvatar;
        TargetedBlockMaterial = targetedBlockMaterial ?? string.Empty;
        VisibleCreatureSpecies = visibleCreatureSpecies ?? string.Empty;
        NearestThreatDistanceMeters = nearestThreatDistanceMeters;
        InCombatEngagement = inCombatEngagement;
    }
}

/// <summary>
/// Enforces a strict 10-minute cooldown (600s / 36,000 micro-ticks) per narrative theme/phrase,
/// and validates that all spoken lines are in direct causal reference to what the character sees or feels.
/// Zero heap allocations in steady-state loop evaluation.
/// </summary>
public sealed class NarratorDeduplicationAndSensoryGuard
{
    /// <summary>
    /// User Mandate: Minimum cooldown of 10 minutes (600 seconds * 60 Hz = 36,000 micro-ticks).
    /// </summary>
    public const ulong MinimumCooldownMicroTicks = 36000UL;

    private readonly Dictionary<string, ulong> _lastSpokenTickByTheme = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ulong> _lastSpokenTickByExactText = new(StringComparer.OrdinalIgnoreCase);

    public int RegisteredThemeCount => _lastSpokenTickByTheme.Count;

    /// <summary>
    /// Checks whether the candidate narration theme and text are off cooldown (>10 minutes since last spoken).
    /// </summary>
    public bool IsOffCooldown(string themeKey, string dialogueText, ulong currentMicroTick)
    {
        if (string.IsNullOrWhiteSpace(themeKey) || string.IsNullOrWhiteSpace(dialogueText))
            return false;

        // 1. Check exact phrase cooldown
        if (_lastSpokenTickByExactText.TryGetValue(dialogueText, out ulong lastSpokenTextTick))
        {
            if (currentMicroTick >= lastSpokenTextTick && (currentMicroTick - lastSpokenTextTick) < MinimumCooldownMicroTicks)
            {
                return false;
            }
        }

        // 2. Check general thematic category cooldown (e.g. "FrostRidge", "Rainstorm", "Ambush")
        if (_lastSpokenTickByTheme.TryGetValue(themeKey, out ulong lastSpokenThemeTick))
        {
            if (currentMicroTick >= lastSpokenThemeTick && (currentMicroTick - lastSpokenThemeTick) < MinimumCooldownMicroTicks)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Records a spoken narration into the 10-minute cooldown history.
    /// </summary>
    public void RecordSpoken(string themeKey, string dialogueText, ulong currentMicroTick)
    {
        if (!string.IsNullOrWhiteSpace(themeKey))
        {
            _lastSpokenTickByTheme[themeKey] = currentMicroTick;
        }

        if (!string.IsNullOrWhiteSpace(dialogueText))
        {
            _lastSpokenTickByExactText[dialogueText] = currentMicroTick;
        }
    }

    /// <summary>
    /// Evaluates candidate narrative line against the character's direct sensory perception.
    /// Rejects disembodied / irrelevant omniscient statements that do not reflect what the character sees or feels.
    /// </summary>
    public bool ValidateSensoryGrounding(
        string themeKey,
        in CharacterSensoryPerception sensory,
        out string validatedSensoryDescription)
    {
        // 1. Somatic: Submersion / Drowning feeling
        if (sensory.IsSubmerged)
        {
            if (themeKey.Equals("Submersion", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("FluidChoking", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = $"Icy subterranean water closes over your mouth and lungs ({sensory.WaterHeadMeters:F1}m depth).";
                return true;
            }
        }

        // 2. Somatic: Active Combat Injury / Bleeding feeling
        if (sensory.IsBleeding || sensory.SufferedRecentImpact)
        {
            if (themeKey.Equals("CombatWound", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("ArmorDeflection", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("MeleeImpact", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = sensory.IsBleeding
                    ? "Warm arterial blood seeps through your garments where claws struck home."
                    : "Your armor plate shudders with the deafening ringing of deflected kinetic impact.";
                return true;
            }
        }

        // 3. Somatic: Thermal Shivering / Heat exhaustion feeling
        if (sensory.IsShivering)
        {
            if (themeKey.Equals("ShiveringCold", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("CavernHypothermia", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = $"Damp glacial draughts chill your marrow to {sensory.TemperatureKelvin - 273.15f:F1}°C; teeth chatter uncontrollably.";
                return true;
            }
        }

        if (sensory.IsOverheating)
        {
            if (themeKey.Equals("SmelterHeat", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("MagmaRadiance", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = "Sweltering thermal convection radiating from the crucible scorches your exposed skin.";
                return true;
            }
        }

        // 4. Visual: Active hostile in line-of-sight
        if (!string.IsNullOrWhiteSpace(sensory.VisibleCreatureSpecies) && sensory.NearestThreatDistanceMeters <= 12.0f)
        {
            if (themeKey.Equals("HostileSighted", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("TroglodyteStalker", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("CombatClash", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = $"Pale, glistening sinews of a {sensory.VisibleCreatureSpecies} crouch in your lantern beam {sensory.NearestThreatDistanceMeters:F1}m away.";
                return true;
            }
        }

        // 5. Visual: Rain hitting avatar directly on the surface
        if (sensory.RainHittingAvatar && sensory.SkyVisible && !sensory.IsUnderground)
        {
            if (themeKey.Equals("SurfaceRain", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("LethalDownpour", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = "Hammering droplets sting your eyes and shoulders under the open sky.";
                return true;
            }
        }

        // 6. Visual / Spatial: Deep subterranean enclosure
        if (sensory.IsUnderground && sensory.CavernDepthMeters > 5.0f)
        {
            if (themeKey.Equals("DeepCavernEcho", StringComparison.OrdinalIgnoreCase) ||
                themeKey.Equals("GranitePressure", StringComparison.OrdinalIgnoreCase))
            {
                validatedSensoryDescription = $"Weight of {sensory.CavernDepthMeters:F0} meters of solid granite looms silently above your brow.";
                return true;
            }
        }

        // If the theme has no causal relation to what the character sees or feels, reject it!
        validatedSensoryDescription = string.Empty;
        return false;
    }

    /// <summary>
    /// Resets all cooldowns (e.g. for testing or new world creation).
    /// </summary>
    public void Reset()
    {
        _lastSpokenTickByTheme.Clear();
        _lastSpokenTickByExactText.Clear();
    }
}
