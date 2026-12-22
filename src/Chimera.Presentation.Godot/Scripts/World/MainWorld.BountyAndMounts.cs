using Chimera.Core.Ecology;
using Chimera.Core.Micro.Crime;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation-layer bridge for Pillar 7B (`CD-5` city bounties / voxel jails
/// and `CD-6` allometric wyvern/mount growth + Dwarven Clockwork Automata).
/// </summary>
public partial class MainWorld
{
    public float TryDeliverBountyToVoxelJail(ref CrimeBountyRecord record, Vector3I jailCenter)
    {
        if (_voxelWorld == null)
        {
            return 0.0f;
        }

        return BountyAndVoxelJailEngine.DeliverToVoxelJail(_voxelWorld, ref record, jailCenter.X, jailCenter.Y, jailCenter.Z);
    }

    public void FeedAllometricMount(ref AllometricMountGrowthState mount, float consumedBiomassKg) =>
        AllometricMountAndAutomataEngine.FeedAndGrowAllometricMount(ref mount, consumedBiomassKg);

    public void StepDwarvenAutomaton(ref DwarvenClockworkAutomatonState automaton, float requestedTorqueNm, float dt) =>
        AllometricMountAndAutomataEngine.StepDwarvenClockworkAutomaton(ref automaton, requestedTorqueNm, dt);
}
