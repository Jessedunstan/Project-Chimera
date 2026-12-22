using Chimera.Core.Macro.Settlements;
using Chimera.Core.Physics.Vehicles;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation-layer bridge for Pillar 7C (Isolated OBB Voxel Vehicles: Ships, Submarines, Sky Airships)
/// and Pillar 7D (Stronghold Enterprises &amp; Social/Wedding ceremonies).
/// </summary>
public partial class MainWorld
{
    public void StepObbVehicle(ref ObbVehicleState vehicle, float seaLevelY, global::Godot.Vector3 windVelocity, float dt)
    {
        ObbVoxelVehicleEngine.StepObbVehicleTick(
            ref vehicle,
            _spectralOceanField,
            seaLevelY,
            new System.Numerics.Vector3(windVelocity.X, windVelocity.Y, windVelocity.Z),
            _currentSimMicroTick,
            dt);
    }

    public float FulfillStrongholdEnterpriseOrder(ref StrongholdEnterpriseState shop, int ingredientsRequired, float craftQuality01) =>
        StrongholdEnterpriseAndSocialEngine.FulfillCustomerOrder(ref shop, ingredientsRequired, craftQuality01);

    public void StepStrongholdSocialBond(ref SocialBondRecord bond, float affinityDelta01, bool weddingCeremonyPerformed = false) =>
        StrongholdEnterpriseAndSocialEngine.StepSocialInteraction(ref bond, affinityDelta01, weddingCeremonyPerformed);
}
