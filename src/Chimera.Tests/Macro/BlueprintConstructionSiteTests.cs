using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

public class BlueprintConstructionSiteTests
{
    private const int FloorY = 10;

    private static VoxelWorld CreateFlatFloorWorld(int minX = -4, int maxX = 40, int minZ = -4, int maxZ = 40)
    {
        var world = new VoxelWorld();
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, FloorY, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }
        return world;
    }

    private static void BuildToCompletion(BlueprintConstructionSite site, VoxelWorld world)
    {
        int guard = site.TotalSteps + 1;
        while (!site.IsComplete && guard-- > 0)
        {
            site.ExecuteNextStep(world, out _);
        }
        Assert.True(site.IsComplete);
    }

    [Fact]
    public void BlueprintLayout_Resolve_EachCellOnce_LastEntryWins_AndBottomUpBuildOrder()
    {
        foreach (var blueprint in BlueprintCatalog.AllBlueprints)
        {
            for (int rotation = 0; rotation < 4; rotation++)
            {
                var layout = BlueprintLayout.Resolve(blueprint, rotation);

                // Expected final content: replay the blueprint entries in sequence, as StampToWorld does.
                var expected = new Dictionary<(int, int, int), MaterialId>();
                foreach (var bv in blueprint.Voxels)
                {
                    expected[blueprint.TransformVoxel(bv.RelX, bv.RelY, bv.RelZ, 0, 0, 0, rotation)] = bv.Material;
                }

                Assert.Equal(expected.Count, layout.Cells.Length);

                var seen = new HashSet<(int, int, int)>();
                int previousY = int.MinValue;
                byte previousAction = 0;
                foreach (var cell in layout.Cells)
                {
                    Assert.True(seen.Add((cell.RelX, cell.RelY, cell.RelZ)), $"{blueprint.Id}: cell appears two times");
                    Assert.Equal(expected[(cell.RelX, cell.RelY, cell.RelZ)], cell.Material);
                    Assert.Equal(BlueprintLayout.ClassifyAction(cell.Material), cell.Action);

                    Assert.True(cell.RelY >= previousY, $"{blueprint.Id}: build order must go from the bottom layer up");
                    if (cell.RelY == previousY)
                    {
                        Assert.True((byte)cell.Action >= previousAction, $"{blueprint.Id}: inside a layer the order is clear, solid, fluid");
                    }
                    previousY = cell.RelY;
                    previousAction = (byte)cell.Action;
                }

                Assert.True(layout.FoundationCells.Length > 0, $"{blueprint.Id}: must have foundation cells");
            }
        }
    }

    [Fact]
    public void ConstructionSite_OnFlatGround_BuildsEachCatalogBlueprintAsRealArchitecturalVoxels()
    {
        foreach (var blueprint in BlueprintCatalog.AllBlueprints)
        {
            var world = CreateFlatFloorWorld();
            var layout = BlueprintLayout.Resolve(blueprint, rotationSteps: 1);
            int ox = 5, oy = FloorY + 1, oz = 5;

            var report = BlueprintConstructionSite.EvaluatePlacement(world, layout, ox, oy, oz);
            Assert.True(report.IsValid, $"{blueprint.Id}: flat ground must be a valid site ({report.Verdict})");
            Assert.Equal(0, report.PlinthVoxels);

            var site = BlueprintConstructionSite.Create(world, layout, ox, oy, oz);
            Assert.Equal(layout.Cells.Length, site.TotalSteps);
            BuildToCompletion(site, world);
            Assert.Equal(1f, site.Progress01);

            int solids = 0;
            foreach (var cell in layout.Cells)
            {
                var voxel = world.GetVoxel(ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ);
                switch (cell.Action)
                {
                    case BlueprintBuildAction.ClearToAir:
                        Assert.True(voxel.IsAir, $"{blueprint.Id}: doorway cell must be air");
                        break;
                    case BlueprintBuildAction.PlaceFluid:
                        Assert.True(voxel.IsFluid, $"{blueprint.Id}: {cell.Material} must be a fluid voxel, not a solid block");
                        Assert.Equal(cell.Material, voxel.Material);
                        break;
                    default:
                        solids++;
                        Assert.True(voxel.IsSolid);
                        Assert.Equal(cell.Material, voxel.Material);
                        Assert.True(voxel.IsPlayerBuilt, $"{blueprint.Id}: a builder's {cell.Material} must carry the PlayerBuilt mark");
                        if (MaterialRegistry.IsWood(cell.Material) || cell.Material == MaterialId.RockGranite || cell.Material == MaterialId.RockLimestone)
                        {
                            Assert.True(voxel.IsArchitectural, $"{blueprint.Id}: masonry and timber must be architectural voxels");
                        }
                        break;
                }
            }

            Assert.True(solids > 0);
            Assert.True(site.VoxelsWritten >= solids, $"{blueprint.Id}: each solid cell must be written");
        }
    }

    [Fact]
    public void ConstructionSite_OnUnevenGround_AddsPlinthsSoThatNoFoundationCellFloats()
    {
        var bunker = BlueprintCatalog.Get("dwarven_bunker_shelter")!;
        var layout = BlueprintLayout.Resolve(bunker);
        var world = CreateFlatFloorWorld();

        // Dig a 2-voxel-deep trench below one side of the footprint. Solid ground stays below the trench.
        int ox = 8, oy = FloorY + 1, oz = 8;
        for (int x = ox; x < ox + 2; x++)
        {
            for (int z = oz; z < oz + layout.DimZ; z++)
            {
                world.SetVoxel(x, FloorY, z, Voxel.Air);
                world.SetVoxel(x, FloorY - 1, z, Voxel.Air);
                world.SetVoxel(x, FloorY - 2, z, Voxel.CreateSolid(MaterialId.RockGranite));
            }
        }

        var report = BlueprintConstructionSite.EvaluatePlacement(world, layout, ox, oy, oz);
        Assert.True(report.IsValid, report.Verdict.ToString());
        Assert.True(report.PlinthVoxels > 0);

        var site = BlueprintConstructionSite.Create(world, layout, ox, oy, oz);
        Assert.Equal(layout.Cells.Length + report.PlinthVoxels, site.TotalSteps);

        // Plinth steps are first and go from the ground up.
        int plinthSteps = 0;
        int previousPlinthY = int.MinValue;
        foreach (var step in site.Steps)
        {
            if (!step.IsFoundationPlinth) break;
            Assert.True(step.Y >= previousPlinthY);
            previousPlinthY = step.Y;
            plinthSteps++;
        }
        Assert.Equal(report.PlinthVoxels, plinthSteps);

        BuildToCompletion(site, world);

        foreach (var cell in layout.FoundationCells)
        {
            int x = ox + cell.RelX, z = oz + cell.RelZ;
            int groundY = x < ox + 2 ? FloorY - 2 : FloorY; // the trench columns have their ground 2 voxels lower
            for (int y = oy + cell.RelY; y >= groundY; y--)
            {
                Assert.True(world.GetVoxel(x, y, z).IsSolid, $"Column ({x},{z}) has a gap at y={y}: the foundation floats");
            }
        }
    }

    [Fact]
    public void EvaluatePlacement_RejectsSiteInTheAir_AndSiteInWater_WithoutWorldChange()
    {
        var bunker = BlueprintCatalog.Get("dwarven_bunker_shelter")!;
        var layout = BlueprintLayout.Resolve(bunker);
        var world = CreateFlatFloorWorld();

        // In the air: the ground is further below than the structure is high.
        int highY = FloorY + 2 + BlueprintConstructionSite.MaxPlinthDepth(layout);
        var floating = BlueprintConstructionSite.EvaluatePlacement(world, layout, 5, highY, 5);
        Assert.Equal(BlueprintPlacementVerdict.FoundationUnsupported, floating.Verdict);
        Assert.False(floating.IsValid);
        Assert.Equal(0, floating.SupportedFoundationCells);

        // In water: one foundation cell is in a fluid.
        world.SetVoxel(6, FloorY + 1, 6, Voxel.CreateFluid(MaterialId.LiquidWater));
        var submerged = BlueprintConstructionSite.EvaluatePlacement(world, layout, 5, FloorY + 1, 5);
        Assert.Equal(BlueprintPlacementVerdict.FoundationSubmerged, submerged.Verdict);
        Assert.Equal(1, submerged.SubmergedFoundationCells);

        // The check must not build anything.
        Assert.True(world.GetVoxel(5, FloorY + 1, 5).IsAir);
        Assert.True(world.GetVoxel(5, highY, 5).IsAir);
    }

    [Fact]
    public void ConstructionSite_ReplacesTerrainInsideTheStructure_AndReportsIt()
    {
        var bunker = BlueprintCatalog.Get("dwarven_bunker_shelter")!;
        var layout = BlueprintLayout.Resolve(bunker);
        var world = CreateFlatFloorWorld();
        int ox = 5, oy = FloorY + 1, oz = 5;

        // A soil mound where the wall and the doorway will be.
        MaterialId wallMaterial = MaterialId.None;
        int wallX = 0, wallY = 0, wallZ = 0, airX = 0, airY = 0, airZ = 0;
        bool haveWall = false, haveAir = false;
        foreach (var cell in layout.Cells)
        {
            if (!haveWall && cell.Action == BlueprintBuildAction.PlaceSolid && cell.RelY > 0)
            {
                (wallX, wallY, wallZ, wallMaterial, haveWall) = (ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ, cell.Material, true);
            }
            if (!haveAir && cell.Action == BlueprintBuildAction.ClearToAir)
            {
                (airX, airY, airZ, haveAir) = (ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ, true);
            }
        }
        Assert.True(haveWall && haveAir, "The bunker must have a wall cell and a doorway cell");
        world.SetVoxel(wallX, wallY, wallZ, Voxel.CreateSolid(MaterialId.SoilLoam));
        world.SetVoxel(airX, airY, airZ, Voxel.CreateSolid(MaterialId.SoilLoam));

        var report = BlueprintConstructionSite.EvaluatePlacement(world, layout, ox, oy, oz);
        Assert.True(report.IsValid);
        Assert.Equal(2, report.TerrainVoxelsReplaced);

        var site = BlueprintConstructionSite.Create(world, layout, ox, oy, oz);
        BuildToCompletion(site, world);

        Assert.Equal(wallMaterial, world.GetVoxel(wallX, wallY, wallZ).Material);
        Assert.True(world.GetVoxel(airX, airY, airZ).IsAir);
    }

    [Fact]
    public void ConstructionSite_SameInputs_GiveIdenticalStepSequence()
    {
        var hall = BlueprintCatalog.Get("dwarven_vaulted_dining_hall")!;
        var worldA = CreateFlatFloorWorld();
        var worldB = CreateFlatFloorWorld();
        var siteA = BlueprintConstructionSite.Create(worldA, BlueprintLayout.Resolve(hall, 3), 4, FloorY + 1, 6);
        var siteB = BlueprintConstructionSite.Create(worldB, BlueprintLayout.Resolve(hall, 3), 4, FloorY + 1, 6);

        Assert.Equal(siteA.TotalSteps, siteB.TotalSteps);
        for (int i = 0; i < siteA.TotalSteps; i++)
        {
            var a = siteA.Steps[i];
            var b = siteB.Steps[i];
            Assert.Equal((a.X, a.Y, a.Z, a.Material, a.Action, a.IsFoundationPlinth), (b.X, b.Y, b.Z, b.Material, b.Action, b.IsFoundationPlinth));
        }
    }

    [Fact]
    public void ConstructionLedger_StepAssembly_BuildsSitesOverTicks_ReportsModifiedVoxels_AndRetiresCompletedSites()
    {
        var world = CreateFlatFloorWorld();
        var bunker = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_bunker_shelter")!);
        var ledger = new ColonyConstructionLedger();
        var siteA = BlueprintConstructionSite.Create(world, bunker, 2, FloorY + 1, 2);
        var siteB = BlueprintConstructionSite.Create(world, bunker, 20, FloorY + 1, 20);
        Assert.True(ledger.TryAddSite(siteA));
        Assert.True(ledger.TryAddSite(siteB));
        Assert.Equal(2, ledger.ActiveSiteCount);

        Span<BlueprintBuildStep> modified = stackalloc BlueprintBuildStep[8];

        // One tick with one step per site: the first step of each site is a foundation voxel.
        int changed = ledger.StepAssembly(world, stepsPerSite: 1, modified);
        Assert.Equal(2, changed);
        Assert.Equal(siteA.Steps[0].Y, modified[0].Y);
        Assert.True(world.GetVoxel(modified[0].X, modified[0].Y, modified[0].Z).IsSolid);
        Assert.False(siteA.IsComplete);

        int ticks = 1;
        while (ledger.ActiveSiteCount > 0 && ticks < 10_000)
        {
            ledger.StepAssembly(world, stepsPerSite: 1, modified);
            ticks++;
        }

        Assert.Equal(0, ledger.ActiveSiteCount);
        Assert.Equal(2, ledger.CompletedSiteCount);
        Assert.NotNull(ledger.LastCompletedSite);
        Assert.Equal(siteA.TotalSteps, ticks);
        Assert.True(siteA.IsComplete && siteB.IsComplete);
    }

    [Fact]
    public void ConstructionLedger_RejectsSitesAboveCapacity()
    {
        var world = CreateFlatFloorWorld();
        var bunker = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_bunker_shelter")!);
        var ledger = new ColonyConstructionLedger();
        for (int i = 0; i < ColonyConstructionLedger.MaxActiveSites; i++)
        {
            Assert.True(ledger.TryAddSite(BlueprintConstructionSite.Create(world, bunker, 0, FloorY + 1, 0)));
        }
        Assert.False(ledger.TryAddSite(BlueprintConstructionSite.Create(world, bunker, 0, FloorY + 1, 0)));
    }

    [Fact]
    public void ConstructionLedger_StepAssembly_AndEvaluatePlacement_MakeZeroHeapAllocations()
    {
        var world = CreateFlatFloorWorld();
        var hallLayout = BlueprintLayout.Resolve(BlueprintCatalog.Get("dwarven_vaulted_dining_hall")!);
        var ledger = new ColonyConstructionLedger();
        ledger.TryAddSite(BlueprintConstructionSite.Create(world, hallLayout, 3, FloorY + 1, 3));
        var modified = new BlueprintBuildStep[4];

        // Warm-up: JIT and the voxel chunks that the structure touches.
        for (int i = 0; i < 40; i++)
        {
            ledger.StepAssembly(world, 1, modified);
            BlueprintConstructionSite.EvaluatePlacement(world, hallLayout, 3, FloorY + 1, 3);
        }

        // Pre-touch each chunk of the build volume so that chunk creation is not counted as a tick allocation.
        var site = ledger.GetActiveSite(0)!;
        foreach (var step in site.Steps)
        {
            world.GetVoxel(step.X, step.Y, step.Z);
        }
        for (int y = FloorY + 1; y <= FloorY + 1 + hallLayout.DimY; y += 4)
        {
            world.SetVoxel(30, y, 30, Voxel.CreateSolid(MaterialId.RockGranite));
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 60; i++)
        {
            ledger.StepAssembly(world, 1, modified);
            BlueprintConstructionSite.EvaluatePlacement(world, hallLayout, 3, FloorY + 1, 3);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.False(site.IsComplete, "The measured window must be inside the build, not after it");
    }

    [Fact]
    public void StampToWorld_UsesTheSameVoxelRuleAsTheConstructionSite()
    {
        var forge = BlueprintCatalog.Get("geothermal_caldera_forge")!;
        var stamped = CreateFlatFloorWorld();
        var built = CreateFlatFloorWorld();
        int ox = 6, oy = FloorY + 1, oz = 6;

        forge.StampToWorld(stamped, ox, oy, oz, rotationSteps: 2);
        var layout = BlueprintLayout.Resolve(forge, 2);
        BuildToCompletion(BlueprintConstructionSite.Create(built, layout, ox, oy, oz), built);

        bool sawMagma = false;
        foreach (var cell in layout.Cells)
        {
            var a = stamped.GetVoxel(ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ);
            var b = built.GetVoxel(ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ);
            Assert.Equal(a.Material, b.Material);
            // The same rule, but a builder's solid carries the PlayerBuilt mark and a stamp does not.
            Assert.Equal(a.Flags, b.Flags & ~VoxelFlags.PlayerBuilt);
            Assert.False(a.IsPlayerBuilt, "A structure stamp must not mark its voxels as player-built");
            Assert.Equal(b.IsSolid, b.IsPlayerBuilt);
            if (b.Material == MaterialId.LiquidMagma)
            {
                sawMagma = true;
                Assert.True(b.IsFluid && b.IsEmissive, "Forge magma must be a glowing fluid voxel");
            }
        }
        Assert.True(sawMagma, "The caldera forge blueprint must contain magma");
    }
}
