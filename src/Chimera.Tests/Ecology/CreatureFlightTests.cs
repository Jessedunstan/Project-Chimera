using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Possession;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Ecology;

/// <summary>Wings and flight of a possessed creature (<see cref="CreatureFlight"/> through <see cref="CreaturePossession.Step"/>).</summary>
public class CreatureFlightTests
{
    private const int LizardSlot = 1;
    private const ulong WorldSeed = 0x3249654F4F44954UL;
    private const float Dt = 1f / 60f;
    private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockLimestone);
    private static readonly Voxel Water = Voxel.CreateFluid(MaterialId.LiquidWater);
    private static readonly CreaturePossessionSettings S = CreaturePossessionSettings.Default;

    private sealed class FuncWorld : IVoxelVolume
    {
        private readonly Func<int, int, int, Voxel> _f;
        public FuncWorld(Func<int, int, int, Voxel> f) => _f = f;
        public Voxel GetVoxel(int x, int y, int z) => _f(x, y, z);
    }

    /// <summary>Open sky over a flat floor: rock at y &lt;= 0 (the floor top is y = 1).</summary>
    private static readonly FuncWorld Open = new((x, y, z) => y <= 0 ? Rock : Voxel.Air);

    private static readonly PossessionIntent FlapEast = new(Vector2.UnitX, true, false, false);
    private static readonly PossessionIntent FlapOnly = new(Vector2.Zero, true, false, false);
    private static readonly PossessionIntent GlideEast = new(Vector2.UnitX, false, false, false);
    private static readonly PossessionIntent FoldEast = new(Vector2.UnitX, false, true, false);

    /// <summary>Slot 0: prey far away. Slot 1: the possessed lizard (White Lizard values of the TEST SEED by default).</summary>
    private static (CreaturePossession P, CreatureAgent[] Agents, KinematicBodyState Body) Possess(Vector3 feet, bool wings = true,
        CreatureSpeciesId species = CreatureSpeciesId.WhiteLizard, float baseMass = 22f, float size = 0.72f, float hunger = 0.4f)
    {
        var agents = new[]
        {
            new CreatureAgent { EntityId = 102, SpeciesId = (ushort)CreatureSpeciesId.GreenLizard, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(5000f, 1f, 5000f), BodySizeSlider = 0.6f, BaseMassKg = 12f, Hunger = 0.4f, IsAlive = true },
            new CreatureAgent { EntityId = 110, SpeciesId = (ushort)species, Trophic = TrophicLevel.ApexPredator, Position = feet, BodySizeSlider = size, BaseMassKg = baseMass, Hunger = hunger, IsAlive = true },
        };
        var p = new CreaturePossession(S);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(size, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        if (wings) p.SetWingsForDebug(true);
        var body = new KinematicBodyState(feet, p.Profile.HalfExtents) { Flags = KinematicCollisionFlags.Grounded };
        return (p, agents, body);
    }

    private static WingProfile Wings(CreaturePossession p, CreatureAgent[] agents) => p.WingsFor(agents[LizardSlot].MassKg);

    private static void Run(CreaturePossession p, IVoxelVolume world, ref KinematicBodyState body, CreatureAgent[] agents, PossessionIntent intent, int ticks)
    {
        for (int t = 0; t < ticks; t++) p.Step(world, ref body, agents, in intent);
    }

    /// <summary>Takes off and flaps east at the top airspeed, high over the open floor.</summary>
    private static (CreaturePossession P, CreatureAgent[] Agents, KinematicBodyState Body) Cruising()
    {
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
        Run(p, Open, ref body, agents, FlapEast, 1200);
        agents[LizardSlot].Hunger = 0f; // a full stomach for the next phase
        return (p, agents, body);
    }

    [Fact]
    public void Wings_TheWhiteLizardCanTakeOff_TheRedApexIsTooHeavy_TheRuleIsStrokeForceAgainstWeight()
    {
        var (white, wa, _) = Possess(new Vector3(0.5f, 1f, 0.5f));
        var (red, ra, _) = Possess(new Vector3(0.5f, 1f, 0.5f), species: CreatureSpeciesId.RedLizardApex, baseMass: 75f, size: 1.6f);
        WingProfile w = Wings(white, wa), r = Wings(red, ra);

        Assert.True(w.CanTakeOff, $"white: stroke force {w.StrokeForce} N, weight {w.Weight} N");
        Assert.False(r.CanTakeOff, $"red: stroke force {r.StrokeForce} N, weight {r.Weight} N");
        // F = 1/2 rho S CLmax Vs^2 with S = span x chord, both from the body height; W = (m + wing mass) g.
        float h = white.Profile.BodyHeight;
        float area = S.WingSpanPerBodyHeight * S.WingChordPerBodyHeight * h * h;
        Assert.Equal(area, w.AreaM2, 5);
        Assert.Equal(0.5f * 1.225f * area * S.WingMaxLiftCoefficient * S.WingStrokeAirspeed * S.WingStrokeAirspeed, w.StrokeForce, 2);
        Assert.Equal((wa[LizardSlot].MassKg + (area * S.WingArealMassKgPerM2)) * white.Profile.Gravity, w.Weight, 3);
        // The weight grows with size^3, the wing area with size^2: the force per weight falls with size.
        Assert.True(w.StrokeForce / w.Weight > r.StrokeForce / r.Weight);
    }

    [Fact]
    public void AdaptWings_SpendsThePoints_AndTheOffspringKeepsTheWings()
    {
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), wings: false);
        Assert.Equal(AdaptOutcome.NotEnoughPoints, p.TryAdaptWings());
        Assert.False(p.State.HasWings);

        agents[0].Position = new Vector3(1.0f, 1f, 0.5f); // a meal in bite reach: PointsPerMeal points
        p.Step(Open, ref body, agents, default);
        float points = p.State.AdaptationPoints;
        Assert.True(points >= S.WingAdaptCostPoints);

        Assert.Equal(AdaptOutcome.Adapted, p.TryAdaptWings());
        Assert.True(p.State.HasWings);
        Assert.Equal(points - S.WingAdaptCostPoints, p.State.AdaptationPoints, 4);
        Assert.Equal(AdaptOutcome.AlreadyHasTrait, p.TryAdaptWings());

        float parentForcePerWeight = Wings(p, agents).StrokeForce / Wings(p, agents).Weight;
        Assert.True(p.BecomeOffspring(ref agents[LizardSlot], WorldSeed));
        Assert.True(p.State.HasWings, "the wing trait passes to the offspring");
        // The hatchling is smaller: lighter for its wing area, so it lifts itself more easily.
        WingProfile child = Wings(p, agents); // the agent mass follows the hatchling size
        Assert.True(child.StrokeForce / child.Weight > parentForcePerWeight);
    }

    [Fact]
    public void TakeOff_SpaceOnTheGround_ThenFlapping_ClimbsAtTheClimbRate()
    {
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
        WingProfile w = Wings(p, agents);
        Run(p, Open, ref body, agents, FlapOnly, 120);

        Assert.Equal(FlightMode.Flapping, p.Flight.Mode);
        Assert.False(body.IsGrounded);
        Assert.Equal(w.ClimbRate, body.Velocity.Y, 3);
        float y = body.Position.Y;
        Run(p, Open, ref body, agents, FlapOnly, 60);
        Assert.Equal(y + w.ClimbRate, body.Position.Y, 2); // one second of climb
        Assert.Equal(0.5f, body.Position.X, 4); // no move key: it climbs straight up
    }

    [Fact]
    public void Flapping_WithAMoveKey_SpeedsUpToTheTopAirspeed_AndNoFaster()
    {
        var (p, agents, body) = Cruising();
        WingProfile w = Wings(p, agents);
        Assert.InRange(p.Flight.Airspeed, 0.97f * w.TopAirspeed, w.TopAirspeed);
        Assert.True(w.TopAirspeed > w.StallSpeed, $"top {w.TopAirspeed} m/s, stall {w.StallSpeed} m/s");
        Assert.True(body.Velocity.X > 0f && MathF.Abs(body.Velocity.Z) < 1e-4f);
    }

    [Fact]
    public void Glide_KeepsTheAirspeed_AndSinksAtTheGlideSinkRate()
    {
        var (p, agents, body) = Cruising();
        WingProfile w = Wings(p, agents);
        float y0 = body.Position.Y;
        Run(p, Open, ref body, agents, GlideEast, 120);
        float v = p.Flight.Airspeed;

        Assert.Equal(FlightMode.Gliding, p.Flight.Mode);
        Assert.True(v > w.StallSpeed);
        Assert.Equal(-w.SinkRate(v), body.Velocity.Y, 3);
        Assert.True(body.Position.Y < y0, "a glide loses height");
        Assert.Equal(w.StallSpeed / w.LiftToDrag, w.SinkRate(w.StallSpeed), 4); // at the stall speed: sink = V / (L/D)
    }

    [Fact]
    public void Stall_BelowTheStallSpeed_TheGlideDropsFast()
    {
        var (p, agents, body) = Possess(new Vector3(0.5f, 40f, 0.5f), hunger: 0f);
        WingProfile w = Wings(p, agents);
        body.Flags = KinematicCollisionFlags.None;
        body.Velocity = new Vector3(0.3f * w.StallSpeed, 0f, 0f);
        Run(p, Open, ref body, agents, GlideEast, 30);

        Assert.Equal(FlightMode.Stalled, p.Flight.Mode);
        // The stalled wing keeps only its stall share of k V^2: after 0.5 s the body falls far faster than a glide sinks.
        Assert.True(-body.Velocity.Y > 0.5f * 0.5f * w.Gravity, $"fall speed {-body.Velocity.Y} m/s after 0.5 s");
        Assert.True(-body.Velocity.Y > 3f * w.SinkRate(w.StallSpeed));
    }

    [Fact]
    public void Landing_AGlideEndsOnTheSolidFloor_TheWalkStepTakesOver()
    {
        var (p, agents, body) = Cruising();
        Run(p, Open, ref body, agents, GlideEast, 3600);

        Assert.True(body.IsGrounded);
        Assert.Equal(1f, body.Position.Y, 3); // on the floor top, not in it
        Assert.Equal(FlightMode.None, p.Flight.Mode);
        Run(p, Open, ref body, agents, GlideEast, 2);
        Assert.Equal(p.Profile.TrotSpeed, body.Velocity.X, 3); // the walk gait again
    }

    [Fact]
    public void Fold_TheCrouchKey_FoldsTheWings_AndTheBodyFallsWithoutLift()
    {
        var (p, agents, body) = Cruising();
        float vy = body.Velocity.Y;
        Run(p, Open, ref body, agents, FoldEast, 6);
        Assert.Equal(FlightMode.Folded, p.Flight.Mode);
        Assert.Equal(vy - (6 * p.Profile.Gravity * Dt), body.Velocity.Y, 2);
    }

    [Fact]
    public void TooHeavy_TheRedApexWithWings_OnlyJumps_ItCannotTakeOff()
    {
        float JumpTop(bool wings)
        {
            var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), wings: wings, species: CreatureSpeciesId.RedLizardApex, baseMass: 75f, size: 1.6f, hunger: 0f);
            float top = body.Position.Y;
            for (int t = 0; t < 300; t++)
            {
                p.Step(Open, ref body, agents, in FlapOnly);
                top = MathF.Max(top, body.Position.Y);
                Assert.Equal(FlightMode.None, p.Flight.Mode);
            }
            return top;
        }

        Assert.Equal(JumpTop(false), JumpTop(true), 5);
    }

    [Fact]
    public void Fluid_NoFlightInWater_SpaceSwims()
    {
        var pond = new FuncWorld((x, y, z) => y <= 0 ? Rock : y <= 20 ? Water : Voxel.Air);
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
        for (int t = 0; t < 60; t++)
        {
            p.Step(pond, ref body, agents, in FlapOnly);
            Assert.Equal(FlightMode.None, p.Flight.Mode);
        }
        Assert.True(body.InFluid);
    }

    [Fact]
    public void Energy_AFlapCostsTheStrokeWork_AGlideCostsNoFlapWork_NoEnergyNoFlap()
    {
        var (p, agents, body) = Cruising();
        WingProfile w = Wings(p, agents);
        float m = agents[LizardSlot].MassKg;
        float metabolism = S.HungerPerSecond * MathF.Pow(p.CurrentBodySize, 0.75f) * 2f * Dt; // activity 1 at this airspeed

        float before = agents[LizardSlot].Hunger;
        p.Step(Open, ref body, agents, in FlapEast);
        Assert.Equal(w.StrokePower * Dt / (m * S.FlightEnergyJoulesPerKg) + metabolism, agents[LizardSlot].Hunger - before, 6);

        before = agents[LizardSlot].Hunger;
        p.Step(Open, ref body, agents, in GlideEast);
        Assert.Equal(metabolism, agents[LizardSlot].Hunger - before, 6);

        agents[LizardSlot].Hunger = 1f; // zero energy: Space does not beat the wings
        p.Step(Open, ref body, agents, in FlapEast);
        Assert.NotEqual(FlightMode.Flapping, p.Flight.Mode);
        Assert.Equal(0f, p.Flight.StrokeWorkJoules);
    }

    [Fact]
    public void Terrain_AWallStopsTheFlight_AtItsFace_NoMoveIntoRock()
    {
        var walled = new FuncWorld((x, y, z) => y <= 0 || x >= 60 ? Rock : Voxel.Air);
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
        for (int t = 0; t < 1200; t++)
        {
            p.Step(walled, ref body, agents, in FlapEast);
            agents[LizardSlot].Hunger = 0f;
            Assert.True(body.Position.X + body.HalfExtents.X <= 60f + 1e-4f, $"tick {t}: box side {body.Position.X + body.HalfExtents.X} past the wall face x = 60");
        }
        Assert.Equal(60f, body.Position.X + body.HalfExtents.X, 3);
        Assert.True(p.Flight.Airspeed < 1e-3f, "the wall stopped the airspeed");
    }

    [Fact]
    public void StepDown_AWalkOffALowLedge_DoesNotOpenTheWings_ADeepDropDoes()
    {
        var ledge = new FuncWorld((x, y, z) => y <= (x < 5 ? 0 : -1) ? Rock : Voxel.Air);
        var (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f), hunger: 0f);
        for (int t = 0; t < 180; t++)
        {
            p.Step(ledge, ref body, agents, in GlideEast);
            Assert.Equal(FlightMode.None, p.Flight.Mode); // a step down of one voxel: the walk step, as without wings
        }
        Assert.True(body.Position.X > 6f && body.IsGrounded);

        var cliff = new FuncWorld((x, y, z) => y <= (x < 5 ? 0 : -20) ? Rock : Voxel.Air);
        (p, agents, body) = Possess(new Vector3(2.5f, 1f, 0.5f), hunger: 0f);
        p.ClingEnabled = false; // with wall walking on, the toe pads take hold of the drop face first
        bool opened = false;
        for (int t = 0; t < 180 && !opened; t++)
        {
            p.Step(cliff, ref body, agents, in GlideEast);
            opened = p.Flight.Mode != FlightMode.None;
        }
        Assert.True(opened, "over a drop deeper than a step the wings open");
    }

    [Fact]
    public void Flight_IsDeterministic()
    {
        Vector3 Path()
        {
            var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
            Run(p, Open, ref body, agents, FlapEast, 600);
            Run(p, Open, ref body, agents, new PossessionIntent(new Vector2(0.6f, 0.8f), false, false, false), 600);
            return body.Position;
        }

        Assert.Equal(Path(), Path());
    }

    [Fact]
    public void FlightStep_AllocatesNothing()
    {
        var (p, agents, body) = Possess(new Vector3(0.5f, 1f, 0.5f), hunger: 0f);
        Run(p, Open, ref body, agents, FlapEast, 10);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Run(p, Open, ref body, agents, FlapEast, 300);
        Run(p, Open, ref body, agents, GlideEast, 300);
        Run(p, Open, ref body, agents, FoldEast, 60);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
