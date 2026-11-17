using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Social;
using Xunit;

namespace Chimera.Tests.Micro;

public class ElderTeachingMechanicsTests
{
    [Fact]
    public void ElderTeachingState_MustBeUnmanagedAndExactStructSize()
    {
        // 4*4B floats (16B) + 1*4B uint (4B) + 2*1B bytes (2B) + 1*2B ushort (2B) = 24 bytes -> packed 4 = 24 bytes
        Assert.Equal(24, Marshal.SizeOf<ElderTeachingState>());
    }

    [Fact]
    public void ElderTeaching_DepletesCognitiveEnergy_AndStopsAtExhaustion()
    {
        var genome = DwarfGenome.CreateDefault();
        genome.TeachingJoyBonus = 0.20f; // Low joy dwarf stops at higher energy
        genome.MetabolicRate = 1.5f;

        var state = ElderTeachingState.CreateDefault();
        state.StartLesson();
        Assert.Equal((byte)1, state.IsActivelyTeaching);

        // Run simulation ticks until exhaustion halts the lesson
        for (int tick = 0; tick < 1800; tick++)
        {
            state.StepTeachingSession(in genome, 1.0f / 60.0f, studentEngagement: 0.8f);
            if (state.IsActivelyTeaching == 0) break;
        }

        Assert.Equal((byte)0, state.IsActivelyTeaching);
        Assert.Equal((byte)1, state.FatigueHaltTriggered);
        Assert.True(state.CognitiveEnergy < 0.25f);
        Assert.Equal(1u, state.TotalLessonsDelivered);
        Assert.True(state.CumulativeJoyAccumulator > 0f);
    }

    [Fact]
    public void HighJoyElder_PersistsLongerAndBuildsTeachingHabit()
    {
        var lowJoyGenome = DwarfGenome.CreateDefault();
        lowJoyGenome.TeachingJoyBonus = 0.10f;

        var highJoyGenome = DwarfGenome.CreateDefault();
        highJoyGenome.TeachingJoyBonus = 0.95f; // Passionate teacher

        var lowJoyState = ElderTeachingState.CreateDefault();
        lowJoyState.StartLesson();

        var highJoyState = ElderTeachingState.CreateDefault();
        highJoyState.StartLesson();

        for (int tick = 0; tick < 1200; tick++)
        {
            if (lowJoyState.IsActivelyTeaching == 1)
                lowJoyState.StepTeachingSession(in lowJoyGenome, 1.0f / 60.0f);

            if (highJoyState.IsActivelyTeaching == 1)
                highJoyState.StepTeachingSession(in highJoyGenome, 1.0f / 60.0f);
        }

        // Passionate elder accumulates significantly higher joy and ingrained habit
        Assert.True(highJoyState.CumulativeJoyAccumulator > lowJoyState.CumulativeJoyAccumulator * 3.0f);
        Assert.True(highJoyState.TeachingHabitStrength > lowJoyState.TeachingHabitStrength * 3.0f);
        // High joy elder pushes through fatigue to lower energy thresholds
        Assert.True(highJoyState.CognitiveEnergy < lowJoyState.CognitiveEnergy);
    }
}
