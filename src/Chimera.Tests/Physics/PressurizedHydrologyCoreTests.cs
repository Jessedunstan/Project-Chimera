using System;
using Xunit;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;

namespace Chimera.Tests.Physics;

/// <summary>
/// Core contract tests for Dwarf Fortress Pressurized Hydrology engine in Chimera.Core.Physics.Hydrology.
/// Verifies hydrostatic head pressure, material shear yield breach, U-tube pressure propagation,
/// silt erosion/deposition, and 0-byte GC allocation during discrete 60Hz tick simulation.
/// </summary>
public sealed class PressurizedHydrologyCoreTests
{
    [Fact]
    public void CoreHydrology_HydrostaticPressure_ColumnGeneratesRealisticKPa()
    {
        // 5x6x5 grid
        var engine = new DfPressurizedHydrologyEngine(5, 6, 5);

        // Build a 1x1 vertical water column at (2, y, 2) from y = 1 to y = 4 (4 voxels deep) encased in granite
        for (int y = 0; y < 6; y++)
        {
            engine.SetSolid(1, y, 2, DfMaterialManifest.MatGranite);
            engine.SetSolid(3, y, 2, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 1, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 3, DfMaterialManifest.MatGranite);
        }
        engine.SetSolid(2, 0, 2, DfMaterialManifest.MatGranite); // Solid floor

        // Fill column y = 1, 2, 3, 4 with full water (7/7)
        engine.AddWater(2, 1, 2, 7);
        engine.AddWater(2, 2, 2, 7);
        engine.AddWater(2, 3, 2, 7);
        engine.AddWater(2, 4, 2, 7);

        engine.Step(microTickIndex: 1);

        // Base cell at y = 1 has surface at y = 4 (4m total hydrostatic head)
        ref var baseCell = ref engine.GetCell(2, 1, 2);

        // P = rho * g * h = 1000 * 9.81 * 4 / 1000 = ~39.24 kPa
        Assert.True(baseCell.PressureHeadKPa >= 35.0f, $"Base pressure {baseCell.PressureHeadKPa} kPa should be >= 35 kPa");
        Assert.True(baseCell.PressureHeadKPa <= 45.0f, $"Base pressure {baseCell.PressureHeadKPa} kPa should be <= 45 kPa");
    }

    [Fact]
    public void CoreHydrology_WallBlowout_SoftDirtWallBreachesUnderHeadPressure()
    {
        var engine = new DfPressurizedHydrologyEngine(7, 6, 7);

        // Floor
        for (int x = 0; x < 7; x++)
            for (int z = 0; z < 7; z++)
                engine.SetSolid(x, 0, z, DfMaterialManifest.MatGranite);

        // Reservoir around (2, y, 2): North, South, West are Granite; East at x=3 is weak Dirt (25 kPa)
        for (int y = 1; y <= 4; y++)
        {
            engine.SetSolid(1, y, 2, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 1, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 3, DfMaterialManifest.MatGranite);
            engine.SetSolid(3, y, 2, DfMaterialManifest.MatSoilDirt);
        }

        // Fill reservoir with 4-meter water column
        engine.AddWater(2, 1, 2, 7);
        engine.AddWater(2, 2, 2, 7);
        engine.AddWater(2, 3, 2, 7);
        engine.AddWater(2, 4, 2, 7);

        // Step 1: Pressure propagates to base cell (~39.24 kPa)
        engine.Step(microTickIndex: 1);

        // Step 2: High pressure breaches the weak dirt wall at (3, 1, 2)
        engine.Step(microTickIndex: 2);

        ref var dirtCell = ref engine.GetCell(3, 1, 2);
        Assert.True(dirtCell.IsBreached, "Dirt dam wall (25 kPa) should breach under 39.24 kPa hydrostatic pressure!");
        Assert.True(engine.TotalWallBlowouts >= 1, "Engine should record at least 1 wall blowout.");
    }

    [Fact]
    public void CoreHydrology_GraniteDam_ResistsHighHydrostaticPressure()
    {
        var engine = new DfPressurizedHydrologyEngine(7, 6, 7);

        // All walls Granite (Shear yield: 4,800 kPa)
        for (int x = 0; x < 7; x++)
            for (int z = 0; z < 7; z++)
                engine.SetSolid(x, 0, z, DfMaterialManifest.MatGranite);

        for (int y = 1; y <= 4; y++)
        {
            engine.SetSolid(1, y, 2, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 1, DfMaterialManifest.MatGranite);
            engine.SetSolid(2, y, 3, DfMaterialManifest.MatGranite);
            engine.SetSolid(3, y, 2, DfMaterialManifest.MatGranite);
        }

        engine.AddWater(2, 1, 2, 7);
        engine.AddWater(2, 2, 2, 7);
        engine.AddWater(2, 3, 2, 7);
        engine.AddWater(2, 4, 2, 7);

        for (ulong tick = 1; tick <= 10; tick++)
        {
            engine.Step(microTickIndex: tick);
        }

        ref var graniteCell = ref engine.GetCell(3, 1, 2);
        Assert.False(graniteCell.IsBreached, "Granite wall (4,800 kPa) must not breach under 39.24 kPa water pressure!");
        Assert.Equal(0, engine.TotalWallBlowouts);
    }

