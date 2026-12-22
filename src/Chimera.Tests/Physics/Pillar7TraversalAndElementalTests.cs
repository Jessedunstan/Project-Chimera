using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Traversal;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Behavioral tests for Pillar 7A.R2, 7A.R3, and CD-2:
/// - AtmosphericThermalColumnSampler + EnvironmentalRenderState.WindVelocity + MaterialId.OreSkyStone.
/// - BallisticElementalCoupler cryo-freezing water into walkable SolidIce.
/// - ThermalGliderAndSkyStoneEngine thermal updraft lift + shuttered Sky-Stone equilibrium.
/// </summary>
public sealed class Pillar7TraversalAndElementalTests
{
    [Fact]
    public void SkyStoneOre_IsRegisteredInMaterialRegistry_And_ThermalSamplerDetectsMagmaUpdraft()
    {
        RawMaterialProperties skyStone = MaterialRegistry.GetProperties(MaterialId.OreSkyStone);
        Assert.Equal(MaterialCategory.Ore, skyStone.Category);
        Assert.True(skyStone.SolidDensity > 1000.0f);

        var world = new VoxelWorld();
        world.SetVoxel(10, 40, 10, Voxel.CreateFluid(MaterialId.LiquidMagma, fluidVolume: 255, temperatureK: 1400));

        var env = new EnvironmentalRenderState(293.0f, 0.0f, 56.0f, 0.0f, false, 0.0f, WindVelocityX: 4.0f, WindVelocityZ: -1.5f);
        Vector3 wind = AtmosphericThermalColumnSampler.SampleWindAndThermalVelocity(world, in env, new Vector3(10.5f, 52.0f, 10.5f));

        Assert.Equal(4.0f, wind.X);
        Assert.Equal(-1.5f, wind.Z);
        Assert.True(wind.Y > 1.0f, $"Expected magma thermal updraft > 1.0 m/s, got {wind.Y}");

        // Zero-allocation check
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            _ = AtmosphericThermalColumnSampler.SampleWindAndThermalVelocity(world, in env, new Vector3(10.5f, 52.0f, 10.5f));
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }

    [Fact]
    public void BallisticElementalCoupler_CryoBoltFreezesWaterToWalkableIce_And_FireMeltsIce()
    {
        var world = new VoxelWorld();
        world.SetVoxel(5, 20, 5, Voxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 255, temperatureK: 288));

        int frozen = BallisticElementalCoupler.InjectElementalImpact(world, 5, 20, 5, ElementalInjectionKind.Cryo, radiusVoxels: 1);
        Assert.True(frozen >= 1);
        Assert.Equal(MaterialId.SolidIce, world.GetVoxel(5, 20, 5).Material);
        Assert.True(world.GetVoxel(5, 20, 5).IsSolid);

        int melted = BallisticElementalCoupler.InjectElementalImpact(world, 5, 20, 5, ElementalInjectionKind.Fire, radiusVoxels: 1);
        Assert.True(melted >= 1);
        Assert.Equal(MaterialId.LiquidWater, world.GetVoxel(5, 20, 5).Material);
    }

    [Fact]
    public void ThermalGliderAndSkyStoneEngine_ShutteredSkyStoneRises_And_ThermalUpdraftSustainsGlide()
    {
        var glider = new ThermalGliderHarnessState
        {
            Position = new Vector3(0.0f, 90.0f, 0.0f),
            Velocity = new Vector3(10.0f, -2.0f, 0.0f),
            BodyMassKg = 75.0f,
            SkyStoneBallastKg = 18.0f,
            ShutterOpen01 = 1.0f,
            WingAreaM2 = 7.0f,
            IsGliderDeployed = 1,
            HasSkyStoneHarnessUnlocked = 1,
        };

        Vector3 strongThermal = new(3.0f, 6.5f, 0.0f);
        for (int tick = 0; tick < 120; tick++)
        {
            ThermalGliderAndSkyStoneEngine.StepGliderTick(ref glider, strongThermal, 1.0f / 60.0f);
        }

        Assert.True(glider.Position.Y > 90.0f, $"Open Sky-Stone shutters + thermal updraft should lift glider above 90m, got {glider.Position.Y:F2}m");

        // Zero-allocation check
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            ThermalGliderAndSkyStoneEngine.StepGliderTick(ref glider, strongThermal, 1.0f / 60.0f);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }
}
