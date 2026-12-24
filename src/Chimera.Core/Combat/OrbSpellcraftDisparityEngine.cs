using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Possession;

namespace Chimera.Core.Combat;

public enum SpellcasterLineageKind : byte
{
    UnbondedNovice = 0,
    NpcWizard = 1,
    OrbBondedDescendant = 2,
    OrbBondedPlayerEqual = 3,
    OrbBondedPlayerSuperior = 4
}

public enum SpellAspectKind : byte
{
    Thermal = 0,  // +Heat / Pyre
    Cryo = 1,     // -Heat / Frost
    Kinetic = 2,  // Concussive impulse / cratering
    Hydro = 3,    // Deluge water injection
    Aero = 4,     // Gale shear & dispersal
    Aether = 5    // First-Soul phase-lock amplifier
}

/// <summary>
/// Continuous slider-backed settings for <see cref="OrbSpellcraftDisparityEngine"/> (Law V compliant).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct OrbSpellcraftSettings
{
    public readonly float OrbSpellcraftSynergyMultiplier;
    public readonly float NpcWizardSpellEfficiency;
    public readonly float DescendantResonanceDecay;

    public OrbSpellcraftSettings(
        float orbSpellcraftSynergyMultiplier,
        float npcWizardSpellEfficiency,
        float descendantResonanceDecay)
    {
        OrbSpellcraftSynergyMultiplier = Math.Clamp(orbSpellcraftSynergyMultiplier, 1.0f, 5.0f);
        NpcWizardSpellEfficiency = Math.Clamp(npcWizardSpellEfficiency, 0.05f, 1.0f);
        DescendantResonanceDecay = Math.Clamp(descendantResonanceDecay, 0.25f, 1.0f);
    }

    public static OrbSpellcraftSettings Default => new(1.85f, 0.42f, 0.88f);

    public static OrbSpellcraftSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new OrbSpellcraftSettings(
            bank.GetSliderValue(SliderId.OrbSpellcraftSynergyMultiplier),
            bank.GetSliderValue(SliderId.NpcWizardSpellEfficiency),
            bank.GetSliderValue(SliderId.OrbSpellcraftDescendantDecay));
    }
}

/// <summary>
/// Unmanaged combinatorial spell recipe combining up to 3 aspects with environmental adaptation parameters.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct OrbSpellcraftRecipe
{
    public SpellcasterLineageKind Lineage;
    public OrbBondRank BondRank;
    public byte GenerationDepth; // 0 = original player, 1+ = descendants
    public SpellAspectKind PrimaryAspect;
    public SpellAspectKind SecondaryAspect;
    public SpellAspectKind TertiaryAspect;
    public byte AspectCount;
    public float AmbientHumidity01;
    public float TargetArmorResilience01;
    public bool EnableEnvironmentalAdaptation;
}

/// <summary>
/// Quantitative disparity output contrasting Orb-bonded lineage spellcraft vs unbonded NPC wizard spellcraft.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SpellcraftEvaluationResult
{
    public SpellcasterLineageKind Lineage;
    public SpellCastKind ResultingCastKind;
    public float SpellcraftEfficiency;
    public float CombinedPotencyMultiplier;
    public float EntropyWasteRatio01;
    public float ManaCostMultiplier;
    public float MisfireRisk01;
    public byte MaxAllowedCombinations;
    public byte EffectiveCombinedAspects;
    public bool CanAdaptMidFlight;
    public bool EnvironmentalAdaptationApplied;
    public bool Misfired;
    public float EffectiveDeltaTempK;
    public float EffectiveDeltaWaterH;
    public float EffectiveBlastSpeedMs;
    public float EffectiveRadiusMeters;
    public uint LoreEntryId;
}

/// <summary>
/// Explicit First-Soul &amp; NPC Wizard Spellcraft Lore registry (REQ-ORB-04).
/// Static readonly metadata; zero steady-state tick allocation.
/// </summary>
public static class OrbSpellcraftLore
{
    public const uint LoreIdFirstSoulConduit = 1;
    public const uint LoreIdDescendantEcho = 2;
    public const uint LoreIdNpcWizardScaffolding = 3;

