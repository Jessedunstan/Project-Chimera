using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Chimera.Core.Logistics;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class ColonistLogisticsTests
{
    [Fact]
    public void ColonistSomaticTensor_Exact32ByteUnmanagedLayout()
    {
        Assert.Equal(32, Marshal.SizeOf<ColonistSomaticTensor>());
    }

    [Fact]
    public void UtilityGradientDescent_CriticalThirstOverridesRoutineCrafting()
    {
        var engine = new ColonistLogisticsEngine(colonistCount: 4);
        ref var col = ref engine.GetColonist(0);
        col.Somatic = ColonistSomaticTensor.CreateHealthy();
        col.Somatic.CraftAffiliation = 0.70f;
        col.Somatic.Thirst = 0.95f; // Urgent dehydration

        ColonistUtilityAction action = engine.EvaluateOptimalAction(ref col, out _, out _);
        Assert.Equal(ColonistUtilityAction.DrinkWater, action);
    }

    [Fact]
    public void PhysicalHauling_MassBurdenSlowsBareHands_WheelbarrowAndMinecartMitigate()
    {
        var bareHands = new HaulPayloadRecord { CarriedMassKg = 75.0f, TransportAssistMode = 0, ActiveFlag = 1 };
        var wheelbarrow = new HaulPayloadRecord { CarriedMassKg = 75.0f, TransportAssistMode = 1, ActiveFlag = 1 };
        var minecart = new HaulPayloadRecord { CarriedMassKg = 75.0f, TransportAssistMode = 2, ActiveFlag = 1 };

        float vBare = ColonistLogisticsEngine.EvaluateEffectiveWalkSpeed(4.0f, 75.0f, in bareHands);
        float vWheel = ColonistLogisticsEngine.EvaluateEffectiveWalkSpeed(4.0f, 75.0f, in wheelbarrow);
        float vCart = ColonistLogisticsEngine.EvaluateEffectiveWalkSpeed(4.0f, 75.0f, in minecart);

        // Bare hands carrying equal body mass (75kg on 75kg body) halves walk speed exactly: 4.0 * 75/150 = 2.0 m/s
        Assert.Equal(2.0f, vBare, precision: 3);
        Assert.True(vWheel > vBare * 1.6f, $"Wheelbarrow ({vWheel}) must dramatically outperform bare-hand carry ({vBare})");
        Assert.True(vCart > vWheel, $"Minecart rail ({vCart}) must outperform wheelbarrow ({vWheel})");
    }

    [Fact]
    public void StockpileReservationPool_AtomicBitmaskPreventsDoubleBooking()
    {
        var pool = new StockpileReservationPool(128);

        Assert.True(pool.TryReserveBin(42));
        Assert.False(pool.TryReserveBin(42), "Second colonist must NOT double-book already reserved bin 42");
        Assert.True(pool.IsReserved(42));
        Assert.Equal(1, pool.CountReserved());

        pool.ReleaseBin(42);
        Assert.False(pool.IsReserved(42));
        Assert.True(pool.TryReserveBin(42), "Released bin must become immediately reservable again");
    }

    [Fact]
    public void ColonistLogistics_256ConcurrentColonists_ZeroAllocAndSubFrameBudget()
    {
        var engine = new ColonistLogisticsEngine(colonistCount: 256, stockpileCapacity: 256);

        // Warm up JIT
        for (ulong t = 0; t < 120; t++)
        {
            engine.StepMicroTick(t);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        const int ticks = 600; // 10 full seconds at 60Hz
        for (ulong t = 120; t < 120 + ticks; t++)
        {
            engine.StepMicroTick(t);
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);

        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;
        double avgMsPerTick = elapsedMs / ticks;
        Assert.True(avgMsPerTick < 0.40, $"256-colonist logistics must stay under 0.40ms/tick (got {avgMsPerTick:F4}ms)");
    }
}
