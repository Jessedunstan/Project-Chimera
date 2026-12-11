using System;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Surface tree crowns are leaves (<see cref="MaterialId.FloraLeaves"/> or <see cref="MaterialId.FloraNeedleLeaves"/>),
/// not cave flora. Cave species keep their fungus materials. The shape of every species is the same as before.
/// </summary>
public class SurfaceTreeLeavesTests
{
    private static readonly TreeGrowthStage[] Stages = { TreeGrowthStage.Sapling, TreeGrowthStage.Sprout, TreeGrowthStage.Mature, TreeGrowthStage.Ancient };
    private static readonly (int X, int Y, int Z)[] Origins = { (0, 61, 0), (37, 61, -11), (-23, 75, 58) };
    private static readonly int[] Seeds = { 1234, unchecked((int)0x3249654f4f44954UL) };
    private const int Reach = 8, Below = 2, Above = 20;

    private static bool IsSurface(UniversalTreeSpeciesId s) => s is UniversalTreeSpeciesId.Oak or UniversalTreeSpeciesId.Birch
        or UniversalTreeSpeciesId.Spruce or UniversalTreeSpeciesId.DarkOak or UniversalTreeSpeciesId.Acacia or UniversalTreeSpeciesId.Jungle
        or UniversalTreeSpeciesId.Mangrove or UniversalTreeSpeciesId.GauranlenTree or UniversalTreeSpeciesId.SaguaroCactus
        or UniversalTreeSpeciesId.WillowTree or UniversalTreeSpeciesId.CavernBamboo or UniversalTreeSpeciesId.TeakTree;

    /// <summary>
    /// Hashes of every grown tree of a species (4 stages, 3 origins, 2 seeds). Position hash: the solid cells. Shape hash:
    /// the cells and their material, where a surface species' non-wood organic cell (crown, cactus, bamboo) counts as one
    /// "flora" token, so the hash shows that only the crown material changed. Cave species hash their real materials.
    /// </summary>
    private static (ulong Position, ulong Shape) Census(UniversalTreeSpeciesId species)
    {
        ulong pos = 14695981039346656037UL, shape = 14695981039346656037UL;
        void Mix(ref ulong h, int v) { unchecked { h = (h ^ (uint)v) * 1099511628211UL; } }
        bool surface = IsSurface(species);
        foreach (var stage in Stages)
            foreach (var o in Origins)
                foreach (int seed in Seeds)
                {
                    var world = new VoxelWorld();
                    ProceduralTreeGrowthEngine.GenerateTree(world, o.X, o.Y, o.Z, species, stage, seed);
                    for (int dy = -Below; dy <= Above; dy++)
                        for (int dz = -Reach; dz <= Reach; dz++)
                            for (int dx = -Reach; dx <= Reach; dx++)
                            {
                                Voxel v = world.GetVoxel(o.X + dx, o.Y + dy, o.Z + dz);
                                if (!v.IsSolid) continue;
                                Mix(ref pos, dx); Mix(ref pos, dy); Mix(ref pos, dz);
                                int token = (int)v.Material;
                                if (surface && !MaterialRegistry.IsWood(v.Material) && MaterialRegistry.GetCategory(v.Material) == MaterialCategory.Organic) token = -1;
                                Mix(ref shape, dx); Mix(ref shape, dy); Mix(ref shape, dz); Mix(ref shape, token);
                            }
                }
        return (pos, shape);
    }

