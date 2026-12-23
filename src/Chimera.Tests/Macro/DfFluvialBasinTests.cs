using Chimera.Core.Macro.Hydrology;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfFluvialBasinTests
{
    [Fact]
    public void ComputeDrainageBasins_RoutesDownhillAndFlagsRiverChannels()
    {
        var basin = new DfFluvialBasinEngine(16, 16);
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                // Funnel terrain sloping toward center column x=8 and south z=15
                float dx = System.MathF.Abs(x - 8);
                basin.GetCell(x, z).Elevation = (15 - z) * 4.0f + dx * 3.0f;
            }
        }

        basin.ComputeDrainageBasins(basinThresholdSliderVal: 0.25f);

        float maxFlow = 0f;
        int riverCount = 0;
        for (int z = 0; z < 16; z++)
        {
            for (int x = 0; x < 16; x++)
            {
                ref readonly var c = ref basin.GetCell(x, z);
                if (c.FlowAccumulation > maxFlow) maxFlow = c.FlowAccumulation;
                if (c.IsRiver) riverCount++;
            }
        }

        Assert.True(maxFlow > 10.0f);
        Assert.True(riverCount > 0);

        float beforeElev = basin.GetCell(8, 14).Elevation;
        basin.StepErosion(erosionSliderVal: 0.8f, dtYears: 500.0f);
        Assert.True(basin.GetCell(8, 14).ChannelDepth > 0.0f);
        Assert.True(basin.GetCell(8, 14).Elevation < beforeElev);
    }
}
