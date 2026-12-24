namespace Chimera.SimRunner;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.AI;
using Chimera.Core.Navigation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

public static class Program
{
    public const ulong TestSeed = 0x03249654F4F44954UL;

    public static int Main(string[] args)
    {
        int botCount = 5;
        ulong targetTicks = 1200; // 20 seconds of 60Hz real voxel physics per bot
        float mass = 75.0f;
        float strideFrequency = 2.4f;
        float groundYield = 0.85f;

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("=========================================================================");
        Console.WriteLine(" CHIMERA AUTONOMOUS SIMBOT RUNNER — TEST SEED 3249654f4f44954 (REAL AABB)");
        Console.WriteLine("=========================================================================");
        Console.ResetColor();
        Console.WriteLine($"Seed: 0x{TestSeed:X16} | Bots: {botCount} | Ticks: {targetTicks} | Mass: {mass}kg | Stride: {strideFrequency}Hz");

        // 1. Build real TEST SEED 3249654f4f44954 VoxelWorld terrain
        var stratigraphy = new GeologicalStratigraphyGenerator(TestSeed);
        var world = new VoxelWorld();
        world.GenerateRegion(stratigraphy, new ChunkCoord(-3, 2, -3), new ChunkCoord(3, 7, 4));

        var bots = new List<LatentBotHarness>(botCount);
        for (int i = 0; i < botCount; i++)
        {
            int sx = (i - 2) * 4;
            int sz = -8;
            int groundY = stratigraphy.GetSurfaceElevation(sx, sz);
            var bot = new LatentBotHarness(new Vector3(sx + 0.5f, groundY + 1.05f, sz + 0.5f), mass, strideFrequency);
            bot.SetSliderValue(SliderId.LocomotionGroundContactYield, groundYield);
            bots.Add(bot);
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[1/4] Executing Swept AabbVoxelCollider.Step Loop on Real TEST SEED Terrain...");
        Console.ResetColor();

        // Warm-up tick before GC measurement
        for (int b = 0; b < bots.Count; b++) bots[b].StepMicroTick(0, world);

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        long startStamp = Stopwatch.GetTimestamp();

        for (ulong tick = 1; tick <= targetTicks; tick++)
        {
            for (int b = 0; b < bots.Count; b++)
            {
                bots[b].StepMicroTick(tick, world);
            }
        }

        long elapsedTicks = Stopwatch.GetTimestamp() - startStamp;
        long gcDelta = GC.GetAllocatedBytesForCurrentThread() - gcBefore;
        double elapsedSec = (double)elapsedTicks / Stopwatch.Frequency;
        double totalBotTicks = targetTicks * (ulong)botCount;
        double effectiveHz = totalBotTicks / Math.Max(0.0001, elapsedSec);

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine($"   Completed {totalBotTicks:N0} AABB bot-ticks in {elapsedSec * 1000.0:F1} ms (~{effectiveHz:N0} bot-ticks/sec) | Steady-State GC: {gcDelta} bytes");
        Console.ResetColor();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[2/4] Black-Box Oracle Anti-Cheat & Anti-Sandbagging Audit...");
        Console.ResetColor();

        bool anyFailed = false;
        for (int b = 0; b < bots.Count; b++)
        {
            var s = bots[b].State;
            Console.WriteLine($"   Bot {b}: Pos=({s.Position.X:F1}, {s.Position.Y:F1}, {s.Position.Z:F1}) | Entropy={s.CumulativeEntropy:F1}m | Collisions={s.CollisionEvents}");
            if (!bots[b].VerifyActiveWorkEntropy(out string failureReason))
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"   FAIL Bot {b}: {failureReason}");
                Console.ResetColor();
                anyFailed = true;
            }
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[3/4] Multi-Pillar 16-Bot Chaos Orchestrator Audit on TEST SEED 3249654f4f44954...");
        Console.ResetColor();

        var chaos = new MultiBotChaosOrchestrator(TestSeed, botCount: 16, anchorWorldX: 16, anchorWorldZ: 16);
        for (ulong t = 0; t < 600UL; t++)
        {
            if (t == 200UL) chaos.ExcavateCraterAndRemesh(16, 16, radius: 3);
            else if (t == 400UL) chaos.InjectFloodSurge(16, 16, radius: 3);
            chaos.StepCombinedTick(t);
        }

        var report = chaos.BuildReport();
        Console.WriteLine($"   16-Bot Chaos: Dist={report.AggregateDistanceMeters:F1}m | Carved={report.TotalVoxelsExcavated} | Flood={report.TotalFluidVoxelsInjected} | Normals={report.TotalNormalsSampled} | Seams={report.TotalSeamViolations} | NaNs={report.NanPositionCount}");

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[4/5] EvolutionaryLevelTesterEngine World-Physics Audit on TEST SEED 3249654f4f44954...");
        Console.ResetColor();

        var evoEngine = new EvolutionaryLevelTesterEngine(capacity: 16);
        Vector3 safeSpawn = SpawnPointResolver.FindSafeSurfaceSpawn(stratigraphy, TestSeed, SpawnPointResolver.DefaultSpawnRadiusMeters);
        int evoGoalX = (int)MathF.Floor(safeSpawn.X) + 12;
        int evoGoalZ = (int)MathF.Floor(safeSpawn.Z) + 12;
        int evoGoalY = stratigraphy.GetSurfaceElevation(evoGoalX, evoGoalZ);
        Vector3 evoSpawn = new(MathF.Floor(safeSpawn.X) + 0.5f, safeSpawn.Y + 0.05f, MathF.Floor(safeSpawn.Z) + 0.5f);
        Vector3 evoGoal = new(evoGoalX + 0.5f, evoGoalY + 1.05f, evoGoalZ + 0.5f);
        var evoMin = VoxelWorld.WorldToChunk((int)MathF.Floor(evoSpawn.X) - 16, Math.Min((int)evoSpawn.Y, evoGoalY) - 16, (int)MathF.Floor(evoSpawn.Z) - 16, out _, out _, out _);
        var evoMax = VoxelWorld.WorldToChunk(evoGoalX + 16, Math.Max((int)evoSpawn.Y, evoGoalY) + 16, evoGoalZ + 16, out _, out _, out _);
        world.GenerateRegion(stratigraphy, evoMin, evoMax);
        var evoWarmup = new EvolutionaryLevelTesterEngine(capacity: 2);
        evoWarmup.InitializePopulation(2, evoGoal, TestSeed);
        evoWarmup.StepWorldSimulation(world, evoGoal, 0UL, stratigraphy); // warmup goal/carrot path
        _ = evoWarmup.TryAdvanceOrRecoverGeneration(evoSpawn, TestSeed, world, stratigraphy); // warmup TryAdvanceGeneration/Recombine path

        evoEngine.InitializeWorldPopulation(12, evoSpawn, world, stratigraphy, TestSeed);
        evoEngine.StepWorldSimulation(world, evoGoal, 0UL, stratigraphy); // warmup
        _ = evoEngine.TryAdvanceOrRecoverGeneration(evoSpawn, TestSeed, world, stratigraphy); // warmup

        long evoGcBefore = GC.GetAllocatedBytesForCurrentThread();
        bool evoEvolved = false;
        uint totalJumps = 0;
        for (ulong t = 1; t <= 900UL; t++)
        {
            evoEngine.StepWorldSimulation(world, evoGoal, t, stratigraphy);
            if (evoEngine.TryAdvanceOrRecoverGeneration(evoSpawn, TestSeed ^ t, world, stratigraphy))
            {
                evoEvolved = true;
            }
        }
        long evoGcDelta = GC.GetAllocatedBytesForCurrentThread() - evoGcBefore;
        float bestDistSq = float.MaxValue;
        var evoSpan = evoEngine.Robots;
        for (int i = 0; i < evoSpan.Length; i++)
        {
            totalJumps += evoSpan[i].JumpCount;
            if (evoSpan[i].BestGoalDistanceSq < bestDistSq) bestDistSq = evoSpan[i].BestGoalDistanceSq;
        }
        Console.WriteLine($"   Evo Robots: Gen={evoEngine.CurrentGeneration} | Reached={evoEngine.ReachedCount} | Evolved={evoEvolved} | BestDist={MathF.Sqrt(bestDistSq):F1}m | Jumps={totalJumps} | GC={evoGcDelta}B");

        if (anyFailed || gcDelta != 0 || evoGcDelta != 0 || !report.PassedAllChaosInvariants || (evoEngine.CurrentGeneration == 0 && bestDistSq > 100.0f))
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("\nAUDIT FAILED: Anti-Cheat, 0-Byte GC, Evo-Physics, or Multi-Pillar Chaos invariant violated.");
            Console.ResetColor();
            return 1;
        }

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("\n[5/5] ALL SIMBOT & EVO INVARIANTS VERIFIED ON TEST SEED 3249654f4f44954 (0-BYTE GC).");
        Console.ResetColor();
        return 0;
    }
}
