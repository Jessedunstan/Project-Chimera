using System;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class UniversalKineticStrikerTests
{
    [Fact]
    public void UniversalShearEquation_EvaluatesCorrectStress()
    {
        // Mass = 2.0 kg, Vel = 15.0 m/s -> Momentum = 30.0 kg*m/s
        // Sharpness = 0.85
        // Area = 2.0 mm² = 2e-6 m²
        // dt = 0.001 s (1 ms)
        // Peak force = (30.0 * 0.85) / 0.001 = 25,500 N
        // Tau (Pa) = 25,500 / 2e-6 = 12,750,000,000 Pa
        // Tau (kPa) = 12,750,000 kPa
        var striker = new StrikerGeometry(
            massKg: 2.0f,
            velocityMs: 15.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.85f
        );

        float calculatedShearKpa = UniversalKineticStrikerEngine.CalculateShearStressKpa(in striker);
        const float expectedShearKpa = 12_750_000.0f;

        Assert.True(MathF.Abs(expectedShearKpa - calculatedShearKpa) < 5.0f, $"Calculated {calculatedShearKpa} vs Expected {expectedShearKpa}");
        Assert.Equal(30.0f, striker.Momentum, precision: 3);
        Assert.Equal(225.0f, striker.KineticEnergyJoules, precision: 2);
    }

    [Fact]
    public void VoxelExcavation_PickaxeShattersGranite_WeakFistDeflects()
    {
        var granite = DfMaterialManifest.Get(DfMaterialManifest.MatGranite);

        // 1. Pickaxe strike: high velocity, concentrated chisel tip (2 mm²), sharpness 0.85
        var pickaxe = StrikerGeometry.CreatePickaxe(massKg: 2.0f, velocityMs: 16.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.85f);
        var pickOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(in pickaxe, in granite);

        Assert.True(pickOutcome.IsExcavated, "Pickaxe chisel tip must concentrate sufficient shear stress to shatter granite");
        Assert.Equal(DfStrikeResultType.Shattered, pickOutcome.StrikeType);
        Assert.Equal(1.0f, pickOutcome.ExcavationProgress);
        Assert.True(pickOutcome.AppliedShearStressKpa >= granite.ShearFracture);

        // 2. Weak unarmed strike: mass 0.5 kg, vel 3.0 m/s, wide contact area 1500 mm², blunt sharpness 0.01
        var fist = new StrikerGeometry(massKg: 0.5f, velocityMs: 3.0f, contactAreaMm2: 1500.0f, sharpnessRatio: 0.01f);
        var fistOutcome = UniversalKineticStrikerEngine.EvaluateVoxelExcavation(in fist, in granite);

        Assert.False(fistOutcome.IsExcavated, "Unarmed blunt strike must deflect against granite");
        Assert.Equal(DfStrikeResultType.Deflected, fistOutcome.StrikeType);
        Assert.True(fistOutcome.ExcavationProgress < 0.05f);
        Assert.True(fistOutcome.AppliedShearStressKpa < granite.ShearYield);
    }

    [Fact]
    public void VoxelWorld_MineVoxelWithStriker_FracturesRockAndReplacesWithAir()
    {
        var world = new VoxelWorld();
        const int targetX = 4;
        const int targetY = 8;
        const int targetZ = 12;

        world.PlaceVoxel(targetX, targetY, targetZ, MaterialId.RockLimestone);
        Assert.False(world.GetVoxel(targetX, targetY, targetZ).IsAir);

        // Attempt excavation with blunt gentle punch
        var bluntStrike = new StrikerGeometry(massKg: 0.4f, velocityMs: 2.0f, contactAreaMm2: 2000.0f, sharpnessRatio: 0.01f);
        bool minedGentle = world.MineVoxelWithStriker(targetX, targetY, targetZ, in bluntStrike, out var matGentle, out var gentleOutcome);

        Assert.False(minedGentle);
        Assert.False(gentleOutcome.IsExcavated);
        Assert.Equal(MaterialId.RockLimestone, matGentle);
        Assert.False(world.GetVoxel(targetX, targetY, targetZ).IsAir, "Limestone block must remain solid after gentle strike");

        // Excavate with standard pickaxe geometry
        var pickaxe = StrikerGeometry.CreatePickaxe(massKg: 1.8f, velocityMs: 15.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.85f);
        bool minedPick = world.MineVoxelWithStriker(targetX, targetY, targetZ, in pickaxe, out var matPick, out var pickOutcome);

        Assert.True(minedPick);
        Assert.True(pickOutcome.IsExcavated);
        Assert.Equal(MaterialId.RockLimestone, matPick);
        Assert.True(world.GetVoxel(targetX, targetY, targetZ).IsAir, "Limestone block must be replaced with Air upon excavation");
    }

    [Fact]
    public void AnatomicalStrike_UnifiedShearStress_CutsFleshSeveringBone()
    {
        var limb = new DfBodyPartAnatomy(
            partId: 1,
            parentPartId: 0,
            skin: new DfTissueLayer(DfTissueType.Skin, thicknessMm: 2.0f, vascularity: 0.2f, materialCode: 201),
            fat: new DfTissueLayer(DfTissueType.Fat, thicknessMm: 5.0f, vascularity: 0.1f, materialCode: 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, thicknessMm: 25.0f, vascularity: 0.8f, materialCode: 203),
            bone: new DfTissueLayer(DfTissueType.Bone, thicknessMm: 20.0f, vascularity: 0.3f, materialCode: 204)
        );

        // Heavy high-velocity battleaxe strike (mass 3.0 kg, velocity 45 m/s, sharp edge 10 mm², sharpness 0.9)
        var battleaxe = StrikerGeometry.CreateBattleaxe(massKg: 3.0f, velocityMs: 45.0f, edgeAreaMm2: 10.0f, sharpnessRatio: 0.90f);
        var wound = UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(ref limb, in battleaxe);

        Assert.True(wound.SeveredLimb, "Battleaxe strike must sever limb under universal shear stress");
        Assert.True(wound.BoneFractured);
        Assert.True(limb.IsAmputated);
        Assert.True(wound.BleedRateAddedMlPerTick >= 5.0f, "Severed limb must trigger catastrophic arterial hemorrhage");
        Assert.True(wound.PainInflicted >= 100.0f);
    }

    [Fact]
    public void BluntImpact_Warhammer_FracturesBoneWithoutAmputation()
    {
        var limb = new DfBodyPartAnatomy(
            partId: 2,
            parentPartId: 0,
            skin: new DfTissueLayer(DfTissueType.Skin, thicknessMm: 2.0f, vascularity: 0.2f, materialCode: 201),
            fat: new DfTissueLayer(DfTissueType.Fat, thicknessMm: 5.0f, vascularity: 0.1f, materialCode: 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, thicknessMm: 25.0f, vascularity: 0.8f, materialCode: 203),
            bone: new DfTissueLayer(DfTissueType.Bone, thicknessMm: 20.0f, vascularity: 0.3f, materialCode: 204)
        );

        // Platinum Warhammer strike: heavy mass 5.0 kg, velocity 30 m/s, broad blunt contact area 40 mm², low sharpness 0.02
        var warhammer = StrikerGeometry.CreateWarhammer(massKg: 5.0f, velocityMs: 30.0f, contactAreaMm2: 40.0f, sharpnessRatio: 0.02f);
        var wound = UniversalKineticStrikerEngine.EvaluateAnatomicalStrike(ref limb, in warhammer, strikerDensityKgM3: 21450.0f);

        Assert.True(wound.BoneFractured, "Dense platinum warhammer must fracture bone via compressive shockwave");
        Assert.False(wound.SeveredLimb, "Blunt crush cannot cleanly amputate or slice off limbs");
        Assert.False(limb.IsAmputated);
        Assert.True(wound.PainInflicted >= 50.0f);
    }

    [Fact]
    public void BatchExcavation_ZeroAllocationSpanPerformance()
    {
        const int strikeCount = 64;
        Span<StrikerGeometry> strikers = stackalloc StrikerGeometry[strikeCount];
        Span<DfMaterialTensor> targets = stackalloc DfMaterialTensor[strikeCount];
        Span<VoxelExcavationOutcome> outcomes = stackalloc VoxelExcavationOutcome[strikeCount];

        var pickaxe = StrikerGeometry.CreatePickaxe();
        var sandstone = DfMaterialManifest.Get(DfMaterialManifest.MatSandstone);

        for (int i = 0; i < strikeCount; i++)
        {
            strikers[i] = pickaxe;
            targets[i] = sandstone;
        }

        int processed = UniversalKineticStrikerEngine.EvaluateVoxelExcavationBatch(strikers, targets, outcomes);

        Assert.Equal(strikeCount, processed);
        for (int i = 0; i < strikeCount; i++)
        {
            Assert.True(outcomes[i].IsExcavated);
            Assert.Equal(DfStrikeResultType.Shattered, outcomes[i].StrikeType);
        }
    }

    [Fact]
    public void ContinuousSliders_ScaleStrikerPhysics()
    {
        var basePick = StrikerGeometry.CreatePickaxe(massKg: 1.5f, velocityMs: 12.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.80f);

        // Evaluate continuous slider multipliers
        float massMult = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.StrikerMassMultiplierSliderId, 1.0f); // 3.0x
        float velMult = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.StrikerVelocityMultiplierSliderId, 1.0f); // 3.0x
        float sharpMult = DfSliderDefinitions.EvaluateSliderMultiplier(DfSliderDefinitions.StrikerSharpnessMultiplierSliderId, 1.0f); // 4.0x

        var superPick = basePick.WithSliders(massMult, velMult, sharpMult);

        float baseShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in basePick);
        float superShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in superPick);

        // Momentum scales by massMult * velMult = 9x; Sharpness scales by 4x -> Total stress scales by 36x
        Assert.True(superShear > baseShear * 30.0f, "Supercharged sliders must produce dramatic continuous stress amplification");
    }

    [Fact]
    public void AcousticImpedance_ContactDuration_ClampsToPhysicalBounds()
    {
        // Granite: High Young's modulus, dense rock
        var granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);
        float acousticSpeed = granite.AcousticSpeedMs;
        Assert.True(acousticSpeed > 1000.0f, $"Acoustic speed in granite must be supersonic: {acousticSpeed} m/s");

        // Small chisel tip (1 mm²): R_tip ~ 0.564 mm -> very fast wave transit, clamps to lower bound 0.2ms
        var smallTipChisel = StrikerGeometry.CreateChisel(massKg: 1.0f, velocityMs: 10.0f, tipAreaMm2: 1.0f);
        float dtSmall = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in smallTipChisel, in granite);
        Assert.Equal(UniversalKineticStrikerEngine.MinContactDurationSeconds, dtSmall); // 0.0002s = 0.2ms

        // Broad flat hammer face (2500 mm²): R_tip ~ 28.2 mm on soft soil -> slow acoustic transit, clamps to upper bound 3.0ms
        var softSoil = MaterialRegistry.GetProperties(MaterialId.SoilPeat);
        var broadHammer = StrikerGeometry.CreateWarhammer(massKg: 4.0f, velocityMs: 8.0f, contactAreaMm2: 2500.0f);
        float dtBroad = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in broadHammer, in softSoil);
        Assert.Equal(UniversalKineticStrikerEngine.MaxContactDurationSeconds, dtBroad); // 0.0030s = 3.0ms

        // Analytical formula test: dt = 2.0 * R_tip / sqrt(E / rho)
        float rTip = 0.005f; // 5 mm
        float eTarget = 4e9f; // 4 GPa
        float rhoTarget = 2500f; // 2500 kg/m³
        // acousticSpeed = sqrt(4e9 / 2500) = sqrt(1,600,000) = 1264.91 m/s
        // dt = (2.0 * 0.005) / 1264.91 = 0.01 / 1264.91 = 0.0000079s -> clamped to Min 0.2ms
        float dtAnalytical = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(rTip, eTarget, rhoTarget);
        Assert.True(dtAnalytical >= 0.0002f && dtAnalytical <= 0.0030f);
    }

    [Fact]
    public void VoxelWorld_SubFractureStrike_AccumulatesPlasticStrainInCustomData()
    {
        var world = new VoxelWorld();
        const int wx = 10, wy = 5, wz = 15;

        // Place a solid block with well-defined yield and fracture gap (Clay: yield=150 kPa, fracture=300 kPa)
        world.PlaceVoxel(wx, wy, wz, MaterialId.SoilClay);
        var initialVoxel = world.GetVoxel(wx, wy, wz);
        Assert.Equal(0, initialVoxel.CustomData);
        Assert.False(initialVoxel.IsAir);

        // Striker designed to land squarely within sub-fracture plastic window (tau_yield <= tau < tau_fracture)
        // For Clay: yield = 150 kPa, fracture = 300 kPa.
        // With mass=0.40 kg, vel=1.6 m/s -> momentum=0.64. Area=100 mm², sharpness=0.01
        // Acoustic speed in clay ~ 33.3 m/s, R_tip ~ 5.64 mm -> dt ~ 0.338 ms.
        // tau ~ 189 kPa (between Clay yield 150 kPa and fracture 300 kPa)
        var subFractureTool = new StrikerGeometry(
            massKg: 0.40f,
            velocityMs: 1.6f,
            contactAreaMm2: 100.0f,
            sharpnessRatio: 0.01f,
            strikerMaterial: MaterialId.MetalIron
        );

        // First sub-fracture strike: does NOT excavate the voxel
        bool minedFirst = world.MineVoxelWithStriker(wx, wy, wz, in subFractureTool, out var matFirst, out var outcomeFirst);
        Assert.False(minedFirst);
        Assert.False(outcomeFirst.IsExcavated);
        Assert.Equal(DfStrikeResultType.PlasticDeformation, outcomeFirst.StrikeType);

        // Verify residual micro-fissure strain was written to Voxel.CustomData
        var damagedVoxel = world.GetVoxel(wx, wy, wz);
        Assert.False(damagedVoxel.IsAir);
        Assert.True(damagedVoxel.CustomData.StrainQuantum > 0, "Sub-fracture strike must write residual micro-fissure strain into Voxel.CustomData");
        Assert.Equal(outcomeFirst.ResidualStrain6Bit, damagedVoxel.CustomData.StrainQuantum);

        // Second sub-fracture strike: accumulates on top of existing CustomData strain
        bool minedSecond = world.MineVoxelWithStriker(wx, wy, wz, in subFractureTool, out var matSecond, out var outcomeSecond);

        // The second strike should either increase strain or achieve fracture
        if (!minedSecond)
        {
            var voxelStrike2 = world.GetVoxel(wx, wy, wz);
            Assert.True(voxelStrike2.CustomData.StrainQuantum > damagedVoxel.CustomData.StrainQuantum, "Consecutive sub-fracture strikes must accumulate strain");

            // Third strike fractures the block
            bool minedThird = world.MineVoxelWithStriker(wx, wy, wz, in subFractureTool, out var matThird, out var outcomeThird);
            Assert.True(minedThird || world.GetVoxel(wx, wy, wz).CustomData.StrainQuantum > voxelStrike2.CustomData.StrainQuantum);
        }
        else
        {
            Assert.True(minedSecond);
            Assert.True(outcomeSecond.IsExcavated);
            Assert.True(world.GetVoxel(wx, wy, wz).IsAir, "Accumulated plastic strain reaching 100% must fracture the block into Air");
        }
    }

    [Fact]
    public void NewtonThirdLaw_DullsStriker_WhenTargetHardnessExceedsStrikerHardness()
    {
        var world = new VoxelWorld();

        // 1. Striker of soft Lead (Hardness = 10,000 kPa) striking hard Granite (Hardness = 130,000 kPa)
        var leadChisel = new StrikerGeometry(
            massKg: 1.0f,
            velocityMs: 12.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.90f,
            strikerMaterial: MaterialId.MetalLead
        );

        world.PlaceVoxel(0, 0, 0, MaterialId.RockGranite);
        world.MineVoxelWithStriker(0, 0, 0, in leadChisel, out _, out var outcomeLead, out var dulledLeadChisel);

        // Newton's third law: target rock hardness (130,000) > tool hardness (10,000) -> tool dulls!
        Assert.True(dulledLeadChisel.SharpnessRatio < leadChisel.SharpnessRatio,
            $"Lead chisel must dull when striking harder granite: {dulledLeadChisel.SharpnessRatio} vs {leadChisel.SharpnessRatio}");

        // 2. Striker of hard Steel (Hardness = 1,505,000 kPa) striking softer Limestone (Hardness = 80,000 kPa)
        var steelChisel = new StrikerGeometry(
            massKg: 1.0f,
            velocityMs: 12.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.90f,
            strikerMaterial: MaterialId.MetalSteel
        );

        world.PlaceVoxel(1, 0, 0, MaterialId.RockLimestone);
        world.MineVoxelWithStriker(1, 0, 0, in steelChisel, out _, out var outcomeSteel, out var dulledSteelChisel);

        // Steel is much harder than limestone -> tool sharpness is preserved with ZERO dulling!
        Assert.Equal(steelChisel.SharpnessRatio, dulledSteelChisel.SharpnessRatio, precision: 4);
    }

    [Fact]
    public void NewtonThirdLaw_DullingIsProportionalToTransferredImpulse()
    {
        // Compare dulling at low impulse vs high impulse against the same hard target
        float targetHardness = 5_000_000f; // Diamond hardness
        float strikerHardness = 540_000f;  // Iron hardness

        float impulseLow = 10.0f;  // 10 N·s
        float impulseHigh = 20.0f; // 20 N·s (exactly double)

        float dullingLow = UniversalKineticStrikerEngine.CalculateSharpnessDulling(targetHardness, strikerHardness, impulseLow);
        float dullingHigh = UniversalKineticStrikerEngine.CalculateSharpnessDulling(targetHardness, strikerHardness, impulseHigh);

        Assert.True(dullingLow > 0.0f);
        Assert.True(dullingHigh > 0.0f);
        // Proportionality check: double impulse = double dulling
        Assert.Equal(dullingLow * 2.0f, dullingHigh, precision: 4);
    }

    [Fact]
    public void StrikerGeometry_SectionalDensityAndDrag_Aerodynamics()
    {
        // 1. Aerodynamic arrow (high SD, low Cd)
        var arrow = StrikerGeometry.CreateArrow(massKg: 0.045f, velocityMs: 65.0f, tipAreaMm2: 2.5f, sharpnessRatio: 1.25f);
        Assert.Equal(0.22f, arrow.BallisticDragCoefficient);
        Assert.Equal(850.0f, arrow.SectionalDensity);
        float arrowDrag = arrow.CalculateDragDeceleration();
        Assert.True(arrowDrag > 0.0f);

        // 2. Heavy blunt falling boulder (high mass, high Cd, moderate SD)
        var boulder = StrikerGeometry.CreateFallingBoulder(massKg: 85.0f, velocityMs: 15.0f);
        Assert.Equal(0.47f, boulder.BallisticDragCoefficient);
        Assert.Equal(680.0f, boulder.SectionalDensity);

        // 3. Catapult boulder vs Ballista spear
        var catapultStone = StrikerGeometry.CreateCatapultBoulder(massKg: 40.0f, velocityMs: 28.0f);
        var ballistaBolt = StrikerGeometry.CreateBallistaBolt(massKg: 12.0f, velocityMs: 55.0f);

        Assert.Equal(0.47f, catapultStone.BallisticDragCoefficient);
        Assert.Equal(0.20f, ballistaBolt.BallisticDragCoefficient);
        Assert.True(ballistaBolt.SectionalDensity > catapultStone.SectionalDensity, "Slender ballista spear has much higher sectional density than rough stone boulder");

        // Drag deceleration formula check: a_drag = 0.5 * rho * v² * (Cd / SD)
        float expectedCatapultDrag = 0.5f * 1.225f * (28.0f * 28.0f) * (0.47f / 550.0f);
        Assert.Equal(expectedCatapultDrag, catapultStone.CalculateDragDeceleration(), precision: 3);
    }

    [Fact]
    public void HighKineticImpact_SolidRock_ShattersAndGeneratesUnmanagedShrapnel()
    {
        var granite = DfMaterialManifest.Get(DfMaterialManifest.MatGranite);
        var catapultBoulder = StrikerGeometry.CreateCatapultBoulder(massKg: 40.0f, velocityMs: 28.0f);

        // Boulder carries ~15.6 kJ kinetic energy
        Assert.True(catapultBoulder.KineticEnergyJoules > 15000.0f);

        Span<ShrapnelFragment> fragmentBuffer = stackalloc ShrapnelFragment[16];
        var impactPos = new System.Numerics.Vector3(10, 0, 10);
        var impactNorm = new System.Numerics.Vector3(0, 1, 0); // Upward reflection normal

        int generated = UniversalKineticStrikerEngine.GenerateRockShatterShrapnel(
            in catapultBoulder,
            in granite,
            impactPos,
            impactNorm,
            fragmentBuffer,
            sourceMaterialCode: (ushort)DfMaterialManifest.MatGranite
        );

        Assert.True(generated > 0, "High-kinetic impact shattering rock must generate secondary shrapnel fragments");
        Assert.Equal(16, generated);

        for (int i = 0; i < generated; i++)
        {
            var frag = fragmentBuffer[i];
            Assert.True(frag.Speed > 10.0f, "Shrapnel must eject with high velocity");
            Assert.True(frag.KineticEnergyJoules > 0.0f);
            Assert.True(frag.SharpnessRatio >= 1.20f, "Fractured rock splinters must have sharp jagged edges");
            // Reflection normal verification: Y velocity must be positive (ejecting upward away from floor)
            Assert.True(frag.Velocity.Y > 0.0f, "Fragments must eject along the hemispherical normal cone");
        }
    }

    [Fact]
    public void LowKineticStrike_SolidRock_ProducesZeroShrapnel()
    {
        var granite = DfMaterialManifest.Get(DfMaterialManifest.MatGranite);
        // Weak strike: 0.5 kg fist, 3 m/s, wide area -> tau << granite shear fracture
        var weakStrike = new StrikerGeometry(massKg: 0.5f, velocityMs: 3.0f, contactAreaMm2: 1500.0f, sharpnessRatio: 0.01f);

        Span<ShrapnelFragment> fragmentBuffer = stackalloc ShrapnelFragment[16];
        int generated = UniversalKineticStrikerEngine.GenerateRockShatterShrapnel(
            in weakStrike,
            in granite,
            System.Numerics.Vector3.Zero,
            System.Numerics.Vector3.UnitY,
            fragmentBuffer
        );

        Assert.Equal(0, generated);
    }

    [Fact]
    public void ShrapnelDispersion_InflictsAnatomicalWoundsOnNearbyPawn()
    {
        var limb = new DfBodyPartAnatomy(
            partId: 10,
            parentPartId: 0,
            skin: new DfTissueLayer(DfTissueType.Skin, thicknessMm: 2.0f, vascularity: 0.2f, materialCode: 201),
            fat: new DfTissueLayer(DfTissueType.Fat, thicknessMm: 4.0f, vascularity: 0.1f, materialCode: 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, thicknessMm: 20.0f, vascularity: 0.8f, materialCode: 203),
            bone: new DfTissueLayer(DfTissueType.Bone, thicknessMm: 15.0f, vascularity: 0.3f, materialCode: 204)
        );

        // High-velocity jagged rock fragment (0.15 kg, 85 m/s, 2 mm² tip, razor sharpness 1.6)
        var fragment = new ShrapnelFragment(
            position: new System.Numerics.Vector3(0, 0, 0),
            velocity: new System.Numerics.Vector3(0, 0, 85.0f),
            massKg: 0.15f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 1.6f,
            ballisticDragCoefficient: 0.75f,
            sectionalDensity: 500.0f
        );

        // Impact pawn at 2.5 meters distance
        var wound = UniversalKineticStrikerEngine.EvaluateShrapnelAnatomicalStrike(
            ref limb,
            in fragment,
            distanceMeters: 2.5f
        );

        Assert.True(wound.PenetratedLayerIndex >= 0, "Jagged high-velocity shrapnel must penetrate tissue");
        Assert.True(wound.PainInflicted > 0.0f);
        Assert.True(wound.BleedRateAddedMlPerTick > 0.0f, "Tissue laceration must cause bleeding");
        Assert.True(limb.CurrentBleedRateMlPerTick > 0.0f);
        Assert.True(limb.PainLevel > 0.0f);
    }

    [Fact]
    public void ShrapnelFlightDistance_AttenuatesVelocityViaBallisticDrag()
    {
        var limbClose = new DfBodyPartAnatomy(
            partId: 1, parentPartId: 0,
            skin: new DfTissueLayer(DfTissueType.Skin, 2f, 0.2f, 201),
            fat: new DfTissueLayer(DfTissueType.Fat, 4f, 0.1f, 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, 20f, 0.8f, 203),
            bone: new DfTissueLayer(DfTissueType.Bone, 15f, 0.3f, 204)
        );

        var limbFar = new DfBodyPartAnatomy(
            partId: 2, parentPartId: 0,
            skin: new DfTissueLayer(DfTissueType.Skin, 2f, 0.2f, 201),
            fat: new DfTissueLayer(DfTissueType.Fat, 4f, 0.1f, 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, 20f, 0.8f, 203),
            bone: new DfTissueLayer(DfTissueType.Bone, 15f, 0.3f, 204)
        );

        var fragment = new ShrapnelFragment(
            position: System.Numerics.Vector3.Zero,
            velocity: new System.Numerics.Vector3(0, 0, 35.0f),
            massKg: 0.05f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 1.4f,
            ballisticDragCoefficient: 0.85f,
            sectionalDensity: 4.0f
        );

        var woundClose = UniversalKineticStrikerEngine.EvaluateShrapnelAnatomicalStrike(ref limbClose, in fragment, distanceMeters: 0.5f);
        var woundFar = UniversalKineticStrikerEngine.EvaluateShrapnelAnatomicalStrike(ref limbFar, in fragment, distanceMeters: 35.0f);

        Assert.True(woundClose.RemainingMomentum > woundFar.RemainingMomentum, "Aerodynamic drag must attenuate impact momentum over distance");
    }

    [Fact]
    public void DfSiegeBallisticsEngine_Step_AppliesAtmosphericDragAndTrajectory()
    {
        var projectile = new Chimera.Core.Macro.Siege.DfSiegeProjectile(
            projectileId: 501,
            type: Chimera.Core.Macro.Siege.DfSiegeEngineType.Catapult,
            materialId: (ushort)DfMaterialManifest.MatGranite,
            massKg: 40.0f,
            position: new System.Numerics.Vector3(0, 5.0f, 0),
            velocity: new System.Numerics.Vector3(25.0f, 15.0f, 0)
        );

        var projBuffer = new Chimera.Core.Macro.Siege.DfSiegeProjectile[] { projectile };

        // Step 60 ticks (1.0 sec)
        for (int i = 0; i < 60; i++)
        {
            Chimera.Core.Macro.Siege.DfSiegeBallisticsEngine.Step(projBuffer, floorY: 0.0f);
        }

        Assert.True(projBuffer[0].Position.X > 20.0f, "Boulder must travel horizontally");
        Assert.True(projBuffer[0].Velocity.Y < 15.0f, "Gravity must pull projectile downward");
    }

    [Fact]
    public void VoxelWorld_ImpactVoxelWithHighKineticProjectile_ExcavatesAndEmitsShrapnel()
    {
        var world = new VoxelWorld();
        const int tx = 8, ty = 4, tz = 16;

        world.PlaceVoxel(tx, ty, tz, MaterialId.RockGranite);
        Assert.False(world.GetVoxel(tx, ty, tz).IsAir);

        var catapultBoulder = StrikerGeometry.CreateCatapultBoulder(massKg: 45.0f, velocityMs: 32.0f);
        Span<ShrapnelFragment> shrapnel = stackalloc ShrapnelFragment[8];

        bool fractured = world.ImpactVoxelWithHighKineticProjectile(
            tx, ty, tz,
            in catapultBoulder,
            impactNormal: new System.Numerics.Vector3(0, 0, -1),
            outShrapnel: shrapnel,
            out var minedMat,
            out var outcome,
            out int shrapnelCount
        );

        Assert.True(fractured);
        Assert.True(outcome.IsExcavated);
        Assert.Equal(MaterialId.RockGranite, minedMat);
        Assert.True(world.GetVoxel(tx, ty, tz).IsAir, "Shattered rock voxel must become Air");
        Assert.True(shrapnelCount > 0, "Catastrophic fracture must generate secondary shrapnel fragments");
    }

    [Fact]
    public void VoxelWorld_StatefulHotbarMining_AppliesProgressiveNewtonDulling_AndHoneRestoration()
    {
        var world = new VoxelWorld();
        const int tx = 5, ty = 2, tz = 5;

        // Place hard rock (Granite: hardness ~10,000 kPa)
        world.PlaceVoxel(tx, ty, tz, MaterialId.RockGranite);

        // Active tool: Pickaxe with soft lead head (Hardness 50,000 kPa < Granite 130,000 kPa)
        var leadPick = new StrikerGeometry(
            massKg: 1.8f,
            velocityMs: 14.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.85f,
            strikerMaterial: MaterialId.MetalLead
        );

        float initialSharpness = leadPick.SharpnessRatio;

        // Mine voxel with stateful Newton third law output
        bool mined = world.MineVoxelWithStriker(
            tx, ty, tz,
            in leadPick,
            out var minedMat,
            out var outcome,
            out var dulledStriker,
            priorAccumulatedDamage: 0.0f
        );

        Assert.Equal(MaterialId.RockGranite, minedMat);
        Assert.True(dulledStriker.SharpnessRatio < initialSharpness, "Striking harder granite with softer lead pick must dull sharpness");
        Assert.True(outcome.TransferredMomentum > 0.0f, "Impact must transfer physical momentum");

        // Verify whetstone honing restoration
        var honedStriker = dulledStriker.WithSharpness(initialSharpness);
        Assert.Equal(initialSharpness, honedStriker.SharpnessRatio);
    }

    [Fact]
    public void VoxelWorld_StrikingSofterRock_IncursZeroNewtonDulling()
    {
        var world = new VoxelWorld();
        const int tx = 5, ty = 2, tz = 5;

        // Place soft rock (Limestone: hardness ~4,500 kPa)
        world.PlaceVoxel(tx, ty, tz, MaterialId.RockLimestone);

        // Tool: High-hardness Iron pickaxe (Hardness ~7,000 kPa > Limestone 4,500 kPa)
        var ironPick = new StrikerGeometry(
            massKg: 1.8f,
            velocityMs: 14.0f,
            contactAreaMm2: 2.0f,
            sharpnessRatio: 0.85f,
            strikerMaterial: MaterialId.MetalIron
        );

        world.MineVoxelWithStriker(
            tx, ty, tz,
            in ironPick,
            out var minedMat,
            out var outcome,
            out var resultingStriker
        );

        Assert.Equal(MaterialId.RockLimestone, minedMat);
        Assert.Equal(ironPick.SharpnessRatio, resultingStriker.SharpnessRatio, precision: 4);
    }

    [Fact]
    public void StrikerGeometry_WithMass_ErosionAndAnvilReforgeMetallurgy()
    {
        var pick = StrikerGeometry.CreatePickaxe(massKg: 1.80f, velocityMs: 14.0f, tipAreaMm2: 2.0f, sharpnessRatio: 0.85f);
        float pristineMass = pick.MassKg;
        float pristineDensity = pick.SectionalDensity;

        // Simulate 20 whetstone honing grinding cycles (0.05% mass loss per cycle)
        var current = pick;
        for (int i = 0; i < 20; i++)
        {
            float erodedMass = current.MassKg * (1.0f - 0.0005f);
            current = current.WithMass(erodedMass).WithSharpness(0.85f);
        }

        Assert.True(current.MassKg < pristineMass, "Repeated whetstone honing must erode tool head mass");
        Assert.True(current.SectionalDensity < pristineDensity, "Sectional density must scale with eroded mass");
        Assert.Equal(0.85f, current.SharpnessRatio, precision: 3);

        // Anvil Reforge: restore mass to 100% pristine
        var reforged = current.WithMass(pristineMass);
        Assert.Equal(pristineMass, reforged.MassKg, precision: 4);
        Assert.Equal(pristineDensity, reforged.SectionalDensity, precision: 4);
        Assert.Equal(pick.Momentum, reforged.Momentum, precision: 4);
    }
}