    // Recorded from the old generator (main at f4b2ade, before the leaf change) with this Census.
    [Theory]
    [InlineData(UniversalTreeSpeciesId.TowerCap, 12040638184771998763UL, 14016395015861661677UL)]
    [InlineData(UniversalTreeSpeciesId.Fungiwood, 7711979967653336276UL, 17519508347033998136UL)]
    [InlineData(UniversalTreeSpeciesId.SporeTree, 13584350690725806607UL, 7791755533344435837UL)]
    [InlineData(UniversalTreeSpeciesId.GoblinCap, 13140031038902415467UL, 5466801847608446901UL)]
    [InlineData(UniversalTreeSpeciesId.BlackCap, 15367928183364011305UL, 13771140745989676885UL)]
    [InlineData(UniversalTreeSpeciesId.BloodThorn, 5648225089641638693UL, 9116669681465932289UL)]
    [InlineData(UniversalTreeSpeciesId.Oak, 12844709045452110819UL, 13276577444370789517UL)]
    [InlineData(UniversalTreeSpeciesId.Birch, 7331648236704198783UL, 681299173347161957UL)]
    [InlineData(UniversalTreeSpeciesId.Spruce, 10784865515916069301UL, 5923919973533935901UL)]
    [InlineData(UniversalTreeSpeciesId.DarkOak, 1538567888384584913UL, 1531431777810141197UL)]
    [InlineData(UniversalTreeSpeciesId.Acacia, 14239390920325681857UL, 18432507281811140981UL)]
    [InlineData(UniversalTreeSpeciesId.Jungle, 10150286604676905765UL, 181380429885921587UL)]
    [InlineData(UniversalTreeSpeciesId.Mangrove, 10887767116816813041UL, 13514669986826478393UL)]
    [InlineData(UniversalTreeSpeciesId.AnimaTree, 5166512066937698731UL, 3376180431866140797UL)]
    [InlineData(UniversalTreeSpeciesId.GauranlenTree, 8411931918619470715UL, 15431612960089902245UL)]
    [InlineData(UniversalTreeSpeciesId.SaguaroCactus, 397809388764196155UL, 14558332034440083765UL)]
    [InlineData(UniversalTreeSpeciesId.WillowTree, 18389117422513402173UL, 778828331561975285UL)]
    [InlineData(UniversalTreeSpeciesId.CavernBamboo, 11335905679767705109UL, 8505218653637029189UL)]
    [InlineData(UniversalTreeSpeciesId.TeakTree, 6856020295544758659UL, 18034509732692645557UL)]
    [InlineData(UniversalTreeSpeciesId.CrimsonFungus, 16435342022857598331UL, 13618267018668396861UL)]
    [InlineData(UniversalTreeSpeciesId.WarpedFungus, 10755949933524937677UL, 9187954872780165065UL)]
    [InlineData(UniversalTreeSpeciesId.ChorusPlant, 4440634491216897233UL, 6731913516064199785UL)]
    public void EverySpecies_KeepsItsShape_AndCaveSpeciesKeepTheirMaterials(UniversalTreeSpeciesId species, ulong oldPosition, ulong oldShape)
    {
        var (position, shape) = Census(species);
        Assert.Equal(oldPosition, position);
        Assert.Equal(oldShape, shape);
    }

    private static bool IsCaveFlora(MaterialId m) => m is MaterialId.FloraSporeCap or MaterialId.FloraPlumpHelmet or MaterialId.FloraBioluminescentFungus;

    [Theory]
    [InlineData(UniversalTreeSpeciesId.Oak, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.DarkOak, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.Jungle, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.TeakTree, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.GauranlenTree, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.SaguaroCactus, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.CavernBamboo, MaterialId.FloraLeaves)]
    [InlineData(UniversalTreeSpeciesId.Spruce, MaterialId.FloraNeedleLeaves)]
    [InlineData(UniversalTreeSpeciesId.Birch, MaterialId.FloraNeedleLeaves)]
    [InlineData(UniversalTreeSpeciesId.Acacia, MaterialId.FloraNeedleLeaves)]
    [InlineData(UniversalTreeSpeciesId.Mangrove, MaterialId.FloraNeedleLeaves)]
    [InlineData(UniversalTreeSpeciesId.WillowTree, MaterialId.FloraNeedleLeaves)]
    public void SurfaceSpecies_GrowLeaves_AndNoCaveFlora(UniversalTreeSpeciesId species, MaterialId leaf)
    {
        Assert.Equal(leaf, ProceduralTreeGrowthEngine.GetLeafMaterial(species));
        foreach (var stage in Stages)
        {
            var world = new VoxelWorld();
            ProceduralTreeGrowthEngine.GenerateTree(world, 0, 61, 0, species, stage, 1234);
            int leaves = 0, caveFlora = 0;
            for (int y = 61 - Below; y <= 61 + Above; y++)
                for (int z = -Reach; z <= Reach; z++)
                    for (int x = -Reach; x <= Reach; x++)
                    {
                        MaterialId m = world.GetVoxel(x, y, z).Material;
                        if (m == leaf) leaves++;
                        if (IsCaveFlora(m)) caveFlora++;
                    }
            Assert.True(caveFlora == 0, $"{species} {stage}: {caveFlora} cave flora voxels");
            Assert.True(leaves > 0, $"{species} {stage}: no {leaf} voxel");
        }
    }

