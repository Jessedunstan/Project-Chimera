using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Staging.VoxelFracture.Tests;

public class VoxelFractureTests
{
    [Theory]
    [InlineData(0.0f, -1)]
    [InlineData(-0.1f, -1)]
    [InlineData(0.001f, 0)]
    [InlineData(0.099f, 0)]
    [InlineData(0.10f, 1)]
    [InlineData(0.25f, 2)]
    [InlineData(0.42f, 4)]
    [InlineData(0.55f, 5)]
    [InlineData(0.78f, 7)]
    [InlineData(0.91f, 9)]
    [InlineData(0.999f, 9)]
    [InlineData(1.0f, 9)]
    [InlineData(1.5f, 9)]
    public void CalculateDamageStage_MapsProgressCorrectlyTo10Stages(float progress, int expectedStage)
    {
        int stage = VoxelMiningCrackMath.CalculateDamageStage(progress);
        Assert.Equal(expectedStage, stage);
    }

    [Fact]
    public void AcousticWaveSpeed_ScalesPhysicallyWithYoungsModulusAndDensity()
    {
        // c = sqrt(E / rho)
        float soilSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.SoilLoam);
        float limestoneSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockLimestone);
        float graniteSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockGranite);
        float basaltSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockBasalt);
        float adamantineSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.MetalAdamantine);

        Assert.InRange(soilSpeed, VoxelMiningCrackMath.MinAcousticSpeedMs, 1800.0f);
        Assert.True(limestoneSpeed > soilSpeed, "Limestone must transmit faster than soil");
        Assert.True(graniteSpeed >= limestoneSpeed, "Granite must transmit >= limestone");
        Assert.True(adamantineSpeed >= graniteSpeed, "Adamantine must have higher acoustic speed than granite");

        float soilPitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(soilSpeed);
        float granitePitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(graniteSpeed);
        float adamantinePitch = VoxelMiningCrackMath.CalculateStrikePitchMultiplier(adamantineSpeed);

        Assert.True(granitePitch > soilPitch);
        Assert.True(adamantinePitch >= granitePitch);
        Assert.InRange(soilPitch, 0.55f, 1.85f);
        Assert.InRange(granitePitch, 0.55f, 1.85f);
        Assert.InRange(adamantinePitch, 0.55f, 1.85f);
    }

    [Fact]
    public void AcousticImpedanceAndQualityFactor_ReflectsMaterialPhysicalDamping()
    {
        var graniteProps = MaterialRegistry.GetProperties(MaterialId.RockGranite);
        float graniteSpeed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockGranite);
        float impedance = VoxelMiningCrackMath.CalculateAcousticImpedance(graniteSpeed, graniteProps.SolidDensity);

        Assert.True(impedance > 2_500_000f, $"Granite acoustic impedance ({impedance:N0} Rayls) must exceed 2.5 MRayls");

        float qSoil = VoxelMiningCrackMath.GetMaterialAcousticQFactor(MaterialId.SoilLoam);
        float qGranite = VoxelMiningCrackMath.GetMaterialAcousticQFactor(MaterialId.RockGranite);
        float qAdamantine = VoxelMiningCrackMath.GetMaterialAcousticQFactor(MaterialId.MetalAdamantine);

        Assert.True(qGranite > qSoil, "Granite must have higher Q (less damping) than soil");
        Assert.True(qAdamantine > qGranite, "Adamantine must have higher resonance than granite");
    }

    [Fact]
    public void StrikeFundamentalHz_AdjustsForDeflectionAndCatastrophicShatter()
    {
        float speed = VoxelMiningCrackMath.CalculateAcousticSpeedMs(MaterialId.RockBasalt);
        float baseHz = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(speed, DfStrikeResultType.PlasticDeformation);
        float deflectedHz = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(speed, DfStrikeResultType.Deflected);
        float shatteredHz = VoxelMiningCrackMath.CalculateStrikeFundamentalHz(speed, DfStrikeResultType.Shattered);

        Assert.True(deflectedHz > baseHz, "Deflected elastic strike must yield higher pitch ping");
        Assert.True(shatteredHz < baseHz, "Shattered rock failure must drop into lower fracture rumble");
    }

    [Fact]
    public void DirectionalSpallVelocity_DirectsOutwardAlongHitNormal()
    {
        Vector3 hitNormal = new Vector3(0, 1, 0); // top face struck
        Vector3 scatter = new Vector3(0.1f, 0.0f, -0.2f);
        Vector3 vel = VoxelMiningCrackMath.CalculateSpallEjectionVelocity(hitNormal, scatter, 5.0f, 0.8f);

        Assert.True(vel.Y > 0.0f, "Spall velocity must spray upward away from top face");
        Assert.InRange(vel.Length(), 4.8f, 5.2f);
    }

    [Fact]
    public void ParticleCounts_ScaleWithDamageProgressionAndFailureMode()
    {
        int deflectedChips = VoxelMiningCrackMath.CalculateRockChipParticleCount(DfStrikeResultType.Deflected, 0.2f);
        int midChips = VoxelMiningCrackMath.CalculateRockChipParticleCount(DfStrikeResultType.PlasticDeformation, 0.5f);
        int lateChips = VoxelMiningCrackMath.CalculateRockChipParticleCount(DfStrikeResultType.PlasticDeformation, 0.95f);
        int shatteredChips = VoxelMiningCrackMath.CalculateRockChipParticleCount(DfStrikeResultType.Shattered, 1.0f);

        Assert.Equal(5, deflectedChips);
        Assert.True(midChips > deflectedChips);
        Assert.True(lateChips > midChips);
        Assert.True(shatteredChips >= 48);
    }

    [Fact]
    public void VoxelMiningOverlayState_ZeroAllocationAcrossDiscreteTickSimulation()
    {
        // Warmup JIT to avoid one-off compilation allocations
        VoxelMiningOverlayState dummy = new VoxelMiningOverlayState(1, 2, 3, 0.5f, 10, MaterialId.RockGranite, DfStrikeResultType.PlasticDeformation, 1000f, 4000f, Vector3.UnitY, 1, true);
        _ = dummy.DamageStage;
        _ = dummy.StrikePitch;
        _ = dummy.ParticleChipCount;

        GC.Collect(2, GCCollectionMode.Forced, true);
        GC.WaitForPendingFinalizers();
        long initialMemory = GC.GetAllocatedBytesForCurrentThread();

        int sumStages = 0;
        float sumPitch = 0f;
        int sumChips = 0;

        for (int tick = 0; tick < 1000; tick++)
        {
            float progress = 0.01f + ((tick % 99) / 100.0f); // 0.01f to 0.99f
            var state = new VoxelMiningOverlayState(
                TargetX: 10 + (tick % 16),
                TargetY: 20,
                TargetZ: -5,
                ExcavationProgress: progress,
                ResidualStrain6Bit: (byte)(progress * 63),
                TargetMaterial: MaterialId.RockGranite,
                StrikeResult: progress > 0.9f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation,
                AppliedShearStressKpa: 75000.0f + tick,
                AcousticSpeedMs: 4200.0f,
                HitNormal: Vector3.UnitY,
                StrikeSequenceNumber: (uint)tick,
                HasActiveTarget: true);

            sumStages += state.DamageStage;
            sumPitch += state.StrikePitch;
            sumChips += state.ParticleChipCount;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - initialMemory;
        Assert.Equal(0, allocated);
        Assert.True(sumStages > 0);
        Assert.True(sumPitch > 0f);
        Assert.True(sumChips > 0);
    }

    [Fact]
    public void LawIX_UniversalKineticStriker_CausallyDerivesDamageFromStrikerGeometry()
    {
        // Enforces Law IX: Zero floating-air damage constants.
        // Striker properties (mass, speed, tip contact area, sharpness) drive physical excavation.
        var basaltTensor = VoxelMiningCrackMath.GetMaterialTensor(MaterialId.RockBasalt);

        // 1. Forged Iron Pickaxe: 2.2kg, 11.5 m/s, 15 mm² tip, 0.85 sharpness
        var ironPickaxe = new StrikerGeometry(2.2f, 11.5f, 15.0f, 0.85f, MaterialId.MetalIron);
        var pickaxeOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            striker: ironPickaxe,
            targetMaterial: basaltTensor,
            priorAccumulatedDamage: 0.0f
        );

        // Applied shear stress must exceed basalt shear yield, causing plastic damage progress or shattering fracture
        Assert.True(pickaxeOutcome.AppliedShearStressKpa > basaltTensor.ShearYield,
            $"Iron pickaxe shear stress ({pickaxeOutcome.AppliedShearStressKpa:N0} kPa) must exceed Basalt yield ({basaltTensor.ShearYield:N0} kPa)");
        Assert.True(pickaxeOutcome.StrikeType == DfStrikeResultType.PlasticDeformation || pickaxeOutcome.StrikeType == DfStrikeResultType.Shattered);
        Assert.True(pickaxeOutcome.ExcavationProgress > 0.05f, "Iron pickaxe must advance excavation progress");

        // 2. Bare Fists (Unarmed): 0.45kg, 5.5 m/s, 1800 mm² hand area, 0.01 sharpness
        var bareFists = new StrikerGeometry(0.45f, 5.5f, 1800.0f, 0.01f, MaterialId.Bone);
        var fistOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(
            striker: bareFists,
            targetMaterial: basaltTensor,
            priorAccumulatedDamage: 0.0f
        );

        // Bare fists cannot scratch solid basalt: applied shear is far below yield, resulting in deflection and 0 damage!
        Assert.True(fistOutcome.AppliedShearStressKpa < basaltTensor.ShearYield,
            $"Bare fist shear stress ({fistOutcome.AppliedShearStressKpa:N0} kPa) must be far below Basalt yield ({basaltTensor.ShearYield:N0} kPa)");
        Assert.Equal(DfStrikeResultType.Deflected, fistOutcome.StrikeType);
        Assert.True(fistOutcome.DamageDealt < 1.0f, "Deflected kinetic strike transfers negligible energy to the rock matrix");
        Assert.Equal(0.0f, fistOutcome.ExcavationProgress);
    }

    [Fact]
    public void VoxelPickaxe_DiscreteMicroVoxels_AndMassConservation_AdheresToLawX()
    {
        // 1. Honed Pickaxe (sharpening = 1.0)
        var sharpVoxels = VoxelToolModelGenerator.BuildAuthenticVoxelPickaxe(1.0f);
        Assert.True(sharpVoxels.Length >= 20, "Voxel pickaxe must be composed of authentic discrete micro-voxels");

        float sharpMass = VoxelToolModelGenerator.CalculateToolMassKg(sharpVoxels);
        Assert.InRange(sharpMass, 1.8f, 4.5f); // Authentic miner's heavy pickaxe mass range

        float sharpTipArea = VoxelToolModelGenerator.CalculateTipContactAreaMm2(1.0f);
        Assert.Equal(11.0f, sharpTipArea);

        // 2. Blunt/Worn Pickaxe (sharpening = 0.0)
        var bluntVoxels = VoxelToolModelGenerator.BuildAuthenticVoxelPickaxe(0.0f);
        float bluntMass = VoxelToolModelGenerator.CalculateToolMassKg(bluntVoxels);
        float bluntTipArea = VoxelToolModelGenerator.CalculateTipContactAreaMm2(0.0f);
        Assert.Equal(35.0f, bluntTipArea);

        // Sharpening grinds tip voxels inward: sharp tool has slightly less mass than blunt unground tool
        Assert.True(sharpMass <= bluntMass + 0.001f, "Whetting/sharpening consumes micro-voxel volume, conserving mass");

        // 3. Kinetic Shear Stress comparison against Basalt
        var sharpStriker = VoxelToolModelGenerator.GetAuthoritativeStriker(1.0f, 12.0f);
        var bluntStriker = VoxelToolModelGenerator.GetAuthoritativeStriker(0.0f, 12.0f);
        var basalt = VoxelMiningCrackMath.GetMaterialTensor(MaterialId.RockBasalt);

        var sharpOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(sharpStriker, basalt, 0.0f);
        var bluntOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(bluntStriker, basalt, 0.0f);

        // Concentrated tip contact area in sharp pickaxe must produce vastly higher shear stress
        Assert.True(sharpOutcome.AppliedShearStressKpa > bluntOutcome.AppliedShearStressKpa * 2.0f,
            $"Honed pickaxe shear ({sharpOutcome.AppliedShearStressKpa:N0} kPa) must be > 2x blunt pickaxe ({bluntOutcome.AppliedShearStressKpa:N0} kPa)");

        // 4. Progressive Volumetric Excavation (Multi-Strike Mining):
        // Iron Pickaxe against Basalt must yield ~0.08 to 0.12 progress per hit (requiring 8-12 hits to mine!)
        float pickaxeBasaltProgress = VoxelMiningCrackMath.CalculateIncrementalExcavationDamage(
            sharpStriker, basalt, MaterialId.RockBasalt, out var pickResult, out var _);
        Assert.InRange(pickaxeBasaltProgress, 0.06f, 0.14f);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, pickResult);

        // Bare fists on Basalt must deflect with 0 progress!
        var bareFists = new StrikerGeometry(0.45f, 5.5f, 1800.0f, 0.01f, MaterialId.Bone);
        float fistProgress = VoxelMiningCrackMath.CalculateIncrementalExcavationDamage(
            bareFists, basalt, MaterialId.RockBasalt, out var fistResult, out var _);
        Assert.Equal(0.0f, fistProgress);
        Assert.Equal(DfStrikeResultType.Deflected, fistResult);

        // Sledgehammer model must also exist and conserve mass
        var hammerVoxels = VoxelToolModelGenerator.BuildAuthenticVoxelSledgehammer();
        Assert.True(hammerVoxels.Length >= 14);
        float hammerMass = VoxelToolModelGenerator.CalculateToolMassKg(hammerVoxels);
        Assert.InRange(hammerMass, 3.5f, 6.0f);
    }
}
