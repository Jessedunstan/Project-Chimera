using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Territory;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class PhysicalWrestlingAndFractureTests
{
    [Fact]
    public void Test_PhysicalGrappleJoint_EvaluatesTensionAndDamping()
    {
        // 1. Arrange joint with 0.40m rest distance, stiffness 300 N/m, damping 25 N/(m/s)
        var joint = new PhysicalGrappleJoint(
            attackerEntityId: 101,
            defenderEntityId: 202,
            attackerSocketId: 0, // Jaw
            defenderSocketId: 6, // Left Ear
            restDistanceMeters: 0.40f,
            springStiffnessK: 300.0f,
            dampingCoefficient: 25.0f,
            maxTensionBreakForce: 2000.0f);

        Vector3 posAttacker = new(0f, 1.5f, 0f);
        Vector3 velAttacker = Vector3.Zero;
        Vector3 posDefender = new(0f, 1.5f, 0.90f); // Stretch = 0.90 - 0.40 = 0.50m
        Vector3 velDefender = new(0f, 0f, 2.0f);    // Moving away at 2 m/s

        // 2. Act
        Vector3 forceOnDefender = joint.EvaluateTension(posAttacker, velAttacker, posDefender, velDefender, out float tensionMag);

        // 3. Assert
        // Expected spring force: 300 * 0.50 = 150 N
        // Relative velocity: Defender moving away (+Z), dir is toward attacker (-Z).
        // Dot(relVel, dir) = Dot((0, 0, 2), (0, 0, -1)) = -2.
        // Damper force = 25 * (-2) = -50 N.
        // Net force magnitude along dir = 150 - 50 = 100 N towards attacker.
        Assert.True(tensionMag > 0f);
        Assert.True(forceOnDefender.Z < 0f, "Force on defender should pull towards attacker along -Z");
        Assert.Equal(1, joint.IsActive);
    }

    [Fact]
    public void Test_PhysicalGrappleJoint_MassWeightedDisplacements()
    {
        var joint = new PhysicalGrappleJoint(1, 2, 0, 1);
        Vector3 force = new(0f, 0f, -100f);
        float massAttacker = 80.0f; // 80 kg attacker
        float massDefender = 20.0f; // 20 kg small defender / creature
        float dt = 1.0f / 60.0f;

        joint.CalculateDisplacements(force, massAttacker, massDefender, dt, out var dispAttacker, out var dispDefender);

        // Defender displacement should be significantly larger than attacker displacement (inversely proportional to mass)
        Assert.True(dispDefender.Length() > dispAttacker.Length());
        Assert.True(dispDefender.Z < 0f, "Defender pulled towards -Z");
        Assert.True(dispAttacker.Z > 0f, "Attacker pulled towards +Z (Newton's 3rd law)");
    }

    [Fact]
    public void Test_PhysicalGrappleJoint_BreaksWhenTensionExceedsThreshold()
    {
        var joint = new PhysicalGrappleJoint(
            attackerEntityId: 1,
            defenderEntityId: 2,
            attackerSocketId: 0,
            defenderSocketId: 1,
            restDistanceMeters: 0.5f,
            springStiffnessK: 500f,
            dampingCoefficient: 0f,
            maxTensionBreakForce: 1000f);

        Vector3 posAttacker = Vector3.Zero;
        Vector3 posDefender = new(0f, 0f, 5.0f); // 4.5m stretch -> 2250 N > 1000 N max break force

        Vector3 force = joint.EvaluateTension(posAttacker, Vector3.Zero, posDefender, Vector3.Zero, out float tension);

        Assert.Equal(0, joint.IsActive);
        Assert.Equal(0f, tension);
        Assert.Equal(Vector3.Zero, force);
    }

    [Fact]
    public void Test_DfTwistingBiteEvaluator_SubYieldInflictsNoFracture()
    {
        var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 2, parentPartId: 1);

        // Gentle bite: 15 N force, 0.5 Nm torque on 40mm limb
        var outcome = DfTwistingBiteEvaluator.EvaluateBiteTorque(
            ref limb,
            biteForceNewtons: 15.0f,
            twistTorqueNm: 0.5f,
            extremityRadiusMeters: 0.04f);

        Assert.False(outcome.SeveredLimb);
        Assert.False(outcome.BoneFractured);
        Assert.False(limb.IsAmputated);
        Assert.Equal(0f, outcome.BleedRateAddedMlPerTick);
    }

    [Fact]
    public void Test_DfTwistingBiteEvaluator_HighTorqueTwistFracturesAndSeversEar()
    {
        var ear = DfBodyPartAnatomy.CreateEarOrCartilageAppendage(partId: 6, parentPartId: 1);

        // Savage predatory bite: 650 N bite force, 120 Nm torque on thin 8mm ear cartilage appendage
        var outcome = DfTwistingBiteEvaluator.EvaluateBiteTorque(
            ref ear,
            biteForceNewtons: 650.0f,
            twistTorqueNm: 120.0f,
            extremityRadiusMeters: 0.008f);

        Assert.True(outcome.SeveredLimb, "Ear cartilage should be completely severed by savage twisting bite");
        Assert.True(outcome.BoneFractured, "Cartilage structural layer should be fractured");
        Assert.True(ear.IsAmputated);
        Assert.True(outcome.BleedRateAddedMlPerTick > 0f);
        Assert.True(outcome.PainInflicted > 0f);
    }

    [Fact]
    public void Test_SeveredVoxelGibEntity_SweptAabbBouncesAndSettles()
    {
        var world = new VoxelWorld();
        // Create 8x8 limestone floor at Y = 0
        for (int x = -4; x <= 4; x++)
        {
            for (int z = -4; z <= 4; z++)
            {
                world.PlaceVoxel(x, 0, z, MaterialId.RockLimestone);
            }
        }

        // Spawn limb gib at Y = 3.0 falling towards floor
        var gib = SeveredVoxelGibEntity.CreateLimbGib(
            formerOwnerId: 55,
            partId: 2,
            position: new Vector3(0f, 3.0f, 0f),
            initialVelocity: new Vector3(1.0f, -4.0f, 0.5f),
            spawnedTick: 100);

        float totalBloodDischarged = 0.0f;
        // Step for 120 micro-ticks (2 seconds)
        for (int tick = 0; tick < 120; tick++)
        {
            totalBloodDischarged += gib.StepPhysics(world, SimulationConstants.FixedMicroDeltaTime);
        }

        // Assert gib bounced and settled on or above the floor (Y >= 0)
        Assert.True(gib.Position.Y >= 0.0f, "Gib must not tunnel below solid floor");
        Assert.True(totalBloodDischarged > 0f, "Gib should shed blood droplets as it falls and impacts");
    }

    [Fact]
    public void Test_TerritoryGrid_BloodScentDiffusionAndGradientTracking()
    {
        var grid = new TerritoryGrid(sizeX: 32, sizeY: 16, sizeZ: 32);

        // Deposit 150 ml of blood scent at (10, 2, 10)
        grid.DepositBloodScent(centerX: 10, centerY: 2, centerZ: 10, sourceEntityId: 99, bloodVolumeMl: 150.0f, currentTick: 100, radius: 2);

        // Query scent directly at epicenter
        bool hasEpicenter = grid.TryGetScent(10, 2, 10, out ulong owner, out float strengthEpicenter);
        Assert.True(hasEpicenter);
        Assert.Equal(99UL, owner);
        Assert.True(strengthEpicenter > 0.5f);

        // Query scent at distance 1
        bool hasNearby = grid.TryGetScent(11, 2, 10, out _, out float strengthNearby);
        Assert.True(hasNearby);
        Assert.True(strengthEpicenter > strengthNearby, "Epicenter scent should be stronger than nearby scent");

        // Evaluate scent gradient at (12, 2, 10).
        // Scent increases toward -X (towards X=10), so gradient X component (S_{x+1} - S_{x-1}) should be negative!
        bool hasGradient = grid.EvaluateScentGradient(11, 2, 10, out Vector3 grad);
        Assert.True(hasGradient);
        Assert.True(grad.X < 0f, "Gradient must point towards blood source at X=10");
    }
}
