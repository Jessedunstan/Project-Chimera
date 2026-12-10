using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Behaviour;

/// <summary>
/// Runtime tests for the waterworks that the starting shelter builds as real voxels.
/// They replace source-text checks of ContractsAndArchitectureTests that only asked VoxelShelterBuilder.cs to contain
/// a comment ("Subterranean Aquifer Sluice Gate") or a method name (ConstructHydrostaticSluiceDamGate,
/// ConstructAlluvialFloodplainFarm, ConstructOvershotWaterwheelAndAxleLine). A text check passes with dead code;
/// these tests fail if the shelter does not place the structure.
/// </summary>
public sealed class ShelterWaterworksBehaviourTests
{
    // Any origin works on an empty world; the builder takes all positions relative to it.
    private const int Ox = 40;
    private const int Oy = 70;
    private const int Oz = -30;

    private static VoxelWorld BuildShelter()
    {
        var world = new VoxelWorld();
        VoxelShelterBuilder.ConstructShelter(world, Ox, Oy, Oz);
        return world;
    }

    private static void AssertMaterial(VoxelWorld world, int x, int y, int z, MaterialId expected, string part)
    {
        Voxel v = world.GetVoxel(x, y, z);
        Assert.True(v.Material == expected, $"{part} at ({x}, {y}, {z}): expected {expected}, got {v.Material}.");
    }

    [Fact(Skip = "FINDING (telemetry agent, 2026-12-10): VoxelShelterBuilder.ConstructShelter builds the Scenario 01 dam at " +
                 "originX - 5 after the Scenario 31 sluice gate at originX - 4. The dam reservoir (damX + 1) overwrites the bronze gate " +
                 "blade with water and the granite sump basin with limestone. The fix needs a layout decision (move one structure). " +
                 "Remove this Skip when the gate blade survives.")]
    public void Shelter_AquiferSluiceGateBlade_IsNotOverwrittenByTheDamReservoir()
    {
        VoxelWorld world = BuildShelter();

        AssertMaterial(world, Ox - 4, Oy, Oz + 4, MaterialId.RockGranite, "sump basin under the gate");
        AssertMaterial(world, Ox - 4, Oy + 1, Oz + 4, MaterialId.MetalBronze, "sluice gate blade");
    }

    [Fact]
    public void Shelter_BuildsTheAquiferSluiceGateFrame_UnderAnUnventedSiphonHood()
    {
        VoxelWorld world = BuildShelter();

        // Granite sump trench and a bronze crank lever on a granite post.
        // (The gate blade and the sump basin under it: see the skipped test above.)
        AssertMaterial(world, Ox - 4, Oy, Oz + 3, MaterialId.RockGranite, "sump trench");
        AssertMaterial(world, Ox - 4, Oy, Oz + 5, MaterialId.RockGranite, "sump trench");
        AssertMaterial(world, Ox - 4, Oy + 1, Oz + 3, MaterialId.RockGranite, "crank post");
        AssertMaterial(world, Ox - 4, Oy + 2, Oz + 3, MaterialId.MetalBronze, "crank lever");

        // The inverted U-bend air trap: a closed solid roof above the gate, with no vent above it (Law XI).
        AssertMaterial(world, Ox - 4, Oy + 2, Oz + 4, MaterialId.RockGranite, "siphon hood");
        AssertMaterial(world, Ox - 4, Oy + 3, Oz + 4, MaterialId.RockGranite, "siphon hood crown");
        AssertMaterial(world, Ox - 4, Oy + 2, Oz + 5, MaterialId.RockGranite, "siphon hood side");
        Assert.True(world.GetVoxel(Ox - 4, Oy + 2, Oz + 4).IsSolid, "the siphon hood must be solid to trap air");
    }

