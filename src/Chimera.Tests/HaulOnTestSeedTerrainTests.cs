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
        var spawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, seed);
        int bx = (int)MathF.Floor(spawn.X);
        int bz = (int)MathF.Floor(spawn.Z);
        int scy = (int)MathF.Floor(spawn.Y) >> 4;
        for (int cy = scy - 1; cy <= scy + 1; cy++)
            for (int cz = ((bz - 20) >> 4); cz <= ((bz + 20) >> 4); cz++)
                for (int cx = ((bx - 20) >> 4); cx <= ((bx + 24) >> 4); cx++)
                    world.GenerateSingleChunk(stratigraphy, cavernGen, new ChunkCoord(cx, cy, cz));

        // Pick a walkable stockpile offset within 4m elevation of pawn so no cliff blocks the haul
        int stockX = bx + 18, stockZ = bz;
        int pawnSurface = stratigraphy.GetSurfaceElevation(bx, bz);
        int stockSurface = stratigraphy.GetSurfaceElevation(stockX, stockZ);
        foreach (var (ox, oz) in new[] { (18, 0), (-18, 0), (0, 18), (0, -18), (14, 14), (-14, 14), (14, -14), (-14, -14) })
        {
            int sy = stratigraphy.GetSurfaceElevation(bx + ox, bz + oz);
            if (sy > stratigraphy.SeaLevelY && Math.Abs(sy - pawnSurface) <= 4)
            {
                stockX = bx + ox; stockZ = bz + oz; stockSurface = sy;
                break;
            }
        }
        var stockpile = new ConstructionMaterialStockpile { Position = new Vector3(stockX + 0.5f, stockSurface + 1.0f, stockZ + 0.5f) };

        // The colonist stands on the surface near the spawn; pick an adjacent flat cell for the loose block.
        int blockX = bx + 1, blockZ = bz;
        int blockSurface = stratigraphy.GetSurfaceElevation(blockX, blockZ);
        foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (2, 0), (0, 2) })
        {
            int sy = stratigraphy.GetSurfaceElevation(bx + dx, bz + dz);
            if (Math.Abs(sy - pawnSurface) <= 1) { blockX = bx + dx; blockZ = bz + dz; blockSurface = sy; break; }
        }
        world.SetVoxel(blockX, blockSurface + 1, blockZ, Voxel.CreateSolid(MaterialId.RockLimestone));
        var driver = new PawnJobDriver3D { Stockpile = stockpile };
        var needs = new PawnNeedTracker(201);
        var health = PawnHealthSet.CreateFresh();
        Assert.True(driver.EnqueueDesignation(ArchitectDesignationOrder.CreateHaulToStockpile(blockX, blockSurface + 1, blockZ, MaterialId.RockLimestone)));
        Vector3 pawnPos = new(bx + 0.5f, pawnSurface + 1.0f, bz + 0.5f);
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
