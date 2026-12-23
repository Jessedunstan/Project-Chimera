using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Navigation;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Simulation;

/// <summary>
/// Unmanaged telemetry snapshot for a single embodied SimBot inside the Observatory.
/// </summary>
public struct ObservatoryBotSnapshot
{
    public int BotId;
    public int ArchetypeId; // 0=Scout, 1=Explorer, 2=Daredevil, 3=ChaosFuzzer
    public Vector3 Position;
    public Vector3 Velocity;
    public float TotalDistanceMeters;
    public int WaypointsReached;
    public int JumpCount;
    public int StuckEvents;
    public int SeamViolations;
    public int NormalsSampled;
    public bool IsGrounded;
    public bool InFluid;
    public bool IsActive;
}

/// <summary>
/// Spatial bug/friction heatmap cell aggregated by world coordinates.
/// </summary>
public struct ObservatoryHeatmapCell
{
    public int CellX;
    public int CellZ;
    public int StuckCount;
    public int HazardCount;
    public int SeamCount;
    public int DestructionCount;
    public int TotalHeat => StuckCount * 3 + HazardCount * 2 + SeamCount * 5 + DestructionCount;
}

/// <summary>
/// Timestamped discovery or anomaly event emitted by the headless Observatory.
/// </summary>
public readonly struct ObservatoryEvent
{
    public ulong Tick { get; init; }
    public string Category { get; init; } // "INFO", "ANOMALY", "PHYSICS", "DISCOVERY"
    public string Message { get; init; }
    public float WorldX { get; init; }
    public float WorldZ { get; init; }
}

/// <summary>
/// Phase 1 Chimera Observatory Engine (Pure C# Simulation Layer — Zero Godot Dependencies).
/// Drives an always-on headless VoxelWorld, DetonateStructuralJointEngine, up to 64 embodied SimBots,
/// live spatial bug/friction heatmaps, and real-time perturbation commands at 1x–1000x tick warp.
/// Steady-state StepSingleSimTick() executes with strictly 0-byte GC allocation.
/// </summary>
public sealed class ChimeraObservatoryEngine
{
    public const ulong DefaultTestSeed = 0x03249654F4F44954UL;
    public const int MaxBots = 64;
    public const int MapSize = 96; // 96m x 96m live topographic radar window around anchor
    private const int HeatmapBucketSize = 2; // 2m x 2m heatmap buckets (48 x 48 grid)
    private const int HeatmapDim = MapSize / HeatmapBucketSize;
    private const int MaxEvents = 128;

    public ulong Seed { get; private set; }
    public int AnchorX { get; private set; }
    public int AnchorZ { get; private set; }
    public ulong CurrentTick { get; private set; }
    public float TimeScale { get; set; } = 1.0f;
    public float AmbientWeatherMoisture01 { get; set; } = 0.25f;

    public VoxelWorld World { get; private set; } = null!;
    public GeologicalStratigraphyGenerator Stratigraphy { get; private set; } = null!;
    public DetonateStructuralJointEngine Detonate { get; private set; } = null!;

    public Vector3 BarnOrigin { get; private set; }
    public Vector3 PlankDeckOrigin { get; private set; }

    private readonly SimBotPlaytestHarness?[] _bots = new SimBotPlaytestHarness?[MaxBots];
    private readonly int[] _botArchetypes = new int[MaxBots];
    private readonly Vector3[] _botPrevPos = new Vector3[MaxBots];
    private readonly int[] _botConsecutiveStuckTicks = new int[MaxBots];
    private readonly int[] _botStuckEvents = new int[MaxBots];
    private readonly bool[] _botActive = new bool[MaxBots];
    private readonly BrainBubbleGenomeTraits[] _botBrainTraits = new BrainBubbleGenomeTraits[MaxBots];
    private readonly BrainBubbleState[] _botBrainStates = new BrainBubbleState[MaxBots];
    private int _botCount;
    private int _nextBotId = 1;

