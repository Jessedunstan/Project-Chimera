using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Logistics;

/// <summary>
/// Execution recurrence mode for conditional workshop work orders (Dwarf Fortress / RimWorld).
/// </summary>
public enum WorkOrderMode : byte
{
    DoUntilX = 0,
    DoXTimes = 1,
    DoForever = 2
}

/// <summary>
/// RimWorld-style colonist labor categories for priority matrix scheduling.
/// </summary>
public enum WorkJobCategory : byte
{
    Hauling = 0,
    Mining = 1,
    Construction = 2,
    Crafting = 3,
    Smithing = 4,
    Cooking = 5,
    Brewing = 6,
    Farming = 7,
    Medical = 8,
    Research = 9
}

/// <summary>
/// Hourly colonist timetable directive across the 24-hour RimWorld schedule cycle.
/// </summary>
public enum ScheduleActivityKind : byte
{
    Anything = 0,
    Work = 1,
    Sleep = 2,
    Joy = 3
}

/// <summary>
/// Stockpile container archetype for nested multi-material / multi-item storage.
/// </summary>
public enum ContainerBinKind : byte
{
    Bin = 0,
    Barrel = 1,
    Crate = 2,
    Pot = 3
}

/// <summary>
/// Unmanaged conditional production rule: "Make TargetArchetype if currentStockpileCount &lt; TargetCount"
/// with material filter, minimum normalized quality filter, and DoUntilX / DoXTimes / DoForever modes.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WorkOrderRule
{
    public uint OrderId;
    public SimItemArchetypeId TargetArchetype;
    public MaterialId MaterialFilter;
    public float MinQuality01;
    public WorkOrderMode Mode;
    public WorkJobCategory JobCategory;
    public byte Enabled;
    public byte Suspended;
    public byte Priority;
    public byte IsQueuedForCraft;
    public ushort Padding0;
    public int TargetCount;
    public int RemainingCount;
    public int CompletedCount;
    public int CurrentStockpileCount;
    public int AssignedColonistIndex;

    public readonly bool IsEnabled => Enabled != 0;
    public readonly bool IsSuspended => Suspended != 0;

    public static float QualityToNormalized01(SimItemQuality quality) => quality switch
    {
        SimItemQuality.Crude => 0.0f,
        SimItemQuality.Standard => 0.25f,
        SimItemQuality.Fine => 0.50f,
        SimItemQuality.Masterwork => 0.75f,
        SimItemQuality.Artifact => 1.00f,
        _ => 0.0f
    };

    public static WorkOrderRule CreateDoUntilX(
        uint orderId,
        SimItemArchetypeId archetype,
        int targetCount,
        MaterialId materialFilter = MaterialId.None,
        float minQuality01 = 0.0f,
        WorkJobCategory jobCategory = WorkJobCategory.Crafting,
        byte priority = 1) => new()
    {
        OrderId = orderId,
        TargetArchetype = archetype,
        MaterialFilter = materialFilter,
        MinQuality01 = Math.Clamp(minQuality01, 0.0f, 1.0f),
        Mode = WorkOrderMode.DoUntilX,
        JobCategory = jobCategory,
        Enabled = 1,
        Suspended = 0,
        Priority = priority,
        IsQueuedForCraft = 0,
        TargetCount = Math.Max(0, targetCount),
        RemainingCount = 0,
        CompletedCount = 0,
        CurrentStockpileCount = 0,
        AssignedColonistIndex = -1
    };

    public static WorkOrderRule CreateDoXTimes(
        uint orderId,
        SimItemArchetypeId archetype,
        int repeatCount,
        MaterialId materialFilter = MaterialId.None,
        float minQuality01 = 0.0f,
        WorkJobCategory jobCategory = WorkJobCategory.Crafting,
        byte priority = 1)
    {
        int clamped = Math.Max(0, repeatCount);
        return new()
        {
            OrderId = orderId,
            TargetArchetype = archetype,
            MaterialFilter = materialFilter,
            MinQuality01 = Math.Clamp(minQuality01, 0.0f, 1.0f),
            Mode = WorkOrderMode.DoXTimes,
            JobCategory = jobCategory,
            Enabled = clamped > 0 ? (byte)1 : (byte)0,
            Suspended = 0,
            Priority = priority,
            IsQueuedForCraft = 0,
            TargetCount = clamped,
            RemainingCount = clamped,
            CompletedCount = 0,
            CurrentStockpileCount = 0,
            AssignedColonistIndex = -1
        };
    }

    public static WorkOrderRule CreateDoForever(
        uint orderId,
        SimItemArchetypeId archetype,
        MaterialId materialFilter = MaterialId.None,
        float minQuality01 = 0.0f,
        WorkJobCategory jobCategory = WorkJobCategory.Crafting,
        byte priority = 2) => new()
    {
        OrderId = orderId,
        TargetArchetype = archetype,
        MaterialFilter = materialFilter,
        MinQuality01 = Math.Clamp(minQuality01, 0.0f, 1.0f),
        Mode = WorkOrderMode.DoForever,
        JobCategory = jobCategory,
        Enabled = 1,
        Suspended = 0,
        Priority = priority,
        IsQueuedForCraft = 0,
        TargetCount = 0,
        RemainingCount = 0,
        CompletedCount = 0,
        CurrentStockpileCount = 0,
        AssignedColonistIndex = -1
    };
}

