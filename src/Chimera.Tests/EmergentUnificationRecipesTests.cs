using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class EmergentUnificationRecipesTests
{
    [Fact]
    public void Recipe1_DarcyFluxField_DrivesFlowDownPressureGradient_AndEquilibratesUnventedAirPockets()
    {
        Assert.Equal(16, Marshal.SizeOf<DarcyFluxSample>());

        var hydrology = new DfSubterraneanHydrologyEngine(8, 8, 8);

        // 1. Open pressure gradient: pressurized water at (2, 3, 3) -> dry air at (4, 3, 3)
        ref var up = ref hydrology.GetCell(2, 3, 3);
        up.WaterDepth = 7;
        up.PressureHead = 4;

        var openSample = SubterraneanHydrologyCoupler.EvaluateDarcyFlux(hydrology, 3, 3, 3);
        Assert.Equal(0.0f, openSample.BackPressureEquilibrium01);
        Assert.True(openSample.VelocityMps.X > 0.0f, $"Darcy flux must flow +X from high to low pressure (got {openSample.VelocityMps.X})");

        // 2. Unvented solid-roofed air pocket at (5, 2, 5): solid ceiling at y=3 across center + 4 cardinal neighbors
        hydrology.SetSolid(5, 3, 5, true);
        hydrology.SetSolid(6, 3, 5, true);
        hydrology.SetSolid(4, 3, 5, true);
        hydrology.SetSolid(5, 3, 6, true);
        hydrology.SetSolid(5, 3, 4, true);

        ref var sideWater = ref hydrology.GetCell(4, 2, 5);
        sideWater.WaterDepth = 7;
        sideWater.PressureHead = 3;

        var pocketSample = SubterraneanHydrologyCoupler.EvaluateDarcyFlux(hydrology, 5, 2, 5);
        Assert.Equal(1.0f, pocketSample.BackPressureEquilibrium01);
        Assert.Equal(Vector3.Zero, pocketSample.VelocityMps);

        // 3. 0-byte steady-state GC allocation across 5,000 Darcy queries
        float sum = 0f;
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5000; i++)
        {
            var s = SubterraneanHydrologyCoupler.EvaluateDarcyFlux(hydrology, 3, 3, 3);
            sum += s.VelocityMps.X;
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(sum > 0f);
    }

    [Fact]
    public void Recipe3_ContinuousSomaticGradient_StalksPreyFleesFloodsUpward_WithZeroGc()
    {
        Assert.Equal(48, Marshal.SizeOf<SomaticSensoryField>());

        // 1. Pure prey scent field -> lizard smoothly accelerates toward +X prey
        var lizard = CavernLizardEcologyEngine.CreateLizard(1, CavernLizardKind.PinkClimber, Vector3.Zero);
        var preyField = new SomaticSensoryField(
            preyScentGradient: new Vector3(1.0f, 0f, 0f),
            thermalHazardGradient: Vector3.Zero,
            floodHazardGradient: Vector3.Zero,
            seismicGradient: Vector3.Zero);

        for (int t = 0; t < 60; t++)
        {
            CavernLizardEcologyEngine.StepLizardSomaticGradientTick(ref lizard, in preyField);
        }
        Assert.True(lizard.Position.X > 1.5f, $"Lizard must flow along prey scent gradient (+X), got X={lizard.Position.X:F2}");

        // 2. Rising flood hazard from -X/below overrides prey -> lizard flees away (+X) and upward (+Y)!
        var floodField = new SomaticSensoryField(
            preyScentGradient: new Vector3(-0.3f, 0f, 0f),
            thermalHazardGradient: Vector3.Zero,
            floodHazardGradient: new Vector3(-1.2f, -0.5f, 0f),
            seismicGradient: Vector3.Zero);

        float yBefore = lizard.Position.Y;
        for (int t = 0; t < 60; t++)
        {
            CavernLizardEcologyEngine.StepLizardSomaticGradientTick(ref lizard, in floodField);
        }
        Assert.True(lizard.Position.Y > yBefore + 1.5f, $"Flood gradient must drive emergent upward evacuation (+Y), got deltaY={lizard.Position.Y - yBefore:F2}");

        // 3. 0-byte steady-state GC allocation across 5,000 somatic gradient ticks
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 5000; t++)
        {
            CavernLizardEcologyEngine.StepLizardSomaticGradientTick(ref lizard, in floodField);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
        Assert.True(float.IsFinite(lizard.Position.X) && float.IsFinite(lizard.Position.Y) && float.IsFinite(lizard.Position.Z));
    }
}
