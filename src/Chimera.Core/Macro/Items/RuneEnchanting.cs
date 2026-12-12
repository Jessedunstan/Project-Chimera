using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Items;

/// <summary>The rune that a rune stone sets into an item. One rune for each item; a new effect is a new value and a row in <see cref="RuneEnchanting.EffectFor"/>.</summary>
public enum RuneEnchantment : byte
{
    None = 0,
    /// <summary>On a Diver Air Bladder: its extra breath is <see cref="RuneEnchantSettings.DeepBreathFactor"/> times that of a plain bladder.</summary>
    DeepBreath = 1
}

/// <summary>The sliders of rune enchanting (1128 - 1129).</summary>
public readonly struct RuneEnchantSettings
{
    /// <summary>The extra breath of a deep-breath bladder, as a multiple of the extra breath of a plain bladder.</summary>
    public float DeepBreathFactor { get; init; }
    /// <summary>Seconds that the Hero holds still to set a rune into an item.</summary>
    public float EnchantSeconds { get; init; }

    public static RuneEnchantSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static RuneEnchantSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new RuneEnchantSettings
        {
            DeepBreathFactor = bank.GetSliderValue(SliderId.RuneDeepBreathFactor),
            EnchantSeconds = bank.GetSliderValue(SliderId.RuneEnchantSeconds),
        };
    }
}

/// <summary>
/// Rune stones of the wandering mages enchant items. A carried rune stone is used up and sets its rune into a carried item
/// that can take one (<see cref="EffectFor"/>) and has none yet. The effect then works through the existing rule of the item:
/// for the Diver Air Bladder, the breath rule (<see cref="ExtraBreaths"/> feeds <c>FluidSubmersionState.ApplyBreathingAids</c>).
/// No heap allocation.
/// </summary>
public static class RuneEnchanting
{
    /// <summary>The rune that a rune stone sets into an item of this kind; None when the item cannot take a rune.</summary>
    public static RuneEnchantment EffectFor(SimItemArchetypeId archetype) => archetype switch
    {
        SimItemArchetypeId.DiverAirBladder => RuneEnchantment.DeepBreath,
        _ => RuneEnchantment.None
    };

    /// <summary>
    /// Uses one rune stone of <paramref name="bag"/> on the first item of kind <paramref name="target"/> that has no rune.
    /// Returns false and changes nothing when the bag has no rune stone, no such item without a rune, or the item cannot take one.
    /// </summary>
    public static bool TryEnchant(SimItemContainer bag, SimItemArchetypeId target, out int slot)
    {
        ArgumentNullException.ThrowIfNull(bag);
        slot = -1;
        var effect = EffectFor(target);
        if (effect == RuneEnchantment.None) return false;
        int stone = -1;
        for (int i = 0; i < bag.Capacity; i++)
        {
            if (!bag.IsSlotOccupied(i)) continue;
            ref readonly var item = ref bag.GetSlot(i);
            if (stone < 0 && item.Archetype == SimItemArchetypeId.Runestone) stone = i;
            if (slot < 0 && item.Archetype == target && item.Enchantment == RuneEnchantment.None) slot = i;
        }
        if (stone < 0 || slot < 0)
        {
            slot = -1;
            return false;
        }
        bag.TryExtractItem(stone, out _); // the stone is used up
        bag.TryExtractItem(slot, out var enchanted);
        enchanted.Enchantment = effect;
        bag.TryInsertAt(slot, ref enchanted);
        return true;
    }

    /// <summary>Extra breaths of the air bladders in <paramref name="bag"/>: a plain bladder gives one, a deep-breath bladder <paramref name="deepBreathFactor"/>.</summary>
    public static float ExtraBreaths(SimItemContainer bag, float deepBreathFactor)
    {
        ArgumentNullException.ThrowIfNull(bag);
        float breaths = 0f;
        for (int i = 0; i < bag.Capacity; i++)
        {
            if (!bag.IsSlotOccupied(i)) continue;
            ref readonly var item = ref bag.GetSlot(i);
            if (item.Archetype != SimItemArchetypeId.DiverAirBladder) continue;
            breaths += item.Enchantment == RuneEnchantment.DeepBreath ? deepBreathFactor : 1f;
        }
        return breaths;
    }
}
