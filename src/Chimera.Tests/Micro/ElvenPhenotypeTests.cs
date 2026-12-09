using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Races;
using Xunit;

namespace Chimera.Tests.Micro;

public sealed class ElvenPhenotypeTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    private static readonly SliderId[] ElvenSliders =
    {
        SliderId.ElvenStature, SliderId.ElvenBodyMassIndex, SliderId.ElvenLegLengthRatio, SliderId.ElvenStrideFroude,
        SliderId.ElvenGripStrength, SliderId.ElvenLifespanYears, SliderId.ElvenCanopyAffinity, SliderId.ElvenSkyNeed,
        SliderId.ElvenNatureSanctity, SliderId.ElvenSongShapingPower, SliderId.ElvenBridgeSpanLimit, SliderId.ElvenDwellingSpacing,
        SliderId.ElvenForageRange, SliderId.ElvenVigilance, SliderId.ElvenGriefSensitivity, SliderId.ElvenTraitVariation,
        SliderId.ElvenSettlementPopulation, SliderId.ElvenNeedCycleSeconds, SliderId.ElvenNeedRecoveryRatio, SliderId.ElvenTalanWidth,
        SliderId.ElvenBridgeSagRatio, SliderId.ElvenLanternsPerTalan, SliderId.ElvenLanternGlow, SliderId.ElvenRitualAnthropophagy,
        SliderId.ElvenMercantileHonesty, SliderId.ElvenSlaveryTolerance
    };

    /// <summary>A slider value that differs from the default and stays inside the registered range.</summary>
    private static float ShiftedValue(SliderId id)
    {
        Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def));
        float towardMax = def.DefaultValue + ((def.MaxValue - def.DefaultValue) * 0.5f);
        float towardMin = def.DefaultValue + ((def.MinValue - def.DefaultValue) * 0.5f);
        return MathF.Abs(towardMax - def.DefaultValue) >= MathF.Abs(towardMin - def.DefaultValue) ? towardMax : towardMin;
    }

    [Fact]
    public void ElvenSliders_AllRegistered_InThe600Block_WithDefaultInsideRange()
    {
        var bank = new ContinuousParameterBank();
        foreach (SliderId id in ElvenSliders)
        {
            Assert.InRange((int)id, 600, 629);
            Assert.True((int)id < 1024);
            Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def), $"{id} is not registered.");
            Assert.True(def.MinValue < def.MaxValue, $"{id} has an empty range.");
            Assert.InRange(def.DefaultValue, def.MinValue, def.MaxValue);
            Assert.Equal(def.DefaultValue, bank.GetSliderValue(id));
            Assert.Equal(def.DefaultValue, bank.GetSliderValue(id.ToString()));
            Assert.StartsWith("Elven", def.Name, StringComparison.Ordinal);
        }

        // Every enum member of the block is covered by this test list.
        int inBlock = 0;
        foreach (SliderId id in Enum.GetValues<SliderId>())
        {
            if ((int)id >= 600 && (int)id < 630) // 630+ is the surface climate block
            {
                inBlock++;
                Assert.Contains(id, ElvenSliders);
            }
        }
        Assert.Equal(ElvenSliders.Length, inBlock);
    }

    [Fact]
    public void ElvenSliders_SetSliderValue_ClampsToRegisteredRange()
    {
        var bank = new ContinuousParameterBank();
        foreach (SliderId id in ElvenSliders)
        {
            Assert.True(ContinuousParameterBank.TryGetDefinition(id, out SliderDefinition def));

            bank.SetSliderValue(id, def.MaxValue + 1000.0f);
            Assert.Equal(def.MaxValue, bank.GetSliderValue(id));

            bank.SetSliderValue(id, def.MinValue - 1000.0f);
            Assert.Equal(def.MinValue, bank.GetSliderValue(id));
        }
    }

    [Fact]
    public void ElvenPhenotype_EveryTrait_ChangesWhenItsSliderChanges()
    {
        var baseline = ElvenPhenotype.FromParameterBank(new ContinuousParameterBank(), TestSeed);

        static ElvenPhenotype With(SliderId id)
        {
            var bank = new ContinuousParameterBank();
            bank.SetSliderValue(id, ShiftedValue(id));
            return ElvenPhenotype.FromParameterBank(bank, TestSeed);
        }

        ElvenPhenotype stature = With(SliderId.ElvenStature);
        Assert.NotEqual(baseline.StatureM, stature.StatureM);
        Assert.NotEqual(baseline.LegLengthM, stature.LegLengthM);
        Assert.NotEqual(baseline.MassKg, stature.MassKg);
        Assert.NotEqual(baseline.WalkSpeedMps, stature.WalkSpeedMps);
        Assert.NotEqual(baseline.ClimbSpeedMps, stature.ClimbSpeedMps);

        ElvenPhenotype build = With(SliderId.ElvenBodyMassIndex);
        Assert.NotEqual(baseline.MassKg, build.MassKg);
        Assert.NotEqual(baseline.ClimbSpeedMps, build.ClimbSpeedMps);
        Assert.Equal(baseline.StatureM, build.StatureM);

        ElvenPhenotype legs = With(SliderId.ElvenLegLengthRatio);
        Assert.NotEqual(baseline.LegLengthM, legs.LegLengthM);
        Assert.NotEqual(baseline.WalkSpeedMps, legs.WalkSpeedMps);

        Assert.NotEqual(baseline.WalkSpeedMps, With(SliderId.ElvenStrideFroude).WalkSpeedMps);

        ElvenPhenotype grip = With(SliderId.ElvenGripStrength);
        Assert.NotEqual(baseline.GripForceN, grip.GripForceN);
        Assert.NotEqual(baseline.ClimbSpeedMps, grip.ClimbSpeedMps);
        Assert.Equal(baseline.WalkSpeedMps, grip.WalkSpeedMps);

        Assert.NotEqual(baseline.LifespanYears, With(SliderId.ElvenLifespanYears).LifespanYears);
        Assert.NotEqual(baseline.CanopyAffinity01, With(SliderId.ElvenCanopyAffinity).CanopyAffinity01);
        Assert.NotEqual(baseline.SkyNeed01, With(SliderId.ElvenSkyNeed).SkyNeed01);
        Assert.NotEqual(baseline.Vigilance01, With(SliderId.ElvenVigilance).Vigilance01);
        Assert.NotEqual(baseline.GriefSensitivity, With(SliderId.ElvenGriefSensitivity).GriefSensitivity);
        Assert.NotEqual(baseline.SongShapingVoxelsPerSecond, With(SliderId.ElvenSongShapingPower).SongShapingVoxelsPerSecond);
        Assert.NotEqual(baseline.ForageRangeM, With(SliderId.ElvenForageRange).ForageRangeM);

        // The variation slider is the width of the per-individual noise: it moves every noisy trait.
        ElvenPhenotype variation = With(SliderId.ElvenTraitVariation);
        Assert.NotEqual(baseline.StatureM, variation.StatureM);
        Assert.NotEqual(baseline.CanopyAffinity01, variation.CanopyAffinity01);
        Assert.NotEqual(baseline.MetabolicPaceScale, variation.MetabolicPaceScale);
    }

    [Fact]
    public void ElvenPhenotype_ZeroVariation_EqualsSliderValues_AndDerivedTraitsFollowPhysicalLaws()
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenTraitVariation, 0.0f);
        ElvenPhenotype p = ElvenPhenotype.FromParameterBank(bank, TestSeed);

        float stature = bank.GetSliderValue(SliderId.ElvenStature);
        float bmi = bank.GetSliderValue(SliderId.ElvenBodyMassIndex);
        float legRatio = bank.GetSliderValue(SliderId.ElvenLegLengthRatio);
        float froude = bank.GetSliderValue(SliderId.ElvenStrideFroude);
        float grip = bank.GetSliderValue(SliderId.ElvenGripStrength);

        Assert.Equal(stature, p.StatureM);
        Assert.Equal(stature * legRatio, p.LegLengthM, 5);
        Assert.Equal(bmi * stature * stature, p.MassKg, 3);
        Assert.Equal(MathF.Sqrt(froude * ElvenPhenotype.StandardGravity * stature * legRatio), p.WalkSpeedMps, 5);
        Assert.Equal(grip, p.GripForceN, 3);
        Assert.Equal(p.WalkSpeedMps * (1.0f - (p.MassKg * ElvenPhenotype.StandardGravity / grip)), p.ClimbSpeedMps, 5);
        Assert.Equal(1.0f, p.MetabolicPaceScale, 5);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenForageRange), p.ForageRangeM, 3);
        Assert.Equal((int)MathF.Ceiling(stature), p.HeadroomVoxels);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenLifespanYears), p.LifespanYears);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenCanopyAffinity), p.CanopyAffinity01);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenSkyNeed), p.SkyNeed01);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenVigilance), p.Vigilance01);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenGriefSensitivity), p.GriefSensitivity);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenSongShapingPower), p.SongShapingVoxelsPerSecond);

        // The default elf is the slender biped of the species catalog: about 58 kg at 1.88 m.
        Assert.InRange(p.MassKg, 57.0f, 59.0f);
        Assert.True(p.ClimbSpeedMps > 0.0f && p.ClimbSpeedMps < p.WalkSpeedMps);

        // Honest physics: a heavier elf with the same grip climbs slower, and an elf too heavy for its grip cannot climb.
        bank.SetSliderValue(SliderId.ElvenBodyMassIndex, 24.0f);
        ElvenPhenotype heavy = ElvenPhenotype.FromParameterBank(bank, TestSeed);
        Assert.True(heavy.MassKg > p.MassKg);
        Assert.True(heavy.ClimbSpeedMps < p.ClimbSpeedMps);
        Assert.Equal(p.WalkSpeedMps, heavy.WalkSpeedMps);
        Assert.True(heavy.MetabolicPaceScale == 1.0f, "With zero variation every elf has the slider-mean mass.");

        bank.SetSliderValue(SliderId.ElvenGripStrength, 200.0f);
        Assert.Equal(0.0f, ElvenPhenotype.FromParameterBank(bank, TestSeed).ClimbSpeedMps);
    }

    [Fact]
    public void ElvenPhenotype_SameSeedIsIdentical_DifferentSeedDiffers_AndTraitsStayInSliderRange()
    {
        var bank = new ContinuousParameterBank();
        ElvenPhenotype a = ElvenPhenotype.FromParameterBank(bank, TestSeed);
        ElvenPhenotype again = ElvenPhenotype.FromParameterBank(bank, TestSeed);
        ElvenPhenotype other = ElvenPhenotype.FromParameterBank(bank, TestSeed + 1UL);

        Assert.Equal(a.StatureM, again.StatureM);
        Assert.Equal(a.MassKg, again.MassKg);
        Assert.Equal(a.WalkSpeedMps, again.WalkSpeedMps);
        Assert.Equal(a.ClimbSpeedMps, again.ClimbSpeedMps);
        Assert.Equal(a.CanopyAffinity01, again.CanopyAffinity01);
        Assert.Equal(a.SongShapingVoxelsPerSecond, again.SongShapingVoxelsPerSecond);

        Assert.NotEqual(a.StatureM, other.StatureM);
        Assert.NotEqual(a.MassKg, other.MassKg);
        Assert.NotEqual(a.SongShapingVoxelsPerSecond, other.SongShapingVoxelsPerSecond);

        // A crowd of individuals spreads around the slider value and never leaves the registered range.
        Assert.True(ContinuousParameterBank.TryGetDefinition(SliderId.ElvenStature, out SliderDefinition statureDef));
        Assert.True(ContinuousParameterBank.TryGetDefinition(SliderId.ElvenCanopyAffinity, out SliderDefinition canopyDef));
        float min = float.MaxValue;
        float max = float.MinValue;
        double sum = 0.0;
        const int crowd = 2000;
        for (int i = 0; i < crowd; i++)
        {
            ElvenPhenotype p = ElvenPhenotype.FromParameterBank(bank, ElvenGenome.Mix(TestSeed, (ulong)i));
            Assert.InRange(p.StatureM, statureDef.MinValue, statureDef.MaxValue);
            Assert.InRange(p.CanopyAffinity01, canopyDef.MinValue, canopyDef.MaxValue);
            min = MathF.Min(min, p.StatureM);
            max = MathF.Max(max, p.StatureM);
            sum += p.StatureM;
        }

        float mean = (float)(sum / crowd);
        Assert.InRange(mean, statureDef.DefaultValue * 0.99f, statureDef.DefaultValue * 1.01f);
        Assert.True(max - min > statureDef.DefaultValue * 0.2f, "Individuals must differ.");
    }

    [Fact]
    public void ElvenCultureProfile_DerivesEthicsAndTabooFromSliders()
    {
        var bank = new ContinuousParameterBank();
        ElvenCultureProfile culture = ElvenCultureProfile.FromParameterBank(bank);

        // The slider defaults reproduce the stock elven ethics, without literals in the module.
        Assert.Equal(DfEntityEthicProfile.CreateElvenEthics(), culture.Ethics);
        Assert.Equal(1.0f, culture.WoodTabooStrength01);
        Assert.Equal(bank.GetSliderValue(SliderId.ElvenGriefSensitivity), culture.GriefPerLostTreeHealth);
        Assert.Equal(culture.GriefPerLostTreeHealth, culture.GrievancePerLostTreeHealth);

        bank.SetSliderValue(SliderId.ElvenNatureSanctity, 0.25f);
        bank.SetSliderValue(SliderId.ElvenRitualAnthropophagy, -0.5f);
        bank.SetSliderValue(SliderId.ElvenMercantileHonesty, 0.9f);
        bank.SetSliderValue(SliderId.ElvenSlaveryTolerance, 0.1f);
        bank.SetSliderValue(SliderId.ElvenGriefSensitivity, 80.0f);
        bank.SetSliderValue(SliderId.ElvenVigilance, 0.9f);
        ElvenCultureProfile changed = ElvenCultureProfile.FromParameterBank(bank);

        Assert.Equal(new DfEntityEthicProfile(0.25f, 0.1f, -0.5f, 0.9f), changed.Ethics);
        Assert.Equal(0.25f, changed.WoodTabooStrength01);
        Assert.Equal(80.0f, changed.GriefPerLostTreeHealth);
        Assert.Equal(20.0f, changed.GrievancePerLostTreeHealth);
        Assert.Equal(0.9f, changed.Vigilance01);

        // A culture that exploits nature holds no grievance over trees, and the stock friction rule agrees.
        bank.SetSliderValue(SliderId.ElvenNatureSanctity, -0.5f);
        ElvenCultureProfile exploiters = ElvenCultureProfile.FromParameterBank(bank);
        Assert.Equal(0.0f, exploiters.WoodTabooStrength01);
        Assert.Equal(0.0f, exploiters.GrievancePerLostTreeHealth);

        float friction = 0.0f;
        DfTradeAndDiplomacyEngine.AccumulateLoggingFriction(ref friction, culture.Ethics, felledTreesCount: 30);
        Assert.True(friction > 0.0f);
    }

    [Fact]
    public void ElvenGenome_Recombine_IsDeterministic_BlendsParents_AndDriftsWithTheVariationSlider()
    {
        float variation = new ContinuousParameterBank().GetSliderValue(SliderId.ElvenTraitVariation);
        ElvenGenome mother = ElvenGenome.CreateFounder(TestSeed, variation);
        ElvenGenome father = ElvenGenome.CreateFounder(TestSeed ^ 0xABCDEFUL, variation);
        Assert.NotEqual(mother, father);
        Assert.Equal(mother, ElvenGenome.CreateFounder(TestSeed, variation));

        ElvenGenome child = ElvenGenome.Recombine(in mother, in father, stepSeed: 7UL, variation);
        ElvenGenome childAgain = ElvenGenome.Recombine(in mother, in father, stepSeed: 7UL, variation);
        ElvenGenome sibling = ElvenGenome.Recombine(in mother, in father, stepSeed: 8UL, variation);
        Assert.Equal(child, childAgain);
        Assert.NotEqual(child, sibling);
        Assert.Equal(1u, child.Generation);

        // Without drift a child gene lies between the parent genes.
        ElvenGenome pure = ElvenGenome.Recombine(in mother, in father, stepSeed: 7UL, traitVariation: 0.0f);
        Assert.InRange(pure.StatureGene, MathF.Min(mother.StatureGene, father.StatureGene), MathF.Max(mother.StatureGene, father.StatureGene));
        Assert.InRange(pure.SongGene, MathF.Min(mother.SongGene, father.SongGene), MathF.Max(mother.SongGene, father.SongGene));

        // Over generations of random mating the spread of a gene stays near the slider value (stationary drift).
        const int populationSize = 512;
        var population = new ElvenGenome[populationSize];
        var next = new ElvenGenome[populationSize];
        for (int i = 0; i < populationSize; i++)
        {
            population[i] = ElvenGenome.CreateFounder(ElvenGenome.Mix(TestSeed, (ulong)i), variation);
        }

        for (int generation = 0; generation < 12; generation++)
        {
            for (int i = 0; i < populationSize; i++)
            {
                int a = (int)(ElvenGenome.Mix(TestSeed + (ulong)generation, (ulong)(i * 2)) % populationSize);
                int b = (int)(ElvenGenome.Mix(TestSeed + (ulong)generation, (ulong)((i * 2) + 1)) % populationSize);
                next[i] = ElvenGenome.Recombine(in population[a], in population[b], (ulong)((generation * populationSize) + i), variation);
            }
            (population, next) = (next, population);
        }

        double sumSq = 0.0;
        for (int i = 0; i < populationSize; i++)
        {
            sumSq += population[i].StatureGene * population[i].StatureGene;
            Assert.Equal(12u, population[i].Generation);
        }

        float spread = (float)Math.Sqrt(sumSq / populationSize);
        Assert.InRange(spread, variation * 0.6f, variation * 1.5f);

        // The genome expresses against the current sliders: a changed slider moves the child's trait.
        var bank = new ContinuousParameterBank();
        ElvenPhenotype before = ElvenPhenotype.FromGenome(bank, in child);
        bank.SetSliderValue(SliderId.ElvenStature, 2.2f);
        ElvenPhenotype after = ElvenPhenotype.FromGenome(bank, in child);
        Assert.True(after.StatureM > before.StatureM);
    }

    [Fact]
    public void ElvenPhenotypeAndGenome_AreBlittable_AndBuildWithZeroAllocation()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenPhenotype>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenGenome>());
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<ElvenCultureProfile>());

        var bank = new ContinuousParameterBank();
        float variation = bank.GetSliderValue(SliderId.ElvenTraitVariation);
        ElvenGenome mother = ElvenGenome.CreateFounder(1UL, variation);
        ElvenGenome father = ElvenGenome.CreateFounder(2UL, variation);
        float sink = 0.0f;
        for (int i = 0; i < 100; i++)
        {
            sink += ElvenPhenotype.FromParameterBank(bank, (ulong)i).MassKg;
            sink += ElvenGenome.Recombine(in mother, in father, (ulong)i, variation).StatureGene;
            sink += ElvenCultureProfile.FromParameterBank(bank).WoodTabooStrength01;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            sink += ElvenPhenotype.FromParameterBank(bank, (ulong)i).MassKg;
            sink += ElvenGenome.Recombine(in mother, in father, (ulong)i, variation).StatureGene;
            sink += ElvenCultureProfile.FromParameterBank(bank).WoodTabooStrength01;
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(sink > 0.0f);
        Assert.Equal(0L, after - before);
    }
}
