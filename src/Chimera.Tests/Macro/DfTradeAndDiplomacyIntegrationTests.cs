using System;
using System.Numerics;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfTradeAndDiplomacyIntegrationTests
{
    [Fact]
    public void AllWoodItemArchetypes_ResolveToWoodenGoods_AndTriggerElvenNatureSanctityTaboo()
    {
        var elvenEthics = DfEntityEthicProfile.CreateElvenEthics();
        Assert.Equal(1.0f, elvenEthics.NatureSanctity, 3);

        int woodItemsChecked = 0;
        foreach (SimItemArchetypeId id in Enum.GetValues<SimItemArchetypeId>())
        {
            if (id == SimItemArchetypeId.None) continue;
            var def = SimItemArchetypeRegistry.GetDefinition(id);
            if (!MaterialRegistry.IsWood(def.DefaultMaterial)) continue;

            woodItemsChecked++;
            var kind = DwarvenTradeDepotStation.ResolveCommodityFromArchetype(id, out float val, out float kg, out bool isWood);
            Assert.True(isWood, $"Item {id} with wood material {def.DefaultMaterial} must flag isWoodenGood.");
            Assert.Equal(TradeCommodityKind.WoodenGoods, kind);

            var caravan = new DfCaravanRecord(1, DfCaravanSeason.SpringElves, 2000f);
            var agreement = new DfTradeAgreement((ushort)kind, 1.2f, 10);
            Assert.False(DfTradeAndDiplomacyEngine.TryExecuteTrade(ref caravan, ref agreement, elvenEthics, val, kg, 1, isWood));
            Assert.True(caravan.IsOffended);
            Assert.True(caravan.DiplomaticFriction >= 45.0f);
        }

        Assert.True(woodItemsChecked >= 9, $"Expected >=9 wood archetypes in SimItemArchetypeRegistry, got {woodItemsChecked}.");
    }

    [Fact]
    public void IncrementalLoggingFriction_NoQuadraticCompounding_CrossesWarAndForcesDeparture()
    {
        var elvenEthics = DfEntityEthicProfile.CreateElvenEthics();
        float friction = 0f;
        int prevFelled = 0;

        // 20 trees within quota -> 0 friction
        DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(ref friction, elvenEthics, prevFelled, 20, allowedTreeQuota: 20);
        prevFelled = 20;
        Assert.Equal(0f, friction);

        // 40 more trees felled (60 total = 40 excess * 2.5 = 100 friction -> State of War!)
        for (int t = 21; t <= 60; t++)
        {
            DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(ref friction, elvenEthics, prevFelled, t, allowedTreeQuota: 20);
            prevFelled = t;
        }
        Assert.Equal(100.0f, friction, 2);
        Assert.True(DfTradeAndDiplomacyEngine.IsStateOfWar(friction));

        // Syncing with DwarvenTradeDepotStation forces PackingUp & offended flag
        var depot = DwarvenTradeDepotStation.CreateDefault(Vector3.Zero);
        DwarvenTradeDepotStation.ArriveCaravan(ref depot, DfCaravanSeason.SpringElves);
        var caravan = new DfCaravanRecord(2, DfCaravanSeason.SpringElves, 3000f);
        var agreement = new DfTradeAgreement((ushort)TradeCommodityKind.HerbalTincture, 1.5f, 10);
        DwarvenTradeDepotStation.SyncWithDiplomacy(ref depot, in caravan, in agreement, friction);

        Assert.Equal(TradeDepotCaravanStatus.PackingUp, depot.CaravanStatus);
        Assert.True((depot.Flags & 0x4) != 0);
    }

    [Fact]
    public void DfTradeAndDiplomacy_ZeroSteadyStateGcAllocations()
    {
        var dwarfEthics = DfEntityEthicProfile.CreateDwarvenEthics();
        var depot = DwarvenTradeDepotStation.CreateDefault(Vector3.Zero);
        DwarvenTradeDepotStation.ArriveCaravan(ref depot, DfCaravanSeason.AutumnDwarves);
        var caravan = new DfCaravanRecord(1, DfCaravanSeason.AutumnDwarves, 5000f);
        var agreement = new DfTradeAgreement((ushort)TradeCommodityKind.DwarvenAle, 1.5f, 100);
        float friction = 0f;

        for (int w = 0; w < 64; w++)
        {
            DwarvenTradeDepotStation.StepSimulation(ref depot, 1f / 60f);
            DwarvenTradeDepotStation.SyncWithDiplomacy(ref depot, in caravan, in agreement, friction);
            DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(ref friction, dwarfEthics, w, w + 1);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 600; t++)
        {
            DwarvenTradeDepotStation.StepSimulation(ref depot, 1f / 60f);
            DwarvenTradeDepotStation.SyncWithDiplomacy(ref depot, in caravan, in agreement, friction);
            DfTradeAndDiplomacyEngine.AccumulateIncrementalLoggingFriction(ref friction, dwarfEthics, 100, 100);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }

    [Fact]
    public void ElvenGrove_LinksToCaravanDiplomacy_AndExchangeUpdatesFrictionAndGrove()
    {
        var bank = new ContinuousParameterBank();
        var groveSites = ElvenTestGrove.FindTestSeedGrove();
        var world = ElvenTestGrove.BuildWorld(groveSites, preallocateChunks: true);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, groveSites, bank);
        Assert.True(settlement.GrowFoundation(world));
        var engine = new ElvenSettlementEngine(settlement, bank);
        for (ulong t = 0; t < 10; t++) engine.StepMicroTick(t, world);

        var caravan = new DfCaravanRecord(2, DfCaravanSeason.SpringElves, 3500f);
        var agreement = new DfTradeAgreement((ushort)TradeCommodityKind.HerbalTincture, 1.2f, 20);
        float friction = 0f;

        // Peaceful trade executes via grove ethics, records caravan exchange, and stays calm
        Assert.True(DfTradeAndDiplomacyEngine.TryExecuteGroveCaravanTrade(engine, ref caravan, ref agreement, ref friction, 25f, 1f, 2, isWoodenGood: false));
        Assert.Equal(1, engine.CaravanTradesCompleted);
        Assert.True(engine.CaravanTradeValueTotal > 0f);
        Assert.False(caravan.IsOffended);

        // Harming a redwood in the grove raises grove grievance -> syncs into caravan friction -> war forces departure
        var heart = settlement.GetTree(settlement.HeartTreeIndex);
        Assert.True(engine.ReportDisturbance(world, heart.OriginX + 3, heart.SurfaceY + 12, heart.OriginZ));
        // Gouge enough trunk voxels so grievance crosses WarThresholdFriction
        for (int dy = 10; dy <= 25; dy++)
        {
            for (int dx = 0; dx <= 3; dx++)
            {
                int wx = heart.OriginX + dx;
                int wy = heart.SurfaceY + dy;
                if (world.GetVoxel(wx, wy, heart.OriginZ).Material == MaterialId.WoodRedwood)
                {
                    world.SetVoxel(wx, wy, heart.OriginZ, Voxel.Air);
                    engine.ReportDisturbance(world, wx, wy, heart.OriginZ);
                }
            }
        }
        DfTradeAndDiplomacyEngine.SyncElvenGroveCaravan(engine, ref caravan, ref agreement, ref friction);
        Assert.True(friction > 0f);

        // Offering a wooden good offends both caravan and grove
        Assert.False(DfTradeAndDiplomacyEngine.TryExecuteGroveCaravanTrade(engine, ref caravan, ref agreement, ref friction, 14f, 5f, 1, isWoodenGood: true));
        Assert.True(caravan.IsOffended);
        Assert.Equal(1, engine.CaravanOffenses);
        Assert.True(friction >= 45f);
    }
}
