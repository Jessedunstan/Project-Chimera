using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Core.Simulation;

/// <summary>
/// Unmanaged spatial-temporal flux categories shared across Chimera multi-physics and somatic engines.
/// </summary>
public enum CausalFluxKind : byte
{
    None = 0,
    Thermal = 1,
    HydrologyPressure = 2,
    StructuralCaveIn = 3,
    KineticShockwave = 4,
    SeismicStrain = 5,
    BioElectricSomatic = 6
}

/// <summary>
/// Fixed 32-byte unmanaged causal flux quantum emitted into <see cref="CausalFluxBus"/> (0B GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CausalFluxQuantum
{
    public Vector3 WorldPosition;
    public float Magnitude;
    public float RadiusMeters;
    public ulong EmittedTick;
    public CausalFluxKind Kind;
    public byte SourcePillarId;
    public ushort Reserved;

    public static CausalFluxQuantum Create(
        Vector3 worldPosition,
        float magnitude,
        float radiusMeters,
        ulong emittedTick,
        CausalFluxKind kind,
        byte sourcePillarId = 0)
    {
        return new CausalFluxQuantum
        {
            WorldPosition = worldPosition,
            Magnitude = magnitude,
            RadiusMeters = radiusMeters,
            EmittedTick = emittedTick,
            Kind = kind,
            SourcePillarId = sourcePillarId,
            Reserved = 0
        };
    }
}

/// <summary>
/// Preallocated 256-slot spatial-temporal flux ring buffer connecting siloed multi-physics
/// and closed-loop somatic agents with strictly 0-byte steady-state GC allocation.
/// </summary>
public sealed class CausalFluxBus
{
    public const int Capacity = 256;
    public const float DefaultHalfLifeTicks = 120.0f;

    private readonly CausalFluxQuantum[] _ring = new CausalFluxQuantum[Capacity];
    private int _head;
    private int _count;

    public int ActiveCount => _count;
    public ulong TotalEmittedCount { get; private set; }

    public void Clear()
    {
        Array.Clear(_ring);
        _head = 0;
        _count = 0;
        TotalEmittedCount = 0;
    }

    /// <summary>
    /// O(1) zero-allocation write into the fixed-size ring buffer.
    /// </summary>
    public void Emit(in CausalFluxQuantum quantum)
    {
        if (quantum.Kind == CausalFluxKind.None) return;
        if (!float.IsFinite(quantum.Magnitude) || quantum.Magnitude <= 0.0f) return;
        if (!float.IsFinite(quantum.RadiusMeters) || quantum.RadiusMeters <= 0.0f) return;
        if (!float.IsFinite(quantum.WorldPosition.X) ||
            !float.IsFinite(quantum.WorldPosition.Y) ||
            !float.IsFinite(quantum.WorldPosition.Z))
        {
            return;
        }

        _ring[_head] = quantum;
        _head = (_head + 1) & (Capacity - 1);
        if (_count < Capacity) _count++;
        TotalEmittedCount++;
    }

    /// <summary>
    /// Bounded O(Capacity) scan accumulating spatial-falloff and exponential tick-decayed flux.
    /// Pass <see cref="CausalFluxKind.None"/> to aggregate across all active flux kinds.
    /// </summary>
    public float Sample(
        Vector3 queryPos,
        CausalFluxKind kindFilter,
        ulong currentTick,
        float halfLifeTicks = DefaultHalfLifeTicks)
    {
        return SampleWithDominant(queryPos, kindFilter, currentTick, out _, out _, halfLifeTicks);
    }

    /// <summary>
    /// Any-kind convenience overload equivalent to passing <see cref="CausalFluxKind.None"/>.
    /// </summary>
    public float Sample(
        Vector3 queryPos,
        ulong currentTick,
        float halfLifeTicks = DefaultHalfLifeTicks)
    {
        return SampleWithDominant(queryPos, CausalFluxKind.None, currentTick, out _, out _, halfLifeTicks);
    }

    /// <summary>
    /// Any-kind convenience helper equivalent to passing <see cref="CausalFluxKind.None"/>.
    /// </summary>
    public float SampleAny(
        Vector3 queryPos,
        ulong currentTick,
        float halfLifeTicks = DefaultHalfLifeTicks)
    {
        return SampleWithDominant(queryPos, CausalFluxKind.None, currentTick, out _, out _, halfLifeTicks);
    }

    /// <summary>
    /// Bounded ring scan returning total flux density alongside the strongest contributing quantum source.
    /// </summary>
    public float SampleWithDominant(
        Vector3 queryPos,
        CausalFluxKind kindFilter,
        ulong currentTick,
        out CausalFluxKind dominantKind,
        out Vector3 dominantSourcePos,
        float halfLifeTicks = DefaultHalfLifeTicks)
    {
        dominantKind = CausalFluxKind.None;
        dominantSourcePos = Vector3.Zero;

        if (_count <= 0) return 0.0f;
        if (!float.IsFinite(queryPos.X) || !float.IsFinite(queryPos.Y) || !float.IsFinite(queryPos.Z))
        {
            return 0.0f;
        }

        float effHalfLife = (float.IsFinite(halfLifeTicks) && halfLifeTicks > 0.001f)
            ? halfLifeTicks
            : DefaultHalfLifeTicks;

        float total = 0.0f;
        float bestContrib = 0.0f;

        for (int i = 0; i < _count; i++)
        {
            ref readonly var q = ref _ring[i];
            if (q.Kind == CausalFluxKind.None) continue;
            if (kindFilter != CausalFluxKind.None && q.Kind != kindFilter) continue;
            if (q.EmittedTick > currentTick) continue;
            if (q.RadiusMeters <= 0.0f || q.Magnitude <= 0.0f) continue;

            float distSq = Vector3.DistanceSquared(queryPos, q.WorldPosition);
            float rSq = q.RadiusMeters * q.RadiusMeters;
            if (distSq >= rSq) continue;

            float dist = MathF.Sqrt(distSq);
            float spatial = 1.0f - (dist / q.RadiusMeters);
            float ageTicks = (float)(currentTick - q.EmittedTick);
            float decay = MathF.Exp(-ageTicks / effHalfLife);
            float contrib = q.Magnitude * spatial * decay;
            if (!float.IsFinite(contrib) || contrib <= 0.0f) continue;

            total += contrib;
            if (contrib > bestContrib)
            {
                bestContrib = contrib;
                dominantKind = q.Kind;
                dominantSourcePos = q.WorldPosition;
            }
        }

        return float.IsFinite(total) ? total : 0.0f;
    }

    /// <summary>
    /// Copies up to <paramref name="destination"/> length of active ring entries (most recent first, 0B GC).
    /// </summary>
    public int CopyRecent(Span<CausalFluxQuantum> destination)
    {
        int n = Math.Min(_count, destination.Length);
        for (int i = 0; i < n; i++)
        {
            int idx = (_head - 1 - i + Capacity) & (Capacity - 1);
            destination[i] = _ring[idx];
        }
        return n;
    }
}
