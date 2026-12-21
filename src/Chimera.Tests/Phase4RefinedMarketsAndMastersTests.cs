using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Social;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Presentation;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class Phase4RefinedMarketsAndMastersTests
{
    private const ulong TestSeed = 0x3249654f4f44954UL;

    private sealed class Phase4TelemetryPacket
    {
        public ulong MicroTickIndex { get; init; }
        public int StationCount { get; init; }
        public int ActiveProcessingCount { get; init; }
        public int ReadyOutputCount { get; init; }
        public int BubbleCount { get; init; }
        public int MasterCount { get; init; }
        public int DiscoveredMasterCount { get; init; }
        public int LearnedMasterCount { get; init; }
        public ulong UnlockedRecipeMask { get; init; }
        public float AverageBubblePriceFactor { get; init; }
    }

    // -------------------------------------------------------------------------
    // Pillar 4A: Raw -> Refined Material Pipeline & Minimal Workstations
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(1, MinimalWorkstationKind.Furnace, MaterialId.SoilClay, 2, RefinedMaterialKind.ThinBrickWall, 4, 180)]
    [InlineData(2, MinimalWorkstationKind.GrinderWorkbench, MaterialId.RockGranite, 1, RefinedMaterialKind.StoneSlab, 2, 120)]
    [InlineData(3, MinimalWorkstationKind.GrinderWorkbench, MaterialId.MetalIron, 1, RefinedMaterialKind.BentMetalBracket, 4, 150)]
    [InlineData(4, MinimalWorkstationKind.Furnace, MaterialId.MetalCopper, 1, RefinedMaterialKind.MetalPipe, 2, 240)]
    public void MinimalWorkstation_ThreeStepFlow_ProducesCalibratedRefinedOutputs(
        byte recipeId,
        MinimalWorkstationKind stationKind,
        MaterialId rawInput,
        int inputUnits,
        RefinedMaterialKind expectedOutput,
        int expectedOutputUnits,
        int expectedTicks)
    {
        var engine = new RefinedWorkstationEngine();
        int stationId = engine.RegisterWorkstation(stationKind, 10, 64, 12);
        Assert.True(stationId > 0);

        Assert.True(engine.TrySelectOutput(stationId, recipeId, unlockedMasterRecipeMask: 0UL));
        Assert.True(engine.TryInsertRawInput(stationId, rawInput, inputUnits));

        Assert.True(engine.TryGetSlot(stationId, out var processingSlot));
        Assert.Equal(MinimalWorkstationState.Processing, processingSlot.State);
        Assert.Equal(expectedTicks, processingSlot.RemainingTicks);

        for (ulong t = 1; t < (ulong)expectedTicks; t++)
        {
            engine.Step60Hz(t);
            Assert.True(engine.TryGetSlot(stationId, out var midSlot));
            Assert.Equal(MinimalWorkstationState.Processing, midSlot.State);
            Assert.False(engine.TryRetrieveRefinedOutput(stationId, out _, out _, out _));
        }

        engine.Step60Hz((ulong)expectedTicks);
        Assert.True(engine.TryGetSlot(stationId, out var readySlot));
        Assert.Equal(MinimalWorkstationState.ReadyToRetrieve, readySlot.State);
        Assert.Equal(0, readySlot.RemainingTicks);

        Assert.True(engine.TryRetrieveRefinedOutput(stationId, out var actualKind, out int actualUnits, out var actualDims));
        Assert.Equal(expectedOutput, actualKind);
        Assert.Equal(expectedOutputUnits, actualUnits);

        Assert.True(RefinedRecipeCatalog.TryGetRecipeByOutput(expectedOutput, out var spec));
        Assert.Equal(spec.Dimensions.WidthMm, actualDims.WidthMm);
        Assert.Equal(spec.Dimensions.HeightMm, actualDims.HeightMm);
        Assert.Equal(spec.Dimensions.ThicknessMm, actualDims.ThicknessMm);
        Assert.Equal(spec.Dimensions.WallThicknessMm, actualDims.WallThicknessMm);
        Assert.Equal(spec.Dimensions.VolumeCm3, actualDims.VolumeCm3);

        // Station resets to Idle after retrieval
        Assert.True(engine.TryGetSlot(stationId, out var resetSlot));
        Assert.Equal(MinimalWorkstationState.Idle, resetSlot.State);
        Assert.Equal(0, resetSlot.OutputCount);
    }

    [Fact]
    public void RefinedRecipeCatalog_StructuralDimensionsMm_EnforcePhysicalProportionsAndValidity()
    {
        Assert.True(RefinedRecipeCatalog.TryGetRecipeByOutput(RefinedMaterialKind.ThinBrickWall, out var thinBrick));
        Assert.True(RefinedRecipeCatalog.TryGetRecipeByOutput(RefinedMaterialKind.StoneSlab, out var stoneSlab));
        Assert.True(RefinedRecipeCatalog.TryGetRecipeByOutput(RefinedMaterialKind.MetalPipe, out var metalPipe));

        Assert.True(thinBrick.Dimensions.ThicknessMm < stoneSlab.Dimensions.WidthMm,
            "ThinBrickWall thickness must be thinner than StoneSlab width.");
        Assert.True(thinBrick.Dimensions.ThicknessMm < stoneSlab.Dimensions.HeightMm,
            "ThinBrickWall thickness must be thinner than StoneSlab length/height.");
        Assert.True(thinBrick.Dimensions.WidthMm < stoneSlab.Dimensions.WidthMm,
            "ThinBrickWall width must be smaller than StoneSlab width.");

        Assert.True(metalPipe.Dimensions.WallThicknessMm > 0, "MetalPipe must have positive WallThicknessMm.");
        Assert.True(metalPipe.Dimensions.WallThicknessMm < metalPipe.Dimensions.WidthMm,
            "MetalPipe wall thickness must be thinner than outer diameter/width.");
        Assert.True(metalPipe.Dimensions.VolumeCm3 > 0, "MetalPipe must have positive VolumeCm3.");

        foreach (ref readonly var recipe in RefinedRecipeCatalog.All)
        {
            Assert.NotEqual(RefinedMaterialKind.None, recipe.OutputKind);
            Assert.NotEqual(MinimalWorkstationKind.None, recipe.RequiredStation);
            Assert.NotEqual(MaterialId.None, recipe.InputMaterial);
            Assert.True(recipe.InputUnits > 0);
            Assert.True(recipe.OutputUnits > 0);
            Assert.True(recipe.ProcessTicks60Hz > 0);
            Assert.True(recipe.Dimensions.WidthMm > 0);
            Assert.True(recipe.Dimensions.HeightMm > 0);
            Assert.True(recipe.Dimensions.ThicknessMm > 0);
            Assert.True(recipe.Dimensions.WallThicknessMm > 0);
            Assert.True(recipe.Dimensions.VolumeCm3 > 0);
        }
    }

    [Fact]
    public void MinimalWorkstation_RejectionPaths_BlockInvalidInputsWrongStationEarlyRetrieveAndLockedMasters()
    {
        var engine = new RefinedWorkstationEngine();
        int furnaceId = engine.RegisterWorkstation(MinimalWorkstationKind.Furnace, 1, 2, 3);
        int grinderId = engine.RegisterWorkstation(MinimalWorkstationKind.GrinderWorkbench, 4, 2, 3);

        // Wrong workstation kind
        Assert.False(engine.TrySelectOutput(furnaceId, recipeId: 2, unlockedMasterRecipeMask: 0UL)); // StoneSlab needs GrinderWorkbench
        Assert.False(engine.TrySelectOutput(grinderId, recipeId: 1, unlockedMasterRecipeMask: 0UL)); // ThinBrickWall needs Furnace

        // Master-locked recipes rejected when mask bit is 0
        Assert.False(engine.TrySelectOutput(furnaceId, recipeId: 7, unlockedMasterRecipeMask: 0UL)); // RunedAlloyFrame
        Assert.False(engine.TrySelectOutput(grinderId, recipeId: 8, unlockedMasterRecipeMask: 0UL)); // ArcaneConduitPipe
        Assert.False(engine.TrySelectOutput(furnaceId, recipeId: 7, unlockedMasterRecipeMask: 1UL << 8)); // Wrong bit

        // Retrieving when Idle fails
        Assert.False(engine.TryRetrieveRefinedOutput(furnaceId, out var idleKind, out int idleUnits, out _));
        Assert.Equal(RefinedMaterialKind.None, idleKind);
        Assert.Equal(0, idleUnits);

        // Inserting before selecting fails
        Assert.False(engine.TryInsertRawInput(furnaceId, MaterialId.SoilClay, 4));

        // Select valid Furnace recipe #1 (ThinBrickWall: 2x SoilClay)
        Assert.True(engine.TrySelectOutput(furnaceId, recipeId: 1, unlockedMasterRecipeMask: 0UL));

        // Wrong raw MaterialId rejected
        Assert.False(engine.TryInsertRawInput(furnaceId, MaterialId.RockGranite, 4));
        // Insufficient raw units rejected
        Assert.False(engine.TryInsertRawInput(furnaceId, MaterialId.SoilClay, 1));

        // Valid insert enters Processing; retrieve before ready fails
        Assert.True(engine.TryInsertRawInput(furnaceId, MaterialId.SoilClay, 2));
        engine.Step60Hz(1UL);
        Assert.False(engine.TryRetrieveRefinedOutput(furnaceId, out var earlyKind, out int earlyUnits, out _));
        Assert.Equal(RefinedMaterialKind.None, earlyKind);
        Assert.Equal(0, earlyUnits);

        // Cannot re-select while Processing
        Assert.False(engine.TrySelectOutput(furnaceId, recipeId: 4, unlockedMasterRecipeMask: 0UL));
    }

    [Fact]
    public void RefinedWorkstationEngine_Step60Hz_WithLinkedPhysicalStations_ZeroSteadyStateGcAllocation()
    {
        var physical = new InWorldWorkstationManager();
        Assert.True(physical.RegisterStation(10, 64, 12, WorkstationType.ForgeHearth, MaterialId.RockBasalt, operatingTempK: 1420.0f));
        Assert.True(physical.RegisterStation(14, 64, 12, WorkstationType.Grindstone, MaterialId.RockSandstone, operatingTempK: 293.15f, rpm: 60.0f));
        int furnacePhysIdx = physical.FindStationIndex(10, 64, 12);
        int grinderPhysIdx = physical.FindStationIndex(14, 64, 12);

        var engine = new RefinedWorkstationEngine();
        int furnaceId = engine.RegisterWorkstation(MinimalWorkstationKind.Furnace, 10, 64, 12, furnacePhysIdx);
        int grinderId = engine.RegisterWorkstation(MinimalWorkstationKind.GrinderWorkbench, 14, 64, 12, grinderPhysIdx);

        // Queue large batches so both slots remain actively Processing across warmup + 600 measured ticks
        Assert.True(engine.TrySelectOutput(furnaceId, recipeId: 4, unlockedMasterRecipeMask: 0UL)); // 240 ticks/batch
        Assert.True(engine.TryInsertRawInput(furnaceId, MaterialId.MetalCopper, 10));              // 2400 ticks total (1200 ticks at 2x speed)
        Assert.True(engine.TrySelectOutput(grinderId, recipeId: 3, unlockedMasterRecipeMask: 0UL)); // 150 ticks/batch
        Assert.True(engine.TryInsertRawInput(grinderId, MaterialId.MetalIron, 12));                // 1800 ticks total (900 ticks at 2x speed)

        // Warmup
        for (ulong t = 1; t <= 60; t++)
        {
            physical.StepSimulationTick();
            engine.Step60Hz(t, physical);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 61; t <= 660; t++)
        {
            engine.Step60Hz(t, physical);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);

        // Verify 2x physical boost progressed ticks at double rate during the 660 ticks
        Assert.True(engine.TryGetSlot(furnaceId, out var fSlot));
        Assert.Equal(MinimalWorkstationState.Processing, fSlot.State);
        Assert.Equal(2400 - (660 * 2), fSlot.RemainingTicks);

        // Complete the remaining 540 ticks (at 2x speed) to reach 2400 progress total
        for (ulong t = 661; t <= 1200; t++)
        {
            engine.Step60Hz(t, physical);
        }
        Assert.True(engine.TryGetSlot(furnaceId, out fSlot));
        Assert.Equal(MinimalWorkstationState.ReadyToRetrieve, fSlot.State);
    }

    // -------------------------------------------------------------------------
    // Pillar 4B: Spiral Market Bubbles & NPC Professions
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(12)]
    [InlineData(16)]
    public void SpiralMarketBubbleEngine_PartitionsSettlements_MaxFourCivsPerBubbleAndFullCoverage(int settlementCount)
    {
        var engine = new SpiralMarketBubbleEngine();
        var inputs = new SpiralSettlementInput[settlementCount];
        var expectedCivs = new HashSet<int>();

        for (int i = 0; i < settlementCount; i++)
        {
            int civId = 100 + i;
            expectedCivs.Add(civId);
            float angle = i * 0.65f;
            float radius = 80.0f + (i * 42.0f);
            inputs[i] = new SpiralSettlementInput(
                settlementId: i + 1,
                civId: civId,
                worldX: MathF.Cos(angle) * radius,
                worldZ: MathF.Sin(angle) * radius,
                workstationCount: 1 + (i % 4),
                commodityPressure: 0.8f + (i % 5) * 0.25f);
        }

        engine.PartitionSettlementsIntoSpiralBubbles(TestSeed, inputs);

        Assert.True(engine.BubbleCount > 1, "12-16 distinct civ settlements must partition into multiple spiral bubbles.");
        Assert.Equal(engine.BubbleCount * SpiralMarketBubbleEngine.ProfessionsPerBubble, engine.ProfessionDemandCount);

        var coveredCivs = new HashSet<int>();
        foreach (ref readonly var b in engine.Bubbles)
        {
            Assert.InRange(b.CivCount, 1, SpiralMarketBubbleEngine.MaxCivsPerBubble);
            Assert.True(b.RadiusMeters >= 64.0f);
            Assert.True(b.BubblePriceFactor >= 0.50f && b.BubblePriceFactor <= 3.50f);

            foreach (int civ in expectedCivs)
            {
                if (b.ContainsCiv(civ))
                    coveredCivs.Add(civ);
            }
        }

        Assert.Equal(expectedCivs.Count, coveredCivs.Count);
    }

    [Fact]
    public void SpiralMarketBubbleEngine_MarketWorldAndEconomyOverloads_PartitionAndWireProfessions()
    {
        var terrain = new GeologicalStratigraphyGenerator(TestSeed);
        using var ledger = new HistoricalLedger(capacity: 256);
        var chronicle = new ProceduralHistoricalChronicleGenerator();
        chronicle.GenerateWorldHistory(ledger, TestSeed, totalYears: 200);

        var settings = MarketEconomySettings.Default;
        var marketWorld = MarketWorld.Build(
            settings,
            chronicle,
            terrain,
            ReadOnlySpan<PlotKeepOut>.Empty,
            plotSize: 16,
            keepOutMargin: 8,
            merchantCapacity: 64,
            plotCapacity: 64);
        marketWorld.RunHistory();

        var fromWorld = new SpiralMarketBubbleEngine();
        fromWorld.PartitionSettlementsIntoSpiralBubbles(TestSeed, marketWorld);

        var fromEconomy = new SpiralMarketBubbleEngine();
        fromEconomy.PartitionSettlementsIntoSpiralBubbles(TestSeed, marketWorld.Economy);

        Assert.True(fromWorld.BubbleCount > 0, "Real MarketWorld must yield at least one Spiral Market Bubble.");
        Assert.Equal(fromWorld.BubbleCount, fromEconomy.BubbleCount);
        Assert.Equal(fromWorld.ProfessionDemandCount, fromEconomy.ProfessionDemandCount);

        for (int i = 0; i < fromWorld.BubbleCount; i++)
        {
            var bw = fromWorld.Bubbles[i];
            var be = fromEconomy.Bubbles[i];
            Assert.InRange(bw.CivCount, 1, SpiralMarketBubbleEngine.MaxCivsPerBubble);
            Assert.Equal(bw.BubbleId, be.BubbleId);
            Assert.Equal(bw.CivCount, be.CivCount);
            Assert.Equal(bw.CenterX, be.CenterX);
            Assert.Equal(bw.CenterZ, be.CenterZ);
        }

        // Verify all 5 professions exist per bubble and respond to workstation orders, production, and Step60Hz
        int firstBubbleId = fromWorld.Bubbles[0].BubbleId;
        var seenProfessions = new HashSet<NpcProfessionKind>();
        int initialSmithDemand = 0;
        int initialPotterFulfilled = 0;
        foreach (ref readonly var p in fromWorld.ProfessionDemands)
        {
            if (p.BubbleId != firstBubbleId) continue;
            seenProfessions.Add(p.Profession);
            if (p.Profession == NpcProfessionKind.Smith) initialSmithDemand = p.DemandUnits;
            if (p.Profession == NpcProfessionKind.Potter) initialPotterFulfilled = p.FulfilledUnits;
        }

        Assert.Contains(NpcProfessionKind.Craftsman, seenProfessions);
        Assert.Contains(NpcProfessionKind.Smith, seenProfessions);
        Assert.Contains(NpcProfessionKind.Mason, seenProfessions);
        Assert.Contains(NpcProfessionKind.Potter, seenProfessions);
        Assert.Contains(NpcProfessionKind.Mage, seenProfessions);

        Assert.True(fromWorld.RecordWorkstationOrder(firstBubbleId, MinimalWorkstationKind.Furnace, RefinedMaterialKind.MetalPipe, units: 5));
        Assert.True(fromWorld.RecordRefinedProduction(firstBubbleId, RefinedMaterialKind.ThinBrickWall, units: 6));
        fromWorld.Step60Hz(60UL, marketWorld.Economy);

        int afterSmithDemand = 0;
        int afterPotterFulfilled = 0;
        foreach (ref readonly var p in fromWorld.ProfessionDemands)
        {
            if (p.BubbleId != firstBubbleId) continue;
            Assert.True(p.UnitPriceCopper > 0);
            if (p.Profession == NpcProfessionKind.Smith) afterSmithDemand = p.DemandUnits;
            if (p.Profession == NpcProfessionKind.Potter) afterPotterFulfilled = p.FulfilledUnits;
        }

        Assert.Equal(initialSmithDemand + 5, afterSmithDemand);
        Assert.Equal(initialPotterFulfilled + 6, afterPotterFulfilled);
    }

    [Fact]
    public void SpiralMarketBubbleEngine_Step60Hz_ZeroSteadyStateGcAllocation()
    {
        var engine = new SpiralMarketBubbleEngine();
        Span<SpiralSettlementInput> inputs = stackalloc SpiralSettlementInput[12];
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = new SpiralSettlementInput(
                settlementId: i + 1,
                civId: 10 + i,
                worldX: (i - 6) * 120.0f,
                worldZ: ((i % 4) - 2) * 110.0f,
                workstationCount: 2,
                commodityPressure: 1.15f);
        }
        engine.PartitionSettlementsIntoSpiralBubbles(TestSeed, inputs);

        // Warmup across 1 Hz cadence boundaries (60, 120)
        for (ulong t = 1; t <= 120; t++)
        {
            engine.Step60Hz(t);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 121; t <= 720; t++)
        {
            engine.Step60Hz(t);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    // -------------------------------------------------------------------------
    // Pillar 4C: Town Rumors & Legendary Masters
    // -------------------------------------------------------------------------

    [Fact]
    public void LegendaryMasterRumorEngine_SeedsDeterministicGroundedMasters_AndComputesAccurateBearings()
    {
        var bubbleEngine = new SpiralMarketBubbleEngine();
        Span<SpiralSettlementInput> inputs = stackalloc SpiralSettlementInput[8];
        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i] = new SpiralSettlementInput(
                settlementId: i + 1,
                civId: 20 + i,
                worldX: (i + 1) * 90.0f,
                worldZ: (i % 3) * 130.0f,
                workstationCount: 2,
                commodityPressure: 1.0f);
        }
        bubbleEngine.PartitionSettlementsIntoSpiralBubbles(TestSeed, inputs);

        static float Sampler(float wx, float wz) => 62.0f + MathF.Round(MathF.Sin(wx * 0.02f) * 4.0f + MathF.Cos(wz * 0.02f) * 3.0f);

        var r1 = new LegendaryMasterRumorEngine();
        var r2 = new LegendaryMasterRumorEngine();
        r1.SeedRegionalMasters(TestSeed, bubbleEngine.Bubbles, Sampler);
        r2.SeedRegionalMasters(TestSeed, bubbleEngine.Bubbles, Sampler);

        Assert.True(r1.MasterCount >= 5);
        Assert.Equal(r1.MasterCount, r2.MasterCount);

        var seenProfs = new HashSet<NpcProfessionKind>();
        for (int i = 0; i < r1.MasterCount; i++)
        {
            var m1 = r1.Masters[i];
            var m2 = r2.Masters[i];
            Assert.Equal(m1.WorldX, m2.WorldX);
            Assert.Equal(m1.WorldY, m2.WorldY);
            Assert.Equal(m1.WorldZ, m2.WorldZ);
            Assert.Equal(m1.Profession, m2.Profession);
            Assert.Equal(m1.UnlockRecipeId, m2.UnlockRecipeId);
            Assert.True(MathF.Abs(m1.WorldX) > 0.001f || MathF.Abs(m1.WorldZ) > 0.001f);
            Assert.Equal(Sampler(m1.WorldX, m1.WorldZ) + 1.0f, m1.WorldY, precision: 3);
            Assert.Equal(0, m1.Discovered);
            Assert.Equal(0, m1.Learned);
            seenProfs.Add(m1.Profession);
        }
        Assert.Equal(5, seenProfs.Count);

        // Grounded rumor distance + bearing math check
        float listenerX = -45.0f;
        float listenerZ = 25.0f;
        int originBubbleId = bubbleEngine.Bubbles[0].BubbleId;
        Assert.True(r1.TryGetLocationGroundedRumor(originBubbleId, listenerX, listenerZ, tickSeed: 420UL, out var rumor));

        Assert.True(r1.TryGetMaster(rumor.TargetMasterId, out var target));
        float dx = target.WorldX - listenerX;
        float dz = target.WorldZ - listenerZ;
        float expectedDist = MathF.Sqrt((dx * dx) + (dz * dz));
        float expectedBearing = MathF.Atan2(dx, -dz) * (180.0f / MathF.PI);
        if (expectedBearing < 0.0f) expectedBearing += 360.0f;

        Assert.InRange(rumor.DistanceMeters, expectedDist - 0.01f, expectedDist + 0.01f);
        Assert.InRange(rumor.BearingDegrees, expectedBearing - 0.05f, expectedBearing + 0.05f);
        Assert.Equal(target.WorldX, rumor.TargetWorldX);
        Assert.Equal(target.WorldZ, rumor.TargetWorldZ);

        string line = LegendaryMasterRumorEngine.FormatRumorLine(in rumor);
        Assert.Contains(target.Profession.ToString(), line);
        Assert.Contains($"{rumor.DistanceMeters:F0}m", line);
        Assert.Contains($"{rumor.BearingDegrees:F0}°", line);
        Assert.Contains($"#{rumor.UnlockRecipeId}", line);
    }

    [Fact]
    public void AdventureSocialDialogueEngine_EvaluateDialogueWithRumor_AndMasterTeachUnlockFlow()
    {
        var bubbleEngine = new SpiralMarketBubbleEngine();
        Span<SpiralSettlementInput> inputs = stackalloc SpiralSettlementInput[4];
        for (int i = 0; i < 4; i++)
        {
            inputs[i] = new SpiralSettlementInput(i + 1, 50 + i, i * 80.0f, i * 60.0f, 2, 1.0f);
        }
        bubbleEngine.PartitionSettlementsIntoSpiralBubbles(TestSeed, inputs);

        var rumorEngine = new LegendaryMasterRumorEngine();
        rumorEngine.SeedRegionalMasters(TestSeed, bubbleEngine.Bubbles, (x, z) => 60.0f);

        var profile = TraitPsychologyProfile.CreateDefault();
        int bubbleId = bubbleEngine.Bubbles[0].BubbleId;

        // Hostile NPC refuses rumor inquiry
        var hostileCtx = new DialogueEvaluationContext(
            heroId: 1UL,
            npcId: 99UL,
            topic: DialogueTopicKind.InquireRumors,
            heroCharisma: 0.25f,
            npcOpinionOfHero: -60.0f,
            ideologicalCompatibility: 0.0f,
            romanceAttraction: 0.0f,
            currentTick: 180L);
        var hostileResult = AdventureSocialDialogueEngine.EvaluateDialogueWithRumor(
            in hostileCtx, in profile, rumorEngine, bubbleId, 0.0f, 0.0f, out _, out bool hostileHasRumor);
        Assert.Equal(DialogueDirectiveToken.AidRefused, hostileResult.DirectiveToken);
        Assert.False(hostileHasRumor);

        // Friendly NPC grants rumor
        var friendlyCtx = new DialogueEvaluationContext(
            heroId: 1UL,
            npcId: 100UL,
            topic: DialogueTopicKind.InquireRumors,
            heroCharisma: 0.75f,
            npcOpinionOfHero: 25.0f,
            ideologicalCompatibility: 0.4f,
            romanceAttraction: 0.0f,
            currentTick: 240L);
        var friendlyResult = AdventureSocialDialogueEngine.EvaluateDialogueWithRumor(
            in friendlyCtx, in profile, rumorEngine, bubbleId, 0.0f, 0.0f, out var rumor, out bool friendlyHasRumor);
        Assert.Equal(DialogueDirectiveToken.InformationGranted, friendlyResult.DirectiveToken);
        Assert.True(friendlyHasRumor);
        Assert.True(rumor.TargetMasterId > 0);

        // Find the Smith Master (unlocks recipe #7 RunedAlloyFrame) and Mage Master (unlocks recipe #8 ArcaneConduitPipe)
        int smithMasterId = -1;
        int mageMasterId = -1;
        foreach (ref readonly var m in rumorEngine.Masters)
        {
            if (m.Profession == NpcProfessionKind.Smith && smithMasterId < 0) smithMasterId = m.MasterId;
            if (m.Profession == NpcProfessionKind.Mage && mageMasterId < 0) mageMasterId = m.MasterId;
        }
        Assert.True(smithMasterId > 0);
        Assert.True(mageMasterId > 0);

        Assert.True(rumorEngine.TryGetMaster(smithMasterId, out var smithMaster));
        Assert.True(rumorEngine.TryGetMaster(mageMasterId, out var mageMaster));

        ulong unlockedMask = 0UL;

        // Out-of-range Hero rejected
        Assert.False(rumorEngine.TryLearnFromMaster(
            smithMasterId,
            smithMaster.WorldX + 50.0f,
            smithMaster.WorldY,
            smithMaster.WorldZ,
            maxInteractDistMeters: 12.0f,
            ref unlockedMask,
            out _));
        Assert.Equal(0UL, unlockedMask);
        Assert.True(rumorEngine.TryGetMaster(smithMasterId, out var smithAfterFail));
        Assert.Equal(0, smithAfterFail.Discovered);
        Assert.Equal(0, smithAfterFail.Learned);

        // Within-range Hero learns RunedAlloyFrame (#7) and ArcaneConduitPipe (#8)
        Assert.True(rumorEngine.TryLearnFromMaster(
            smithMasterId,
            smithMaster.WorldX + 2.0f,
            smithMaster.WorldY,
            smithMaster.WorldZ - 2.0f,
            maxInteractDistMeters: 12.0f,
            ref unlockedMask,
            out byte smithRecipeId));
        Assert.Equal((byte)7, smithRecipeId);
        Assert.NotEqual(0UL, unlockedMask & (1UL << 7));
        Assert.True(rumorEngine.TryGetMaster(smithMasterId, out var smithLearned));
        Assert.Equal(1, smithLearned.Discovered);
        Assert.Equal(1, smithLearned.Learned);

        Assert.True(rumorEngine.TryLearnFromMaster(
            mageMasterId,
            mageMaster.WorldX,
            mageMaster.WorldY,
            mageMaster.WorldZ,
            maxInteractDistMeters: 12.0f,
            ref unlockedMask,
            out byte mageRecipeId));
        Assert.Equal((byte)8, mageRecipeId);
        Assert.NotEqual(0UL, unlockedMask & (1UL << 8));

        // Unlocked recipes now work end-to-end in RefinedWorkstationEngine
        var ws = new RefinedWorkstationEngine();
        int furnaceId = ws.RegisterWorkstation(MinimalWorkstationKind.Furnace, 5, 64, 5);
        int grinderId = ws.RegisterWorkstation(MinimalWorkstationKind.GrinderWorkbench, 8, 64, 5);

        Assert.True(ws.TrySelectOutput(furnaceId, recipeId: 7, unlockedMask));
        Assert.True(ws.TryInsertRawInput(furnaceId, MaterialId.MetalSteel, 2));
        Assert.True(ws.TrySelectOutput(grinderId, recipeId: 8, unlockedMask));
        Assert.True(ws.TryInsertRawInput(grinderId, MaterialId.MetalBronze, 2));

        for (ulong t = 1; t <= 360; t++)
        {
            ws.Step60Hz(t);
        }

        Assert.True(ws.TryRetrieveRefinedOutput(furnaceId, out var alloyKind, out int alloyUnits, out _));
        Assert.Equal(RefinedMaterialKind.RunedAlloyFrame, alloyKind);
        Assert.Equal(1, alloyUnits);

        Assert.True(ws.TryRetrieveRefinedOutput(grinderId, out var conduitKind, out int conduitUnits, out _));
        Assert.Equal(RefinedMaterialKind.ArcaneConduitPipe, conduitKind);
        Assert.Equal(2, conduitUnits);
    }

    // -------------------------------------------------------------------------
    // Pillar 4D: MainWorld & Snapshot Parity
    // -------------------------------------------------------------------------

    [Fact]
    public void DoubleBufferedSnapshot_Phase4TelemetryRoundtrip_PreservesCountsAndUnlocks()
    {
        var ws = new RefinedWorkstationEngine();
        int furnaceId = ws.RegisterWorkstation(MinimalWorkstationKind.Furnace, 1, 64, 1);
        int grinderId = ws.RegisterWorkstation(MinimalWorkstationKind.GrinderWorkbench, 3, 64, 1);
        Assert.True(ws.TrySelectOutput(furnaceId, 1, 0UL));
        Assert.True(ws.TryInsertRawInput(furnaceId, MaterialId.SoilClay, 2));

        var bubbles = new SpiralMarketBubbleEngine();
        Span<SpiralSettlementInput> inputs = stackalloc SpiralSettlementInput[5];
        for (int i = 0; i < 5; i++)
        {
            inputs[i] = new SpiralSettlementInput(i + 1, 1 + i, i * 100.0f, i * 40.0f, 2, 1.2f);
        }
        bubbles.PartitionSettlementsIntoSpiralBubbles(TestSeed, inputs);

        var masters = new LegendaryMasterRumorEngine();
        masters.SeedRegionalMasters(TestSeed, bubbles.Bubbles, (x, z) => 60.0f);

        ulong unlockMask = 0UL;
        var firstMaster = masters.Masters[0];
        Assert.True(masters.TryLearnFromMaster(firstMaster.MasterId, firstMaster.WorldX, firstMaster.WorldY, firstMaster.WorldZ, 12.0f, ref unlockMask, out _));

        // Step furnace to ReadyToRetrieve while leaving grinder Idle
        for (ulong t = 1; t <= 180; t++)
        {
            ws.Step60Hz(t);
        }

        var initial = new Phase4TelemetryPacket
        {
            MicroTickIndex = 0UL,
            StationCount = ws.SlotCount,
            ActiveProcessingCount = 0,
            ReadyOutputCount = 0,
            BubbleCount = bubbles.BubbleCount,
            MasterCount = masters.MasterCount,
            DiscoveredMasterCount = 0,
            LearnedMasterCount = 0,
            UnlockedRecipeMask = 0UL,
            AverageBubblePriceFactor = 1.0f
        };
        var buffer = new DoubleBufferedSnapshot<Phase4TelemetryPacket>(initial);

        int readyCount = 0;
        foreach (ref readonly var s in ws.Slots)
        {
            if (s.State == MinimalWorkstationState.ReadyToRetrieve) readyCount++;
        }
        int discovered = 0, learned = 0;
        foreach (ref readonly var m in masters.Masters)
        {
            if (m.Discovered != 0) discovered++;
            if (m.Learned != 0) learned++;
        }
        float factorSum = 0.0f;
        foreach (ref readonly var b in bubbles.Bubbles) factorSum += b.BubblePriceFactor;

        var published = new Phase4TelemetryPacket
        {
            MicroTickIndex = 180UL,
            StationCount = ws.SlotCount,
            ActiveProcessingCount = 0,
            ReadyOutputCount = readyCount,
            BubbleCount = bubbles.BubbleCount,
            MasterCount = masters.MasterCount,
            DiscoveredMasterCount = discovered,
            LearnedMasterCount = learned,
            UnlockedRecipeMask = unlockMask,
            AverageBubblePriceFactor = factorSum / bubbles.BubbleCount
        };
        var previous = buffer.Publish(published);
        Assert.Same(initial, previous);

        var current = buffer.Current;
        Assert.Equal(180UL, current.MicroTickIndex);
        Assert.Equal(2, current.StationCount);
        Assert.Equal(1, current.ReadyOutputCount);
        Assert.Equal(bubbles.BubbleCount, current.BubbleCount);
        Assert.Equal(masters.MasterCount, current.MasterCount);
        Assert.Equal(1, current.DiscoveredMasterCount);
        Assert.Equal(1, current.LearnedMasterCount);
        Assert.Equal(unlockMask, current.UnlockedRecipeMask);
        Assert.True(current.AverageBubblePriceFactor > 0.0f);
    }

    [Fact]
    public void MainWorld_Phase4RefinedMarkets_AllHooksAndSnapshotAreWired()
    {
        string solutionDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string mainWorldPath = Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.cs");
        string phase4Path = Path.Combine(solutionDir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.Phase4RefinedMarkets.cs");

        Assert.True(File.Exists(phase4Path), "MainWorld.Phase4RefinedMarkets.cs must exist.");

        string mainWorldCode = MainWorldSource.ReadAll(mainWorldPath);

        Assert.Contains("public struct Phase4Snapshot", mainWorldCode);
        Assert.Contains("DoubleBufferedSnapshot<Phase4SnapshotPacket>", mainWorldCode);
        Assert.Contains("InitPhase4RefinedMarkets();", mainWorldCode);
        Assert.Contains("StepPhase4RefinedMarkets(", mainWorldCode);
        Assert.Contains("UpdatePhase4RefinedMarketsPresentation();", mainWorldCode);
        Assert.Contains("TryHandlePhase4Command(", mainWorldCode);
        Assert.Contains("TryInteractPhase4Workstation(", mainWorldCode);
        Assert.Contains("TryComposePhase4RumorReply(", mainWorldCode);
    }
}
