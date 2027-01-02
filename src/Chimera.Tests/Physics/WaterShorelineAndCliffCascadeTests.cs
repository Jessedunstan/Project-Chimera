using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

public sealed class WaterShorelineAndCliffCascadeTests
{
    [Fact]
    public void GreedyVoxelMesher_FullDepthWaterTouchingDrySolidShoreline_ContoursDownWithoutFloatingShelf()
    {
        var world = new VoxelWorld();
        var mesher = new GreedyVoxelMesher();

        // Dry solid terrain bed at y=1 for x in [2..9], z in [2..9]
        for (int x = 2; x <= 9; x++)
        {
            for (int z = 2; z <= 9; z++)
            {
                world.SetVoxel(x, 1, z, Voxel.CreateSolid(MaterialId.SoilLoam));
            }
        }

        // Full-depth water (FluidVolume = 255) filling an L-shaped bay at y=2:
        // x in [3..6], z in [3..6], except (6, 2, 6) is dry air (creates openEdgeCount == 1 concave corner at (6, 2, 6))
        // and x == 7 is dry air (creates openEdgeCount == 2 straight shoreline along x == 7).
        var fullWater = Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7).WithFluidVolume(255);
        for (int x = 3; x <= 6; x++)
        {
            for (int z = 3; z <= 6; z++)
            {
                if (x == 6 && z == 6)
                {
                    continue;
                }
                world.SetVoxel(x, 2, z, in fullWater);
            }
        }

        // Also place a shoreline rock block at (7, 2, 4) to test mixed solid + dry-ground corner at (7, 2, 5)
        world.SetVoxel(7, 2, 4, Voxel.CreateSolid(MaterialId.RockGranite));

        // 1. Interior fluid-to-fluid corner stays continuous at full water surface (y = 3.0)
        float interiorY = GreedyVoxelMesher.GetFluidCornerElevation(world, 5, 2, 5);
        Assert.InRange(interiorY, 2.999f, 3.001f);

        // 2. Straight shoreline corner touching dry solid ground (x=7, z=6) contours down <= 2.08f (no shelf)
        float straightShoreY = GreedyVoxelMesher.GetFluidCornerElevation(world, 7, 2, 6);
        Assert.InRange(straightShoreY, 2.03f, 2.08f);

        // 3. Concave bay corner touching 1 dry solid ground cell (x=6, z=6) contours down <= 2.08f (no 0.55m shelf)
        float concaveShoreY = GreedyVoxelMesher.GetFluidCornerElevation(world, 6, 2, 6);
        Assert.InRange(concaveShoreY, 2.03f, 2.08f);

        // 4. Mixed solid-bank + dry-ground shoreline corner (x=7, z=5) contours down <= 2.08f (no 0.42m/0.72m shelf)
        float mixedShoreY = GreedyVoxelMesher.GetFluidCornerElevation(world, 7, 2, 5);
        Assert.InRange(mixedShoreY, 2.03f, 2.08f);

        // 5. Verify generated fluid mesh vertices along the shoreline match the contoured shoreline height
        var meshes = new List<ChunkMeshData>();
        world.RemeshDirty(mesher, meshes);
        Assert.Single(meshes);

