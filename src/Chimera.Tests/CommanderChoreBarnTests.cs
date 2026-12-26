using System;
using Chimera.Core.Director;
using Xunit;

namespace Chimera.Tests;

public class CommanderChoreBarnTests
{
    [Fact]
    public void Step_ZeroHeapAllocation_And_IsolationDecaysMorale()
    {
        var barn = new CommanderChoreBarnEngine();
        barn.AssignChore(0, CompanionChoreType.Mine);
        barn.Step(0.016f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            barn.Step(0.5f);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.True(barn.Slots[0].Morale < 0.82f);
        Assert.True(barn.Slots[0].Productivity > 0.0f);
    }

    [Fact]
    public void SummonCouncil_GathersAll7Companions_AndRestoresMorale()
    {
        var barn = new CommanderChoreBarnEngine();
        for (int i = 0; i < 400; i++) barn.Step(0.5f);
        float preMorale = barn.Slots[0].Morale;

        string briefing = barn.SummonCouncil(10f, 70f, 20f);
        Assert.True(barn.IsCouncilActive);
        Assert.Contains("COUNCIL BRIEFING (7 Companions)", briefing);
        Assert.True(barn.Slots[0].Morale > preMorale);
        Assert.Equal(CompanionChoreType.CouncilBriefing, barn.Slots[6].Chore);
    }
}
