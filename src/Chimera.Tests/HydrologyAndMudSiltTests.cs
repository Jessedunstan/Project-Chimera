using System.Numerics;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class HydrologyAndMudSiltTests
{
    [Fact]
    public void HydrologyEngine_DrainingWater_DepositsPermanentArableSporeSoil_OnFloor()
    {
        var hydrology = new DfSubterraneanHydrologyEngine(8, 8, 8);

        // Floor at y = 1 is solid rock
        hydrology.SetSolid(2, 1, 2, isSolid: true);

        // Water standing at y = 2
        ref var cell = ref hydrology.GetCell(2, 2, 2);
        cell.WaterDepth = 4;
        cell.IsDamp = true;

        // Step 1: Let hydrology record scratch state
        hydrology.Step(1);

        // Drain water completely to 0 at y = 2 (water receded/drained)
        ref var drained = ref hydrology.GetCell(2, 2, 2);
        drained.WaterDepth = 0;
        drained.IsDamp = true;

        // Step 2: Hydrology evaluates mud deposition
        hydrology.Step(2);

        // Solid floor below or drained cell should now have permanent ArableSporeSoil
        ref readonly var result = ref hydrology.GetCell(2, 2, 2);
        ref readonly var floor = ref hydrology.GetCell(2, 1, 2);
        
        bool hasArableMud = result.MudSiltLevel == (byte)MudSiltDepth.ArableSporeSoil ||
                            floor.MudSiltLevel == (byte)MudSiltDepth.ArableSporeSoil;

        Assert.True(hasArableMud, $"Expected ArableSporeSoil (Level 3), but cell had {result.MudSiltLevel} and floor had {floor.MudSiltLevel}");
    }

    [Fact]
    public void Hydrology_SynchronizeMudSiltToVoxelWorld_TransfersArableSporeSoil_ToFloorVoxel()
    {
        var world = new VoxelWorld();
        int worldX = 10, worldY = 5, worldZ = 10;

        // Initially place clean bedrock granite with zero mud silt
        world.SetVoxel(worldX, worldY, worldZ, Voxel.CreateSolid(MaterialId.RockGranite));
        Assert.Equal(MudSiltDepth.CleanBedrock, world.GetVoxel(worldX, worldY, worldZ).CustomData.MudSilt);

        // Configure hydrology engine with mud silt level 3 (ArableSporeSoil) at relative cell (2, 1, 2)
        var hydrology = new DfSubterraneanHydrologyEngine(8, 8, 8);
        hydrology.SetSolid(2, 1, 2, isSolid: true);
        ref var cell = ref hydrology.GetCell(2, 1, 2);
        cell.MudSiltLevel = (byte)MudSiltDepth.ArableSporeSoil;

        // Synchronize with offset (8, 4, 8) so cell (2, 1, 2) maps to world (10, 5, 10)
        int synced = hydrology.SynchronizeMudSiltToVoxelWorld(world, offsetX: 8, offsetY: 4, offsetZ: 8);
        Assert.True(synced > 0);

        // Voxel in VoxelWorld now has ArableSporeSoil
        Voxel updated = world.GetVoxel(worldX, worldY, worldZ);
        Assert.Equal(MudSiltDepth.ArableSporeSoil, updated.CustomData.MudSilt);
        Assert.Equal(3, updated.CustomData.MudSiltLevel);
        Assert.Equal(MaterialId.RockGranite, updated.Material);
    }

    [Fact]
    public void MudSiltFloor_AllowsImmediatePlumpHelmetPlanting_RejectsBareDryRock()
    {
        var world = new VoxelWorld();
        int plantX = 12, plantY = 6, plantZ = 12;
        int floorY = plantY - 1;

        // 1. Clean granite floor with zero mud silt
        world.SetVoxel(plantX, floorY, plantZ, Voxel.CreateSolid(MaterialId.RockGranite));
        var cleanFloor = world.GetVoxel(plantX, floorY, plantZ);

        bool cleanCanPlant = cleanFloor.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                             MaterialRegistry.GetProperties(cleanFloor.Material).Category == MaterialCategory.Soil;
        Assert.False(cleanCanPlant, "Clean bare granite must reject Plump Helmet crop planting");

        // 2. Deposit ArableSporeSoil from drained water
        world.SetVoxel(plantX, floorY, plantZ, cleanFloor.WithMudSilt(MudSiltDepth.ArableSporeSoil));
        var siltedFloor = world.GetVoxel(plantX, floorY, plantZ);

        bool siltedCanPlant = siltedFloor.CustomData.MudSilt >= MudSiltDepth.LightDust ||
                              MaterialRegistry.GetProperties(siltedFloor.Material).Category == MaterialCategory.Soil;
        Assert.True(siltedCanPlant, "Silted floor must permit immediate Plump Helmet crop planting");

        // Execute planting
        bool planted = world.PlaceVoxel(plantX, plantY, plantZ, MaterialId.FloraPlumpHelmet);
        Assert.True(planted);
        Assert.Equal(MaterialId.FloraPlumpHelmet, world.GetVoxel(plantX, plantY, plantZ).Material);
    }

    [Fact]
    public void VoxelColorPalette_MudSiltPatina_DarkensUpwardFloorQuads()
    {
        // Clean granite
        Vector4 cleanColor = VoxelColorPalette.GetVoxelVertexColor(MaterialId.RockGranite, 293, 0, mudSilt: 0, isUpwardFacing: true);
        float cleanLuminance = 0.2126f * cleanColor.X + 0.7152f * cleanColor.Y + 0.0722f * cleanColor.Z;

        // Granite with ArableSporeSoil (mud silt 3)
        Vector4 siltColor = VoxelColorPalette.GetVoxelVertexColor(MaterialId.RockGranite, 293, 0, mudSilt: 3, isUpwardFacing: true);
        float siltLuminance = 0.2126f * siltColor.X + 0.7152f * siltColor.Y + 0.0722f * siltColor.Z;

        // Silted floor must be noticeably darker than pristine dry rock
        Assert.True(siltLuminance < cleanLuminance, $"Expected silt luminance ({siltLuminance}) < clean luminance ({cleanLuminance})");
        Assert.True(siltLuminance < cleanLuminance * 0.65f, "Arable spore soil should darken floor by at least 35%");
    }

    [Fact]
    public void GreedyMesher_EmitsFluidQuads_ForActiveLiquidWater()
    {
        var chunk = new VoxelChunk(new ChunkCoord(0, 0, 0));

        // Place a 2x2 pool of LiquidWater resting on granite floor
        for (int x = 2; x < 4; x++)
        {
            for (int z = 2; z < 4; z++)
            {
                chunk.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.RockGranite));
                chunk.SetVoxel(x, 2, z, Voxel.CreateFluid(MaterialId.LiquidWater, 290, fluidDepth: 7));
            }
        }

        var mesher = new GreedyVoxelMesher();
        var mesh = new ChunkMeshData();
        mesher.GenerateMesh(chunk, mesh);

        // Fluid quads must be emitted into the fluid stream for voxel_fluid.gdshader
        Assert.True(mesh.FluidQuadCount > 0, "Expected fluid quads to be emitted via AddFluidQuad");
        Assert.True(mesh.FluidVertexCount > 0);
        Assert.True(mesh.FluidIndexCount > 0);

        // Solid quads must also exist for granite floor
        Assert.True(mesh.QuadCount > 0);
    }
}
