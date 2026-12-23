using System;
using Chimera.Core.Macro.Interiors;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class GranularDisplacementIntegrationTests
{
    [Fact]
    public void ApplyFootstepDisplacement_ConservesMass_AndIsZeroAlloc()
    {
        var heightmap = new float[16 * 16];
        var footprint = new GranularFootprintRecord
        {
            MicroTick = 100,
            CenterX = 2.0f,
            CenterY = 0.0f,
            CenterZ = 2.0f,
            ContactRadius = 0.35f,
            SubstrateMaterialId = 1
        };

        bool displaced = GranularDisplacementPipeline.ApplyFootstepDisplacement(
            ref footprint,
            heightmap,
            16,
            16,
            voxelSizeMeters: 0.25f,
            soilYieldStrengthKPa: GranularDisplacementPipeline.SandCohesionKPa,
            actorMassKg: 75.0f,
            verticalAccelMs2: 2.0f);

        Assert.True(displaced);
        Assert.True(footprint.DepressionDepth > 0f);
        Assert.True(footprint.RimHeight > 0f);
        Assert.True(footprint.DisplacedVoxelCount > 0);

        // Mass conservation: net height change across patch sums to ~0
        double netSum = 0.0;
        for (int i = 0; i < heightmap.Length; i++) netSum += heightmap[i];
        Assert.InRange(netSum, -1e-4, 1e-4);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            GranularDisplacementPipeline.ApplyFootstepDisplacement(
                ref footprint, heightmap, 16, 16, 0.25f,
                GranularDisplacementPipeline.SandCohesionKPa, 75.0f, 0.0f);
        }
        long delta = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, delta);
    }
}
