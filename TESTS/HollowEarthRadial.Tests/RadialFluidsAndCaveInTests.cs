using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class RadialFluidsAndCaveInTests
{
    [Fact]
    public void RadialFluids_FlowAndPoolRadially_OnFloorWallAndCeiling()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 20.0f,
            outerRadius: 28.0f,
            reliefAmplitude: 0.0f,
            soilLayerThickness: 2.0f,
            bedrockLayerThickness: 2.0f,
            cavernThreshold: 0.0f);

        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        var fluidSim = new RadialFluidSimulator(in config);
        fluidSim.SyncFromVoxelWorld(hollow.World);

        // Place WaterDepth = 7 sources 4 voxels radially inward from:
        // -Y floor (inner shell at y = -21, cavity up to y = -20)
        // +X wall  (inner shell at x = +20, cavity up to x = +19)
        // +Y ceiling (inner shell at y = +20, cavity up to y = +19)
        (int sx, int sy, int sz, Vector3 expectedGDir)[] sources =
        {
            (0, -15, 0, -Vector3.UnitY), // Floor (-Y): falls along -Y
            (15, 0, 0, Vector3.UnitX),   // Wall (+X): falls along +X
            (0, 15, 0, Vector3.UnitY)    // Ceiling (+Y): falls along +Y (NOT -Y!)
        };

        foreach (var (sx, sy, sz, _) in sources)
        {
            Assert.False(fluidSim.GetCell(sx, sy, sz).IsSolid, $"Source ({sx},{sy},{sz}) must start in air cavity.");
            fluidSim.SetWaterDepth(sx, sy, sz, 7);
        }

        int initialVolume = fluidSim.TotalWaterVolume;
        Assert.Equal(21, initialVolume);

        for (ulong tick = 0; tick < 60; tick++)
        {
            fluidSim.Step(tick);
        }

        // Total fluid mass strictly conserved across the sphere.
        Assert.Equal(initialVolume, fluidSim.TotalWaterVolume);

        // Verify each source drained out of mid-air and pooled radially outward on its shell surface.
        // 1) -Y Floor: source (0, -15, 0) drained; water pooled around y = -19..-20 (and tangential neighbors).
        Assert.Equal(0, fluidSim.GetCell(0, -15, 0).WaterDepth);
        int floorPoolVol = SumRegionWater(fluidSim, -2, 2, -20, -18, -2, 2);
        Assert.Equal(7, floorPoolVol);
        Assert.Equal(0, SumRegionWater(fluidSim, -2, 2, -16, -13, -2, 2));

        // 2) +X Wall: source (15, 0, 0) drained; water pooled around x = +18..+19 against +X wall.
        Assert.Equal(0, fluidSim.GetCell(15, 0, 0).WaterDepth);
        int wallPoolVol = SumRegionWater(fluidSim, 18, 20, -2, 2, -2, 2);
        Assert.Equal(7, wallPoolVol);
        Assert.Equal(0, SumRegionWater(fluidSim, 13, 16, -2, 2, -2, 2));

        // 3) +Y Ceiling: source (0, 15, 0) drained UPWARD (+Y) toward ceiling, NOT downward (-Y)!
        Assert.Equal(0, fluidSim.GetCell(0, 15, 0).WaterDepth);
        int ceilingPoolVol = SumRegionWater(fluidSim, -2, 2, 18, 20, -2, 2);
        Assert.Equal(7, ceilingPoolVol);
        Assert.Equal(0, SumRegionWater(fluidSim, -2, 2, 12, 16, -2, 2));

        // Verify tangential spreading occurred on the shell (at least 2 cells hold water in each pool).
        Assert.True(CountWetCells(fluidSim, -2, 2, 18, 20, -2, 2) >= 2,
            "Expected ceiling pool to spread tangentially across curved shell.");
        Assert.True(CountWetCells(fluidSim, 18, 20, -2, 2, -2, 2) >= 2,
            "Expected wall pool to spread tangentially across curved shell.");

        // Verify radial gravity direction helper has zero -Y bias at +Y ceiling and +X wall.
        foreach (var (sx, sy, sz, expectedDir) in sources)
        {
            Vector3 g = fluidSim.GetGravityDirection(sx, sy, sz);
            Assert.True(Vector3.Dot(g, expectedDir) > 0.99f, $"Expected gDir {expectedDir}, got {g}");
        }
    }

    [Fact]
    public void RadialFluids_ConfinedPressure_EqualizesRadially()
    {
        // Build an isolated radial U-tube on the +Y ceiling hemisphere (gDir ~ +Y, inward up = -Y)
        // to prove Pascal's hydrostatic pressure head and inward equalization work without -Y gravity.
        var sim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -6, originY: 16, originZ: -3,
            sizeX: 13, sizeY: 13, sizeZ: 7);

        // Fill enclosure with solid granite first, then carve an inverted U-tube against the +Y ceiling:
        // Outer connecting channel at y = 26 (x = -2..2, z = 0)
        // Left high-head arm at x = -2 (y = 20..26, z = 0; open air at y = 19)
        // Right low-head arm at x = +2 (y = 20..26, z = 0; open air at y = 19)
        for (int z = -3; z <= 3; z++)
        {
            for (int y = 16; y <= 28; y++)
            {
                for (int x = -6; x <= 6; x++)
                {
                    sim.SetSolid(x, y, z, MaterialId.RockGranite);
                }
            }
        }

        // Carve U-tube air channel.
        for (int y = 19; y <= 26; y++)
        {
            sim.SetAir(-2, y, 0);
            sim.SetAir(2, y, 0);
        }
        for (int x = -2; x <= 2; x++)
        {
            sim.SetAir(x, 26, 0);
        }

        // Fill left arm (y = 20..26) + outer pipe (x = -1..2, y = 26) with WaterDepth = 7.
        // Right arm starts empty above y = 26 (y = 20..25 are empty Air!).
        for (int y = 20; y <= 26; y++)
        {
            sim.SetWaterDepth(-2, y, 0, 7);
        }
        for (int x = -1; x <= 2; x++)
        {
            sim.SetWaterDepth(x, 26, 0, 7);
        }

        int initialVolume = sim.TotalWaterVolume;

        // Tick 0: check hydrostatic pressure head and confinement before equalization finishes.
        sim.Step(0);

        ref readonly var leftTop = ref sim.GetCell(-2, 20, 0);
        ref readonly var leftDeep = ref sim.GetCell(-2, 26, 0);
        ref readonly var pipeMid = ref sim.GetCell(0, 26, 0);

        Assert.True(pipeMid.IsConfined, "Confined outer conduit cell with WaterDepth == 7 must set IsConfined = true.");
        Assert.True(leftDeep.PressureHeadKPa > leftTop.PressureHeadKPa + 30.0f,
            $"Expected radial hydrostatic pressure gradient (deep={leftDeep.PressureHeadKPa:F2} kPa vs top={leftTop.PressureHeadKPa:F2} kPa).");
        Assert.True(pipeMid.PressureHeadKPa > 30.0f,
            $"Expected confined conduit to carry high hydrostatic pressure head, got {pipeMid.PressureHeadKPa:F2} kPa.");

        // Step simulator to let confined hydrostatic pressure drive water radially inward (-Y) up the right arm.
        for (ulong tick = 1; tick < 180; tick++)
        {
            sim.Step(tick);
        }

        Assert.Equal(initialVolume, sim.TotalWaterVolume);

        // Right arm must have risen radially inward (-Y, away from +Y ceiling toward sphereCenter)!
        int rightArmVolume = 0;
        int highestInwardYInRightArm = 27;
        for (int y = 19; y <= 25; y++)
        {
            byte d = sim.GetCell(2, y, 0).WaterDepth;
            rightArmVolume += d;
            if (d > 0 && y < highestInwardYInRightArm)
            {
                highestInwardYInRightArm = y;
            }
        }

        Assert.True(rightArmVolume >= 12,
            $"Expected confined hydrostatic pressure to push substantial water radially inward up the right arm, got volume={rightArmVolume}.");
        Assert.True(highestInwardYInRightArm <= 24,
            $"Expected water in right arm to rise radially inward to y <= 24, reached y={highestInwardYInRightArm}.");
    }

    [Fact]
    public void RadialCaveIn_CollapsesUnsupportedOverhangAndFloatingIsland_RadiallyOutward()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 20.0f,
            outerRadius: 28.0f,
            reliefAmplitude: 0.0f,
            soilLayerThickness: 2.0f,
            bedrockLayerThickness: 2.5f,
            cavernThreshold: 0.0f);

        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        var scanner = new RadialStructuralScanner(in config);

        // Pre-check: intact hollow sphere without overhangs has zero collapses and RockSlade outer crust is anchored.
        Span<RadialCaveInEvent> events = stackalloc RadialCaveInEvent[128];
        int baselineCollapses = scanner.ScanAndCollapse(hollow.World, events);
        Assert.Equal(0, baselineCollapses);

        // 1) Construct a supported +X wall overhang:
        // Pillar from +X shell (x=20) inward to x=15 at y=0, z=0, plus a 4-voxel SoilLoam beam along +Y (y=1..4 at x=15, z=0).
        // MaxUnsupportedSpan for SoilLoam is ~1.46 voxels, so y=1 is supported, while y=2..4 exceed span once pillar or span is tested.
        // First build with RockGranite pillar at y=0 (x=15..19) and RockGranite support at y=1..4 (x=15..19) — wait:
        // Build a SoilLoam bridge at x=15, y=1..4 supported at BOTH ends (pillars at y=0 and y=5) so span from nearest pillar <= 2,
        // wait: SoilLoam MaxUnsupportedSpan = 1.46, so a 2-voxel SoilLoam overhang (y=1) is within span (dist=1), and y=2..4 (dist=2..4) exceeds it!
        Voxel soil = Voxel.CreateSolid(MaterialId.SoilLoam);
        Voxel granite = Voxel.CreateSolid(MaterialId.RockGranite);

        // Pillar at y = 0 connecting x = 15..19 to the +X shell (x = 20).
        for (int x = 15; x <= 19; x++)
        {
            hollow.World.SetVoxel(x, 0, 0, in granite);
        }
        // Build a 1-voxel SoilLoam stub at (15, 1, 0): dist = 1 <= 1.46 -> stable!
        hollow.World.SetVoxel(15, 1, 0, in soil);
        Assert.Equal(0, scanner.ScanAndCollapse(hollow.World, 16, 0, 0, scanRadius: 10, events));

        // Now sever the support pillar at (18, 0, 0) and extend the +X wall overhang (y = 1..3 at x = 15) + carve a floating island!
        // Also construct a severed ceiling overhang & floating island near +Y ceiling (y = 14, x = -1..1, z = 0).
        hollow.World.SetVoxel(18, 0, 0, Voxel.Air); // Severs pillar on +X wall!
        hollow.World.SetVoxel(15, 2, 0, in soil);
        hollow.World.SetVoxel(15, 3, 0, in soil);

        // Build a ceiling pillar at (0, 16..19, 0) with a 1-voxel SoilLoam overhang at (1, 16, 0) (dist = 1 <= 1.46 -> stable!).
        hollow.World.SetVoxel(0, 19, 0, in granite);
        hollow.World.SetVoxel(0, 18, 0, in granite);
        hollow.World.SetVoxel(0, 17, 0, in granite);
        hollow.World.SetVoxel(0, 16, 0, in granite);
        hollow.World.SetVoxel(1, 16, 0, in soil);
        Assert.Equal(0, scanner.ScanAndCollapse(hollow.World, 0, 17, 0, scanRadius: 5, events));

        // Extend overhang to (2, 16, 0) (dist = 2 > 1.46 -> collapses radially outward +Y),
        // then sever the ceiling pillar at (0, 18, 0) and place a floating island near +Y ceiling.
        hollow.World.SetVoxel(2, 16, 0, in soil);
        Assert.Equal(1, scanner.ScanAndCollapse(hollow.World, 0, 17, 0, scanRadius: 5, events));
        Assert.True(hollow.World.GetVoxel(1, 16, 0).IsSolid);

        hollow.World.SetVoxel(0, 18, 0, Voxel.Air); // Severs ceiling pillar!
        hollow.World.SetVoxel(-1, 14, 4, in granite);
        hollow.World.SetVoxel(0, 14, 4, in granite);
        hollow.World.SetVoxel(1, 14, 4, in granite);

        // Run scanner over the +X wall overhang.
        int wallEventCount = scanner.ScanAndCollapse(hollow.World, 16, 1, 0, scanRadius: 10, events);
        Assert.True(wallEventCount >= 3, $"Expected >= 3 wall collapse events after severing pillar, got {wallEventCount}.");

        for (int i = 0; i < wallEventCount; i++)
        {
            ref readonly var ev = ref events[i];
            Assert.True(ev.TriggeredCollapse);
            Assert.True(ev.FallDistanceMeters >= 0.9f, $"Expected positive radial fall distance, got {ev.FallDistanceMeters}");
            Assert.True(ev.KineticEnergyJoules > 0.0f);
            Assert.True(ev.GravityDirection.X > 0.8f, $"Expected +X outward radial gravity on wall, got {ev.GravityDirection}");
            Assert.True(ev.ImpactX > ev.X, $"Expected wall debris to fall radially outward (+X), originX={ev.X}, impactX={ev.ImpactX}.");
        }

        // Original overhanging wall positions must now be Air, and debris must rest against +X shell.
        Assert.True(hollow.World.GetVoxel(15, 1, 0).IsAir);
        Assert.True(hollow.World.GetVoxel(15, 2, 0).IsAir);
        Assert.True(hollow.World.GetVoxel(15, 3, 0).IsAir);

        // Run scanner over the +Y ceiling floating island & severed ceiling overhang.
        int ceilingEventCount = scanner.ScanAndCollapse(hollow.World, 0, 16, 2, scanRadius: 10, events);
        Assert.True(ceilingEventCount >= 6, $"Expected >= 6 ceiling collapse events (3 floating + 3 severed overhang), got {ceilingEventCount}.");

        for (int i = 0; i < ceilingEventCount; i++)
        {
            ref readonly var ev = ref events[i];
            Assert.True(ev.TriggeredCollapse);
            Assert.True(ev.GravityDirection.Y > 0.85f, $"Expected +Y outward radial gravity at ceiling, got {ev.GravityDirection}");
            Assert.True(ev.ImpactY > ev.Y, $"Expected ceiling debris to collapse radially outward (+Y toward shell), originY={ev.Y}, impactY={ev.ImpactY}.");
            Assert.True(ev.FallDistanceMeters >= 0.9f, $"Expected positive radial fall onto ceiling shell, got {ev.FallDistanceMeters:F2}m.");
        }

        // Floating island & severed ceiling overhang origins are now Air; debris landed against +Y ceiling shell.
        Assert.True(hollow.World.GetVoxel(0, 14, 4).IsAir);
        Assert.True(hollow.World.GetVoxel(0, 19, 4).IsSolid);
        Assert.True(hollow.World.GetVoxel(1, 16, 0).IsAir);

        // Anchored outer bedrock crust (RockSlade at r >= 25.5) must remain completely intact.
        Assert.Equal(MaterialId.RockSlade, hollow.World.GetVoxel(27, 0, 0).Material);
        Assert.Equal(MaterialId.RockSlade, hollow.World.GetVoxel(0, 27, 0).Material);
        Assert.Equal(MaterialId.RockSlade, hollow.World.GetVoxel(0, -27, 0).Material);
    }

    [Fact]
    public void RadialFluidsAndCaveIn_SteadyStateStep_AllocatesZeroBytes()
    {
        Assert.True(Marshal.SizeOf<DfPressurizedFluidCell>() > 0);
        Assert.True(Marshal.SizeOf<RadialCaveInEvent>() > 0);

        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 16.0f,
            outerRadius: 24.0f,
            reliefAmplitude: 1.5f,
            soilLayerThickness: 2.0f,
            bedrockLayerThickness: 2.0f,
            cavernThreshold: 0.0f);

        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        var fluidSim = new RadialFluidSimulator(in config);
        fluidSim.SyncFromVoxelWorld(hollow.World);

        // Seed active radial fluid sources on floor, wall, and ceiling.
        fluidSim.SetWaterDepth(0, -12, 0, 7);
        fluidSim.SetWaterDepth(12, 0, 0, 7);
        fluidSim.SetWaterDepth(0, 12, 0, 7);

        var scanner = new RadialStructuralScanner(in config);
        Span<RadialCaveInEvent> events = stackalloc RadialCaveInEvent[64];

        // Warm up JIT, thread-local caches, and settle any initial shell adjustments.
        for (ulong t = 0; t < 20; t++)
        {
            fluidSim.Step(t);
        }
        scanner.ScanAndCollapse(hollow.World, events);
        scanner.ScanAndCollapse(hollow.World, 0, 15, 0, scanRadius: 8, events);

        long beforeFluid = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 20; t < 80; t++)
        {
            fluidSim.Step(t);
        }
        long fluidDelta = GC.GetAllocatedBytesForCurrentThread() - beforeFluid;
        Assert.Equal(0L, fluidDelta);

        int totalCollapsed = 0;
        long beforeScanner = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            totalCollapsed += scanner.ScanAndCollapse(hollow.World, events);
            totalCollapsed += scanner.ScanAndCollapse(hollow.World, 0, 15, 0, scanRadius: 8, events);
        }
        long scannerDelta = GC.GetAllocatedBytesForCurrentThread() - beforeScanner;
        Assert.Equal(0, totalCollapsed);
        Assert.Equal(0L, scannerDelta);
    }

    private static int SumRegionWater(
        RadialFluidSimulator sim,
        int minX, int maxX,
        int minY, int maxY,
        int minZ, int maxZ)
    {
        int sum = 0;
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (sim.TryGetCellSample(x, y, z, out var cell) && !cell.IsSolid)
                    {
                        sum += cell.WaterDepth;
                    }
                }
            }
        }
        return sum;
    }

    private static int CountWetCells(
        RadialFluidSimulator sim,
        int minX, int maxX,
        int minY, int maxY,
        int minZ, int maxZ)
    {
        int count = 0;
        for (int z = minZ; z <= maxZ; z++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (sim.TryGetCellSample(x, y, z, out var cell) && !cell.IsSolid && cell.WaterDepth > 0)
                    {
                        count++;
                    }
                }
            }
        }
        return count;
    }
}
