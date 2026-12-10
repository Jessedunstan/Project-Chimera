using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// The haul of the failed game proof, on generated TEST SEED terrain: pick-up near (487, 59, -356) at the shelter,
/// stockpile about 20 blocks east and 3 blocks lower (same stockpile rule as MainWorld.ResolveColonyStockpileCell).
/// The game structures (shelter, forge) are not in this terrain: only the generated ground.
/// </summary>
public class HaulOnTestSeedTerrainTests
{
    [Fact]
    public void Haul_OnTestSeedTerrain_DeliversToTheStockpileThreeBlocksLowerAndTwentyBlocksAway()
    {
        ulong seed = MultiBotChaosOrchestrator.CanonicalTestSeed;
        var stratigraphy = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(seed);
        var world = new VoxelWorld();
        const int chunk = 16; // chunk edge in cells
        for (int cy = 2; cy <= 4; cy++)
            for (int cz = (int)MathF.Floor(-372 / (float)chunk); cz <= (int)MathF.Floor(-336 / (float)chunk); cz++)
                for (int cx = (int)MathF.Floor(470 / (float)chunk); cx <= (int)MathF.Floor(522 / (float)chunk); cx++)
                    world.GenerateSingleChunk(stratigraphy, cavernGen, new ChunkCoord(cx, cy, cz));

        int stockSurface = stratigraphy.GetSurfaceElevation(506, -354);
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(506.5f, stockSurface + 1.0f, -353.5f) };

        // The colonist stands on the surface near the shelter; the loose block lies 2 cells away.
        int pawnSurface = stratigraphy.GetSurfaceElevation(485, -354);
        int blockSurface = stratigraphy.GetSurfaceElevation(487, -356);
        world.SetVoxel(487, blockSurface + 1, -356, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(487, blockSurface + 1, -356, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(485.5f, pawnSurface + 1.0f, -353.5f);
        Vector3 velocity = Vector3.Zero;
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _), Describe(driver));

        for (ulong tick = 1; tick <= 6000 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            float yBefore = pawnPos.Y;
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            // MainWorld grounding and path cancel on a height change (MainWorld.Colonists.cs).
            var foot = ZeroAllocPathfinderSteering.ResolveFootBlock(world, pawnPos);
            pawnPos.Y = foot.Y + 1.0f;
            if (MathF.Abs(pawnPos.Y - yBefore) > 0.05f) driver.Locomotion.CancelPath();
        }

        Assert.True(stockpile.GetUnits(MaterialId.RockLimestone) == 1,
            $"Stockpile surface {stockSurface}, pawn surface {pawnSurface}, pawn at {pawnPos}, refusal {driver.LastHaulRefusal}, put down {driver.TotalLoadsPutDown}. {Describe(driver)}");
    }

    private static string Describe(PawnJobDriver3D driver)
    {
        var text = new System.Text.StringBuilder("Trace:");
        for (long i = Math.Max(0, driver.TraceCount - 12); i < driver.TraceCount; i++)
        {
            var e = driver.GetTraceEntry(i);
            text.Append($" [{e.Kind} {e.Job} {e.From}->{e.To} {e.Reason}]");
        }
        return text.ToString();
    }
}
