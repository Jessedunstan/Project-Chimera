using System;
using System.Linq;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using System.Collections.Generic;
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

    // --- Round 2: crew gate, render pose, pathfinder walk, world checks, finished sites ---

    private const int FloorY = 10;

    private static VoxelWorld FlatWorld()
    {
        var world = new VoxelWorld();
        for (int x = -4; x <= 24; x++)
        for (int z = -4; z <= 24; z++)
            world.SetVoxel(x, FloorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
        return world;
    }

    private static void Wall(VoxelWorld world, int x, int z) { for (int y = FloorY + 1; y <= FloorY + 3; y++) world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite)); }

    private static ulong StepSecondsInWorld(PledgedCompanionRoster roster, CompanionSettlementPlaces places, VoxelWorld world, ulong fromTick, int seconds, Action<ulong>? eachTick = null)
    {
        ulong end = fromTick + (ulong)(seconds * TicksPerSecond);
        for (ulong t = fromTick + 1; t <= end; t++)
        {
            roster.Step(t, places, Stockpile, world);
            eachTick?.Invoke(t);
        }
        return end;
    }

    [Fact]
    public void BuilderGate_SendsOnlyChanges_AndDisablesABuilderWhoseOathBroke()
    {
        var settings = Settings((SliderId.CompanionOpinionBaseline, 0f), (SliderId.CompanionOathBreakThreshold, -10f),
            (SliderId.CompanionOathBreakSeconds, 2f), (SliderId.CompanionOpinionInsulted, -40f), (SliderId.CompanionPledgeBaseThreshold, -100f),
            (SliderId.CompanionOpinionMended, 50f));
        var roster = Roster(in settings);
        var calls = new List<(int Builder, bool Enabled)>();
        Action<int, bool> fakeCrew = (b, e) => calls.Add((b, e));

        roster.SyncBuilderGate(7, fakeCrew);
        Assert.Empty(calls); // all 7 start enabled

        roster.RecordEvent(4, CompanionEvent.Insulted, 0);
        ulong t = StepSeconds(roster, new CompanionSettlementPlaces(), 0, 4);
        roster.SyncBuilderGate(7, fakeCrew);
        roster.SyncBuilderGate(7, fakeCrew);
        Assert.Equal(new[] { (4, false) }, calls);

        roster.RecordEvent(4, CompanionEvent.Mended, (long)t);
        Assert.Equal(CompanionPledgeAnswerKind.RenewedOath, roster.AskForOath(4, (long)t).Kind);
        roster.SyncBuilderGate(7, fakeCrew);
        Assert.Equal(new[] { (4, false), (4, true) }, calls);
    }

    [Fact]
    public void OffWorkCompanion_GivesTheRenderPose_AWorkingOneDoesNot()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        var places = new CompanionSettlementPlaces();
        roster.GetNeeds(0).RestEnergy = 0.1f;
        StepSeconds(roster, places, 0, 2);
        Assert.True(roster.TryGetOffWorkPose(0, out var pose, out _, out _));
        Assert.Equal(roster.GetPosition(0), pose);
        Assert.False(roster.TryGetOffWorkPose(1, out _, out _, out _));
    }

    [Fact]
    public void Walk_UsesThePathfinder_AroundAWall_AndNeverEntersSolidVoxels()
    {
        var world = FlatWorld();
        for (int z = -4; z <= 6; z++) Wall(world, 5, z); // the straight line is blocked; the way is round the wall end
        var places = new CompanionSettlementPlaces();
        var bed = new Vector3(9.5f, FloorY + 1, 0.5f);
        places.AddPlace(CompanionPlaceKind.Rest, bed, places.AddBuilding("Hut"));
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        roster.SetWorkPosition(0, new Vector3(1.5f, FloorY + 1, 0.5f));
        roster.GetNeeds(0).RestEnergy = 0.1f;

        bool enteredSolid = false;
        StepSecondsInWorld(roster, places, world, 0, 90, _ =>
        {
            var p = roster.GetPosition(0);
            if (world.GetVoxel((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y + 0.1f), (int)MathF.Floor(p.Z)).IsSolid) enteredSolid = true;
        });

        Assert.False(enteredSolid);
        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(0));
        Assert.True(Vector3.Distance(roster.GetPosition(0), bed) <= 1.0f);
        Assert.Equal(StagedThoughtDefId.DecentBedroom, roster.GetLastRestThought(0));
    }

    [Fact]
    public void NoPath_CompanionStays_SleepsOnTheGround_AndRestsSlower()
    {
        var world = FlatWorld();
        Wall(world, 8, 0); Wall(world, 10, 0); Wall(world, 9, -1); Wall(world, 9, 1); // the bed cell is walled in
        var places = new CompanionSettlementPlaces();
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(9.5f, FloorY + 1, 0.5f), places.AddBuilding("Sealed hut"));
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var start = new Vector3(1.5f, FloorY + 1, 0.5f);
        roster.SetWorkPosition(0, start);
        roster.GetNeeds(0).RestEnergy = 0.1f;

        StepSecondsInWorld(roster, places, world, 0, 5);

        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(0));
        Assert.Equal(StagedThoughtDefId.SleptOnGround, roster.GetLastRestThought(0));
        Assert.True(Vector3.Distance(roster.GetPosition(0), start) < 1.0f);
        Assert.Equal(0.0f, roster.GetNeeds(0).BedQualityComfort);
    }

    [Fact]
    public void AMinedAwayPlace_IsNotARestingPlace()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(4.5f, FloorY + 1, 0.5f), hut);
        world.SetVoxel(4, FloorY, 0, Voxel.Air); // the floor under the bed is mined away
        Assert.False(places.IsUsable(world, 0));
        Assert.Equal(-1, places.FindFreeRestPlace(world));

        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        StepSecondsInWorld(roster, places, world, 0, 2);
        Assert.Equal(-1, roster.GetRestPlace(0));
    }

    [Fact]
    public void TwoSitesThatFinishInTheSameTick_BothAddTheirPlaces()
    {
        var world = FlatWorld();
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_bunker_shelter")!);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(BlueprintConstructionSite.Create(world, layout, 0, FloorY + 1, 0)));
        Assert.True(ledger.TryAddSite(BlueprintConstructionSite.Create(world, layout, 10, FloorY + 1, 10)));
        var places = new CompanionSettlementPlaces();
        Assert.Equal(0, places.TrackFinishedSites(ledger));

        ledger.StepAssembly(world, stepsPerSite: 100_000, new BlueprintBuildStep[256]); // both finish in one step
        Assert.Equal(2, places.TrackFinishedSites(ledger));
        Assert.Equal(2, places.BuildingCount);
        Assert.Equal(18, places.Count);
        Assert.Equal(0, places.TrackFinishedSites(ledger));
    }

    [Fact]
    public void RosterTick_WithTheWorldAndPathfinder_DoesNotAllocate()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        for (int k = 0; k < 3; k++) places.AddPlace(CompanionPlaceKind.Rest, new Vector3(12.5f + k, FloorY + 1, 6.5f), hut);
        var roster = Roster(PledgedCompanionSettings.Default);
        for (int i = 0; i < 7; i++) roster.SetWorkPosition(i, new Vector3(1.5f + i, FloorY + 1, 1.5f));
        for (int i = 0; i < 7; i++) roster.GetNeeds(i).RestEnergy = 0.1f;
        ulong t = StepSecondsInWorld(roster, places, world, 0, 1); // warm-up: path requests start

        long before = GC.GetAllocatedBytesForCurrentThread();
        StepSecondsInWorld(roster, places, world, t, 20);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Meal_TakesOneFoodUnitFromThePantry_AndNoFoodMeansNoWalkToEat()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        roster.GetNeeds(0).FoodSaturation = 0.1f;
        ulong t = 0;
        for (int k = 0; k < 120; k++) roster.Step(++t, places, Stockpile, null, pantry);
        Assert.Equal(CompanionActivity.Working, roster.GetActivity(0)); // no food: no walk to eat
        Assert.True(roster.GetNeeds(0).FoodSaturation < 0.2f);

        pantry.Deposit(PledgedCompanionRoster.FoodMaterial, 1);
        for (int k = 0; k < 60 * 15; k++) roster.Step(++t, places, Stockpile, null, pantry);
        Assert.Equal(0, pantry.GetUnits(PledgedCompanionRoster.FoodMaterial));
        Assert.True(roster.GetNeeds(0).FoodSaturation > 0.9f);
    }

    [Fact]
    public void ABroadcastEvent_DoesNotMakeAStrangerAcquainted_ATalkDoes()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 0f)));
        roster.RecordEventForAll(CompanionEvent.HeroDefended, 0);
        for (int i = 0; i < 7; i++) Assert.Equal(CompanionOathState.Stranger, roster.GetOath(i));
        roster.RecordEvent(2, CompanionEvent.Chitchat, 1);
        Assert.Equal(CompanionOathState.Acquainted, roster.GetOath(2));
    }

    [Fact]
    public void ABlessing_ReachesOnlyCompanionsNearTheAltarOrTheHero()
    {
        var settings = Settings((SliderId.CompanionsPledgedAtStart, 0f));
        var roster = Roster(in settings);
        var altar = new Vector3(0f, 10f, 0f);
        var hero = new Vector3(100f, 10f, 0f);
        roster.SetWorkPosition(0, new Vector3(2f, 10f, 0f));   // near the altar
        roster.SetWorkPosition(1, new Vector3(101f, 10f, 0f)); // near the Hero
        for (int i = 2; i < 7; i++) roster.SetWorkPosition(i, new Vector3(50f, 10f, 0f));
        float before = roster.GetOpinion(3);

        Assert.Equal(2, roster.RecordEventWithin(CompanionEvent.Blessed, 0, altar, hero, reachMeters: 4f));
        Assert.Equal(before + settings.GetOpinionDelta(CompanionEvent.Blessed), roster.GetOpinion(0), 3);
        Assert.Equal(before + settings.GetOpinionDelta(CompanionEvent.Blessed), roster.GetOpinion(1), 3);
        Assert.Equal(before, roster.GetOpinion(3));
        Assert.Equal(CompanionOathState.Stranger, roster.GetOath(0));
    }

    // --- Round 3: Hero fall and return, hunger with no food, a 3-day food balance ---

    [Fact]
    public void HeroFell_GivesGriefOnlyToCompanionsWhoSawIt_AndDoesNotBlameTheHero()
    {
        var world = FlatWorld();
        for (int z = -4; z <= 24; z++) Wall(world, 10, z); // a wall hides companion 1 from the Hero
        var roster = Roster(PledgedCompanionSettings.Default);
        var hero = new Vector3(2.5f, FloorY + 1, 2.5f);
        roster.SetWorkPosition(0, new Vector3(6.5f, FloorY + 1, 2.5f));
        for (int i = 1; i < 7; i++) roster.SetWorkPosition(i, new Vector3(15.5f, FloorY + 1, 2.5f));
        float opinionBefore = roster.GetOpinion(0);

        Assert.Equal(1, roster.RecordEventSeenFrom(CompanionEvent.HeroFell, 10, hero, world));
        Assert.True(roster.GetMemory(0).GetAggregateMoodOffset(10) < 0f);
        Assert.Equal(0f, roster.GetMemory(1).GetAggregateMoodOffset(10));
        Assert.Equal(opinionBefore, roster.GetOpinion(0));

        Assert.Equal(1, roster.RecordEventSeenFrom(CompanionEvent.HeroReturned, 20, hero, world));
        Assert.True(roster.GetMemory(0).GetAggregateMoodOffset(20) > roster.GetMemory(0).GetAggregateMoodOffset(15) - 0.01f + 1f);
        Assert.Equal(opinionBefore, roster.GetOpinion(0));
    }

    [Fact]
    public void NoFood_AStarvedCompanionStopsWork_AndWorksAgainWhenFoodComes()
    {
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        roster.GetNeeds(0).FoodSaturation = 0f;
        ulong t = 0;
        for (int k = 0; k < 120; k++) roster.Step(++t, places, Stockpile, null, pantry);
        Assert.Equal(CompanionActivity.Hungry, roster.GetActivity(0));
        Assert.False(roster.IsBuilderWorking(0));

        pantry.Deposit(PledgedCompanionRoster.FoodMaterial, 1);
        for (int k = 0; k < 60 * 30; k++) roster.Step(++t, places, Stockpile, null, pantry);
        Assert.Equal(CompanionActivity.Working, roster.GetActivity(0));
        Assert.True(roster.IsBuilderWorking(0));
        Assert.Equal(0, pantry.GetUnits(PledgedCompanionRoster.FoodMaterial));
    }

    [Fact]
    public void ThreeGameDays_DefaultSliders_NobodyIsStuck_AndTheStockNeverGoesNegative()
    {
        const int SecondsPerDay = 60_000; // NeedConstants.TicksPerDay: one need tick per simulation second
        var settings = PledgedCompanionSettings.Default;
        var roster = Roster(in settings);
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Bunker");
        for (int k = 0; k < 3; k++) places.AddPlace(CompanionPlaceKind.Rest, new Vector3(6f + k, 10f, 4f), hut);
        int hall = places.AddBuilding("Hall");
        for (int k = 0; k < 2; k++) places.AddPlace(CompanionPlaceKind.Dining, new Vector3(-6f - k, 10f, 4f), hall);
        var pantry = new ConstructionMaterialStockpile();
        pantry.Deposit(PledgedCompanionRoster.FoodMaterial, 12); // less than 3 days of food for 7: the stock runs out
        for (int i = 0; i < 7; i++) roster.SetWorkPosition(i, Stockpile);

        var walkingSeconds = new int[7];
        int maxWalk = 0, meals = 0, lastStock = 12;
        ulong t = 0;
        for (int second = 0; second < 3 * SecondsPerDay; second++)
        {
            if (second == 2 * SecondsPerDay + SecondsPerDay / 2) pantry.Deposit(PledgedCompanionRoster.FoodMaterial, 20); // a harvest arrives
            for (int k = 0; k < TicksPerSecond; k++) roster.Step(++t, places, Stockpile, null, pantry);
            int stock = pantry.GetUnits(PledgedCompanionRoster.FoodMaterial);
            Assert.True(stock >= 0);
            if (stock < lastStock) meals += lastStock - stock;
            lastStock = stock;
            for (int i = 0; i < 7; i++)
            {
                var a = roster.GetActivity(i);
                walkingSeconds[i] = a is CompanionActivity.WalkingToRest or CompanionActivity.WalkingToMeal ? walkingSeconds[i] + 1 : 0;
                maxWalk = Math.Max(maxWalk, walkingSeconds[i]);
            }
        }

        Assert.True(maxWalk < 60, $"a companion walked for {maxWalk} s without arriving");
        Assert.True(meals >= 12, $"only {meals} meals in 3 days");
        for (int i = 0; i < 7; i++)
        {
            Assert.NotEqual(CompanionActivity.Hungry, roster.GetActivity(i)); // food came back: nobody stays hungry
            Assert.True(roster.GetNeeds(i).FoodSaturation > 0f);
        }
    }

    [Fact]
    public void Meals_DoNotEatTheFoodUnitsThatAnActiveSiteStillNeeds()
    {
        var world = FlatWorld();
        var layout = BlueprintLayout.Resolve(BlueprintCatalog.AllBlueprints.First(b => b.Voxels.Any(v => v.Material == PledgedCompanionRoster.FoodMaterial)));
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(BlueprintConstructionSite.Create(world, layout, 0, FloorY + 1, 0)));
        int demand = PledgedCompanionRoster.OpenDemand(ledger, PledgedCompanionRoster.FoodMaterial);
        Assert.True(demand > 0);

        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 7f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        pantry.Deposit(PledgedCompanionRoster.FoodMaterial, demand + 2); // a surplus of 2 meals
        for (int i = 0; i < 7; i++) roster.GetNeeds(i).FoodSaturation = 0.1f;
        ulong t = 0;
        for (int k = 0; k < 60 * 60; k++) roster.Step(++t, places, Stockpile, null, pantry, ledger);

        Assert.Equal(demand, pantry.GetUnits(PledgedCompanionRoster.FoodMaterial));
    }

    [Fact]
    public void PathSearches_AreSpreadOverTheTicks_AtMostOneInATick()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        for (int k = 0; k < 7; k++) places.AddPlace(CompanionPlaceKind.Rest, new Vector3(14.5f, FloorY + 1, 0.5f + 2 * k), hut);
        var roster = Roster(PledgedCompanionSettings.Default);
        for (int i = 0; i < 7; i++)
        {
            roster.SetWorkPosition(i, new Vector3(1.5f, FloorY + 1, 0.5f + 2 * i));
            roster.GetNeeds(i).RestEnergy = 0.1f;
        }
        int maxInOneTick = 0;
        for (ulong t = 1; t <= 60 * 20; t++)
        {
            int before = roster.PathSearchCount;
            roster.Step(t, places, Stockpile, world);
            maxInOneTick = Math.Max(maxInOneTick, roster.PathSearchCount - before);
        }
        Assert.True(roster.PathSearchCount >= 7);
        Assert.Equal(1, maxInOneTick);
        for (int i = 0; i < 7; i++) Assert.Equal(CompanionActivity.Resting, roster.GetActivity(i));
    }

    [Fact]
    public void ACompanionInTheAir_FallsBeforeItRests_AndARestingOneFallsWhenItsFloorIsGone()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(3.5f, FloorY + 1, 5.5f), hut);
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(8.5f, FloorY + 1, 9.5f), hut);
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        roster.SetWorkPosition(0, new Vector3(3.5f, FloorY + 7, 3.5f)); // in the air
        roster.GetNeeds(0).RestEnergy = 0.1f;
        roster.SetWorkPosition(1, new Vector3(8.5f, FloorY + 1, 8.5f));
        roster.GetNeeds(1).RestEnergy = 0.1f;
        ulong t = StepSecondsInWorld(roster, places, world, 0, 20);
        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(0));
        Assert.InRange(roster.GetPosition(0).Y, FloorY + 0.9f, FloorY + 1.1f);

        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(1));
        var p = roster.GetPosition(1);
        for (int y = FloorY - 3; y <= FloorY; y++) world.SetVoxel((int)MathF.Floor(p.X), y, (int)MathF.Floor(p.Z), Voxel.Air);
        world.SetVoxel((int)MathF.Floor(p.X), FloorY - 4, (int)MathF.Floor(p.Z), Voxel.CreateSolid(MaterialId.RockGranite));
        StepSecondsInWorld(roster, places, world, t, 5);
        Assert.InRange(roster.GetPosition(1).Y, FloorY - 3.1f, FloorY - 2.9f);
    }

    [Fact]
    public void AWitnessedEvent_ReachesOnlyCompanionsWithinTheDistance()
    {
        var world = FlatWorld();
        var roster = Roster(PledgedCompanionSettings.Default);
        var death = new Vector3(2.5f, FloorY + 1, 2.5f);
        roster.SetWorkPosition(0, new Vector3(5.5f, FloorY + 1, 2.5f));
        for (int i = 1; i < 7; i++) roster.SetWorkPosition(i, new Vector3(20.5f, FloorY + 1, 2.5f)); // in sight, 18 m away

        Assert.Equal(1, roster.RecordEventSeenFrom(CompanionEvent.WitnessedDeath, 10, death, world, maxDistance: 6f));
        Assert.True(roster.GetMemory(0).GetAggregateMoodOffset(10) < 0f);
        Assert.Equal(0f, roster.GetMemory(1).GetAggregateMoodOffset(10));
    }

    [Fact]
    public void BuilderGate_SendAll_SendsEachBuilderAgain_ForANewCrew()
    {
        var roster = Roster(PledgedCompanionSettings.Default);
        var sent = new List<(int, bool)>();
        roster.SyncBuilderGate(7, (b, on) => sent.Add((b, on)));
        Assert.Empty(sent); // all 7 work, and a crew starts enabled
        roster.SyncBuilderGate(7, (b, on) => sent.Add((b, on)), sendAll: true);
        Assert.Equal(7, sent.Count);
        Assert.All(sent, x => Assert.True(x.Item2));
    }

    [Fact]
    public void AnOffWorkCompanion_FollowsItsCarryingBuilder_ThenWalks()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(14.5f, FloorY + 1, 0.5f), hut);
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var crew = new Vector3(1.5f, FloorY + 1, 0.5f);
        roster.SyncCrewBuilder(0, crew, 3);
        roster.GetNeeds(0).RestEnergy = 0.1f;
        ulong t = StepSecondsInWorld(roster, places, world, 0, 3, tick =>
        {
            crew += new Vector3(0f, 0f, 0.01f); // the builder walks the units back
            roster.SyncCrewBuilder(0, crew, 3);
        });
        Assert.Equal(CompanionActivity.WalkingToRest, roster.GetActivity(0));
        Assert.Equal(crew, roster.GetPosition(0));
        Assert.False(roster.TryGetOffWorkPose(0, out _, out _, out _));

        roster.SyncCrewBuilder(0, crew, 0); // deposited
        StepSecondsInWorld(roster, places, world, t, 2);
        Assert.True(roster.TryGetOffWorkPose(0, out var pose, out _, out _));
        Assert.True(Vector3.Distance(pose, crew) > 1f);
    }

    [Fact]
    public void BackToWork_TheCompanionWalksToItsBuilder_AndTheBuilderStartsOnlyOnArrival()
    {
        var world = FlatWorld();
        var places = new CompanionSettlementPlaces();
        int hut = places.AddBuilding("Hut");
        places.AddPlace(CompanionPlaceKind.Rest, new Vector3(14.5f, FloorY + 1, 0.5f), hut);
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var builder = new Vector3(1.5f, FloorY + 1, 0.5f);
        roster.SetWorkPosition(0, builder);
        roster.GetNeeds(0).RestEnergy = 0.1f;
        ulong t = StepSecondsInWorld(roster, places, world, 0, 15);
        Assert.Equal(CompanionActivity.Resting, roster.GetActivity(0));

        roster.GetNeeds(0).RestEnergy = 1f;
        var last = roster.GetPosition(0);
        float maxStep = 0f;
        bool workedBeforeArrival = false;
        StepSecondsInWorld(roster, places, world, t, 20, tick =>
        {
            roster.SetWorkPosition(0, builder);
            var p = roster.GetPosition(0);
            maxStep = MathF.Max(maxStep, Vector3.Distance(p, last));
            last = p;
            if (roster.IsBuilderWorking(0) && Vector3.Distance(p, builder) > 1f) workedBeforeArrival = true;
        });
        Assert.Equal(CompanionActivity.Working, roster.GetActivity(0));
        Assert.True(maxStep <= 1.05f, $"the companion jumped {maxStep:F1} m in one tick"); // at most the arrival radius (1 voxel)
        Assert.False(workedBeforeArrival);
    }

    // --- Final round: the forage trip ---

    private static readonly Vector3 ForageGround = new(2.5f, FloorY + 1, 2.5f); // the stockpile ground on the flat test floor

    private static void SoilCrop(VoxelWorld world, CavernFloraSimEngine flora, int x, int z, float progress)
    {
        var floor = world.GetVoxel(x, FloorY, z);
        world.SetVoxel(x, FloorY, z, floor.WithCustomData(new VoxelCustomData(0, MudSiltDepth.ArableSporeSoil)));
        Assert.True(flora.PlantCrop(x, FloorY + 1, z, world, initialProgress: progress));
    }

    private static ulong StepForage(PledgedCompanionRoster roster, CompanionSettlementPlaces places, VoxelWorld world, CavernFloraSimEngine flora,
        ConstructionMaterialStockpile pantry, ulong fromTick, int seconds, Action<ulong>? eachTick = null)
    {
        ulong end = fromTick + (ulong)(seconds * TicksPerSecond);
        for (ulong t = fromTick + 1; t <= end; t++)
        {
            flora.StepTick(world, t, 1.0f / TicksPerSecond);
            roster.Step(t, places, ForageGround, world, pantry, null, flora);
            eachTick?.Invoke(t);
        }
        return end;
    }

    [Fact]
    public void Forage_AHungryCompanion_HarvestsAMatureCrop_Eats_Replants_AndReturnsToWork()
    {
        var world = FlatWorld();
        var flora = new CavernFloraSimEngine();
        SoilCrop(world, flora, 9, 2, 1.0f);
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        roster.SetWorkPosition(0, new Vector3(2.5f, FloorY + 1, 2.5f));
        roster.GetNeeds(0).FoodSaturation = 0.05f;

        StepForage(roster, places, world, flora, pantry, 0, 30);

        Assert.Equal(1, roster.ForagedCrops);
        Assert.Equal(1, roster.ReplantedCrops); // the same cell: the soil rule of the Hero's planting
        Assert.Equal(1, flora.ActiveCropCount);
        Assert.True(roster.GetNeeds(0).FoodSaturation > 0.9f);
        Assert.Equal(CompanionActivity.Working, roster.GetActivity(0));
        Assert.Equal(0, pantry.GetUnits(PledgedCompanionRoster.FoodMaterial));
    }

    [Fact]
    public void Forage_TwoHungryCompanions_DoNotClaimTheSameCrop()
    {
        var world = FlatWorld();
        var flora = new CavernFloraSimEngine();
        SoilCrop(world, flora, 9, 2, 1.0f);
        flora.BaseGrowthRatePerSecond = 0f; // the replanted spore does not grow in this test
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 2f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        for (int i = 0; i < 2; i++)
        {
            roster.SetWorkPosition(i, new Vector3(2.5f, FloorY + 1, 2.5f + i));
            roster.GetNeeds(i).FoodSaturation = 0.0f;
        }
        int maxForagers = 0;
        StepForage(roster, places, world, flora, pantry, 0, 30, _ =>
        {
            int n = 0;
            for (int i = 0; i < 2; i++) if (roster.GetActivity(i) == CompanionActivity.WalkingToForage) n++;
            maxForagers = Math.Max(maxForagers, n);
        });
        Assert.Equal(1, maxForagers);
        Assert.Equal(1, roster.ForagedCrops);
        Assert.Equal(1, Enumerable.Range(0, 2).Count(i => roster.GetActivity(i) == CompanionActivity.Hungry));
    }

    [Fact]
    public void Forage_NoMatureCropInRange_TheCompanionStaysHungry()
    {
        var world = FlatWorld();
        var flora = new CavernFloraSimEngine();
        SoilCrop(world, flora, 9, 2, 0.1f); // a spore, not mature
        flora.BaseGrowthRatePerSecond = 0f;
        var roster = Roster(Settings((SliderId.CompanionsPledgedAtStart, 1f)));
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        roster.SetWorkPosition(0, new Vector3(2.5f, FloorY + 1, 2.5f));
        roster.GetNeeds(0).FoodSaturation = 0.0f;
        StepForage(roster, places, world, flora, pantry, 0, 10);
        Assert.Equal(CompanionActivity.Hungry, roster.GetActivity(0));
        Assert.Equal(0, roster.ForagedCrops);
        Assert.False(roster.IsBuilderWorking(0));
    }

    [Fact]
    public void Forage_SteadyStep_DoesNotAllocate()
    {
        var world = FlatWorld();
        var flora = new CavernFloraSimEngine();
        for (int k = 0; k < 6; k++) SoilCrop(world, flora, 8 + 2 * k, 6, 1.0f);
        var roster = Roster(PledgedCompanionSettings.Default);
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        for (int i = 0; i < 7; i++) roster.SetWorkPosition(i, new Vector3(2.5f, FloorY + 1, 2.5f + i));
        for (int i = 0; i < 7; i++) roster.GetNeeds(i).FoodSaturation = 0.05f;
        ulong t = StepForage(roster, places, world, flora, pantry, 0, 40); // warm-up: claim, walk, harvest, replant, eat
        for (int i = 0; i < 7; i++) roster.GetNeeds(i).FoodSaturation = 0.05f;
        long before = GC.GetAllocatedBytesForCurrentThread();
        StepForage(roster, places, world, flora, pantry, t, 40);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(roster.ForagedCrops >= 7);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(6)]
    public void Forage_ThreeGameDays_DefaultSliders_AFieldOfNCrops_TheBalance(int fieldCrops)
    {
        const int SecondsPerDay = 60_000;
        var world = FlatWorld();
        var flora = new CavernFloraSimEngine();
        for (int k = 0; k < fieldCrops; k++) SoilCrop(world, flora, 8 + 2 * k, 12, 1.0f);
        var roster = Roster(PledgedCompanionSettings.Default);
        var places = new CompanionSettlementPlaces();
        var pantry = new ConstructionMaterialStockpile();
        for (int i = 0; i < 7; i++) roster.SetWorkPosition(i, new Vector3(2.5f, FloorY + 1, 2.5f + i));

        float lowestFood = 1f;
        long hungrySeconds = 0;
        int maxSearchesInATick = 0;
        var walking = new int[7];
        int maxWalk = 0;
        ulong t = 0;
        for (int second = 0; second < 3 * SecondsPerDay; second++)
        {
            for (int k = 0; k < TicksPerSecond; k++)
            {
                t++;
                flora.StepTick(world, t, 1.0f / TicksPerSecond);
                int before = roster.PathSearchCount;
                roster.Step(t, places, ForageGround, world, pantry, null, flora);
                maxSearchesInATick = Math.Max(maxSearchesInATick, roster.PathSearchCount - before);
            }
            Assert.True(pantry.GetUnits(PledgedCompanionRoster.FoodMaterial) >= 0);
            for (int i = 0; i < 7; i++)
            {
                var a = roster.GetActivity(i);
                lowestFood = MathF.Min(lowestFood, roster.GetNeeds(i).FoodSaturation);
                if (a == CompanionActivity.Hungry) hungrySeconds++;
                walking[i] = a is CompanionActivity.WalkingToRest or CompanionActivity.WalkingToMeal or CompanionActivity.WalkingToWork or CompanionActivity.WalkingToForage ? walking[i] + 1 : 0;
                maxWalk = Math.Max(maxWalk, walking[i]);
            }
        }
        string table = $"field {fieldCrops}: in {roster.ForagedCrops} harvested ({roster.ReplantedCrops} replanted), stock {pantry.GetUnits(PledgedCompanionRoster.FoodMaterial)}, lowest food {lowestFood:F2}, hungry companion-seconds {hungrySeconds}, longest walk {maxWalk} s, max searches in a tick {maxSearchesInATick}";
        Assert.True(maxSearchesInATick <= 1, table);
        Assert.True(maxWalk < 60, table);
        if (fieldCrops == 0)
        {
            Assert.Equal(0, roster.ForagedCrops);
            Assert.True(hungrySeconds > 0, table); // no food at all: hunger shows, not a soft lock
        }
        else
        {
            Assert.Equal(roster.ForagedCrops, roster.ReplantedCrops); // 1 crop = 1 meal + 1 new crop: the field keeps its size
            Assert.Equal(fieldCrops, flora.ActiveCropCount);
            Assert.True(roster.ForagedCrops >= 3 * 7, table); // about 1 meal for each companion and game day
            Assert.True(hungrySeconds < 7 * 3 * SecondsPerDay / 1000, table); // hunger is short: less than 0.1 % of the time
            for (int i = 0; i < 7; i++) Assert.NotEqual(CompanionActivity.Hungry, roster.GetActivity(i));
        }
    }
}
