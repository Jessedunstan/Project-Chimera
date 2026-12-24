using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Psychology;

namespace Chimera.Core.Possession;

/// <summary>
/// Authoritative causal root in <c>Chimera.Core</c> for every simulated NPC action (REQ-ORB-14).
/// Includes homeostatic survival drives, addiction/withdrawal, hazard mitigation, and conspiracy directives.
/// </summary>
public enum BiologicalImperativeKind : byte
{
    None = 0,
    SurvivalHunger = 1,
    SurvivalRest = 2,
    SurvivalSafety = 3,
    PainAvoidance = 4,
    EmpathyAid = 5,
    CuriosityExploration = 6,
    ComfortSeeking = 7,
    RitualConformity = 8,
    AddictionCraving = 9,
    WithdrawalRelief = 10,
    HazardMitigation = 11,
    ConspiracyDirective = 12
}

/// <summary>
/// Concrete observable NPC action recorded in the deterministic causal trace ring.
/// </summary>
public enum NpcActionKind : byte
{
    Idle = 0,
    EatMeal = 1,
    SleepInBed = 2,
    FleeHazard = 3,
    TakeBucketDuringFire = 4,
    IngestAddictiveSubstance = 5,
    SeekComfortOrRest = 6,
    AssistAlly = 7,
    MineOrBuild = 8,
    HaulSupply = 9,
    HarvestCrop = 10,
    PoisonCastleSupply = 11,
    StageGoblinRaid = 12,
    SabotageStockpile = 13,
    ObserveOrPatrol = 14
}

/// <summary>
/// Unmanaged deterministic causal trace record binding an NPC action strictly to a Core Goal
/// or Biological Imperative (including addiction). Contains zero LLM prose or strings.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BiologicalImperativeTrace
{
    public ulong TraceId;
    public ulong EntityId;
    public ulong ActionTick;
    public NpcActionKind ActionKind;
    public BiologicalImperativeKind Imperative;
    public BrainWantKind BrainWant;
    public PawnJobKind JobKind;
    public ConspiracyGoalKind ConspiracyGoal;
    public float DriveIntensity01;
    public float AddictionSeverity01;
    public float WithdrawalProgress01;
    public bool IsAddictionDriven;
    public bool IsConspiracyDriven;
    public bool FireHazardActive;
    public bool HasPostHocJustificationRecorded;
}

/// <summary>
/// Read-only causal packet exported across the <c>GoalToJustification</c> boundary so the LLM/narrative
/// layer can synthesize a post-hoc rationalization without ever mutating Core simulation state.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GoalToJustificationRequest
{
    public readonly ulong TraceId;
    public readonly ulong EntityId;
    public readonly ulong ActionTick;
    public readonly NpcActionKind ActionKind;
    public readonly BiologicalImperativeKind Imperative;
    public readonly BrainWantKind BrainWant;
    public readonly PawnJobKind JobKind;
    public readonly ConspiracyGoalKind ConspiracyGoal;
    public readonly float DriveIntensity01;
    public readonly float AddictionSeverity01;
    public readonly float WithdrawalProgress01;
    public readonly bool IsAddictionDriven;
    public readonly bool IsConspiracyDriven;
    public readonly bool FireHazardActive;

    public GoalToJustificationRequest(in BiologicalImperativeTrace trace)
    {
        TraceId = trace.TraceId;
        EntityId = trace.EntityId;
        ActionTick = trace.ActionTick;
        ActionKind = trace.ActionKind;
        Imperative = trace.Imperative;
        BrainWant = trace.BrainWant;
        JobKind = trace.JobKind;
        ConspiracyGoal = trace.ConspiracyGoal;
        DriveIntensity01 = trace.DriveIntensity01;
        AddictionSeverity01 = trace.AddictionSeverity01;
        WithdrawalProgress01 = trace.WithdrawalProgress01;
        IsAddictionDriven = trace.IsAddictionDriven;
        IsConspiracyDriven = trace.IsConspiracyDriven;
        FireHazardActive = trace.FireHazardActive;
    }
}