    public static string GetLoreEntry(uint loreEntryId) => loreEntryId switch
    {
        LoreIdFirstSoulConduit =>
            "First-Soul Resonance: Because the Hero bonded at coming-of-age with an unbroken primordial Soul Orb, " +
            "spell aspects phase-lock inside the orb's coherent lattice rather than colliding in open air, multiplying combinatorial yield and adapting cleanly to ambient humidity and armor.",
        LoreIdDescendantEcho =>
            "Inherited Bloodline Conduit: Descendants of the First-Soul bearer retain a harmonic fraction of the orb's phase-locking memory, " +
            "preserving multi-aspect spell fusion across generations while attenuating gently per generation.",
        _ =>
            "Rune-Scaffolding Disparity (NPC Wizard): Unbonded mortal wizards lack an awakened First-Soul conduit; " +
            "even learned mages must force multi-aspect spells through brittle external incantation scaffolding, losing energy to thermodynamic entropy and risking misfire."
    };
}

/// <summary>
/// Pure C# 60Hz Combinatorial Orb Spellcraft &amp; NPC Wizard Disparity Engine (REQ-ORB-04).
/// Evaluates <c>OrbSpellcraft</c> combinations, environmental adaptation, descendant resonance,
/// and <c>NpcWizardSpell</c> efficiency disparity with deterministic <see cref="DeterministicPrng"/> and zero steady-state GC.
/// </summary>
public sealed class OrbSpellcraftDisparityEngine
{
    public const int MaxStoredRecipes = 16;

    private readonly OrbSpellcraftRecipe[] _adaptedRecipes = new OrbSpellcraftRecipe[MaxStoredRecipes];
    private int _recipeCount;
    private DeterministicPrng _prng = new(0x5AE1104BUL);
    private SpellcraftEvaluationResult _lastPlayerEvaluation;
    private SpellcraftEvaluationResult _lastNpcWizardEvaluation;

    public int StoredRecipeCount => _recipeCount;
    public SpellcraftEvaluationResult LastPlayerEvaluation => _lastPlayerEvaluation;
    public SpellcraftEvaluationResult LastNpcWizardEvaluation => _lastNpcWizardEvaluation;

    public void Reset(ulong seed)
    {
        _prng = new DeterministicPrng(seed == 0 ? 0x5AE1104BUL : seed);
        Array.Clear(_adaptedRecipes, 0, _adaptedRecipes.Length);
        _recipeCount = 0;
        _lastPlayerEvaluation = default;
        _lastNpcWizardEvaluation = default;
    }

    public bool TryRegisterAdaptedRecipe(in OrbSpellcraftRecipe recipe, out int slotIndex)
    {
        if (_recipeCount >= MaxStoredRecipes)
        {
            slotIndex = MaxStoredRecipes - 1;
            _adaptedRecipes[slotIndex] = recipe;
            return true;
        }
        slotIndex = _recipeCount++;
        _adaptedRecipes[slotIndex] = recipe;
        return true;
    }

