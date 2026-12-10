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

public class CreaturePossessionTests
{
    private const int LizardSlot = 1;
    private const ulong WorldSeed = 0x3249654F4F44954UL;

    /// <summary>Solid floor at y &lt;= 0 (top face y = 1), plus extra solid cells.</summary>
    private sealed class FlatWorld : IVoxelVolume
    {
        private readonly (int X, int Y, int Z)[] _blocks;
        public FlatWorld(params (int X, int Y, int Z)[] blocks) => _blocks = blocks;

        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y <= 0) return Voxel.CreateSolid(MaterialId.RockLimestone);
            foreach (var b in _blocks)
            {
                if (b.X == x && b.Y == y && b.Z == z) return Voxel.CreateSolid(MaterialId.RockLimestone);
            }
            return Voxel.Air;
        }
    }

    private static CreatureAgent Agent(ulong id, CreatureSpeciesId species, TrophicLevel trophic, Vector3 pos, float size, float baseMass, float hunger = 0.4f) => new()
    {
        EntityId = id,
        SpeciesId = (ushort)species,
        Trophic = trophic,
        Position = pos,
        BodySizeSlider = size,
        BaseMassKg = baseMass,
        Hunger = hunger,
        IsAlive = true,
    };

    /// <summary>Slot 0: Green Lizard prey far away. Slot 1: the White Lizard (the values of the TEST SEED spawn).</summary>
    private static CreatureAgent[] World(Vector3 lizardFeet, float hunger = 0.4f, CreatureSpeciesId species = CreatureSpeciesId.WhiteLizard) => new[]
    {
        Agent(102, CreatureSpeciesId.GreenLizard, TrophicLevel.PrimaryConsumer, new Vector3(500f, 1f, 500f), 0.6f, 12f),
        Agent(110, species, TrophicLevel.ApexPredator, lizardFeet, 0.72f, 22f, hunger),
    };

    private static CreaturePossession Possess(CreatureAgent[] agents, float gene = 0f, float spawnSize = 0.72f)
    {
        var p = new CreaturePossession(CreaturePossessionSettings.Default);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(spawnSize, gene, -0.5f, 0.5f, 77UL));
        return p;
    }

    private static KinematicBodyState Body(Vector3 feet) => new(feet, new Vector3(0.35f, 0.30f, 0.35f)) { Flags = KinematicCollisionFlags.Grounded };

    private static float RunTicks(CreaturePossession p, IVoxelVolume world, ref KinematicBodyState body, CreatureAgent[] agents, PossessionIntent intent, int ticks)
    {
        float maxY = body.Position.Y;
        for (int i = 0; i < ticks; i++)
        {
            p.Step(world, ref body, agents, in intent);
            maxY = MathF.Max(maxY, body.Position.Y);
        }
        return maxY;
    }

    [Fact]
    public void Movement_ObeysTheSpeciesSpeedLimits_AndALargerBodyIsFaster()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        CreatureLocomotionProfile profile = p.Profile;

        RunTicks(p, world, ref body, agents, new PossessionIntent(Vector2.UnitX, false, false, false), 60);
        float trotDistance = body.Position.X - 0.5f;
        float start = body.Position.X;
        RunTicks(p, world, ref body, agents, new PossessionIntent(Vector2.UnitX, false, false, true), 60);
        float sprintDistance = body.Position.X - start;

        Assert.InRange(trotDistance, 0.95f * profile.TrotSpeed, 1.001f * profile.TrotSpeed);
        Assert.InRange(sprintDistance, 0.95f * profile.SprintSpeed, 1.001f * profile.SprintSpeed);
        Assert.True(profile.SprintSpeed > profile.TrotSpeed);
        // The White Lizard is smaller than the Hero: its trot is slower than the Hero walk.
        Assert.True(profile.TrotSpeed < KinematicInput.DefaultMoveSpeed, $"trot {profile.TrotSpeed}");
        Assert.Equal(body.HalfExtents, profile.HalfExtents);

        var big = CreatureLocomotionProfile.For(CreatureSpeciesCatalog.GetRecord(CreatureSpeciesId.WhiteLizard), 1.2f, CreaturePossessionSettings.Default);
        Assert.True(big.SprintSpeed > profile.SprintSpeed);
        Assert.Equal(MathF.Sqrt(1.2f / p.CurrentBodySize), big.SprintSpeed / profile.SprintSpeed, 3);
    }

    [Fact]
    public void Jump_ReachesTheSpeciesJumpHeight_AndNoHigher()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        RunTicks(p, world, ref body, agents, default, 2); // settle the collision box
        CreatureLocomotionProfile profile = p.Profile;
        float expected = profile.BodyHeight * CreaturePossessionSettings.Default.JumpHeightPerBodyHeight;

        float apex = RunTicks(p, world, ref body, agents, new PossessionIntent(Vector2.Zero, true, false, false), 1);
        apex = MathF.Max(apex, RunTicks(p, world, ref body, agents, default, 90));

        Assert.InRange(apex - 1f, 0.85f * expected, 1.0f * expected + 0.01f);
    }

    [Fact]
    public void StepHeight_IsASpeciesLimit_TheLizardStepsUpOneVoxel_ASmallBatflyBodyDoesNot()
    {
        var world = new FlatWorld((3, 1, 0), (4, 1, 0), (5, 1, 0), (6, 1, 0), (7, 1, 0), (8, 1, 0)); // a 1-voxel ledge
        var lizardAgents = World(new Vector3(1.5f, 1f, 0.5f));
        var lizard = Possess(lizardAgents);
        var lizardBody = Body(lizardAgents[LizardSlot].Position);
        RunTicks(lizard, world, ref lizardBody, lizardAgents, new PossessionIntent(Vector2.UnitX, false, false, false), 120);

        var batAgents = World(new Vector3(1.5f, 1f, 0.5f), species: CreatureSpeciesId.Batfly);
        var bat = Possess(batAgents);
        var batBody = Body(batAgents[LizardSlot].Position);
        RunTicks(bat, world, ref batBody, batAgents, new PossessionIntent(Vector2.UnitX, false, false, false), 120);

        Assert.Equal(1.0f, lizard.Profile.StepHeight, 3);
        Assert.True(bat.Profile.StepHeight < 1.0f, $"batfly step {bat.Profile.StepHeight}");
        Assert.True(lizardBody.Position.Y >= 1.99f && lizardBody.Position.X > 3.5f, $"lizard at {lizardBody.Position}");
        Assert.True(batBody.Position.Y < 1.01f && batBody.Position.X < 3.0f, $"batfly at {batBody.Position}");
    }

    [Fact]
    public void PlayerInput_Replaces_TheLeftoverAiVelocity()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        body.Velocity = new Vector3(3f, 0f, 0f); // the AI (a den trip) moved the body along +X before the possession

        RunTicks(p, world, ref body, agents, new PossessionIntent(Vector2.UnitY, false, false, false), 60);
        Assert.InRange(body.Position.X, 0.49f, 0.51f);
        Assert.True(body.Position.Z > 1.0f, $"z {body.Position.Z}");

        Vector3 stop = body.Position;
        RunTicks(p, world, ref body, agents, default, 60);
        Assert.InRange(Vector3.Distance(stop, body.Position), 0f, 0.1f);
    }

    [Fact]
    public void Release_GivesTheSlotBackToTheAi_AndRepossessionKeepsTheProgress()
    {
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(1.0f, 1f, 0.5f); // prey in bite reach
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        p.Step(new FlatWorld(), ref body, agents, default);
        float points = p.State.AdaptationPoints;

        Assert.True(p.Controls(LizardSlot));
        Assert.False(p.Controls(0));
        p.Release();
        Assert.False(p.Controls(LizardSlot));
        Assert.False(p.IsActive);

        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL));
        Assert.True(p.Controls(LizardSlot));
        Assert.Equal(points, p.State.AdaptationPoints);
        Assert.Equal(1, p.State.MealsEaten);
    }

    [Fact]
    public void TheHeroSession_StaysAtTheHeroBody_WhileTheCreatureMoves()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        var creature = Body(agents[LizardSlot].Position);
        var hero = new KinematicBodyState(new Vector3(8.5f, 1f, 8.5f), new Vector3(0.29f, 0.775f, 0.29f)) { Flags = KinematicCollisionFlags.Grounded };
        var saved = new PlayerSessionState(WorldSeed, hero.Position.X, hero.Position.Y, hero.Position.Z, 0f, 0f, 1, 0);

        for (int i = 0; i < 120; i++)
        {
            // The game steps the Hero with the idle intent while the player controls the creature.
            AabbVoxelCollider.Step(world, ref hero, KinematicInput.Idle);
            p.Step(world, ref creature, agents, new PossessionIntent(Vector2.UnitX, false, false, true));
        }
        var savedWhilePossessing = new PlayerSessionState(WorldSeed, hero.Position.X, hero.Position.Y, hero.Position.Z, 0f, 0f, 1, 0);

        Assert.True(creature.Position.X > 3f);
        Assert.Equal(saved, savedWhilePossessing);
    }

    [Fact]
    public void TheCreature_EatsLowerLevelPrey_InBiteReach_OnlyWhenHungry()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f), hunger: 0.4f);
        agents[0].Position = new Vector3(1.0f, 1f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);

        int eaten = p.Step(world, ref body, agents, default);

        Assert.Equal(0, eaten);
        Assert.False(agents[0].IsAlive);
        Assert.True(agents[LizardSlot].Hunger < 0.4f);
        Assert.Equal(1, p.State.MealsEaten);
        Assert.True(p.State.AdaptationPoints >= CreaturePossessionSettings.Default.PointsPerMeal);

        var full = World(new Vector3(0.5f, 1f, 0.5f), hunger: 0.0f);
        full[0].Position = new Vector3(1.0f, 1f, 0.5f);
        var q = Possess(full);
        var fullBody = Body(full[LizardSlot].Position);
        Assert.Equal(-1, q.Step(world, ref fullBody, full, default));
        Assert.True(full[0].IsAlive);

        var pawn = Agent(201, CreatureSpeciesId.Dwarf, TrophicLevel.PrimaryConsumer, Vector3.Zero, 1f, 75f);
        pawn.IsPawn = true;
        Assert.False(CreaturePossession.IsPrey(in agents[LizardSlot], in pawn));
        var scavenger = Agent(104, CreatureSpeciesId.CavernQuadruped, TrophicLevel.Scavenger, Vector3.Zero, 1f, 75f);
        Assert.False(CreaturePossession.IsPrey(in scavenger, in agents[LizardSlot]));
    }

    [Fact]
    public void AdaptSize_SpendsPoints_StaysInTheGeneRange_AndMakesTheBodyLargerAndFaster()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        Assert.Equal(AdaptOutcome.NotEnoughPoints, p.TryAdaptBodySize(+1));

        agents[0].Position = new Vector3(1.0f, 1f, 0.5f);
        var body = Body(agents[LizardSlot].Position);
        p.Step(world, ref body, agents, default); // one meal: PointsPerMeal points
        float sizeBefore = p.CurrentBodySize;
        float sprintBefore = p.Profile.SprintSpeed;
        float points = p.State.AdaptationPoints;

        Assert.Equal(AdaptOutcome.Adapted, p.TryAdaptBodySize(+1));
        p.Step(world, ref body, agents, default);

        var s = CreaturePossessionSettings.Default;
        Assert.Equal(s.AdaptGeneStep, p.State.BodySizeGene, 4);
        Assert.Equal(points - s.AdaptCostPoints, p.State.AdaptationPoints, 2);
        Assert.True(p.CurrentBodySize > sizeBefore);
        Assert.True(p.Profile.SprintSpeed > sprintBefore);
        Assert.Equal(p.CurrentBodySize, agents[LizardSlot].BodySizeSlider);
        Assert.Equal(p.Profile.HalfExtents, body.HalfExtents);

        var atLimit = new CreaturePossession(s);
        atLimit.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0.5f, -0.5f, 0.5f, 1UL));
        agents[0].IsAlive = true;
        agents[LizardSlot].Hunger = 0.5f;
        atLimit.Step(world, ref body, agents, default);
        Assert.Equal(AdaptOutcome.AtGeneLimit, atLimit.TryAdaptBodySize(+1));
    }

    [Fact]
    public void Offspring_InheritsTheAdaptedGene_FromTheSeed_AndGrowsFromAHatchling()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents, gene: 0.3f);
        float parentAdult = p.AdultBodySize;
        var s = CreaturePossessionSettings.Default;

        Assert.True(p.BecomeOffspring(ref agents[LizardSlot], WorldSeed));
        float childGene = p.State.BodySizeGene;
        Assert.Equal(2u, p.State.Generation);
        Assert.InRange(childGene, -0.5f, 0.5f);
        // No meals and no burn: intake ratio 1, so only the seeded mutation moves the size (|z| < 4 sigma).
        Assert.InRange(p.AdultBodySize, parentAdult - (4f * s.MutationSigma), parentAdult + (4f * s.MutationSigma));
        Assert.True(childGene > 0.1f, $"child gene {childGene}: the adapted parent gene 0.3 is inherited");
        Assert.Equal(s.HatchlingSizeFraction * p.AdultBodySize, p.CurrentBodySize, 4);
        Assert.Equal(s.OffspringStartHunger, agents[LizardSlot].Hunger);

        var again = Possess(World(new Vector3(0.5f, 1f, 0.5f)), gene: 0.3f);
        var twin = World(new Vector3(0.5f, 1f, 0.5f));
        again.BecomeOffspring(ref twin[LizardSlot], WorldSeed);
        Assert.Equal(childGene, again.State.BodySizeGene); // same seed, same child

        var body = Body(agents[LizardSlot].Position);
        float sizeAtHatch = p.CurrentBodySize;
        RunTicks(p, world, ref body, agents, default, 600);
        Assert.True(p.State.GrowthStage01 > 0f && p.CurrentBodySize > sizeAtHatch);
    }

    [Fact]
    public void TheBody_DoesNotGrowIntoRock()
    {
        // A low tunnel: rock at y = 2 above the body. A body taller than 1 m cannot fit.
        var world = new FlatWorld((0, 2, 0));
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents, gene: 0.5f, spawnSize: 1.9f); // adult height 0.58 x 1.9 x 1.5 = 1.65 m
        var body = Body(agents[LizardSlot].Position);
        p.Step(world, ref body, agents, default);
        Assert.Equal(new Vector3(0.35f, 0.30f, 0.35f), body.HalfExtents);
    }

    [Fact]
    public void Step_AllocatesNothing()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        var intent = new PossessionIntent(new Vector2(0.6f, 0.8f), false, false, true);
        RunTicks(p, world, ref body, agents, intent, 10);

        long before = GC.GetAllocatedBytesForCurrentThread();
        RunTicks(p, world, ref body, agents, intent, 600);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }

    [Fact]
    public void CameraBoom_PullsInBeforeAWall_AndKeepsTheDistanceInTheOpen()
    {
        var wall = new FlatWorld((-3, 2, 0), (-3, 3, 0));
        var open = new FlatWorld();
        var pivot = new Vector3(0.5f, 2.5f, 0.5f);

        float pulled = PossessionCameraBoom.Resolve(wall, pivot, -Vector3.UnitX, 6f, 0.4f, 0.1f);
        float free = PossessionCameraBoom.Resolve(open, pivot, -Vector3.UnitX, 6f, 0.4f, 0.1f);

        Assert.InRange(pulled, 2.3f, 2.5f); // the wall face is at x = -2, 2.5 m from the pivot
        Assert.Equal(6f, free);
    }
}
