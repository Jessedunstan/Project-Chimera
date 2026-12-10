using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Anatomy;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

public sealed class VoiceEntityIndexTests
{
    private static readonly VoiceEntityIndex Index = VoiceEntityIndex.CreateDefault(VoiceResolverSettings.FromBank(new ContinuousParameterBank()));

    private static (VoiceResolveResult Result, VoiceEntityRef[] Ranked) Resolve(string phrase, uint mask = VoiceKindMask.All)
    {
        var ranked = new VoiceEntityRef[8];
        var result = Index.Resolve(phrase, ranked, mask);
        return (result, ranked);
    }

    // Hits: synonyms from the table and names from the registries (word order, plural, case).
    [Theory]
    [InlineData("hat", SimItemArchetypeId.SporeFilterGasMask)]
    [InlineData("cap", SimItemArchetypeId.SporeFilterGasMask)]
    [InlineData("gas mask", SimItemArchetypeId.SporeFilterGasMask)]
    [InlineData("pick", SimItemArchetypeId.IronPickaxe)]
    [InlineData("pickaxe", SimItemArchetypeId.IronPickaxe)]
    [InlineData("Iron Pickaxe", SimItemArchetypeId.IronPickaxe)]
    [InlineData("pickaxe iron", SimItemArchetypeId.IronPickaxe)]
    [InlineData("pickaxes", SimItemArchetypeId.IronPickaxe)]
    [InlineData("shovel", SimItemArchetypeId.ExcavationSpade)]
    [InlineData("sword", SimItemArchetypeId.GladiusSword)]
    [InlineData("torch", SimItemArchetypeId.MinersSafetyTorch)]
    [InlineData("backpack", SimItemArchetypeId.ExpeditionRucksack)]
    [InlineData("water bucket", SimItemArchetypeId.IronBandedWaterBucket)]
    [InlineData("granite block", SimItemArchetypeId.GraniteVoxelBlock)]
    [InlineData("dwarven ale", SimItemArchetypeId.HeartyDwarvenAle)]
    [InlineData("the battleaxe", SimItemArchetypeId.SteelBattleaxe)]
    [InlineData("berserker draught", SimItemArchetypeId.BerserkerWarDraught)]
    public void Resolve_ItemNames_ReturnTheItemArchetype(string phrase, SimItemArchetypeId expected)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.False(result.IsMiss);
        Assert.False(result.IsAmbiguous);
        Assert.Equal(VoiceEntityKind.Item, ranked[0].Kind);
        Assert.Equal((ushort)expected, ranked[0].Id);
    }

    [Theory]
    [InlineData("granite", MaterialId.RockGranite)]
    [InlineData("GRANITE", MaterialId.RockGranite)]
    [InlineData("limestone", MaterialId.RockLimestone)]
    [InlineData("iron", MaterialId.MetalIron)]
    [InlineData("lava", MaterialId.LiquidMagma)]
    [InlineData("adamantine", MaterialId.MetalAdamantine)]
    [InlineData("rock salt", MaterialId.RockRockSalt)]
    public void Resolve_MaterialNames_ReturnTheMaterial(string phrase, MaterialId expected)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.False(result.IsAmbiguous);
        Assert.Equal(VoiceEntityKind.Material, ranked[0].Kind);
        Assert.Equal((ushort)expected, ranked[0].Id);
    }

    [Theory]
    [InlineData("left ear", PawnBodyPartIndex.LeftEar, VoiceSide.Left)]
    [InlineData("right eye", PawnBodyPartIndex.RightEye, VoiceSide.Right)]
    [InlineData("ribs", PawnBodyPartIndex.Ribcage, VoiceSide.None)]
    [InlineData("guts", PawnBodyPartIndex.Stomach, VoiceSide.None)]
    [InlineData("heart", PawnBodyPartIndex.Heart, VoiceSide.None)]
    public void Resolve_BodyPartNames_ReturnThePartAndSide(string phrase, PawnBodyPartIndex expected, VoiceSide side)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.False(result.IsAmbiguous);
        Assert.Equal(VoiceEntityKind.BodyPart, ranked[0].Kind);
        Assert.Equal((ushort)expected, ranked[0].Id);
        Assert.Equal(side, result.Side);
    }

    [Theory]
    [InlineData("shelter", VoiceEntityKind.Place, "shelter")]
    [InlineData("the forge", VoiceEntityKind.Place, "forge")]
    [InlineData("trade depot", VoiceEntityKind.Place, "trade_depot")]
    [InlineData("stockpile", VoiceEntityKind.Place, "colony")]
    [InlineData("dining hall", VoiceEntityKind.Blueprint, "dwarven_vaulted_dining_hall")]
    [InlineData("colonists", VoiceEntityKind.Actor, "Colonist")]
    [InlineData("dwarves", VoiceEntityKind.Actor, "Colonist")]
    [InlineData("elves", VoiceEntityKind.Actor, "Elf")]
    [InlineData("forgotten beast", VoiceEntityKind.Actor, "ForgottenBeast")]
    public void Resolve_PlacesBlueprintsActors_ReturnTheKey(string phrase, VoiceEntityKind kind, string key)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.False(result.IsAmbiguous);
        Assert.Equal(kind, ranked[0].Kind);
        Assert.Equal(key, Index.GetKey(ranked[0]));
    }

    // Typing errors.
    [Theory]
    [InlineData("pikaxe", VoiceEntityKind.Item, "iron_pickaxe")]
    [InlineData("granit", VoiceEntityKind.Material, "RockGranite")]
    [InlineData("shelterr", VoiceEntityKind.Place, "shelter")]
    [InlineData("lantren", VoiceEntityKind.Item, "soul_lantern")]
    [InlineData("colonsts", VoiceEntityKind.Actor, "Colonist")]
    public void Resolve_Typos_FindTheNearName_WithLowerConfidence(string phrase, VoiceEntityKind kind, string key)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.False(result.IsMiss);
        Assert.Equal(kind, ranked[0].Kind);
        Assert.Equal(key, Index.GetKey(ranked[0]));
        Assert.InRange(ranked[0].Confidence, 0.5f, 0.99f);
    }

    [Fact]
    public void Resolve_SeveredEar_IsBodyPartEarWithStateSevered()
    {
        var (result, ranked) = Resolve("severed ear");

        Assert.Equal(VoiceEntityState.Severed, result.State);
        Assert.Equal(VoiceEntityKind.BodyPart, ranked[0].Kind);
        Assert.Equal(2, result.CandidateCount);
        Assert.Contains(ranked[..2], r => r.Id == (ushort)PawnBodyPartIndex.LeftEar);
        Assert.Contains(ranked[..2], r => r.Id == (ushort)PawnBodyPartIndex.RightEar);
        Assert.True(result.IsAmbiguous); // the phrase does not say which ear
    }

    [Fact]
    public void Resolve_SeveredLeftEar_IsOneEar()
    {
        var (result, ranked) = Resolve("the severed left ear");

        Assert.Equal(VoiceEntityState.Severed, result.State);
        Assert.False(result.IsAmbiguous);
        Assert.Equal((ushort)PawnBodyPartIndex.LeftEar, ranked[0].Id);
    }

    // Ambiguity returns ranked candidates.
    [Theory]
    [InlineData("rock")]
    [InlineData("stone")]
    public void Resolve_Rock_ReturnsRankedStoneMaterials(string phrase)
    {
        var (result, ranked) = Resolve(phrase);

        Assert.True(result.IsAmbiguous);
        Assert.True(result.CandidateCount >= 4);
        for (int i = 0; i < result.CandidateCount; i++)
        {
            Assert.Equal(VoiceEntityKind.Material, ranked[i].Kind);
            var category = MaterialRegistry.GetCategory((MaterialId)ranked[i].Id);
            Assert.True(category is MaterialCategory.SedimentaryRock or MaterialCategory.MetamorphicRock or MaterialCategory.IgneousExtrusiveRock or MaterialCategory.IgneousIntrusiveRock, $"{(MaterialId)ranked[i].Id} is {category}");
            if (i > 0) Assert.True(ranked[i].Confidence <= ranked[i - 1].Confidence);
        }
    }

    [Fact]
    public void Resolve_Crossbow_IsAmbiguousUntilTheKindIsGiven()
    {
        var (all, _) = Resolve("crossbow");
        var (items, ranked) = Resolve("crossbow", VoiceKindMask.Item);

        Assert.True(all.IsAmbiguous);
        Assert.False(items.IsAmbiguous);
        Assert.Equal((ushort)SimItemArchetypeId.HuntingCrossbow, ranked[0].Id);
    }

    [Fact]
    public void Resolve_Forge_PrefersPlaceOrBlueprintByKindMask()
    {
        var (_, places) = Resolve("forge", VoiceKindMask.Place);
        var (_, blueprints) = Resolve("forge", VoiceKindMask.Blueprint);

        Assert.Equal("forge", Index.GetKey(places[0]));
        Assert.Equal("geothermal_caldera_forge", Index.GetKey(blueprints[0]));
    }

    // Misses.
    [Theory]
    [InlineData("banana")]
    [InlineData("xyzzy")]
    [InlineData("")]
    [InlineData("the a an")]
    [InlineData("show")]
    public void Resolve_UnknownWords_AreAMiss(string phrase)
    {
        var (result, _) = Resolve(phrase);

        Assert.True(result.IsMiss);
        Assert.False(result.IsAmbiguous);
    }

    [Fact]
    public void Resolve_IsDeterministic()
    {
        var (a, rankedA) = Resolve("rock");
        var (b, rankedB) = Resolve("rock");

        Assert.Equal(a, b);
        Assert.Equal(rankedA, rankedB);
    }

    [Fact]
    public void Build_NewTableWord_WorksWithNoCodeChange()
    {
        var index = VoiceEntityIndex.Build("item | IronPickaxe | widget\nplace | barn | big red house\n", VoiceResolverSettings.FromBank(new ContinuousParameterBank()));
        var ranked = new VoiceEntityRef[4];

        Assert.Equal(1, index.Resolve("widget", ranked).CandidateCount);
        Assert.Equal((ushort)SimItemArchetypeId.IronPickaxe, ranked[0].Id);
        index.Resolve("big red house", ranked);
        Assert.Equal("barn", index.GetKey(ranked[0]));
        // Registry names work with an empty table.
        index.Resolve("granite", ranked);
        Assert.Equal((ushort)MaterialId.RockGranite, ranked[0].Id);
    }

    [Fact]
    public void PersonNames_ComeFromTheTable()
    {
        Assert.Contains("Urist", Index.PersonNames);
        var index = VoiceEntityIndex.Build("name | | Kib, Rovod\n", VoiceResolverSettings.FromBank(new ContinuousParameterBank()));
        Assert.Equal(new[] { "Kib", "Rovod" }, index.PersonNames);
    }

    [Fact]
    public void Build_UnknownRegistryKey_FailsWithAClearMessage()
    {
        var ex = Assert.Throws<FormatException>(() => VoiceEntityIndex.Build("item | NoSuchItem | thing\n", VoiceResolverSettings.FromBank(new ContinuousParameterBank())));
        Assert.Contains("NoSuchItem", ex.Message);
    }

    [Fact]
    public void Resolve_DoesNotAllocate()
    {
        var ranked = new VoiceEntityRef[8];
        string[] phrases = { "hat", "severed left ear", "pikaxe", "rock", "go to the shelter", "banana" };
        foreach (string p in phrases) Index.Resolve(p, ranked); // warm-up

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            foreach (string p in phrases) Index.Resolve(p, ranked);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }
}
