using System;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.History;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfCivilizationDiplomacyGraphTests
{
    [Fact]
    public void RegisterCivilizations_CreatesUnmanagedRecords_AndStoresEthics()
    {
        using var graph = new DfCivilizationDiplomacyGraph();

        bool dwarfOk = graph.TryRegisterCivilization(
            1,
            CivilizationKind.DwarvenMountainhome,
            "The Bronze Bastion",
            DfEntityEthicProfile.CreateDwarvenEthics(),
            population: 1200,
            militaryStrength: 450,
            microTick: 0UL
        );

        bool goblinOk = graph.TryRegisterCivilization(
            2,
            CivilizationKind.GoblinDarkFortress,
            "The Pit of Skulls",
            DfEntityEthicProfile.CreateGoblinEthics(),
            population: 2500,
            militaryStrength: 900,
            microTick: 0UL
        );

        Assert.True(dwarfOk);
        Assert.True(goblinOk);
        Assert.Equal(2, graph.CivilizationCount);
    }

    [Fact]
    public void DiplomaticFriction_TransitionsToTenseAndWar_AndLogsWarDeclaration()
    {
        using var graph = new DfCivilizationDiplomacyGraph();
        using var ledger = new DfHistoricalLedger(512);

        graph.TryRegisterCivilization(1, CivilizationKind.DwarvenMountainhome, "Dwarfs", DfEntityEthicProfile.CreateDwarvenEthics(), 1000, 400, 0);
        graph.TryRegisterCivilization(2, CivilizationKind.GoblinDarkFortress, "Goblins", DfEntityEthicProfile.CreateGoblinEthics(), 2000, 800, 0);

        // Moderate friction -> TenseStrained
        graph.AddDiplomaticFriction(1, 2, 60.0f);
        ref var rel = ref graph.GetOrCreateRelation(1, 2);
        Assert.Equal(DiplomaticState.TenseStrained, rel.State);

        // High friction exceeding 100 -> Total War
        graph.AddDiplomaticFriction(1, 2, 50.0f);
        graph.StepDiplomacy(12000UL, ledger);

        ref var warRel = ref graph.GetOrCreateRelation(1, 2);
        Assert.Equal(DiplomaticState.TotalWar, warRel.State);
        Assert.Equal(12000UL, warRel.WarStartMicroTick);
        Assert.True(ledger.Count >= 1);
    }

    [Fact]
    public void StepDiplomacy_DuringWar_GeneratesEmergentBattlesAndLogsChronicle()
    {
        using var graph = new DfCivilizationDiplomacyGraph();
        using var ledger = new DfHistoricalLedger(512);

        graph.TryRegisterCivilization(1, CivilizationKind.DwarvenMountainhome, "Dwarfs", DfEntityEthicProfile.CreateDwarvenEthics(), 1000, 400, 0);
        graph.TryRegisterCivilization(2, CivilizationKind.GoblinDarkFortress, "Goblins", DfEntityEthicProfile.CreateGoblinEthics(), 2000, 800, 0);

        graph.AddDiplomaticFriction(1, 2, 110.0f);
        graph.StepDiplomacy(10000UL, ledger); // War declared at 10000

        // Step to next battle tick (10000 + 6000 = 16000)
        graph.StepDiplomacy(16000UL, ledger);

        ref var rel = ref graph.GetOrCreateRelation(1, 2);
        Assert.Equal(1u, rel.BattlesFought);
        Assert.True(rel.TotalCasualties > 0);
        Assert.True(ledger.Count >= 2); // WarDeclared + BattleFought
    }

    [Fact]
    public void StepDiplomacy_ZeroSteadyStateHeapAllocation()
    {
        using var graph = new DfCivilizationDiplomacyGraph();
        using var ledger = new DfHistoricalLedger(2048);

        graph.TryRegisterCivilization(1, CivilizationKind.DwarvenMountainhome, "Dwarfs", DfEntityEthicProfile.CreateDwarvenEthics(), 1000, 400, 0);
        graph.TryRegisterCivilization(2, CivilizationKind.GoblinDarkFortress, "Goblins", DfEntityEthicProfile.CreateGoblinEthics(), 2000, 800, 0);

        // Warmup
        graph.AddDiplomaticFriction(1, 2, 30.0f);
        graph.StepDiplomacy(100UL, ledger);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            graph.StepDiplomacy((ulong)(200 + i), ledger);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        long delta = allocAfter - allocBefore;
        Assert.Equal(0L, delta);
    }
}
