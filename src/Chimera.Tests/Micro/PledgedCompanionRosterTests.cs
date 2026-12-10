using System;
using System.Linq;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.Thoughts;
using Xunit;

namespace Chimera.Tests.Micro;

public class PledgedCompanionRosterTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;
    private const int TicksPerSecond = 60;
    private static readonly string[] Names = { "Urist", "Bomrek", "Kadol", "Litast", "Domas", "Zuglar", "Ingiz", "Morul", "Fikod", "Sodel", "Tobul", "Atir" };
    private static readonly Vector3 Stockpile = new(0f, 10f, 0f);

    private static PledgedCompanionSettings Settings(params (SliderId Id, float Value)[] overrides)
    {
        var bank = new ContinuousParameterBank();
        foreach (var (id, value) in overrides) bank.SetSliderValue(id, value);
        return PledgedCompanionSettings.FromBank(bank);
    }

    private static PledgedCompanionRoster Roster(in PledgedCompanionSettings settings, ulong seed = TestSeed) => new(seed, Names, in settings);

    private static ulong StepSeconds(PledgedCompanionRoster roster, CompanionSettlementPlaces places, ulong fromTick, int seconds)
    {
        ulong end = fromTick + (ulong)(seconds * TicksPerSecond);
        for (ulong t = fromTick + 1; t <= end; t++) roster.Step(t, places, Stockpile);
        return end;
    }

    [Fact]
    public void OneSeed_GivesSevenDifferentPeople_AndTheSameSeedGivesTheSamePeople()
    {
        var settings = PledgedCompanionSettings.Default;
        var a = Roster(in settings);
        var b = Roster(in settings);
        var other = Roster(in settings, seed: 42);

        Assert.Equal(7, a.Count);
        Assert.Equal(7, Enumerable.Range(0, 7).Select(a.GetName).Distinct().Count());
        Assert.Equal(7, Enumerable.Range(0, 7).Select(i => a.GetProfile(i)).Distinct().Count());
        for (int i = 0; i < 7; i++)
        {
            Assert.Equal(a.GetName(i), b.GetName(i));
            Assert.Equal(a.GetProfile(i), b.GetProfile(i));
        }
        Assert.NotEqual(Enumerable.Range(0, 7).Select(a.GetName), Enumerable.Range(0, 7).Select(other.GetName));
    }

    [Fact]
    public void AShortNamePool_IsRejectedWithAClearMessage()
    {
        var settings = PledgedCompanionSettings.Default;
        var ex = Assert.Throws<ArgumentException>(() => new PledgedCompanionRoster(1, Names.Take(3).ToArray(), in settings));
        Assert.Contains("CompanionRosterCapacity", ex.Message);
    }

    [Fact]
    public void DefaultStart_IsSevenPledgedCompanions()
    {
        var roster = Roster(PledgedCompanionSettings.Default);
        for (int i = 0; i < 7; i++) Assert.Equal(CompanionOathState.Pledged, roster.GetOath(i));
    }

    [Fact]
    public void PledgeThreshold_ComesFromTraits_ALoyalAgreeablePersonPledgesSoonerThanAProudWaryOne()
    {
        var roster = Roster(PledgedCompanionSettings.Default);
        var loyal = TraitPsychologyProfile.CreateDefault();
        loyal.AddTrait(PawnTraitFlags.Kind);
        loyal.AddTrait(PawnTraitFlags.Steadfast);
        loyal.Neuroticism = 0.2f;
        var proud = TraitPsychologyProfile.CreateDefault();
        proud.AddTrait(PawnTraitFlags.Abrasive);
        proud.AddTrait(PawnTraitFlags.Nervous);
        proud.Neuroticism = 0.8f;

        Assert.True(roster.ComputePledgeThreshold(in loyal) < roster.ComputePledgeThreshold(in proud));
    }

    [Fact]
    public void TwoPeopleWithTheSameOpinion_GiveDifferentAnswers()
    {
        var probe = Roster(Settings((SliderId.CompanionsPledgedAtStart, 0f)));
        int low = 0, high = 0;
        for (int i = 1; i < 7; i++)
        {
            if (probe.GetPledgeThreshold(i) < probe.GetPledgeThreshold(low)) low = i;
            if (probe.GetPledgeThreshold(i) > probe.GetPledgeThreshold(high)) high = i;
        }
        Assert.True(probe.GetPledgeThreshold(high) - probe.GetPledgeThreshold(low) > 1f);
        float between = (probe.GetPledgeThreshold(low) + probe.GetPledgeThreshold(high)) * 0.5f;

        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 0f), (SliderId.CompanionOpinionBaseline, between)));
        Assert.Equal(CompanionPledgeAnswerKind.DoNotKnowYou, roster.AskForOath(low, 0).Kind); // a Stranger first gets to know the Hero
        Assert.Equal(CompanionPledgeAnswerKind.DoNotKnowYou, roster.AskForOath(high, 0).Kind);

        var lowAnswer = roster.AskForOath(low, 1);
        var highAnswer = roster.AskForOath(high, 1);
        Assert.Equal(lowAnswer.Opinion, highAnswer.Opinion);
        Assert.Equal(CompanionPledgeAnswerKind.Accepted, lowAnswer.Kind);
        Assert.Equal(CompanionPledgeAnswerKind.NotYet, highAnswer.Kind);
        Assert.Equal(CompanionOathState.Pledged, roster.GetOath(low));
        Assert.Equal(CompanionOathState.Acquainted, roster.GetOath(high));
    }

    [Theory]
    [InlineData(CompanionEvent.Chitchat)]
    [InlineData(CompanionEvent.DeepTalk)]
    [InlineData(CompanionEvent.KindWords)]
    [InlineData(CompanionEvent.Slighted)]
    [InlineData(CompanionEvent.Insulted)]
    [InlineData(CompanionEvent.SocialFight)]
    [InlineData(CompanionEvent.Blessed)]
    [InlineData(CompanionEvent.Mended)]
    [InlineData(CompanionEvent.HeroDefended)]
    [InlineData(CompanionEvent.WitnessedDeath)]
    public void OpinionEvents_MoveTheOpinionByTheSliderAmount(CompanionEvent e)
    {
        var settings = PledgedCompanionSettings.Default;
        var roster = Roster(in settings);
        float before = roster.GetOpinion(2);
        roster.RecordEvent(2, e, 100);
        Assert.Equal(before + settings.GetOpinionDelta(e), roster.GetOpinion(2), 3);
        Assert.Equal(before, roster.GetOpinion(3)); // only the companion of the event
    }

    [Fact]
    public void OpinionEvent_UsesTheSliderValue_AndAStrangerBecomesAcquainted()
    {
        var settings = Settings((SliderId.CompanionOpinionKindWords, 17f), (SliderId.CompanionsPledgedAtStart, 0f));
        var roster = Roster(in settings);
        float before = roster.GetOpinion(0);
        roster.RecordEvent(0, CompanionEvent.KindWords, 5);
        Assert.Equal(before + 17f, roster.GetOpinion(0), 3);
        Assert.Equal(CompanionOathState.Acquainted, roster.GetOath(0));
    }

    [Fact]
    public void Oath_BreaksOnlyAfterTheSustainedTime_AndTheCompanionStopsWork()
    {
        var settings = Settings(
            (SliderId.CompanionOpinionBaseline, 0f),
            (SliderId.CompanionOathBreakThreshold, -10f),
            (SliderId.CompanionOathBreakSeconds, 5f),
            (SliderId.CompanionOpinionInsulted, -40f));
        var roster = Roster(in settings);
        var places = new CompanionSettlementPlaces();
        roster.RecordEvent(0, CompanionEvent.Insulted, 0);

        ulong t = StepSeconds(roster, places, 0, 4);
        Assert.Equal(CompanionOathState.Pledged, roster.GetOath(0));
        Assert.True(roster.IsBuilderWorking(0));

        StepSeconds(roster, places, t, 2);
        Assert.Equal(CompanionOathState.OathBroken, roster.GetOath(0));
        Assert.Equal(CompanionActivity.Idle, roster.GetActivity(0));
        Assert.False(roster.IsBuilderWorking(0));
        Assert.Equal(CompanionOathState.Pledged, roster.GetOath(1));
    }

    [Fact]
    public void Oath_DoesNotBreak_WhenTheOpinionRecoversBeforeTheSustainedTime()
    {
        var settings = Settings(
            (SliderId.CompanionOpinionBaseline, 0f),
            (SliderId.CompanionOathBreakThreshold, -10f),
            (SliderId.CompanionOathBreakSeconds, 5f),
            (SliderId.CompanionOpinionInsulted, -40f),
            (SliderId.CompanionOpinionMended, 45f));
        var roster = Roster(in settings);
        var places = new CompanionSettlementPlaces();
        roster.RecordEvent(0, CompanionEvent.Insulted, 0);
        ulong t = StepSeconds(roster, places, 0, 3);
        roster.RecordEvent(0, CompanionEvent.Mended, (long)t);
        StepSeconds(roster, places, t, 20);
        Assert.Equal(CompanionOathState.Pledged, roster.GetOath(0));
    }

    [Fact]
    public void Refusal_NamesTheStrongestBadMemory()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 0f), (SliderId.CompanionOpinionInsulted, -60f)));
        roster.RecordEvent(0, CompanionEvent.Insulted, 0);
        var answer = roster.AskForOath(0, 1);
        Assert.Equal(CompanionPledgeAnswerKind.NotYet, answer.Kind);
        Assert.Equal(ThoughtMemoryDefId.Insulted, answer.StrongestMemory);
        Assert.StartsWith("Not yet. You insulted me", PledgedCompanionRoster.ComposeAnswerLine(in answer));
    }

    [Fact]
    public void OnlyPledgedCompanions_CountAsBuilders()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 3f)));
        for (int b = 0; b < 7; b++) Assert.Equal(b < 3, roster.IsBuilderWorking(b));
        Assert.Equal(3, roster.CountWorkingBuilders(7));
        Assert.Equal(-1, roster.BuilderToCompanion(7));
    }

    [Fact]
    public void ThreeRestingPlaces_SevenCompanions_ThreeOwnersAndFourOnTheGround()
    {
        var roster = Roster(PledgedCompanionSettings.Default);
        var places = new CompanionSettlementPlaces();
        for (int k = 0; k < 3; k++)
        {
            int building = places.AddBuilding($"Hut {k}");
            places.AddPlace(CompanionPlaceKind.Rest, new Vector3(4f + 2f * k, 10f, 3f), building);
        }
        for (int i = 0; i < 7; i++)
        {
            roster.SetWorkPosition(i, new Vector3(1f, 10f, 1f));
            roster.GetNeeds(i).RestEnergy = 0.1f;
        }

        StepSeconds(roster, places, 0, 30);

        for (int i = 0; i < 7; i++)
        {
            Assert.Equal(CompanionActivity.Resting, roster.GetActivity(i));
            if (i < 3)
            {
                Assert.Equal(i, places.Get(roster.GetRestPlace(i)).Owner); // first by oath order
                Assert.Equal(StagedThoughtDefId.DecentBedroom, roster.GetLastRestThought(i));
            }
            else
            {
                Assert.Equal(-1, roster.GetRestPlace(i));
                Assert.Equal(StagedThoughtDefId.SleptOnGround, roster.GetLastRestThought(i));
                Assert.Equal(Stockpile, roster.GetPosition(i));
            }
        }
        Assert.True(roster.GetMemory(3).GetAggregateMoodOffset(30 * TicksPerSecond) < roster.GetMemory(0).GetAggregateMoodOffset(30 * TicksPerSecond));
    }

    [Fact]
    public void SharedBuilding_GivesTheBarracksThought()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        var places = new CompanionSettlementPlaces();
        int building = places.AddBuilding("Bunker");
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(2f, 10f, 2f), building);
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(3f, 10f, 2f), building);
        roster.GetNeeds(0).RestEnergy = 0.1f;
        StepSeconds(roster, places, 0, 10);
        Assert.Equal(StagedThoughtDefId.SleptInBarracks, roster.GetLastRestThought(0));
    }

    [Fact]
    public void LowRestNeed_WalksToItsOwnPlace_AndTheNeedRecovers()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var places = new CompanionSettlementPlaces();
        int building = places.AddBuilding("Bunker");
        var bed = new Vector3(10f, 10f, 0f);
        places.AddPlace(CompanionPlaceKind.Rest, bed, building);
        roster.SetWorkPosition(0, Stockpile);
        roster.GetNeeds(0).RestEnergy = 0.2f;

        ulong t = StepSeconds(roster, places, 0, 1);
        Assert.Equal(CompanionActivity.WalkingToRest, roster.GetActivity(0));
        t = StepSeconds(roster, places, t, 3);
        float x = roster.GetPosition(0).X;
        Assert.InRange(x, 1f, 9f); // on the way, not teleported

        t = StepSeconds(roster, places, t, 10);
        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(0));
        Assert.Equal(bed, roster.GetPosition(0));
        float restAtArrival = roster.GetNeeds(0).RestEnergy;
        StepSeconds(roster, places, t, 600);
        Assert.True(roster.GetNeeds(0).RestEnergy > restAtArrival);
    }

    [Fact]
    public void LowFoodNeed_EatsAtATable_OrOnTheGroundWithTheWorseThought()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        var places = new CompanionSettlementPlaces();
        int hall = places.AddBuilding("Hall");
        places.AddPlace(CompanionPlaceKind.Dining, new Vector3(3f, 10f, 0f), hall);
        roster.GetNeeds(0).FoodSaturation = 0.1f;
        StepSeconds(roster, places, 0, 10);
        Assert.Equal(StagedThoughtDefId.None, roster.GetLastMealThought(0));
        Assert.True(roster.GetNeeds(0).FoodSaturation > 0.9f);

        var noHall = new CompanionSettlementPlaces();
        roster.GetNeeds(1).FoodSaturation = 0.1f;
        StepSeconds(roster, noHall, 600, 10);
        Assert.Equal(StagedThoughtDefId.AteWithoutTable, roster.GetLastMealThought(1));
    }

    [Fact]
    public void CatalogBlueprints_OfferPlacesFromTheirVoxels()
    {
        Span<CompanionPlace> found = new CompanionPlace[CompanionSettlementPlaces.MaxPlaces];
        var bunker = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_bunker_shelter")!);
        int n = CompanionSettlementPlaces.DeriveFromLayout(bunker, 0, 0, 0, found);
        Assert.Equal(9, n); // the 3 x 3 floor inside the walls
        for (int i = 0; i < n; i++) Assert.Equal(CompanionPlaceKind.Rest, found[i].Kind);

        var hall = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_vaulted_dining_hall")!);
        n = CompanionSettlementPlaces.DeriveFromLayout(hall, 0, 0, 0, found);
        Assert.Equal(12, n); // two oak benches of 6 beside the granite table
        for (int i = 0; i < n; i++) Assert.Equal(CompanionPlaceKind.Dining, found[i].Kind);
    }

    [Fact]
    public void RosterTick_DoesNotAllocate()
    {
        var roster = Roster(PledgedCompanionSettings.Default);
        var places = new CompanionSettlementPlaces();
        int building = places.AddBuilding("Bunker");
        for (int k = 0; k < 3; k++) places.AddPlace(CompanionPlaceKind.Rest, new Vector3(20f + k, 10f, 5f), building);
        places.AddPlace(CompanionPlaceKind.Dining, new Vector3(-20f, 10f, 5f), building);
        for (int i = 0; i < 7; i++)
        {
            roster.GetNeeds(i).RestEnergy = i % 2 == 0 ? 0.1f : 0.9f;
            roster.GetNeeds(i).FoodSaturation = 0.1f;
        }
        roster.RecordEventForAll(CompanionEvent.KindWords, 0);
        ulong t = StepSeconds(roster, places, 0, 40); // warm-up: each walk, arrival, sleep and meal path runs once
        for (int i = 0; i < 7; i++)
        {
            roster.GetNeeds(i).RestEnergy = 1.0f;
            roster.GetNeeds(i).FoodSaturation = 0.1f;
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        StepSeconds(roster, places, t, 40);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