    [Theory]
    [InlineData(MaterialId.FloraLeaves)]
    [InlineData(MaterialId.FloraNeedleLeaves)]
    public void Leaves_AreBlockMeshed_NotSmoothTerrain(MaterialId leaf)
    {
        // Block faces carry the foliage look; the smooth terrain mesher would melt a crown into one blob.
        Assert.True(GreedyVoxelMesher.IsArchitecturalVoxel(Voxel.CreateSolid(leaf)));
    }

    [Theory]
    [InlineData(UniversalTreeSpeciesId.Oak)]
    [InlineData(UniversalTreeSpeciesId.Spruce)]
    public void MinedLeaf_DoesNotSlumpTheCrownOrTheTrunk(UniversalTreeSpeciesId species)
    {
        var world = new VoxelWorld();
        for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
                world.SetVoxel(x, 60, z, Voxel.CreateSolid(MaterialId.SoilLoam));
        ProceduralTreeGrowthEngine.GenerateTree(world, 0, 61, 0, species, TreeGrowthStage.Mature, 1234);
        MaterialId leaf = ProceduralTreeGrowthEngine.GetLeafMaterial(species);
        (int X, int Y, int Z) lowest = (0, int.MaxValue, 0);
        for (int y = 61; y <= 80 && lowest.Y == int.MaxValue; y++)
            for (int z = -6; z <= 6; z++)
                for (int x = -6; x <= 6; x++)
                    if (world.GetVoxel(x, y, z).Material == leaf && lowest.Y == int.MaxValue) lowest = (x, y, z);
        world.SetVoxel(lowest.X, lowest.Y, lowest.Z, Voxel.Air); // the Hero mined it
        var before = new MaterialId[13 * 21 * 13];
        int i = 0;
        for (int y = 60; y <= 80; y++) for (int z = -6; z <= 6; z++) for (int x = -6; x <= 6; x++) before[i++] = world.GetVoxel(x, y, z).Material;

        Span<GranularCellState> slope = stackalloc GranularCellState[5];
        Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[2];
        GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(world, lowest.X, lowest.Y, lowest.Z, leaf, slope, aprons, out _, out _, out int displaced);

        Assert.Equal(0, displaced);
        i = 0;
        for (int y = 60; y <= 80; y++) for (int z = -6; z <= 6; z++) for (int x = -6; x <= 6; x++) Assert.Equal(before[i++], world.GetVoxel(x, y, z).Material);
    }

    [Theory]
    [InlineData(UniversalTreeSpeciesId.TowerCap)]
    [InlineData(UniversalTreeSpeciesId.Fungiwood)]
    [InlineData(UniversalTreeSpeciesId.SporeTree)]
    [InlineData(UniversalTreeSpeciesId.GoblinCap)]
    [InlineData(UniversalTreeSpeciesId.BlackCap)]
    [InlineData(UniversalTreeSpeciesId.BloodThorn)]
    [InlineData(UniversalTreeSpeciesId.AnimaTree)]
    [InlineData(UniversalTreeSpeciesId.CrimsonFungus)]
    [InlineData(UniversalTreeSpeciesId.WarpedFungus)]
    [InlineData(UniversalTreeSpeciesId.ChorusPlant)]
    public void CaveSpecies_HaveNoLeafMaterial(UniversalTreeSpeciesId species)
    {
        // Their fungus materials are unchanged: the shape hash above hashes their real materials.
        Assert.Equal(MaterialId.None, ProceduralTreeGrowthEngine.GetLeafMaterial(species));
        Assert.False(IsSurface(species));
    }
}