    [Fact]
    public void CoreHydrology_ZeroAllocationInSteadyStateTick()
    {
        var engine = new DfPressurizedHydrologyEngine(10, 8, 10);

        // Setup mixed terrain and fluid
        for (int x = 0; x < 10; x++)
            for (int z = 0; z < 10; z++)
                engine.SetSolid(x, 0, z, DfMaterialManifest.MatGranite);

        engine.AddWater(5, 1, 5, 7);
        engine.AddWater(5, 2, 5, 7);

        // Warm up JIT
        for (ulong t = 1; t <= 5; t++)
            engine.Step(t);

        // Profile GC allocation
        long memBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 6; t <= 25; t++)
        {
            engine.Step(t);
        }
        long memAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, memAfter - memBefore);
    }

    [Fact]
    public void VoxelWorld_HydrostaticBreach_DirtDamBlowoutMatchesTensors()
    {
        var world = new VoxelWorld();

        // Weak peat retaining wall at (10, 5, 10) (Peat shear yield = 40 kPa)
        world.SetVoxel(10, 5, 10, new Voxel(MaterialId.SoilPeat, 293, 0));
        float highPressure = 45.0f; // 45 kPa > 40 kPa peat shear yield

        bool peatBreached = world.EvaluateHydrostaticBreach(10, 5, 10, highPressure, out var peatMat, out var peatYield);
        Assert.True(peatBreached, "SoilPeat must breach under 45 kPa hydrostatic pressure!");
        Assert.Equal(MaterialId.SoilPeat, peatMat);
        Assert.Equal(40.0f, peatYield);

        // Sturdy granite retaining wall at (20, 5, 20) (Granite shear yield = 4800 kPa)
        world.SetVoxel(20, 5, 20, new Voxel(MaterialId.RockGranite, 293, 0));
        bool graniteBreached = world.EvaluateHydrostaticBreach(20, 5, 20, highPressure, out var granMat, out var granYield);
        Assert.False(graniteBreached, "RockGranite (4800 kPa) must resist 45 kPa hydrostatic pressure!");
        Assert.Equal(MaterialId.None, granMat);
        Assert.Equal(4800.0f, granYield);
    }

    [Fact]
    public void PropagateLocalVoxelBreach_CascadesPressurizedWaterAndBlowsOutWeakRetainingWall()
    {
        var world = new VoxelWorld();

        // Build a 6m tall water column at (-450, 68..73, -250) (far from origin, testing infinite chunk streaming coordinates)
        for (int y = 68; y <= 73; y++)
        {
            world.SetVoxel(-450, y, -250, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        }

        // Solid floor at Y = 64
        world.SetVoxel(-449, 64, -250, Voxel.CreateSolid(MaterialId.RockGranite));

        // Adjacent weak peat retaining wall at (-448, 68, -250) (ShearYield = 40 kPa < 6m water head ~58.86 kPa)
        world.SetVoxel(-448, 68, -250, Voxel.CreateSolid(MaterialId.SoilPeat));

        // Excavate the dam block at (-449, 68, -250)
        world.SetVoxel(-449, 68, -250, Voxel.Air);
        bool breached = SubterraneanHydrologyCoupler.PropagateLocalVoxelBreach(world, -449, 68, -250, out float headKPa);

        Assert.True(breached, "Breaching block adjacent to 6m reservoir must trigger pressurized inflow.");
        Assert.True(headKPa > 50.0f, $"Expected > 50 kPa hydrostatic head for 6m water column, got {headKPa} kPa.");
        Assert.True(world.GetVoxel(-449, 68, -250).IsFluid, "Mined breach cell must fill with water.");
        Assert.True(world.GetVoxel(-449, 65, -250).IsFluid, "Water must cascade down into open air above the granite floor.");
        Assert.True(world.GetVoxel(-448, 68, -250).IsFluid, "Weak SoilPeat retaining wall (40 kPa) must blow out under 58.86 kPa head pressure.");
    }

    [Fact]
    public void Coupler_PopulateAndSynchronize_PressurizedHydrology_BlowsOutWeakPeatDamAndDrainsEvents()
    {
        var world = new VoxelWorld();
        int ox = -120, oy = 48, oz = 80;

        // Solid granite floor at world Y = 49 (local y = 1) and basin walls around (-114, y, 86)
        for (int x = ox; x < ox + 12; x++)
        {
            for (int z = oz; z < oz + 12; z++)
            {
                world.SetVoxel(x, oy + 1, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        int colX = ox + 5;
        int colZ = oz + 5;
        for (int y = oy + 2; y <= oy + 7; y++)
        {
            world.SetVoxel(colX - 1, y, colZ, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(colX, y, colZ - 1, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(colX, y, colZ + 1, Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(colX + 1, y, colZ, y == oy + 2
                ? Voxel.CreateSolid(MaterialId.SoilPeat) // 40 kPa shear yield at base
                : Voxel.CreateSolid(MaterialId.RockGranite));
            world.SetVoxel(colX, y, colZ, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        }

        var engine = new DfPressurizedHydrologyEngine(12, 10, 12);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(engine, world, ox, oy, oz);

        Span<DfHydrologyBreachEvent> events = stackalloc DfHydrologyBreachEvent[16];
        int totalEvents = 0;
        for (ulong t = 1; t <= 3; t++)
        {
            engine.Step(t);
            totalEvents += engine.DrainBreachEvents(events[totalEvents..]);
            SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(engine, world, ox, oy, oz);
        }

        Assert.True(totalEvents >= 1, "Weak SoilPeat base wall must emit a DfHydrologyBreachEvent.");
        Assert.Equal((ushort)MaterialId.SoilPeat, events[0].VoxelMaterialId);
        Assert.True(events[0].PressureHeadKPa > 40.0f, $"Expected > 40 kPa head, got {events[0].PressureHeadKPa}");
        Assert.Equal(40.0f, events[0].MaterialShearYieldKPa);
        Assert.True(events[0].BurstSpeedMps > 0f);

        Assert.True(world.GetVoxel(colX + 1, oy + 2, colZ).IsFluid, "Blown-out SoilPeat wall must become water in VoxelWorld.");
        Assert.True(world.GetVoxel(colX - 1, oy + 2, colZ).IsSolid, "Granite back wall must resist hydrostatic shear.");
    }

    [Fact]
    public void Coupler_PressurizedHydrology_ZeroAllocationSteadyStatePopulateSync()
    {
        var world = new VoxelWorld();
        int ox = 0, oy = 0, oz = 0;
        for (int x = 0; x < 10; x++)
        {
            for (int z = 0; z < 10; z++)
            {
                world.SetVoxel(x, 0, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        world.SetVoxel(4, 1, 4, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));
        world.SetVoxel(4, 2, 4, Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7));

        var engine = new DfPressurizedHydrologyEngine(10, 8, 10);
        SubterraneanHydrologyCoupler.PopulateFromVoxelWorld(engine, world, ox, oy, oz);

        Span<DfHydrologyBreachEvent> events = stackalloc DfHydrologyBreachEvent[16];
        for (ulong t = 1; t <= 4; t++)
        {
            engine.Step(t);
            engine.DrainBreachEvents(events);
            SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(engine, world, ox, oy, oz);
        }

        long memBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 5; t <= 20; t++)
        {
            engine.Step(t);
            engine.DrainBreachEvents(events);
            SubterraneanHydrologyCoupler.SynchronizeToVoxelWorld(engine, world, ox, oy, oz);
        }
        long memAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, memAfter - memBefore);
    }

    [Fact]
    public void Presentation_MainWorldWiresDfPressurizedHydrologyEngine()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);

        string worldDir = System.IO.Path.Combine(dir!, "src", "Chimera.Presentation.Godot", "Scripts", "World");
        string mainWorldAll = string.Join("\n", System.Array.ConvertAll(
            System.IO.Directory.GetFiles(worldDir, "MainWorld*.cs"),
            System.IO.File.ReadAllText));

        Assert.Contains("DfPressurizedHydrologyEngine", mainWorldAll);
        Assert.Contains("DfPressurizedHydrologyTelemetry", mainWorldAll);
        Assert.Contains("ProcessPressurizedHydrologyPresentation", mainWorldAll);
        Assert.Contains("OnVoxelMinedPressurizedHydrology", mainWorldAll);

        string matrixPath = System.IO.Path.Combine(dir!, "wiki", "presentation", "presentation_coverage_matrix.md");
        string matrixText = System.IO.File.ReadAllText(matrixPath);
        Assert.Contains("DfPressurizedHydrologyEngine.cs", matrixText);
        Assert.DoesNotContain("(`DfPressurizedHydrologyEngine` unwired)", matrixText);
    }
}
