using System;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Possession;

/// <summary>
/// Covert hostile goal secretly injected into NPCs by the Conspiracy Director (REQ-ORB-13).
/// </summary>
public enum ConspiracyGoalKind : byte
{
    None = 0,
    GoblinRaid = 1,
    CastlePoisoning = 2,
    SabotageStockpile = 3,
    AssassinationPlot = 4,
    CultInfiltration = 5
}

/// <summary>
/// Law V compliant configuration for <see cref="ConspiracyDirectorEngine"/>.
/// Derives <see cref="ConspiracyDelaySec"/> from <see cref="WorldConfig"/> (default 7200 s = 2 hours post-bond).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ConspiracyDirectorSettings
{
    public const int TicksPerSecond = 60;

    public readonly float ConspiracyDelaySec;
    public readonly float EscalationDoublingHours;
    public readonly int BaseInjectionIntervalTicks;
    public readonly int MinInjectionIntervalTicks;
    public readonly float BaseThreatBudget;
    public readonly float MaxEscalationMultiplier;

    public ConspiracyDirectorSettings(
        float conspiracyDelaySec,
        float escalationDoublingHours = 2.0f,
        int baseInjectionIntervalTicks = 3600,
        int minInjectionIntervalTicks = 360,
        float baseThreatBudget = 120.0f,
        float maxEscalationMultiplier = 24.0f)
    {
        ConspiracyDelaySec = Math.Clamp(conspiracyDelaySec, 1.0f, 86400.0f);
        EscalationDoublingHours = Math.Clamp(escalationDoublingHours, 0.25f, 48.0f);
        BaseInjectionIntervalTicks = Math.Clamp(baseInjectionIntervalTicks, 60, 216000);
        MinInjectionIntervalTicks = Math.Clamp(minInjectionIntervalTicks, 60, BaseInjectionIntervalTicks);
        BaseThreatBudget = Math.Clamp(baseThreatBudget, 10.0f, 5000.0f);
        MaxEscalationMultiplier = Math.Clamp(maxEscalationMultiplier, 1.0f, 100.0f);
    }

    public static ConspiracyDirectorSettings Default => new(7200.0f);

    public static ConspiracyDirectorSettings FromWorld(in WorldConfig config) =>
        new(config.ConspiracyDelaySec);
}

/// <summary>
/// Unmanaged candidate NPC descriptor supplied via <see cref="ReadOnlySpan{T}"/> during 60Hz evaluation (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct ConspiracyNpcCandidate
{
    public readonly int SlotIndex;
    public readonly ulong EntityId;
    public readonly CreatureSpeciesId Species;
    public readonly bool IsAlive;
    public readonly bool IsRaiderOrGoblin;
    public readonly bool IsSettlementOrCastleNpc;
    public readonly float OpinionOfHero;
    public readonly float Paranoia01;

    public ConspiracyNpcCandidate(
        int slotIndex,
        ulong entityId,
        CreatureSpeciesId species,
        bool isAlive,
        bool isRaiderOrGoblin,
        bool isSettlementOrCastleNpc,
        float opinionOfHero,
        float paranoia01 = 0.25f)
    {
        SlotIndex = slotIndex;
        EntityId = entityId;
        Species = species;
        IsAlive = isAlive;
        IsRaiderOrGoblin = isRaiderOrGoblin;
        IsSettlementOrCastleNpc = isSettlementOrCastleNpc;
        OpinionOfHero = opinionOfHero;
        Paranoia01 = Math.Clamp(paranoia01, 0.0f, 1.0f);
    }
}

/// <summary>
/// Secret hostile goal injected into an NPC by the <c>ConspiracyDirector</c> (<c>HostileGoalInjection</c>, REQ-ORB-13).
/// Unmanaged struct stored in a fixed pre-allocated ring buffer (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct HostileGoalInjection
{
    public ulong InjectionId;
    public ulong InjectedTick;
    public ulong TargetEntityId;
    public int TargetSlotIndex;
    public CreatureSpeciesId TargetSpecies;
    public ConspiracyGoalKind GoalKind;
    public float EscalationMultiplier;
    public float HostileIntensity01;
    public float ThreatBudgetAllocated;
    public bool IsSecretFromPlayer;
}