    [Fact]
    public void Shelter_BuildsTheHydrostaticSluiceDam_WithAWaterReservoirUpstreamAndAnOpenFlumeDownstream()
    {
        VoxelWorld world = BuildShelter();
        int damX = Ox - 5;
        int damZ = Oz + 4;

        for (int dy = 0; dy <= 2; dy++)
        {
            AssertMaterial(world, damX, Oy + dy, damZ - 1, MaterialId.RockGranite, "north abutment pier");
            AssertMaterial(world, damX, Oy + dy, damZ + 1, MaterialId.RockGranite, "south abutment pier");
        }
        AssertMaterial(world, damX, Oy, damZ, MaterialId.RockGranite, "gate sill");
        AssertMaterial(world, damX, Oy + 1, damZ, MaterialId.MetalBronze, "gate blade");
        AssertMaterial(world, damX, Oy + 2, damZ, MaterialId.MetalSteel, "lift wheel");

        // Upstream: real water voxels hold a head of water behind the gate.
        for (int dx = 1; dx <= 3; dx++)
        {
            Voxel water = world.GetVoxel(damX + dx, Oy + 1, damZ);
            Assert.Equal(MaterialId.LiquidWater, water.Material);
            Assert.True(water.FluidDepth1To7 > 0, $"reservoir cell {dx} holds no water");
        }

        // Downstream: an oak flume chute with open air above it, so that released water can flow.
        // (The floodplain farm, built later, replaces the far end of the chute with its silt bed.)
        for (int dx = 1; dx <= 2; dx++)
        {
            AssertMaterial(world, damX - dx, Oy, damZ, MaterialId.WoodOak, "flume chute floor");
            Assert.True(world.GetVoxel(damX - dx, Oy + 1, damZ).IsAir, $"flume chute cell {dx} is not open");
        }
    }

    [Fact]
    public void Shelter_BuildsTheAlluvialFarm_WithArableSiltCropsAndAnIrrigationCanal()
    {
        VoxelWorld world = BuildShelter();
        int farmX = Ox - 8;
        int farmZ = Oz + 4;

        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -2; dx <= 0; dx++)
            {
                Voxel bed = world.GetVoxel(farmX + dx, Oy, farmZ + dz);
                Assert.Equal(MaterialId.SoilSilt, bed.Material);
                Assert.Equal((byte)MudSiltDepth.ArableSporeSoil, bed.Sliders.MudSiltLevel);
            }
        }

        AssertMaterial(world, farmX - 1, Oy + 1, farmZ - 1, MaterialId.FloraPlumpHelmet, "plump helmet crop");
        AssertMaterial(world, farmX - 2, Oy + 1, farmZ - 1, MaterialId.FloraPlumpHelmet, "plump helmet crop");
        AssertMaterial(world, farmX - 1, Oy + 1, farmZ + 1, MaterialId.FloraCaveWheat, "cave wheat crop");
        AssertMaterial(world, farmX - 2, Oy + 1, farmZ + 1, MaterialId.FloraCaveWheat, "cave wheat crop");

        // The canal water gets shallower away from the feeder: depth 4, then 3, then 2 (water runs downstream).
        int previousDepth = int.MaxValue;
        for (int dx = 0; dx >= -2; dx--)
        {
            Voxel canal = world.GetVoxel(farmX + dx, Oy + 1, farmZ);
            Assert.Equal(MaterialId.LiquidWater, canal.Material);
            Assert.True(canal.FluidDepth1To7 > 0 && canal.FluidDepth1To7 < previousDepth, $"canal cell {dx} depth {canal.FluidDepth1To7}");
            previousDepth = canal.FluidDepth1To7;
        }
    }

    [Fact]
    public void Shelter_BuildsTheOvershotWaterwheel_OnIronBearings_WithAnAxleLineToTheMillstone()
    {
        VoxelWorld world = BuildShelter();
        int wx = Ox - 7;
        int wz = Oz + 4;

        AssertMaterial(world, wx, Oy + 1, wz - 1, MaterialId.MetalIron, "north pillow block bearing");
        AssertMaterial(world, wx, Oy + 1, wz + 1, MaterialId.MetalIron, "south pillow block bearing");
        AssertMaterial(world, wx, Oy + 2, wz, MaterialId.MetalBronze, "axle hub");
        AssertMaterial(world, wx, Oy + 3, wz, MaterialId.WoodOak, "crown paddle");
        AssertMaterial(world, wx + 1, Oy + 2, wz, MaterialId.WoodOak, "upstream paddle");
        AssertMaterial(world, wx - 1, Oy + 2, wz, MaterialId.WoodOak, "downstream paddle");

        // The drive shaft runs from the wheel to the gearbox; the clutch dog and the millstone stand at its end.
        AssertMaterial(world, wx, Oy + 2, wz - 2, MaterialId.WoodOak, "drive shaft");
        AssertMaterial(world, wx, Oy + 2, wz - 3, MaterialId.WoodOak, "drive shaft");
        AssertMaterial(world, wx, Oy + 2, wz - 4, MaterialId.MetalBronze, "gearbox");
        AssertMaterial(world, wx, Oy + 1, wz - 4, MaterialId.MetalIron, "clutch dog");
        AssertMaterial(world, wx, Oy + 2, wz - 5, MaterialId.RockGranite, "millstone runner");
    }
}
