using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Items;

/// <summary>The session file holds the Hero backpack (version 2), and a version 1 file or a bad backpack section still loads the rest.</summary>
public sealed class PlayerSessionFileTests
{
    private const ulong Seed = 0x03249654F4F44954UL;

    private static SimItemContainer NewBackpack() => new(101, new FixedString64("Hero Expedition Backpack"), capacity: 18, maxWeightKg: 80f);

    private static SimItemContainer KitWithEnchantedBladder()
    {
        var bag = NewBackpack();
        var torch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch);
        bag.TryInsertItem(ref torch, out _);
        var bladder = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.DiverAirBladder, crafterEntityId: 7, ownerEntityId: 9, quality: SimItemQuality.Fine, microTick: 1234);
        bag.TryInsertAt(5, ref bladder);
        var stone = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.Runestone);
        bag.TryInsertItem(ref stone, out _);
        Assert.True(RuneEnchanting.TryEnchant(bag, SimItemArchetypeId.DiverAirBladder, out _));
        return bag;
    }

    [Fact]
    public void Backpack_RoundTrip_KeepsEveryItemAndTheRune()
    {
        var bag = KitWithEnchantedBladder();
        var state = new PlayerSessionState(Seed, 461.5f, 70.25f, -341.5f, 0.5f, -0.25f, 3, 1765000000L);

        string text = PlayerSessionFile.Write(in state, bag);
        Assert.True(PlayerSessionFile.TryRead(text, Seed, out var loaded));
        Assert.Equal(state.PositionX, loaded.PositionX);
        Assert.Equal(state.PositionY, loaded.PositionY);
        Assert.Equal(state.ActiveHotbarSlot, loaded.ActiveHotbarSlot);
        Assert.Equal(state.SavedUnixSeconds, loaded.SavedUnixSeconds);
        Assert.NotNull(loaded.HeroBackpackJson);

        var restored = NewBackpack();
        Assert.True(PlayerSessionFile.TryReadBackpack(loaded.HeroBackpackJson!, restored, out string error), error);
        Assert.Equal(bag.ItemCount, restored.ItemCount);
        Assert.Equal(bag.TotalMassKg, restored.TotalMassKg, 4); // the same items; the running sum adds in another order
        for (int i = 0; i < bag.Capacity; i++)
        {
            Assert.Equal(bag.IsSlotOccupied(i), restored.IsSlotOccupied(i));
            if (bag.IsSlotOccupied(i)) Assert.Equal(bag.GetSlot(i), restored.GetSlot(i));
        }
        ref readonly var b = ref restored.GetSlot(5);
        Assert.Equal(SimItemArchetypeId.DiverAirBladder, b.Archetype);
        Assert.Equal(RuneEnchantment.DeepBreath, b.Enchantment);
        Assert.Equal(SimItemQuality.Fine, b.Quality);
        Assert.Equal(7UL, b.CrafterEntityId);
        Assert.Equal(9UL, b.OwnerEntityId);
        Assert.Equal(1234UL, b.CreationMicroTick);
        Assert.Equal(bag.GetSlot(5).SharpnessRatio, b.SharpnessRatio);
        Assert.Equal(bag.GetSlot(5).ContactAreaMm2, b.ContactAreaMm2);
        // The rune still works through the breath rule after the load.
        Assert.Equal(RuneEnchanting.ExtraBreaths(bag, 3f), RuneEnchanting.ExtraBreaths(restored, 3f));
        // The stone was used up before the save: it is not back after the load.
        for (int i = 0; i < restored.Capacity; i++) Assert.False(restored.IsSlotOccupied(i) && restored.GetSlot(i).Archetype == SimItemArchetypeId.Runestone);
    }

    [Fact]
    public void Backpack_Load_GivesNewItemsIdsAboveTheLoadedOnes()
    {
        var bag = NewBackpack();
        var item = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ExcavationSpade);
        item.InstanceId = 900_000_000UL; // an id from an earlier session, above the counter of this one
        bag.TryInsertItem(ref item, out _);
        string text = PlayerSessionFile.Write(new PlayerSessionState(Seed, 1f, 70f, 1f, 0f, 0f, 1, 0L), bag);
        Assert.True(PlayerSessionFile.TryRead(text, Seed, out var loaded));
        Assert.True(PlayerSessionFile.TryReadBackpack(loaded.HeroBackpackJson!, NewBackpack(), out _));
        Assert.True(SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ExcavationSpade).InstanceId > 900_000_000UL);
    }

    [Fact]
    public void VersionOneSave_WithNoBackpack_StillLoads()
    {
        // The text that the version 1 save code wrote (Godot JSON, tabs, the seed as text).
        string old = "{\n\t\"WorldSeed\": \"" + Seed + "\",\n\t\"PositionX\": 461.5,\n\t\"PositionY\": 70,\n\t\"PositionZ\": -341.5,\n\t\"YawRadians\": 0,\n\t\"PitchRadians\": 0,\n\t\"ActiveHotbarSlot\": 2,\n\t\"SavedUnixSeconds\": 1765000000\n}";
        Assert.True(PlayerSessionFile.TryRead(old, Seed, out var loaded));
        Assert.Equal(461.5f, loaded.PositionX);
        Assert.Equal(70f, loaded.PositionY);
        Assert.Equal(2, loaded.ActiveHotbarSlot);
        Assert.Equal(1765000000L, loaded.SavedUnixSeconds);
        Assert.Null(loaded.HeroBackpackJson); // the Hero keeps the start kit
        Assert.False(PlayerSessionFile.TryRead(old, Seed + 1, out _)); // a save of another seed is not loaded
    }

    [Theory]
    [InlineData("\"Archetype\": 70", "\"Archetype\": 64999")]  // an unknown item kind
    [InlineData("\"Slot\": 5", "\"Slot\": 99")]               // a slot outside the backpack
    [InlineData("\"Enchantment\": 1", "\"Enchantment\": 77")] // an unknown rune
    [InlineData("\"Slot\": 5", "\"Slot\": \"five\"")]         // a wrong value type
    [InlineData("\"Items\": [", "\"Things\": [")]             // no item list
    public void CorruptBackpack_ReportsAnError_AndKeepsTheRestOfTheSave(string from, string to)
    {
        var bag = KitWithEnchantedBladder();
        string text = PlayerSessionFile.Write(new PlayerSessionState(Seed, 461.5f, 70f, -341.5f, 0f, 0f, 4, 5L), bag);
        Assert.Contains(from, text);
        text = text.Replace(from, to);

        Assert.True(PlayerSessionFile.TryRead(text, Seed, out var loaded)); // the position and the hotbar still load
        Assert.Equal(461.5f, loaded.PositionX);
        Assert.Equal(4, loaded.ActiveHotbarSlot);

        var startKit = NewBackpack();
        var torch = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MinersSafetyTorch);
        startKit.TryInsertItem(ref torch, out _);
        var before = NewBackpack();
        before.CopyFrom(startKit);
        Assert.False(PlayerSessionFile.TryReadBackpack(loaded.HeroBackpackJson!, startKit, out string error));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.True(before.ContentEquals(startKit)); // nothing of the bad section is in the backpack
    }

    [Fact]
    public void CorruptBackpack_WrongMassValue_IsRefused()
    {
        var bag = NewBackpack();
        var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.ShatteredSpireShard);
        bag.TryInsertItem(ref shard, out _);
        string text = PlayerSessionFile.Write(new PlayerSessionState(Seed, 1f, 70f, 1f, 0f, 0f, 1, 0L), bag);
        Assert.True(PlayerSessionFile.TryRead(text, Seed, out var loaded));
        string section = System.Text.RegularExpressions.Regex.Replace(loaded.HeroBackpackJson!, "\"MassKg\": [^,]+", "\"MassKg\": -2");
        Assert.False(PlayerSessionFile.TryReadBackpack(section, NewBackpack(), out string error));
        Assert.Contains("mass", error);
    }
}
