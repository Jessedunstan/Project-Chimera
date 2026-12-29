using System;
using System.Numerics;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>Block face looks: Law X ramps, the look kind of each material, and the look code that the greedy mesher emits.</summary>
public class VoxelSurfaceLookTests
{
    private static float BlueShare(Vector3 c) => c.Z / MathF.Max(c.X + c.Y + c.Z, 1e-4f);

    [Fact]
    public void EveryRampHasThreeToOneContrastAndAHueShift()
    {
        for (int code = 0; code < VoxelSurfaceLookTable.CodeCount; code++)
        {
            var look = VoxelSurfaceLookTable.Get(code);
            if (look.Kind == VoxelSurfaceKind.Plain) continue;
            var mat = (MaterialId)(code % VoxelSurfaceLookTable.MaterialCapacity);
            float contrast = VoxelSurfaceLookTable.Contrast(look.Light, look.Dark);
            Assert.True(contrast >= VoxelSurfaceLookTable.MinRampContrast, $"{mat} (code {code}, {look.Kind}): contrast {contrast:F2}");
            Assert.True(VoxelSurfaceLookTable.RelativeLuminance(look.Mid) > VoxelSurfaceLookTable.RelativeLuminance(look.Dark), $"{mat}: mid not lighter than dark");
            Assert.True(VoxelSurfaceLookTable.RelativeLuminance(look.Light) > VoxelSurfaceLookTable.RelativeLuminance(look.Mid), $"{mat}: light not lighter than mid");
            // Hue shift: the shadow tone is cooler (more blue) and the light tone warmer (less blue) than the mid tone.
            Assert.True(BlueShare(look.Dark) > BlueShare(look.Mid), $"{mat}: shadow tone is not cooler than the mid tone");
            Assert.True(BlueShare(look.Light) <= BlueShare(look.Mid), $"{mat}: light tone is not warmer than the mid tone");
        }
    }

    [Theory]
    [InlineData(MaterialId.SolidSnow, VoxelSurfaceKind.Snow)]
    [InlineData(MaterialId.SolidIce, VoxelSurfaceKind.Ice)]
    [InlineData(MaterialId.ShatteredSpireStone, VoxelSurfaceKind.Rock)]
    [InlineData(MaterialId.RockMarble, VoxelSurfaceKind.Rock)]
    [InlineData(MaterialId.RockLimestone, VoxelSurfaceKind.Rock)]
    [InlineData(MaterialId.GemOpal, VoxelSurfaceKind.OreGem)]
    [InlineData(MaterialId.OreMalachite, VoxelSurfaceKind.OreGem)]
    [InlineData(MaterialId.WoodPine, VoxelSurfaceKind.Bark)]
    [InlineData(MaterialId.FloraLeaves, VoxelSurfaceKind.Foliage)]
    [InlineData(MaterialId.FloraNeedleLeaves, VoxelSurfaceKind.Foliage)]
    [InlineData(MaterialId.FloraSporeCap, VoxelSurfaceKind.Plain)]           // cave flora keeps its own colour
    [InlineData(MaterialId.FloraPlumpHelmet, VoxelSurfaceKind.Plain)]
    [InlineData(MaterialId.FloraBioluminescentFungus, VoxelSurfaceKind.Plain)]
    [InlineData(MaterialId.FloraVine, VoxelSurfaceKind.Foliage)]
    public void NaturalKindComesFromTheMaterialNotFromItsColour(MaterialId mat, VoxelSurfaceKind kind)
    {
        // Snow, ice and pale stone have opal-like colours; only ores and gems get the crystal effects.
        Assert.Equal(kind, VoxelSurfaceLookTable.Get(VoxelSurfaceLookTable.CodeOf(mat, built: false)).Kind);
    }

    [Theory]
    [InlineData(MaterialId.WoodOak, VoxelSurfaceKind.Timber)]
    [InlineData(MaterialId.WoodPine, VoxelSurfaceKind.Timber)]
    [InlineData(MaterialId.RockLimestone, VoxelSurfaceKind.Masonry)]
    [InlineData(MaterialId.RockGranite, VoxelSurfaceKind.Masonry)]
    [InlineData(MaterialId.MetalBronze, VoxelSurfaceKind.Metal)]
    [InlineData(MaterialId.FloraVine, VoxelSurfaceKind.Cloth)]
    public void BuiltBlocksGetAWorkedLook(MaterialId mat, VoxelSurfaceKind kind)
    {
        Assert.Equal(kind, VoxelSurfaceLookTable.Get(VoxelSurfaceLookTable.CodeOf(mat, built: true)).Kind);
    }

