using Chimera.Core.MathEngine;
using Xunit;

namespace Chimera.Tests;

/// <summary>The command line slider override <c>--slider=&lt;SliderIdName&gt;=&lt;value&gt;</c>.</summary>
public class SliderOverrideArgumentTests
{
    [Fact]
    public void ValidOverride_GivesTheSliderAndTheValue()
    {
        Assert.True(SliderOverrideArgument.TryParse("--slider=StreamingGenerationThreads=1", out var id, out float value, out string error), error);
        Assert.Equal(SliderId.StreamingGenerationThreads, id);
        Assert.Equal(1f, value);

        Assert.True(SliderOverrideArgument.TryParse("--slider=SoilBareRockBelowFreezing=7.5", out id, out value, out error), error);
        Assert.Equal(SliderId.SoilBareRockBelowFreezing, id);
        Assert.Equal(7.5f, value);
    }

    [Theory]
    [InlineData("--slider=NoSuchSlider=1")]
    [InlineData("--slider=707=1")] // a number is not a name
    [InlineData("--slider=streaminggenerationthreads=1")] // names are case sensitive
    [InlineData("--slider=StreamingGenerationThreads")]
    [InlineData("--slider=StreamingGenerationThreads=one")]
    public void UnknownNameOrBadFormat_IsRejected_WithAnErrorText(string argument)
    {
        Assert.False(SliderOverrideArgument.TryParse(argument, out _, out _, out string error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Theory]
    [InlineData("--slider=StreamingGenerationThreads=9")] // range 0 to 8
    [InlineData("--slider=StreamingGenerationThreads=-1")]
    [InlineData("--slider=TeleportPrewarmMaxFrameWaitMs=16.5")] // range 0 to 16
    public void ValueOutsideTheRange_IsRejected(string argument)
    {
        Assert.False(SliderOverrideArgument.TryParse(argument, out _, out _, out string error));
        Assert.Contains("outside the slider range", error);
    }
}