    /// <summary>
    /// Evaluates combinatorial spellcraft efficiency, adaptation, and physical spell deltas for either
    /// an orb-bonded Hero/descendant or an unbonded NPC wizard.
    /// </summary>
    public SpellcraftEvaluationResult EvaluateSpellcraft(
        in OrbSpellcraftRecipe recipe,
        in OrbSpellcraftSettings settings,
        bool rollMisfire = true)
    {
        byte requestedAspects = (byte)Math.Clamp((int)recipe.AspectCount, 1, 3);
        float baseEfficiency = ComputeLineageEfficiency(recipe, in settings, out byte maxCombo, out bool canAdapt, out uint loreId);

        byte effectiveAspects = Math.Min(requestedAspects, maxCombo);
        bool isSynergisticPair = effectiveAspects >= 2 && recipe.PrimaryAspect != recipe.SecondaryAspect;
        bool isTriad = effectiveAspects >= 3 && recipe.TertiaryAspect != recipe.PrimaryAspect && recipe.TertiaryAspect != recipe.SecondaryAspect;

        float comboBonus = 1.0f;
        if (isSynergisticPair) comboBonus += 0.35f;
        if (isTriad) comboBonus += 0.45f;

        // Unbonded NPC wizards suffer compounding entropy waste when attempting >1 aspect simultaneously
        float entropyWaste = 0.0f;
        float misfireRisk = 0.0f;
        if (recipe.Lineage == SpellcasterLineageKind.NpcWizard || recipe.Lineage == SpellcasterLineageKind.UnbondedNovice)
        {
            float extraComplexity = MathF.Max(0.0f, requestedAspects - 1.0f);
            entropyWaste = Math.Clamp(0.28f + extraComplexity * 0.22f, 0.15f, 0.78f);
            misfireRisk = Math.Clamp(0.08f + extraComplexity * 0.18f, 0.05f, 0.55f);
        }
        else
        {
            entropyWaste = Math.Clamp(0.04f + recipe.GenerationDepth * 0.03f, 0.02f, 0.25f);
            misfireRisk = 0.0f;
        }

        bool misfired = rollMisfire && misfireRisk > 0.0f && _prng.NextFloat01() < misfireRisk;
        float potency = baseEfficiency * comboBonus * (1.0f - entropyWaste * 0.5f);
        if (misfired) potency *= 0.35f;

        float manaCostMult = (1.0f + 0.30f * (effectiveAspects - 1)) / MathF.Max(0.35f, baseEfficiency);
        SpellCastKind castKind = MapAspectsToCastKind(recipe.PrimaryAspect, recipe.SecondaryAspect, effectiveAspects);

        ComputeBasePhysicalDeltas(castKind, out float deltaTempK, out float deltaWaterH, out float blastSpeed, out float radius);

        // Environmental & target adaptation unique to orb-bonded casters
        bool adapted = false;
        if (canAdapt && recipe.EnableEnvironmentalAdaptation)
        {
            adapted = true;
            // Counteract ambient humidity quenching on thermal casts, or amplify kinetic shear against armored targets
            if (deltaTempK > 0.0f && recipe.AmbientHumidity01 > 0.3f)
            {
                deltaTempK *= 1.0f + 0.45f * Math.Clamp(recipe.AmbientHumidity01, 0.0f, 1.0f);
            }
            if (recipe.TargetArmorResilience01 > 0.2f)
            {
                blastSpeed *= 1.0f + 0.35f * Math.Clamp(recipe.TargetArmorResilience01, 0.0f, 1.0f);
            }
        }

        // Apply secondary/tertiary aspect fusion modifiers
        if (effectiveAspects >= 2)
        {
            ApplyAspectFusion(recipe.SecondaryAspect, potency, ref deltaTempK, ref deltaWaterH, ref blastSpeed, ref radius);
        }
        if (effectiveAspects >= 3)
        {
            ApplyAspectFusion(recipe.TertiaryAspect, potency * 0.65f, ref deltaTempK, ref deltaWaterH, ref blastSpeed, ref radius);
        }

        var result = new SpellcraftEvaluationResult
        {
            Lineage = recipe.Lineage,
            ResultingCastKind = castKind,
            SpellcraftEfficiency = baseEfficiency,
            CombinedPotencyMultiplier = potency,
            EntropyWasteRatio01 = entropyWaste,
            ManaCostMultiplier = manaCostMult,
            MisfireRisk01 = misfireRisk,
            MaxAllowedCombinations = maxCombo,
            EffectiveCombinedAspects = effectiveAspects,
            CanAdaptMidFlight = canAdapt,
            EnvironmentalAdaptationApplied = adapted,
            Misfired = misfired,
            EffectiveDeltaTempK = deltaTempK * potency,
            EffectiveDeltaWaterH = deltaWaterH * potency,
            EffectiveBlastSpeedMs = blastSpeed * MathF.Sqrt(MathF.Max(0.25f, potency)),
            EffectiveRadiusMeters = radius * (0.85f + 0.15f * MathF.Min(potency, 3.0f)),
            LoreEntryId = loreId
        };

        if (recipe.Lineage is SpellcasterLineageKind.NpcWizard or SpellcasterLineageKind.UnbondedNovice)
            _lastNpcWizardEvaluation = result;
        else
            _lastPlayerEvaluation = result;

        return result;
    }