/// <summary>
/// Zero-allocation output record produced by <see cref="ConditionalWorkOrderEngine.StepEvaluateOrders"/>
/// for each active production order requiring colonist execution.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WorkOrderEvaluationResult
{
    public uint OrderId;
    public SimItemArchetypeId TargetArchetype;
    public MaterialId MaterialFilter;
    public float MinQuality01;
    public WorkOrderMode Mode;
    public WorkJobCategory JobCategory;
    public byte ColonistPriority;
    public byte Padding;
    public int AssignedColonistIndex;
    public int DeficitCount;
    public int CurrentStockpileCount;
}

/// <summary>
/// Unmanaged fixed-capacity nested container (Bin, Barrel, Crate, Pot) stored inside colony stockpiles.
/// Holds up to <see cref="MaxNestedSlots"/> heterogeneous archetype/material/quality item stacks with 0B GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public unsafe struct NestedContainerBin
{
    public const int MaxNestedSlots = 16;

    public uint BinId;
    public ContainerBinKind Kind;
    public byte ActiveSlotCount;
    public byte ReservedByColonistId;
    public byte Padding;
    public int VoxelX;
    public int VoxelY;
    public int VoxelZ;
    public MaterialId ContainerMaterial;
    public ushort Padding2;
    public int MaxTotalUnits;
    public int TotalUnitsCached;

    private fixed ushort _slotArchetypes[MaxNestedSlots];
    private fixed ushort _slotMaterials[MaxNestedSlots];
    private fixed int _slotCounts[MaxNestedSlots];
    private fixed float _slotQualities01[MaxNestedSlots];

    public static NestedContainerBin Create(
        uint binId,
        ContainerBinKind kind = ContainerBinKind.Bin,
        MaterialId containerMaterial = MaterialId.WoodOak,
        int maxTotalUnits = 64,
        int voxelX = 0,
        int voxelY = 0,
        int voxelZ = 0) => new()
    {
        BinId = binId,
        Kind = kind,
        ActiveSlotCount = 0,
        ReservedByColonistId = byte.MaxValue,
        VoxelX = voxelX,
        VoxelY = voxelY,
        VoxelZ = voxelZ,
        ContainerMaterial = containerMaterial,
        MaxTotalUnits = Math.Max(1, maxTotalUnits),
        TotalUnitsCached = 0
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int GetTotalUnits() => TotalUnitsCached;

    public bool TryDeposit(
        SimItemArchetypeId archetype,
        MaterialId material,
        int count,
        float quality01 = 0.25f)
    {
        if (archetype == SimItemArchetypeId.None || count <= 0) return false;
        if (TotalUnitsCached + count > MaxTotalUnits) return false;

        float q = Math.Clamp(quality01, 0.0f, 1.0f);
        ushort archCode = (ushort)archetype;
        ushort matCode = (ushort)material;

        // Merge with an existing matching slot when quality matches closely
        for (int i = 0; i < ActiveSlotCount; i++)
        {
            if (_slotArchetypes[i] == archCode &&
                _slotMaterials[i] == matCode &&
                MathF.Abs(_slotQualities01[i] - q) < 0.001f)
            {
                _slotCounts[i] += count;
                TotalUnitsCached += count;
                return true;
            }
        }

        if (ActiveSlotCount >= MaxNestedSlots) return false;

        int slot = ActiveSlotCount++;
        _slotArchetypes[slot] = archCode;
        _slotMaterials[slot] = matCode;
        _slotCounts[slot] = count;
        _slotQualities01[slot] = q;
        TotalUnitsCached += count;
        return true;
    }

    public bool TryWithdraw(
        SimItemArchetypeId archetype,
        MaterialId materialFilter,
        float minQuality01,
        int requestedCount,
        out int withdrawnCount)
    {
        withdrawnCount = 0;
        if (requestedCount <= 0 || ActiveSlotCount == 0) return false;

        float minQ = Math.Clamp(minQuality01, 0.0f, 1.0f) - 0.0001f;
        int remaining = requestedCount;

        for (int i = 0; i < ActiveSlotCount && remaining > 0; i++)
        {
            if (archetype != SimItemArchetypeId.None && _slotArchetypes[i] != (ushort)archetype)
                continue;
            if (materialFilter != MaterialId.None && _slotMaterials[i] != (ushort)materialFilter)
                continue;
            if (_slotQualities01[i] < minQ)
                continue;

            int take = Math.Min(remaining, _slotCounts[i]);
            if (take <= 0) continue;

            _slotCounts[i] -= take;
            TotalUnitsCached = Math.Max(0, TotalUnitsCached - take);
            withdrawnCount += take;
            remaining -= take;

            if (_slotCounts[i] == 0)
            {
                CompactSlot(i);
                i--;
            }
        }

        return withdrawnCount > 0;
    }

    public readonly int CountMatching(
        SimItemArchetypeId archetype,
        MaterialId materialFilter,
        float minQuality01)
    {
        if (ActiveSlotCount == 0) return 0;

        float minQ = Math.Clamp(minQuality01, 0.0f, 1.0f) - 0.0001f;
        int total = 0;

        for (int i = 0; i < ActiveSlotCount; i++)
        {
            if (archetype != SimItemArchetypeId.None && _slotArchetypes[i] != (ushort)archetype)
                continue;
            if (materialFilter != MaterialId.None && _slotMaterials[i] != (ushort)materialFilter)
                continue;
            if (_slotQualities01[i] < minQ)
                continue;

            total += _slotCounts[i];
        }

        return total;
    }

    public readonly bool TryGetSlot(
        int slotIndex,
        out SimItemArchetypeId archetype,
        out MaterialId material,
        out int count,
        out float quality01)
    {
        if ((uint)slotIndex >= ActiveSlotCount)
        {
            archetype = SimItemArchetypeId.None;
            material = MaterialId.None;
            count = 0;
            quality01 = 0.0f;
            return false;
        }

        archetype = (SimItemArchetypeId)_slotArchetypes[slotIndex];
        material = (MaterialId)_slotMaterials[slotIndex];
        count = _slotCounts[slotIndex];
        quality01 = _slotQualities01[slotIndex];
        return true;
    }

    public void Clear()
    {
        for (int i = 0; i < MaxNestedSlots; i++)
        {
            _slotArchetypes[i] = 0;
            _slotMaterials[i] = 0;
            _slotCounts[i] = 0;
            _slotQualities01[i] = 0.0f;
        }
        ActiveSlotCount = 0;
        TotalUnitsCached = 0;
    }

    private void CompactSlot(int index)
    {
        int last = ActiveSlotCount - 1;
        if (index < last)
        {
            _slotArchetypes[index] = _slotArchetypes[last];
            _slotMaterials[index] = _slotMaterials[last];
            _slotCounts[index] = _slotCounts[last];
            _slotQualities01[index] = _slotQualities01[last];
        }
        _slotArchetypes[last] = 0;
        _slotMaterials[last] = 0;
        _slotCounts[last] = 0;
        _slotQualities01[last] = 0.0f;
        ActiveSlotCount = (byte)last;
    }
}

/// <summary>
/// Pre-allocated RimWorld 1–4 work priority matrix across <see cref="WorkJobCategory"/>
/// paired with a 24-hour (<see cref="ScheduleActivityKind"/>) timetable per colonist.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class ColonistWorkScheduleMatrix
{
    public const int JobCategoryCount = 10;
    public const int HoursPerDay = 24;
    public const byte PriorityDisabled = 0;
    public const byte PriorityHighest = 1;
    public const byte PriorityLowest = 4;

    private readonly int _maxColonists;
    private readonly byte[] _priorities; // [_maxColonists * JobCategoryCount], 0 = disabled, 1..4 = RimWorld priority
    private readonly byte[] _schedule;   // [_maxColonists * HoursPerDay], ScheduleActivityKind

    public int MaxColonists => _maxColonists;

    public ColonistWorkScheduleMatrix(int maxColonists = 256)
    {
        _maxColonists = Math.Max(1, maxColonists);
        _priorities = new byte[_maxColonists * JobCategoryCount];
        _schedule = new byte[_maxColonists * HoursPerDay];

        ResetDefaults();
    }

    public void ResetDefaults()
    {
        for (int c = 0; c < _maxColonists; c++)
        {
            int pBase = c * JobCategoryCount;
            for (int k = 0; k < JobCategoryCount; k++)
            {
                // Default priority 3, with primary specializations at 1 or 2 deterministically by colonist role
                _priorities[pBase + k] = (byte)((k == (c % JobCategoryCount)) ? 1 : 3);
            }
            _priorities[pBase + (int)WorkJobCategory.Hauling] = 2;

            // Default RimWorld-style 24h cycle: 0..5 Sleep, 6..7 Joy, 8..16 Work, 17..19 Joy, 20..21 Anything, 22..23 Sleep
            int sBase = c * HoursPerDay;
            for (int h = 0; h < HoursPerDay; h++)
            {
                ScheduleActivityKind act = h switch
                {
                    >= 0 and <= 5 => ScheduleActivityKind.Sleep,
                    >= 6 and <= 7 => ScheduleActivityKind.Joy,
                    >= 8 and <= 16 => ScheduleActivityKind.Work,
                    >= 17 and <= 19 => ScheduleActivityKind.Joy,
                    >= 20 and <= 21 => ScheduleActivityKind.Anything,
                    _ => ScheduleActivityKind.Sleep
                };
                _schedule[sBase + h] = (byte)act;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetPriority(int colonistIndex, WorkJobCategory category, byte priority0To4)
    {
        if ((uint)colonistIndex >= (uint)_maxColonists) return;
        int cat = (int)category;
        if ((uint)cat >= JobCategoryCount) return;
        _priorities[(colonistIndex * JobCategoryCount) + cat] = Math.Clamp(priority0To4, PriorityDisabled, PriorityLowest);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte GetPriority(int colonistIndex, WorkJobCategory category)
    {
        if ((uint)colonistIndex >= (uint)_maxColonists) return PriorityDisabled;
        int cat = (int)category;
        if ((uint)cat >= JobCategoryCount) return PriorityDisabled;
        return _priorities[(colonistIndex * JobCategoryCount) + cat];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetScheduleHour(int colonistIndex, int hour0To23, ScheduleActivityKind activity)
    {
        if ((uint)colonistIndex >= (uint)_maxColonists) return;
        int hour = ((hour0To23 % HoursPerDay) + HoursPerDay) % HoursPerDay;
        _schedule[(colonistIndex * HoursPerDay) + hour] = (byte)activity;
    }

    public void SetScheduleRange(int colonistIndex, int startHourInclusive, int endHourExclusive, ScheduleActivityKind activity)
    {
        if ((uint)colonistIndex >= (uint)_maxColonists) return;
        for (int h = startHourInclusive; h < endHourExclusive; h++)
        {
            SetScheduleHour(colonistIndex, h, activity);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ScheduleActivityKind GetScheduleHour(int colonistIndex, int hour0To23)
    {
        if ((uint)colonistIndex >= (uint)_maxColonists) return ScheduleActivityKind.Anything;
        int hour = ((hour0To23 % HoursPerDay) + HoursPerDay) % HoursPerDay;
        return (ScheduleActivityKind)_schedule[(colonistIndex * HoursPerDay) + hour];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsWorkPermittedAtHour(int colonistIndex, int hour0To23)
    {
        ScheduleActivityKind activity = GetScheduleHour(colonistIndex, hour0To23);
        return activity == ScheduleActivityKind.Work || activity == ScheduleActivityKind.Anything;
    }

    /// <summary>
    /// Selects the available colonist with the highest priority (lowest 1..4 value) for <paramref name="category"/>
    /// whose 24-hour timetable allows work at <paramref name="currentHour0To23"/>.
    /// Ties favor <see cref="ScheduleActivityKind.Work"/> over <see cref="ScheduleActivityKind.Anything"/>, then lower index.
    /// </summary>
    public bool SelectBestColonistForJob(
        WorkJobCategory category,
        int currentHour0To23,
        ReadOnlySpan<bool> colonistBusy,
        out int bestColonistIndex,
        out byte bestPriority)
    {
        bestColonistIndex = -1;
        bestPriority = byte.MaxValue;
        bool bestExplicitWork = false;

        int cat = (int)category;
        if ((uint)cat >= JobCategoryCount) return false;

        int hour = ((currentHour0To23 % HoursPerDay) + HoursPerDay) % HoursPerDay;
        int limit = colonistBusy.IsEmpty ? _maxColonists : Math.Min(_maxColonists, colonistBusy.Length);

        for (int c = 0; c < limit; c++)
        {
            if (!colonistBusy.IsEmpty && colonistBusy[c]) continue;

            byte prio = _priorities[(c * JobCategoryCount) + cat];
            if (prio == PriorityDisabled) continue;

            var activity = (ScheduleActivityKind)_schedule[(c * HoursPerDay) + hour];
            if (activity != ScheduleActivityKind.Work && activity != ScheduleActivityKind.Anything) continue;

            bool explicitWork = activity == ScheduleActivityKind.Work;
            if (prio < bestPriority || (prio == bestPriority && explicitWork && !bestExplicitWork))
            {
                bestPriority = prio;
                bestColonistIndex = c;
                bestExplicitWork = explicitWork;
                if (prio == PriorityHighest && explicitWork) break;
            }
        }

        return bestColonistIndex >= 0;
    }

    public static bool TryParseJobCategory(string text, out WorkJobCategory category) =>
        Enum.TryParse(text, ignoreCase: true, out category) && (int)category < JobCategoryCount;

    public static bool TryParseScheduleActivity(string text, out ScheduleActivityKind activity) =>
        Enum.TryParse(text, ignoreCase: true, out activity);
}

/// <summary>
/// Pure C# Dwarf Fortress Manager &amp; RimWorld Bill/Schedule Logistics Engine.
/// Evaluates conditional work orders (<see cref="WorkOrderRule"/>) against nested stockpile bins
/// (<see cref="NestedContainerBin"/>) and assigns eligible colonists using <see cref="ColonistWorkScheduleMatrix"/>
/// with 0-byte steady-state GC allocation.
/// </summary>
public sealed class ConditionalWorkOrderEngine
{
    public const int DefaultMaxRules = 128;
    public const int DefaultMaxBins = 128;

    private readonly WorkOrderRule[] _rules;
    private readonly NestedContainerBin[] _bins;
    private readonly ColonistWorkScheduleMatrix _scheduleMatrix;
    private readonly bool[] _colonistBusyScratch;
    private readonly WorkOrderEvaluationResult[] _evalScratch;

    private int _ruleCount;
    private int _binCount;

    public int RuleCount => _ruleCount;
    public int BinCount => _binCount;
    public int MaxRules => _rules.Length;
    public int MaxBins => _bins.Length;
    public ColonistWorkScheduleMatrix ScheduleMatrix => _scheduleMatrix;
    public int ActiveCraftDemandCount { get; private set; }
    public ulong TotalEvaluationsExecuted { get; private set; }

    public ConditionalWorkOrderEngine(
        int maxRules = DefaultMaxRules,
        int maxBins = DefaultMaxBins,
        int maxColonists = 256)
    {
        _rules = new WorkOrderRule[Math.Max(1, maxRules)];
        _bins = new NestedContainerBin[Math.Max(1, maxBins)];
        _scheduleMatrix = new ColonistWorkScheduleMatrix(maxColonists);
        _colonistBusyScratch = new bool[_scheduleMatrix.MaxColonists];
        _evalScratch = new WorkOrderEvaluationResult[_rules.Length];
    }

    public bool TryAddOrUpdateRule(in WorkOrderRule rule)
    {
        if (rule.OrderId == 0 || rule.TargetArchetype == SimItemArchetypeId.None) return false;

        for (int i = 0; i < _ruleCount; i++)
        {
            if (_rules[i].OrderId == rule.OrderId)
            {
                _rules[i] = rule;
                return true;
            }
        }

        if (_ruleCount >= _rules.Length) return false;
        _rules[_ruleCount++] = rule;
        return true;
    }

    public bool RemoveRule(uint orderId)
    {
        for (int i = 0; i < _ruleCount; i++)
        {
            if (_rules[i].OrderId == orderId)
            {
                int last = _ruleCount - 1;
                if (i < last) _rules[i] = _rules[last];
                _rules[last] = default;
                _ruleCount = last;
                return true;
            }
        }
        return false;
    }

    public bool TryGetRule(uint orderId, out WorkOrderRule rule)
    {
        for (int i = 0; i < _ruleCount; i++)
        {
            if (_rules[i].OrderId == orderId)
            {
                rule = _rules[i];
                return true;
            }
        }
        rule = default;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref WorkOrderRule GetRuleAt(int index)
    {
        if ((uint)index >= (uint)_ruleCount) throw new ArgumentOutOfRangeException(nameof(index));
        return ref _rules[index];
    }

    public bool TryAddOrUpdateBin(in NestedContainerBin bin)
    {
        if (bin.BinId == 0) return false;

        for (int i = 0; i < _binCount; i++)
        {
            if (_bins[i].BinId == bin.BinId)
            {
                _bins[i] = bin;
                return true;
            }
        }

        if (_binCount >= _bins.Length) return false;
        _bins[_binCount++] = bin;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref NestedContainerBin GetBinAt(int index)
    {
        if ((uint)index >= (uint)_binCount) throw new ArgumentOutOfRangeException(nameof(index));
        return ref _bins[index];
    }

    public bool TryDepositToBin(
        int binIndex,
        SimItemArchetypeId archetype,
        MaterialId material,
        int count,
        float quality01 = 0.25f)
    {
        if ((uint)binIndex >= (uint)_binCount) return false;
        return _bins[binIndex].TryDeposit(archetype, material, count, quality01);
    }

    public bool TryWithdrawFromBin(
        int binIndex,
        SimItemArchetypeId archetype,
        MaterialId materialFilter,
        float minQuality01,
        int requestedCount,
        out int withdrawnCount)
    {
        withdrawnCount = 0;
        if ((uint)binIndex >= (uint)_binCount) return false;
        return _bins[binIndex].TryWithdraw(archetype, materialFilter, minQuality01, requestedCount, out withdrawnCount);
    }

    /// <summary>
    /// Aggregates matching item counts across all registered <see cref="NestedContainerBin"/> slots
    /// without heap allocation.
    /// </summary>
    public int CountStockpileMatching(
        SimItemArchetypeId archetype,
        MaterialId materialFilter = MaterialId.None,
        float minQuality01 = 0.0f)
    {
        int total = 0;
        for (int i = 0; i < _binCount; i++)
        {
            total += _bins[i].CountMatching(archetype, materialFilter, minQuality01);
        }
        return total;
    }

    /// <summary>
    /// Evaluates all work order rules against nested stockpile bins and colonist schedule/priorities
    /// using internal scratch storage. Zero steady-state GC allocation.
    /// </summary>
    public int StepEvaluateOrders(ulong microTickIndex, int currentHour0To23, int activeColonistCount = 16) =>
        StepEvaluateOrders(microTickIndex, currentHour0To23, _evalScratch, out int count, activeColonistCount)
            ? count
            : count;

    /// <summary>
    /// Evaluates all conditional work order rules against stockpile contents and assigns eligible colonists
    /// from <see cref="ColonistWorkScheduleMatrix"/>. Writes active production orders into <paramref name="activeOrdersOut"/>.
    /// Zero steady-state GC allocation.
    /// </summary>
    public bool StepEvaluateOrders(
        ulong microTickIndex,
        int currentHour0To23,
        Span<WorkOrderEvaluationResult> activeOrdersOut,
        out int activeCount,
        int activeColonistCount = 16)
    {
        _ = microTickIndex;
        TotalEvaluationsExecuted++;
        activeCount = 0;

        int colonistWindow = Math.Clamp(activeColonistCount, 1, _colonistBusyScratch.Length);
        Array.Clear(_colonistBusyScratch, 0, colonistWindow);
        ReadOnlySpan<bool> busySpan = _colonistBusyScratch.AsSpan(0, colonistWindow);

        int demandCount = 0;

        for (int i = 0; i < _ruleCount; i++)
        {
            ref var rule = ref _rules[i];
            int stockCount = CountStockpileMatching(rule.TargetArchetype, rule.MaterialFilter, rule.MinQuality01);
            rule.CurrentStockpileCount = stockCount;

            if (!rule.IsEnabled || rule.IsSuspended)
            {
                rule.IsQueuedForCraft = 0;
                rule.AssignedColonistIndex = -1;
                continue;
            }

            int deficit = rule.Mode switch
            {
                WorkOrderMode.DoUntilX => Math.Max(0, rule.TargetCount - stockCount),
                WorkOrderMode.DoXTimes => Math.Max(0, rule.RemainingCount),
                WorkOrderMode.DoForever => 1,
                _ => 0
            };

            if (deficit <= 0)
            {
                rule.IsQueuedForCraft = 0;
                rule.AssignedColonistIndex = -1;
                continue;
            }

            rule.IsQueuedForCraft = 1;
            demandCount++;

            int assignedColonist = -1;
            byte colonistPriority = ColonistWorkScheduleMatrix.PriorityDisabled;

            if (_scheduleMatrix.SelectBestColonistForJob(
                rule.JobCategory,
                currentHour0To23,
                busySpan,
                out int candidate,
                out byte prio))
            {
                assignedColonist = candidate;
                colonistPriority = prio;
                _colonistBusyScratch[candidate] = true;
            }

            rule.AssignedColonistIndex = assignedColonist;

            if (activeCount < activeOrdersOut.Length)
            {
                activeOrdersOut[activeCount++] = new WorkOrderEvaluationResult
                {
                    OrderId = rule.OrderId,
                    TargetArchetype = rule.TargetArchetype,
                    MaterialFilter = rule.MaterialFilter,
                    MinQuality01 = rule.MinQuality01,
                    Mode = rule.Mode,
                    JobCategory = rule.JobCategory,
                    ColonistPriority = colonistPriority,
                    AssignedColonistIndex = assignedColonist,
                    DeficitCount = deficit,
                    CurrentStockpileCount = stockCount
                };
            }
        }

        ActiveCraftDemandCount = demandCount;
        return activeCount > 0;
    }

    /// <summary>
    /// Completes one crafted unit for <paramref name="orderId"/>, updates <see cref="WorkOrderMode.DoXTimes"/>
    /// remaining counters, and optionally deposits the produced item into <paramref name="targetBinIndex"/>.
    /// </summary>
    public bool NotifyOrderUnitCrafted(
        uint orderId,
        MaterialId craftedMaterial,
        float craftedQuality01,
        int targetBinIndex = 0)
    {
        for (int i = 0; i < _ruleCount; i++)
        {
            ref var rule = ref _rules[i];
            if (rule.OrderId != orderId) continue;
            if (!rule.IsEnabled || rule.IsSuspended) return false;

            rule.CompletedCount++;

            if (rule.Mode == WorkOrderMode.DoXTimes)
            {
                if (rule.RemainingCount > 0) rule.RemainingCount--;
                if (rule.RemainingCount <= 0)
                {
                    rule.RemainingCount = 0;
                    rule.Enabled = 0;
                    rule.IsQueuedForCraft = 0;
                    rule.AssignedColonistIndex = -1;
                }
            }

            if ((uint)targetBinIndex < (uint)_binCount)
            {
                MaterialId depositMat = craftedMaterial != MaterialId.None ? craftedMaterial : rule.MaterialFilter;
                _bins[targetBinIndex].TryDeposit(rule.TargetArchetype, depositMat, 1, craftedQuality01);
                rule.CurrentStockpileCount = CountStockpileMatching(rule.TargetArchetype, rule.MaterialFilter, rule.MinQuality01);
            }

            return true;
        }

        return false;
    }
}
