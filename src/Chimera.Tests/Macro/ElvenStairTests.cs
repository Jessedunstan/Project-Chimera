using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Macro;

/// <summary>The spiral stair of living wood from the ground to the lowest talan of the heart tree.</summary>
public sealed class ElvenStairTests
{
    // Body of the Hero (CameraController.PlayerWidth and PlayerHeight in the Godot project).
    private const float HeroWidth = 0.58f;
    private const float HeroHeight = 1.55f;

    private readonly ITestOutputHelper _output;

    public ElvenStairTests(ITestOutputHelper output) => _output = output;

    private static (GiantRedwoodSite[] Grove, VoxelWorld World, ElvenCanopySettlement Settlement) GrowGrove(bool synthetic, ContinuousParameterBank? bank = null)
    {
        GiantRedwoodSite[] grove = synthetic ? ElvenTestGrove.SyntheticGrove() : ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank ?? new ContinuousParameterBank());
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        return (grove, world, settlement);
    }

    [Theory]
    [InlineData(false, 3.0f, 1.88f, 2.0f)]
    [InlineData(true, 3.0f, 1.88f, 2.0f)]
    [InlineData(true, 6.0f, 2.3f, 1.0f)]
    [InlineData(false, 2.0f, 1.5f, 4.0f)]
    public void Stair_IsAConnectedWalkFromTheGroundToTheTalan_WithHeadroomAndOneVoxelSteps(bool synthetic, float talanWidth, float stature, float tread)
    {
        var bank = new ContinuousParameterBank();
        bank.SetSliderValue(SliderId.ElvenTalanWidth, talanWidth);
        bank.SetSliderValue(SliderId.ElvenStature, stature);
        bank.SetSliderValue(SliderId.ElvenStairTreadLength, tread);
        var (_, world, settlement) = GrowGrove(synthetic, bank);
        Assert.False(settlement.IsPlanTruncated);
        Assert.Equal(0, settlement.StairConflicts);
        Assert.Equal(settlement.JobCount, settlement.JobsDone);
        int heart = settlement.HeartTreeIndex;
        GiantRedwoodSite site = settlement.GetTree(heart);
        int floorY = settlement.GetTalanFloorY(heart, 0);

        Assert.True(settlement.StairStepCount > 1);
        Assert.True(settlement.StairJob >= 0);
        Assert.Equal(ElvenGrowthJobKind.Stair, settlement.Jobs[settlement.StairJob].Kind);
        Assert.True(settlement.Jobs[settlement.StairJob].IsDone);

        // The Hero must rise one step with its head clear.
        int clearance = settlement.StairClearanceVoxels;
        Assert.True(clearance >= (int)MathF.Ceiling(HeroHeight + AabbVoxelCollider.StepHeight));

        var bottom = settlement.GetStairStep(0);
        var top = settlement.GetStairStep(settlement.StairStepCount - 1);
        Assert.Equal(site.SurfaceY - 1, bottom.Y);
        Assert.Equal(floorY, top.Y);

        for (int i = 0; i < settlement.StairStepCount; i++)
        {
            var step = settlement.GetStairStep(i);
            Assert.True(world.GetVoxel(step.X, step.Y, step.Z).IsSolid, $"Step {i} at {step} is not solid.");
            for (int h = 1; h <= clearance; h++)
            {
                Assert.False(world.GetVoxel(step.X, step.Y + h, step.Z).IsSolid, $"Step {i} at {step} has no head room at +{h}.");
            }

            if (i > 0)
            {
                var below = settlement.GetStairStep(i - 1);
                Assert.Equal(1, Math.Abs(step.X - below.X) + Math.Abs(step.Z - below.Z));
                int rise = step.Y - below.Y;
                Assert.InRange(rise, 0, (int)AabbVoxelCollider.StepHeight);
            }
        }

        // The top step joins the talan floor: a walk over solid floor cells with head room reaches the heart talan node.
        Vector3 node = settlement.Nodes[settlement.HeartTalanNode].Position;
        Assert.True(IsFloorPath(world, (top.X, top.Z), ((int)MathF.Floor(node.X), (int)MathF.Floor(node.Z)), floorY, settlement.HeadroomVoxels));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Stair_FootStandsOnTheRealTerrain_OnRisingAndFallingGround(int slope)
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.SyntheticGrove();
        int heart = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank()).HeartTreeIndex;
        GiantRedwoodSite site = grove[heart];

        // Ground that rises (or falls) one voxel for every two voxels along +Z around the heart tree; flat elsewhere.
        int Elevation(int x, int z) =>
            Math.Abs(x - site.OriginX) <= 20 && Math.Abs(z - site.OriginZ) <= 20 ? site.SurfaceY + (slope * ((z - site.OriginZ) >> 1)) : site.SurfaceY;

        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var soil = Voxel.CreateSolid((Chimera.Core.Macro.Materials.MaterialId)Chimera.Core.Macro.Materials.DfMaterialManifest.MatSoilDirt);
        for (int x = site.OriginX - 20; x <= site.OriginX + 20; x++)
        {
            for (int z = site.OriginZ - 20; z <= site.OriginZ + 20; z++)
            {
                for (int y = site.SurfaceY - 16; y < Elevation(x, z); y++)
                {
                    if (world.GetVoxel(x, y, z).IsAir)
                    {
                        world.SetVoxel(x, y, z, soil);
                    }
                }
            }
        }

        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank(), Elevation);
        var flat = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank());
        Assert.True(settlement.GrowFoundation(world));
        ElvenTestGrove.SingEverything(settlement, world);
        Assert.False(settlement.IsPlanTruncated);
        Assert.True(settlement.Jobs[settlement.StairJob].IsDone);

        // The foot is the top terrain voxel of its column, and the forest floor node stands on it.
        var foot = settlement.GetStairStep(0);
        Assert.Equal(Elevation(foot.X, foot.Z) - 1, foot.Y);
        Assert.Equal(Elevation(foot.X, foot.Z), settlement.Nodes[settlement.StairGroundNode].Position.Y);
        Assert.True(ElvenTestGrove.IsSupported(world, settlement.Nodes[settlement.StairGroundNode].Position));

        // No step above the foot is buried in the terrain, every step has head room, and each rise is one voxel at most.
        int clearance = settlement.StairClearanceVoxels;
        for (int i = 0; i < settlement.StairStepCount; i++)
        {
            var step = settlement.GetStairStep(i);
            Assert.True(world.GetVoxel(step.X, step.Y, step.Z).IsSolid, $"Step {i} at {step} is not solid.");
            for (int h = 1; h <= clearance; h++)
            {
                Assert.False(world.GetVoxel(step.X, step.Y + h, step.Z).IsSolid, $"Step {i} at {step} has no head room at +{h}.");
            }
            if (i > 0)
            {
                Assert.True(step.Y >= Elevation(step.X, step.Z), $"Step {i} at {step} is inside the terrain.");
                var below = settlement.GetStairStep(i - 1);
                Assert.InRange(step.Y - below.Y, 0, (int)AabbVoxelCollider.StepHeight);
            }
        }

        // A foot on higher ground cuts the stair short; a foot on lower ground makes it longer than on flat ground.
        int footRise = Elevation(foot.X, foot.Z) - site.SurfaceY;
        _output.WriteLine($"Slope {slope}: {settlement.StairStepCount} steps (flat: {flat.StairStepCount}), foot {foot}, foot rise {footRise}.");
        Assert.NotEqual(0, footRise);
        Assert.True(footRise > 0 ? settlement.StairStepCount < flat.StairStepCount : settlement.StairStepCount > flat.StairStepCount);
    }

    [Fact]
    public void Stair_IsDeterministicForTheSeed_AndFollowsTheTreadSlider()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        var a = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank());
        var b = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank());
        Assert.Equal(a.StairStepCount, b.StairStepCount);
        for (int i = 0; i < a.StairStepCount; i++)
        {
            Assert.Equal(a.GetStairStep(i), b.GetStairStep(i));
        }

        var longTreads = new ContinuousParameterBank();
        longTreads.SetSliderValue(SliderId.ElvenStairTreadLength, 3.0f);
        var c = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, longTreads);
        Assert.True(c.StairStepCount > a.StairStepCount);
        Assert.Equal(a.GetStairStep(a.StairStepCount - 1), c.GetStairStep(c.StairStepCount - 1));
    }

    [Fact]
    public void Stair_GrowsOverTime_FromTheGroundUp_NotAtTheStart()
    {
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, new ContinuousParameterBank());
        Assert.True(settlement.GrowFoundation(world));

        var bottom = settlement.GetStairStep(0);
        var top = settlement.GetStairStep(settlement.StairStepCount - 1);
        Assert.False(settlement.Jobs[settlement.StairJob].IsDone);
        Assert.True(settlement.IsJobAvailable(settlement.StairJob, world), "Elves sing the stair from the heart talan, which is open at tick 0.");
        Assert.False(world.GetVoxel(top.X, top.Y, top.Z).IsSolid);

        // A few voxels of song grow the foot of the stair first: a half-grown stair can be climbed from the ground.
        settlement.AdvanceJob(settlement.StairJob, 3.0f, world);
        Assert.True(world.GetVoxel(bottom.X, bottom.Y, bottom.Z).IsSolid);
        Assert.False(world.GetVoxel(top.X, top.Y, top.Z).IsSolid);

        // At any time, the grown steps are one connected run from the foot.
        for (int k = 0; k < 40; k++)
        {
            settlement.AdvanceJob(settlement.StairJob, 3.0f, world);
            bool gap = false;
            for (int i = 0; i < settlement.StairStepCount; i++)
            {
                var step = settlement.GetStairStep(i);
                bool solid = world.GetVoxel(step.X, step.Y, step.Z).IsSolid;
                Assert.False(gap && solid, $"Step {i} grew above a missing step.");
                gap |= !solid;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hero_WalksUpTheStair_ByRealSweptAabbPhysics(bool synthetic)
    {
        var (_, world, settlement) = GrowGrove(synthetic);
        int floorY = settlement.GetTalanFloorY(settlement.HeartTreeIndex, 0);
        var bottom = settlement.GetStairStep(0);

        var body = new KinematicBodyState(
            new Vector3(bottom.X + 0.5f, bottom.Y + 1.0f, bottom.Z + 0.5f),
            new Vector3(HeroWidth * 0.5f, HeroHeight * 0.5f, HeroWidth * 0.5f));
        int nextStep = 0;
        int ticks = 0;
        int maxTicks = settlement.StairStepCount * 60; // one second for each step is a generous bound
        int stepUps = 0;
        while (ticks < maxTicks)
        {
            Vector2 direction = settlement.SteerAlongStair(body.Position, ref nextStep, arriveRadius: 0.15f);
            if (direction == Vector2.Zero && body.IsGrounded)
            {
                break;
            }

            var input = new KinematicInput(direction, jump: false);
            AabbVoxelCollider.Step(world, ref body, in input);
            if (body.SteppedUp)
            {
                stepUps++;
            }

            // The walker never falls off: its feet stay on the level of the step it walks to, or one below.
            var target = settlement.GetStairStep(nextStep);
            Assert.True(body.Position.Y >= target.Y - 0.01f, $"The walker fell at tick {ticks}: feet {body.Position}, next step {target}.");
            ticks++;
        }

        _output.WriteLine($"Stair of {settlement.StairStepCount} cells, {floorY - bottom.Y} m rise: the Hero walked up in {ticks} ticks ({ticks / 60.0f:F1} s), {stepUps} step-ups. Feet at {body.Position}.");
        Assert.True(ticks < maxTicks, $"The walker did not reach the top: feet {body.Position}, next step {nextStep} of {settlement.StairStepCount}.");
        Assert.Equal(floorY + 1.0f, body.Position.Y, 2);
        Assert.True(stepUps >= floorY - bottom.Y, $"{stepUps} step-ups for a rise of {floorY - bottom.Y}.");
    }

    private static bool IsFloorPath(VoxelWorld world, (int X, int Z) from, (int X, int Z) to, int floorY, int headroom)
    {
        var seen = new HashSet<(int, int)> { from };
        var queue = new Queue<(int X, int Z)>();
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            if (cell == to)
            {
                return true;
            }

            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                var next = (cell.X + dx, cell.Z + dz);
                if (Math.Abs(next.Item1 - from.X) > 32 || Math.Abs(next.Item2 - from.Z) > 32 || !seen.Add(next))
                {
                    continue;
                }

                bool open = world.GetVoxel(next.Item1, floorY, next.Item2).IsSolid;
                for (int h = 1; h <= headroom && open; h++)
                {
                    open = !world.GetVoxel(next.Item1, floorY + h, next.Item2).IsSolid;
                }

                if (open)
                {
                    queue.Enqueue(next);
                }
            }
        }

        return false;
    }
}
