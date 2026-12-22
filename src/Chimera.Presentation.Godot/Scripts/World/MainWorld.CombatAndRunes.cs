using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Magic;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation-layer bridge for Pillar 7A.CD-3 (Momentum Parry / Boss Gauntlet)
/// and Pillar 7A.CD-4 (Combinatorial SimRuneCoreRecord merging).
/// </summary>
public partial class MainWorld
{
    public ParryExchangeOutcome EvaluateHeroMomentumParry(
        global::Godot.Vector3 incomingVelocity,
        float attackerMassKg,
        float defenderMassKg,
        float timingErrorSeconds,
        float parryWindowSeconds = 0.25f)
    {
        var vel = new System.Numerics.Vector3(incomingVelocity.X, incomingVelocity.Y, incomingVelocity.Z);
        MomentumParryAndBossGauntletEngine.EvaluateMomentumParry(
            in vel,
            attackerMassKg,
            defenderMassKg,
            timingErrorSeconds,
            parryWindowSeconds,
            out ParryExchangeOutcome outcome);
        return outcome;
    }

    public MergedRuneAbility MergeHeroRuneCores(in SimRuneCoreRecord primary, in SimRuneCoreRecord modifier)
    {
        SimRuneCoreEngine.MergeRuneCores(in primary, in modifier, out MergedRuneAbility merged);
        return merged;
    }
}