    private readonly ObservatoryHeatmapCell[] _heatmap = new ObservatoryHeatmapCell[HeatmapDim * HeatmapDim];
    private readonly ObservatoryEvent[] _events = new ObservatoryEvent[MaxEvents];
    private int _eventHead;
    private int _eventCount;

    // Zero-allocation unmanaged ring buffer for anomalies detected inside the 0B-GC StepSingleSimTick() loop
    private struct PendingAnomaly
    {
        public ulong Tick;
        public int BotId;
        public byte Kind; // 1 = NaN/Inf position, 2 = Sustained stuck (120 ticks)
        public float WorldX;
        public float WorldZ;
    }
    private const int MaxPendingAnomalies = 32;
    private readonly PendingAnomaly[] _pendingAnomalies = new PendingAnomaly[MaxPendingAnomalies];
    private int _pendingAnomalyCount;

    // Pre-cached 96x96 topographic height & exact 16-bit MaterialId arrays for zero-cost radar rendering
    private readonly int[] _surfaceY = new int[MapSize * MapSize];
    private readonly ushort[] _surfaceMat = new ushort[MapSize * MapSize];

    private int _lastIntactLifted;
    private int _lastFlexSplits;
    private int _lastWorldWoodDetached;
    private int _lastBrokenJoints;

    public int ActiveBotCount => _botCount;
    public int TotalCratersCarved { get; private set; }
    public int TotalFloodsInjected { get; private set; }
    public int TotalAnomaliesLogged { get; private set; }

    public ChimeraObservatoryEngine(ulong seed = DefaultTestSeed, int anchorX = 16, int anchorZ = 16, int initialBots = 8)
    {
        ResetWorld(seed, anchorX, anchorZ, initialBots);
    }

    public void ResetWorld(ulong seed, int anchorX = 16, int anchorZ = 16, int initialBots = 8)
    {
        Seed = seed;
        AnchorX = anchorX;
        AnchorZ = anchorZ;
        CurrentTick = 0;
        TotalCratersCarved = 0;
        TotalFloodsInjected = 0;
        TotalAnomaliesLogged = 0;
        _botCount = 0;
        _nextBotId = 1;
        _eventHead = 0;
        _eventCount = 0;
        _pendingAnomalyCount = 0;
        _lastIntactLifted = 0;
        _lastFlexSplits = 0;
        _lastWorldWoodDetached = 0;
        _lastBrokenJoints = 0;

        Array.Clear(_bots);
        Array.Clear(_botActive);
        Array.Clear(_botConsecutiveStuckTicks);
        Array.Clear(_botStuckEvents);
        for (int z = 0; z < HeatmapDim; z++)
        {
            for (int x = 0; x < HeatmapDim; x++)
            {
                _heatmap[z * HeatmapDim + x] = new ObservatoryHeatmapCell
                {
                    CellX = AnchorX - MapSize / 2 + x * HeatmapBucketSize,
                    CellZ = AnchorZ - MapSize / 2 + z * HeatmapBucketSize
                };
            }
        }

        Stratigraphy = new GeologicalStratigraphyGenerator(seed);
        World = new VoxelWorld();

        int minCx = (int)MathF.Floor((AnchorX - MapSize / 2f) / 16f) - 1;
        int maxCx = (int)MathF.Floor((AnchorX + MapSize / 2f) / 16f) + 1;
        int minCz = (int)MathF.Floor((AnchorZ - MapSize / 2f) / 16f) - 1;
        int maxCz = (int)MathF.Floor((AnchorZ + MapSize / 2f) / 16f) + 1;
        World.GenerateRegion(Stratigraphy, new ChunkCoord(minCx, 1, minCz), new ChunkCoord(maxCx, 7, maxCz));

        // Plant a few authentic 4-species world wood clusters around the clearing so tornado & moisture work universally
        SeedWorldWoodClusters();

        int barnY = Stratigraphy.GetSurfaceElevation(AnchorX - 6, AnchorZ) + 1;
        BarnOrigin = new Vector3(AnchorX - 6, barnY, AnchorZ);
        int deckY = Stratigraphy.GetSurfaceElevation(AnchorX + 6, AnchorZ) + 1;
        PlankDeckOrigin = new Vector3(AnchorX + 6, deckY, AnchorZ);

        Detonate = new DetonateStructuralJointEngine(groundPlaneY: MathF.Min(barnY, deckY));
        Detonate.SpawnShowcaseBarn(BarnOrigin, World, AmbientWeatherMoisture01);
        Detonate.SpawnCommanderPlankDeck(PlankDeckOrigin, World, AmbientWeatherMoisture01);

        RefreshTerrainCache();

        int count = Math.Clamp(initialBots, 1, MaxBots);
        for (int i = 0; i < count; i++)
        {
            float angle = (i / (float)count) * MathF.Tau;
            float r = 10.0f + (i % 3) * 6.0f;
            float bx = AnchorX + MathF.Cos(angle) * r;
            float bz = AnchorZ + MathF.Sin(angle) * r;
            SpawnBot(bx, bz, archetypeId: i % 4, patrolRadius: 18.0f + (i % 4) * 5.0f);
        }

        RecordEvent("INFO", $"Observatory initialized on seed 0x{Seed:X16} with {_botCount} SimBots, Showcase Barn, and 4x1x40 Plank Deck.", AnchorX, AnchorZ);
    }

