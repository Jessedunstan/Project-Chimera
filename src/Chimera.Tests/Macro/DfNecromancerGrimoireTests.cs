using System;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfNecromancerGrimoireTests
{
    private const ulong TestSeed = 0xDEADBEEFCAFE1337UL;

    [Fact]
    public void GenerateGrimoireSlab_DeterministicFromSeed_GeneratesObsidianSlabAndValidTitle()
    {
        var slab1 = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(TestSeed, 666, 12000UL);
        var slab2 = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(TestSeed, 666, 12000UL);

        Assert.Equal(slab1.SlabId, slab2.SlabId);
        Assert.Equal(slab1.Title, slab2.Title);
        Assert.Equal((ushort)MaterialId.RockObsidian, slab1.PrimaryMaterialId);
        Assert.InRange(slab1.MasteryLevel, (byte)1, (byte)3);
        Assert.False(string.IsNullOrWhiteSpace(slab1.Title.ToString()));
    }

    [Fact]
    public void RecordTowerAndGrimoireInChronicle_RecordsEventsInDfHistoricalLedger()
    {
        using var ledger = new DfHistoricalLedger(1024);
        var slab = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(TestSeed, 777, 50000UL);

        bool success = DfNecromancerGrimoireEngine.RecordTowerAndGrimoireInChronicle(
            ledger,
            in slab,
            chunkX: -4,
            chunkZ: 8,
            microTick: 50000UL,
            out ulong towerEventId,
            out ulong grimoireEventId);

        Assert.True(success);
        Assert.True(towerEventId > 0);
        Assert.True(grimoireEventId > 0);
        Assert.Equal(2, ledger.Count);
    }

    [Fact]
    public void GenerateGrimoireSlab_ZeroSteadyStateHeapAllocation()
    {
        // Warmup
        _ = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(TestSeed, 1, 100UL);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = DfNecromancerGrimoireEngine.GenerateGrimoireSlab(TestSeed + (ulong)i, (uint)i, (ulong)(i * 60));
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();

        long delta = allocAfter - allocBefore;
        Assert.Equal(0L, delta);
    }
}
