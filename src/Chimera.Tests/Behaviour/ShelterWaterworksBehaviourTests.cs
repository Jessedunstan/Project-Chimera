using System;
using System.Collections.Generic;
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

    [Fact]
    public void Shelter_AquiferSluiceGateBlade_IsNotOverwrittenByTheDamReservoir()
    {
        // Was a finding: the dam reservoir (damX + 1) overwrote the gate blade and the sump. The gate now sits outside the dam rows.
        VoxelWorld world = BuildShelter();
        var layout = VoxelShelterBuilder.ComputeWaterworksLayout(Ox, Oy, Oz);

        AssertMaterial(world, layout.SluiceGateX, Oy, layout.SluiceGateZ, MaterialId.RockGranite, "sump basin under the gate");
        AssertMaterial(world, layout.SluiceGateX, Oy + 1, layout.SluiceGateZ, MaterialId.MetalBronze, "sluice gate blade");
        Assert.Equal(MaterialId.MetalBronze, world.GetVoxel(layout.SluiceGateX, Oy + 1, layout.SluiceGateZ).Material);
    }

    [Fact]
    public void Shelter_BuildsTheAquiferSluiceGateFrame_UnderAnUnventedSiphonHood()
    {
        VoxelWorld world = BuildShelter();
        var layout = VoxelShelterBuilder.ComputeWaterworksLayout(Ox, Oy, Oz);
        int gx = layout.SluiceGateX;
        int gz = layout.SluiceGateZ;

        // Granite sump trench and a bronze crank lever on a granite post.
        AssertMaterial(world, gx, Oy, gz - 1, MaterialId.RockGranite, "sump trench");
        AssertMaterial(world, gx, Oy, gz + 1, MaterialId.RockGranite, "sump trench");
        AssertMaterial(world, gx, Oy + 1, gz - 1, MaterialId.RockGranite, "crank post");
        AssertMaterial(world, gx, Oy + 2, gz - 1, MaterialId.MetalBronze, "crank lever");

        // The inverted U-bend air trap: a closed solid roof above the gate, with no vent above it (Law XI).
        AssertMaterial(world, gx, Oy + 2, gz, MaterialId.RockGranite, "siphon hood");
        AssertMaterial(world, gx, Oy + 3, gz, MaterialId.RockGranite, "siphon hood crown");
        AssertMaterial(world, gx, Oy + 2, gz + 1, MaterialId.RockGranite, "siphon hood side");
        Assert.True(world.GetVoxel(gx, Oy + 2, gz).IsSolid, "the siphon hood must be solid to trap air");
    }

    [Fact]
    public void Shelter_BuildsTheHydrostaticSluiceDam_WithAWaterReservoirUpstreamAndAnOpenFlumeDownstream()
    {
        VoxelWorld world = BuildShelter();
        var layout = VoxelShelterBuilder.ComputeWaterworksLayout(Ox, Oy, Oz);
        int damX = layout.DamX;
        int damZ = layout.DamZ;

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
        var layout = VoxelShelterBuilder.ComputeWaterworksLayout(Ox, Oy, Oz);
        int farmX = layout.FarmX;
        int farmZ = layout.FarmZ;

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
        var layout = VoxelShelterBuilder.ComputeWaterworksLayout(Ox, Oy, Oz);
        int wx = layout.WaterwheelX;
        int wz = layout.WaterwheelZ;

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
        Assert.Equal(MaterialId.RockGranite, world.GetVoxel(wx, Oy + 2, wz - 5).Material);
    }

    internal static readonly string[] Seeds =
    {
        "3249654f4f44954", "1", "2", "DwarfFortress40d", "RainWorldRefuge", "Chimera", "777", "deep-caverns", "alpine", "sunken-sea", "42",
    };

    /// <summary>The non-air cells that one structure writes, when it is built alone in an empty world.</summary>
    private static List<(int X, int Y, int Z, MaterialId Material)> CellsOf(Action<VoxelWorld> build, int minX, int maxX, int minY, int maxY, int minZ, int maxZ)
    {
        var world = new VoxelWorld();
        build(world);
        var cells = new List<(int, int, int, MaterialId)>();
        for (int x = minX; x <= maxX; x++)
            for (int y = minY; y <= maxY; y++)
                for (int z = minZ; z <= maxZ; z++)
                {
                    Voxel v = world.GetVoxel(x, y, z);
                    if (!v.IsAir) cells.Add((x, y, z, v.Material));
                }
        return cells;
    }

    [Fact]
    public void Shelter_NoWaterworksStructureIsOverwrittenByAnother_ForTheTestSeedAnd10OtherSeeds()
    {
        // The dam chute row is shared on purpose (the waterwheel turns over it, the farm takes its end), so the dam is
        // checked without its chute. Every other written cell of each structure must keep its material in the full shelter.
        foreach (string seedText in Seeds)
        {
            ulong seed = WorldConfig.HashSeed(seedText);
            var strata = new Chimera.Core.Macro.Geology.GeologicalStratigraphyGenerator(seed);
            int ox = (int)(seed % 2000) - 1000;
            int oz = (int)((seed >> 16) % 2000) - 1000;
            int oy = strata.GetSurfaceElevation(ox, oz);

            var layout = VoxelShelterBuilder.ComputeWaterworksLayout(ox, oy, oz);
            Assert.True(layout.SluiceGateRows.MinZ > layout.DamRows.MaxZ + VoxelShelterBuilder.WaterworksMarginRows - 1,
                $"seed {seedText}: the sluice gate rows {layout.SluiceGateRows} touch the dam rows {layout.DamRows}");

            var world = new VoxelWorld();
            VoxelShelterBuilder.ConstructShelter(world, ox, oy, oz);

            int lo = oy - 1, hi = oy + 5;
            var structures = new (string Name, List<(int X, int Y, int Z, MaterialId Material)> Cells)[]
            {
                ("sluice gate", CellsOf(w => VoxelShelterBuilder.ConstructAquiferSluiceGate(w, layout.SluiceGateX, oy, layout.SluiceGateZ),
                    layout.SluiceGateX - 2, layout.SluiceGateX + 2, lo, hi, layout.SluiceGateZ - 3, layout.SluiceGateZ + 3)),
                ("dam (without the chute)", CellsOf(w => VoxelShelterBuilder.ConstructHydrostaticSluiceDamGate(w, layout.DamX, oy, layout.DamZ),
                    layout.DamX, layout.DamX + 4, lo, hi, layout.DamZ - 2, layout.DamZ + 2)),
                ("farm", CellsOf(w => VoxelShelterBuilder.ConstructAlluvialFloodplainFarm(w, layout.FarmX, oy, layout.FarmZ),
                    layout.FarmX - 3, layout.FarmX + 1, lo, hi, layout.FarmZ - 2, layout.FarmZ + 2)),
                ("waterwheel", CellsOf(w => VoxelShelterBuilder.ConstructOvershotWaterwheelAndAxleLine(w, layout.WaterwheelX, oy, layout.WaterwheelZ),
                    layout.WaterwheelX - 2, layout.WaterwheelX + 2, lo, hi, layout.WaterwheelZ - 6, layout.WaterwheelZ + 2)),
            };

            foreach (var (name, cells) in structures)
            {
                Assert.NotEmpty(cells);
                foreach (var c in cells)
                {
                    MaterialId actual = world.GetVoxel(c.X, c.Y, c.Z).Material;
                    Assert.True(actual == c.Material,
                        $"seed {seedText}: the {name} cell ({c.X}, {c.Y}, {c.Z}) should be {c.Material}, but the full shelter has {actual}.");
                }
            }
        }
    }
}
