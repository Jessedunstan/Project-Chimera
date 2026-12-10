using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Xunit;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// Runtime test for the detonation physics. It replaces the source-text check
/// "DetonateStructuralJointEngine.cs contains MaterialRegistry" of ContractsAndArchitectureTests: the text check passes
/// with only a comment; this test fails if a body's mass or bending strength does not come from the registry values.
/// </summary>
public sealed class DetonateMaterialRegistryBehaviourTests
{
    private static readonly MaterialId[] Materials =
    {
        MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.RockGranite, MaterialId.MetalIron,
    };

    [Fact]
    public void AddBody_WithNoGivenMass_TakesMassFromRegistryDensityTimesVolume()
    {
        var halfExtents = new Vector3(0.5f, 0.25f, 1.0f); // 1 m x 0.5 m x 2 m = 1 m^3
        const float volumeM3 = 1.0f;
        var engine = new DetonateStructuralJointEngine();

        foreach (MaterialId material in Materials)
        {
            float density = MaterialRegistry.GetProperties(material).SolidDensity;
            Assert.True(density > 100f, $"{material} has no real density in MaterialRegistry");

            int id = engine.AddBody(Vector3.Zero, halfExtents, Vector3.UnitY, massKg: 0f, material);
            Assert.True(id >= 0);
            Assert.Equal(density * volumeM3, engine.Bodies[id].BaseMassKg, 2);
        }
    }

    [Fact]
    public void BendingStrength_FollowsTheRegistryYields_AStrongerMaterialHoldsAHigherMoment()
    {
        var plank = new Vector3(0.5f, 0.05f, 2.0f);

        foreach (MaterialId a in Materials)
        {
            foreach (MaterialId b in Materials)
            {
                RawMaterialProperties pa = MaterialRegistry.GetProperties(a);
                RawMaterialProperties pb = MaterialRegistry.GetProperties(b);
                float yieldA = pa.TensileYield * pa.CompressiveYield;
                float yieldB = pb.TensileYield * pb.CompressiveYield;
                if (yieldA <= yieldB * 1.1f) continue; // compare only pairs with a clear yield difference

                float momentA = DetonateStructuralJointEngine.ComputeAuthoritativeFlexMomentNm(plank, a);
                float momentB = DetonateStructuralJointEngine.ComputeAuthoritativeFlexMomentNm(plank, b);
                Assert.True(momentA > momentB, $"{a} (yield product {yieldA}) must hold more than {b} (yield product {yieldB}): {momentA} <= {momentB} N*m");
            }
        }
    }
}
