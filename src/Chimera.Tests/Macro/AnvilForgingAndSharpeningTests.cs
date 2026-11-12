using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Continuous physical verification for Dwarven Anvil Forging, Martensitic Quenching, and Grindstone Honing.
/// Strictly enforces Law I (0-byte steady-state GC alloc, pure C#, 60Hz discrete tick determinism)
/// and Law X (Mass-Conservation & Sharpening Contact Area Concentration).
/// </summary>
public sealed class AnvilForgingAndSharpeningTests
{
    [Fact]
    public void ColdMetal_ResistsPlasticDeformation_StrikesReboundWithoutShaping()
    {
        // 1. Ingot at room temperature (293K < 1150K austenitic threshold)
        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f);
        Assert.False(ingot.IsMalleable, "Cold steel must not be malleable");

        var hammer = StrikerGeometry.CreateWarhammer();

        // 2. Hammer strike on cold anvil
        bool worked = DwarvenAnvilForgingEngine.StrikeHammer(ref ingot, in hammer, WorkpieceShape.PickaxeHeadBlank);

        Assert.False(worked, "Cold metal must resist plastic deformation");
        Assert.Equal(0.0f, ingot.PlasticDeformationProgress);
        Assert.Equal(WorkpieceShape.RawIngot, ingot.Shape);
    }

    [Fact]
    public void AusteniticHotSteel_PlasticDeformationProgresses_ShapesToPickaxeHeadBlank()
    {
        // 1. Austenitic hot steel ingot at 1350K (> 1150K)
        var ingot = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 1350.0f);
        Assert.True(ingot.IsMalleable, "Steel at 1350K must be malleable in austenitic plastic zone");

        var hammer = StrikerGeometry.CreateWarhammer();

        // 2. Deliver successive hammer blows until deformation is complete
        int blows = 0;
        while (ingot.PlasticDeformationProgress < 1.0f && blows < 20)
        {
            bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref ingot, in hammer, WorkpieceShape.PickaxeHeadBlank);
            Assert.True(struck, "Hammer blow on malleable steel must succeed");
            blows++;
        }

        Assert.True(blows <= 10, $"Hammer shaping should complete within realistic blow count, took {blows}");
        Assert.Equal(1.0f, ingot.PlasticDeformationProgress);
        Assert.Equal(WorkpieceShape.PickaxeHeadBlank, ingot.Shape);
    }

    [Fact]
    public void WaterQuenching_HotAusteniteFormsHardMartensite_VaporizesSteam()
    {
        // 1. Heated pickaxe head blank at 1200K
        var blank = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 2.8f, initialTempK: 1200.0f);
        blank.Shape = WorkpieceShape.PickaxeHeadBlank;
        blank.PlasticDeformationProgress = 1.0f;

        // 2. Quench in 293K water trough
        float steamVaporizedKg = DwarvenAnvilForgingEngine.QuenchInWater(ref blank, waterTempK: 293.15f);

        Assert.Equal(293.15f, blank.TemperatureKelvin);
        Assert.Equal((byte)1, blank.IsQuenched);
        Assert.True(blank.HardnessRockwellC >= 60.0f, $"Quenched high-carbon steel must achieve >= 60 HRC, got {blank.HardnessRockwellC}");
        Assert.True(steamVaporizedKg > 0.05f, $"Quenching hot metal must vaporize steam, got {steamVaporizedKg} kg");
    }

    [Fact]
    public void GrindstoneSharpening_ConcentratesTipArea_ConservesMassWithinGrams()
    {
        // 1. Quenched pickaxe blank with blunt 50mm² contact area
        var blank = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 2.5f, initialTempK: 293.15f);
        blank.Shape = WorkpieceShape.PickaxeHeadBlank;
        blank.HardnessRockwellC = 62.0f;
        blank.IsQuenched = 1;
        blank.ContactAreaMm2 = 50.0f;
        blank.SharpnessRatio = 0.20f;

        float startingMass = blank.MassKg;

        // 2. Hone on abrasive grindstone across discrete simulation steps
        for (int i = 0; i < 300; i++)
        {
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref blank, dt: 1.0f / 60.0f);
        }

        // 3. Verify Law X compliance: contact area narrows, sharpness concentrates, mass conserved
        Assert.Equal((byte)1, blank.IsSharpened);
        Assert.Equal(WorkpieceShape.FinishedDwarvenPickaxe, blank.Shape);
        Assert.True(blank.ContactAreaMm2 <= 14.0f, $"Honed chisel contact area must shrink to <= 14mm², got {blank.ContactAreaMm2}mm²");
        Assert.True(blank.SharpnessRatio >= 1.70f, $"Honed sharpness ratio must exceed 1.70, got {blank.SharpnessRatio}");

        // Mass lost to grinding filings is tiny (less than 10 grams)
        float massLossKg = startingMass - blank.MassKg;
        Assert.True(massLossKg >= 0.0f, "Grinding cannot create mass out of thin air");
        Assert.True(massLossKg < 0.010f, $"Grinding wear must be realistic (< 10 grams), lost {massLossKg * 1000f}g");
    }

    [Fact]
    public void SteadyStateForgingLoop_AllocatesZeroBytes()
    {
        var blank = DwarvenAnvilForgingEngine.CreateCastIngot(MaterialId.MetalSteel, massKg: 2.5f, initialTempK: 1300.0f);
        var hammer = StrikerGeometry.CreateWarhammer();

        // Warm up JIT
        for (int i = 0; i < 20; i++)
        {
            DwarvenAnvilForgingEngine.StepThermalCooling(ref blank, 293.15f, 1.0f / 60.0f);
            DwarvenAnvilForgingEngine.StrikeHammer(ref blank, in hammer);
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref blank, 1.0f / 60.0f);
        }

        // Measure steady-state allocation across 1,000 discrete micro-ticks
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();

        for (int i = 0; i < 1000; i++)
        {
            DwarvenAnvilForgingEngine.StepThermalCooling(ref blank, 293.15f, 1.0f / 60.0f);
            DwarvenAnvilForgingEngine.StrikeHammer(ref blank, in hammer);
            DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref blank, 1.0f / 60.0f);
        }

        long bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        Assert.Equal(0L, bytesAllocated);
    }
}
