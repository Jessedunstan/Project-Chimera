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

/// <summary>
/// Wings as extra legs (the folded wing hands grip a wall; the wings weigh), the wing trait in the genome of the agent
/// (an offspring inherits it, an AI body keeps it) and the AI use of wings (a winged AI body brakes a fall).
/// </summary>
public class CreatureWingLegsAndGenomeTests
{
    private const int LizardSlot = 1;
    private const ulong WorldSeed = 0x3249654F4F44954UL;
    private const float Dt = 1f / 60f;
    private static readonly Voxel Rock = Voxel.CreateSolid(MaterialId.RockLimestone);
    private static readonly CreaturePossessionSettings S = CreaturePossessionSettings.Default;

    private sealed class FuncWorld : IVoxelVolume
    {
        private readonly Func<int, int, int, Voxel> _f;
        public FuncWorld(Func<int, int, int, Voxel> f) => _f = f;
        public Voxel GetVoxel(int x, int y, int z) => _f(x, y, z);
    }

    /// <summary>Rock at y &lt;= 0 (floor top y = 1) and a wall from x = 6 up to y = 9.</summary>
    private static readonly FuncWorld FloorAndWall = new((x, y, _) => y <= 0 || (x >= 6 && y <= 9) ? Rock : Voxel.Air);
    private static readonly FuncWorld Open = new((x, y, z) => y <= 0 ? Rock : Voxel.Air);
    private static readonly PossessionIntent East = new(Vector2.UnitX, false, false, false);

    private static CreatureAgent[] Agents(CreatureSpeciesId species, float baseMass, float size, Vector3 feet, CreatureGenomeTraits traits = CreatureGenomeTraits.None) => new[]
    {
        new CreatureAgent { EntityId = 102, SpeciesId = (ushort)CreatureSpeciesId.GreenLizard, Trophic = TrophicLevel.PrimaryConsumer, Position = new Vector3(5000f, 1f, 5000f), BodySizeSlider = 0.6f, BaseMassKg = 12f, Hunger = 0.4f, IsAlive = true },
        new CreatureAgent { EntityId = 110, SpeciesId = (ushort)species, Trophic = TrophicLevel.ApexPredator, Position = feet, BodySizeSlider = size, BaseMassKg = baseMass, Hunger = 0.4f, IsAlive = true, Traits = traits },
    };

    private static CreaturePossession Possess(CreatureAgent[] agents, in CreaturePossessionSettings settings, out KinematicBodyState body)
    {
        var p = new CreaturePossession(settings);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(agents[LizardSlot].BodySizeSlider, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        body = new KinematicBodyState(agents[LizardSlot].Position, p.Profile.HalfExtents) { Flags = KinematicCollisionFlags.Grounded };
        return p;
    }

    private static void Run(CreaturePossession p, IVoxelVolume world, ref KinematicBodyState body, CreatureAgent[] agents, PossessionIntent intent, int ticks)
    {
        for (int t = 0; t < ticks; t++) p.Step(world, ref body, agents, in intent);
    }

    [Fact]
    public void WingsAsLegs_TheRedApexIsTooHeavyToClimb_WithWingsItsWingHandsCarryIt_AndItClimbsTheWall()
    {
        var agents = Agents(CreatureSpeciesId.RedLizardApex, 85f, 1f, new Vector3(2.5f, 1f, 0.5f));
        CreaturePossession p = Possess(agents, in S, out KinematicBodyState body);
        Run(p, FloorAndWall, ref body, agents, East, 240);
        Assert.False(p.CanCling);
        Assert.False(p.Grip.IsHolding);
        Assert.True(body.Position.Y < 1.01f, $"without wings it stays on the floor: {body.Position}");

        p.SetWingsForDebug(true);
        WingProfile w = p.WingsFor(agents[LizardSlot].MassKg);
        float pads = SurfaceCling.GripForce(body.HalfExtents, S.ClingAdhesionPascals);
        float withWings = SurfaceCling.GripForce(body.HalfExtents, S.ClingAdhesionPascals, w.GripAreaM2);
        Assert.True(pads < w.Weight && withWings >= w.Weight, $"pads {pads} N, pads and wing hands {withWings} N, weight with wings {w.Weight} N");
        Assert.Equal(S.WingGripAreaFraction * w.AreaM2, w.GripAreaM2, 5);

        Run(p, FloorAndWall, ref body, agents, East, 240);
        Assert.True(p.CanCling);
        Assert.True(p.Grip.IsHolding, $"holds the wall: grip {p.Grip.Normal}, feet {body.Position}");
        Assert.Equal(-Vector3.UnitX, p.Grip.Normal);
        Assert.True(body.Position.Y > 1f + p.Profile.BodyHeight, $"climbed: feet {body.Position}");
    }

    [Fact]
    public void WingsAsLegs_WithNoGripShareTheWingsDoNotHelp()
    {
        var noGrip = S with { WingGripAreaFraction = 0f };
        var agents = Agents(CreatureSpeciesId.RedLizardApex, 85f, 1f, new Vector3(2.5f, 1f, 0.5f));
        CreaturePossession p = Possess(agents, in noGrip, out KinematicBodyState body);
        p.SetWingsForDebug(true);
        Run(p, FloorAndWall, ref body, agents, East, 240);
        Assert.False(p.CanCling);
        Assert.False(p.Grip.IsHolding);
    }

    [Fact]
    public void WingMass_IsTheCost_TheBodyCarriesItInTheAir_SoItClimbsSlowerThanWithWeightlessWings()
    {
        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 1f, 0.5f));
        CreaturePossession p = Possess(agents, in S, out _);
        var weightless = new CreaturePossession(S with { WingArealMassKgPerM2 = 0f });
        weightless.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        float m = agents[LizardSlot].MassKg;
        WingProfile w = p.WingsFor(m), free = weightless.WingsFor(m);

