using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class WaterSprintHydrologyAndMeniscusTests
{
    [Fact]
    public void Water_SeeksDiagonalDropOff_AndNeverStagnatesOnFlatLocalMinima()
    {
        var engine = new DfPressurizedHydrologyEngine(6, 5, 6);

        // Floor at y=0, ledge at y=1 except diagonal (3, 1, 3) is an open drop-off
        for (int x = 0; x < 6; x++)
        {
            for (int z = 0; z < 6; z++)
            {
                engine.SetSolid(x, 0, z, DfMaterialManifest.MatGranite);
                if (!(x == 3 && z == 3))
                {
                    engine.SetSolid(x, 1, z, DfMaterialManifest.MatGranite);
                }
            }
        }

        // Surround (2, 2, 2) on all 4 cardinal neighbors with granite walls so only diagonal (3, 2, 3) is open
        engine.SetSolid(1, 2, 2, DfMaterialManifest.MatGranite);
        engine.SetSolid(3, 2, 2, DfMaterialManifest.MatGranite);
        engine.SetSolid(2, 2, 1, DfMaterialManifest.MatGranite);
        engine.SetSolid(2, 2, 3, DfMaterialManifest.MatGranite);
        // Leave flank (3, 2, 2) blocked? No, diagonal flow requires one open cardinal flank:
        // Keep (2, 2, 3) open with a solid floor below? Wait: if (2,2,3) is open and (2,1,3) is solid,
        // water can flow diagonally to (3,2,3) -> (3,1,3) OR cardinally to (2,2,3) -> (3,2,3) -> (3,1,3).
        // Let's test direct diagonal drop-off from (2,2,2) when (2,2,3) is open & flat (solid below),
        // and (3,2,2) is solid: water at (2,2,2) sees diagonal drop-off at (3,2,3)->(3,1,3).
        engine.SetAir(2, 2, 3);
        engine.AddWater(2, 2, 2, 1);

        for (ulong t = 1; t <= 4; t++)
        {
            engine.Step(t);
        }

        ref readonly var basin = ref engine.GetCell(3, 1, 3);
        Assert.True(basin.WaterDepth >= 1, $"Expected water to drain diagonally into lower basin (3,1,3), got depth={basin.WaterDepth}.");
    }

    [Fact]
    public void Water_DrainedSurface_ConvertsToCapillaryPuddle_AndWetEarthSoil()
    {
        var engine = new DfPressurizedHydrologyEngine(5, 4, 5);
        for (int x = 0; x < 5; x++)
        {
            for (int z = 0; z < 5; z++)
            {
                engine.SetSolid(x, 0, z, DfMaterialManifest.MatSoilDirt);
            }
        }

        // Single thin leftover water cell on permeable soil
        engine.AddWater(2, 1, 2, 1);

        // Tick 1: becomes capillary film and wets soil below
        engine.Step(1);
        ref readonly var afterTick1 = ref engine.GetCell(2, 1, 2);
        ref readonly var soilAfterTick1 = ref engine.GetCell(2, 0, 2);
        Assert.True(afterTick1.IsCapillaryFilm);
        Assert.True(soilAfterTick1.IsWetSoil);

        // Tick 2: infiltrates into permeable soil -> WaterDepth = 0, IsWetSoil = true
        engine.Step(2);
        ref readonly var afterTick2 = ref engine.GetCell(2, 1, 2);
        Assert.Equal((byte)0, afterTick2.WaterDepth);
        Assert.True(engine.GetCell(2, 0, 2).IsWetSoil);

        // Verify SubterraneanHydrologyCoupler writes Moisture = 255 to VoxelWorld
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));
        chunk.SetVoxel(2, 0, 2, new Voxel(MaterialId.SoilLoam));
        chunk.SetVoxel(2, 1, 2, Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 1));

        int changed = SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(engine, world, 0, 0, 0);
        Assert.True(changed >= 2);
        Assert.True(world.GetVoxel(2, 1, 2).IsAir);
        Assert.Equal((byte)255, world.GetVoxel(2, 0, 2).Sliders.MoistureByte);
    }

    [Fact]
    public void GreedyVoxelMesher_CapillaryPuddleAndDiagonalDropOff_EmitSmoothSlopedMeniscusQuads()
    {
        var world = new VoxelWorld();
        var chunk = world.GetOrCreateChunk(new ChunkCoord(0, 0, 0));

        // 3x3 granite floor at y=1 except diagonal (3,1,3) is air
        for (int x = 1; x <= 3; x++)
        {
            for (int z = 1; z <= 3; z++)
            {
                if (!(x == 3 && z == 3))
                {
                    chunk.SetVoxel(x, 1, z, new Voxel(MaterialId.RockGranite));
                }
            }
        }

        // Full water at (2,2,2), capillary puddle at (1,2,1)
        chunk.SetVoxel(2, 2, 2, Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 7));
        chunk.SetVoxel(1, 2, 1, Voxel.CreateFluid(MaterialId.LiquidWater, Voxel.StandardRoomTemperatureK, 0, 1).WithFluidVolume(16));

        var mesher = new GreedyVoxelMesher();
        var meshData = new ChunkMeshData();
        try
        {
            mesher.GenerateMesh(chunk, meshData, world);
            Assert.True(meshData.FluidVertexCount > 0);

            bool hasSlopedMeniscusVertex = false;
            for (int i = 0; i < meshData.FluidVertexCount; i++)
            {
                float y = meshData.FluidVertices[i].Y;
                if (y > 2.01f && y < 2.95f)
                {
                    hasSlopedMeniscusVertex = true;
                    break;
                }
            }
            Assert.True(hasSlopedMeniscusVertex, "Expected smooth sloped/capillary meniscus fluid vertices between y=2.01 and y=2.95.");
        }
        finally
        {
            meshData.ReturnToPool();
        }
    }
}
