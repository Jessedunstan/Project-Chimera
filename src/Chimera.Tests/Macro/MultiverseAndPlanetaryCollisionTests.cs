using System;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Events;
using Chimera.Core.Macro.Items;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Independent Phase 5 behavioral and 1,000-tick 0-byte steady-state GC tests
/// for <see cref="MultiverseMarketLedgerEngine"/> and <see cref="PlanetaryCollisionAndDragonHeartEngine"/>.
/// </summary>
public sealed class MultiverseAndPlanetaryCollisionTests
{
    [Fact]
    public void MultiverseMarketLedgerEngine_CrossSeedScarcitySpike_SellGlutDecay_AndAntiNerfFloor()
    {
        var singleSeedLedger = new MultiverseMarketLedgerEngine();
        singleSeedLedger.Initialize(0x111111UL);

        var multiSeedLedger = new MultiverseMarketLedgerEngine();
        multiSeedLedger.Initialize(0x111111UL);

        ushort runeId = MultiverseMarketLedgerEngine.EnchantmentHasteRuneId;
        Assert.True(singleSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry initial));
        float launchFloor = initial.BaselineCostFloor;
        Assert.True(launchFloor >= 35.0f);

        // Anti-nerf invariant: attempting to re-register with a lower cost never reduces BaselineCostFloor
        multiSeedLedger.RegisterOrUpdateGood(runeId, 2.0f, MultiverseGoodCategory.Enchantment);
        Assert.True(multiSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry afterLowerRegister));
        Assert.Equal(launchFloor, afterLowerRegister.BaselineCostFloor);

        // Equal total buy volume (40 units): 1 seed vs 4 distinct seeds
        for (int i = 0; i < 4; i++)
        {
            Assert.True(singleSeedLedger.RecordGlobalBuy(0xAAAA0001UL, runeId, 10.0f, (ulong)(i + 1), out _));
            Assert.True(multiSeedLedger.RecordGlobalBuy(0xAAAA0001UL + (ulong)(i * 7919), runeId, 10.0f, (ulong)(i + 1), out _));
        }

        Assert.True(singleSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry singleAfter));
        Assert.True(multiSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry multiAfter));

        Assert.True(multiAfter.AdaptiveScarcityMultiplier > 1.5f);
        Assert.True(multiAfter.AdaptiveScarcityMultiplier > singleAfter.AdaptiveScarcityMultiplier,
            $"Cross-seed buying should spike scarcity higher ({multiAfter.AdaptiveScarcityMultiplier}) than single-seed ({singleAfter.AdaptiveScarcityMultiplier}).");
        Assert.True(multiAfter.EffectiveCost > launchFloor);

        // Mass sell-dump crashes MarketGlutDecay01 and EffectiveSellPayout, while keeping EffectiveCost >= BaselineCostFloor
        float payoutBeforeGlut = multiAfter.EffectiveSellPayout;
        Assert.True(multiSeedLedger.RecordGlobalSell(0xBBBB0001UL, runeId, 60.0f, 10UL, out MultiverseGoodTelemetry afterGlut));
        Assert.True(afterGlut.MarketGlutDecay01 < 0.25f);
        Assert.True(afterGlut.MarketGlutDecay01 >= 0.05f);
        Assert.True(afterGlut.EffectiveSellPayout < payoutBeforeGlut * 0.5f);
        Assert.True(afterGlut.EffectiveCost >= afterGlut.BaselineCostFloor);

        // Step 60s (3,600 ticks) to verify glut recovers gradually and BaselineCostFloor never drops below launchFloor
        for (ulong t = 11; t <= 3610; t++)
        {
            multiSeedLedger.StepTick(t, 1.0f / 60.0f);
            Assert.True(multiSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry tickState));
            Assert.True(tickState.EffectiveCost >= launchFloor);
            Assert.Equal(launchFloor, tickState.BaselineCostFloor);
        }

        Assert.True(multiSeedLedger.TryGetGoodTelemetry(runeId, out MultiverseGoodTelemetry relaxed));
        Assert.True(relaxed.MarketGlutDecay01 > afterGlut.MarketGlutDecay01);
    }

    [Fact]
    public void MultiverseMarketLedgerEngine_PublicGateTradeDeals_GenerateEmpireWealthAndUnity()
    {
        var ledger = new MultiverseMarketLedgerEngine();
        ledger.Initialize(0x3249654F4F44954UL);

        int publicGateId = ledger.RegisterOrUpdateGate(
            gateId: 50,
            seedHash: 0xABCDEF01UL,
            worldName: "Solaris-Public-Hub",
            isPublicNotFriendsOnly: true,
            tariffRate01: 0.05f,
            localProsperity01: 0.60f);

        int privateGateId = ledger.RegisterOrUpdateGate(
            gateId: 51,
            seedHash: 0xABCDEF02UL,
            worldName: "Cloistered-Friends-Gate",
            isPublicNotFriendsOnly: false,
            tariffRate01: 0.05f,
            localProsperity01: 0.60f);

        Assert.Equal(50, publicGateId);
        Assert.Equal(51, privateGateId);

        int pubDealId = ledger.CreateTradeDeal(0x3249654F4F44954UL, publicGateId, (ushort)SimItemArchetypeId.AdamantineBlade, 10.0f, out TradeDealContract pubContract);
        int privDealId = ledger.CreateTradeDeal(0x3249654F4F44954UL, privateGateId, (ushort)SimItemArchetypeId.AdamantineBlade, 10.0f, out TradeDealContract privContract);
        Assert.True(pubDealId > 0 && privDealId > 0);
        Assert.True(pubContract.TribeUnityBonus01 > privContract.TribeUnityBonus01);

        // Advance enough ticks for the wandering merchant (0.20 hops/sec => 1 hop per 300 ticks) to visit all gates multiple times
        for (ulong t = 1; t <= 3600; t++)
        {
            ledger.StepTick(t, 1.0f / 60.0f);
        }

        Assert.True(ledger.Merchant.HopsCompleted >= 10u);
        Assert.True(ledger.TotalEmpireWealth > 0.0f);
        Assert.True(ledger.AggregateTribeUnity01 > 0.0f);

        // Locate public vs private deal accumulated wealth
        TradeDealContract finalPub = default;
        TradeDealContract finalPriv = default;
        foreach (ref readonly var c in ledger.ContractsSpan)
        {
            if (c.ContractId == pubDealId) finalPub = c;
            if (c.ContractId == privDealId) finalPriv = c;
        }

        Assert.True(finalPub.CyclesCompleted > 0u);
        Assert.True(finalPub.AccumulatedEmpireWealth > 0.0f);
        Assert.True(finalPub.AccumulatedEmpireWealth > finalPriv.AccumulatedEmpireWealth);
    }

    [Fact]
    public void MultiverseMarketLedgerEngine_1000Ticks_ZeroSteadyStateHeapAllocation()
    {
        var ledger = new MultiverseMarketLedgerEngine();
        ledger.Initialize(0x3249654F4F44954UL);

        for (ulong t = 1; t <= 60; t++)
        {
            ledger.StepTick(t, 1.0f / 60.0f);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 61; t <= 1060; t++)
        {
            ledger.StepTick(t, 1.0f / 60.0f);
            _ = ledger.TryGetGoodTelemetry(MultiverseMarketLedgerEngine.EnchantmentHasteRuneId, out _);
            _ = ledger.TryGetGate(1, out _);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }

    [Fact]
    public void PlanetaryCollisionAndDragonHeartEngine_TribeUnityGate_BlocksFragmentedStrikesAndAllowsUnifiedBreach()
    {
        var engine = new PlanetaryCollisionAndDragonHeartEngine();
        engine.Reset(0x3249654F4F44954UL);
        engine.StartCollision(isMirrorServerMerge: true, initialDistanceKm: 12000.0f);

        // Fragmented default alliance cannot pierce the mirror core anchor
        WorldTribeAllianceState fragmented = WorldTribeAllianceState.CreateDefault();
        Assert.True(fragmented.CombinedUnity01 < PlanetaryCollisionAndDragonHeartEngine.MinUnityRequiredToBreach);
        Assert.False(engine.StrikeMirrorCoreAnchor(2.0f, in fragmented));
        Assert.Equal(1.0f, engine.State.MirrorAnchorIntegrity01);
        Assert.Equal(0, engine.State.MirrorStrikeCount);

        // Harmonic weakest-link weighting: 3 tribes at 1.0 + 1 tribe at 0.0 => 0.70*0.75 + 0.30*0.0 = 0.525 < 0.70 -> still blocked!
        var lopsided = new WorldTribeAllianceState
        {
            DwarfPledge01 = 1.0f,
            ElfPledge01 = 1.0f,
            HumanPledge01 = 1.0f,
            NomadPledge01 = 0.0f
        };
        lopsided.RecomputeCombinedUnity();
        Assert.True(lopsided.CombinedUnity01 < PlanetaryCollisionAndDragonHeartEngine.MinUnityRequiredToBreach);
        Assert.False(engine.StrikeMirrorCoreAnchor(2.0f, in lopsided));

        // Advance simulation ticks under fragmented alliance -> approach distance shrinks and home integrity erodes
        float initialDist = engine.State.ApproachDistanceKm;
        for (ulong t = 1; t <= 120; t++)
        {
            engine.StepCollisionTick(t, in fragmented, 1.0f / 60.0f);
        }
        Assert.True(engine.State.ApproachDistanceKm < initialDist);
        Assert.True(engine.State.HomeAnchorIntegrity01 < 1.0f);

        // Uniting all 4 tribes >= 0.70 unlocks mirror core breach
        WorldTribeAllianceState unified = WorldTribeAllianceState.CreateUnified(0.85f);
        Assert.True(unified.CombinedUnity01 >= PlanetaryCollisionAndDragonHeartEngine.MinUnityRequiredToBreach);

        bool firstStrike = engine.StrikeMirrorCoreAnchor(0.45f, in unified);
        Assert.True(firstStrike);
        Assert.True(engine.State.MirrorAnchorIntegrity01 < 1.0f);
        Assert.Equal(1, engine.State.MirrorStrikeCount);
        Assert.Equal(PlanetaryCollisionOutcome.Pending, engine.State.Outcome);

        // Finishing strike crumbles mirror planet into asteroid belt and reveals Second-Sun Dragon Egg
        bool finalStrike = engine.StrikeMirrorCoreAnchor(1.50f, in unified);
        Assert.True(finalStrike);
        Assert.Equal(0.0f, engine.State.MirrorAnchorIntegrity01);
        Assert.Equal(PlanetaryCollisionOutcome.HomeSurvivedMirrorCrumbled, engine.State.Outcome);
        Assert.False(engine.State.IsActive);
        Assert.True(engine.State.AsteroidBeltFormed);
        Assert.Equal(1.0f, engine.State.BeltFormationProgress01);
        Assert.True(engine.State.SecondSunDragonEggRevealed);
        Assert.True(engine.State.SecondSunLuminosity01 >= 0.9f);
        Assert.True(engine.State.DragonHeartThermalFlux01 >= 0.9f);

        // Residual ticks decay tidal quakes and sustain pulsing second sun
        for (ulong t = 121; t <= 240; t++)
        {
            engine.StepCollisionTick(t, in unified, 1.0f / 60.0f);
        }
        Assert.True(engine.State.SecondSunLuminosity01 >= 0.90f);
    }

    [Fact]
    public void PlanetaryCollisionAndDragonHeartEngine_UncheckedRocheCollapse_CrumblesHomeWorld()
    {
        var engine = new PlanetaryCollisionAndDragonHeartEngine();
        engine.Reset(0x3249654F4F44954UL);
        engine.StartCollision(isMirrorServerMerge: true, initialDistanceKm: PlanetaryCollisionAndDragonHeartEngine.RocheContactDistanceKm);

        WorldTribeAllianceState fragmented = WorldTribeAllianceState.CreateDefault();
        for (ulong t = 1; t <= 3000 && engine.State.Outcome == PlanetaryCollisionOutcome.Pending; t++)
        {
            engine.StepCollisionTick(t, in fragmented, 0.1f);
        }

        Assert.Equal(PlanetaryCollisionOutcome.HomeCrumbled, engine.State.Outcome);
        Assert.Equal(0.0f, engine.State.HomeAnchorIntegrity01);
        Assert.False(engine.State.SecondSunDragonEggRevealed);
        Assert.Equal(0.0f, engine.State.SecondSunLuminosity01);
    }

    [Fact]
    public void PlanetaryCollisionAndDragonHeartEngine_1000Ticks_ZeroSteadyStateHeapAllocation()
    {
        var engine = new PlanetaryCollisionAndDragonHeartEngine();
        engine.Reset(0x3249654F4F44954UL);
        engine.StartCollision(isMirrorServerMerge: true, initialDistanceKm: 18000.0f);

        WorldTribeAllianceState alliance = WorldTribeAllianceState.CreateUnified(0.80f);
        for (ulong t = 1; t <= 50; t++)
        {
            engine.StepCollisionTick(t, in alliance, 1.0f / 60.0f);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 51; t <= 1050; t++)
        {
            engine.StepCollisionTick(t, in alliance, 1.0f / 60.0f);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, allocAfter - allocBefore);
    }
}