    private void SeedWorldWoodClusters()
    {
        MaterialId[] woods = { MaterialId.WoodOak, MaterialId.WoodPine, MaterialId.WoodRedwood, MaterialId.WoodTowerCap };
        for (int i = 0; i < 12; i++)
        {
            float angle = (i / 12.0f) * MathF.Tau + 0.25f;
            int tx = AnchorX + (int)MathF.Round(MathF.Cos(angle) * 16.0f);
            int tz = AnchorZ + (int)MathF.Round(MathF.Sin(angle) * 16.0f);
            int ty = Stratigraphy.GetSurfaceElevation(tx, tz) + 1;
            MaterialId wood = woods[i % woods.Length];
            for (int h = 0; h < 4; h++)
            {
                World.SetVoxel(tx, ty + h, tz, new Voxel(wood));
            }
        }
    }

    public int SpawnBot(float worldX, float worldZ, int archetypeId = 0, float patrolRadius = -1.0f)
    {
        if (_botCount >= MaxBots) return -1;

        int ix = (int)MathF.Floor(worldX);
        int iz = (int)MathF.Floor(worldZ);
        int groundY = Stratigraphy.GetSurfaceElevation(ix, iz);
        var spawnPos = new Vector3(worldX, groundY + 1.05f, worldZ);

        int clampedArch = Math.Clamp(archetypeId, 0, 3);
        float effectiveRadius = patrolRadius > 0.0f
            ? Math.Clamp(patrolRadius, 8.0f, 38.0f)
            : GetDefaultPatrolRadiusForArchetype(clampedArch);

        int slot = _botCount++;
        var harness = new SimBotPlaytestHarness(spawnPos, Stratigraphy, effectiveRadius);
        _bots[slot] = harness;
        _botArchetypes[slot] = clampedArch;
        _botPrevPos[slot] = spawnPos;
        _botConsecutiveStuckTicks[slot] = 0;
        _botStuckEvents[slot] = 0;
        _botActive[slot] = true;

        var genome = DwarfGenome.CreateDefault(Seed ^ (ulong)(slot + 1));
        var profile = TraitPsychologyProfile.CreateDefault();
        profile.Openness = Math.Clamp(0.35f + clampedArch * 0.20f, 0.1f, 0.95f);
        profile.Neuroticism = Math.Clamp(0.25f + (clampedArch == 2 ? 0.35f : 0.10f), 0.1f, 0.9f);
        profile.Agreeableness = Math.Clamp(0.75f - clampedArch * 0.10f, 0.2f, 0.9f);
        _botBrainTraits[slot] = BrainBubbleGenomeTraits.FromGenomeAndTraits(in genome, in profile);
        _botBrainStates[slot] = BrainBubbleState.CreateDefault(in _botBrainTraits[slot]);

        int botId = _nextBotId++;
        string archName = GetArchetypeName(clampedArch);
        RecordEvent("INFO", $"Spawned {archName} SimBot #{botId} (patrol {effectiveRadius:F0}m) at ({worldX:F1}, {groundY + 1}, {worldZ:F1}).", worldX, worldZ);
        return slot;
    }