/// <summary>
/// Lock-free unmanaged snapshot of <see cref="ConspiracyDirectorEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ConspiracyDirectorSnapshot
{
    public ulong MicroTick;
    public bool IsOrbBonded;
    public ulong BondTick;
    public float SecondsSinceBond;
    public float ConspiracyDelaySec;
    public bool IsConspiracyActive;
    public float CompoundingEscalation;
    public int TotalInjectionsCount;
    public int PendingInjectionsCount;
    public ConspiracyGoalKind LastGoalKind;
    public ulong LastTargetEntityId;
    public ulong LastInjectionTick;
    public float LastHostileIntensity01;
}

/// <summary>
/// Pre-allocated reference frame wrapper for lock-free <see cref="Chimera.Core.Presentation.DoubleBufferedSnapshot{T}"/>.
/// </summary>
public sealed class ConspiracyDirectorSnapshotFrame
{
    public ConspiracyDirectorSnapshot Data;
}

/// <summary>
/// Pure C# 60Hz Escalating <c>ConspiracyDirector</c> engine (REQ-ORB-13):
/// - Remains completely dormant until the player bonds with the orb AND <see cref="ConspiracyDirectorSettings.ConspiracyDelaySec"/>
///   (default 2 hours / 7200 s) elapses post-bond.
/// - Once active, secretly emits <see cref="HostileGoalInjection"/> packets into NPCs (goblin raids, castle poisonings,
///   stockpile sabotage, assassination plots, cult infiltration), compounding exponentially/quadratically with survival time.
/// Zero Godot references, zero <see cref="System.Random"/>, zero steady-state GC allocations.
/// </summary>
public sealed class ConspiracyDirectorEngine
{
    public const int MaxPendingInjections = 64;

    private readonly HostileGoalInjection[] _pendingInjections = new HostileGoalInjection[MaxPendingInjections];
    private int _head;
    private int _count;

    private DeterministicPrng _prng = new(0xC045917AUL);
    private bool _isOrbBonded;
    private ulong _bondTick;
    private ulong _survivalTicksPostBond;
    private ulong _nextInjectionTick;
    private ulong _nextInjectionId = 1;
    private int _totalInjectionsCount;
    private float _compoundingEscalation = 1.0f;
    private ConspiracyGoalKind _lastGoalKind;
    private ulong _lastTargetEntityId;
    private ulong _lastInjectionTick;
    private float _lastHostileIntensity01;

    public bool IsOrbBonded => _isOrbBonded;
    public int PendingInjectionsCount => _count;
    public int TotalInjectionsCount => _totalInjectionsCount;
    public float CompoundingEscalation => _compoundingEscalation;

    public void Reset(ulong seed)
    {
        Array.Clear(_pendingInjections, 0, _pendingInjections.Length);
        _head = 0;
        _count = 0;
        _prng = new DeterministicPrng(seed == 0 ? 0xC045917AUL : seed);
        _isOrbBonded = false;
        _bondTick = 0;
        _survivalTicksPostBond = 0;
        _nextInjectionTick = 0;
        _nextInjectionId = 1;
        _totalInjectionsCount = 0;
        _compoundingEscalation = 1.0f;
        _lastGoalKind = ConspiracyGoalKind.None;
        _lastTargetEntityId = 0;
        _lastInjectionTick = 0;
        _lastHostileIntensity01 = 0.0f;
    }

    public void NotifyOrbBonded(ulong microTick, in ConspiracyDirectorSettings settings)
    {
        if (_isOrbBonded) return;
        _isOrbBonded = true;
        _bondTick = microTick;
        _survivalTicksPostBond = 0;
        ulong delayTicks = (ulong)MathF.Ceiling(settings.ConspiracyDelaySec * ConspiracyDirectorSettings.TicksPerSecond);
        _nextInjectionTick = microTick + delayTicks;
    }

