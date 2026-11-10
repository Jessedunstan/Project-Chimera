using System;
using Chimera.Core.Macro.Materials;
using Chimera.Staging.DwarfFortress.Thermal;
using Xunit;

namespace Chimera.Staging.DwarfFortress.Tests;

public sealed class GeothermalThermodynamicsTests
{
    [Fact]
    public void VoxelThermalState_IsUnmanagedAnd16BytesPacked()
    {
        // Law I & Memory Invariant: unmanaged struct, Pack = 4, size 16 bytes
        unsafe
        {
            Assert.Equal(16, sizeof(VoxelThermalState));
        }
    }

    [Fact]
    public void FourierConduction_ConservesThermalEnergy_InClosedInsulatedSystem()
    {
        // 3D grid with insulated boundaries
        int size = 6;
        var engine = new GeothermalThermodynamicsEngine(size, size, size);

        // Populate center with heat source, rest cold
        for (int x = 0; x < size; x++)
        {
            for (int y = 0; y < size; y++)
            {
                for (int z = 0; z < size; z++)
                {
                    engine.SetCell(x, y, z, MaterialId.RockGranite, 300.0f);
                }
            }
        }
        engine.SetCell(2, 2, 2, MaterialId.RockGranite, 800.0f);

        engine.Step(0);
        float initialEnergy = engine.TotalThermalEnergyJoules;

        // Step 1,000 discrete 60Hz ticks
        for (ulong tick = 1; tick <= 1000; tick++)
        {
            engine.Step(tick);
        }

        float finalEnergy = engine.TotalThermalEnergyJoules;
        float energyDeltaPercent = MathF.Abs(finalEnergy - initialEnergy) / initialEnergy;

        // In a closed system, Laplacian conduction sum of (T_j - T_i) conserves total thermal energy
        Assert.True(energyDeltaPercent < 0.01f, $"Energy delta was {energyDeltaPercent * 100:F3}%, expected < 1%");
    }

    [Fact]
    public void PhaseChangeRule_EvaluatesThresholdsCorrectly()
    {
        // 1. Water freezing
        var coldWater = VoxelThermalState.CreateDefault(MaterialId.LiquidWater, 260.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in coldWater, out var freezeResult));
        Assert.Equal(MaterialId.SolidIce, freezeResult.TargetMaterial);

        // 2. Water boiling
        var hotWater = VoxelThermalState.CreateDefault(MaterialId.LiquidWater, 380.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in hotWater, out var boilResult));
        Assert.Equal(MaterialId.None, boilResult.TargetMaterial); // Air/steam void

        // 3. Basalt melting to Magma
        var superheatedBasalt = VoxelThermalState.CreateDefault(MaterialId.RockBasalt, 1500.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in superheatedBasalt, out var meltResult));
        Assert.Equal(MaterialId.LiquidMagma, meltResult.TargetMaterial);

        // 4. Magma cooling to Obsidian
        var cooledMagma = VoxelThermalState.CreateDefault(MaterialId.LiquidMagma, 900.0f);
        Assert.True(PhaseChangeRule.EvaluatePhaseChange(in cooledMagma, out var quenchResult));
        Assert.Equal(MaterialId.RockObsidian, quenchResult.TargetMaterial);
    }

    [Fact]
    public void WaterContactingMagma_FlashesSteamAndQuenchesToObsidian()
    {
        var engine = new GeothermalThermodynamicsEngine(8, 8, 8);

        // Deep magma pool at y=2
        engine.SetCell(3, 2, 3, MaterialId.LiquidMagma, 1350.0f);
        // Water drops directly on top at y=3
        engine.SetCell(3, 3, 3, MaterialId.LiquidWater, 293.15f);

        // Step simulation
        engine.Step(1);

        // Water should flash to steam (cleared to None/Gas)
        var waterCell = engine.GetCell(3, 3, 3);
        Assert.Equal(MaterialId.None, waterCell.Material);
        Assert.True(waterCell.IsGas);

        // Magma should quench to Obsidian
        var magmaCell = engine.GetCell(3, 2, 3);
        Assert.Equal(MaterialId.RockObsidian, magmaCell.Material);
        Assert.True(magmaCell.IsQuenched);
        Assert.True(magmaCell.IsSolid);

        // Explosion event should be emitted
        var explosions = engine.GetRecentExplosions();
        Assert.True(explosions.Length > 0, "Explosion event must be emitted");
        Assert.True(explosions[0].PressureKPa >= 1000.0f, $"Pneumatic pressure was {explosions[0].PressureKPa} kPa");
        Assert.True(explosions[0].ImpulseVector.Y > 0.0f, "Steam blast impulse must push upwards");
        Assert.Equal(1600.0f * 1000.0f, explosions[0].SteamVolumeLiters);
    }

    [Fact]
    public void MagmaConvection_TransfersHeatUpwardFasterThanConduction()
    {
        // Compare vertical heat transfer (conduction + buoyant convection) vs horizontal heat transfer (pure conduction)
        var vertEngine = new GeothermalThermodynamicsEngine(7, 7, 7);
        var horizEngine = new GeothermalThermodynamicsEngine(7, 7, 7);

        // Vertical setup: hot magma at y=2, target magma above at y=3
        vertEngine.SetCell(3, 2, 3, MaterialId.LiquidMagma, 1500.0f);
        vertEngine.SetCell(3, 3, 3, MaterialId.LiquidMagma, 1100.0f);

        // Horizontal setup: hot magma at x=2, target magma beside at x=3
        horizEngine.SetCell(2, 3, 3, MaterialId.LiquidMagma, 1500.0f);
        horizEngine.SetCell(3, 3, 3, MaterialId.LiquidMagma, 1100.0f);

        // Step 30 ticks
        for (ulong tick = 1; tick <= 30; tick++)
        {
            vertEngine.Step(tick);
            horizEngine.Step(tick);
        }

        float vertTemp = vertEngine.GetCell(3, 3, 3).TemperatureKelvin;
        float horizTemp = horizEngine.GetCell(3, 3, 3).TemperatureKelvin;

        // Upward vertical heat transfer must exceed horizontal conduction due to buoyant convection
        Assert.True(vertTemp > horizTemp, $"Vertical temp ({vertTemp:F2}K) must exceed horizontal temp ({horizTemp:F2}K) due to buoyant convection");
    }

    [Fact]
    public void DiscreteTickLoop_MaintainsZeroSteadyStateHeapAllocation()
    {
        var engine = new GeothermalThermodynamicsEngine(12, 12, 12);

        // Setup mixed terrain
        for (int x = 0; x < 12; x++)
        {
            for (int z = 0; z < 12; z++)
            {
                engine.SetCell(x, 1, z, MaterialId.RockBasalt, 1100.0f);
                engine.SetCell(x, 2, z, MaterialId.LiquidMagma, 1350.0f);
                engine.SetCell(x, 3, z, MaterialId.LiquidWater, 300.0f);
            }
        }

        // Warm up JIT and tiering
        for (ulong i = 0; i < 50; i++)
        {
            engine.Step(i);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        // 1,000 discrete 60Hz ticks
        for (ulong tick = 100; tick < 1100; tick++)
        {
            engine.Step(tick);
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        long allocatedDelta = bytesAfter - bytesBefore;

        // Invariant: 0 bytes steady-state GC allocation across 60Hz tick loop
        Assert.Equal(0L, allocatedDelta);
    }
}
