using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class GreedyVoxelMesherFluidTests
{
    [Fact]
    public void GreedyVoxelMesher_FluidVoxelSurroundedByAir_EmitsFluidQuads_AndZeroSolidQuads()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Place a single water voxel at (5, 5, 5)
        world.SetVoxel(5, 5, 5, Voxel.CreateFluid(MaterialId.LiquidWater));

        var meshes = new List<ChunkMeshData>();
        int remeshed = world.RemeshDirty(mesher, meshes);

        Assert.Equal(1, remeshed);
        Assert.Single(meshes);

        var chunkMesh = meshes[0];
        // 6 faces on a single cube
        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.Equal(24, chunkMesh.FluidVertexCount);
        Assert.Equal(36, chunkMesh.FluidIndexCount);

        // Zero solid quads
        Assert.Equal(0, chunkMesh.QuadCount);
        Assert.Equal(0, chunkMesh.VertexCount);
        Assert.Equal(0, chunkMesh.IndexCount);
    }

    [Fact]
    public void GreedyVoxelMesher_InternalFluidBoundaries_AreCulled()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Place a 2x2x2 cube of water voxels from (2, 2, 2) to (3, 3, 3)
        for (int x = 2; x <= 3; x++)
        for (int y = 2; y <= 3; y++)
        for (int z = 2; z <= 3; z++)
        {
            world.SetVoxel(x, y, z, Voxel.CreateFluid(MaterialId.LiquidWater));
        }

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        // Greedy mesher should merge each 2x2 side into 1 quad per face (6 quads total)
        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.Equal(24, chunkMesh.FluidVertexCount);
        Assert.Equal(36, chunkMesh.FluidIndexCount);
        Assert.Equal(0, chunkMesh.QuadCount);
    }

    [Fact]
    public void GreedyVoxelMesher_SolidBasinContainingFluid_EmitsBothSolidAndFluidQuads()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Build a stone floor at Y=1, and put water at Y=2
        world.SetVoxel(5, 1, 5, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(5, 2, 5, Voxel.CreateFluid(MaterialId.LiquidWater));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        // Solid rock must produce quads
        Assert.True(chunkMesh.QuadCount > 0, "Solid granite must produce solid terrain quads.");
        // Fluid water must produce fluid quads
        Assert.True(chunkMesh.FluidQuadCount > 0, "Liquid water must produce fluid quads.");

        // Top face of water (at Y=2 pointing +Y to air) must be in fluid buffer
        bool hasUpwardFluidQuad = false;
        var fluidNormals = chunkMesh.FluidNormalsSpan;
        for (int i = 0; i < fluidNormals.Length; i++)
        {
            if (fluidNormals[i] == Vector3.UnitY)
            {
                hasUpwardFluidQuad = true;
                break;
            }
        }
        Assert.True(hasUpwardFluidQuad, "Top surface of fluid bordering air must have +Y normal in fluid buffer.");
    }

    [Fact]
    public void GreedyVoxelMesher_MagmaFluidVoxel_GeneratesFluidBufferWithDistinctColor()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        world.SetVoxel(8, 8, 8, Voxel.CreateFluid(MaterialId.LiquidMagma, temperatureK: 1500));

        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);

        Assert.Single(meshes);
        var chunkMesh = meshes[0];

        Assert.Equal(6, chunkMesh.FluidQuadCount);
        Assert.True(chunkMesh.FluidColorsSpan.Length > 0);

        // Magma color should have high red component
        Vector4 sampleColor = chunkMesh.FluidColorsSpan[0];
        Assert.True(sampleColor.X > 0.7f, "Magma vertex color red component must be high.");
    }
}
