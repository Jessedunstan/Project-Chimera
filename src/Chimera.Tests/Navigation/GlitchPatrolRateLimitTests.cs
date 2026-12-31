using System;
using Chimera.Core.Navigation;
using Xunit;

namespace Chimera.Tests.Navigation;

public sealed class GlitchPatrolRateLimitTests
{
    private const ulong WindowTicks = (ulong)GlitchPatrolBotEngine.CaptureWindowSeconds * 60UL; // 1800 * 60 = 108,000

    [Fact]
    public void TryAcquireCaptureSlot_AllowsFiveInWindow_DeniesSixth_AllowsAfterWindowSlides()
    {
        var engine = new GlitchPatrolBotEngine();

        Assert.Equal(5, GlitchPatrolBotEngine.MaxCapturesPer30Min);
        Assert.Equal(1800, GlitchPatrolBotEngine.CaptureWindowSeconds);
        Assert.Equal(108_000UL, WindowTicks);

        // 5 captures within the 30-minute window are all allowed
        Assert.True(engine.TryAcquireCaptureSlot(100UL));
        Assert.True(engine.TryAcquireCaptureSlot(200UL));
        Assert.True(engine.TryAcquireCaptureSlot(300UL));
        Assert.True(engine.TryAcquireCaptureSlot(400UL));
        Assert.True(engine.TryAcquireCaptureSlot(500UL));

        // 6th capture before oldest (100) + 1800*60 expires must be denied
        Assert.False(engine.TryAcquireCaptureSlot(501UL));
        Assert.False(engine.TryAcquireCaptureSlot(100UL + WindowTicks - 1UL));

        // Exactly at oldest + 1800*60 ticks, the oldest slot expires and 1 new capture is allowed
        Assert.True(engine.TryAcquireCaptureSlot(100UL + WindowTicks));

        // Next capture before second-oldest (200) + 1800*60 expires must be denied again
        Assert.False(engine.TryAcquireCaptureSlot(200UL + WindowTicks - 1UL));
        Assert.True(engine.TryAcquireCaptureSlot(200UL + WindowTicks));
    }

    [Fact]
    public void ClearAnomalies_DoesNotResetCaptureRateLimiter()
    {
        var engine = new GlitchPatrolBotEngine();

        for (int i = 0; i < GlitchPatrolBotEngine.MaxCapturesPer30Min; i++)
        {
            Assert.True(engine.TryAcquireCaptureSlot(1_000UL + (ulong)i * 60UL));
        }

        Assert.False(engine.TryAcquireCaptureSlot(2_000UL));

        engine.ClearAnomalies();

        // Rate limiter must still deny inside the active window after ClearAnomalies()
        Assert.False(engine.TryAcquireCaptureSlot(2_001UL));

        // And still resumes only once the oldest slot ages out after 1800*60 ticks
        Assert.True(engine.TryAcquireCaptureSlot(1_000UL + WindowTicks));
    }

    [Fact]
    public void TryAcquireCaptureSlot_ZeroHeapAllocation()
    {
        var engine = new GlitchPatrolBotEngine();
        _ = engine.TryAcquireCaptureSlot(0UL);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong i = 1; i <= 1000; i++)
        {
            _ = engine.TryAcquireCaptureSlot(i * 10_000UL);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
    }
}
