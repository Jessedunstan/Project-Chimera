using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Continuous verification for In-World Physical Workstations (Anvil, Forge, Quench Basin, Grindstone).
/// Strictly enforces Law I (0-byte steady-state GC alloc, pure C#, 60Hz discrete tick determinism)
/// and Law X (Embodied Mass-Conservation & Sharpening).
/// </summary>
public sealed class InWorldWorkstationTests
{
    [Fact]
    public void WorkstationSimulation_ZeroHeapAllocationInTickLoop()
    {
        var manager = new InWorldWorkstationManager();
        manager.RegisterStation(10, 64, 10, WorkstationType.ForgeHearth, MaterialId.RockBasalt, operatingTempK: 1500f);
        manager.RegisterStation(12, 64, 10, WorkstationType.DwarvenAnvil, MaterialId.MetalSteel);
        manager.RegisterStation(14, 64, 10, WorkstationType.QuenchBasin, MaterialId.LiquidWater, operatingTempK: 293.15f);
        manager.RegisterStation(16, 64, 10, WorkstationType.Grindstone, MaterialId.RockGranite, rpm: 300f);

        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel);
        manager.PlaceWorkpiece(0, in ingot);

        // Pre-warm JIT
        manager.StepSimulationTick();

        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 100; i++)
        {
            manager.StepSimulationTick();
        }

        long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterAlloc - beforeAlloc);
    }

    [Fact]
    public void EndToEndPhysicalForgingCycle_IngotToFinishedSharpenedPickaxe()
    {
        var manager = new InWorldWorkstationManager();
        int hearthIdx = 0;
        int anvilIdx = 1;
        int quenchIdx = 2;
        int grindIdx = 3;

        manager.RegisterStation(0, 64, 0, WorkstationType.ForgeHearth, MaterialId.RockBasalt, operatingTempK: 1450f);
        manager.RegisterStation(2, 64, 0, WorkstationType.DwarvenAnvil, MaterialId.MetalSteel);
        manager.RegisterStation(4, 64, 0, WorkstationType.QuenchBasin, MaterialId.LiquidWater, operatingTempK: 290f);
        manager.RegisterStation(6, 64, 0, WorkstationType.Grindstone, MaterialId.RockGranite, rpm: 300f);

        // 1. Place raw steel ingot into Forge Hearth (Cold at 293K)
        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.2f, initialTempK: 293.15f);
        Assert.False(ingot.IsMalleable);
        Assert.True(manager.PlaceWorkpiece(hearthIdx, in ingot));

        // 2. Heat in forge over 5 seconds (300 ticks) until austenitic plastic zone
        for (int tick = 0; tick < 300; tick++)
        {
            manager.StepSimulationTick(dt: 1.0f / 60.0f);
        }

        Assert.True(manager.TakeWorkpiece(hearthIdx, out var hotIngot));
        Assert.True(hotIngot.TemperatureKelvin > 1200f, $"Ingot should reach austenitic temp, was {hotIngot.TemperatureKelvin}K");
        Assert.True(hotIngot.IsMalleable);

        // 3. Place on Anvil and strike with Smithing Hammer
        Assert.True(manager.PlaceWorkpiece(anvilIdx, in hotIngot));
        var hammer = StrikerGeometry.CreateWarhammer();

        int blows = 0;
        WorkpieceState shaped = default;
        while (blows < 12)
        {
            bool struck = manager.StrikeAnvil(anvilIdx, in hammer, WorkpieceShape.PickaxeHeadBlank, out shaped);
            Assert.True(struck);
            if (shaped.PlasticDeformationProgress >= 1.0f)
                break;
            blows++;
        }

        Assert.Equal(WorkpieceShape.PickaxeHeadBlank, shaped.Shape);
        Assert.Equal(1.0f, shaped.PlasticDeformationProgress);
        Assert.True(manager.TakeWorkpiece(anvilIdx, out var forgedBlank));

        // 4. Move to Quench Basin to lock Martensite crystal structure
        Assert.True(manager.PlaceWorkpiece(quenchIdx, in forgedBlank));
        manager.StepSimulationTick(dt: 1.0f / 60.0f); // Triggers water quench

        Assert.True(manager.TakeWorkpiece(quenchIdx, out var quenchedBlank));
        Assert.Equal(1, quenchedBlank.IsQuenched);
        Assert.Equal(62.0f, quenchedBlank.HardnessRockwellC); // Quenched Martensite!
        Assert.Equal(290f, quenchedBlank.TemperatureKelvin);

        // 5. Move to Grindstone for edge honing (Law X)
        Assert.True(manager.PlaceWorkpiece(grindIdx, in quenchedBlank));

        // Grind for 5 seconds (300 ticks)
        for (int tick = 0; tick < 300; tick++)
        {
            manager.StepSimulationTick(dt: 1.0f / 60.0f);
        }

        Assert.True(manager.TakeWorkpiece(grindIdx, out var finishedTool));
        Assert.Equal(1, finishedTool.IsSharpened);
        Assert.Equal(WorkpieceShape.FinishedDwarvenPickaxe, finishedTool.Shape);
        Assert.True(finishedTool.ContactAreaMm2 <= 14.0f, $"Tip area should narrow to razor edge, was {finishedTool.ContactAreaMm2}");
        Assert.True(finishedTool.SharpnessRatio >= 1.80f, $"Sharpness should be razor tier, was {finishedTool.SharpnessRatio}");

        // 6. Evaluate finished pickaxe against UniversalKineticStrikerEngine on granite
        var striker = new StrikerGeometry(
            massKg: finishedTool.MassKg,
            velocityMs: 14.0f,
            contactAreaMm2: finishedTool.ContactAreaMm2,
            sharpnessRatio: finishedTool.SharpnessRatio,
            strikerMaterial: MaterialId.MetalSteel
        );

        var outcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            striker: in striker,
            materialId: MaterialId.RockGranite
        );

        Assert.True(outcome.AppliedShearStressKpa > 200_000f, "Honed steel pickaxe delivers extreme contact shear stress");
        Assert.True(outcome.ExcavationProgress > 0.40f, "Honed steel pickaxe shatters hard granite efficiently");
    }
}
