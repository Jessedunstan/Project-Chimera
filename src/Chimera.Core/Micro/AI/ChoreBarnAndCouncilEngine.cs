using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Logistics;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Execution status of a Chore Barn designation item or companion slot.
/// </summary>
public enum ChoreStatus : byte
{
    Idle = 0,
    Working = 1,
    Blocked = 2,
    Done = 3
}

/// <summary>
/// Canonical Chore Barn task category assigned to the 7 pledged companions.
/// </summary>
public enum ChoreCategory : byte
{
    MineVoxel = 0,
    ClearSilt = 1,
    FellFlora = 2,
    SmoothRock = 3,
    ConstructStructure = 4,
    HarvestCrop = 5,
    HaulToStockpile = 6,
    PatrolPerimeter = 7,
    ReforgeAnvil = 8,
    RecordChronicle = 9
}

/// <summary>
/// State machine phase for the Town Hall Council Summon.
/// </summary>
public enum CouncilPhase : byte
{
    Dormant = 0,
    Summoning = 1,
    SeatedInSession = 2,
    Adjourned = 3
}

/// <summary>
/// Types of colony-level council proposals requiring explicit Commander sign-off.
/// </summary>
public enum CouncilDecisionKind : byte
{
    ApproveMassExcavation = 0,
    ReallocateFoodRations = 1,
    AuthorizeForgeOverdrive = 2,
    QuarantineCavernBreach = 3,
    ExpediteBlueprintBuild = 4
}

/// <summary>
/// Resolution status for a Town Hall Council decision proposal.
/// Destructive or external proposals MUST remain Pending until explicit Commander approval.
/// </summary>
public enum CouncilDecisionResolution : byte
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

/// <summary>
/// Unmanaged blittable record for a queued Chore Barn designation entry.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ChoreBarnItem
{
    public uint ChoreId;
    public ArchitectDesignationOrder Order;
    public ChoreCategory Category;
    public ChoreStatus Status;
    public byte AssignedCompanionSlot; // 0..6, or ChoreBarnCouncilBoard.UnassignedSlot (0xFF)
    public byte PriorityRank;          // 0 = highest priority
    public float Progress01;
    public ulong AssignedTick;
    public ulong CompletedTick;
}

/// <summary>
/// Unmanaged blittable record tracking each of the 7 pledged companions on the Chore Barn &amp; Town Hall board.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CompanionChoreSlotState
{
    public byte CompanionSlot;
    public ChoreStatus Status;
    public ChoreCategory ActiveCategory;
    public byte SeatedAtCouncil;       // 1 when seated in Town Hall
    public byte BriefingReady;         // 1 when status briefing is prepared
    public byte Pad0;
    public byte Pad1;
    public byte Pad2;
    public float Morale01;
    public float Fatigue01;
    public uint ActiveChoreId;
    public uint CompletedCount;
}

/// <summary>
/// Unmanaged blittable record for a queued Town Hall Council decision proposal.
/// Never auto-executes: <see cref="ExecutedFlag"/> becomes 1 ONLY via explicit <see cref="ChoreBarnCouncilBoard.ApproveDecision"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CouncilDecisionEntry
{
    public uint DecisionId;
    public CouncilDecisionKind Kind;
    public CouncilDecisionResolution Resolution;
    public byte ProposerCompanionSlot;
    public byte IsDestructiveOrExternal;
    public byte ExecutedFlag;
    public byte Pad0;
    public byte Pad1;
    public byte Pad2;
    public int TargetX;
    public int TargetY;
    public int TargetZ;
    public ulong QueuedTick;
    public ulong ResolvedTick;
}

/// <summary>
/// Unmanaged telemetry summary for the Chore Barn &amp; Town Hall Council board.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ChoreBarnBoardTelemetry
{
    public CouncilPhase Phase;
    public byte SeatedCount;
    public ushort ActiveChoreCount;
    public ushort IdleChoreCount;
    public ushort WorkingChoreCount;
    public ushort BlockedChoreCount;
    public ushort DoneChoreCount;
    public ushort PendingDecisionCount;
    public ushort ApprovedExecutedCount;
    public ushort RejectedCount;
}