[StructLayout(LayoutKind.Sequential)]
public struct BiologicalImperativeTraceSnapshot
{
    public ulong MicroTick;
    public int TraceCount;
    public ulong TotalTracesRecorded;
    public ulong AddictionDrivenCount;
    public ulong ConspiracyDrivenCount;
    public ulong UtterancesMarkedCount;
    public BiologicalImperativeTrace LatestTrace;
}

public sealed class BiologicalImperativeTraceSnapshotFrame
{
    public BiologicalImperativeTraceSnapshot Data;
}

/// <summary>
/// Pure C# 60Hz Deterministic Goal &amp; Biological Imperative Trace Engine (REQ-ORB-14):
/// - Every NPC action in <c>Chimera.Core</c> resolves deterministically to a concrete <see cref="BiologicalImperativeKind"/>,
///   <see cref="BrainWantKind"/>, <see cref="PawnJobKind"/>, <see cref="PawnAlchemicalState"/> addiction drive, or <see cref="ConspiracyGoalKind"/>.
/// - Exposes a strictly one-way read-only <c>GoalToJustification</c> export for post-hoc LLM explanation.
/// - Stores zero LLM prose strings in Core and guarantees simulation state can never be driven by justification text.
/// Zero Godot references, zero <see cref="System.Random"/>, zero steady-state GC allocations.
/// </summary>
public sealed class BiologicalImperativeTraceEngine
{
    public const int MaxTraces = 256;

    private readonly BiologicalImperativeTrace[] _traces = new BiologicalImperativeTrace[MaxTraces];
    private int _head;
    private int _count;
    private ulong _nextTraceId = 1;
    private ulong _totalRecorded;
    private ulong _addictionDrivenCount;
    private ulong _conspiracyDrivenCount;
    private ulong _utterancesMarkedCount;
    private BiologicalImperativeTrace _latestTrace;

    public int TraceCount => _count;
    public ulong TotalTracesRecorded => _totalRecorded;
    public ulong AddictionDrivenCount => _addictionDrivenCount;
    public ulong ConspiracyDrivenCount => _conspiracyDrivenCount;
    public bool SimulationStateImmutableByJustification => true;

    public void Reset()
    {
        Array.Clear(_traces, 0, _traces.Length);
        _head = 0;
        _count = 0;
        _nextTraceId = 1;
        _totalRecorded = 0;
        _addictionDrivenCount = 0;
        _conspiracyDrivenCount = 0;
        _utterancesMarkedCount = 0;
        _latestTrace = default;
    }

    /// <summary>
    /// Deterministically records an NPC action and resolves its true causal <see cref="BiologicalImperativeKind"/>
    /// from Core simulation state (BrainBubble, pharmacokinetics addiction, job driver, fire hazard, conspiracy goal).
    /// </summary>
    public ulong RecordActionTrace(
        ulong entityId,
        ulong actionTick,
        NpcActionKind actionKind,
        in BrainBubbleState brain,
        in PawnAlchemicalState alchemical,
        PawnJobKind jobKind,
        ConspiracyGoalKind conspiracyGoal = ConspiracyGoalKind.None,
        bool fireHazardActive = false)
    {
        BiologicalImperativeKind imperative = ResolveImperative(
            actionKind,
            in brain,
            in alchemical,
            jobKind,
            conspiracyGoal,
            fireHazardActive,
            out float driveIntensity,
            out bool isAddiction,
            out bool isConspiracy);

        var trace = new BiologicalImperativeTrace
        {
            TraceId = _nextTraceId++,
            EntityId = entityId,
            ActionTick = actionTick,
            ActionKind = actionKind,
            Imperative = imperative,
            BrainWant = brain.DominantWant,
            JobKind = jobKind,
            ConspiracyGoal = conspiracyGoal,
            DriveIntensity01 = driveIntensity,
            AddictionSeverity01 = Math.Clamp(alchemical.AddictionSeverity, 0.0f, 1.0f),
            WithdrawalProgress01 = Math.Clamp(alchemical.WithdrawalProgress, 0.0f, 1.0f),
            IsAddictionDriven = isAddiction,
            IsConspiracyDriven = isConspiracy,
            FireHazardActive = fireHazardActive,
            HasPostHocJustificationRecorded = false
        };

        PushTrace(in trace);
        _totalRecorded++;
        if (isAddiction) _addictionDrivenCount++;
        if (isConspiracy) _conspiracyDrivenCount++;
        _latestTrace = trace;
        return trace.TraceId;
    }