    public static float GetDefaultPatrolRadiusForArchetype(int archetypeId) => archetypeId switch
    {
        0 => 14.0f, // Scout: tight perimeter check around base
        1 => 28.0f, // Explorer: broad regional survey
        2 => 22.0f, // Daredevil: steep slope & hazard probing
        3 => 36.0f, // ChaosFuzzer: full-window stress sweep
        _ => 20.0f
    };

    public void TriggerTornado(float worldX, float worldZ, float peakWindMs = 78.0f, float durationSec = 14.0f)
    {
        int gy = Stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1;
        var startPos = new Vector3(worldX, gy, worldZ);
        // Sweep toward the center of the clearing so it hits decks, barn, world wood, and bots
        Vector3 toCenter = new Vector3(AnchorX - worldX, 0f, AnchorZ - worldZ);
        Vector3 sweepVel = toCenter.LengthSquared() > 4.0f
            ? Vector3.Normalize(toCenter) * 2.2f
            : new Vector3(-1.8f, 0f, 0.4f);

        Detonate.StartTornado(startPos, sweepVel, coreRadiusM: 4.5f, peakWindSpeedMs: peakWindMs, updraftSpeedMs: 38.0f, durationSeconds: durationSec);
        RecordEvent("PHYSICS", $"EF4 Rankine Tornado launched at ({worldX:F1}, {worldZ:F1}) sweeping toward clearing.", worldX, worldZ);
    }

    public int TriggerBlast(float worldX, float worldZ, float peakOverpressurePa = 9000.0f)
    {
        int gy = Stratigraphy.GetSurfaceElevation((int)MathF.Floor(worldX), (int)MathF.Floor(worldZ)) + 1;
        int broken = Detonate.ApplyBlastShockwave(new Vector3(worldX, gy + 0.8f, worldZ), peakOverpressurePa, fireballRadiusMeters: 2.8f);
        IncrementHeatmap(worldX, worldZ, destruction: 2);
        RecordEvent("PHYSICS", $"Detonate shockwave at ({worldX:F1}, {worldZ:F1}): snapped {broken} joints, {Detonate.TotalMicroVoxelsCarved} 12.5cm voxels carved.", worldX, worldZ);
        return broken;
    }

