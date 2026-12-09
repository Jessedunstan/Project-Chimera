using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Autonomous manager orchestrating a population of evolutionary level-testing robots.
/// Evaluates procedural 3D levels via somatic polar markers, decaying carrot rewards, and population flooding.
/// 0 GC allocations in steady-state simulation loops (Law I & Law XI).
/// </summary>
public sealed class EvolutionaryLevelTesterEngine
{
    private readonly EvolutionaryRobotState[] _robots;
    private int _activeCount;
    private uint _nextRobotId;
    private uint _currentGeneration;

    public int MaxCapacity => _robots.Length;
    public int ActiveCount => _activeCount;
    public uint CurrentGeneration => _currentGeneration;

    public ReadOnlySpan<EvolutionaryRobotState> Robots => _robots.AsSpan(0, _activeCount);

    public EvolutionaryLevelTesterEngine(int capacity = 64)
    {
        _robots = new EvolutionaryRobotState[capacity];
        _activeCount = 0;
        _nextRobotId = 1;
        _currentGeneration = 0;
    }

    /// <summary>
    /// Spawns primordial test robots at the starting location.
    /// </summary>
    public void InitializePopulation(int count, Vector3 spawnPosition, ulong seed = 1337UL)
    {
        count = Math.Clamp(count, 1, _robots.Length);
        _activeCount = count;
        _currentGeneration = 0;

        for (int i = 0; i < count; i++)
        {
            _robots[i] = EvolutionaryRobotState.Create(_nextRobotId++, spawnPosition, seed + (ulong)i * 31UL);
        }
    }

    public int ReachedCount
    {
        get
        {
            int c = 0;
            for (int i = 0; i < _activeCount; i++) if (_robots[i].ReachedGoal == 1) c++;
            return c;
        }
    }

    public int ActiveAliveCount
    {
        get
        {
            int c = 0;
            for (int i = 0; i < _activeCount; i++) if (_robots[i].IsActive == 1 && _robots[i].ReachedGoal == 0) c++;
            return c;
        }
    }

    /// <summary>
    /// Spawns grounded primordial test robots with >= 2-block headroom (Law IV).
    /// </summary>
    public void InitializeWorldPopulation(int count, Vector3 spawnPosition, VoxelWorld world, GeologicalStratigraphyGenerator? stratigraphy = null, ulong seed = 1337UL)
    {
        Vector3 grounded = EvolutionaryRobotState.ResolveGroundedSpawn(spawnPosition, world, stratigraphy);
        InitializePopulation(count, grounded, seed);
    }

    /// <summary>
    /// Discrete 60Hz world simulation step for all active robots via AabbVoxelCollider.Step (0B GC).
    /// </summary>
    public void StepWorldSimulation(VoxelWorld world, Vector3 goalPos, ulong microTickIndex, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        for (int i = 0; i < _activeCount; i++)
        {
            _robots[i].StepWorldSimulation(world, goalPos, microTickIndex, stratigraphy);
        }
    }

    /// <summary>
    /// Evaluates generation advancement; if all robots reached timeout without reaching goal,
    /// performs deterministic extinction recovery by recombining the two closest-progress genomes.
    /// </summary>
    public bool TryAdvanceOrRecoverGeneration(Vector3 spawnPosition, ulong stepSeed, VoxelWorld? world = null, GeologicalStratigraphyGenerator? stratigraphy = null)
    {
        Vector3 safeSpawn = EvolutionaryRobotState.ResolveGroundedSpawn(spawnPosition, world, stratigraphy);
        if (TryAdvanceGeneration(safeSpawn, stepSeed))
        {
            return true;
        }

        if (_activeCount == 0 || ActiveAliveCount > 0)
        {
            return false;
        }

        // Extinction recovery: select top-2 closest to goal with lowest discomfort
        int bestA = 0, bestB = _activeCount > 1 ? 1 : 0;
        for (int i = 0; i < _activeCount; i++)
        {
            if (_robots[i].BestGoalDistanceSq < _robots[bestA].BestGoalDistanceSq)
            {
                bestB = bestA;
                bestA = i;
            }
            else if (i != bestA && _robots[i].BestGoalDistanceSq < _robots[bestB].BestGoalDistanceSq)
            {
                bestB = i;
            }
        }

        DwarfGenome parentA = _robots[bestA].Genome;
        DwarfGenome parentB = _robots[bestB].Genome;
        _currentGeneration++;
        for (int i = 0; i < _activeCount; i++)
        {
            var childGenome = DwarfGenome.Recombine(parentA, parentB, stepSeed + (ulong)i * 19UL);
            var child = EvolutionaryRobotState.Create(_nextRobotId++, safeSpawn, childGenome.LineageHash);
            child.Genome = childGenome;
            _robots[i] = child;
        }
        return true;
    }

    /// <summary>
    /// Discrete 60Hz micro-tick updating all active robots.
    /// </summary>
    public void StepSimulation(Vector3 goalPos, float terrainRoughness, float ambientHazard, float deltaSeconds = 1.0f / 60.0f)
    {
        for (int i = 0; i < _activeCount; i++)
        {
            _robots[i].StepSimulation(goalPos, terrainRoughness, ambientHazard, deltaSeconds);
        }
    }

    /// <summary>
    /// Evaluates population convergence. If robots reached the goal, executes obligate mating,
    /// population flooding, and spawns the next generation.
    /// </summary>
    public bool TryAdvanceGeneration(Vector3 spawnPosition, ulong stepSeed)
    {
        int reachedGoalCount = 0;
        for (int i = 0; i < _activeCount; i++)
        {
            if (_robots[i].ReachedGoal == 1)
            {
                reachedGoalCount++;
            }
        }

        if (reachedGoalCount == 0) return false;

        // Gather successful genomes
        Span<DwarfGenome> successfulGenomes = stackalloc DwarfGenome[reachedGoalCount];
        Span<uint> offspringLimits = stackalloc uint[reachedGoalCount];
        int idx = 0;
        for (int i = 0; i < _activeCount; i++)
        {
            if (_robots[i].ReachedGoal == 1)
            {
                successfulGenomes[idx] = _robots[i].Genome;
                offspringLimits[idx] = _robots[i].OffspringEarned;
                idx++;
            }
        }

        // Breed new generation via obligate crossover & carrot offspring quotas
        int newRobotCount = 0;
        _currentGeneration++;

        for (int i = 0; i < reachedGoalCount && newRobotCount < _robots.Length; i++)
        {
            uint quota = offspringLimits[i];
            for (uint q = 0; q < quota && newRobotCount < _robots.Length; q++)
            {
                // Obligate mating: cross with another successful peer if available
                int partnerIdx = (i + 1) % reachedGoalCount;
                var childGenome = DwarfGenome.Recombine(
                    successfulGenomes[i],
                    successfulGenomes[partnerIdx],
                    stepSeed + (ulong)newRobotCount * 17UL
                );

                var childRobot = EvolutionaryRobotState.Create(_nextRobotId++, spawnPosition, childGenome.LineageHash);
                childRobot.Genome = childGenome;

                _robots[newRobotCount++] = childRobot;
            }
        }

        _activeCount = newRobotCount;
        return true;
    }
}
