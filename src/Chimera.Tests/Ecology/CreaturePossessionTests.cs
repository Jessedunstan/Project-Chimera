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
    private static readonly Vector3 TrueWhite = new(0.85f, 0.85f, 0.85f);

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
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(spawnSize, gene, -0.5f, 0.5f, 77UL), TrueWhite);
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

        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), TrueWhite);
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
        atLimit.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0.5f, -0.5f, 0.5f, 1UL), TrueWhite);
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
    public void TheBody_GrowsOnASlope_WhereTheFeetAlreadySinkIntoTheNextColumn()
    {
        // On the smooth natural surface the box can stand a little inside the higher next column (x = 1). The larger
        // box adds no new rock there, so it must not wait for ever (the possession proof stood still on such a slope).
        var world = new FlatWorld((1, 1, 0), (1, 1, 1), (1, 1, -1));
        var agents = World(new Vector3(0.75f, 1f, 0.5f));
        var p = Possess(agents, gene: 0.5f);
        var body = new KinematicBodyState(agents[LizardSlot].Position, new Vector3(0.30f, 0.20f, 0.30f)) { Flags = KinematicCollisionFlags.Grounded };
        Assert.True(p.Profile.HalfExtents.Y > body.HalfExtents.Y);

        p.Step(world, ref body, agents, default);

        Assert.Equal(p.Profile.HalfExtents, body.HalfExtents);
    }

    [Fact]
    public void TheBody_AgainstAWall_GrowsAndMovesAwayFromIt()
    {
        // The body stands with its box face on a wall face (x = 0, rock at x = -1): the larger box moves off the wall
        // by the growth instead of waiting for ever (the possession proof stood still there after its meal).
        var world = new FlatWorld((-1, 1, 0), (-1, 2, 0), (-1, 1, 1), (-1, 2, 1), (-1, 1, -1), (-1, 2, -1));
        var small = new Vector3(0.30f, 0.20f, 0.30f);
        var agents = World(new Vector3(small.X, 1f, 0.5f));
        var p = Possess(agents, gene: 0.5f);
        var body = new KinematicBodyState(agents[LizardSlot].Position, small) { Flags = KinematicCollisionFlags.Grounded };

        p.Step(world, ref body, agents, default);

        Assert.Equal(p.Profile.HalfExtents, body.HalfExtents);
        Assert.True(body.Position.X - body.HalfExtents.X >= -0.001f, $"the box is inside the wall: x {body.Position.X}");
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
    public void Camera_InTheOpen_KeepsThePreferredOffset()
    {
        var target = new Vector3(0.5f, 1.3f, 0.5f);
        var preferred = new Vector3(-1.4f, 0.4f, 0f);
        Assert.True(PossessionCameraBoom.ResolveView(new FlatWorld(), target, preferred, 0.6f, 0.1f, out Vector3 offset));
        Assert.True(Vector3.Distance(preferred, offset) < 1e-3f);
    }

    [Fact]
    public void Camera_AgainstAWall_RisesOrOrbits_ToAClearLine_NeverInsideAVoxel_AndNotCloserThanTheMinimum()
    {
        // A wall right behind the creature (x = -1, two cells high) and a low roof over it: the straight pull-in would be
        // closer than the minimum distance, so the camera must go around or over.
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int z = -3; z <= 3; z++) { blocks.Add((-1, 1, z)); blocks.Add((-1, 2, z)); }
        var world = new FlatWorld(blocks.ToArray());
        var target = new Vector3(0.5f, 1.3f, 0.5f);
        var preferred = new Vector3(-1.4f, 0.4f, 0f);
        const float min = 0.6f, clearance = 0.1f;

        Assert.True(PossessionCameraBoom.ResolveView(world, target, preferred, min, clearance, out Vector3 offset));
        Vector3 camera = target + offset;
        Assert.True(offset.Length() >= min - 1e-4f);
        Assert.True(PossessionCameraBoom.IsClear(world, camera, clearance));
        Assert.True(PossessionCameraBoom.LineIsClear(world, camera, target));
    }

    [Fact]
    public void Camera_ResolveView_AllocatesNothing()
    {
        var world = new FlatWorld((-1, 1, 0), (-1, 2, 0));
        var target = new Vector3(0.5f, 1.3f, 0.5f);
        PossessionCameraBoom.ResolveView(world, target, new Vector3(-1.4f, 0.4f, 0f), 0.6f, 0.1f, out _);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) PossessionCameraBoom.ResolveView(world, target, new Vector3(-1.4f, 0.4f, 0f), 0.6f, 0.1f, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void OwnerView_DrawsThePossessedBody_OpaqueInItsTrueColours_TheStealthValueStaysForTheAi()
    {
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[LizardSlot].CamouflageStealth01 = 1.0f;
        agents[LizardSlot].BaseColorRgb = new Vector3(0.4f, 0.35f, 0.3f); // the tint of the ground under it
        var p = Possess(agents);
        var pawns = new Chimera.Core.Presentation.PawnRenderState[4];
        CreatureRenderProjector.Project(agents, pawns, out int written);
        int me = Array.FindIndex(pawns, x => x.EntityId == agents[LizardSlot].EntityId);
        Assert.True(pawns[me].BaseColor.W < 0.5f); // the camouflaged render state before the owner view

        p.ApplyOwnerView(pawns, written);

        Assert.Equal(new Vector4(TrueWhite, 1.0f), pawns[me].BaseColor);
        Assert.Equal(1.0f, agents[LizardSlot].CamouflageStealth01); // other creatures still perceive the camouflage
    }

    [Fact]
    public void Starvation_AtZeroEnergy_ForTheSliderTime_KillsTheCreature_NotBefore()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f), hunger: 1.0f);
        var settings = CreaturePossessionSettings.Default with { StarvationSeconds = 2.0f };
        var p = new CreaturePossession(settings);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), TrueWhite);
        var body = Body(agents[LizardSlot].Position);

        RunTicks(p, world, ref body, agents, default, 110); // 1.83 s
        Assert.True(agents[LizardSlot].IsAlive);
        Assert.False(p.State.StarvedToDeath);

        RunTicks(p, world, ref body, agents, default, 12); // 2.03 s
        Assert.False(agents[LizardSlot].IsAlive);
        Assert.True(p.State.StarvedToDeath);
    }

    [Fact]
    public void Starvation_TheTimerResets_WhenTheCreatureEats()
    {
        var world = new FlatWorld();
        var agents = World(new Vector3(0.5f, 1f, 0.5f), hunger: 1.0f);
        var settings = CreaturePossessionSettings.Default with { StarvationSeconds = 2.0f };
        var p = new CreaturePossession(settings);
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), TrueWhite);
        var body = Body(agents[LizardSlot].Position);
        RunTicks(p, world, ref body, agents, default, 100);

        agents[0].Position = body.Position + new Vector3(0.5f, 0f, 0f); // prey in bite reach: a meal
        RunTicks(p, world, ref body, agents, default, 1);
        Assert.Equal(1, p.State.MealsEaten);
        RunTicks(p, world, ref body, agents, default, 1); // the first tick with energy above zero
        Assert.Equal(0f, p.State.StarvingSeconds);
        RunTicks(p, world, ref body, agents, default, 100);
        Assert.True(agents[LizardSlot].IsAlive);
    }

    [Fact]
    public void FoodSearch_FindsTheWayAroundAWall_AndUpALedgeOfOneCell()
    {
        // A wall between the lizard and the prey (x = 3, z -4..4, two cells high), the prey on a ledge of one cell beyond it.
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int z = -4; z <= 4; z++) { blocks.Add((3, 1, z)); blocks.Add((3, 2, z)); }
        for (int x = 6; x <= 9; x++) for (int z = -1; z <= 1; z++) blocks.Add((x, 1, z));
        var world = new FlatWorld(blocks.ToArray());
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(8.5f, 2f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);

        FoodRoute route = p.FindFood(world, in body, agents);

        Assert.Equal(0, route.PreyIndex);
        Assert.True(route.PathCells > 9); // around the wall, not through it
    }

    [Fact]
    public void FoodRoute_NoProgressForTheSliderTime_FailsTheEdgeAndReplans_AfterTheSliderCount_ReportsNoRoute()
    {
        // The player pushes into a wall (x = -1) away from the prey: the body moves no closer to the next route node.
        // Two failed plans for the slider: the start cell has three exits, and each failed plan closes one.
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int z = -4; z <= 4; z++) { blocks.Add((-1, 1, z)); blocks.Add((-1, 2, z)); }
        var world = new FlatWorld(blocks.ToArray());
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(8.5f, 1f, 0.5f);
        var p = new CreaturePossession(CreaturePossessionSettings.Default with { RouteMaxFailedPlans = 2f });
        p.Begin(LizardSlot, in agents[LizardSlot], new PossessionLineage(0.72f, 0f, -0.5f, 0.5f, 77UL), TrueWhite);
        p.ClingEnabled = false; // with wall walking on, the body climbs the wall instead of standing at it
        var body = Body(agents[LizardSlot].Position);
        var intoTheWall = new PossessionIntent(-Vector2.UnitX, false, false, false);
        int stuckTicks = (int)MathF.Ceiling(p.Settings.RouteStuckSeconds * 60f);
        int maxFailed = (int)p.Settings.RouteMaxFailedPlans;

        Assert.Equal(0, p.PlanFood(world, in body, agents).PreyIndex);
        RunTicks(p, world, ref body, agents, intoTheWall, stuckTicks - 2);
        Assert.False(p.RouteReplanRequested); // not before the slider time
        for (int failed = 1; failed <= maxFailed; failed++)
        {
            RunTicks(p, world, ref body, agents, intoTheWall, stuckTicks + 1);
            Assert.True(p.RouteReplanRequested);
            FoodRoute route = p.PlanFood(world, in body, agents);
            Assert.Equal(failed, route.FailedPlans);
            Assert.Equal(failed < maxFailed ? 0 : -1, route.PreyIndex); // a new route, then "no route" after the slider count
        }
    }

    [Fact]
    public void FoodSearch_APreyOnAPerchHigherThanTheClimb_IsNotReachable()
    {
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int y = 1; y <= 4; y++) blocks.Add((8, y, 0)); // a pillar 4 cells high, the prey on top
        var world = new FlatWorld(blocks.ToArray());
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(8.5f, 5f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);

        Assert.Equal(-1, p.FindFood(world, in body, agents).PreyIndex);
    }

    [Fact]
    public void FoodSearch_ALedgeTheSearchAccepts_TheColliderClimbs()
    {
        // A ledge one block high across the way (x >= 3): the search accepts it as a step-up, so the body must climb it.
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int x = 3; x <= 12; x++) for (int z = -3; z <= 3; z++) blocks.Add((x, 1, z));
        var world = new FlatWorld(blocks.ToArray());
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(10.5f, 2f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        RunTicks(p, world, ref body, agents, default, 2);
        Assert.Equal(0, p.FindFood(world, in body, agents).PreyIndex);

        RunTicks(p, world, ref body, agents, new PossessionIntent(Vector2.UnitX, false, false, false), 120);
        Assert.True(body.Position.X > 4f && body.Position.Y >= 1.99f, $"body at {body.Position}");
    }

    [Theory]
    [InlineData(CreatureSpeciesId.WhiteLizard, 0.72f)]
    [InlineData(CreatureSpeciesId.RedLizardApex, 1.6f)]
    public void FoodSearch_TheClimbIsTheCollidersRealJump(CreatureSpeciesId species, float size)
    {
        // The real apex of the collider jump on flat ground.
        var agents = World(new Vector3(0.5f, 1f, 0.5f), species: species);
        var p = Possess(agents, spawnSize: size);
        var body = Body(agents[LizardSlot].Position);
        RunTicks(p, new FlatWorld(), ref body, agents, default, 2);
        float rise = RunTicks(p, new FlatWorld(), ref body, agents, new PossessionIntent(Vector2.Zero, true, false, false), 1);
        rise = MathF.Max(rise, RunTicks(p, new FlatWorld(), ref body, agents, default, 120)) - 1f;
        float climb = MathF.Max(p.Profile.StepHeight, rise);

        // A wide plateau at x >= 6 with the prey far on it (out of bite reach from its foot): reachable only when its
        // height is within the real climb.
        int below = (int)MathF.Floor(climb), above = below + 1;
        foreach (int height in new[] { below, above })
        {
            var blocks = new System.Collections.Generic.List<(int, int, int)>();
            for (int x = 6; x <= 22; x++) for (int z = -8; z <= 8; z++) for (int y = 1; y <= height; y++) blocks.Add((x, y, z));
            agents[0].Position = new Vector3(14.5f, 1f + height, 0.5f);
            var start = Body(new Vector3(0.5f, 1f, 0.5f));
            int hit = p.FindFood(new FlatWorld(blocks.ToArray()), in start, agents).PreyIndex;
            Assert.True(height <= climb ? hit == 0 : hit == -1, $"{species}: plateau {height} m, real climb {climb:F2} m, prey {(hit == 0 ? "reachable" : "not reachable")}");
        }
    }

    /// <summary>A pool: water at y = 0 for x in 2..5 (the floor below is solid), and a bank of one block at x = 6.</summary>
    private sealed class PoolWorld : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y == 0 && x >= 2 && x <= 5) return Voxel.CreateFluid(MaterialId.LiquidWater, 293, 7);
            if (y <= 0) return Voxel.CreateSolid(MaterialId.RockLimestone);
            if (y == 1 && x >= 6) return Voxel.CreateSolid(MaterialId.RockLimestone);
            return Voxel.Air;
        }
    }

    [Fact]
    public void FoodSearch_ASwimmer_FloatsLow_ABankOfOneBlockAboveTheWaterIsTwoCellsUp()
    {
        // From the dry ground at x = 0 the body walks into the pool (down). The bank at x = 6 stands one block above the
        // dry ground, so from the water it is two cells up: more than the White Lizard's climb of one metre.
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(8.5f, 2f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        Assert.Equal(-1, p.FindFood(new PoolWorld(), in body, agents).PreyIndex);

        // Without the pool (dry ground at y = 1), the same bank is one block up: reachable.
        var blocks = new System.Collections.Generic.List<(int, int, int)>();
        for (int x = 6; x <= 12; x++) for (int z = -3; z <= 3; z++) blocks.Add((x, 1, z));
        Assert.Equal(0, p.FindFood(new FlatWorld(blocks.ToArray()), in body, agents).PreyIndex);
    }

    [Fact]
    public void FoodSearch_ASwimmerLowInTheWater_GetsTheSameRouteAsOnTheSurface()
    {
        // Prey on the dry ground at x = -3: the route from a body floating low in the pool (feet inside the water cell)
        // and from one at the surface is the same (one water layer, no second route along the pond bottom).
        var agents = World(new Vector3(3.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(-3.5f, 1f, 0.5f);
        var p = Possess(agents);
        var surface = Body(new Vector3(3.5f, 1.0f, 0.5f));
        var low = Body(new Vector3(3.5f, 0.6f, 0.5f));
        FoodRoute a = p.FindFood(new PoolWorld(), in surface, agents);
        FoodRoute b = p.FindFood(new PoolWorld(), in low, agents);
        Assert.Equal(0, a.PreyIndex);
        Assert.Equal(a.PathCells, b.PathCells);
        Assert.Equal(a.NextWaypoint, b.NextWaypoint);
    }

    /// <summary>Flat ground at y = 0 with a wall across x = 4, open only in one cell (z = 0).</summary>
    private sealed class NarrowGapWorld : IVoxelVolume
    {
        public Voxel GetVoxel(int x, int y, int z)
        {
            if (y < 0) return Voxel.CreateSolid(MaterialId.RockLimestone);
            if (x == 4 && y <= 4 && z != 0) return Voxel.CreateSolid(MaterialId.RockLimestone);
            return Voxel.Air;
        }
    }

    [Fact]
    public void FoodSearch_AWideBody_DoesNotFitThroughAOneCellGap_ASmallBodyDoes()
    {
        var agents = World(new Vector3(0.5f, 0f, 0.5f));
        agents[0].Position = new Vector3(9.5f, 0f, 0.5f);
        var p = Possess(agents);
        var small = Body(agents[LizardSlot].Position);
        Assert.Equal(0, p.FindFood(new NarrowGapWorld(), in small, agents).PreyIndex);

        var wide = new KinematicBodyState(small.Position, new Vector3(0.91f, small.HalfExtents.Y, 0.91f)) { Flags = KinematicCollisionFlags.Grounded }; // the Red Lizard footprint, 1.82 m
        Assert.Equal(-1, p.FindFood(new NarrowGapWorld(), in wide, agents).PreyIndex);
    }

    [Fact]
    public void FoodSearch_AllocatesNothing()
    {
        var world = new FlatWorld((3, 1, 0), (3, 2, 0));
        var agents = World(new Vector3(0.5f, 1f, 0.5f));
        agents[0].Position = new Vector3(8.5f, 1f, 0.5f);
        var p = Possess(agents);
        var body = Body(agents[LizardSlot].Position);
        p.FindFood(world, in body, agents);
        p.PlanFood(world, in body, agents);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 20; i++) p.FindFood(world, in body, agents);
        for (int i = 0; i < 20; i++) p.PlanFood(world, in body, agents); // the collider probe of the route included
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void RedAndCyanLizards_TakeTheirLimitsAndDietFromTheirOwnSpeciesData()
    {
        var red = CreatureSpeciesCatalog.GetRecord(CreatureSpeciesId.RedLizardApex);
        var cyan = CreatureSpeciesCatalog.GetRecord(CreatureSpeciesId.CyanLizard);
        var redProfile = CreatureLocomotionProfile.For(in red, 1.6f, CreaturePossessionSettings.Default);
        var cyanProfile = CreatureLocomotionProfile.For(in cyan, 0.7f, CreaturePossessionSettings.Default);
        Assert.Equal(red.AdultStatureMeters * 1.6f, redProfile.BodyHeight, 4);
        Assert.Equal(cyan.AdultStatureMeters * 0.7f, cyanProfile.BodyHeight, 4);
        Assert.True(redProfile.SprintSpeed > cyanProfile.SprintSpeed); // the larger body is faster (Froude)

        // Diet: the apex Red Lizard eats the Green Lizard (primary consumer) and not another apex predator.
        var redAgent = Agent(101, CreatureSpeciesId.RedLizardApex, TrophicLevel.ApexPredator, Vector3.Zero, 1.6f, 75f);
        var green = Agent(102, CreatureSpeciesId.GreenLizard, TrophicLevel.PrimaryConsumer, Vector3.Zero, 0.6f, 12f);
        var white = Agent(110, CreatureSpeciesId.WhiteLizard, TrophicLevel.ApexPredator, Vector3.Zero, 0.72f, 22f);
        Assert.True(CreaturePossession.IsPrey(in redAgent, in green));
        Assert.False(CreaturePossession.IsPrey(in redAgent, in white));
    }
}
