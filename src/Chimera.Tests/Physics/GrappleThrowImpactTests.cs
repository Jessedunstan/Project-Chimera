using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// Verifies Pillar 7A.R1:
/// - Momentum-conserving entity-to-entity grapple throw release impulses.
/// - Wall-slam voxel fracture evaluation via UniversalKineticStrikerEngine.
/// </summary>
public sealed class GrappleThrowImpactTests
{
    [Fact]
    public void PhysicalGrappleJoint_ReleaseThrowImpulse_ConservesMomentumAndDeactivatesJoint()
    {
        var joint = new PhysicalGrappleJoint(attackerEntityId: 1, defenderEntityId: 2, attackerSocketId: 0, defenderSocketId: 1);
        Assert.Equal((byte)1, joint.IsActive);

        const float attackerMass = 90.0f;
        const float defenderMass = 60.0f;
        const float impulseNs = 720.0f;
        Vector3 dir = new(3.0f, 0.0f, 4.0f);

        joint.ReleaseThrowImpulse(impulseNs, in dir, attackerMass, defenderMass, out Vector3 recoil, out Vector3 throwVel);

        Assert.Equal((byte)0, joint.IsActive);
        Assert.Equal(0.0f, joint.CurrentTensionMagnitude);

        // Momentum conservation: m_A * v_A + m_D * v_D == 0
        Vector3 netMomentum = (attackerMass * recoil) + (defenderMass * throwVel);
        Assert.True(netMomentum.Length() < 1e-3f, $"Net momentum must be conserved (~0), got {netMomentum}");
        Assert.InRange(throwVel.Length(), 11.9f, 12.1f); // 720 / 60 = 12 m/s
    }

    [Fact]
    public void EvaluateGrappleThrowWallImpact_FracturesWeakMaterialAndRespectsZeroGc()
    {
        RawMaterialProperties clay = MaterialRegistry.GetProperties(MaterialId.SoilClay);
        RawMaterialProperties granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);

        KineticStrainYieldTensor clayHighImpact = UniversalKineticStrikerEngine.EvaluateGrappleThrowWallImpact(
            thrownMassKg: 85.0f,
            impactSpeedMs: 14.0f,
            bodyContactAreaMm2: 1200.0f,
            in clay);

        KineticStrainYieldTensor graniteLowImpact = UniversalKineticStrikerEngine.EvaluateGrappleThrowWallImpact(
            thrownMassKg: 85.0f,
            impactSpeedMs: 0.8f,
            bodyContactAreaMm2: 250000.0f,
            in granite);

        Assert.Equal((byte)1, clayHighImpact.FracturesMaterial);
        Assert.Equal((byte)0, graniteLowImpact.FracturesMaterial);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 500; i++)
        {
            _ = UniversalKineticStrikerEngine.EvaluateGrappleThrowWallImpact(85.0f, 10.0f, 5000.0f, in clay);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }
}
