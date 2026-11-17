using System;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests.Micro;

public class EmergentPsychologyAndGeneticsTests
{
    [Fact]
    public void DwarfGenome_Recombine_IsDeterministicForSameSeed()
    {
        var parentA = DwarfGenome.CreateDefault(lineageSeed: 101UL);
        var parentB = DwarfGenome.CreateDefault(lineageSeed: 202UL);

        var child1 = DwarfGenome.Recombine(parentA, parentB, stepSeed: 5555UL);
        var child2 = DwarfGenome.Recombine(parentA, parentB, stepSeed: 5555UL);

        Assert.Equal(child1.LineageHash, child2.LineageHash);
        Assert.Equal(child1.MetabolicRate, child2.MetabolicRate);
        Assert.Equal(child1.CaloricEfficiency, child2.CaloricEfficiency);
        Assert.Equal(child1.ThermalToleranceWidth, child2.ThermalToleranceWidth);
        Assert.Equal(child1.GenerationIndex, parentA.GenerationIndex + 1);
    }

    [Fact]
    public void DwarfGenome_EpigeneticBiasing_MaternalStarvation_TriggersThriftyPhenotypeAndSexSkew()
    {
        var parentA = DwarfGenome.CreateDefault(101UL);
        var parentB = DwarfGenome.CreateDefault(202UL);

        // Child born under well-fed conditions
        var wellFedChild = DwarfGenome.Recombine(parentA, parentB, stepSeed: 9999UL, maternalCaloricReserve: 1.0f);

        // Child born under severe maternal starvation (reserve = 0.10f)
        var starvedChild = DwarfGenome.Recombine(parentA, parentB, stepSeed: 9999UL, maternalCaloricReserve: 0.10f);

        // Thrifty phenotype: child has higher caloric efficiency and dampened metabolic drain
        Assert.True(starvedChild.CaloricEfficiency > wellFedChild.CaloricEfficiency, "Starved gestation should up-regulate caloric efficiency");
        Assert.True(starvedChild.MetabolicRate <= wellFedChild.MetabolicRate, "Starved gestation should down-regulate baseline metabolic burn");
        // Trivers-Willard sex ratio skewing
        Assert.True(starvedChild.FemaleOffspringPropensity > wellFedChild.FemaleOffspringPropensity, "Maternal caloric stress should skew female propensity");
    }

    [Fact]
    public void DwarfGenome_EpigeneticBiasing_ColdAndSulfur_InducesSubterraneanHardening()
    {
        var parentA = DwarfGenome.CreateDefault(101UL);
        var parentB = DwarfGenome.CreateDefault(202UL);

        // Child born in warm benign cavern
        var normalChild = DwarfGenome.Recombine(parentA, parentB, stepSeed: 7777UL, ambientTemperatureKelvin: 295.0f, sulfurHydrologyLevel: 0.0f);

        // Child born in freezing sulfurous volcanic deep
        var hardenedChild = DwarfGenome.Recombine(parentA, parentB, stepSeed: 7777UL, ambientTemperatureKelvin: 250.0f, sulfurHydrologyLevel: 0.80f);

        Assert.True(hardenedChild.ThermalToleranceWidth > normalChild.ThermalToleranceWidth, "Freezing environment should widen thermal tolerance");
        Assert.True(hardenedChild.PainSensitivity < normalChild.PainSensitivity, "Sulfur volcanic atmosphere should induce cuticle/pain desensitization");
    }

    [Fact]
    public void DwarfGenome_SolitaryReplication_LocksAtCap()
    {
        var dwarf = DwarfGenome.CreateDefault(101UL);
        Assert.True(dwarf.CanReproduceSolitary);

        dwarf.OffspringCount = 4;
        Assert.True(dwarf.CanReproduceSolitary);

        dwarf.OffspringCount = 5;
        Assert.False(dwarf.CanReproduceSolitary, "Solitary cloning must lock at 5 offspring requiring obligate peer cross-mating");
    }

    [Fact]
    public void PawnBeliefMask_EvaluatesAndPropagatesSubjectiveBeliefs()
    {
        var alden = PawnBeliefMask.Default;
        var urist = PawnBeliefMask.Default;

        Assert.False(alden.Holds(EpistemicBelief.CaveInImminent));
        Assert.False(alden.Holds(EpistemicBelief.MagmaBreachNearby));

        // Alden observes cave-in hazard at tick 120
        alden.SetBelief(EpistemicBelief.CaveInImminent, currentTick: 120);
        Assert.True(alden.Holds(EpistemicBelief.CaveInImminent));
        Assert.Equal(120UL, alden.LastObservationTick);

        // Alden warns Urist with high trust (0.85)
        PawnBeliefMask.PropagateBelief(ref urist, in alden, relationshipTrust: 0.85f, currentTick: 125);
        Assert.True(urist.Holds(EpistemicBelief.CaveInImminent), "Trusted warning should propagate belief bit");
        Assert.Equal(125UL, urist.LastObservationTick);

        // Low trust stranger tries to propagate false alarm (relationshipTrust = 0.05)
        var stranger = PawnBeliefMask.Default;
        stranger.SetBelief(EpistemicBelief.FoodDepleted, currentTick: 130);

        PawnBeliefMask.PropagateBelief(ref urist, in stranger, relationshipTrust: 0.05f, currentTick: 130);
        Assert.False(urist.Holds(EpistemicBelief.FoodDepleted), "Untrusted gossip should not propagate belief");
    }

    [Fact]
    public void ColonyWisdomLedger_RecordsTrauma_DecaysViaEbbinghaus_BoostedByTavernTransmission()
    {
        var ledger = new ColonyWisdomLedger();
        Assert.Equal(0, ledger.ActiveCount);

        int caveInCoord = 12345;
        ushort hazardCaveIn = 0;
        ushort actionAvoid = 0;

        // Record major trauma
        Assert.True(ledger.TryRecordTrauma(hazardCaveIn, actionAvoid, caveInCoord, emotionalValence: 50000, scribeGeneration: 1));
        Assert.Equal(1, ledger.ActiveCount);

        float penaltyInitial = ledger.GetTileAvoidancePenalty(caveInCoord);
        Assert.True(penaltyInitial > 2.5f, "Fresh high-valence trauma should impose substantial path avoidance penalty");

        // Step Ebbinghaus passive memory decay
        for (int season = 0; season < 10; season++)
        {
            ledger.StepEbbinghausDecay(decayFraction: 0.10f);
        }

        float penaltyAfterDecay = ledger.GetTileAvoidancePenalty(caveInCoord);
        Assert.True(penaltyAfterDecay < penaltyInitial, "Unshared memory must decay over time");

        // Share story in tavern: boosts salience and builds cultural reinforcement
        ledger.ShareStoryInTavern(0);
        float penaltyAfterTavern = ledger.GetTileAvoidancePenalty(caveInCoord);
        Assert.True(penaltyAfterTavern > penaltyAfterDecay, "Tavern oral transmission must reinvigorate salience");
        Assert.True(ledger.Entries[0].TransmissionCount > 0);

        // Decay down to extinction and prune
        for (int season = 0; season < 100; season++)
        {
            ledger.StepEbbinghausDecay(decayFraction: 0.50f);
        }
        ledger.PruneExtinctLore(cutoffSalience: 50);
        Assert.Equal(0, ledger.ActiveCount);
    }
}
