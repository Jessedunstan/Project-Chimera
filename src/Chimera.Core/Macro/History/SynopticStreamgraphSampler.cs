using System;

namespace Chimera.Core.Macro.History;

/// <summary>
/// High-performance zero-allocation sampler for Sparks Synoptic Streamgraphs and historical event timelines.
/// Implements continuous Hermite cubic spline interpolation across civilizational bands,
/// baseline centering, and O(log N) temporal event slicing.
/// </summary>
public static class SynopticStreamgraphSampler
{
    public const int FactionCount = 4;
    public const int FactionDwarves = 0;
    public const int FactionElves = 1;
    public const int FactionGoblins = 2;
    public const int FactionHumans = 3;

    /// <summary>
    /// Evaluates continuous streamgraph ribbon boundary coordinates at an arbitrary tick.
    /// Y coordinates span [-0.5f, +0.5f] with baseline centered around zero.
    /// </summary>
    public static void SampleRibbonBands(
        long worldTick,
        ReadOnlySpan<SynopticStreamSample> samples,
        out float dwarvenY0, out float dwarvenY1,
        out float elvenY0, out float elvenY1,
        out float goblinY0, out float goblinY1,
        out float humanY0, out float humanY1)
    {
        if (samples.Length == 0)
        {
            dwarvenY0 = -0.50f; dwarvenY1 = -0.25f;
            elvenY0   = -0.25f; elvenY1   =  0.00f;
            goblinY0  =  0.00f; goblinY1  =  0.25f;
            humanY0   =  0.25f; humanY1   =  0.50f;
            return;
        }

        if (worldTick <= samples[0].WorldTick || samples.Length == 1)
        {
            var s = samples[0];
            AssignBands(s.DwarvenShare, s.ElvenShare, s.GoblinShare, s.HumanShare,
                out dwarvenY0, out dwarvenY1, out elvenY0, out elvenY1, out goblinY0, out goblinY1, out humanY0, out humanY1);
            return;
        }

        if (worldTick >= samples[^1].WorldTick)
        {
            var s = samples[^1];
            AssignBands(s.DwarvenShare, s.ElvenShare, s.GoblinShare, s.HumanShare,
                out dwarvenY0, out dwarvenY1, out elvenY0, out elvenY1, out goblinY0, out goblinY1, out humanY0, out humanY1);
            return;
        }

        // Binary search bounding interval
        int low = 0;
        int high = samples.Length - 1;
        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            if (samples[mid].WorldTick <= worldTick)
                low = mid + 1;
            else
                high = mid - 1;
        }

        int idx0 = Math.Max(0, high);
        int idx1 = Math.Min(samples.Length - 1, idx0 + 1);

        ref readonly var s0 = ref samples[idx0];
        ref readonly var s1 = ref samples[idx1];

        long spanTicks = s1.WorldTick - s0.WorldTick;
        float t = (spanTicks > 0) ? (float)(worldTick - s0.WorldTick) / spanTicks : 0.0f;
        t = Math.Clamp(t, 0.0f, 1.0f);

        // Smoothstep Hermite blend: 3t^2 - 2t^3
        float smoothT = t * t * (3.0f - 2.0f * t);

        float dw = MathF.Max(0.01f, s0.DwarvenShare + (s1.DwarvenShare - s0.DwarvenShare) * smoothT);
        float el = MathF.Max(0.01f, s0.ElvenShare   + (s1.ElvenShare   - s0.ElvenShare)   * smoothT);
        float gb = MathF.Max(0.01f, s0.GoblinShare  + (s1.GoblinShare  - s0.GoblinShare)  * smoothT);
        float hm = MathF.Max(0.01f, s0.HumanShare   + (s1.HumanShare   - s0.HumanShare)   * smoothT);

        float sum = dw + el + gb + hm;
        float inv = 1.0f / sum;
        dw *= inv;
        el *= inv;
        gb *= inv;
        hm = 1.0f - (dw + el + gb);

        AssignBands(dw, el, gb, hm,
            out dwarvenY0, out dwarvenY1, out elvenY0, out elvenY1, out goblinY0, out goblinY1, out humanY0, out humanY1);
    }

    private static void AssignBands(
        float dw, float el, float gb, float hm,
        out float dw0, out float dw1,
        out float el0, out float el1,
        out float gb0, out float gb1,
        out float hm0, out float hm1)
    {
        // Centered streamgraph: baseline = -0.5
        dw0 = -0.50f;
        dw1 = dw0 + dw;

        el0 = dw1;
        el1 = el0 + el;

        gb0 = el1;
        gb1 = gb0 + gb;

        hm0 = gb1;
        hm1 = hm0 + hm;
    }

    /// <summary>
    /// Slices an unmanaged chronicle event array by tick range in O(log N) time with 0 allocations.
    /// </summary>
    public static void FindEventRange(
        ReadOnlySpan<HistoricalEvent> events,
        long startTick,
        long endTick,
        out int startIndex,
        out int count)
    {
        startIndex = 0;
        count = 0;

        if (events.Length == 0 || startTick > endTick)
            return;

        // Binary search for first event >= startTick
        int low = 0;
        int high = events.Length - 1;
        int first = events.Length;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            if (events[mid].WorldTick >= startTick)
            {
                first = mid;
                high = mid - 1;
            }
            else
            {
                low = mid + 1;
            }
        }

        if (first >= events.Length || events[first].WorldTick > endTick)
            return;

        // Binary search for last event <= endTick
        low = first;
        high = events.Length - 1;
        int last = first;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            if (events[mid].WorldTick <= endTick)
            {
                last = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        startIndex = first;
        count = (last - first) + 1;
    }
}