        bool foundContouredShoreVertex = false;
        var verts = meshes[0].FluidVerticesSpan;
        for (int i = 0; i < verts.Length; i++)
        {
            if (verts[i].Y >= 2.03f && verts[i].Y <= 2.08f)
            {
                foundContouredShoreVertex = true;
                break;
            }
        }
        Assert.True(foundContouredShoreVertex, "Shoreline fluid mesh must emit contoured vertices in [2.03, 2.08].");
    }

    [Fact]
    public void RadialFluidSimulator_StaticWaterCliffAndChunkBoundaryCanyon_WakesAndCascadesImmediately()
    {
        // Large enough static reservoir (> MaxActiveCellsPerTick = 512) so naive ring-cursor would starve the cliff edge.
        var world = new VoxelWorld();
        var sim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: 0,
            originY: -40,
            originZ: 0,
            sizeX: 32,
            sizeY: 20,
            sizeZ: 20,
            gravitySign: 1.0f);

        // Solid floor at y = -39 across all x,z
        for (int x = 0; x < 32; x++)
        {
            for (int z = 0; z < 20; z++)
            {
                world.SetVoxel(x, -39, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        // Chunk 0 (x in [0..15]): static vertical cliff of full depth-7 water from y = -38 to y = -28 (15 * 11 * 20 = 3300 cells > 512!)
        // Chunk 1 (x in [16..31]): open canyon air from y = -38 to y = -28.
        var water = Voxel.CreateFluid(MaterialId.LiquidWater, fluidDepth: 7).WithFluidVolume(255);
        for (int x = 1; x <= 15; x++)
        {
            for (int y = -38; y <= -28; y++)
            {
                for (int z = 1; z < 19; z++)
                {
                    world.SetVoxel(x, y, z, in water);
                }
            }
        }

        // Load only Chunk 0 first (x=0..15, z=0..15, y=-40..-25), then load Chunk 1 across chunk boundary x=16
        sim.SyncFromVoxelWorld(world);
        // Simulate late chunk arrival at chunk (1, -3, 0) & (1, -2, 0) by carving/syncing chunk boundary
        sim.SyncChunkFromVoxelWorld(world, 1, -3, 0);
        sim.SyncChunkFromVoxelWorld(world, 1, -2, 0);

        // Step a small number of ticks (10 ticks at 60Hz) — even with MaxActiveCellsPerTick = 512 and 3,000+ reservoir cells,
        // prioritized cliff-edge cells must wake and cascade into open canyon (x >= 16) instead of freezing as a wall.
        for (ulong t = 1; t <= 10; t++)
        {
            sim.Step(t);
        }

        int canyonWaterDepth = 0;
        for (int x = 16; x <= 20; x++)
        {
            for (int y = -38; y <= -28; y++)
            {
                canyonWaterDepth += sim.GetCell(x, y, 10).WaterDepth;
            }
        }

        Assert.True(canyonWaterDepth > 0,
            $"Expected static water cliff at x=15 to wake and cascade into open canyon x>=16 within 10 ticks, got depth={canyonWaterDepth}.");
        Assert.True(sim.GetCell(16, -38, 10).WaterDepth > 0,
            "Expected cascaded water to fall down to the canyon floor (y=-38, x=16).");

        // Also verify SetAir (mining a solid dam wall) wakes adjacent static water and triggers cascade
        var damSim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -4,
            originY: -32,
            originZ: -4,
            sizeX: 12,
            sizeY: 12,
            sizeZ: 12,
            gravitySign: 1.0f);

        for (int x = -4; x <= 7; x++)
        {
            for (int z = -4; z <= 7; z++)
            {
                damSim.SetSolid(x, -31, z, MaterialId.RockGranite);
            }
        }
        // Solid wall at x=1 and side containment at z=-1, z=1, x=-1 holding back water at x=0, y=-30..-26
        for (int y = -30; y <= -26; y++)
        {
            damSim.SetSolid(-1, y, 0, MaterialId.RockGranite);
            damSim.SetSolid(0, y, -1, MaterialId.RockGranite);
            damSim.SetSolid(0, y, 1, MaterialId.RockGranite);
            damSim.SetSolid(1, y, 0, MaterialId.RockGranite);
            damSim.SetWaterDepth(0, y, 0, 7);
        }
        // Breach the dam at (1, -28, 0)
        damSim.SetAir(1, -28, 0);
        for (ulong t = 1; t <= 8; t++)
        {
            damSim.Step(t);
        }
        Assert.True(damSim.GetCell(2, -30, 0).WaterDepth > 0 || damSim.GetCell(1, -28, 0).WaterDepth > 0,
            "Carving air beside static water via SetAir must wake and cascade fluid through the breach into (2,-30,0).");
    }

    [Fact]
    public void RadialFluidSimulator_CliffCascadeAndSteadyState_AllocatesZeroBytesGC_Across1000Ticks()
    {
        var sim = new RadialFluidSimulator(
            sphereCenter: Vector3.Zero,
            originX: -8,
            originY: -36,
            originZ: -8,
            sizeX: 24,
            sizeY: 16,
            sizeZ: 16,
            gravitySign: 1.0f);

        for (int x = -8; x < 16; x++)
        {
            for (int z = -8; z < 8; z++)
            {
                sim.SetSolid(x, -35, z, MaterialId.RockGranite);
            }
        }

        for (int x = -6; x <= 2; x++)
        {
            for (int y = -34; y <= -28; y++)
            {
                for (int z = -3; z <= 3; z++)
                {
                    sim.SetWaterDepth(x, y, z, 7);
                }
            }
        }

        // Warm up JIT and internal state
        for (ulong t = 1; t <= 20; t++)
        {
            sim.Step(t);
        }

        // Re-seed another cliff wave and measure exact steady-state GC allocation across 1,000 ticks
        for (int y = -34; y <= -28; y++)
        {
            sim.SetWaterDepth(2, y, 0, 7);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (ulong t = 21; t <= 1020; t++)
        {
            sim.Step(t);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
