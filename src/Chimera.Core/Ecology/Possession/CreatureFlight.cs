using System;
using System.Numerics;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// The wings of one body, from its body height h, its mass m, the game gravity g and the wing sliders.
/// Wing area S = (span / h) x (chord / h) x h², so the area grows with size² and the weight m g with size³.
/// <see cref="LiftFactor"/> k = ½ ρ S C_Lmax (air density ρ, the SI value): the lift at airspeed V is at most k V².
/// <see cref="StrokeForce"/> F = k V_s² is the force of one flap stroke at zero airspeed (V_s = the stroke air speed):
/// a body takes off only when F &gt;= m g (<see cref="CanTakeOff"/>, the same style as the cling rule).
/// The wings weigh: <see cref="WingMassKg"/> = S x the areal mass slider. <see cref="MassKg"/> and <see cref="Weight"/> are
/// the body with its wings (body mass + wing mass), in the air and on a wall. On a wall or a ceiling the folded wings are
/// extra limbs: their hands and membranes grip with <see cref="GripAreaM2"/> = S x the grip share slider (<see cref="SurfaceCling.CanCling"/>).
/// </summary>
public readonly record struct WingProfile(
    float AreaM2,
    float LiftFactor,
    float StrokeForce,
    float Weight,
    float MassKg,
    float Gravity,
    float StrokeAirspeed,
    float LiftToDrag,
    float StallLiftFraction,
    float WingMassKg,
    float GripAreaM2)
{
    /// <summary>The wings of a body of height <paramref name="bodyHeight"/> and body mass <paramref name="bodyMassKg"/> (without the wings).</summary>
    public static WingProfile For(float bodyHeight, float bodyMassKg, float gravity, in CreaturePossessionSettings s)
    {
        float h = MathF.Max(0.0f, bodyHeight);
        float area = s.WingSpanPerBodyHeight * h * s.WingChordPerBodyHeight * h;
        float k = 0.5f * AtmosphericWeatherEngine.AirDensityKgM3 * area * s.WingMaxLiftCoefficient;
        float wingMass = area * s.WingArealMassKgPerM2;
        float massKg = bodyMassKg + wingMass;
        return new WingProfile(area, k, k * s.WingStrokeAirspeed * s.WingStrokeAirspeed, massKg * gravity, massKg, gravity,
            s.WingStrokeAirspeed, s.WingLiftToDragRatio, s.WingStallLiftFraction, wingMass, area * s.WingGripAreaFraction);
    }

    /// <summary>The flap stroke carries the weight: stroke force &gt;= m g.</summary>
    public bool CanTakeOff => Weight > 0.0f && StrokeForce >= Weight;

    /// <summary>The glide speed below which the wing stalls: the lift at the max coefficient equals the weight (k V² = m g).</summary>
    public float StallSpeed => LiftFactor > 0.0f ? MathF.Sqrt(Weight / LiftFactor) : float.PositiveInfinity;

    /// <summary>The climb speed while the body flaps: the stroke air speed less the share that holds the weight (0 at F = m g).</summary>
    public float ClimbRate => CanTakeOff ? StrokeAirspeed * (1.0f - (Weight / StrokeForce)) : 0.0f;

    /// <summary>The highest flapping airspeed: flap thrust F / (L/D) equals the drag k V² / (L/D) at V = the stroke air speed.</summary>
    public float TopAirspeed => StrokeAirspeed;

    /// <summary>The power of the flap stroke (stroke force x stroke air speed), W. It costs food energy.</summary>
    public float StrokePower => StrokeForce * StrokeAirspeed;

    /// <summary>
    /// The sink speed of a glide at airspeed <paramref name="airspeed"/>: the height lost per second pays the drag,
    /// m g sink = D V with D = k V² / (L/D), so sink = k V³ / ((L/D) m g). At the stall speed it is V / (L/D).
    /// </summary>
    public float SinkRate(float airspeed) => Weight > 0.0f && LiftToDrag > 0.0f ? LiftFactor * airspeed * airspeed * airspeed / (LiftToDrag * Weight) : 0.0f;
}

/// <summary>What the wings did in one tick.</summary>
public enum FlightMode : byte
{
    /// <summary>No flight: on the ground, in a fluid, no wings, or wings too small for the weight. The walk step moves the body.</summary>
    None = 0,
    /// <summary>Space: the wings beat; the body climbs and, with a move key, speeds up. It costs food energy.</summary>
    Flapping = 1,
    /// <summary>The wings are spread and still: the body keeps its airspeed and sinks at the glide sink rate.</summary>
    Gliding = 2,
    /// <summary>A glide below the stall speed: the wing keeps only the stall share of its lift and the body drops.</summary>
    Stalled = 3,
    /// <summary>The crouch key: the wings are folded, no lift; the body falls with its airspeed (a dive).</summary>
    Folded = 4,
}