/// <summary>
/// Pure C# Core simulation board for the Chore Barn Designation Board and Town Hall Council Summon.
/// Coordinates fixed-capacity designation queuing, priority reordering, companion assignment across the
/// 7 pledged companions, Town Hall seating state machine, and explicit Commander sign-off decision gating.
/// Zero Godot references; zero steady-state heap allocations.
/// </summary>
public sealed class ChoreBarnCouncilBoard
{
    public const int CompanionCount = 7;
    public const int MaxChores = 64;
    public const int MaxCouncilDecisions = 16;
    public const byte UnassignedSlot = 0xFF;
    public const ulong SeatIntervalTicks = 15;

    private readonly ChoreBarnItem[] _chores = new ChoreBarnItem[MaxChores];
    private readonly CompanionChoreSlotState[] _companions = new CompanionChoreSlotState[CompanionCount];
    private readonly CouncilDecisionEntry[] _decisions = new CouncilDecisionEntry[MaxCouncilDecisions];

    private readonly ColonyDesignationRegistry? _designationRegistry;
    private readonly ColonistLogisticsEngine? _logisticsEngine;

    private int _choreCount;
    private int _decisionCount;
    private uint _nextChoreId = 1;
    private uint _nextDecisionId = 1;
    private ulong _lastSeatAdvanceTick;

    public CouncilPhase Phase { get; private set; } = CouncilPhase.Dormant;
    public int SeatedCount { get; private set; }
    public ulong SessionStartTick { get; private set; }
    public int ActiveChoreCount => _choreCount;
    public int DecisionCount => _decisionCount;

    public ChoreBarnCouncilBoard(
        ColonyDesignationRegistry? designationRegistry = null,
        ColonistLogisticsEngine? logisticsEngine = null)
    {
        _designationRegistry = designationRegistry;
        _logisticsEngine = logisticsEngine;
        ResetCompanions();
    }

