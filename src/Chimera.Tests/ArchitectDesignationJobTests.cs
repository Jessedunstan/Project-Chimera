using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class ArchitectDesignationJobTests
{
    private static VoxelWorld CreateFlatFloorWorld(int minX = -2, int maxX = 12, int floorY = 4, int minZ = -2, int maxZ = 12)
    {
        var world = new VoxelWorld();
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, floorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return world;
    }

    [Fact]
    public void PawnJobDriver3D_MineVoxelDesignation_PathfindsAndExcavatesTargetBlock()
    {
        var world = CreateFlatFloorWorld();
        // Place a solid limestone block on top of floor at (6, 5, 2)
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        Assert.True(world.GetVoxel(6, 5, 2).IsSolid);

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        var mental = new AdvancedMentalBreakSystem();

        // Enqueue MineVoxel designation
        var order = ArchitectDesignationOrder.CreateMineVoxel(6, 5, 2);
        Assert.True(driver.EnqueueDesignation(in order));
        Assert.Equal(1, driver.QueuedDesignationCount);

        // Evaluate highest priority job -> should return MineVoxel (utility 0.78 > idle)
        var bestJob = driver.EvaluateHighestPriorityJob(needs, mental, out float utility);
        Assert.Equal(PawnJobKind.MineVoxel, bestJob);
        Assert.True(utility > 0.70f);

        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out var startedOrder));
        Assert.Equal(order, startedOrder);
        Assert.Equal(PawnJobKind.MineVoxel, driver.CurrentJob);

        // Step 60Hz ticks until colonist reaches block and excavates it
        bool excavated = false;
        for (ulong tick = 1; tick <= 360; tick++)
        {
            driver.StepJobMicroTick(
                tick,
                world,
                in health,
                needs,
                ref pawnPos,
                ref velocity,
                out _,
                out _,
                out bool modified);

            if (modified && world.GetVoxel(6, 5, 2).IsAir)
            {
                excavated = true;
                break;
            }
        }

        Assert.True(excavated, "Colonist should autonomously pathfind to (6, 5, 2) and excavate the limestone block");
        Assert.True(world.GetVoxel(6, 5, 2).IsAir);
        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
    }

    [Fact]
    public void PawnJobDriver3D_ClearSiltDesignation_CleansMudSiltFromFloorWithoutBreakingStrain()
    {
        var world = CreateFlatFloorWorld();
        // Deposit MudSiltDepth.ArableSporeSoil (level 3) and plastic strain quantum 25 on floor at (5, 4, 3)
        var floorVoxel = world.GetVoxel(5, 4, 3)
            .WithMudSilt(MudSiltDepth.ArableSporeSoil)
            .WithStrainQuantum(25);
        world.SetVoxel(5, 4, 3, in floorVoxel);
        Assert.Equal(MudSiltDepth.ArableSporeSoil, world.GetVoxel(5, 4, 3).CustomData.MudSilt);
        Assert.Equal(25, world.GetVoxel(5, 4, 3).CustomData.StrainQuantum);

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        var order = ArchitectDesignationOrder.CreateClearSilt(5, 4, 3);
        Assert.True(driver.EnqueueDesignation(in order));

        Vector3 pawnPos = new(1.5f, 5.0f, 3.5f);
        Vector3 velocity = Vector3.Zero;

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 300; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (driver.CurrentJob == PawnJobKind.Idle)
            {
                break;
            }
        }

        var cleaned = world.GetVoxel(5, 4, 3);
        Assert.Equal(MudSiltDepth.CleanBedrock, cleaned.CustomData.MudSilt);
        Assert.Equal(25, cleaned.CustomData.StrainQuantum); // Preserves bits 0..5 strain!
    }

    [Fact]
    public void PawnJobDriver3D_FellFloraDesignation_HarvestsPlumpHelmetAndTimber()
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(5, 5, 4, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, bioluminescence: 80));
        Assert.Equal(MaterialId.FloraPlumpHelmet, world.GetVoxel(5, 5, 4).Material);

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        var order = ArchitectDesignationOrder.CreateFellFlora(5, 5, 4);
        Assert.True(driver.EnqueueDesignation(in order));

        Vector3 pawnPos = new(1.5f, 5.0f, 4.5f);
        Vector3 velocity = Vector3.Zero;

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 300; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (driver.CurrentJob == PawnJobKind.Idle)
            {
                break;
            }
        }

        Assert.True(world.GetVoxel(5, 5, 4).IsAir);
    }

    [Fact]
    public void PawnJobDriver3D_SmoothRockDesignation_DressesLimestoneAndClearsStrainAndSilt()
    {
        var world = CreateFlatFloorWorld();
        var roughLimestone = Voxel.CreateSolid(MaterialId.RockLimestone)
            .WithStrainQuantum(40)
            .WithMudSilt(MudSiltDepth.MoistSilt);
        world.SetVoxel(6, 5, 3, in roughLimestone);

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        var order = ArchitectDesignationOrder.CreateSmoothRock(6, 5, 3);
        Assert.True(driver.EnqueueDesignation(in order));

        Vector3 pawnPos = new(2.5f, 5.0f, 3.5f);
        Vector3 velocity = Vector3.Zero;

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 300; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (driver.CurrentJob == PawnJobKind.Idle)
            {
                break;
            }
        }

        var smoothed = world.GetVoxel(6, 5, 3);
        Assert.True(smoothed.IsSolid);
        Assert.Equal(MaterialId.RockMarble, smoothed.Material);
        Assert.Equal(0, smoothed.CustomData.StrainQuantum);
        Assert.Equal(MudSiltDepth.CleanBedrock, smoothed.CustomData.MudSilt);
    }

    [Fact]
    public void PawnJobDriver3D_ConstructStructureDesignation_PathfindsAndPlacesFortificationWall()
    {
        var world = CreateFlatFloorWorld();
        Assert.True(world.GetVoxel(7, 5, 5).IsAir);

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        var order = ArchitectDesignationOrder.CreateConstructStructure(7, 5, 5, MaterialId.RockGranite);
        Assert.True(driver.EnqueueDesignation(in order));

        Vector3 pawnPos = new(2.5f, 5.0f, 5.5f);
        Vector3 velocity = Vector3.Zero;

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 300; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (driver.CurrentJob == PawnJobKind.Idle)
            {
                break;
            }
        }

        var constructed = world.GetVoxel(7, 5, 5);
        Assert.True(constructed.IsSolid);
        Assert.Equal(MaterialId.RockGranite, constructed.Material);
        Assert.True(constructed.IsPlayerBuilt, "A colonist's construction is a built voxel, not natural rock.");
    }

    [Fact]
    public void PawnJobDriver3D_SteadyStateExecution_AllocatesZeroBytesOnHeap()
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(6, 5, 4, Voxel.CreateSolid(MaterialId.RockGranite));

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        var order = ArchitectDesignationOrder.CreateMineVoxel(6, 5, 4);
        driver.EnqueueDesignation(in order);

        Vector3 pawnPos = new(2.5f, 5.0f, 4.5f);
        Vector3 velocity = Vector3.Zero;

        // Warmup JIT & MaterialRegistry static table
        _ = MaterialRegistry.GetProperties(MaterialId.RockGranite);
        driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _);
        driver.StepJobMicroTick(1, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 2; tick <= 120; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        }

        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, afterBytes - beforeBytes);
    }

    [Fact]
    public void PawnJobDriver3D_UnreachableDesignation_IsSkippedWithoutStallingColonist()
    {
        var world = CreateFlatFloorWorld();
        // Place an unreachable block far outside the floor island at (90, 20, 90)
        world.SetVoxel(90, 20, 90, Voxel.CreateSolid(MaterialId.RockGranite));
        // And a reachable block at (5, 5, 2)
        world.SetVoxel(5, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();

        var unreachable = ArchitectDesignationOrder.CreateMineVoxel(90, 20, 90);
        var reachable = ArchitectDesignationOrder.CreateMineVoxel(5, 5, 2);

        driver.EnqueueDesignation(in unreachable);
        driver.EnqueueDesignation(in reachable);

        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out var startedOrder));
        Assert.Equal(reachable, startedOrder);
        Assert.Equal(PawnJobKind.MineVoxel, driver.CurrentJob);
    }

    [Fact]
    public void PawnJobDriver3D_ConstructStructureWhileStandingInTargetCell_StepsAwayBeforePlacingBlock()
    {
        var world = CreateFlatFloorWorld();
        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        // Colonist starts standing directly inside the target cell (4, 5, 4)
        Vector3 pawnPos = new(4.5f, 5.0f, 4.5f);
        Vector3 velocity = Vector3.Zero;

        var order = ArchitectDesignationOrder.CreateConstructStructure(4, 5, 4, MaterialId.RockGranite);
        driver.EnqueueDesignation(in order);

        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 180; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (driver.CurrentJob == PawnJobKind.Idle)
            {
                break;
            }
        }

        Assert.True(world.GetVoxel(4, 5, 4).IsSolid);
        // Verify colonist stepped out of (4, 5, 4) before constructing it
        int finalCellX = (int)MathF.Floor(pawnPos.X);
        int finalCellZ = (int)MathF.Floor(pawnPos.Z);
        Assert.False(finalCellX == 4 && finalCellZ == 4, "Colonist must step out of the constructed cell before placing the solid block");
    }

    [Fact]
    public void PawnJobDriver3D_HarvestCropDesignation_HarvestsTheMatureCropAndEndsTheJob()
    {
        var world = CreateFlatFloorWorld();
        // Plump Helmets need silt on the floor cell below the crop.
        world.SetVoxel(6, 4, 3, world.GetVoxel(6, 4, 3).WithMudSilt(MudSiltDepth.ArableSporeSoil));
        var flora = new CavernFloraSimEngine();
        Assert.True(flora.PlantCrop(6, 5, 3, world, initialProgress: 1.0f));
        Assert.Equal(1, flora.ActiveCropCount);
        Assert.Equal(MaterialId.FloraPlumpHelmet, world.GetVoxel(6, 5, 3).Material);

        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(1.5f, 5.0f, 9.5f) };
        var driver = new PawnJobDriver3D { FloraEngine = flora, Stockpile = stockpile };
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHarvestCrop(6, 5, 3)));
        Vector3 pawnPos = new(1.5f, 5.0f, 3.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));
        Assert.Equal(PawnJobKind.HarvestCrop, driver.CurrentJob);

        // The HUD message and the designation removal in MainWorld need the world-modified flag on the completion tick.
        bool modifiedOnHarvest = false;
        for (ulong tick = 1; tick <= 900 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            bool cropBefore = !world.GetVoxel(6, 5, 3).IsAir;
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out bool modified);
            if (cropBefore && world.GetVoxel(6, 5, 3).IsAir) modifiedOnHarvest = modified;
        }

        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
        Assert.True(modifiedOnHarvest);
        Assert.True(world.GetVoxel(6, 5, 3).IsAir, "The colonist must harvest the crop voxel.");
        Assert.Equal(0, flora.ActiveCropCount); // The crop record goes too: the flora engine must not grow it again.
        // The yield does not vanish: the colonist carries it into the colony stockpile.
        Assert.Equal(1, stockpile.GetUnits(MaterialId.FloraPlumpHelmet));
        Assert.True(Vector3.Distance(pawnPos, stockpile.Position) <= 1.25f, $"The colonist must carry the crop to the stockpile (at {pawnPos}).");
    }

    [Fact]
    public void PawnJobDriver3D_HaulToStockpileDesignation_CarriesTheBlockIntoTheStockpileAndEndsTheJob()
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 5.0f, 9.5f) };

        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();

        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 5, 2, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        bool carried = false;
        for (ulong tick = 1; tick <= 900 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            carried |= driver.CarriedMaterial == MaterialId.RockLimestone;
        }

        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
        Assert.True(carried, "The colonist must carry the block between the item cell and the stockpile.");
        Assert.True(world.GetVoxel(6, 5, 2).IsAir, "The colonist must pick the block up.");
        Assert.Equal(1, stockpile.GetUnits(MaterialId.RockLimestone));
        Assert.Equal(1, driver.TotalUnitsHauled);
        Assert.Equal(MaterialId.None, driver.CarriedMaterial);
        Assert.True(Vector3.Distance(pawnPos, stockpile.Position) <= 1.25f, $"The colonist must walk to the stockpile (at {pawnPos}).");
    }

    [Fact]
    public void PawnJobDriver3D_JobSurvivesPathCancels_AcrossOneBlockSteps()
    {
        // Uneven ground: a 1-block ridge (x = 4..6) between the colonist and the block to mine.
        var world = CreateFlatFloorWorld();
        for (int x = 4; x <= 6; x++)
            for (int z = -2; z <= 12; z++)
                world.SetVoxel(x, 5, z, Voxel.CreateSolid(MaterialId.RockGranite));
        world.SetVoxel(9, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));

        var driver = new PawnJobDriver3D();
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateMineVoxel(9, 5, 2)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        float verticalVelocity = 0f;
        var landing = new AgentLandingDetector(); // the MainWorld rule (MainWorld.Colonists.cs)
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        int pathCancels = 0;
        for (ulong tick = 1; tick <= 900 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);

            // Same as MainWorld.StepColonistMicroTick: gravity grounding, and a path cancel when the height changes.
            float prevY = pawnPos.Y;
            bool grounded = AgentGravityGrounding.Step(world, ref pawnPos, ref verticalVelocity);
            if (landing.StandsAtNewHeight(grounded, prevY, pawnPos.Y))
            {
                driver.Locomotion.CancelPath();
                pathCancels++;
            }
        }

        Assert.True(pathCancels > 0, "The test must cross a step: the path must be cancelled at least one time.");
        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
        Assert.True(world.GetVoxel(9, 5, 2).IsAir, "The colonist must keep the job after a path cancel and mine the block.");
    }

    private static int CountVoxels(VoxelWorld world, MaterialId material)
    {
        int count = 0;
        for (int x = -2; x <= 12; x++)
            for (int y = 3; y <= 8; y++)
                for (int z = -2; z <= 12; z++)
                    if (world.GetVoxel(x, y, z).Material == material) count++;
        return count;
    }

    [Theory]
    [InlineData(false)] // the path to the stockpile is walled off during the delivery
    [InlineData(true)]  // the player cancels the order during the delivery
    public void PawnJobDriver3D_HaulDeliveryStops_TheBlockIsPutDownAsAVoxel_NeverLost(bool cancelOrder)
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 5.0f, 10.5f) };
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 5, 2, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        bool stopped = false;
        for (ulong tick = 1; tick <= 900; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            if (!stopped && driver.CarriedMaterial == MaterialId.RockLimestone && Vector3.Distance(pawnPos, stockpile.Position) < 5.0f)
            {
                stopped = true;
                if (cancelOrder)
                {
                    driver.CancelDesignationsInBox(6, 5, 2, 6, 5, 2);
                }
                else
                {
                    // A 3-block wall ring around the stockpile cell: no path; the current path stops.
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            for (int y = 5; y <= 7; y++)
                                if (dx != 0 || dz != 0) world.SetVoxel(2 + dx, y, 10 + dz, Voxel.CreateSolid(MaterialId.RockGranite));
                    driver.Locomotion.CancelPath();
                }
            }

            if (stopped && driver.CurrentJob == PawnJobKind.Idle && driver.CarriedMaterial == MaterialId.None) break;
        }

        Assert.True(stopped, "The test must stop the delivery while the colonist carries the block.");
        Assert.Equal(MaterialId.None, driver.CarriedMaterial);
        Assert.Equal(0, stockpile.GetUnits(MaterialId.RockLimestone));
        Assert.True(world.GetVoxel(6, 5, 2).IsAir, "The block was picked up.");
        Assert.Equal(1, CountVoxels(world, MaterialId.RockLimestone)); // the block is in the world again: mass is kept
    }

    [Fact]
    public void PawnJobDriver3D_HaulWithoutStockpile_IsRefusedWithAReason_AndTheBlockStays()
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D(); // no stockpile
        var pathfinder = new VoxelPathfinder();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 5, 2, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(pathfinder, world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 600 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        }

        Assert.Equal(PawnJobKind.Idle, driver.CurrentJob);
        Assert.Equal(HaulRefusal.NoStockpile, driver.LastHaulRefusal);
        Assert.Equal(MaterialId.RockLimestone, world.GetVoxel(6, 5, 2).Material);
    }

    [Fact]
    public void PawnJobDriver3D_HaulDelivery_ReachesAStockpileCellThatHoldsBlocks()
    {
        // In the game the stockpile cell can hold blocks or a structure: no pawn can stand in it.
        // The delivery goes to the nearest stand cell next to the stockpile.
        var world = CreateFlatFloorWorld();
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        for (int y = 5; y <= 7; y++) world.SetVoxel(2, y, 10, Voxel.CreateSolid(MaterialId.RockGranite)); // a 3-block pile
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 5.0f, 10.5f) };
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 5, 2, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 1200 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        }

        Assert.Equal(HaulRefusal.None, driver.LastHaulRefusal);
        Assert.Equal(1, stockpile.GetUnits(MaterialId.RockLimestone));
    }

    [Fact]
    public void PawnJobDriver3D_TwoPathCancelsInOnePlace_DoNotEndTheJob()
    {
        // MainWorld can cancel the path on two ticks in a row before the pawn moves (step up, then grounding snap).
        var world = CreateFlatFloorWorld();
        world.SetVoxel(9, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(new ArchitectDesignationOrder(PawnJobKind.MineVoxel, 9, 5, 2)));
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _));

        for (ulong tick = 1; tick <= 3; tick++)
        {
            driver.Locomotion.CancelPath();
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            Assert.Equal(PawnJobKind.MineVoxel, driver.CurrentJob);
        }

        for (ulong tick = 4; tick <= 3000 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        }
        Assert.True(world.GetVoxel(9, 5, 2).IsAir, "The job continues after the cancels and mines the block.");
    }

    [Fact]
    public void PawnJobDriver3D_UnreachableOrder_IsDroppedWithAReasonInTheTrace()
    {
        var world = CreateFlatFloorWorld();
        world.SetVoxel(9, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        // Walls 3 blocks high around the target: no stand cell next to it can be reached.
        for (int x = 7; x <= 11; x++)
            for (int z = 0; z <= 4; z++)
                if (x == 7 || x == 11 || z == 0 || z == 4)
                    for (int y = 5; y <= 7; y++) world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
        var driver = new PawnJobDriver3D();
        Assert.True(driver.EnqueueDesignation(new ArchitectDesignationOrder(PawnJobKind.MineVoxel, 9, 5, 2)));

        Assert.False(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, new Vector3(1.5f, 5.0f, 2.5f), 1, out _));

        var last = driver.GetTraceEntry(driver.TraceCount - 1);
        Assert.Equal(JobTraceKind.OrderDropped, last.Kind);
        Assert.Equal(PathFailReason.NoPathInSearchBudget, last.Reason);
    }

    /// <summary>Starts a haul of the limestone block at (6, 5, 2) and steps until the colonist carries it.</summary>
    private static PawnJobDriver3D PickUpLimestone(VoxelWorld world, ref Vector3 pawnPos, PawnNeedTracker needs, in PawnHealthSet health)
    {
        world.SetVoxel(6, 5, 2, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D { Stockpile = new ConstructionMaterialStockpile { Position = new Vector3(2.5f, 5.0f, 10.5f) } };
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(6, 5, 2, MaterialId.RockLimestone)));
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _));
        for (ulong tick = 1; tick <= 600 && driver.CarriedMaterial == MaterialId.None; tick++)
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
        Assert.Equal(MaterialId.RockLimestone, driver.CarriedMaterial);
        return driver;
    }

    private static void CancelAndStep(PawnJobDriver3D driver, VoxelWorld world, Vector3 pawnPos, PawnNeedTracker needs, in PawnHealthSet health)
    {
        driver.CancelDesignationsInBox(6, 5, 2, 6, 5, 2);
        Vector3 velocity = Vector3.Zero;
        driver.StepJobMicroTick(1000, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
    }

    [Fact]
    public void PutDown_WhileTheColonistIsInTheAir_TheBlockGoesOnTheGround_NotInTheAir()
    {
        var world = CreateFlatFloorWorld();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        var driver = PickUpLimestone(world, ref pawnPos, needs, in health);

        pawnPos = new Vector3(4.5f, 8.0f, 6.5f); // falling: feet 3 cells above the floor top
        CancelAndStep(driver, world, pawnPos, needs, in health);

        Assert.Equal(MaterialId.None, driver.CarriedMaterial);
        Assert.Equal(1, CountVoxels(world, MaterialId.RockLimestone));
        Assert.Equal(5, driver.LastPutDownCell.Y); // on the floor (floor top y 4)
    }

    [Fact]
    public void PutDown_InAOneCellPocket_KeepsTheLoad_NeverFillsTheColonistCell()
    {
        var world = CreateFlatFloorWorld();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        var driver = PickUpLimestone(world, ref pawnPos, needs, in health);

        int fx = (int)MathF.Floor(pawnPos.X), fz = (int)MathF.Floor(pawnPos.Z);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                for (int y = 5; y <= 7; y++)
                    if (dx != 0 || dz != 0 || y == 7) world.SetVoxel(fx + dx, y, fz + dz, Voxel.CreateSolid(MaterialId.RockBasalt));
        CancelAndStep(driver, world, pawnPos, needs, in health);

        Assert.Equal(MaterialId.RockLimestone, driver.CarriedMaterial); // kept: tried again next tick
        Assert.Equal(0, CountVoxels(world, MaterialId.RockLimestone));
        Assert.True(world.GetVoxel(fx, 5, fz).IsAir && world.GetVoxel(fx, 6, fz).IsAir, "The colonist cell stays free.");
    }

    [Fact]
    public void PutDown_NextToWaterAndPlacedBlocks_OverwritesNothing()
    {
        var world = CreateFlatFloorWorld();
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Vector3 pawnPos = new(1.5f, 5.0f, 2.5f);
        var driver = PickUpLimestone(world, ref pawnPos, needs, in health);

        int fx = (int)MathF.Floor(pawnPos.X), fz = (int)MathF.Floor(pawnPos.Z);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (dx == 0 && dz == 0) continue;
                world.SetVoxel(fx + dx, 5, fz + dz, dx == 0 || dz == 0
                    ? Voxel.CreateFluid(MaterialId.LiquidWater)
                    : Voxel.CreateSolid(MaterialId.RockBasalt));
            }
        CancelAndStep(driver, world, pawnPos, needs, in health);

        Assert.Equal(MaterialId.RockLimestone, driver.CarriedMaterial);
        Assert.Equal(0, CountVoxels(world, MaterialId.RockLimestone));
        Assert.True(world.GetVoxel(fx + 1, 5, fz).IsFluid, "The water stays.");
    }
}
