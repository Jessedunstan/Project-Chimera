using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Tests;

[Collection(PerfTestCollection.Name)]
public sealed class EmergentUnificationRecipe2Tests
{
    [Fact]
    public void KineticStrainYieldTensor_IsExact32ByteUnmanagedStruct()
    {
        Assert.Equal(32, Marshal.SizeOf<KineticStrainYieldTensor>());
    }

    [Fact]
    public void BareHandsDeflectOnGranite_WhileSharpenedPickaxeFracturesContinuously()
    {
        var granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);

        // Bare fist: moderate mass, low velocity, wide 4500 mm^2 flesh contact area, blunt
        var bareHands = new StrikerGeometry(
            massKg: 3.5f,
            velocityMs: 3.5f,
            contactAreaMm2: 4500.0f,
            sharpnessRatio: 0.25f,
            strikerMaterial: MaterialId.None);

        // Sharpened steel pickaxe: concentrated 12 mm^2 hardened tip
        var pickaxe = StrikerGeometry.CreatePickaxe();

        var handTensor = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in bareHands, in granite);
        var pickTensor = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in pickaxe, in granite);

        Assert.False(handTensor.DoesFracture, $"Bare hands must deflect off granite (margin={handTensor.YieldMarginRatio:F4}).");
        Assert.True(handTensor.YieldMarginRatio < 1.0f, $"Bare hands yield margin must remain strictly below 1.0 (got {handTensor.YieldMarginRatio:F4}).");
        Assert.True(pickTensor.DoesFracture, $"Sharpened pickaxe must fracture granite (margin={pickTensor.YieldMarginRatio:F4}).");
        Assert.True(pickTensor.StrainEnergyDensityJm3 > handTensor.StrainEnergyDensityJm3 * 100.0f);
    }

    [Fact]
    public void TipSharpening_ConcentratingArea45Mm2To12Mm2_QuadraticallyAmplifiesStrainEnergy()
    {
        var basalt = MaterialRegistry.GetProperties(MaterialId.RockBasalt);
        var dull = new StrikerGeometry(2.2f, 8.5f, contactAreaMm2: 45.0f, sharpnessRatio: 0.80f, strikerMaterial: MaterialId.MetalSteel);
        var sharp = new StrikerGeometry(2.2f, 8.5f, contactAreaMm2: 12.0f, sharpnessRatio: 0.80f, strikerMaterial: MaterialId.MetalSteel);

        var tDull = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in dull, in basalt);
        var tSharp = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in sharp, in basalt);

        Assert.True(tSharp.AppliedCauchyStressPa > tDull.AppliedCauchyStressPa * 3.0f);
        Assert.True(tSharp.StrainEnergyDensityJm3 > tDull.StrainEnergyDensityJm3 * 10.0f,
            "U = sigma^2/(2E) must scale quadratically as contact area narrows.");
    }

    [Fact]
    public void Recipe2KineticYieldTensor_10000Evaluations_ZeroGcAndSubFrameBudget()
    {
        var granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);
        var pickaxe = StrikerGeometry.CreatePickaxe();

        for (int i = 0; i < 200; i++)
            _ = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in pickaxe, in granite);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long tsBefore = Stopwatch.GetTimestamp();

        float accum = 0f;
        for (int i = 0; i < 10_000; i++)
        {
            var t = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in pickaxe, in granite);
            accum += t.YieldMarginRatio;
        }

        long tsAfter = Stopwatch.GetTimestamp();
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        double elapsedMs = (tsAfter - tsBefore) * 1000.0 / Stopwatch.Frequency;
        Assert.True(elapsedMs < 5.0, $"10,000 Recipe 2 yield evaluations must stay under 5ms (got {elapsedMs:F3}ms).");
        Assert.True(float.IsFinite(accum));
    }
}