    /// <summary>
    /// Maps a <see cref="PawnJobKind"/> deterministically to an <see cref="NpcActionKind"/> without allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static NpcActionKind MapJobToActionKind(
        PawnJobKind job,
        bool fireHazardActive,
        in PawnAlchemicalState alchemical,
        ConspiracyGoalKind conspiracyGoal)
    {
        if (conspiracyGoal == ConspiracyGoalKind.CastlePoisoning) return NpcActionKind.PoisonCastleSupply;
        if (conspiracyGoal == ConspiracyGoalKind.GoblinRaid) return NpcActionKind.StageGoblinRaid;
        if (conspiracyGoal == ConspiracyGoalKind.SabotageStockpile) return NpcActionKind.SabotageStockpile;
        if (fireHazardActive && (job == PawnJobKind.HaulToStockpile || job == PawnJobKind.FleeHazard))
            return NpcActionKind.TakeBucketDuringFire;
        if (alchemical.IsAddicted && (alchemical.WithdrawalProgress >= 0.25f || alchemical.BloodConcentration < 0.05f))
            return NpcActionKind.IngestAddictiveSubstance;

        return job switch
        {
            PawnJobKind.SeekFood => NpcActionKind.EatMeal,
            PawnJobKind.SeekBed => NpcActionKind.SleepInBed,
            PawnJobKind.FleeHazard => NpcActionKind.FleeHazard,
            PawnJobKind.SeekRecreation => NpcActionKind.SeekComfortOrRest,
            PawnJobKind.MineVoxel or PawnJobKind.SmoothRock or PawnJobKind.ConstructStructure or PawnJobKind.ClearSilt or PawnJobKind.FellFlora => NpcActionKind.MineOrBuild,
            PawnJobKind.HaulToStockpile => NpcActionKind.HaulSupply,
            PawnJobKind.HarvestCrop => NpcActionKind.HarvestCrop,
            _ => NpcActionKind.ObserveOrPatrol
        };
    }

    /// <summary>
    /// One-way read-only <c>GoalToJustification</c> boundary lookup for the latest action of <paramref name="entityId"/>.
    /// </summary>
    public bool TryGetLatestTraceForEntity(ulong entityId, out GoalToJustificationRequest request)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            int idx = (_head + i) % MaxTraces;
            if (_traces[idx].EntityId == entityId)
            {
                request = new GoalToJustificationRequest(in _traces[idx]);
                return true;
            }
        }
        request = default;
        return false;
    }

    public bool TryGetTraceById(ulong traceId, out GoalToJustificationRequest request)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            int idx = (_head + i) % MaxTraces;
            if (_traces[idx].TraceId == traceId)
            {
                request = new GoalToJustificationRequest(in _traces[idx]);
                return true;
            }
        }
        request = default;
        return false;
    }

    /// <summary>
    /// Marks that an external post-hoc utterance was recorded for <paramref name="traceId"/>.
    /// Accepts NO string or prose payload so LLM text can never enter or steer <c>Chimera.Core</c>.
    /// </summary>
    public bool MarkPostHocUtteranceRecorded(ulong traceId)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            int idx = (_head + i) % MaxTraces;
            if (_traces[idx].TraceId == traceId)
            {
                if (!_traces[idx].HasPostHocJustificationRecorded)
                {
                    _traces[idx].HasPostHocJustificationRecorded = true;
                    _utterancesMarkedCount++;
                }
                if (_latestTrace.TraceId == traceId)
                {
                    _latestTrace.HasPostHocJustificationRecorded = true;
                }
                return true;
            }
        }
        return false;
    }

    public void CopySnapshotTo(ref BiologicalImperativeTraceSnapshot dest, ulong microTick)
    {
        dest.MicroTick = microTick;
        dest.TraceCount = _count;
        dest.TotalTracesRecorded = _totalRecorded;
        dest.AddictionDrivenCount = _addictionDrivenCount;
        dest.ConspiracyDrivenCount = _conspiracyDrivenCount;
        dest.UtterancesMarkedCount = _utterancesMarkedCount;
        dest.LatestTrace = _latestTrace;
    }

    private static BiologicalImperativeKind ResolveImperative(
        NpcActionKind actionKind,
        in BrainBubbleState brain,
        in PawnAlchemicalState alchemical,
        PawnJobKind jobKind,
        ConspiracyGoalKind conspiracyGoal,
        bool fireHazardActive,
        out float driveIntensity,
        out bool isAddiction,
        out bool isConspiracy)
    {
        isAddiction = false;
        isConspiracy = false;

        if (conspiracyGoal != ConspiracyGoalKind.None &&
            actionKind is NpcActionKind.PoisonCastleSupply or NpcActionKind.StageGoblinRaid or NpcActionKind.SabotageStockpile)
        {
            isConspiracy = true;
            driveIntensity = 0.90f;
            return BiologicalImperativeKind.ConspiracyDirective;
        }

        if (actionKind == NpcActionKind.TakeBucketDuringFire || (fireHazardActive && jobKind == PawnJobKind.FleeHazard))
        {
            driveIntensity = Math.Clamp(MathF.Max(brain.Fear01, 0.75f), 0.0f, 1.0f);
            return BiologicalImperativeKind.HazardMitigation;
        }

        if (actionKind == NpcActionKind.IngestAddictiveSubstance ||
            (alchemical.IsAddicted && alchemical.WithdrawalProgress >= 0.25f))
        {
            isAddiction = true;
            driveIntensity = Math.Clamp(MathF.Max(alchemical.AddictionSeverity, alchemical.WithdrawalProgress), 0.25f, 1.0f);
            return alchemical.WithdrawalProgress >= 0.25f
                ? BiologicalImperativeKind.WithdrawalRelief
                : BiologicalImperativeKind.AddictionCraving;
        }

        if (brain.DominantWant != BrainWantKind.None)
        {
            switch (brain.DominantWant)
            {
                case BrainWantKind.Eat:
                    driveIntensity = brain.WantEat01;
                    return BiologicalImperativeKind.SurvivalHunger;
                case BrainWantKind.Sleep:
                    driveIntensity = brain.WantSleep01;
                    return BiologicalImperativeKind.SurvivalRest;
                case BrainWantKind.Safety:
                    driveIntensity = brain.WantSafety01;
                    return BiologicalImperativeKind.SurvivalSafety;
                case BrainWantKind.Heal:
                    driveIntensity = brain.WantHeal01;
                    return BiologicalImperativeKind.PainAvoidance;
                case BrainWantKind.BondHelp:
                    driveIntensity = brain.WantBondHelp01;
                    return BiologicalImperativeKind.EmpathyAid;
                case BrainWantKind.Explore:
                    driveIntensity = brain.WantExplore01;
                    return BiologicalImperativeKind.CuriosityExploration;
                case BrainWantKind.Comfort:
                    driveIntensity = brain.WantComfort01;
                    return BiologicalImperativeKind.ComfortSeeking;
                case BrainWantKind.Ritual:
                    driveIntensity = brain.WantRitual01;
                    return BiologicalImperativeKind.RitualConformity;
            }
        }

        driveIntensity = 0.50f;
        return jobKind switch
        {
            PawnJobKind.SeekFood => BiologicalImperativeKind.SurvivalHunger,
            PawnJobKind.SeekBed => BiologicalImperativeKind.SurvivalRest,
            PawnJobKind.FleeHazard => BiologicalImperativeKind.SurvivalSafety,
            PawnJobKind.SeekRecreation => BiologicalImperativeKind.ComfortSeeking,
            _ => BiologicalImperativeKind.SurvivalSafety
        };
    }

    private void PushTrace(in BiologicalImperativeTrace trace)
    {
        if (_count == MaxTraces)
        {
            _head = (_head + 1) % MaxTraces;
            _count--;
        }
        int tail = (_head + _count) % MaxTraces;
        _traces[tail] = trace;
        _count++;
    }
}
