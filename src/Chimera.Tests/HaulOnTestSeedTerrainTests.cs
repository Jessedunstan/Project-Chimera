using System;
using System.Numerics;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// The haul of the failed game proof, on generated TEST SEED terrain: pick-up near (491, 61, -359) at the shelter (game proof run 3),
/// stockpile about 20 blocks east and 3 blocks lower (same stockpile rule as MainWorld.ResolveColonyStockpileCell).
/// The game structures (shelter, forge) are not in this terrain: only the generated ground.
/// </summary>
public class HaulOnTestSeedTerrainTests
{
    [Fact]
    public void Haul_OnTestSeedTerrain_DeliversToTheStockpileThreeBlocksLowerAndTwentyBlocksAway()
    {
        // The test uses the MainWorld grounding rule: a path cancel only on a grounded height change. The old rule
        // (cancel on each airborne tick) left the colonist at (503, 60.8, -357.5) on the 1-block step down
        // from x 502 to x 503, as in the game proof run 3: 8 path requests in one place, then the job ended.
        Assert.Contains("if (_colonistLandingDetector.StandsAtNewHeight(grounded, prevY, pos.Y))", MainWorldColonistsSource());
        ulong seed = MultiBotChaosOrchestrator.CanonicalTestSeed;
        var stratigraphy = new GeologicalStratigraphyGenerator(seed);
        var cavernGen = new DfCavernStratigraphyGenerator(seed);
        var world = new VoxelWorld();
        const int chunk = 16; // chunk edge in cells
        for (int cy = 2; cy <= 4; cy++)
            for (int cz = (int)MathF.Floor(-372 / (float)chunk); cz <= (int)MathF.Floor(-336 / (float)chunk); cz++)
                for (int cx = (int)MathF.Floor(470 / (float)chunk); cx <= (int)MathF.Floor(522 / (float)chunk); cx++)
                    world.GenerateSingleChunk(stratigraphy, cavernGen, new ChunkCoord(cx, cy, cz));

        int stockSurface = stratigraphy.GetSurfaceElevation(510, -358);
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(510.5f, stockSurface + 1.0f, -357.5f) };

        // The colonist stands on the surface near the shelter; the loose block lies 2 cells away.
        int pawnSurface = stratigraphy.GetSurfaceElevation(489, -358);
        int blockSurface = stratigraphy.GetSurfaceElevation(491, -359);
        world.SetVoxel(491, blockSurface + 1, -359, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(491, blockSurface + 1, -359, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(489.5f, pawnSurface + 1.0f, -357.5f);
        Vector3 velocity = Vector3.Zero;
        float verticalVelocity = 0.0f;
        var landing = new AgentLandingDetector();
        Assert.True(driver.TryStartNextQueuedDesignation(new VoxelPathfinder(), world, pawnPos, 1, out _), Describe(driver));

        for (ulong tick = 1; tick <= 6000 && driver.CurrentJob != PawnJobKind.Idle; tick++)
        {
            driver.StepJobMicroTick(tick, world, in health, needs, ref pawnPos, ref velocity, out _, out _, out _);
            // The MainWorld grounding and path cancel, as in MainWorld.Colonists.cs.
            float prevY = pawnPos.Y;
            bool grounded = AgentGravityGrounding.Step(world, ref pawnPos, ref verticalVelocity);
            if (landing.StandsAtNewHeight(grounded, prevY, pawnPos.Y)) driver.Locomotion.CancelPath();
        }

        Assert.True(stockpile.GetUnits(MaterialId.RockLimestone) == 1,
            $"Stockpile surface {stockSurface}, pawn surface {pawnSurface}, pawn at {pawnPos}, refusal {driver.LastHaulRefusal}, put down {driver.TotalLoadsPutDown}. {Describe(driver)}");
    }

    private static string MainWorldColonistsSource()
    {
        string? dir = AppDomain.CurrentDomain.BaseDirectory;
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Chimera.sln")))
            dir = System.IO.Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "src", "Chimera.Presentation.Godot", "Scripts", "World", "MainWorld.Colonists.cs"));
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