        Assert.Equal(S.WingArealMassKgPerM2 * w.AreaM2, w.WingMassKg, 5);
        Assert.Equal(m + w.WingMassKg, w.MassKg, 5);
        Assert.Equal(w.MassKg * p.Profile.Gravity, w.Weight, 3);
        Assert.True(w.WingMassKg > 0f);
        Assert.True(w.ClimbRate < free.ClimbRate, $"climb {w.ClimbRate} m/s with the wing mass, {free.ClimbRate} m/s without");
        Assert.True(w.StallSpeed > free.StallSpeed);
        Assert.True(w.CanTakeOff, "the White Lizard still flies with the wing mass");
    }

    [Fact]
    public void Genome_BoughtWingsGoIntoTheAgentGenome_AFreshPossessionOfThatAgentHasWings()
    {
        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 1f, 0.5f));
        CreaturePossession p = Possess(agents, in S, out KinematicBodyState body);
        Assert.False(p.State.HasWings);
        agents[0].Position = new Vector3(1.0f, 1f, 0.5f); // a meal in bite reach: the points for the wings
        p.Step(Open, ref body, agents, default);
        Assert.Equal(AdaptOutcome.Adapted, p.TryAdaptWings());
        p.Release(agents); // the same tick: Release writes the trait
        Assert.Equal(CreatureGenomeTraits.Wings, agents[LizardSlot].Traits);

        var other = new CreaturePossession(S); // no remembered state of this individual
        other.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), Vector3.One);
        Assert.True(other.State.HasWings, "the genome of the agent has the wings");

        other.SetWingsForDebug(false);
        other.Step(Open, ref body, agents, default);
        Assert.Equal(CreatureGenomeTraits.None, agents[LizardSlot].Traits);
    }

    [Fact]
    public void Genome_TheOffspringOfAWingedParentHasWingsByItsGenome_AWinglessParentsOffspringHasNone()
    {
        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 1f, 0.5f), CreatureGenomeTraits.Wings);
        CreaturePossession p = Possess(agents, in S, out _);
        Assert.True(p.State.HasWings);
        Assert.True(p.BecomeOffspring(ref agents[LizardSlot], WorldSeed));
        Assert.Equal(2u, p.State.Generation);
        Assert.True(p.State.HasWings);
        Assert.Equal(CreatureGenomeTraits.Wings, agents[LizardSlot].Traits);
        p.Release(agents);
        Assert.Equal(CreatureGenomeTraits.Wings, agents[LizardSlot].Traits); // the AI offspring keeps the wings

        var plain = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 1f, 0.5f));
        CreaturePossession q = Possess(plain, in S, out _);
        q.BecomeOffspring(ref plain[LizardSlot], WorldSeed);
        Assert.False(q.State.HasWings);
        Assert.Equal(CreatureGenomeTraits.None, plain[LizardSlot].Traits);
        Assert.Equal(CreatureGenomeTraits.Wings, CreaturePossession.InheritedTraits(CreatureGenomeTraits.Wings));
    }

    /// <summary>An AI body dropped from <paramref name="height"/> m: its speed at the landing tick and the hunger it spent.</summary>
    private static (float LandingSpeed, float HungerSpent, bool Landed) DropAi(CreatureGenomeTraits traits, float height, CreatureSpeciesId species = CreatureSpeciesId.WhiteLizard, float baseMass = 22f, float size = 0.72f)
    {
        var agents = Agents(species, baseMass, size, new Vector3(0.5f, 1f + height, 0.5f), traits);
        ref CreatureAgent a = ref agents[LizardSlot];
        CreatureWingAi.WingsOf(in a, in S, out CreatureLocomotionProfile profile);
        var body = new KinematicBodyState(a.Position, profile.HalfExtents);
        var idle = new KinematicInput(Vector2.Zero, jump: false, moveSpeed: 0f, gravity: KinematicInput.DefaultGravity);
        float hunger = a.Hunger, lastFallSpeed = 0f;
        for (int t = 0; t < 1200 && !body.IsGrounded; t++)
        {
            lastFallSpeed = -body.Velocity.Y;
            if (!CreatureWingAi.TryBrakeFall(Open, ref body, ref a, Vector2.Zero, in S, null, out _))
            {
                AabbVoxelCollider.Step(Open, ref body, in idle, bodyDryMassKg: a.MassKg);
            }
        }
        return (lastFallSpeed, a.Hunger - hunger, body.IsGrounded);
    }

    [Fact]
    public void AiUse_AWingedAiBodyBrakesAFall_ItLandsAtTheSlowGlideSinkRate_NotAtTheFreeFallSpeed()
    {
        const float height = 20f;
        var (winged, spent, landed) = DropAi(CreatureGenomeTraits.Wings, height);
        var (plain, plainSpent, plainLanded) = DropAi(CreatureGenomeTraits.None, height);
        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, Vector3.Zero, CreatureGenomeTraits.Wings);
        float safe = CreatureWingAi.SafeSinkRate(CreatureWingAi.WingsOf(in agents[LizardSlot], in S, out _));

        Assert.True(landed && plainLanded);
        Assert.True(winged <= safe + (KinematicInput.DefaultGravity * Dt * 1.5f), $"winged landing {winged:F2} m/s, slow-glide sink {safe:F2} m/s");
        Assert.True(plain > 3f * winged, $"without wings {plain:F2} m/s (free fall from {height} m: {MathF.Sqrt(2f * KinematicInput.DefaultGravity * height):F1} m/s)");
        Assert.True(spent > plainSpent, "the flap costs food energy");
        Assert.Equal(0f, plainSpent);
    }

    [Fact]
    public void AiUse_WingsTooSmallForTheWeight_DoNotBrake_AndNoEnergyNoBrake()
    {
        var (red, _, _) = DropAi(CreatureGenomeTraits.Wings, 20f, CreatureSpeciesId.RedLizardApex, 75f, 1.6f);
        var (redPlain, _, _) = DropAi(CreatureGenomeTraits.None, 20f, CreatureSpeciesId.RedLizardApex, 75f, 1.6f);
        Assert.Equal(redPlain, red, 3);

        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 21f, 0.5f), CreatureGenomeTraits.Wings);
        agents[LizardSlot].Hunger = 1f;
        CreatureWingAi.WingsOf(in agents[LizardSlot], in S, out CreatureLocomotionProfile profile);
        var body = new KinematicBodyState(agents[LizardSlot].Position, profile.HalfExtents) { Velocity = new Vector3(0f, -20f, 0f) };
        Assert.False(CreatureWingAi.TryBrakeFall(Open, ref body, ref agents[LizardSlot], Vector2.Zero, in S, null, out _));
    }

    [Fact]
    public void AiUse_TheBrakeStepAllocatesNothing()
    {
        var agents = Agents(CreatureSpeciesId.WhiteLizard, 22f, 0.72f, new Vector3(0.5f, 200f, 0.5f), CreatureGenomeTraits.Wings);
        CreatureWingAi.WingsOf(in agents[LizardSlot], in S, out CreatureLocomotionProfile profile);
        var body = new KinematicBodyState(agents[LizardSlot].Position, profile.HalfExtents) { Velocity = new Vector3(0f, -20f, 0f) };
        CreatureWingAi.TryBrakeFall(Open, ref body, ref agents[LizardSlot], Vector2.Zero, in S, null, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 300; t++)
        {
            body.Velocity.Y = -20f;
            CreatureWingAi.TryBrakeFall(Open, ref body, ref agents[LizardSlot], Vector2.Zero, in S, null, out _);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