    /// <summary>
    /// Advances the post-bond survival clock by 1 micro-tick (60Hz) and emits <see cref="HostileGoalInjection"/>
    /// directives once <see cref="ConspiracyDirectorSettings.ConspiracyDelaySec"/> has elapsed.
    /// </summary>
    public bool StepMicroTick(
        ulong microTick,
        bool isOrbBonded,
        bool hostAlive,
        in ConspiracyDirectorSettings settings,
        ReadOnlySpan<ConspiracyNpcCandidate> candidates,
        out HostileGoalInjection emittedInjection)
    {
        emittedInjection = default;

        if (isOrbBonded && !_isOrbBonded)
        {
            NotifyOrbBonded(microTick, in settings);
        }

        if (!_isOrbBonded)
        {
            _compoundingEscalation = 1.0f;
            return false;
        }

        if (hostAlive)
        {
            _survivalTicksPostBond++;
        }

        float secondsSinceBond = _survivalTicksPostBond / (float)ConspiracyDirectorSettings.TicksPerSecond;
        if (secondsSinceBond + 1e-4f < settings.ConspiracyDelaySec)
        {
            _compoundingEscalation = 1.0f;
            return false;
        }

        float activeSeconds = MathF.Max(0.0f, secondsSinceBond - settings.ConspiracyDelaySec);
        float activeHours = activeSeconds / 3600.0f;
        float doublingHours = MathF.Max(0.25f, settings.EscalationDoublingHours);
        float growth = activeHours / doublingHours;

        // Compounding escalation with survival time (linear + quadratic acceleration, bounded cleanly).
        _compoundingEscalation = Math.Clamp(
            1.0f + growth * 0.85f + growth * growth * 0.35f,
            1.0f,
            settings.MaxEscalationMultiplier);

        if (microTick < _nextInjectionTick)
            return false;

        int intervalTicks = (int)MathF.Round(settings.BaseInjectionIntervalTicks / MathF.Sqrt(_compoundingEscalation));
        intervalTicks = Math.Clamp(intervalTicks, settings.MinInjectionIntervalTicks, settings.BaseInjectionIntervalTicks);
        _nextInjectionTick = microTick + (ulong)intervalTicks;

        if (!TrySelectCandidateAndGoal(candidates, out int selectedIdx, out ConspiracyGoalKind goalKind))
            return false;

        ref readonly ConspiracyNpcCandidate chosen = ref candidates[selectedIdx];
        float intensity = Math.Clamp(
            0.22f + 0.14f * MathF.Log2(1.0f + _compoundingEscalation) + chosen.Paranoia01 * 0.18f,
            0.15f,
            1.0f);

        emittedInjection = new HostileGoalInjection
        {
            InjectionId = _nextInjectionId++,
            InjectedTick = microTick,
            TargetEntityId = chosen.EntityId,
            TargetSlotIndex = chosen.SlotIndex,
            TargetSpecies = chosen.Species,
            GoalKind = goalKind,
            EscalationMultiplier = _compoundingEscalation,
            HostileIntensity01 = intensity,
            ThreatBudgetAllocated = settings.BaseThreatBudget * _compoundingEscalation,
            IsSecretFromPlayer = true
        };

        EnqueueInjection(in emittedInjection);
        _totalInjectionsCount++;
        _lastGoalKind = emittedInjection.GoalKind;
        _lastTargetEntityId = emittedInjection.TargetEntityId;
        _lastInjectionTick = microTick;
        _lastHostileIntensity01 = intensity;
        return true;
    }

    public bool TryDequeueHostileGoalInjection(out HostileGoalInjection injection)
    {
        if (_count <= 0)
        {
            injection = default;
            return false;
        }
        injection = _pendingInjections[_head];
        _head = (_head + 1) % MaxPendingInjections;
        _count--;
        return true;
    }

