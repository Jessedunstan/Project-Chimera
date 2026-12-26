using Chimera.Core.Ecology;
using Xunit;

namespace Chimera.Tests;

public class CreatureEmbodimentTests
{
    [Fact]
    public void Resolve_AssignsDistinctBaseAI_Locomotion_Pathfinding_And_TreeAffordance()
    {
        var dwarf = CreatureEmbodimentProfile.Resolve(CreatureSpeciesId.Dwarf);
        var lizard = CreatureEmbodimentProfile.Resolve(CreatureSpeciesId.GreenLizard);
        var crab = CreatureEmbodimentProfile.Resolve(CreatureSpeciesId.ForgottenBeastArthropod);
        var ray = CreatureEmbodimentProfile.Resolve(CreatureSpeciesId.ReefMantaRay);

        Assert.Equal(CreatureCategory.Humanoid, dwarf.Category);
        Assert.Equal(CreatureLocomotionKind.BipedalRagdoll, dwarf.Locomotion);
        Assert.True(dwarf.UsesActiveRagdoll);
        Assert.False(dwarf.CanBreakTreesByWalking);

        Assert.Equal(CreatureCategory.Reptile, lizard.Category);
        Assert.Equal(HabitatCreatureKind.Lizard, lizard.HabitatKind);

        Assert.Equal(CreatureCategory.Arthropod, crab.Category);
        Assert.Equal(CreatureLocomotionKind.MultiLeggedCrab, crab.Locomotion);
        Assert.Equal(CreaturePathfindingKind.MultiLegTerrainPlane, crab.Pathfinding);
        Assert.True(crab.CanBreakTreesByWalking);

        Assert.Equal(CreatureCategory.Marine, ray.Category);
        Assert.Equal(CreaturePathfindingKind.HydrodynamicSwim3D, ray.Pathfinding);
    }
}