    private void ResetCompanions()
    {
        for (int i = 0; i < CompanionCount; i++)
        {
            _companions[i] = new CompanionChoreSlotState
            {
                CompanionSlot = (byte)i,
                Status = ChoreStatus.Idle,
                ActiveCategory = DefaultCategoryForSlot(i),
                SeatedAtCouncil = 0,
                BriefingReady = 0,
                Morale01 = 0.78f,
                Fatigue01 = 0.12f,
                ActiveChoreId = 0,
                CompletedCount = 0
            };
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ChoreCategory DefaultCategoryForSlot(int slot) => slot switch
    {
        0 => ChoreCategory.ConstructStructure,
        1 => ChoreCategory.MineVoxel,
        2 => ChoreCategory.HaulToStockpile,
        3 => ChoreCategory.HarvestCrop,
        4 => ChoreCategory.ReforgeAnvil,
        5 => ChoreCategory.PatrolPerimeter,
        _ => ChoreCategory.RecordChronicle
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ChoreCategory CategoryFromJobKind(PawnJobKind kind) => kind switch
    {
        PawnJobKind.MineVoxel => ChoreCategory.MineVoxel,
        PawnJobKind.ClearSilt => ChoreCategory.ClearSilt,
        PawnJobKind.FellFlora => ChoreCategory.FellFlora,
        PawnJobKind.SmoothRock => ChoreCategory.SmoothRock,
        PawnJobKind.ConstructStructure => ChoreCategory.ConstructStructure,
        PawnJobKind.HarvestCrop => ChoreCategory.HarvestCrop,
        PawnJobKind.HaulToStockpile => ChoreCategory.HaulToStockpile,
        _ => ChoreCategory.PatrolPerimeter
    };

    /// <summary>
    /// Enqueues a colony designation onto the Chore Barn board. Optionally assigns it immediately
    /// to a companion slot (<c>0..6</c>) or leaves it <see cref="UnassignedSlot"/>.
    /// </summary>
    public bool EnqueueChore(
        in ArchitectDesignationOrder order,
        ChoreCategory category,
        out uint choreId,
        byte preferredCompanionSlot = UnassignedSlot,
        ulong tick = 0)
    {
        if (_choreCount >= MaxChores)
        {
            choreId = 0;
            return false;
        }

        choreId = _nextChoreId++;
        int idx = _choreCount++;
        _chores[idx] = new ChoreBarnItem
        {
            ChoreId = choreId,
            Order = order,
            Category = category,
            Status = ChoreStatus.Idle,
            AssignedCompanionSlot = UnassignedSlot,
            PriorityRank = (byte)idx,
            Progress01 = 0.0f,
            AssignedTick = 0,
            CompletedTick = 0
        };

        _designationRegistry?.AddDesignation(in order);

        if (preferredCompanionSlot < CompanionCount)
        {
            AssignCompanion(choreId, preferredCompanionSlot, tick);
        }

        return true;
    }

    /// <summary>
    /// Assigns a queued chore to one of the 7 pledged companions (<c>0..6</c>).
    /// </summary>
    public bool AssignCompanion(uint choreId, byte companionSlot, ulong tick = 0)
    {
        if (companionSlot >= CompanionCount) return false;
        int idx = FindChoreIndex(choreId);
        if (idx < 0) return false;

        ref var chore = ref _chores[idx];
        if (chore.Status == ChoreStatus.Done) return false;

        byte priorSlot = chore.AssignedCompanionSlot;
        if (priorSlot < CompanionCount && priorSlot != companionSlot && _companions[priorSlot].ActiveChoreId == choreId)
        {
            _companions[priorSlot].ActiveChoreId = 0;
            _companions[priorSlot].Status = ChoreStatus.Idle;
        }

        chore.AssignedCompanionSlot = companionSlot;
        chore.AssignedTick = tick;
        if (chore.Status == ChoreStatus.Idle)
        {
            chore.Status = ChoreStatus.Working;
        }

        ref var comp = ref _companions[companionSlot];
        comp.ActiveChoreId = choreId;
        comp.ActiveCategory = chore.Category;
        comp.Status = chore.Status;

        _designationRegistry?.TrySetOrderState(
            in chore.Order,
            chore.Status == ChoreStatus.Working ? DesignationState.InProgress : DesignationState.Claimed,
            (byte)(companionSlot + 1),
            (ushort)(tick & 0xFFFF));

        return true;
    }

    /// <summary>
    /// Unassigns a chore from its companion and returns it to Idle.
    /// </summary>
    public bool UnassignCompanion(uint choreId)
    {
        int idx = FindChoreIndex(choreId);
        if (idx < 0) return false;

        ref var chore = ref _chores[idx];
        if (chore.Status == ChoreStatus.Done) return false;

        byte priorSlot = chore.AssignedCompanionSlot;
        chore.AssignedCompanionSlot = UnassignedSlot;
        if (chore.Status != ChoreStatus.Blocked)
        {
            chore.Status = ChoreStatus.Idle;
        }

        if (priorSlot < CompanionCount && _companions[priorSlot].ActiveChoreId == choreId)
        {
            _companions[priorSlot].ActiveChoreId = 0;
            _companions[priorSlot].Status = ChoreStatus.Idle;
        }

        _designationRegistry?.ReleaseClaim(in chore.Order);
        return true;
    }

    /// <summary>
    /// Updates chore progress and status (Idle / Working / Blocked / Done).
    /// </summary>
    public bool SetChoreStatus(uint choreId, ChoreStatus status, float progress01 = 0.0f, ulong tick = 0)
    {
        int idx = FindChoreIndex(choreId);
        if (idx < 0) return false;

        ref var chore = ref _chores[idx];
        ChoreStatus priorStatus = chore.Status;
        chore.Status = status;
        chore.Progress01 = status == ChoreStatus.Done ? 1.0f : Math.Clamp(progress01, 0.0f, 1.0f);

        if (status == ChoreStatus.Done && priorStatus != ChoreStatus.Done)
        {
            chore.CompletedTick = tick;
        }

        byte slot = chore.AssignedCompanionSlot;
        if (slot < CompanionCount)
        {
            ref var comp = ref _companions[slot];
            if (status == ChoreStatus.Done && priorStatus != ChoreStatus.Done)
            {
                comp.CompletedCount++;
                if (comp.ActiveChoreId == choreId)
                {
                    comp.ActiveChoreId = 0;
                    comp.Status = ChoreStatus.Idle;
                }
            }
            else if (comp.ActiveChoreId == choreId)
            {
                comp.Status = status;
            }
        }

        if (_designationRegistry != null)
        {
            if (status == ChoreStatus.Done)
            {
                _designationRegistry.RemoveDesignation(chore.Order.TargetX, chore.Order.TargetY, chore.Order.TargetZ, out _);
            }
            else
            {
                _designationRegistry.UpdateProgress(in chore.Order, chore.Progress01);
            }
        }

        return true;
    }

    /// <summary>
    /// Shifts a chore up (negative <paramref name="deltaIndex"/>) or down (positive) in the priority queue.
    /// Zero heap allocations.
    /// </summary>
    public bool PrioritizeChore(uint choreId, int deltaIndex)
    {
        int idx = FindChoreIndex(choreId);
        if (idx < 0) return false;
        int target = Math.Clamp(idx + deltaIndex, 0, _choreCount - 1);
        return MoveChoreToIndex(choreId, target);
    }

    /// <summary>
    /// Moves a chore directly to <paramref name="targetIndex"/> in the priority queue.
    /// </summary>
    public bool MoveChoreToIndex(uint choreId, int targetIndex)
    {
        int idx = FindChoreIndex(choreId);
        if (idx < 0) return false;
        targetIndex = Math.Clamp(targetIndex, 0, _choreCount - 1);
        if (idx == targetIndex) return true;

        ChoreBarnItem moved = _chores[idx];
        if (targetIndex < idx)
        {
            for (int i = idx; i > targetIndex; i--)
            {
                _chores[i] = _chores[i - 1];
            }
        }
        else
        {
            for (int i = idx; i < targetIndex; i++)
            {
                _chores[i] = _chores[i + 1];
            }
        }
        _chores[targetIndex] = moved;
        RecomputePriorityRanks();
        return true;
    }

    /// <summary>
    /// Removes completed chores from the active queue in-place without allocating.
    /// </summary>
    public int RemoveCompletedChores()
    {
        int removed = 0;
        int write = 0;
        for (int read = 0; read < _choreCount; read++)
        {
            if (_chores[read].Status == ChoreStatus.Done)
            {
                removed++;
                continue;
            }
            if (write != read)
            {
                _chores[write] = _chores[read];
            }
            write++;
        }
        for (int i = write; i < _choreCount; i++)
        {
            _chores[i] = default;
        }
        _choreCount = write;
        RecomputePriorityRanks();
        return removed;
    }

    /// <summary>
    /// Pulls unassigned entries from the wired <see cref="ColonyDesignationRegistry"/> up to queue capacity.
    /// </summary>
    public int SyncFromDesignationRegistry(ulong tick)
    {
        if (_designationRegistry == null) return 0;

        int added = 0;
        var entries = _designationRegistry.Entries;
        for (int i = 0; i < entries.Length && _choreCount < MaxChores; i++)
        {
            ref readonly var entry = ref entries[i];
            if (!entry.IsActive) continue;
            if (ContainsOrderCoords(in entry.Order)) continue;

            uint id = _nextChoreId++;
            int idx = _choreCount++;
            _chores[idx] = new ChoreBarnItem
            {
                ChoreId = id,
                Order = entry.Order,
                Category = CategoryFromJobKind(entry.Order.JobKind),
                Status = entry.State == DesignationState.InProgress ? ChoreStatus.Working : ChoreStatus.Idle,
                AssignedCompanionSlot = UnassignedSlot,
                PriorityRank = (byte)idx,
                Progress01 = entry.Progress,
                AssignedTick = tick
            };
            added++;
        }

        return added;
    }

    /// <summary>
    /// Initiates the Town Hall Council Summon state machine. Clears prior seating and prepares
    /// for all 7 pledged companions to take their seats. Never auto-approves queued decisions.
    /// </summary>
    public bool SummonCouncil(ulong tick)
    {
        if (Phase == CouncilPhase.Summoning || Phase == CouncilPhase.SeatedInSession)
        {
            return false;
        }

        Phase = CouncilPhase.Summoning;
        SessionStartTick = tick;
        _lastSeatAdvanceTick = tick;
        SeatedCount = 0;

        for (int i = 0; i < CompanionCount; i++)
        {
            _companions[i].SeatedAtCouncil = 0;
            _companions[i].BriefingReady = 0;
        }

        return true;
    }

    /// <summary>
    /// Seats an individual pledged companion (<c>0..6</c>) at the Town Hall council table.
    /// Automatically transitions <see cref="Phase"/> to <see cref="CouncilPhase.SeatedInSession"/>
    /// once all 7 companions are seated.
    /// </summary>
    public bool SeatCompanion(byte companionSlot, ulong tick)
    {
        if (companionSlot >= CompanionCount) return false;
        if (Phase != CouncilPhase.Summoning && Phase != CouncilPhase.SeatedInSession) return false;

        if (_companions[companionSlot].SeatedAtCouncil == 0)
        {
            _companions[companionSlot].SeatedAtCouncil = 1;
            _companions[companionSlot].BriefingReady = 1;
            SeatedCount++;
            _lastSeatAdvanceTick = tick;
        }

        if (SeatedCount >= CompanionCount)
        {
            Phase = CouncilPhase.SeatedInSession;
        }

        return true;
    }

    /// <summary>
    /// Summons (if dormant/adjourned) and seats all 7 pledged companions at once for immediate briefing.
    /// </summary>
    public int SeatAllReadyCompanions(ulong tick)
    {
        if (Phase == CouncilPhase.Dormant || Phase == CouncilPhase.Adjourned)
        {
            SummonCouncil(tick);
        }

        int newlySeated = 0;
        for (byte i = 0; i < CompanionCount; i++)
        {
            if (_companions[i].SeatedAtCouncil == 0 && SeatCompanion(i, tick))
            {
                newlySeated++;
            }
        }
        return newlySeated;
    }

    /// <summary>
    /// Adjourns the active Town Hall session and releases seated companions back to duties.
    /// </summary>
    public void AdjournCouncil(ulong tick)
    {
        Phase = CouncilPhase.Adjourned;
        SeatedCount = 0;
        for (int i = 0; i < CompanionCount; i++)
        {
            _companions[i].SeatedAtCouncil = 0;
        }
    }

    /// <summary>
    /// Queues a council proposal for explicit Commander sign-off.
    /// Always starts <see cref="CouncilDecisionResolution.Pending"/> with <c>ExecutedFlag = 0</c>.
    /// </summary>
    public bool QueueDecision(
        CouncilDecisionKind kind,
        byte proposerCompanionSlot,
        bool isDestructiveOrExternal,
        int targetX,
        int targetY,
        int targetZ,
        ulong tick,
        out uint decisionId)
    {
        if (proposerCompanionSlot >= CompanionCount)
        {
            decisionId = 0;
            return false;
        }

        if (_decisionCount >= MaxCouncilDecisions)
        {
            // Evict oldest resolved (non-pending) entry if capacity is full; never drop pending items.
            if (!TryCompactOldestResolvedDecision())
            {
                decisionId = 0;
                return false;
            }
        }

        decisionId = _nextDecisionId++;
        _decisions[_decisionCount++] = new CouncilDecisionEntry
        {
            DecisionId = decisionId,
            Kind = kind,
            Resolution = CouncilDecisionResolution.Pending,
            ProposerCompanionSlot = proposerCompanionSlot,
            IsDestructiveOrExternal = isDestructiveOrExternal ? (byte)1 : (byte)0,
            ExecutedFlag = 0,
            TargetX = targetX,
            TargetY = targetY,
            TargetZ = targetZ,
            QueuedTick = tick,
            ResolvedTick = 0
        };

        return true;
    }

    /// <summary>
    /// Explicit Commander sign-off: the ONLY path that authorizes and marks a queued decision executed.
    /// </summary>
    public bool ApproveDecision(uint decisionId, ulong tick)
    {
        int idx = FindDecisionIndex(decisionId);
        if (idx < 0) return false;

        ref var decision = ref _decisions[idx];
        if (decision.Resolution != CouncilDecisionResolution.Pending) return false;

        decision.Resolution = CouncilDecisionResolution.Approved;
        decision.ExecutedFlag = 1;
        decision.ResolvedTick = tick;

        ApplyCouncilMoraleBoost(decision.ProposerCompanionSlot, +0.08f);
        return true;
    }

    /// <summary>
    /// Explicit Commander rejection: resolves as <see cref="CouncilDecisionResolution.Rejected"/> with
    /// <see cref="CouncilDecisionEntry.ExecutedFlag"/> guaranteed to remain 0.
    /// </summary>
    public bool RejectDecision(uint decisionId, ulong tick)
    {
        int idx = FindDecisionIndex(decisionId);
        if (idx < 0) return false;

        ref var decision = ref _decisions[idx];
        if (decision.Resolution != CouncilDecisionResolution.Pending) return false;

        decision.Resolution = CouncilDecisionResolution.Rejected;
        decision.ExecutedFlag = 0;
        decision.ResolvedTick = tick;
        return true;
    }

    /// <summary>
    /// Updates companion morale/fatigue externally (e.g. from PledgedCompanionRoster on the worker thread).
    /// Zero allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SyncCompanionSomatic(byte companionSlot, float morale01, float fatigue01)
    {
        if (companionSlot >= CompanionCount) return;
        _companions[companionSlot].Morale01 = Math.Clamp(morale01, 0.0f, 1.0f);
        _companions[companionSlot].Fatigue01 = Math.Clamp(fatigue01, 0.0f, 1.0f);
    }

    /// <summary>
    /// 60Hz deterministic simulation step. Zero steady-state heap allocations.
    /// Advances Town Hall seating when Summoning, syncs logistics morale/fatigue, and ingests
    /// newly added designations from <see cref="ColonyDesignationRegistry"/>.
    /// NEVER auto-approves or auto-executes pending council decisions.
    /// </summary>
    public void StepMicroTick(ulong microTick)
    {
        if (_logisticsEngine != null)
        {
            int lim = Math.Min(CompanionCount, _logisticsEngine.ColonistCount);
            for (int i = 0; i < lim; i++)
            {
                ref readonly var col = ref _logisticsEngine.GetColonist(i);
                float stress = Math.Clamp(col.Somatic.CognitiveStress, 0.0f, 1.0f);
                float fatigue = Math.Clamp(col.Somatic.Fatigue, 0.0f, 1.0f);
                _companions[i].Morale01 = Math.Clamp(1.0f - stress, 0.0f, 1.0f);
                _companions[i].Fatigue01 = fatigue;
            }
        }

        if (Phase == CouncilPhase.Summoning && microTick >= _lastSeatAdvanceTick + SeatIntervalTicks)
        {
            for (byte i = 0; i < CompanionCount; i++)
            {
                if (_companions[i].SeatedAtCouncil == 0)
                {
                    SeatCompanion(i, microTick);
                    break;
                }
            }
        }

        if (_designationRegistry != null && (microTick % 15 == 0))
        {
            SyncFromDesignationRegistry(microTick);
        }
    }

    public int CopyChores(Span<ChoreBarnItem> dest)
    {
        int n = Math.Min(_choreCount, dest.Length);
        _chores.AsSpan(0, n).CopyTo(dest);
        return n;
    }

    public int CopyCompanionSlots(Span<CompanionChoreSlotState> dest)
    {
        int n = Math.Min(CompanionCount, dest.Length);
        _companions.AsSpan(0, n).CopyTo(dest);
        return n;
    }

    public int CopyDecisions(Span<CouncilDecisionEntry> dest)
    {
        int n = Math.Min(_decisionCount, dest.Length);
        _decisions.AsSpan(0, n).CopyTo(dest);
        return n;
    }

    public bool TryGetChore(uint choreId, out ChoreBarnItem item)
    {
        int idx = FindChoreIndex(choreId);
        if (idx < 0)
        {
            item = default;
            return false;
        }
        item = _chores[idx];
        return true;
    }

    public bool TryGetDecision(uint decisionId, out CouncilDecisionEntry decision)
    {
        int idx = FindDecisionIndex(decisionId);
        if (idx < 0)
        {
            decision = default;
            return false;
        }
        decision = _decisions[idx];
        return true;
    }

    public ChoreBarnBoardTelemetry GetTelemetry()
    {
        ushort idle = 0, working = 0, blocked = 0, done = 0;
        for (int i = 0; i < _choreCount; i++)
        {
            switch (_chores[i].Status)
            {
                case ChoreStatus.Idle: idle++; break;
                case ChoreStatus.Working: working++; break;
                case ChoreStatus.Blocked: blocked++; break;
                case ChoreStatus.Done: done++; break;
            }
        }

        ushort pending = 0, approved = 0, rejected = 0;
        for (int i = 0; i < _decisionCount; i++)
        {
            switch (_decisions[i].Resolution)
            {
                case CouncilDecisionResolution.Pending: pending++; break;
                case CouncilDecisionResolution.Approved:
                    if (_decisions[i].ExecutedFlag != 0) approved++;
                    break;
                case CouncilDecisionResolution.Rejected: rejected++; break;
            }
        }

        return new ChoreBarnBoardTelemetry
        {
            Phase = Phase,
            SeatedCount = (byte)SeatedCount,
            ActiveChoreCount = (ushort)_choreCount,
            IdleChoreCount = idle,
            WorkingChoreCount = working,
            BlockedChoreCount = blocked,
            DoneChoreCount = done,
            PendingDecisionCount = pending,
            ApprovedExecutedCount = approved,
            RejectedCount = rejected
        };
    }

    private void ApplyCouncilMoraleBoost(byte companionSlot, float deltaMorale)
    {
        if (companionSlot < CompanionCount)
        {
            _companions[companionSlot].Morale01 = Math.Clamp(_companions[companionSlot].Morale01 + deltaMorale, 0.0f, 1.0f);
        }

        if (_logisticsEngine != null && companionSlot < _logisticsEngine.ColonistCount)
        {
            ref var col = ref _logisticsEngine.GetColonist(companionSlot);
            col.Somatic.CognitiveStress = Math.Clamp(col.Somatic.CognitiveStress - deltaMorale, 0.0f, 1.0f);
            col.Somatic.MoraleMomentum = Math.Clamp(col.Somatic.MoraleMomentum + deltaMorale, -1.0f, 1.0f);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindChoreIndex(uint choreId)
    {
        for (int i = 0; i < _choreCount; i++)
        {
            if (_chores[i].ChoreId == choreId) return i;
        }
        return -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FindDecisionIndex(uint decisionId)
    {
        for (int i = 0; i < _decisionCount; i++)
        {
            if (_decisions[i].DecisionId == decisionId) return i;
        }
        return -1;
    }

    private bool ContainsOrderCoords(in ArchitectDesignationOrder order)
    {
        for (int i = 0; i < _choreCount; i++)
        {
            ref readonly var existing = ref _chores[i].Order;
            if (existing.TargetX == order.TargetX &&
                existing.TargetY == order.TargetY &&
                existing.TargetZ == order.TargetZ)
            {
                return true;
            }
        }
        return false;
    }

    private void RecomputePriorityRanks()
    {
        for (int i = 0; i < _choreCount; i++)
        {
            _chores[i].PriorityRank = (byte)i;
        }
    }

    private bool TryCompactOldestResolvedDecision()
    {
        for (int i = 0; i < _decisionCount; i++)
        {
            if (_decisions[i].Resolution != CouncilDecisionResolution.Pending)
            {
                for (int j = i; j < _decisionCount - 1; j++)
                {
                    _decisions[j] = _decisions[j + 1];
                }
                _decisions[_decisionCount - 1] = default;
                _decisionCount--;
                return true;
            }
        }
        return false;
    }
}