    public int ExcavateCrater(int worldX, int worldZ, int radius = 4)
    {
        int surfaceY = Stratigraphy.GetSurfaceElevation(worldX, worldZ);
        int carved = 0;
        int r2 = radius * radius;
        for (int dy = -radius; dy <= radius; dy++)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx * dx + dy * dy + dz * dz > r2) continue;
                    int vx = worldX + dx;
                    int vy = surfaceY + dy;
                    int vz = worldZ + dz;
                    if (vy <= 1) continue;
                    if (World.GetVoxel(vx, vy, vz).IsSolid)
                    {
                        World.SetVoxel(vx, vy, vz, Voxel.Air);
                        carved++;
                    }
                }
            }
        }
        TotalCratersCarved++;
        IncrementHeatmap(worldX, worldZ, destruction: 3);
        RefreshTerrainCache();
        RecordEvent("PHYSICS", $"Excavated crater at ({worldX}, {worldZ}) r={radius}m ({carved} voxels removed).", worldX, worldZ);
        return carved;
    }

    public int InjectFlood(int worldX, int worldZ, int radius = 4)
    {
        int flooded = 0;
        int r2 = radius * radius;
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (dx * dx + dz * dz > r2) continue;
                int vx = worldX + dx;
                int vz = worldZ + dz;
                int sy = Stratigraphy.GetSurfaceElevation(vx, vz);
                for (int h = 1; h <= 2; h++)
                {
                    if (!World.GetVoxel(vx, sy + h, vz).IsSolid)
                    {
                        World.SetVoxel(vx, sy + h, vz, new Voxel(MaterialId.LiquidWater, flags: VoxelFlags.Fluid));
                        flooded++;
                    }
                }
            }
        }
        TotalFloodsInjected++;
        IncrementHeatmap(worldX, worldZ, hazard: 3);
        RefreshTerrainCache();
        RecordEvent("PHYSICS", $"Injected flood surge at ({worldX}, {worldZ}) r={radius}m ({flooded} fluid voxels).", worldX, worldZ);
        return flooded;
    }

    /// <summary>
    /// Advances the entire Observatory simulation by 1 discrete 60Hz micro-tick.
    /// Guaranteed 0-byte steady-state GC allocation (all event recording is deferred/zero-alloc unless a rare milestone triggers).
    /// </summary>
    public void StepSingleSimTick()
    {
        CurrentTick++;
        Detonate.StepMicroTick(CurrentTick, World, AmbientWeatherMoisture01);

        for (int i = 0; i < _botCount; i++)
        {
            if (!_botActive[i]) continue;
            var bot = _bots[i];
            if (bot == null) continue;

            bot.StepMicroTick(CurrentTick, World);

            Vector3 pos = bot.Position;
            if (!float.IsFinite(pos.X) || !float.IsFinite(pos.Y) || !float.IsFinite(pos.Z))
            {
                TotalAnomaliesLogged++;
                EnqueuePendingAnomaly(i + 1, kind: 1, AnchorX, AnchorZ);
                IncrementHeatmap(AnchorX, AnchorZ, seam: 2);
                continue;
            }

            float movedSq = Vector3.DistanceSquared(pos, _botPrevPos[i]);
            _botPrevPos[i] = pos;

            if (movedSq < 0.000025f)
            {
                _botConsecutiveStuckTicks[i]++;
                if (_botConsecutiveStuckTicks[i] == 120) // Stuck for 2 full seconds
                {
                    _botStuckEvents[i]++;
                    TotalAnomaliesLogged++;
                    EnqueuePendingAnomaly(i + 1, kind: 2, pos.X, pos.Z);
                    IncrementHeatmap(pos.X, pos.Z, stuck: 1);
                }
            }
            else
            {
                _botConsecutiveStuckTicks[i] = 0;
            }

            // Record fluid hazard exposure in heatmap at 1 Hz cadence
            if ((CurrentTick % 60UL == 0UL) && bot.InFluid)
            {
                IncrementHeatmap(pos.X, pos.Z, hazard: 1);
            }

            // Step closed-loop Brain Bubble at 60 Hz with 0-byte GC allocation
            float speed01 = Math.Clamp(bot.Velocity.Length() / 6.0f, 0.0f, 1.0f);
            float tornadoDist = Detonate.IsTornadoActive ? Vector3.Distance(pos, Detonate.TornadoPosition) : 999.0f;
            float threat01 = Detonate.IsTornadoActive ? Math.Clamp(1.0f - tornadoDist / 35.0f, 0.0f, 1.0f) : (bot.InFluid ? 0.45f : 0.0f);
            var sensory = new SensoryMembraneInput
            {
                Exertion01 = speed01,
                SightThreat01 = threat01,
                SoundAlarm01 = threat01 * 0.8f,
                TouchPain01 = _botConsecutiveStuckTicks[i] > 60 ? 0.25f : 0.0f,
                TouchComfort01 = (bot.IsGrounded && !bot.InFluid) ? 0.65f : 0.15f,
                SightBeauty01 = 0.55f,
                ExplorationNovelty01 = speed01 > 0.35f ? 0.015f : 0.0f,
                CaloricIntake01 = (_botBrainStates[i].WantEat01 > 0.68f && bot.IsGrounded) ? 0.75f : 0.0f,
                RestGain01 = (_botBrainStates[i].WantSleep01 > 0.72f && speed01 < 0.15f) ? 0.70f : 0.0f,
                SafetyCleared01 = (threat01 < 0.05f && _botBrainStates[i].WantSafety01 > 0.20f) ? 0.45f : 0.0f
            };
            BrainBubbleClosedLoopEngine.StepTick(ref _botBrainStates[i], in _botBrainTraits[i], in sensory, 1.0f / 60.0f);
        }

        // Track destruction milestones cleanly without per-tick allocations
        if (Detonate.WorldWoodBlocksDetachedCount > _lastWorldWoodDetached)
        {
            _lastWorldWoodDetached = Detonate.WorldWoodBlocksDetachedCount;
            IncrementHeatmap(Detonate.TornadoPosition.X, Detonate.TornadoPosition.Z, destruction: 1);
        }
        if (Detonate.CenterFlexSplitCount > _lastFlexSplits)
        {
            _lastFlexSplits = Detonate.CenterFlexSplitCount;
            IncrementHeatmap(PlankDeckOrigin.X, PlankDeckOrigin.Z, destruction: 1);
        }
        if (Detonate.IntactPlanksDetachedCount > _lastIntactLifted)
        {
            _lastIntactLifted = Detonate.IntactPlanksDetachedCount;
        }
        if (Detonate.BrokenJointCount > _lastBrokenJoints)
        {
            _lastBrokenJoints = Detonate.BrokenJointCount;
        }
    }

    /// <summary>
    /// Advances N ticks in a burst (used for 10x–1000x tick warp).
    /// </summary>
    public void StepTicks(int count)
    {
        for (int i = 0; i < count; i++)
        {
            StepSingleSimTick();
        }
    }

    public int CopyBotSnapshots(Span<ObservatoryBotSnapshot> dest)
    {
        int n = Math.Min(_botCount, dest.Length);
        for (int i = 0; i < n; i++)
        {
            var bot = _bots[i];
            if (bot == null) continue;
            var rep = bot.BuildReport();
            dest[i] = new ObservatoryBotSnapshot
            {
                BotId = i + 1,
                ArchetypeId = _botArchetypes[i],
                Position = rep.FinalPosition,
                Velocity = bot.Velocity,
                TotalDistanceMeters = rep.TotalDistanceMeters,
                WaypointsReached = rep.WaypointsReached,
                JumpCount = rep.JumpCount,
                StuckEvents = _botStuckEvents[i],
                SeamViolations = rep.Telemetry.SeamCrackViolations,
                NormalsSampled = rep.Telemetry.TotalSamples,
                IsGrounded = bot.IsGrounded,
                InFluid = bot.InFluid,
                IsActive = _botActive[i]
            };
        }
        return n;
    }

    public ReadOnlySpan<ObservatoryHeatmapCell> GetHeatmapGrid() => _heatmap;
    public ReadOnlySpan<int> GetSurfaceElevations() => _surfaceY;
    public ReadOnlySpan<ushort> GetSurfaceMaterials() => _surfaceMat;

    public bool TryGetBotBrainSnapshot(int slotIndex, out BrainBubbleState state, out BrainBubbleGenomeTraits traits)
    {
        if (slotIndex < 0 || slotIndex >= _botCount || !_botActive[slotIndex])
        {
            state = default;
            traits = default;
            return false;
        }
        state = _botBrainStates[slotIndex];
        traits = _botBrainTraits[slotIndex];
        return true;
    }

    public void CopyRecentEvents(List<ObservatoryEvent> dest)
    {
        FlushPendingAnomaliesToEventFeed();
        dest.Clear();
        int start = (_eventHead - _eventCount + MaxEvents) % MaxEvents;
        for (int i = 0; i < _eventCount; i++)
        {
            dest.Add(_events[(start + i) % MaxEvents]);
        }
    }

    private void EnqueuePendingAnomaly(int botId, byte kind, float worldX, float worldZ)
    {
        if (_pendingAnomalyCount >= MaxPendingAnomalies) return;
        _pendingAnomalies[_pendingAnomalyCount++] = new PendingAnomaly
        {
            Tick = CurrentTick,
            BotId = botId,
            Kind = kind,
            WorldX = worldX,
            WorldZ = worldZ
        };
    }

    private void FlushPendingAnomaliesToEventFeed()
    {
        for (int i = 0; i < _pendingAnomalyCount; i++)
        {
            ref readonly var a = ref _pendingAnomalies[i];
            string msg = a.Kind == 1
                ? $"SimBot #{a.BotId} emitted non-finite coordinates at tick {a.Tick}."
                : $"SimBot #{a.BotId} sustained stuck stall (120 ticks) near ({a.WorldX:F1}, {a.WorldZ:F1}).";
            _events[_eventHead] = new ObservatoryEvent
            {
                Tick = a.Tick,
                Category = "ANOMALY",
                Message = msg,
                WorldX = a.WorldX,
                WorldZ = a.WorldZ
            };
            _eventHead = (_eventHead + 1) % MaxEvents;
            if (_eventCount < MaxEvents) _eventCount++;
        }
        _pendingAnomalyCount = 0;
    }

    public static string GetArchetypeName(int id) => id switch
    {
        0 => "Scout",
        1 => "Explorer",
        2 => "Daredevil",
        3 => "ChaosFuzzer",
        _ => "SimBot"
    };

    private void IncrementHeatmap(float worldX, float worldZ, int stuck = 0, int hazard = 0, int seam = 0, int destruction = 0)
    {
        int hx = (int)MathF.Floor((worldX - (AnchorX - MapSize / 2f)) / HeatmapBucketSize);
        int hz = (int)MathF.Floor((worldZ - (AnchorZ - MapSize / 2f)) / HeatmapBucketSize);
        if ((uint)hx >= HeatmapDim || (uint)hz >= HeatmapDim) return;
        ref var cell = ref _heatmap[hz * HeatmapDim + hx];
        cell.StuckCount += stuck;
        cell.HazardCount += hazard;
        cell.SeamCount += seam;
        cell.DestructionCount += destruction;
    }

    private void RecordEvent(string category, string message, float worldX, float worldZ)
    {
        _events[_eventHead] = new ObservatoryEvent
        {
            Tick = CurrentTick,
            Category = category,
            Message = message,
            WorldX = worldX,
            WorldZ = worldZ
        };
        _eventHead = (_eventHead + 1) % MaxEvents;
        if (_eventCount < MaxEvents) _eventCount++;
    }

    private void RefreshTerrainCache()
    {
        int half = MapSize / 2;
        for (int lz = 0; lz < MapSize; lz++)
        {
            int wz = AnchorZ - half + lz;
            for (int lx = 0; lx < MapSize; lx++)
            {
                int wx = AnchorX - half + lx;
                int sy = Stratigraphy.GetSurfaceElevation(wx, wz);
                // Scan down/up slightly to reflect real crater carvings and floods
                int actualY = sy;
                MaterialId topMat = MaterialId.None;
                for (int y = sy + 3; y >= Math.Max(1, sy - 8); y--)
                {
                    Voxel v = World.GetVoxel(wx, y, wz);
                    if (v.IsFluid || v.Material == MaterialId.LiquidWater)
                    {
                        actualY = y;
                        topMat = MaterialId.LiquidWater;
                        break;
                    }
                    if (v.IsSolid)
                    {
                        actualY = y;
                        topMat = v.Material;
                        break;
                    }
                }
                int idx = lz * MapSize + lx;
                _surfaceY[idx] = actualY;
                _surfaceMat[idx] = (ushort)topMat;
            }
        }
    }
}
