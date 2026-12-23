using System;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfCivilizationDiplomacyGraphTests
{
    [Fact]
    public void FrictionEscalatesToTotalWar_RecordsLedgerEvent_AndDecaysToArmistice()
    {
        using var graph = new DfCivilizationDiplomacyGraph();
        using var ledger = new DfHistoricalLedger();

        Assert.True(graph.TryRegisterCivilization(1, CivilizationKind.DwarvenMountainhome, "Coppervein".AsSpan(), DfEntityEthicProfile.CreateDwarvenEthics(), 400, 120, 0));
        Assert.True(graph.TryRegisterCivilization(2, CivilizationKind.ElvenForestRetreat, "Starleaf".AsSpan(), DfEntityEthicProfile.CreateElvenEthics(), 350, 90, 0));

        graph.AddDiplomaticFriction(1, 2, 55.0f);
        Span<DiplomaticRelationRecord> rels = stackalloc DiplomaticRelationRecord[4];
        Assert.Equal(1, graph.CopyRelations(rels));
        Assert.Equal(DiplomaticState.TenseStrained, rels[0].State);

        graph.AddDiplomaticFriction(1, 2, 50.0f); // 105 >= 100 WarThresholdFriction
        graph.StepDiplomacy(1000, ledger);

        Assert.Equal(1, graph.CopyRelations(rels));
        Assert.Equal(DiplomaticState.TotalWar, rels[0].State);
        Assert.True(ledger.Count >= 1);

        // Step through emergent battles every 6000 microTicks until friction decays below ArmisticeThresholdFriction (20)
        for (ulong t = 7000; t <= 49000; t += 6000)
        {
            graph.StepDiplomacy(t, ledger);
        }

        Assert.Equal(1, graph.CopyRelations(rels));
        Assert.True(rels[0].BattlesFought >= 1);
        Assert.True(rels[0].TotalCasualties > 0);
        Assert.Equal(DiplomaticState.Armistice, rels[0].State);
    }

    [Fact]
    public void StepDiplomacy_IsZeroAllocationInSteadyState()
    {
        using var graph = new DfCivilizationDiplomacyGraph();
        using var ledger = new DfHistoricalLedger();

        graph.TryRegisterCivilization(1, CivilizationKind.DwarvenMountainhome, "Dwarves".AsSpan(), DfEntityEthicProfile.CreateDwarvenEthics(), 400, 100, 0);
        graph.TryRegisterCivilization(2, CivilizationKind.HumanKingdom, "Humans".AsSpan(), DfEntityEthicProfile.CreateHumanEthics(), 500, 100, 0);
        graph.GetOrCreateRelation(1, 2);
        graph.StepDiplomacy(1, ledger);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 2; t <= 61; t++)
            graph.StepDiplomacy(t, ledger);
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
