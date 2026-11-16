using System.Runtime.InteropServices;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests.Micro;

public class DwarfGeneticsAndSomaticSliderTests
{
    [Fact]
    public void DwarfGenome_MustBeUnmanagedAndExactStructSize()
    {
        // 16 bytes bio + 20 bytes social + 16 bytes mutability/lineage = 52 bytes
        Assert.Equal(52, Marshal.SizeOf<DwarfGenome>());
    }

    [Fact]
    public void SomaticPolarSliderVector_MustBeUnmanagedAndExactStructSize()
    {
        // 5 * 4 bytes + 4 bytes padding = 24 bytes
        Assert.Equal(24, Marshal.SizeOf<SomaticPolarSliderVector>());
    }

    [Fact]
    public void DwarfGenome_Recombine_IncrementsGenerationAndBindsLineage()
    {
        var parentA = DwarfGenome.CreateDefault(1001UL);
        var parentB = DwarfGenome.CreateDefault(2002UL);
        parentA.GenerationIndex = 1;
        parentB.GenerationIndex = 2;

        var child = DwarfGenome.Recombine(parentA, parentB, 42UL);

        Assert.Equal(3u, child.GenerationIndex);
        Assert.NotEqual(parentA.LineageHash, child.LineageHash);
        Assert.NotEqual(parentB.LineageHash, child.LineageHash);
        Assert.InRange(child.PainSensitivity, 0.1f, 3.0f);
        Assert.InRange(child.MetabolicRate, 0.5f, 2.5f);
        Assert.InRange(child.SocialMimicryDrive, 0.0f, 1.0f);
    }

    [Fact]
    public void SomaticPolarSliderVector_DiscomfortCalculation_ReflectsHomeostaticDeviation()
    {
        var current = new SomaticPolarSliderVector
        {
            FlowVsFriction = -0.8f, // Muddy trap
            SafetyVsLethality = -0.5f, // Dangerous area
            NoveltyVsStagnation = 0.0f,
            EnergyVsDepletion = 0.2f, // Starving
            SpatialVsClaustrophobia = -0.7f // Cramped crawlway
        };

        var setpoint = new SomaticPolarSliderVector
        {
            FlowVsFriction = 0.5f,
            SafetyVsLethality = 0.8f,
            NoveltyVsStagnation = 0.2f,
            EnergyVsDepletion = 1.0f,
            SpatialVsClaustrophobia = 0.5f
        };

        var weights = new SomaticPolarSliderVector
        {
            FlowVsFriction = 1.0f,
            SafetyVsLethality = 2.0f,
            NoveltyVsStagnation = 0.5f,
            EnergyVsDepletion = 1.5f,
            SpatialVsClaustrophobia = 1.0f
        };

        float discomfort = current.ComputeDiscomfort(setpoint, weights, power: 1.0f);
        Assert.True(discomfort > 0f);

        // Optimal state has zero discomfort
        float zeroDiscomfort = setpoint.ComputeDiscomfort(setpoint, weights, power: 1.0f);
        Assert.Equal(0.0f, zeroDiscomfort);
    }

    [Fact]
    public void DecayingCarrot_EvaluatesExponentialRewardDecay()
    {
        float immediate = SomaticPolarSliderVector.EvaluateDecayingCarrot(0f, 5.0f, 0.05f);
        float after10s = SomaticPolarSliderVector.EvaluateDecayingCarrot(10f, 5.0f, 0.05f);
        float after60s = SomaticPolarSliderVector.EvaluateDecayingCarrot(60f, 5.0f, 0.05f);

        Assert.Equal(5.0f, immediate);
        Assert.True(after10s < immediate);
        Assert.True(after60s < after10s);
        Assert.True(after60s >= 0.0f);
    }
}