    public void CopySnapshotTo(ref ConspiracyDirectorSnapshot dest, in ConspiracyDirectorSettings settings, ulong microTick)
    {
        float secondsSinceBond = _isOrbBonded ? (_survivalTicksPostBond / (float)ConspiracyDirectorSettings.TicksPerSecond) : 0.0f;
        bool active = _isOrbBonded && (secondsSinceBond + 1e-4f >= settings.ConspiracyDelaySec);

        dest.MicroTick = microTick;
        dest.IsOrbBonded = _isOrbBonded;
        dest.BondTick = _bondTick;
        dest.SecondsSinceBond = secondsSinceBond;
        dest.ConspiracyDelaySec = settings.ConspiracyDelaySec;
        dest.IsConspiracyActive = active;
        dest.CompoundingEscalation = _compoundingEscalation;
        dest.TotalInjectionsCount = _totalInjectionsCount;
        dest.PendingInjectionsCount = _count;
        dest.LastGoalKind = _lastGoalKind;
        dest.LastTargetEntityId = _lastTargetEntityId;
        dest.LastInjectionTick = _lastInjectionTick;
        dest.LastHostileIntensity01 = _lastHostileIntensity01;
    }

    private bool TrySelectCandidateAndGoal(
        ReadOnlySpan<ConspiracyNpcCandidate> candidates,
        out int selectedIndex,
        out ConspiracyGoalKind goalKind)
    {
        selectedIndex = -1;
        goalKind = ConspiracyGoalKind.None;
        if (candidates.Length == 0) return false;

        int aliveCount = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].IsAlive) aliveCount++;
        }
        if (aliveCount == 0) return false;

        // Weighted deterministic selection favoring raiders for GoblinRaid or settlement NPCs for CastlePoisoning/Sabotage.
        int start = _prng.Next(candidates.Length);
        float bestScore = float.NegativeInfinity;
        for (int offset = 0; offset < candidates.Length; offset++)
        {
            int i = (start + offset) % candidates.Length;
            ref readonly ConspiracyNpcCandidate c = ref candidates[i];
            if (!c.IsAlive) continue;

            float resentment = Math.Clamp((20.0f - c.OpinionOfHero) / 120.0f, 0.0f, 1.0f);
            float score = 0.25f + resentment * 0.45f + c.Paranoia01 * 0.25f + _prng.NextFloat01() * 0.35f;
            if (c.IsRaiderOrGoblin || c.IsSettlementOrCastleNpc) score += 0.30f;

            if (score > bestScore)
            {
                bestScore = score;
                selectedIndex = i;
            }
        }

        if (selectedIndex < 0) return false;

        ref readonly ConspiracyNpcCandidate pick = ref candidates[selectedIndex];
        if (pick.IsRaiderOrGoblin || pick.Species == CreatureSpeciesId.Goblin)
        {
            goalKind = (_prng.Next(4) == 0) ? ConspiracyGoalKind.AssassinationPlot : ConspiracyGoalKind.GoblinRaid;
        }
        else if (pick.IsSettlementOrCastleNpc)
        {
            int roll = _prng.Next(4);
            goalKind = roll switch
            {
                0 => ConspiracyGoalKind.CastlePoisoning,
                1 => ConspiracyGoalKind.SabotageStockpile,
                2 => ConspiracyGoalKind.CultInfiltration,
                _ => ConspiracyGoalKind.AssassinationPlot
            };
        }
        else
        {
            goalKind = (_prng.Next(2) == 0) ? ConspiracyGoalKind.GoblinRaid : ConspiracyGoalKind.CultInfiltration;
        }

        return true;
    }

    private void EnqueueInjection(in HostileGoalInjection injection)
    {
        if (_count == MaxPendingInjections)
        {
            _head = (_head + 1) % MaxPendingInjections;
            _count--;
        }
        int tail = (_head + _count) % MaxPendingInjections;
        _pendingInjections[tail] = injection;
        _count++;
    }
}
