using System;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public sealed class FluidSlurryErosionCoreTests
{
    [Fact]
    public void FluidSlurry_Viscosity_FollowsEinsteinRoscoe()
    {
        // Pure water baseline
        float pureViscosity = FluidSlurryErosionEngine.CalculateSlurryViscosity(0.0f, 1.0f);
        Assert.InRange(pureViscosity, 0.0010f, 0.0011f);

        // Sediment laden slurry must have higher viscosity
        float slurryViscosity = FluidSlurryErosionEngine.CalculateSlurryViscosity(250.0f, 1.0f);
        Assert.True(slurryViscosity > pureViscosity, "Slurry viscosity must increase with suspended sediment.");
    }

    [Fact]
    public void FluidSlurry_StokesSettling_DecreasesWithViscosity()
    {
        float radius = 0.0001f; // 0.1 mm fine sand/silt
        float vWater = FluidSlurryErosionEngine.CalculateStokesSettlingVelocity(radius, 0.001002f);
        float vThick = FluidSlurryErosionEngine.CalculateStokesSettlingVelocity(radius, 0.005000f);

        Assert.True(vWater > vThick, "Stokes settling velocity must decrease in viscous slurry.");
    }

    [Fact]
    public void FluidSlurry_StepCell_ConservesMassDeterministically()
    {
        var cell = new SlurryCellState
        {
            FluidVolumeMeters3 = 1.0f,
            SuspendedSiltMassKg = 0.0f,
            BedrockElevationMeters = 50.0f,
            FlowVelocityMps = 2.5f, // High velocity -> erosion
            DynamicViscosityPaS = FluidSlurryErosionEngine.WaterBaseViscosityPaS
        };

        float initBedElevation = cell.BedrockElevationMeters;

        FluidSlurryErosionEngine.StepCellErosionDeposition(
            ref cell,
            particleRadiusMeters: 0.0001f,
            dtSeconds: 1.0f / 60.0f,
            out float erodedKg,
            out float depositedKg);

        Assert.True(erodedKg > 0.0f, "Erosion must detach mass at 2.5 m/s flow velocity.");
        Assert.Equal(0.0f, depositedKg);
        Assert.Equal(erodedKg, cell.SuspendedSiltMassKg);

        // Bed volume lost must equal eroded mass / density
        float expectedElevation = initBedElevation - (erodedKg / FluidSlurryErosionEngine.QuartzSedimentDensityKgM3);
        Assert.Equal(expectedElevation, cell.BedrockElevationMeters, precision: 5);
    }

    [Fact]
    public void FluidSlurry_AlluvialFanFormation_YieldsFertilityModifier()
    {
        Span<SlurryCellState> reach = stackalloc SlurryCellState[4];
        reach[0] = new SlurryCellState { FlowVelocityMps = 2.2f, FluidVolumeMeters3 = 1.0f, SuspendedSiltMassKg = 150.0f };
        reach[1] = new SlurryCellState { FlowVelocityMps = 0.4f, FluidVolumeMeters3 = 1.0f, SuspendedSiltMassKg = 150.0f }; // Deceleration zone
        reach[2] = new SlurryCellState { FlowVelocityMps = 0.3f, FluidVolumeMeters3 = 1.0f, SuspendedSiltMassKg = 50.0f };
        reach[3] = new SlurryCellState { FlowVelocityMps = 0.1f, FluidVolumeMeters3 = 0.5f, SuspendedSiltMassKg = 10.0f };

        Span<AlluvialFanConeDescriptor> cones = stackalloc AlluvialFanConeDescriptor[4];

        FluidSlurryErosionEngine.SimulateReaches(
            reach,
            particleRadiusMeters: 0.0001f,
            dtSeconds: 1.0f / 60.0f,
            cones,
            out int coneCount,
            out SlurryTelemetry telemetry);

        Assert.True(coneCount >= 1, "Deceleration reach must profile an alluvial fan cone.");
        Assert.InRange(cones[0].SoilFertilityModifier, 1.0f, 3.5f);
        Assert.True(telemetry.TotalDepositedMassKg > 0.0f, "Deceleration reach must deposit sediment mass.");
    }

    [Fact]
    public void CavernFlora_AlluvialFertility_AcceleratesCropGrowth()
    {
        var world = new VoxelWorld();

        // Floor bed with arable silt
        var custom = new VoxelCustomData(0, MudSiltDepth.ArableSporeSoil);
        world.SetVoxel(10, 19, 10, Voxel.CreateSolid(MaterialId.RockLimestone).WithCustomData(custom));
        world.SetVoxel(20, 19, 20, Voxel.CreateSolid(MaterialId.RockLimestone).WithCustomData(custom));

        var floraEngine = new CavernFloraSimEngine();
        floraEngine.PlantCrop(10, 20, 10, world, initialProgress: 0.1f);
        floraEngine.PlantCrop(20, 20, 20, world, initialProgress: 0.1f);

        // Boost the second crop with alluvial silt fertility (2.5x)
        floraEngine.SetAlluvialFertility(20, 20, 20, 2.5f);

        // Advance 60 ticks (1 second)
        floraEngine.StepTick(world, 1, 1.0f);

        var crops = floraEngine.Crops;
        Assert.Equal(2, crops.Length);

        ref readonly var baselineCrop = ref crops[0];
        ref readonly var boostedCrop = ref crops[1];

        Assert.True(boostedCrop.GrowthProgress > baselineCrop.GrowthProgress,
            "Crop rooted in alluvial silt must mature faster than baseline crop.");
    }
}