/// <summary>The result of one <see cref="CreatureFlight.Step"/>: the mode, the airspeed after the tick and the flap work (J).</summary>
public readonly record struct FlightTick(FlightMode Mode, float Airspeed, float StrokeWorkJoules);

/// <summary>
/// The flight of a possessed body with wings. Each tick the wing forces give the horizontal airspeed and the vertical
/// acceleration; the body then moves only with the swept voxel step <see cref="AabbVoxelCollider.Step"/> (no teleport, no
/// move into rock: a wall stops the airspeed, the ground ends the flight). Lift comes from the horizontal airspeed (no wind).
/// Flap (Space): lift up to k (V² + V_s²), set so that the body climbs at <see cref="WingProfile.ClimbRate"/>; with a move key
/// the thrust F / (L/D) speeds the body up against the drag k V² / (L/D). Glide: the body keeps its airspeed and sinks at
/// <see cref="WingProfile.SinkRate"/> (the lift, at most k V², holds that sink). Stall: below the stall speed the wing
/// keeps the stall share of the lift. Fold (crouch key): no lift. A move key turns the flight to its direction.
/// Static and allocation free; deterministic (the same inputs give the same path).
/// </summary>
public static class CreatureFlight
{
    private const float Dt = AabbVoxelCollider.Dt;
    private const float MinAirspeed = 1e-4f; // m/s: below it the body has no heading (it hovers or falls straight)

    /// <summary>True when the wings carry this body now: wings that can lift the weight, the body in the air and not in a fluid.</summary>
    public static bool CanFlyNow(IVoxelVolume world, in KinematicBodyState body, in WingProfile wing)
    {
        if (!wing.CanTakeOff || body.IsGrounded) return false;
        AabbVoxelCollider.SampleFluid(world, body.Position, body.HalfExtents, out float submerged, out _, out _, out _);
        return submerged <= 0.0f;
    }

    /// <summary>
    /// One 60 Hz flight tick of a body in the air (<see cref="CanFlyNow"/>): the wing forces, then the swept collider move.
    /// <paramref name="direction"/> is the move key direction in world X/Z (zero: keep the heading). <paramref name="flap"/>
    /// needs food energy (the caller checks it); <paramref name="fold"/> wins over it.
    /// </summary>
    public static FlightTick Step(IVoxelVolume world, ref KinematicBodyState body, in WingProfile wing, Vector2 direction, bool flap, bool fold,
        float stepHeight, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        float m = wing.MassKg, k = wing.LiftFactor, w = wing.Weight;
        var horizontal = new Vector2(body.Velocity.X, body.Velocity.Z);
        float v = horizontal.Length();
        Vector2 heading = v > MinAirspeed ? horizontal / v : Vector2.Zero;
        bool steer = direction.LengthSquared() > 0.0f;
        if (steer) heading = Vector2.Normalize(direction);

        FlightMode mode;
        float lift;
        float work = 0.0f;
        if (fold)
        {
            mode = FlightMode.Folded;
            lift = 0.0f;
        }
        else if (flap)
        {
            mode = FlightMode.Flapping;
            float thrust = steer ? wing.StrokeForce / wing.LiftToDrag : 0.0f;
            float drag = k * v * v / wing.LiftToDrag;
            v = MathF.Max(0.0f, v + ((thrust - drag) / m * Dt));
            lift = Math.Clamp(w + (m * (wing.ClimbRate - body.Velocity.Y) / Dt), 0.0f, k * ((v * v) + (wing.StrokeAirspeed * wing.StrokeAirspeed)));
            work = wing.StrokePower * Dt;
        }
        else if (v < wing.StallSpeed)
        {
            mode = FlightMode.Stalled;
            lift = wing.StallLiftFraction * k * v * v;
            v = MathF.Max(0.0f, v - (lift / wing.LiftToDrag / m * Dt)); // no glide path pays the drag: it slows the body
        }
        else
        {
            mode = FlightMode.Gliding;
            lift = Math.Clamp(w + (m * (-wing.SinkRate(v) - body.Velocity.Y) / Dt), 0.0f, k * v * v);
        }

        float netGravity = wing.Gravity - (lift / m);
        var input = new KinematicInput(v > MinAirspeed ? heading : Vector2.Zero, false, false, v, 0.0f, netGravity);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy, bodyDryMassKg: m, stepHeight: stepHeight);
        return new FlightTick(mode, new Vector2(body.Velocity.X, body.Velocity.Z).Length(), work);
    }
}
