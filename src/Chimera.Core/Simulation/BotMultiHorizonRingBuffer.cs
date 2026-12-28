using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Simulation;

/// <summary>
/// 5 bipolar somatic motivation sliders in [-1.0, +1.0] (0-byte GC, unmanaged).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BotSomaticSliders
{
    public float Flow;     // kinetic momentum (+1) vs trapped/stuck (-1)
    public float Safety;   // sanctuary (+1) vs terminal hazard (-1)
    public float Novelty;  // unexplored frontier (+1) vs repetitive loop (-1)
    public float Energy;   // peak vigor (+1) vs exhaustion (-1)
    public float Openness; // open expanse (+1) vs constricted crevice (-1)

    /// <summary>
    /// Computes homeostatic discomfort: sum_i w_i * |S_i(t) - S_i*|^p.
    /// Target setpoints default to (+0.7, +0.8, +0.5, +0.7, +0.5).
    /// </summary>
    public readonly float ComputeDiscomfort(
        float wFlow = 0.25f,
        float wSafety = 0.30f,
        float wNovelty = 0.15f,
        float wEnergy = 0.20f,
        float wOpenness = 0.10f,
        float exponent = 1.5f)
    {
        float dFlow = MathF.Pow(MathF.Abs(Math.Clamp(Flow, -1f, 1f) - 0.7f), exponent) * wFlow;
        float dSafety = MathF.Pow(MathF.Abs(Math.Clamp(Safety, -1f, 1f) - 0.8f), exponent) * wSafety;
        float dNovelty = MathF.Pow(MathF.Abs(Math.Clamp(Novelty, -1f, 1f) - 0.5f), exponent) * wNovelty;
        float dEnergy = MathF.Pow(MathF.Abs(Math.Clamp(Energy, -1f, 1f) - 0.7f), exponent) * wEnergy;
        float dOpen = MathF.Pow(MathF.Abs(Math.Clamp(Openness, -1f, 1f) - 0.5f), exponent) * wOpenness;
        return dFlow + dSafety + dNovelty + dEnergy + dOpen;
    }
}

/// <summary>
/// Unmanaged 0-byte GC temporal snapshot for 1s / 1m / 1h horizon comparison.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BotHorizonSnapshot
{
    public ulong TickIndex;
    public Vector3 Position;
    public float Discomfort;
    public float Flow;
    public float Safety;
    public float Novelty;
    public float Energy;
    public float Openness;
    public ushort MaterialUnderFeet;
    public byte ActiveGoalId;
    public byte Reserved;
}

/// <summary>
/// Lightweight Core reflection trigger emitted ONLY on stagnation, discomfort spike, or 1h degradation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BotReflectionTrigger
{
    public const byte FlagStagnation1m = 1;
    public const byte FlagDiscomfortSpike1m = 2;
    public const byte FlagDegradation1h = 4;
    public const byte FlagDiscomfortSpike1s = 8;

    public byte ReasonFlags;
    public byte Triggered; // 1 = true, 0 = false (blittable)
    public ushort Reserved;
    public float DeltaPos1m;
    public float DeltaDiscomfort1s;
    public float DeltaDiscomfort1m;
    public float DeltaDiscomfort1h;

    public readonly bool IsTriggered => Triggered != 0;
}

[InlineArray(60)]
public struct BotHorizon60Ring
{
    private BotHorizonSnapshot _element0;
}

