using System;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Continuous physical verification for Dwarf Fortress Blast Furnace Smelting,
/// Flux Decarbonation, Slag Separation, Bellows Decarburization, and Ingot Mold Casting.
/// Strictly enforces Law I (0-byte steady-state GC alloc, pure C#, 60Hz discrete tick determinism).
/// </summary>
public sealed class SmeltingThermodynamicsEngineTests
{
    [Fact]
    public void SmeltingThermodynamics_CombustionAndBellowsAirflow_ReachesMoltenThreshold()
    {
        var furnace = new BlastFurnaceState
        {
            TemperatureKelvin = 600.0f,
            FuelMassKg = 15.0f,
            OreMassKg = 20.0f,
            FluxMassKg = 6.0f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone
        };

        // Deliver continuous bellows pumps over 10 seconds of simulated time
        for (int i = 0; i < 600; i++)
        {
            if (i % 60 == 0)
            {
                SmeltingThermodynamicsEngine.PumpBellows(ref furnace, effort: 1.0f);
            }
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
        }

        Assert.True(furnace.TemperatureKelvin >= 1450.0f, $"Furnace temperature must reach molten threshold (>= 1450K), reached {furnace.TemperatureKelvin:F1}K");
        Assert.True(furnace.Stage >= SmeltingStage.SlagSeparation, $"Furnace stage must advance to SlagSeparation or beyond, reached {furnace.Stage}");
    }

    [Fact]
    public void SmeltingThermodynamics_FluxDecarbonationAndSlagSeparation_ProducesCleanPigIron()
    {
        var furnace = new BlastFurnaceState
        {
            TemperatureKelvin = 1500.0f,
            FuelMassKg = 10.0f,
            OreMassKg = 10.0f,
            FluxMassKg = 4.0f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone
        };

        // Step simulation until ore is fully smelted
        for (int i = 0; i < 900; i++)
        {
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
            if (furnace.OreMassKg <= 0.05f) break;
        }

        Assert.True(furnace.OreMassKg <= 0.05f, "All hematite ore should be reduced");
        Assert.True(furnace.MoltenMetalMassKg > 5.0f, $"Must accumulate molten metal from ore, got {furnace.MoltenMetalMassKg:F2}kg");
        Assert.True(furnace.MoltenSlagMassKg > 2.0f, $"Must separate floating glassy slag, got {furnace.MoltenSlagMassKg:F2}kg");
        Assert.Equal(MaterialId.MetalPigIron, furnace.ResultingMetalType);

        // Tap the floating slag notch
        float slagDrained = SmeltingThermodynamicsEngine.TapSlag(ref furnace);
        Assert.True(slagDrained > 2.0f, $"Tapping slag notch must drain glassy calcium silicate slag, drained {slagDrained:F2}kg");
        Assert.Equal(0.0f, furnace.MoltenSlagMassKg);
        Assert.Equal((byte)1, furnace.SlagTapped);
    }

    [Fact]
    public void SmeltingThermodynamics_BellowsDecarburization_ConvertsPigIronToCrucibleSteel()
    {
        var furnace = new BlastFurnaceState
        {
            TemperatureKelvin = 1600.0f,
            FuelMassKg = 10.0f,
            OreMassKg = 0.0f,
            MoltenMetalMassKg = 6.5f,
            CarbonPercentage = 4.0f,
            ResultingMetalType = MaterialId.MetalPigIron
        };

        // Pump oxygen blasts into the molten metal to burn excess carbon
        for (int i = 0; i < 400; i++)
        {
            if (i % 30 == 0)
            {
                SmeltingThermodynamicsEngine.PumpBellows(ref furnace, effort: 1.0f);
            }
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
            if (furnace.ResultingMetalType == MaterialId.MetalSteel) break;
        }

        Assert.Equal(MaterialId.MetalSteel, furnace.ResultingMetalType);
        Assert.True(furnace.CarbonPercentage <= 1.8f && furnace.CarbonPercentage >= 0.4f, $"Decarburized steel carbon must be in crucible window (0.4% - 1.8%), got {furnace.CarbonPercentage:F2}%");

        // Tap clean crucible steel
        var (tappedMetal, tappedMass) = SmeltingThermodynamicsEngine.TapMetal(ref furnace);
        Assert.Equal(MaterialId.MetalSteel, tappedMetal);
        Assert.True(tappedMass > 6.0f, "Should tap full molten steel reservoir");
        Assert.Equal(0.0f, furnace.MoltenMetalMassKg);
        Assert.Equal((byte)1, furnace.MetalTapped);
    }

    [Fact]
    public void DwarvenBlastFurnaceStation_FullCycle_ChargeSmeltTapAndCollectIngots()
    {
        var station = DwarvenBlastFurnaceStation.CreateDefault(10, 20, 30);

        Assert.True(station.IsTargetingCrucible(12, 21, 30));
        Assert.True(station.IsTargetingBellows(13, 21, 30));
        Assert.True(station.IsTargetingTapHole(12, 21, 31));
        Assert.True(station.IsTargetingMoldBed(11, 21, 32));

        // 1. Charge Hopper
        Assert.True(station.TryChargeHopper(fuelKg: 8.0f, oreKg: 15.0f, fluxKg: 5.0f));

        // 2. Drive temperature with bellows
        station.State.TemperatureKelvin = 1550.0f; // Rapid ignition
        for (int i = 0; i < 1200; i++)
        {
            if (i % 40 == 0) station.PumpBellows(1.0f);
            station.StepTick(1.0f / 60.0f);
            if (station.State.OreMassKg <= 0.05f) break;
        }

        // 3. Tap slag
        float slag = station.TapSlag();
        Assert.True(slag > 0.5f, "Slag must be tapped");

        // 4. Tap metal into sand molds
        int ingotsPoured = station.TapMetalToMolds();
        Assert.True(ingotsPoured >= 2, $"Expected at least 2 cast ingots poured, got {ingotsPoured}");
        Assert.Equal(ingotsPoured, station.CastIngotsAvailable);

        // 5. Collect cast ingot
        Assert.True(station.TryCollectCastIngot(out var collectedMetal));
        Assert.NotEqual(MaterialId.None, collectedMetal);
        Assert.Equal(ingotsPoured - 1, station.CastIngotsAvailable);
    }

    [Fact]
    public void SmeltingThermodynamics_SteadyStateTickLoop_AllocatesZeroBytes()
    {
        var furnace = new BlastFurnaceState
        {
            TemperatureKelvin = 1500.0f,
            FuelMassKg = 10.0f,
            OreMassKg = 10.0f,
            FluxMassKg = 4.0f,
            OreType = MaterialId.OreHematite,
            FluxType = MaterialId.RockLimestone
        };

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            SmeltingThermodynamicsEngine.PumpBellows(ref furnace, 0.5f);
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
        }

        // Measure steady-state allocation across 1,000 discrete micro-ticks
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            SmeltingThermodynamicsEngine.PumpBellows(ref furnace, 0.5f);
            SmeltingThermodynamicsEngine.StepTick(ref furnace, 1.0f / 60.0f);
        }

        long bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        Assert.Equal(0L, bytesAllocated);
    }
}
