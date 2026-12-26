using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Macro;

/// <summary>
/// Independent Phase 2 acceptance tests for unified Commander [V] directives,
/// multi-settlement domain routing, structural cantilever validation/bracing,
/// and Elven canopy / Sky Island blueprints and follower execution.
/// </summary>
public sealed class UnifiedCommanderAndElvenCanopyTests
{
    private const int GroundTopY = 1;
    private static readonly Vector3 CrewTunic = new(0.75f, 0.45f, 0.2f);
    private static readonly Vector3 StockpilePos = new(6.5f, GroundTopY + 1, 6.5f);

    private static VoxelWorld CreateGroundedFloorWorld(int minX = -4, int maxX = 48, int minZ = -4, int maxZ = 48)
    {
        var world = new VoxelWorld();
        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int y = 0; y <= GroundTopY; y++)
                {
                    world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.RockGranite));
                }
            }
        }
        return world;
    }

    // -------------------------------------------------------------------------
    // 1. BlueprintCatalog: Elven Canopy & Sky Island blueprints
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(BlueprintCatalog.ElvenTalanPlatformId, "ElvenTalanPlatform")]
    [InlineData(BlueprintCatalog.ElvenCanopySpiralStairId, "ElvenCanopySpiralStair")]
    [InlineData(BlueprintCatalog.ElvenSkyBridgeId, "ElvenSkyBridge")]
    [InlineData(BlueprintCatalog.SkyIslandTetherDockId, "SkyIslandTetherDock")]
    public void BlueprintCatalog_ElvenAndSkyIslandBlueprints_ResolveWithRealNonZeroMaterialVoxels(string canonicalId, string aliasId)
    {
        StructureBlueprint? bp = BlueprintCatalog.Get(canonicalId);
        StructureBlueprint? byAlias = BlueprintCatalog.Get(aliasId);

        Assert.NotNull(bp);
        Assert.Same(bp, byAlias);
        Assert.Contains(BlueprintCatalog.AllBlueprints, item => ReferenceEquals(item, bp));
        Assert.True(bp!.Voxels.Count > 0, $"{canonicalId} must contain voxels.");

        int solidEntryCount = 0;
        foreach (var bv in bp.Voxels)
        {
            Assert.True(Enum.IsDefined(bv.Material), $"{canonicalId}: undefined MaterialId {(ushort)bv.Material}");
            if (bv.Material != MaterialId.None)
            {
                Assert.NotEqual(0, (int)bv.Material);
                solidEntryCount++;
            }
        }
        Assert.True(solidEntryCount > 0, $"{canonicalId} must contain non-air real material voxels.");

        BlueprintLayout layout = BlueprintLayout.Resolve(bp);
        Assert.True(layout.FoundationCells.Length > 0, $"{canonicalId} must have foundation cells.");

        var world = CreateGroundedFloorWorld();
        int ox = 6, oy = GroundTopY + 1, oz = 6;
        BlueprintPlacementReport placement = BlueprintConstructionSite.EvaluatePlacement(world, layout, ox, oy, oz);
        Assert.True(placement.IsValid, $"{canonicalId} failed flat-ground placement: {placement.Verdict}");

        var site = BlueprintConstructionSite.Create(world, layout, ox, oy, oz);
        int guard = site.TotalSteps + 1;
        while (!site.IsComplete && guard-- > 0)
        {
            site.ExecuteNextStep(world, out _);
        }
        Assert.True(site.IsComplete);

        int placedSolids = 0;
        foreach (var cell in layout.Cells)
        {
            if (cell.Action != BlueprintBuildAction.PlaceSolid) continue;
            Voxel v = world.GetVoxel(ox + cell.RelX, oy + cell.RelY, oz + cell.RelZ);
            Assert.True(v.IsSolid, $"{canonicalId}: solid cell at ({cell.RelX},{cell.RelY},{cell.RelZ}) must be solid.");
            Assert.Equal(cell.Material, v.Material);
            Assert.NotEqual(MaterialId.None, v.Material);
            placedSolids++;
        }
        Assert.True(placedSolids > 0);
    }

    // -------------------------------------------------------------------------
    // 2. ColonyDesignationRegistry: Multi-settlement domain routing & claiming
    // -------------------------------------------------------------------------

    [Fact]
    public void ColonyDesignationRegistry_RegistersDomains_AutoRoutesOrders_AndClaimsByDomain()
    {
        var registry = new ColonyDesignationRegistry();

        ushort dwarfId = registry.RegisterSettlementRegion(SettlementDomain.DwarvenFortress, 0, 0, 0, 40, 30, 40);
        ushort elfId = registry.RegisterSettlementRegion(SettlementDomain.ElvenCanopy, 100, 60, 100, 150, 120, 150);
        ushort skyId = registry.RegisterSettlementRegion(SettlementDomain.SkyIsland, 220, 130, 220, 270, 180, 270);

        Assert.True(dwarfId > 0);
        Assert.True(elfId > 0);
        Assert.True(skyId > 0);
        Assert.Equal(3, registry.ActiveSettlementCount);

        Assert.Equal(SettlementDomain.ElvenCanopy, registry.ResolveDomainAt(110, 80, 110, out ushort resolvedElf));
        Assert.Equal(elfId, resolvedElf);
        Assert.Equal(SettlementDomain.SkyIsland, registry.ResolveDomainAt(240, 150, 240, out ushort resolvedSky));
        Assert.Equal(skyId, resolvedSky);
        // Unregistered world coordinate defaults to DwarvenFortress.
        Assert.Equal(SettlementDomain.DwarvenFortress, registry.ResolveDomainAt(-25, 12, -25, out ushort resolvedDefault));
        Assert.Equal((ushort)0, resolvedDefault);

        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.Dig, 10, 5, 10));
        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.SongShape, 108, 75, 108));
        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.Tend, 125, 85, 125));
        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.Build, 235, 145, 235));

        Assert.Equal(1, registry.CountByDomain(SettlementDomain.DwarvenFortress));
        Assert.Equal(2, registry.CountByDomain(SettlementDomain.ElvenCanopy));
        Assert.Equal(1, registry.CountByDomain(SettlementDomain.SkyIsland));
        Assert.Equal(1, registry.CountByDomainAndKind(SettlementDomain.ElvenCanopy, UnifiedCommanderOrderKind.SongShape));
        Assert.Equal(1, registry.CountByDomainAndKind(SettlementDomain.ElvenCanopy, UnifiedCommanderOrderKind.Tend));

        // Claim nearest ElvenCanopy order from near (108, 75, 108): must return SongShape at (108, 75, 108) first.
        Vector3 elfPos = new(109f, 75f, 108f);
        Assert.True(registry.TryClaimNearestOrderForDomain(
            elfPos, pawnId: 1, maxRange: 64f,
            SettlementDomain.ElvenCanopy, PawnJobKind.Idle,
            out ArchitectDesignationOrder firstElfOrder,
            out UnifiedCommanderOrderKind firstElfKind));
        Assert.Equal(108, firstElfOrder.TargetX);
        Assert.Equal(UnifiedCommanderOrderKind.SongShape, firstElfKind);

        // Second claim in ElvenCanopy gets the Tend order at (125, 85, 125).
        Assert.True(registry.TryClaimNearestOrderForDomain(
            elfPos, pawnId: 2, maxRange: 64f,
            SettlementDomain.ElvenCanopy, PawnJobKind.Idle,
            out ArchitectDesignationOrder secondElfOrder,
            out UnifiedCommanderOrderKind secondElfKind));
        Assert.Equal(125, secondElfOrder.TargetX);
        Assert.Equal(UnifiedCommanderOrderKind.Tend, secondElfKind);

        // No more unassigned ElvenCanopy orders remain, even though Dwarf and Sky orders exist.
        Assert.False(registry.TryClaimNearestOrderForDomain(
            elfPos, pawnId: 3, maxRange: 500f,
            SettlementDomain.ElvenCanopy, PawnJobKind.Idle,
            out _, out _));

        // Completing one ElvenCanopy order decrements active CountByDomain.
        Assert.True(registry.TrySetOrderState(in firstElfOrder, DesignationState.Completed, pawnId: 1, tick: 42));
        Assert.Equal(1, registry.CountByDomain(SettlementDomain.ElvenCanopy));
        Assert.Equal(1, registry.CountByDomain(SettlementDomain.SkyIsland));
        Assert.Equal(1, registry.CountByDomain(SettlementDomain.DwarvenFortress));

        // Claim DwarvenFortress order with kindFilter enforcement (ConstructStructure filter must not claim Dig/MineVoxel order).
        Vector3 dwarfPos = new(10f, 5f, 10f);
        Assert.False(registry.TryClaimNearestOrderForDomain(
            dwarfPos, pawnId: 4, maxRange: 64f,
            SettlementDomain.DwarvenFortress, PawnJobKind.ConstructStructure,
            out _, out _));
        Assert.True(registry.TryClaimNearestOrderForDomain(
            dwarfPos, pawnId: 4, maxRange: 64f,
            SettlementDomain.DwarvenFortress, PawnJobKind.MineVoxel,
            out ArchitectDesignationOrder dwarfOrder,
            out UnifiedCommanderOrderKind dwarfKind));
        Assert.Equal(UnifiedCommanderOrderKind.Dig, dwarfKind);
        Assert.Equal(10, dwarfOrder.TargetX);
        Assert.True(registry.TrySetOrderState(in dwarfOrder, DesignationState.Completed, pawnId: 4, tick: 43));
        Assert.Equal(0, registry.CountByDomain(SettlementDomain.DwarvenFortress));

        // Claim SkyIsland order: out-of-range fails, in-range succeeds.
        Assert.False(registry.TryClaimNearestOrderForDomain(
            new Vector3(0f, 0f, 0f), pawnId: 5, maxRange: 50f,
            SettlementDomain.SkyIsland, PawnJobKind.ConstructStructure,
            out _, out _));
        Assert.True(registry.TryClaimNearestOrderForDomain(
            new Vector3(234f, 145f, 235f), pawnId: 5, maxRange: 32f,
            SettlementDomain.SkyIsland, PawnJobKind.ConstructStructure,
            out ArchitectDesignationOrder skyOrder,
            out UnifiedCommanderOrderKind skyKind));
        Assert.Equal(UnifiedCommanderOrderKind.Build, skyKind);
        Assert.Equal(235, skyOrder.TargetX);
        Assert.True(registry.TrySetOrderState(in skyOrder, DesignationState.Completed, pawnId: 5, tick: 44));
        Assert.Equal(0, registry.CountByDomain(SettlementDomain.SkyIsland));
    }

    // -------------------------------------------------------------------------
    // 3. BlueprintBuilderCrew: Cantilever validation, bracing & directives
    // -------------------------------------------------------------------------

    private static StructureBlueprint CreateCantileverOverhangBlueprint(MaterialId overhangMaterial, int overhangLength)
    {
        var voxels = new List<BlueprintVoxel>
        {
            new(0, 0, 0, MaterialId.RockGranite),
            new(0, 1, 0, MaterialId.RockGranite)
        };
        for (int dx = 1; dx <= overhangLength; dx++)
        {
            voxels.Add(new BlueprintVoxel(dx, 1, 0, overhangMaterial));
        }

        return new StructureBlueprint(
            id: "test_cantilever_overhang",
            displayName: "Test Cantilever Overhang",
            category: "Test",
            sizeX: overhangLength + 1,
            sizeY: 2,
            sizeZ: 1,
            description: "Grounded pillar with horizontal cantilever beam exceeding unsupported span.",
            provenanceLore: "Acceptance test fixture.",
            voxels: voxels);
    }

    [Fact]
    public void BlueprintBuilderCrew_DfStructuralIntegrityScanner_FlagsAndBracesUnsupportedCantilevers()
    {
        // SoilSilt has a short cantilever limit (~1.17 m), so a 2-voxel overhang exceeds max span.
        float siltMaxSpan = DfStructuralIntegrityScanner.CalculateMaxUnsupportedSpan(MaterialId.SoilSilt);
        Assert.InRange(siltMaxSpan, 0.5f, 2.0f);

        StructureBlueprint bp = CreateCantileverOverhangBlueprint(MaterialId.SoilSilt, overhangLength: 2);
        BlueprintLayout layout = BlueprintLayout.Resolve(bp);
        VoxelWorld world = CreateGroundedFloorWorld();

        int ox = 14, oy = GroundTopY + 1, oz = 14;
        BlueprintPlacementReport validation = BlueprintBuilderCrew.ValidateSiteStructuralIntegrity(
            world, layout, ox, oy, oz, out int unsupportedCount);
        Assert.True(validation.IsValid);
        Assert.True(unsupportedCount >= 1, $"Expected >=1 unsupported cantilever cell beyond {siltMaxSpan:F2}m span, got {unsupportedCount}.");

        var site = BlueprintConstructionSite.Create(world, layout, ox, oy, oz);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));

        var stockpile = new ConstructionMaterialStockpile { Position = StockpilePos };
        stockpile.DepositBillOfMaterials(layout);
        // Extra oak timber for automated structural bracing columns down to grounded floor.
        stockpile.Deposit(MaterialId.WoodOak, 32);

        var crew = new BlueprintBuilderCrew(builderCount: 1, firstEntityId: 901, carryCapacityKg: 80f, CrewTunic)
        {
            EnforceStructuralIntegrity = true,
            AutoBraceCantilevers = true
        };
        crew.Muster(world, StockpilePos);

        Span<BlueprintBuildStep> modified = stackalloc BlueprintBuildStep[32];
        int maxTicks = 25_000;
        ulong tick = 0;
        while (!site.IsComplete && maxTicks-- > 0)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
        }

        Assert.True(site.IsComplete, $"Cantilever site did not finish: {site.CompletedSteps}/{site.TotalSteps}");
        Assert.True(crew.FlaggedCantileverCount > 0, "Expected DfStructuralIntegrityScanner to flag unsupported cantilever steps.");
        Assert.True(crew.BracesPlaced > 0, "Expected AutoBraceCantilevers to place grounding brace voxels.");

        Span<StructuralValidationFlag> flags = stackalloc StructuralValidationFlag[16];
        int drained = crew.DrainStructuralFlags(flags);
        Assert.Equal(crew.FlaggedCantileverCount, drained);
        Assert.True(flags[0].Braced);
        Assert.True(flags[0].DistanceToPillar > flags[0].MaxAllowedSpan);

        // Verify the braced cantilever column is grounded down to bedrock via DfStructuralIntegrityScanner.
        Assert.True(DfStructuralIntegrityScanner.IsColumnGrounded(world, ox + 2, oy + 1, oz));
    }

    [Fact]
    public void BlueprintBuilderCrew_IssueCrewAndUnifiedDirectives_ControlHoldMineHaulAndBuild()
    {
        VoxelWorld world = CreateGroundedFloorWorld();
        var registry = new ColonyDesignationRegistry();

        // Place a mineable granite block near the stockpile and designate it for Dig.
        int mineX = 11, mineY = GroundTopY + 1, mineZ = 6;
        world.SetVoxel(mineX, mineY, mineZ, Voxel.CreateSolid(MaterialId.RockGranite));
        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.Dig, mineX, mineY, mineZ));

        // Designate a Haul order within reach of the stockpile.
        int haulX = 10, haulY = GroundTopY + 1, haulZ = 8;
        Assert.True(registry.AddUnifiedDesignationAutoDomain(UnifiedCommanderOrderKind.Haul, haulX, haulY, haulZ));

        // Also register a small construction site to verify Hold blocks work and Build builds it.
        StructureBlueprint bp = BlueprintCatalog.Get("dwarven_bunker_shelter")!;
        BlueprintLayout layout = BlueprintLayout.Resolve(bp);
        var site = BlueprintConstructionSite.Create(world, layout, 20, GroundTopY + 1, 20);
        var ledger = new ColonyConstructionLedger();
        Assert.True(ledger.TryAddSite(site));

        var stockpile = new ConstructionMaterialStockpile { Position = StockpilePos };
        stockpile.DepositBillOfMaterials(layout);

        var crew = new BlueprintBuilderCrew(builderCount: 2, firstEntityId: 950, carryCapacityKg: 80f, CrewTunic)
        {
            DesignationRegistry = registry
        };
        crew.Muster(world, StockpilePos);

        Span<BlueprintBuildStep> modified = stackalloc BlueprintBuildStep[16];
        ulong tick = 0;

        // 1. Hold directive: builders must remain idle and perform zero work.
        crew.IssueCrewDirective(DwarvenCrewDirective.Hold, tick, durationTicks: 5000);
        Assert.Equal(DwarvenCrewDirective.Hold, crew.ActiveCrewDirective);
        Assert.Equal(DwarvenCrewDirective.Hold, crew.GetBuilderDirective(0));
        for (int i = 0; i < 300; i++)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
        }
        Assert.Equal(0, crew.UnitsPlaced);
        Assert.Equal(0, crew.DesignationOrdersCompleted);
        Assert.True(world.GetVoxel(mineX, mineY, mineZ).IsSolid);

        // 2. Mine directive via IssueUnifiedDirective(Dig): builder mines the designated granite voxel.
        int instructed = crew.IssueUnifiedDirective(UnifiedCommanderOrderKind.Dig, tick, durationTicks: 10_000);
        Assert.Equal(2, instructed);
        Assert.Equal(DwarvenCrewDirective.Mine, crew.ActiveCrewDirective);
        for (int i = 0; i < 4_000 && !world.GetVoxel(mineX, mineY, mineZ).IsAir; i++)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
        }
        Assert.True(world.GetVoxel(mineX, mineY, mineZ).IsAir, "Mine directive should excavate the designated voxel.");
        Assert.True(crew.DesignationOrdersCompleted >= 1);

        // 3. Haul directive via IssueUnifiedDirective(Haul): maps to DwarvenCrewDirective.Haul and completes Haul order.
        crew.IssueUnifiedDirective(UnifiedCommanderOrderKind.Haul, tick, durationTicks: 10_000);
        Assert.Equal(DwarvenCrewDirective.Haul, crew.ActiveCrewDirective);
        int completedBeforeHaul = crew.DesignationOrdersCompleted;
        for (int i = 0; i < 4_000 && crew.DesignationOrdersCompleted == completedBeforeHaul; i++)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
        }
        Assert.True(crew.DesignationOrdersCompleted > completedBeforeHaul, "Haul directive should complete the Haul designation.");

        // 4. Build directive via IssueUnifiedDirective(Build): maps to DwarvenCrewDirective.Build and places site voxels.
        crew.IssueUnifiedDirective(UnifiedCommanderOrderKind.Build, tick, durationTicks: 20_000);
        Assert.Equal(DwarvenCrewDirective.Build, crew.ActiveCrewDirective);
        for (int i = 0; i < 6_000 && crew.UnitsPlaced == 0; i++)
        {
            crew.StepMicroTick(++tick, world, ledger, stockpile, modified);
        }
        Assert.True(crew.UnitsPlaced > 0, "Build directive should drive construction site voxel placement.");

        // 5. Direct IssueCrewDirective (Mine, Haul, Build, Hold) + per-builder IssueBuilderDirective + duration expiry back to None.
        var idleCrew = new BlueprintBuilderCrew(builderCount: 2, firstEntityId: 960, carryCapacityKg: 80f, CrewTunic);
        idleCrew.Muster(world, StockpilePos);
        ulong expiryTick = 100;
        idleCrew.IssueCrewDirective(DwarvenCrewDirective.Mine, expiryTick, durationTicks: 5);
        Assert.Equal(DwarvenCrewDirective.Mine, idleCrew.ActiveCrewDirective);
        idleCrew.IssueCrewDirective(DwarvenCrewDirective.Haul, expiryTick, durationTicks: 5);
        Assert.Equal(DwarvenCrewDirective.Haul, idleCrew.ActiveCrewDirective);
        idleCrew.IssueCrewDirective(DwarvenCrewDirective.Build, expiryTick, durationTicks: 5);
        Assert.Equal(DwarvenCrewDirective.Build, idleCrew.ActiveCrewDirective);
        Assert.True(idleCrew.IssueBuilderDirective(0, DwarvenCrewDirective.Hold, expiryTick, durationTicks: 4));
        Assert.Equal(DwarvenCrewDirective.Hold, idleCrew.GetBuilderDirective(0));

        var emptyLedger = new ColonyConstructionLedger();
        for (int i = 0; i < BlueprintBuilderCrew.WorkCycleTicks + 6; i++)
        {
            idleCrew.StepMicroTick(++expiryTick, world, emptyLedger, stockpile, modified);
        }
        Assert.Equal(DwarvenCrewDirective.None, idleCrew.ActiveCrewDirective);
        Assert.Equal(DwarvenCrewDirective.None, idleCrew.GetBuilderDirective(0));
    }

    // -------------------------------------------------------------------------
    // 4. ElvenSettlementEngine: Unified Commander directives & follower execution
    // -------------------------------------------------------------------------

    [Fact]
    public void ElvenSettlementEngine_IssueCommanderAndUnifiedDirectives_ExecuteSongShapeForageAndTend()
    {
        var bank = new ContinuousParameterBank();
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove, preallocateChunks: true);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        var engine = new ElvenSettlementEngine(settlement, bank)
        {
            Daylight01 = 0.65f
        };

        ulong tick = 0;
        // Wake settlement and materialize elves on the heart talan.
        engine.StepMicroTick(++tick, world);
        Assert.True(engine.IsAwake);
        Assert.True(engine.Population >= 3);

        // 1. SongShape directive (via both IssueCommanderDirective and IssueUnifiedOrder): followers engage in SongShape and advance canopy growth.
        engine.IssueCommanderDirective(ElvenCommanderDirective.SongShape, tick, durationTicks: 100);
        Assert.Equal(ElvenCommanderDirective.SongShape, engine.ActiveColonyDirective);
        int instructedSong = engine.IssueUnifiedOrder(UnifiedCommanderOrderKind.SongShape, tick, durationTicks: 1200);
        Assert.Equal(engine.Population, instructedSong);
        Assert.Equal(ElvenCommanderDirective.SongShape, engine.ActiveColonyDirective);
        Assert.Equal(ElvenCommanderDirective.SongShape, engine.GetElfDirective(0));

        int voxelsBeforeSong = settlement.VoxelsGrown;
        bool sawSongShaping = false;
        for (int i = 0; i < 900; i++)
        {
            engine.StepMicroTick(++tick, world);
            if (engine.GetTelemetry().SongShaping > 0) sawSongShaping = true;
        }
        Assert.True(sawSongShaping, "Elves should switch to SongShape activity under SongShape directive.");
        Assert.True(settlement.VoxelsGrown > voxelsBeforeSong, "SongShape directive should advance canopy growth.");

        // 2. Forage directive (via both IssueCommanderDirective and IssueUnifiedOrder(Harvest)): followers transition to Forage.
        engine.IssueCommanderDirective(ElvenCommanderDirective.Forage, tick, durationTicks: 100);
        Assert.Equal(ElvenCommanderDirective.Forage, engine.ActiveColonyDirective);
        engine.IssueUnifiedOrder(UnifiedCommanderOrderKind.Harvest, tick, durationTicks: 600);
        Assert.Equal(ElvenCommanderDirective.Forage, engine.ActiveColonyDirective);
        bool sawForaging = false;
        for (int i = 0; i < 400; i++)
        {
            engine.StepMicroTick(++tick, world);
            if (engine.GetTelemetry().Foraging > 0)
            {
                sawForaging = true;
                break;
            }
        }
        Assert.True(sawForaging, "Harvest/Forage unified directive should drive elves to Forage.");

        // 3. Tend directive (via IssueUnifiedOrder(Tend) and IssueCommanderDirective(Tend)): wound the heart tree trunk, wait for warden detection, and heal via Tend.
        GiantRedwoodSite heart = settlement.GetTree(settlement.HeartTreeIndex);
        int gouged = 0;
        for (int dy = 24; dy <= 27; dy++)
        {
            for (int dx = 2; dx <= 4; dx++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    int gx = heart.OriginX + dx;
                    int gy = heart.SurfaceY + dy;
                    int gz = heart.OriginZ + dz;
                    if (world.GetVoxel(gx, gy, gz).Material == MaterialId.WoodRedwood)
                    {
                        world.SetVoxel(gx, gy, gz, Voxel.Air);
                        gouged++;
                    }
                }
            }
        }
        Assert.True(gouged >= 4, "Must gouge real redwood trunk voxels before testing Tend.");

        engine.IssueUnifiedOrder(UnifiedCommanderOrderKind.Tend, tick, durationTicks: 3000);
        Assert.Equal(ElvenCommanderDirective.Tend, engine.ActiveColonyDirective);
        engine.IssueCommanderDirective(ElvenCommanderDirective.Tend, tick, durationTicks: 3000);
        Assert.Equal(ElvenCommanderDirective.Tend, engine.ActiveColonyDirective);
        int missingPeak = 0;
        bool sawTending = false;
        for (int i = 0; i < 1500; i++)
        {
            engine.StepMicroTick(++tick, world);
            var tel = engine.GetTelemetry();
            if (tel.KnownMissingVoxels > missingPeak) missingPeak = tel.KnownMissingVoxels;
            if (tel.Tending > 0) sawTending = true;
        }
        Assert.True(missingPeak > 0, "Grove warden should detect gouged trunk voxels.");
        Assert.True(sawTending, "Tend directive should assign elves to Tend the wounded tree.");

        engine.ClearCommanderDirectives();
        Assert.Equal(ElvenCommanderDirective.None, engine.ActiveColonyDirective);
    }

    [Fact]
    public void ElvenSettlementEngine_BuildCanopyDirective_ClaimsAndExecutesElvenCanopyRegistryOrder()
    {
        var bank = new ContinuousParameterBank();
        GiantRedwoodSite[] grove = ElvenTestGrove.FindTestSeedGrove();
        VoxelWorld world = ElvenTestGrove.BuildWorld(grove, preallocateChunks: true);
        var settlement = new ElvenCanopySettlement(ElvenTestGrove.TestSeed, grove, bank);
        var engine = new ElvenSettlementEngine(settlement, bank)
        {
            Daylight01 = 0.65f
        };

        ulong tick = 0;
        engine.StepMicroTick(++tick, world);
        Assert.True(engine.IsAwake);

        GiantRedwoodSite heart = settlement.GetTree(settlement.HeartTreeIndex);
        int floorY = settlement.GetTalanFloorY(settlement.HeartTreeIndex, 0);
        int targetX = heart.OriginX + 5;
        int targetY = floorY + 2;
        int targetZ = heart.OriginZ + 5;
        while (!world.GetVoxel(targetX, targetY, targetZ).IsAir && targetY < floorY + 12)
        {
            targetY++;
        }
        Assert.True(world.GetVoxel(targetX, targetY, targetZ).IsAir);

        var registry = new ColonyDesignationRegistry();
        registry.RegisterSettlementRegion(
            SettlementDomain.ElvenCanopy,
            heart.OriginX - 32, floorY - 20, heart.OriginZ - 32,
            heart.OriginX + 32, floorY + 40, heart.OriginZ + 32);
        Assert.True(registry.AddUnifiedDesignationAutoDomain(
            UnifiedCommanderOrderKind.Build,
            targetX, targetY, targetZ,
            MaterialId.WoodRedwood));
        Assert.Equal(1, registry.CountByDomain(SettlementDomain.ElvenCanopy));

        engine.DesignationRegistry = registry;
        int instructed = engine.IssueUnifiedOrder(
            UnifiedCommanderOrderKind.Build,
            tick,
            new Vector3(targetX + 0.5f, targetY, targetZ + 0.5f),
            durationTicks: 3000);
        Assert.True(instructed >= 1);
        Assert.Equal(ElvenCommanderDirective.BuildCanopy, engine.ActiveColonyDirective);

        // Verify per-elf directive override works cleanly as well.
        Assert.True(engine.IssueElfDirective(engine.GetElfId(0), ElvenCommanderDirective.BuildCanopy, tick, durationTicks: 3000));

        for (int i = 0; i < 3000 && engine.CommanderOrdersCompleted == 0; i++)
        {
            engine.StepMicroTick(++tick, world);
        }

        Assert.True(engine.CommanderOrdersCompleted >= 1, "Elven followers should execute claimed ElvenCanopy Build orders.");
        Assert.Equal(MaterialId.WoodRedwood, world.GetVoxel(targetX, targetY, targetZ).Material);
        Assert.Equal(0, registry.CountByDomain(SettlementDomain.ElvenCanopy));
    }
}
