using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Items;

/// <summary>The rune that a rune stone sets into an item. One rune for each item; a new effect is a new value and a row in <see cref="RuneEnchanting.EffectFor"/>.</summary>
public enum RuneEnchantment : byte
{
    None = 0,
    /// <summary>On a Diver Air Bladder: its extra breath is <see cref="RuneEnchantSettings.DeepBreathFactor"/> times that of a plain bladder.</summary>
    DeepBreath = 1,
    /// <summary>On a Miner's Safety Torch: the light that the Hero carries reaches <see cref="RuneEnchantSettings.FarLightFactor"/> times as far.</summary>
    FarLight = 2,
    /// <summary>On a Malachor V shard: its magnetic lift is <see cref="RuneEnchantSettings.LodestoneFactor"/> times that of a plain shard; its mass stays.</summary>
    Lodestone = 3
}

/// <summary>The sliders of rune enchanting (1128 - 1131).</summary>
public readonly struct RuneEnchantSettings
{
    /// <summary>The extra breath of a deep-breath bladder, as a multiple of the extra breath of a plain bladder.</summary>
    public float DeepBreathFactor { get; init; }
    /// <summary>Seconds that the Hero holds still to set a rune into an item.</summary>
    public float EnchantSeconds { get; init; }
    /// <summary>The light range of the Hero with a far-light torch, as a multiple of the range with a plain torch.</summary>
    public float FarLightFactor { get; init; }
    /// <summary>The magnetic lift of a lodestone Malachor V shard, as a multiple of the lift of a plain shard of the same mass.</summary>
    public float LodestoneFactor { get; init; }

    public static RuneEnchantSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static RuneEnchantSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new RuneEnchantSettings
        {
            DeepBreathFactor = bank.GetSliderValue(SliderId.RuneDeepBreathFactor),
            EnchantSeconds = bank.GetSliderValue(SliderId.RuneEnchantSeconds),
            FarLightFactor = bank.GetSliderValue(SliderId.RuneFarLightFactor),
            LodestoneFactor = bank.GetSliderValue(SliderId.RuneLodestoneFactor),
        };
    }
}

/// <summary>
/// Rune stones of the wandering mages enchant items. A carried rune stone is used up and sets its rune into a carried item
/// that can take one (<see cref="EffectFor"/>) and has none yet. The effect then works through the existing rule of the item:
/// for the Diver Air Bladder, the breath rule (<see cref="ExtraBreaths"/> feeds <c>FluidSubmersionState.ApplyBreathingAids</c>);
/// for the Miner's Safety Torch, the Hero lantern range of the cavern atmosphere (<see cref="LightRangeFactor"/>); for the
/// Malachor V shard, the carried magnetic buoyancy (<see cref="MalachorLiftKg"/> feeds <c>ShatteredSpireBuoyancyEngine</c>).
/// No heap allocation.
/// </summary>
public static class RuneEnchanting
{
    /// <summary>The rune that a rune stone sets into an item of this kind; None when the item cannot take a rune.</summary>
    public static RuneEnchantment EffectFor(SimItemArchetypeId archetype) => archetype switch
    {
        SimItemArchetypeId.DiverAirBladder => RuneEnchantment.DeepBreath,
        SimItemArchetypeId.MinersSafetyTorch => RuneEnchantment.FarLight,
        SimItemArchetypeId.ShatteredSpireShard => RuneEnchantment.Lodestone,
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

    /// <summary>The factor on the Hero's light range: <paramref name="farLightFactor"/> when <paramref name="bag"/> holds a far-light torch, else 1.</summary>
    public static float LightRangeFactor(SimItemContainer bag, float farLightFactor)
    {
        ArgumentNullException.ThrowIfNull(bag);
        for (int i = 0; i < bag.Capacity; i++)
        {
            if (bag.IsSlotOccupied(i) && bag.GetSlot(i).Archetype == SimItemArchetypeId.MinersSafetyTorch && bag.GetSlot(i).Enchantment == RuneEnchantment.FarLight) return farLightFactor;
        }
        return 1f;
    }

    /// <summary>Carried Malachor V mass in <paramref name="bag"/>, kg (the real mass; a rune does not change it).</summary>
    public static float MalachorMassKg(SimItemContainer bag) => MalachorKg(bag, 1f);

    /// <summary>The Malachor V mass that pulls on the magnetic field, kg: a plain shard its mass, a lodestone shard <paramref name="lodestoneFactor"/> times its mass.</summary>
    public static float MalachorLiftKg(SimItemContainer bag, float lodestoneFactor) => MalachorKg(bag, lodestoneFactor);

    private static float MalachorKg(SimItemContainer bag, float lodestoneFactor)
    {
        ArgumentNullException.ThrowIfNull(bag);
        float kg = 0f;
        for (int i = 0; i < bag.Capacity; i++)
        {
            if (!bag.IsSlotOccupied(i)) continue;
            ref readonly var item = ref bag.GetSlot(i);
            if (item.Archetype != SimItemArchetypeId.ShatteredSpireShard) continue;
            kg += item.Enchantment == RuneEnchantment.Lodestone ? item.MassKg * lodestoneFactor : item.MassKg;
        }
        return kg;
    }
}