/// <summary>
/// Fixed-size unmanaged 1s (60t @ 60Hz) / 1m (3,600t @ 1Hz) / 1h (216,000t @ 1/60Hz) ring buffer.
/// Executes with strictly 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BotMultiHorizonRingBuffer
{
    private BotHorizon60Ring _secRing;
    private BotHorizon60Ring _minRing;
    private BotHorizon60Ring _hourRing;
    private BotHorizonSnapshot _latest;

    private int _secHead;
    private int _secCount;
    private int _minHead;
    private int _minCount;
    private int _hourHead;
    private int _hourCount;

    public readonly bool HasData => _secCount > 0;
    public readonly BotHorizonSnapshot Latest => _latest;

    public void Reset()
    {
        _secHead = 0;
        _secCount = 0;
        _minHead = 0;
        _minCount = 0;
        _hourHead = 0;
        _hourCount = 0;
        _latest = default;
    }

    public void RecordTick(in BotHorizonSnapshot snap, out BotReflectionTrigger trigger)
    {
        _latest = snap;

        // 1s ring: every 60Hz tick (60 slots = 1s)
        _secRing[_secHead] = snap;
        _secHead = (_secHead + 1) % 60;
        if (_secCount < 60) _secCount++;

        // 1m ring: every 60 ticks = 1Hz (60 slots = 1m)
        if (snap.TickIndex % 60UL == 0UL || _minCount == 0)
        {
            _minRing[_minHead] = snap;
            _minHead = (_minHead + 1) % 60;
            if (_minCount < 60) _minCount++;
        }

        // 1h ring: every 3,600 ticks = 1/min (60 slots = 1h)
        if (snap.TickIndex % 3600UL == 0UL || _hourCount == 0)
        {
            _hourRing[_hourHead] = snap;
            _hourHead = (_hourHead + 1) % 60;
            if (_hourCount < 60) _hourCount++;
        }

        // Evaluate reflection triggers only when thresholds fire
        GetHorizons(out _, out var sec1Ago, out var min1Ago, out var hour1Ago);

        float deltaPos1m = Vector3.Distance(snap.Position, min1Ago.Position);
        float deltaDisc1s = snap.Discomfort - sec1Ago.Discomfort;
        float deltaDisc1m = snap.Discomfort - min1Ago.Discomfort;
        float deltaDisc1h = snap.Discomfort - hour1Ago.Discomfort;

        byte flags = 0;
        if (_minCount >= 60 && snap.ActiveGoalId != 0 && deltaPos1m < 2.0f)
        {
            flags |= BotReflectionTrigger.FlagStagnation1m;
        }
        if (_minCount > 1 && deltaDisc1m > 0.35f)
        {
            flags |= BotReflectionTrigger.FlagDiscomfortSpike1m;
        }
        if (snap.TickIndex >= 216_000UL && _hourCount >= 60 && deltaDisc1h > 0.50f)
        {
            flags |= BotReflectionTrigger.FlagDegradation1h;
        }
        if (snap.TickIndex >= 60UL && _secCount >= 60 && deltaDisc1s > 0.25f)
        {
            flags |= BotReflectionTrigger.FlagDiscomfortSpike1s;
        }

        trigger = new BotReflectionTrigger
        {
            ReasonFlags = flags,
            Triggered = flags != 0 ? (byte)1 : (byte)0,
            DeltaPos1m = deltaPos1m,
            DeltaDiscomfort1s = deltaDisc1s,
            DeltaDiscomfort1m = deltaDisc1m,
            DeltaDiscomfort1h = deltaDisc1h
        };
    }

    /// <summary>
    /// Records one 60Hz multi-horizon sample directly from <see cref="UnifiedSomaticState"/> (0B GC).
    /// </summary>
    public void RecordSomaticTick(
        ulong tickIndex,
        Vector3 position,
        in UnifiedSomaticState somatic,
        out BotReflectionTrigger trigger,
        ushort materialUnderFeet = 0,
        byte activeGoalId = 0)
    {
        var snap = new BotHorizonSnapshot
        {
            TickIndex = tickIndex,
            Position = position,
            Discomfort = somatic.ComputeLyapunovDiscomfort(),
            Flow = somatic.Sliders.Flow,
            Safety = somatic.Sliders.Safety,
            Novelty = somatic.Sliders.Novelty,
            Energy = somatic.Sliders.Energy,
            Openness = somatic.Sliders.Openness,
            MaterialUnderFeet = materialUnderFeet,
            ActiveGoalId = activeGoalId != 0 ? activeGoalId : (byte)somatic.DominantWant
        };
        RecordTick(in snap, out trigger);
    }

    public readonly void GetHorizons(
        out BotHorizonSnapshot now,
        out BotHorizonSnapshot sec1Ago,
        out BotHorizonSnapshot min1Ago,
        out BotHorizonSnapshot hour1Ago)
    {
        now = _latest;
        sec1Ago = ReadOldest(_secRing, _secHead, _secCount, _latest);
        min1Ago = ReadOldest(_minRing, _minHead, _minCount, _latest);
        hour1Ago = ReadOldest(_hourRing, _hourHead, _hourCount, _latest);
    }

    private static BotHorizonSnapshot ReadOldest(
        in BotHorizon60Ring ring,
        int head,
        int count,
        in BotHorizonSnapshot fallback)
    {
        if (count <= 0) return fallback;
        int idx = count < 60 ? 0 : head;
        return ring[idx];
    }
}
