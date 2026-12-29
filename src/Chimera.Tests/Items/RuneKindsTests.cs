using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests.Items;

/// <summary>
/// The far-light rune (Miner's Safety Torch) and the lodestone rune (Malachor V shard): each is set with a rune stone through
/// <see cref="RuneEnchanting.TryEnchant"/> and works through the existing rule of its item, with a slider factor.
/// </summary>
public sealed class RuneKindsTests
{
    private static SimItemContainer BagWith(params SimItemArchetypeId[] items)
    {
        var bag = new SimItemContainer(101, new FixedString64("Hero Expedition Backpack"), capacity: 18, maxWeightKg: 80f);
        foreach (var a in items)
        {
            var item = SimItemOwnershipEngine.CreateInstance(a);
            Assert.True(bag.TryInsertItem(ref item, out _));
        }
        return bag;
    }

    private static int Count(SimItemContainer bag, SimItemArchetypeId a)
    {
        int n = 0;
        for (int i = 0; i < bag.Capacity; i++) if (bag.IsSlotOccupied(i) && bag.GetSlot(i).Archetype == a) n++;
        return n;
    }

    [Fact]
    public void Sliders_GiveTheDefaultFactors()
    {
        var s = RuneEnchantSettings.FromBank(new ContinuousParameterBank());
        Assert.Equal(2.0f, s.FarLightFactor);
        Assert.Equal(3.0f, s.LodestoneFactor);
        Assert.Equal(1130, (int)SliderId.RuneFarLightFactor);
        Assert.Equal(1131, (int)SliderId.RuneLodestoneFactor);
    }

    [Fact]
    public void Torch_TakesTheFarLightRune_AndTheLightReachesFurther()
    {
        const float factor = 2.5f;
        var bag = BagWith(SimItemArchetypeId.MinersSafetyTorch, SimItemArchetypeId.Runestone);
        Assert.Equal(RuneEnchantment.FarLight, RuneEnchanting.EffectFor(SimItemArchetypeId.MinersSafetyTorch));
        Assert.Equal(1f, RuneEnchanting.LightRangeFactor(bag, factor)); // a plain torch: the light range of the lantern rule

        Assert.True(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.MinersSafetyTorch, out int slot));
        Assert.Equal(RuneEnchantment.FarLight, bag.GetSlot(slot).Enchantment);
        Assert.Equal(0, Count(bag, SimItemArchetypeId.Runestone)); // the stone is used up
        Assert.Equal(factor, RuneEnchanting.LightRangeFactor(bag, factor));
        Assert.False(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.MinersSafetyTorch, out _)); // no stone left, and one rune for each item
    }

    [Fact]
    public void Shard_TakesTheLodestoneRune_LiftRisesAndMassStays()
    {
        const float factor = 3f;
        var bag = BagWith(SimItemArchetypeId.ShatteredSpireShard, SimItemArchetypeId.ShatteredSpireShard, SimItemArchetypeId.Runestone);
        float mass = RuneEnchanting.MalachorMassKg(bag);
        float shard = SimItemArchetypeRegistry.GetDefinition(SimItemArchetypeId.ShatteredSpireShard).BaseMassKg;
        Assert.Equal(2f * shard, mass, 4);
        Assert.Equal(mass, RuneEnchanting.MalachorLiftKg(bag, factor), 4); // plain shards: the lift mass is the real mass

        Assert.True(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.ShatteredSpireShard, out _));
        Assert.Equal(mass, RuneEnchanting.MalachorMassKg(bag), 4); // the rune does not change the mass (Law X)
        Assert.Equal(shard + (factor * shard), RuneEnchanting.MalachorLiftKg(bag, factor), 4); // one shard pulls factor times
    }

    [Fact]
    public void BuoyancyRule_UsesTheLiftMass_ForTheLift_AndTheRealMass_ForTheWeight()
    {
        const float dry = 75f, kg = 2f, y = 120f;
        var plain = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(dry, kg, y);
        var same = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(dry, kg, y, liftMalachorKg: kg);
        Assert.Equal(plain.EffectiveGravityScale, same.EffectiveGravityScale); // the default keeps the old rule
        var rune = ShatteredSpireBuoyancyEngine.EvaluateCarriedBuoyancy(dry, kg, y, liftMalachorKg: 3f * kg);
        Assert.Equal(plain.DownwardGravityNewtons, rune.DownwardGravityNewtons); // the weight is the real mass
        Assert.Equal(3f * plain.UpwardMagneticLiftNewtons, rune.UpwardMagneticLiftNewtons, 3);
        Assert.True(rune.EffectiveGravityScale < plain.EffectiveGravityScale);
    }

    [Fact]
    public void OtherItems_DoNotTakeARune()
    {
        var bag = BagWith(SimItemArchetypeId.TimberWoodLog, SimItemArchetypeId.Runestone);
        Assert.False(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.TimberWoodLog, out _));
        Assert.Equal(1, Count(bag, SimItemArchetypeId.Runestone));
    }
}