    /// <summary>
    /// Evaluates an NPC wizard attempting the same combinatorial spell recipe (REQ-ORB-04 disparity).
    /// </summary>
    public SpellcraftEvaluationResult EvaluateNpcWizardSpell(
        SpellAspectKind primary,
        SpellAspectKind secondary,
        byte aspectCount,
        in OrbSpellcraftSettings settings)
    {
        var npcRecipe = new OrbSpellcraftRecipe
        {
            Lineage = SpellcasterLineageKind.NpcWizard,
            BondRank = OrbBondRank.UnbondedProtoLight,
            GenerationDepth = 0,
            PrimaryAspect = primary,
            SecondaryAspect = secondary,
            TertiaryAspect = SpellAspectKind.Aether,
            AspectCount = aspectCount,
            AmbientHumidity01 = 0.5f,
            TargetArmorResilience01 = 0.5f,
            EnableEnvironmentalAdaptation = false
        };
        return EvaluateSpellcraft(in npcRecipe, in settings, rollMisfire: true);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ComputeLineageEfficiency(
        in OrbSpellcraftRecipe recipe,
        in OrbSpellcraftSettings settings,
        out byte maxCombo,
        out bool canAdapt,
        out uint loreId)
    {
        switch (recipe.Lineage)
        {
            case SpellcasterLineageKind.OrbBondedPlayerSuperior:
                maxCombo = 3;
                canAdapt = true;
                loreId = OrbSpellcraftLore.LoreIdFirstSoulConduit;
                return settings.OrbSpellcraftSynergyMultiplier;

            case SpellcasterLineageKind.OrbBondedPlayerEqual:
                maxCombo = 3;
                canAdapt = true;
                loreId = OrbSpellcraftLore.LoreIdFirstSoulConduit;
                return 1.0f + (settings.OrbSpellcraftSynergyMultiplier - 1.0f) * 0.82f;

            case SpellcasterLineageKind.OrbBondedDescendant:
                maxCombo = 3;
                canAdapt = true;
                loreId = OrbSpellcraftLore.LoreIdDescendantEcho;
                float decay = MathF.Pow(settings.DescendantResonanceDecay, Math.Max(1, (int)recipe.GenerationDepth));
                return MathF.Max(1.05f, settings.OrbSpellcraftSynergyMultiplier * decay);

            case SpellcasterLineageKind.NpcWizard:
                maxCombo = 2;
                canAdapt = false;
                loreId = OrbSpellcraftLore.LoreIdNpcWizardScaffolding;
                return settings.NpcWizardSpellEfficiency;

            default:
                maxCombo = 1;
                canAdapt = false;
                loreId = OrbSpellcraftLore.LoreIdNpcWizardScaffolding;
                return settings.NpcWizardSpellEfficiency * 0.65f;
        }
    }

    private static SpellCastKind MapAspectsToCastKind(SpellAspectKind primary, SpellAspectKind secondary, byte aspectCount)
    {
        if (aspectCount >= 2 && primary == SpellAspectKind.Kinetic || secondary == SpellAspectKind.Kinetic)
        {
            if (primary == SpellAspectKind.Kinetic) return SpellCastKind.ConcussiveOrb;
        }
        return primary switch
        {
            SpellAspectKind.Cryo => SpellCastKind.RimeLance,
            SpellAspectKind.Hydro => SpellCastKind.CloudburstCall,
            SpellAspectKind.Aero => SpellCastKind.GaleSurge,
            SpellAspectKind.Kinetic => SpellCastKind.ConcussiveOrb,
            _ => SpellCastKind.PyreBolt
        };
    }

    private static void ComputeBasePhysicalDeltas(
        SpellCastKind kind,
        out float deltaTempK,
        out float deltaWaterH,
        out float blastSpeed,
        out float radius)
    {
        switch (kind)
        {
            case SpellCastKind.PyreBolt:
                deltaTempK = 440.0f; deltaWaterH = 0.0f; blastSpeed = 4.5f; radius = 3.8f; break;
            case SpellCastKind.RimeLance:
                deltaTempK = -115.0f; deltaWaterH = 0.14f; blastSpeed = 0.6f; radius = 3.8f; break;
            case SpellCastKind.ConcussiveOrb:
                deltaTempK = 320.0f; deltaWaterH = 0.0f; blastSpeed = 12.0f; radius = 4.8f; break;
            case SpellCastKind.CloudburstCall:
                deltaTempK = -12.0f; deltaWaterH = 0.42f; blastSpeed = 2.8f; radius = 4.5f; break;
            default:
                deltaTempK = -6.0f; deltaWaterH = 0.0f; blastSpeed = 13.0f; radius = 5.0f; break;
        }
    }

    private static void ApplyAspectFusion(
        SpellAspectKind aspect,
        float potency,
        ref float deltaTempK,
        ref float deltaWaterH,
        ref float blastSpeed,
        ref float radius)
    {
        switch (aspect)
        {
            case SpellAspectKind.Thermal:
                deltaTempK += 165.0f;
                break;
            case SpellAspectKind.Cryo:
                deltaTempK -= 85.0f;
                break;
            case SpellAspectKind.Kinetic:
                blastSpeed += 4.2f;
                radius += 0.6f;
                break;
            case SpellAspectKind.Hydro:
                deltaWaterH += 0.22f;
                break;
            case SpellAspectKind.Aero:
                radius += 1.1f;
                blastSpeed += 2.5f;
                break;
            case SpellAspectKind.Aether:
                radius += 0.8f * MathF.Min(potency, 2.0f);
                break;
        }
    }
}