    [Theory]
    [InlineData(UniversalTreeSpeciesId.Oak)]
    [InlineData(UniversalTreeSpeciesId.Spruce)]
    [InlineData(UniversalTreeSpeciesId.Birch)]
    [InlineData(UniversalTreeSpeciesId.Jungle)]
    [InlineData(UniversalTreeSpeciesId.Acacia)]
    public void SurfaceTreesShowBarkAndLeaves(UniversalTreeSpeciesId species)
    {
        var world = new VoxelWorld();
        world.SetVoxel(0, 60, 0, Voxel.CreateSolid(MaterialId.RockGranite));
        ProceduralTreeGrowthEngine.GenerateTree(world, 0, 61, 0, species, TreeGrowthStage.Mature, 1234);
        int bark = 0, leaves = 0, other = 0;
        for (int x = -6; x <= 6; x++)
            for (int z = -6; z <= 6; z++)
                for (int y = 61; y < 80; y++)
                {
                    var v = world.GetVoxel(x, y, z);
                    if (!v.IsSolid) continue;
                    var kind = VoxelSurfaceLookTable.Get(VoxelSurfaceLookTable.CodeOf(v.Material, v.IsArchitectural || v.IsPlayerBuilt)).Kind;
                    if (kind == VoxelSurfaceKind.Bark) bark++;
                    else if (kind == VoxelSurfaceKind.Foliage) leaves++;
                    else other++;
                }
        Assert.True(bark > 0, $"{species}: no bark voxels");
        Assert.True(leaves > 0, $"{species}: no leaf voxels");
        Assert.Equal(0, other);
    }

    [Fact]
    public void GreedyFacesCarryTheLookCodeAndKeepTheTurfAndGravelValues()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 4, 0));
        chunk.SetVoxel(2, 2, 2, Voxel.CreateSolid(MaterialId.WoodOak));         // natural trunk
        chunk.SetVoxel(8, 2, 8, Voxel.CreateArchitectural(MaterialId.WoodOak)); // built block
        var mesh = new ChunkMeshData(4096, 8192);
        new GreedyVoxelMesher().GenerateMesh(chunk, mesh);

        int natural = VoxelSurfaceLookTable.CodeOf(MaterialId.WoodOak, built: false);
        int built = VoxelSurfaceLookTable.CodeOf(MaterialId.WoodOak, built: true);
        int naturalFaces = 0, builtFaces = 0;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            float y = mesh.UV2s[i].Y;
            int code = (int)MathF.Floor(y / GreedyVoxelMesher.LookCodeStride);
            float rest = y - (code * GreedyVoxelMesher.LookCodeStride);
            Assert.True(rest >= 0f && rest < GreedyVoxelMesher.LookCodeStride, $"flora/gravel part {rest} out of its band");
            Vector3 p = mesh.Vertices[i];
            if (p.X <= 3f && p.Z <= 3f) { Assert.Equal(natural, code); naturalFaces++; }
            else { Assert.Equal(built, code); builtFaces++; }
        }
        Assert.Equal(24, naturalFaces); // 6 faces x 4 vertices
        Assert.Equal(24, builtFaces);
    }

    [Fact]
    public void TurfGrowthByteSurvivesTheLookCode()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 4, 0));
        chunk.SetVoxel(4, 3, 4, Voxel.CreateSolid(MaterialId.SoilLoam).WithFloraTurfGrowth(217f / 255f));
        var mesh = new ChunkMeshData(4096, 8192);
        new GreedyVoxelMesher().GenerateMesh(chunk, mesh);
        bool sawTurf = false;
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            if (mesh.UVs[i].X > -10f) continue; // turf faces only (UV.X in the -1000 band)
            float y = mesh.UV2s[i].Y;
            int code = (int)MathF.Floor(y / GreedyVoxelMesher.LookCodeStride);
            float rest = y - (code * GreedyVoxelMesher.LookCodeStride);
            Assert.Equal(VoxelSurfaceLookTable.CodeOf(MaterialId.SoilLoam, built: false), code);
            Assert.Equal(217f, MathF.Floor(rest)); // the default turf growth byte of the mesher
            sawTurf = true;
        }
        Assert.True(sawTurf, "the loam block has no turf face");
    }
}
