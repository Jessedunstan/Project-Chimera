namespace Chimera.Tests;

using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Presentation;
using Xunit;

public class CreatureRenderProjectionTests
{
    [Fact]
    public void CreatureRenderProjector_Project_SkipsDeadAgents()
    {
        var agents = new CreatureAgent[3];

        agents[0] = new CreatureAgent
        {
            EntityId = 1,
            IsAlive = true,
            Position = new Vector3(10f, 0f, 10f),
            BodySizeSlider = 1.0f,
            BaseColorRgb = new Vector3(1f, 0f, 0f)
        };

        // Dead agent
        agents[1] = new CreatureAgent
        {
            EntityId = 2,
            IsAlive = false,
            Position = new Vector3(20f, 0f, 20f),
            BodySizeSlider = 1.0f
        };

        agents[2] = new CreatureAgent
        {
            EntityId = 3,
            IsAlive = true,
            Position = new Vector3(30f, 0f, 30f),
            BodySizeSlider = 2.0f,
            BaseColorRgb = new Vector3(0f, 1f, 0f)
        };

        Span<PawnRenderState> output = stackalloc PawnRenderState[4];
        CreatureRenderProjector.Project(agents, output, out int written);

        Assert.Equal(2, written);
        Assert.Equal(1UL, output[0].EntityId);
        Assert.Equal(3UL, output[1].EntityId);
        Assert.Equal(new Vector3(10f, 0f, 10f), output[0].Position);
        Assert.Equal(new Vector3(30f, 0f, 30f), output[1].Position);
    }

    [Fact]
    public void CreatureRenderProjector_BodySize_VisualScaleClamped()
    {
        var smallAgent = new CreatureAgent { EntityId = 1, IsAlive = true, BodySizeSlider = 0.01f };
        var largeAgent = new CreatureAgent { EntityId = 2, IsAlive = true, BodySizeSlider = 100.0f };

        PawnRenderState pSmall = CreatureRenderProjector.ProjectAgent(smallAgent);
        PawnRenderState pLarge = CreatureRenderProjector.ProjectAgent(largeAgent);

        Assert.Equal(CreatureRenderProjector.MinBodySize, pSmall.Scale.X);
        Assert.Equal(CreatureRenderProjector.MaxBodySize, pLarge.Scale.X);
    }

    [Fact]
    public void CreatureRenderProjector_PawnMoodAndStress_ProjectCorrectly()
    {
        // RimWorld Pawn with low mood
        var pawn = new CreatureAgent
        {
            EntityId = 10,
            IsAlive = true,
            IsPawn = true,
            Mood = 0.25f,
            IsInMentalBreak = true
        };

        PawnRenderState renderPawn = CreatureRenderProjector.ProjectAgent(pawn);
        Assert.Equal(0.75f, renderPawn.StressLevel, 3);
        Assert.True(renderPawn.IsInMentalBreak);

        // Creature with fear
        var creature = new CreatureAgent
        {
            EntityId = 20,
            IsAlive = true,
            IsPawn = false,
            Fear = 0.65f
        };

        PawnRenderState renderCreature = CreatureRenderProjector.ProjectAgent(creature);
        Assert.Equal(0.65f, renderCreature.StressLevel, 3);
        Assert.False(renderCreature.IsInMentalBreak);
    }

    [Fact]
    public void CreatureRenderProjector_ProjectEnvironment_TracksEnvironmentalCycle()
    {
        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);

        // Initial calm phase
        var envCalm = CreatureRenderProjector.ProjectEnvironment(cycle);
        Assert.False(envCalm.LethalCrushingRainActive);
        Assert.Equal(0.0f, envCalm.RainIntensity);
        Assert.True(envCalm.HazardTimeRemainingSeconds > 400);

        // Advance to lethal crushing rain phase
        // CycleDuration (400) + FloodOnset (30) = 430 seconds
        for (ulong s = 1; s <= 440; s++)
        {
            cycle.StepSimulationTick(s);
        }

        var envLethal = CreatureRenderProjector.ProjectEnvironment(cycle);
        Assert.True(envLethal.LethalCrushingRainActive);
        Assert.True(envLethal.RainIntensity >= 1.0f);
        Assert.Equal((byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.Rain, envLethal.PrecipitationType);
        Assert.Equal(0.0f, envLethal.HazardTimeRemainingSeconds);
    }

    [Fact]
    public void CreatureRenderProjector_ProjectEnvironment_WithCalmWeatherEngine_ForcesRainDuringLethalDownpour()
    {
        var cycle = new EnvironmentalHazardCycle(cycleDurationSeconds: 400);
        var weatherEngine = new Chimera.Core.Macro.Atmosphere.DfAtmosphericWeatherEngine(16, 16);

        // Advance cycle to lethal crushing downpour
        for (ulong s = 1; s <= 440; s++)
        {
            cycle.StepSimulationTick(s);
        }

        // Even if cell (8, 8) has PrecipitationType.None, lethal downpour must guarantee Rain and intensity >= 1.0
        var env = CreatureRenderProjector.ProjectEnvironment(cycle, weatherEngine, sampleX: 8, sampleZ: 8);
        Assert.True(env.LethalCrushingRainActive);
        Assert.Equal((byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.Rain, env.PrecipitationType);
        Assert.True(env.RainIntensity >= 1.0f);
    }
}
