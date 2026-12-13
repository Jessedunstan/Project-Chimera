using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// The simplest use of wings by a creature under its AI (no player): it brakes a fall. A body with the wing trait in its
/// genome (<see cref="CreatureAgent.Traits"/>) that is in the air (not on a floor, not in a fluid) and sinks faster than
/// its slow-glide sink rate (<see cref="SafeSinkRate"/>) beats its wings for one tick (<see cref="CreatureFlight.Step"/>
/// with a flap); else the AI's own collider step moves it. So a winged creature that drops off a ledge lands at about the
/// slow-glide sink rate, not at the free-fall speed. A flap costs food energy as for the player: stroke work / (body mass x
/// <see cref="CreaturePossessionSettings.FlightEnergyJoulesPerKg"/>); with no energy left the wings stay still.
/// Wings that cannot lift the weight (<see cref="WingProfile.CanTakeOff"/>) do not brake. Static and allocation free.
/// Not done: the AI does not take off, steer or fly to food.
/// </summary>
public static class CreatureWingAi
{
    /// <summary>The sink rate of a glide at the stall speed, the slowest glide: V_stall / (L/D) (m/s).</summary>
    public static float SafeSinkRate(in WingProfile wing) => wing.SinkRate(wing.StallSpeed);

    /// <summary>The wings of an AI creature from its species, body size and mass.</summary>
    public static WingProfile WingsOf(in CreatureAgent agent, in CreaturePossessionSettings s, out CreatureLocomotionProfile profile)
    {
        profile = CreatureLocomotionProfile.For(CreatureSpeciesCatalog.GetRecord((CreatureSpeciesId)agent.SpeciesId), agent.BodySizeSlider, in s);
        return WingProfile.For(profile.BodyHeight, agent.MassKg, profile.Gravity, in s);
    }

    /// <summary>
    /// One 60 Hz tick: true when the wings braked the fall this tick (the body moved with the flight step, the agent
    /// position and hunger are updated); false when the caller steps the body as usual. <paramref name="direction"/> is
    /// the AI move direction in world X/Z (zero: keep the heading).
    /// </summary>
    public static bool TryBrakeFall(IVoxelVolume world, ref KinematicBodyState body, ref CreatureAgent agent, Vector2 direction,
        in CreaturePossessionSettings s, GeologicalStratigraphyGenerator? stratigraphy, out FlightTick tick)
    {
        tick = default;
        if ((agent.Traits & CreatureGenomeTraits.Wings) == 0 || agent.Hunger >= 1.0f || body.IsGrounded) return false;
        WingProfile wing = WingsOf(in agent, in s, out CreatureLocomotionProfile profile);
        if (body.Velocity.Y >= -SafeSinkRate(in wing) || !CreatureFlight.CanFlyNow(world, in body, in wing)) return false;
        tick = CreatureFlight.Step(world, ref body, in wing, direction, flap: true, fold: false, profile.StepHeight, stratigraphy);
        if (s.FlightEnergyJoulesPerKg > 0.0f)
        {
            agent.Hunger = MathF.Min(1.0f, agent.Hunger + (tick.StrokeWorkJoules / (MathF.Max(agent.MassKg, float.Epsilon) * s.FlightEnergyJoulesPerKg)));
        }
        agent.Position = body.Position;
        return true;
    }
}
