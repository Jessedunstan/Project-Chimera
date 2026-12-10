using System;
using Chimera.Core.Macro.Hydrology;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Lateral flow must not depend on the loop order. Before the fix, live depths in an x-then-z loop let water run on
/// toward +x and +z in one step, so pools came to rest with a slope and a build turned by 180 degrees behaved differently.
/// The flow rate slider must also change the time to rest across its whole range (0.1x to 2.1x).
/// </summary>
public class HydrologyLateralFlowSymmetryTests
{
    // A flat pool: solid floor at y = 0, water at y = 1. The box bounds are the walls.
    private static DfSubterraneanHydrologyEngine CreatePool(byte[,] depths)
    {
        int sx = depths.GetLength(0), sz = depths.GetLength(1);
        var hydrology = new DfSubterraneanHydrologyEngine(sx, 3, sz);
        for (int x = 0; x < sx; x++)
        {
            for (int z = 0; z < sz; z++)
            {
                hydrology.SetSolid(x, 0, z, isSolid: true);
                hydrology.GetCell(x, 1, z).WaterDepth = depths[x, z];
            }
        }
        return hydrology;
    }

    private static byte[,] Depths(DfSubterraneanHydrologyEngine hydrology)
    {
        var result = new byte[hydrology.SizeX, hydrology.SizeZ];
        for (int x = 0; x < hydrology.SizeX; x++)
            for (int z = 0; z < hydrology.SizeZ; z++)
                result[x, z] = hydrology.GetCell(x, 1, z).WaterDepth;
        return result;
    }

    private static int Total(byte[,] depths)
    {
        int total = 0;
        foreach (byte d in depths) total += d;
        return total;
    }

    private const int QuietStepsForRest = 30; // a slow flow rate runs a lateral pass only in some steps

    /// <summary>Steps until the depths do not change for <see cref="QuietStepsForRest"/> steps. Returns the step of the last change.</summary>
    private static int StepsToRest(DfSubterraneanHydrologyEngine hydrology, int maxSteps = 1000)
    {
        ulong tick = 0;
        int lastChange = 0;
        for (int i = 1; i <= maxSteps; i++)
        {
            var before = Depths(hydrology);
            hydrology.Step(tick += 6);
            var after = Depths(hydrology);
            bool same = true;
            foreach (var (a, b) in Pairs(before, after)) same &= a == b;
            if (!same) lastChange = i;
            if (i - lastChange >= QuietStepsForRest) return lastChange;
        }
        throw new InvalidOperationException($"The water did not come to rest in {maxSteps} steps.");
    }

    private static System.Collections.Generic.IEnumerable<(byte, byte)> Pairs(byte[,] a, byte[,] b)
    {
        for (int x = 0; x < a.GetLength(0); x++)
            for (int z = 0; z < a.GetLength(1); z++)
                yield return (a[x, z], b[x, z]);
    }

    [Fact]
    public void SymmetricChannel_ComesToASymmetricLevelRest()
    {
        var hydrology = CreatePool(new byte[,] { { 0 }, { 6 }, { 0 } });

        StepsToRest(hydrology);

        var rest = Depths(hydrology);
        Assert.Equal(new byte[,] { { 2 }, { 2 }, { 2 } }, rest);
    }

    [Fact]
    public void MirroredLayouts_GiveMirroredResults_AndKeepTheVolume()
    {
        // An uneven start: a full corner, a dry trench and a small heap.
        var start = new byte[,]
        {
            { 7, 7, 3, 0, 0, 1 },
            { 7, 6, 0, 0, 2, 0 },
            { 5, 0, 0, 4, 0, 0 },
            { 0, 0, 1, 0, 0, 7 },
            { 2, 0, 0, 0, 6, 7 },
        };
        int sx = start.GetLength(0), sz = start.GetLength(1);
        var mirrorX = new byte[sx, sz];
        var mirrorZ = new byte[sx, sz];
        for (int x = 0; x < sx; x++)
            for (int z = 0; z < sz; z++)
            {
                mirrorX[sx - 1 - x, z] = start[x, z];
                mirrorZ[x, sz - 1 - z] = start[x, z];
            }

        var original = CreatePool(start);
        var flippedX = CreatePool(mirrorX);
        var flippedZ = CreatePool(mirrorZ);
        ulong tick = 0;
        for (int step = 0; step < 60; step++)
        {
            tick += 6;
            original.Step(tick);
            flippedX.Step(tick);
            flippedZ.Step(tick);

            var a = Depths(original);
            var bx = Depths(flippedX);
            var bz = Depths(flippedZ);
            for (int x = 0; x < sx; x++)
                for (int z = 0; z < sz; z++)
                {
                    Assert.Equal(a[x, z], bx[sx - 1 - x, z]);
                    Assert.Equal(a[x, z], bz[x, sz - 1 - z]);
                }
            Assert.Equal(Total(start), Total(a));
        }
    }

    [Fact]
    public void LongCanal_TheRestDoesNotDependOnTheDirection()
    {
        // The same canal filled from the -x end and from the +x end. Depths are whole steps, so a thin film rests with
        // steps of 1; the rest must be the mirror image, with no slope that always rises toward +x.
        var fromMinusX = new byte[16, 1];
        var fromPlusX = new byte[16, 1];
        for (int x = 0; x < 4; x++)
        {
            fromMinusX[x, 0] = 7;
            fromPlusX[15 - x, 0] = 7;
        }
        var a = CreatePool(fromMinusX);
        var b = CreatePool(fromPlusX);

        StepsToRest(a);
        StepsToRest(b);

        var restA = Depths(a);
        var restB = Depths(b);
        Assert.Equal(Total(fromMinusX), Total(restA));
        for (int x = 0; x < 16; x++)
        {
            Assert.Equal(restA[x, 0], restB[15 - x, 0]);
            if (x > 0) Assert.InRange(restA[x, 0] - restA[x - 1, 0], -1, 1);
        }
    }

    [Fact]
    public void FlowRateSlider_ChangesTheTimeToRest_AcrossTheWholeRange()
    {
        float[] rates = { 0.1f, 0.6f, 1.1f, 1.6f, 2.1f }; // DfSliderDefinitions maps the slider to 0.1x .. 2.1x
        var steps = new int[rates.Length];
        for (int i = 0; i < rates.Length; i++)
        {
            var start = new byte[24, 1];
            for (int x = 0; x < 6; x++) start[x, 0] = 7;
            var hydrology = CreatePool(start);
            hydrology.FlowRateMultiplier = rates[i];
            steps[i] = StepsToRest(hydrology);
        }

        for (int i = 1; i < rates.Length; i++)
        {
            Assert.True(steps[i] < steps[i - 1], $"rate {rates[i]}: {steps[i]} steps to rest, rate {rates[i - 1]}: {steps[i - 1]} steps ({string.Join(", ", steps)})");
        }
    }

    [Fact]
    public void LateralFlow_ZeroGCAllocationsInSteadyState()
    {
        var hydrology = CreatePool(new byte[,] { { 7, 0, 0, 0 }, { 0, 0, 0, 0 }, { 0, 0, 0, 7 } });
        hydrology.FlowRateMultiplier = 2.1f;
        hydrology.Step(6);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 2; i < 50; i++) hydrology.Step((ulong)(i * 6));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }
}
