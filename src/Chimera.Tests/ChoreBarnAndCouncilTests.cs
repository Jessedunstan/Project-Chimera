using System;
using System.Runtime.InteropServices;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class ChoreBarnAndCouncilTests
{
    [Fact]
    public void ChoreBarnStructs_AreUnmanagedBlittable()
    {
        Assert.True(Marshal.SizeOf<ChoreBarnItem>() > 0);
        Assert.True(Marshal.SizeOf<CompanionChoreSlotState>() > 0);
        Assert.True(Marshal.SizeOf<CouncilDecisionEntry>() > 0);
        Assert.True(Marshal.SizeOf<ChoreBarnBoardTelemetry>() > 0);
    }

    [Fact]
    public void ChoreBarn_AssignReorderUnassignAndComplete_TracksStatusesAndSyncsRegistry()
    {
        var registry = new ColonyDesignationRegistry();
        var logistics = new ColonistLogisticsEngine(colonistCount: 7, stockpileCapacity: 64);
        var board = new ChoreBarnCouncilBoard(registry, logistics);

        var o1 = ArchitectDesignationOrder.CreateMineVoxel(10, 5, -4);
        var o2 = ArchitectDesignationOrder.CreateConstructStructure(12, 5, -4, MaterialId.RockGranite);
        var o3 = ArchitectDesignationOrder.CreateHaulToStockpile(14, 5, -4, MaterialId.RockLimestone);

        Assert.True(board.EnqueueChore(in o1, ChoreCategory.MineVoxel, out uint id1, preferredCompanionSlot: 0, tick: 10));
        Assert.True(board.EnqueueChore(in o2, ChoreCategory.ConstructStructure, out uint id2, preferredCompanionSlot: ChoreBarnCouncilBoard.UnassignedSlot, tick: 10));
        Assert.True(board.EnqueueChore(in o3, ChoreCategory.HaulToStockpile, out uint id3, preferredCompanionSlot: 2, tick: 10));

        Assert.Equal(3, board.ActiveChoreCount);
        Assert.Equal(3, registry.ActiveDesignationCount);

        // Assign chore 2 to companion 1, verify Working state
        Assert.True(board.AssignCompanion(id2, companionSlot: 1, tick: 20));
        Assert.True(board.TryGetChore(id2, out var c2));
        Assert.Equal(ChoreStatus.Working, c2.Status);
        Assert.Equal((byte)1, c2.AssignedCompanionSlot);

        // Prioritize chore 3 to top of queue (index 0)
        Assert.True(board.MoveChoreToIndex(id3, 0));
        Span<ChoreBarnItem> chores = stackalloc ChoreBarnItem[8];
        int count = board.CopyChores(chores);
        Assert.Equal(3, count);
        Assert.Equal(id3, chores[0].ChoreId);
        Assert.Equal((byte)0, chores[0].PriorityRank);
        Assert.Equal(id1, chores[1].ChoreId);
        Assert.Equal((byte)1, chores[1].PriorityRank);
        Assert.Equal(id2, chores[2].ChoreId);
        Assert.Equal((byte)2, chores[2].PriorityRank);

        // Block chore 1, unassign chore 2, complete chore 3
        Assert.True(board.SetChoreStatus(id1, ChoreStatus.Blocked, 0.35f, tick: 30));
        Assert.True(board.UnassignCompanion(id2));
        Assert.True(board.SetChoreStatus(id3, ChoreStatus.Done, 1.0f, tick: 40));

        var telemetry = board.GetTelemetry();
        Assert.Equal((ushort)1, telemetry.IdleChoreCount);
        Assert.Equal((ushort)0, telemetry.WorkingChoreCount);
        Assert.Equal((ushort)1, telemetry.BlockedChoreCount);
        Assert.Equal((ushort)1, telemetry.DoneChoreCount);

        // Done chore removes its target from ColonyDesignationRegistry and increments companion 2 CompletedCount
        Assert.Equal(2, registry.ActiveDesignationCount);
        Span<CompanionChoreSlotState> slots = stackalloc CompanionChoreSlotState[ChoreBarnCouncilBoard.CompanionCount];
        board.CopyCompanionSlots(slots);
        Assert.Equal(1u, slots[2].CompletedCount);
        Assert.Equal(ChoreStatus.Idle, slots[2].Status);
    }

    [Fact]
    public void TownHallCouncil_SummonAndStep_SeatsAllSevenCompanions()
    {
        var board = new ChoreBarnCouncilBoard();
        Assert.Equal(CouncilPhase.Dormant, board.Phase);
        Assert.Equal(0, board.SeatedCount);

        Assert.True(board.SummonCouncil(tick: 100));
        Assert.Equal(CouncilPhase.Summoning, board.Phase);

        // Step until all 7 companions are seated deterministically
        for (ulong t = 101; t <= 101 + ChoreBarnCouncilBoard.SeatIntervalTicks * 8; t++)
        {
            board.StepMicroTick(t);
        }

        Assert.Equal(ChoreBarnCouncilBoard.CompanionCount, board.SeatedCount);
        Assert.Equal(CouncilPhase.SeatedInSession, board.Phase);

        Span<CompanionChoreSlotState> slots = stackalloc CompanionChoreSlotState[ChoreBarnCouncilBoard.CompanionCount];
        board.CopyCompanionSlots(slots);
        for (int i = 0; i < ChoreBarnCouncilBoard.CompanionCount; i++)
        {
            Assert.Equal((byte)1, slots[i].SeatedAtCouncil);
            Assert.Equal((byte)1, slots[i].BriefingReady);
        }

        board.AdjournCouncil(tick: 500);
        Assert.Equal(CouncilPhase.Adjourned, board.Phase);
        Assert.Equal(0, board.SeatedCount);
    }

    [Fact]
    public void TownHallCouncil_QueuedDecisions_NeverAutoExecuteWithoutExplicitCommanderSignOff()
    {
        var logistics = new ColonistLogisticsEngine(colonistCount: 7, stockpileCapacity: 64);
        var board = new ChoreBarnCouncilBoard(logisticsEngine: logistics);

        Assert.True(board.SummonCouncil(tick: 1));
        Assert.Equal(7, board.SeatAllReadyCompanions(tick: 1));

        Assert.True(board.QueueDecision(CouncilDecisionKind.ApproveMassExcavation, proposerCompanionSlot: 1, isDestructiveOrExternal: true, 12, 4, -8, tick: 2, out uint dApprove));
        Assert.True(board.QueueDecision(CouncilDecisionKind.AuthorizeForgeOverdrive, proposerCompanionSlot: 4, isDestructiveOrExternal: true, -4, 6, 10, tick: 2, out uint dReject));

        // Simulate 1,200 ticks (20 seconds at 60Hz) with no Commander action
        for (ulong t = 3; t <= 1203; t++)
        {
            board.StepMicroTick(t);
        }

        // Invariant: Zero auto-execution! Both destructive/external decisions MUST still be Pending with ExecutedFlag == 0.
        Assert.True(board.TryGetDecision(dApprove, out var pending1));
        Assert.True(board.TryGetDecision(dReject, out var pending2));
        Assert.Equal(CouncilDecisionResolution.Pending, pending1.Resolution);
        Assert.Equal((byte)0, pending1.ExecutedFlag);
        Assert.Equal(CouncilDecisionResolution.Pending, pending2.Resolution);
        Assert.Equal((byte)0, pending2.ExecutedFlag);

        // Explicit Commander sign-off: approve one, reject the other
        Assert.True(board.ApproveDecision(dApprove, tick: 1204));
        Assert.False(board.ApproveDecision(dApprove, tick: 1205)); // cannot double-approve
        Assert.True(board.RejectDecision(dReject, tick: 1206));
        Assert.False(board.ApproveDecision(dReject, tick: 1207)); // cannot approve after rejection

        Assert.True(board.TryGetDecision(dApprove, out var approved));
        Assert.True(board.TryGetDecision(dReject, out var rejected));
        Assert.Equal(CouncilDecisionResolution.Approved, approved.Resolution);
        Assert.Equal((byte)1, approved.ExecutedFlag);
        Assert.Equal(CouncilDecisionResolution.Rejected, rejected.Resolution);
        Assert.Equal((byte)0, rejected.ExecutedFlag);

        var telemetry = board.GetTelemetry();
        Assert.Equal((ushort)0, telemetry.PendingDecisionCount);
        Assert.Equal((ushort)1, telemetry.ApprovedExecutedCount);
        Assert.Equal((ushort)1, telemetry.RejectedCount);
    }

    [Fact]
    public void ChoreBarnCouncilBoard_SteadyStateTickAndQueries_ZeroHeapAllocation()
    {
        var registry = new ColonyDesignationRegistry();
        var logistics = new ColonistLogisticsEngine(colonistCount: 7, stockpileCapacity: 64);
        var board = new ChoreBarnCouncilBoard(registry, logistics);

        for (int i = 0; i < 7; i++)
        {
            var order = ArchitectDesignationOrder.CreateMineVoxel(i * 2, 10, -i);
            board.EnqueueChore(in order, ChoreBarnCouncilBoard.CategoryFromJobKind(order.JobKind), out _, (byte)i, tick: 1);
        }
        board.SummonCouncil(tick: 1);
        board.QueueDecision(CouncilDecisionKind.ReallocateFoodRations, 2, false, 0, 10, 0, tick: 1, out _);

        Span<ChoreBarnItem> choreScratch = stackalloc ChoreBarnItem[ChoreBarnCouncilBoard.MaxChores];
        Span<CompanionChoreSlotState> slotScratch = stackalloc CompanionChoreSlotState[ChoreBarnCouncilBoard.CompanionCount];
        Span<CouncilDecisionEntry> decisionScratch = stackalloc CouncilDecisionEntry[ChoreBarnCouncilBoard.MaxCouncilDecisions];

        // Warm up JIT
        for (ulong t = 2; t < 60; t++)
        {
            logistics.StepMicroTick(t);
            board.StepMicroTick(t);
            board.PrioritizeChore(1, 1);
            board.PrioritizeChore(1, -1);
            board.CopyChores(choreScratch);
            board.CopyCompanionSlots(slotScratch);
            board.CopyDecisions(decisionScratch);
            _ = board.GetTelemetry();
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 60; t < 1060; t++)
        {
            logistics.StepMicroTick(t);
            board.StepMicroTick(t);
            board.PrioritizeChore(1, 1);
            board.PrioritizeChore(1, -1);
            board.SetChoreStatus(2, ChoreStatus.Working, (t % 100) / 100.0f, t);
            board.CopyChores(choreScratch);
            board.CopyCompanionSlots(slotScratch);
            board.CopyDecisions(decisionScratch);
            _ = board.GetTelemetry();
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
