using System;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>The stair head-room carve never cuts a deck, a talan or a lantern of another job.</summary>
public sealed class ElvenStairConflictTests
{
    private readonly ITestOutputHelper _output;

    public ElvenStairConflictTests(ITestOutputHelper output) => _output = output;

    /// <summary>A heart tree with a neighbour on each of its four sides, so bridge decks leave it on all sides.</summary>
    private static GiantRedwoodSite[] CrossGrove(int spacing) => new[]
    {
        new GiantRedwoodSite(200, 64, 200, 92),
        new GiantRedwoodSite(200 + spacing, 64, 200, 84),
        new GiantRedwoodSite(200 - spacing, 64, 200, 84),
        new GiantRedwoodSite(200, 64, 200 + spacing, 84),
        new GiantRedwoodSite(200, 64, 200 - spacing, 84)
    };

    [Theory]
    [InlineData(24, 3.0f)]
    [InlineData(30, 3.0f)]
    [InlineData(24, 6.0f)]
    public void StairCarve_NeverCutsAPlannedFill_AndAFullyBlockedTreeGetsNoStair(int spacing, float talanWidth)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenTalanWidth, talanWidth);
        GiantRedwoodSite[] grove = CrossGrove(spacing);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        _output.WriteLine($"Spacing {spacing}, talan width {talanWidth}: heart {settlement.HeartTreeIndex}, nav edges {settlement.EdgeCount}, stair job {settlement.StairJob}, best conflicts {settlement.StairConflicts}.");

        if (settlement.StairConflicts > 0)
        {
            Assert.Equal(-1, settlement.StairJob);
            Assert.Equal(0, settlement.StairStepCount);
            Assert.Equal(-1, settlement.StairGroundNode);
            Assert.True(settlement.IsPlanTruncated);
            return;
        }

        // A stair was planned: none of its head-room carves hits a fill of another job.
        Assert.True(settlement.StairJob >= 0);
        ElvenGrowthJob stair = settlement.Jobs[settlement.StairJob];
        for (int i = 0; i < stair.OpCount; i++)
        {
            ElvenVoxelOp carve = settlement.VoxelOps[stair.OpStart + i];
            if (!carve.IsCarve) continue;
            for (int j = 0; j < settlement.VoxelOps.Length; j++)
            {
                ElvenVoxelOp fill = settlement.VoxelOps[j];
                bool sameCell = !fill.IsCarve && fill.X == carve.X && fill.Y == carve.Y && fill.Z == carve.Z;
                Assert.False(sameCell, $"The stair carve at ({carve.X}, {carve.Y}, {carve.Z}) cuts a planned fill.");
            }
        }
    }
}
