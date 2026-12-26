using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;
using Xunit;

namespace Chimera.Tests;

public class HabitatAffordanceAndCrabTreeTests
{
    [Fact]
    public void HabitatAffordance_TreesHaveDistinctRolesPerCreature()
    {
        Assert.Equal(HabitatAffordance.HarvestTimberForHouse,
            HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.Dwarf, WorldFeatureKind.Tree, 75f));
        Assert.Equal(HabitatAffordance.CanopyHideAndForage,
            HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.Bird, WorldFeatureKind.Tree, 0.8f));
        Assert.Equal(HabitatAffordance.CanopyHideAndForage,
            HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.Lizard, WorldFeatureKind.Tree, 1.5f));
        Assert.Equal(HabitatAffordance.TrampleAndTopple,
            HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.GiantCrab, WorldFeatureKind.Tree, 1200f));
        Assert.Equal(HabitatAffordance.TrampleAndTopple,
            HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.Megafauna, WorldFeatureKind.Tree, 1500f));
    }

    [Fact]
    public void GiantCrabLegs_TouchingOakTree_FellTreePhysically()
    {
        var world = new VoxelWorld();
        for (int x = -12; x <= 12; x++)
        {
            for (int z = -12; z <= 12; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var deck = new MobileVoxelPlatform(8, 2, 8, MobilePlatformSettings.Default);
        deck.Fill(0, 0, 0, 7, 0, 7, Voxel.CreateArchitectural(MaterialId.WoodOak));
        var settings = GiantCrabSettings.Default;
        float legLength = settings.LegLengthRatio * deck.SizeX;
        var crab = new GiantCrabWalker(deck, in settings, world, new Vector3(0f, 1f + legLength, 0f), heading: 0f);
        crab.Step(world);

        // Place a real oak tree directly at the crab's first foot position
        Vector3 foot = crab.Feet[0];
        int tx = (int)System.MathF.Floor(foot.X);
        int ty = (int)System.MathF.Floor(foot.Y);
        int tz = (int)System.MathF.Floor(foot.Z);
        for (int h = 0; h < 6; h++)
        {
            world.SetVoxel(tx, ty + h, tz, Voxel.CreateSolid(MaterialId.WoodOak));
        }

        var pool = new CopyOnWriteMicroBrickPool();
        var felling = new TreeFellingEngine(TreeFellingSettings.Default);
        int felled = crab.TryKnockOverTouchingTrees(world, pool, felling, crabMassKg: 4500f);

        Assert.True(felled >= 1);
        Assert.True(felling.IsFalling);
    }
}
