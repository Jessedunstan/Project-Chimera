using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Active realm dimension patrolled by <see cref="GlitchPatrolBotEngine"/>.
/// </summary>
public enum GlitchPatrolDimension : byte
{
    TestSeed = 0,
    HollowEarth = 1
}

/// <summary>
/// Deterministic geometry, hydrology, or locomotion anomaly classification detected by patrol bots.
/// </summary>
public enum GlitchAnomalyKind : byte
{
    None = 0,
    WindingBackfaceHole = 1,
    TerrainTearOrGap = 2,
    FluidDiscOverlap = 3,
    StuckOrClipping = 4
}

/// <summary>
/// Unmanaged per-bot evolutionary fitness and locomotion adaptation state (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlitchPatrolEvolutionState
{
    public uint Generation;
    public float FitnessScore;
    public float TraversalRewardAccum;
    public float HazardAvoidanceAccum;
    public float PenaltyAccum;
    public float MoveSpeedMetersPerSec;
    public float PolicyBlendWeight01;
    public float CurlSign;
}

/// <summary>
/// Fixed-layout unmanaged anomaly record emitted into the engine's ring buffer and snapshot.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlitchAnomalyEvent
{
    public ulong TickIndex;
    public int BotIndex;
    public GlitchPatrolDimension Dimension;
    public GlitchAnomalyKind Kind;
    public Vector3 Position;
    public Vector3 LookDirection;
    public float Severity01;
    public int DetailCode;
}

/// <summary>
/// Unmanaged per-bot render and telemetry entry published via <see cref="DoubleBufferedSnapshot{T}"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GlitchPatrolBotSnapshotItem
{
    public int BotIndex;
    public byte Active;
    public GlitchPatrolDimension Dimension;
    public BotGoalId ActiveGoal;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 Up;
    public Vector3 Forward;
    public Vector3 Right;
    public Vector3 GoalPosition;
    public float WalkCyclePhase;
    public float FitnessScore;
    public uint Generation;
    public uint DistilledSamples;
    public float TotalDistanceMeters;
    public int StuckTicks;
    public byte IsGrounded;
    public byte InFluid;
    public GlitchAnomalyKind LastAnomalyKind;
}

/// <summary>
/// Double-buffered snapshot payload published by <see cref="GlitchPatrolBotEngine"/> for lock-free
/// Godot presentation consumption with 0-byte steady-state GC allocation.
/// </summary>
public sealed class GlitchPatrolSnapshotFrame
{
    public readonly GlitchPatrolBotSnapshotItem[] Bots = new GlitchPatrolBotSnapshotItem[GlitchPatrolBotEngine.MaxBots];
    public readonly GlitchAnomalyEvent[] Anomalies = new GlitchAnomalyEvent[GlitchPatrolBotEngine.MaxAnomalyRing];

    public ulong TickIndex;
    public ulong WorldSeed;
    public GlitchPatrolDimension Dimension;
    public int ActiveBotCount;
    public int AnomalyCount;
    public int TotalAnomaliesDetected;
    public float AverageFitness;
    public uint MaxGeneration;
    public bool Initialized;
}

/// <summary>
/// Pure C# 60 Hz adaptive patrol squad engine supporting both Overworld (<see cref="GlitchPatrolDimension.TestSeed"/>)
/// and spherical-gravity Hollow Earth (<see cref="GlitchPatrolDimension.HollowEarth"/>).
/// Reuses <see cref="SimBotPotentialNavigator"/>, <see cref="DistilledPolicyWeights"/>,
/// <see cref="BotMultiHorizonRingBuffer"/>, and <see cref="SomaticLatentPolicy"/> with strictly
/// 0-byte steady-state heap allocations.
/// </summary>
public sealed class GlitchPatrolBotEngine
{
    public const int MaxBots = 8;
    public const int DefaultSquadSize = 4;
    public const int WaypointsPerBot = 8;
    public const int MaxAnomalyRing = 64;
    private const ulong AnomalyEmitCooldownTicks = 240UL; // 4 seconds per bot & kind
    private const ulong EvolutionIntervalTicks = 180UL;   // 3 seconds squad policy crossover

    private readonly KinematicBodyState[] _overworldBodies = new KinematicBodyState[MaxBots];
    private readonly RadialBodyState[] _radialBodies = new RadialBodyState[MaxBots];
    private readonly SimBotPotentialNavigator[] _navigators = new SimBotPotentialNavigator[MaxBots];
    private readonly DistilledPolicyWeights[] _policies = new DistilledPolicyWeights[MaxBots];
    private readonly SomaticLatentPolicy[] _somaticPolicies = new SomaticLatentPolicy[MaxBots];
    private readonly BotMultiHorizonRingBuffer[] _horizons = new BotMultiHorizonRingBuffer[MaxBots];
    private readonly BotReflectionTrigger[] _triggers = new BotReflectionTrigger[MaxBots];
    private readonly BotSomaticSliders[] _sliders = new BotSomaticSliders[MaxBots];
    private readonly GlitchPatrolEvolutionState[] _evolution = new GlitchPatrolEvolutionState[MaxBots];

    private readonly Vector3[] _waypoints = new Vector3[MaxBots * WaypointsPerBot];
    private readonly int[] _waypointIndices = new int[MaxBots];
    private readonly Vector3[] _lastPositions = new Vector3[MaxBots];
    private readonly Vector3[] _stuckAnchors = new Vector3[MaxBots];
    private readonly int[] _stuckTicks = new int[MaxBots];
    private readonly float[] _walkPhases = new float[MaxBots];
    private readonly float[] _totalDistances = new float[MaxBots];
    private readonly GlitchAnomalyKind[] _lastAnomalyKind = new GlitchAnomalyKind[MaxBots];
    private readonly ulong[] _lastAnomalyTickByKind = new ulong[MaxBots * 5];

    private readonly GlitchAnomalyEvent[] _anomalyRing = new GlitchAnomalyEvent[MaxAnomalyRing];
    private int _anomalyHead;
    private int _anomalyCount;
    private int _totalAnomaliesDetected;

    private readonly GlitchPatrolSnapshotFrame[] _snapshotFrames =
    {
        new GlitchPatrolSnapshotFrame(),
        new GlitchPatrolSnapshotFrame()
    };
    private readonly DoubleBufferedSnapshot<GlitchPatrolSnapshotFrame> _snapshotBuffer;
    private int _snapshotWriteIdx;

    private GlitchPatrolDimension _dimension;
    private ulong _worldSeed;
    private int _activeBotCount;
    private ulong _currentTick;

    /// <summary>Anti-gaming cap: at most this many captures per sliding window.</summary>
    public const int MaxCapturesPer30Min = 5;
    public const int CaptureWindowSeconds = 1800;
    private const ulong CaptureWindowTicks = (ulong)CaptureWindowSeconds * 60UL; // fixed 60 Hz ticks
    private readonly ulong[] _captureTicks = new ulong[MaxCapturesPer30Min];
    private int _captureHead;
    private int _captureCount;

    /// <summary>Sliding-window limiter (zero-alloc ring of 5 tick stamps); records capture if allowed.</summary>
    public bool TryAcquireCaptureSlot(ulong tick)
    {
        if (_captureCount == MaxCapturesPer30Min)
        {
            ulong oldest = _captureTicks[_captureHead];
            if (tick >= oldest && (tick - oldest) < CaptureWindowTicks) return false;
        }
        _captureTicks[_captureHead] = tick;
        _captureHead = (_captureHead + 1) % MaxCapturesPer30Min;
        if (_captureCount < MaxCapturesPer30Min) _captureCount++;
        return true;
    }
    private bool _initialized;

    public GlitchPatrolBotEngine()
    {
        _snapshotBuffer = new DoubleBufferedSnapshot<GlitchPatrolSnapshotFrame>(_snapshotFrames[0]);
    }

    public GlitchPatrolDimension Dimension => _dimension;
    public int ActiveBotCount => _activeBotCount;
    public int TotalAnomaliesDetected => _totalAnomaliesDetected;
    public bool IsInitialized => _initialized;
    public GlitchPatrolSnapshotFrame LatestSnapshot => _snapshotBuffer.Current;

    /// <summary>
    /// Initializes or resets the patrol squad for either Overworld (<see cref="GlitchPatrolDimension.TestSeed"/>)
    /// or spherical Hollow Earth (<see cref="GlitchPatrolDimension.HollowEarth"/>).
    /// </summary>
    public void InitializeSquad(
        GlitchPatrolDimension dimension,
        ulong worldSeed,
        Vector3 anchorPos,
        VoxelWorld? world,
        GeologicalStratigraphyGenerator? stratigraphy = null,
        in HollowSphereConfig hollowConfig = default,
        int squadCount = DefaultSquadSize)
    {
        _dimension = dimension;
        _worldSeed = worldSeed != 0UL ? worldSeed : 0x3249654F4F44954UL;
        _activeBotCount = Math.Clamp(squadCount, 1, MaxBots);
        _currentTick = 0UL;
        _anomalyHead = 0;
        _anomalyCount = 0;
        _totalAnomaliesDetected = 0;
        Array.Clear(_lastAnomalyTickByKind);

        for (int i = 0; i < MaxBots; i++)
        {
            _policies[i] = DistilledPolicyWeights.CreateDefault();
            _somaticPolicies[i] = SomaticLatentPolicy.CreateDefault();
            _horizons[i].Reset();
            _triggers[i] = default;
            _sliders[i] = new BotSomaticSliders
            {
                Flow = 0.4f,
                Safety = 0.8f,
                Novelty = 0.5f,
                Energy = 0.8f,
                Openness = 0.6f
            };
            _evolution[i] = new GlitchPatrolEvolutionState
            {
                Generation = 1U,
                FitnessScore = 0.0f,
                MoveSpeedMetersPerSec = 4.4f + (i * 0.15f),
                PolicyBlendWeight01 = 0.15f,
                CurlSign = (i & 1) == 0 ? 1.0f : -1.0f
            };
            _stuckTicks[i] = 0;
            _walkPhases[i] = 0.0f;
            _totalDistances[i] = 0.0f;
            _lastAnomalyKind[i] = GlitchAnomalyKind.None;
            _waypointIndices[i] = 0;

            if (i >= _activeBotCount) continue;

            float ringAngle = (i / (float)_activeBotCount) * MathF.PI * 2.0f + DeterministicUnit(_worldSeed, (ulong)i) * 0.45f;
            float spawnRingRadius = 6.0f + (i % 2) * 3.0f;
            float patrolRadius = 22.0f + (i * 4.0f);

            if (dimension == GlitchPatrolDimension.TestSeed)
            {
                Vector3 spawnPos = ResolveOverworldClearSpawn(
                    anchorPos.X + MathF.Cos(ringAngle) * spawnRingRadius,
                    anchorPos.Y,
                    anchorPos.Z + MathF.Sin(ringAngle) * spawnRingRadius,
                    world,
                    stratigraphy);

                _overworldBodies[i] = new KinematicBodyState(spawnPos, new Vector3(0.32f, 0.88f, 0.32f));
                _lastPositions[i] = spawnPos;
                _stuckAnchors[i] = spawnPos;

                int wpBase = i * WaypointsPerBot;
                for (int w = 0; w < WaypointsPerBot; w++)
                {
                    float wa = ringAngle + (w / (float)WaypointsPerBot) * MathF.PI * 2.0f;
                    float wr = patrolRadius * (0.70f + 0.30f * (((w + i) & 1) == 0 ? 1.0f : 0.65f));
                    float wx = spawnPos.X + MathF.Cos(wa) * wr;
                    float wz = spawnPos.Z + MathF.Sin(wa) * wr;
                    float wy = stratigraphy != null
                        ? stratigraphy.GetSurfaceElevation((int)MathF.Floor(wx), (int)MathF.Floor(wz)) + 1.5f
                        : spawnPos.Y;
                    _waypoints[wpBase + w] = new Vector3(wx, wy, wz);
                }

                _navigators[i] = CreateNavigator(_waypoints[wpBase], i);
            }
            else
            {
                Vector3 sphereCenter = hollowConfig.SphereCenter;
                RadialGravityCollider.ComputeGravityAndUp(anchorPos, sphereCenter, -Vector3.UnitY, out _, out Vector3 baseUp, 1.0f);
                RadialGravityCollider.UpdateTangentFrame(baseUp, baseUp, Vector3.Zero, out Vector3 baseFwd, out Vector3 baseRight);

                Vector3 tangentOffset = (baseRight * MathF.Cos(ringAngle) + baseFwd * MathF.Sin(ringAngle)) * spawnRingRadius;
                Vector3 spawnPos = ResolveRadialClearSpawn(anchorPos + tangentOffset, world, in hollowConfig);

                _radialBodies[i] = new RadialBodyState(spawnPos, sphereCenter, gravitySign: 1.0f);
                _lastPositions[i] = spawnPos;
                _stuckAnchors[i] = spawnPos;

                RadialGravityCollider.ComputeGravityAndUp(spawnPos, sphereCenter, -Vector3.UnitY, out _, out Vector3 botUp, 1.0f);
                RadialGravityCollider.UpdateTangentFrame(botUp, botUp, baseFwd, out Vector3 botFwd, out Vector3 botRight);

                int wpBase = i * WaypointsPerBot;
                for (int w = 0; w < WaypointsPerBot; w++)
                {
                    float wa = ringAngle + (w / (float)WaypointsPerBot) * MathF.PI * 2.0f;
                    float wr = patrolRadius * (0.75f + 0.25f * (((w + i) & 1) == 0 ? 1.0f : 0.70f));
                    Vector3 dir = Vector3.Normalize((spawnPos - sphereCenter) + (botRight * MathF.Cos(wa) + botFwd * MathF.Sin(wa)) * wr);
                    float localR = hollowConfig.InnerRadius > 1.0f
                        ? HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir)
                        : Vector3.Distance(anchorPos, sphereCenter);
                    _waypoints[wpBase + w] = sphereCenter + dir * MathF.Max(2.0f, localR - 2.0f);
                }

                _navigators[i] = CreateNavigator(_waypoints[wpBase], i);
            }
        }

        _initialized = true;
        PublishSnapshot(0UL);
    }

    /// <summary>
    /// Advances all patrol bots by one 60 Hz micro-tick with strictly 0-byte steady-state GC allocation.
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        VoxelWorld world,
        GeologicalStratigraphyGenerator? stratigraphy = null,
        in HollowSphereConfig hollowConfig = default,
        in FloatingPlanetoidField planetoids = default,
        bool hasPlanetoids = false)
    {
        if (!_initialized || world == null) return;
        _currentTick = microTickIndex;

        for (int i = 0; i < _activeBotCount; i++)
        {
            StepSingleBot(i, microTickIndex, world, stratigraphy, in hollowConfig, in planetoids, hasPlanetoids);
        }

        if (microTickIndex > 0UL && (microTickIndex % EvolutionIntervalTicks) == 0UL)
        {
            EvolveSquadPolicies(microTickIndex);
        }

        PublishSnapshot(microTickIndex);
    }

    /// <summary>
    /// Records an anomaly detected by presentation-layer geometry/shader/fluid audits into the
    /// unified ring buffer and applies a local penalty + policy avoidance lesson to the observing bot.
    /// Zero steady-state heap allocation.
    /// </summary>
    public bool ReportExternalAnomaly(
        int botIndex,
        GlitchAnomalyKind kind,
        Vector3 position,
        Vector3 lookDirection,
        float severity01 = 0.85f,
        int detailCode = 0)
    {
        if ((uint)botIndex >= (uint)_activeBotCount || kind == GlitchAnomalyKind.None) return false;
        if (!TryRecordAnomaly(_currentTick, botIndex, kind, position, lookDirection, severity01, detailCode))
        {
            return false;
        }

        ref GlitchPatrolEvolutionState evo = ref _evolution[botIndex];
        evo.PenaltyAccum += severity01 * 0.5f;
        evo.FitnessScore -= severity01 * 0.5f;
        _lastAnomalyKind[botIndex] = kind;
        return true;
    }

    /// <summary>
    /// Resets the anomaly ring and squad policy counters without reallocating buffers.
    /// </summary>
    public void ClearAnomalies()
    {
        _anomalyHead = 0;
        _anomalyCount = 0;
        _totalAnomaliesDetected = 0;
        Array.Clear(_lastAnomalyTickByKind);
        for (int i = 0; i < MaxBots; i++)
        {
            _lastAnomalyKind[i] = GlitchAnomalyKind.None;
        }
        PublishSnapshot(_currentTick);
    }

    private void StepSingleBot(
        int i,
        ulong microTickIndex,
        VoxelWorld world,
        GeologicalStratigraphyGenerator? stratigraphy,
        in HollowSphereConfig hollowConfig,
        in FloatingPlanetoidField planetoids,
        bool hasPlanetoids)
    {
        Vector3 prevPos = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].Position
            : _radialBodies[i].Position;

        bool prevFluid = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].InFluid
            : _radialBodies[i].IsInWater;

        bool prevWall = _dimension == GlitchPatrolDimension.TestSeed
            ? (_overworldBodies[i].HitWallX || _overworldBodies[i].HitWallZ)
            : _radialBodies[i].HitWall;

        bool prevGrounded = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].IsGrounded
            : _radialBodies[i].IsGrounded;

        Vector3 vel = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].Velocity
            : _radialBodies[i].Velocity;

        ref GlitchPatrolEvolutionState evo = ref _evolution[i];
        ref SimBotPotentialNavigator nav = ref _navigators[i];

        // 1. Evaluate potential-field navigation + distilled neural locomotion policy (0B GC)
        Vector3 potentialForce = SimBotPotentialNavigator.ComputeSteeringForce(in nav, in prevPos, world, evo.CurlSign);

        float h1s = 0.0f;
        float h1m = 0.0f;
        if (_horizons[i].HasData)
        {
            _horizons[i].GetHorizons(out var hNow, out var hSec, out var hMin, out _);
            h1s = hNow.Discomfort - hSec.Discomfort;
            h1m = hNow.Discomfort - hMin.Discomfort;
        }

        float stuckNorm = Math.Clamp(_stuckTicks[i] / 90.0f, 0.0f, 1.0f);
        var obs = new NeuroObservation
        {
            FoodDeficit = 0.05f,
            RestDeficit = 0.05f,
            BoredomDeficit = stuckNorm,
            ComfortDeficit = prevWall ? 0.60f : 0.15f,
            PainSlider = prevFluid ? 0.55f : 0.0f,
            HeatDamageSlider = CheckLocalMagmaProximity01(world, prevPos),
            TraumaProximity = stuckNorm,
            JoyProximity = prevGrounded ? 0.65f : 0.25f,
            HedonicDelta1s = h1s,
            HedonicDelta1m = h1m,
            OffspringRisk = 0.0f,
            StrangerThreat = prevWall ? 0.45f : 0.10f
        };

        NeuroActionIntent learnedIntent = _policies[i].EvaluateAction(in obs);
        float blend = evo.PolicyBlendWeight01;

        Vector2 moveDir;
        Vector3 worldMoveDir;
        if (_dimension == GlitchPatrolDimension.TestSeed)
        {
            Vector2 potXZ = new(potentialForce.X, potentialForce.Z);
            if (potXZ.LengthSquared() > 1e-5f) potXZ = Vector2.Normalize(potXZ);
            else
            {
                Vector2 toGoal = new(nav.GoalPosition.X - prevPos.X, nav.GoalPosition.Z - prevPos.Z);
                potXZ = toGoal.LengthSquared() > 1e-5f ? Vector2.Normalize(toGoal) : Vector2.UnitY;
            }

            Vector2 learnedXZ = new(learnedIntent.MoveX, learnedIntent.MoveZ);
            if (learnedXZ.LengthSquared() > 1e-5f) learnedXZ = Vector2.Normalize(learnedXZ);
            else learnedXZ = potXZ;

            Vector2 combined = potXZ * (1.0f - blend) + learnedXZ * blend;
            moveDir = combined.LengthSquared() > 1e-5f ? Vector2.Normalize(combined) : potXZ;
            worldMoveDir = new Vector3(moveDir.X, 0.0f, moveDir.Y);

            bool wantJump = (prevWall && prevGrounded && _stuckTicks[i] < 45)
                || prevFluid
                || (_stuckTicks[i] > 20 && (_stuckTicks[i] % 25) == 0);

            var kInput = new KinematicInput(moveDir, jump: wantJump, dive: false, moveSpeed: evo.MoveSpeedMetersPerSec);
            AabbVoxelCollider.Step(world, ref _overworldBodies[i], in kInput, stratigraphy);
        }
        else
        {
            ref RadialBodyState rBody = ref _radialBodies[i];
            float rForce = Vector3.Dot(potentialForce, rBody.Right);
            float fForce = Vector3.Dot(potentialForce, rBody.Forward);
            Vector2 potTangent = new(rForce, fForce);
            if (potTangent.LengthSquared() > 1e-5f) potTangent = Vector2.Normalize(potTangent);
            else
            {
                Vector3 toGoal = nav.GoalPosition - prevPos;
                potTangent = new Vector2(Vector3.Dot(toGoal, rBody.Right), Vector3.Dot(toGoal, rBody.Forward));
                potTangent = potTangent.LengthSquared() > 1e-5f ? Vector2.Normalize(potTangent) : Vector2.UnitY;
            }

            Vector2 learnedTangent = new(learnedIntent.MoveX, learnedIntent.MoveZ);
            if (learnedTangent.LengthSquared() > 1e-5f) learnedTangent = Vector2.Normalize(learnedTangent);
            else learnedTangent = potTangent;

            Vector2 combined = potTangent * (1.0f - blend) + learnedTangent * blend;
            moveDir = combined.LengthSquared() > 1e-5f ? Vector2.Normalize(combined) : potTangent;
            worldMoveDir = Vector3.Normalize(rBody.Right * moveDir.X + rBody.Forward * moveDir.Y);

            bool wantJump = (prevWall && prevGrounded && _stuckTicks[i] < 45)
                || prevFluid
                || (_stuckTicks[i] > 20 && (_stuckTicks[i] % 25) == 0);

            var rInput = new RadialInput(moveDir, jump: wantJump, moveSpeed: evo.MoveSpeedMetersPerSec);
            if (hollowConfig.InnerRadius > 1.0f)
            {
                if (hasPlanetoids)
                {
                    RadialGravityCollider.StepSmooth(world, in hollowConfig, in planetoids, ref rBody, in rInput);
                }
                else
                {
                    RadialGravityCollider.StepSmooth(world, in hollowConfig, ref rBody, in rInput);
                }
            }
            else
            {
                RadialGravityCollider.Step(world, Vector3.Zero, ref rBody, in rInput);
            }
        }

        // 2. Measure physical traversal reward, stuck/clipping penalties, and waypoint progression
        Vector3 newPos = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].Position
            : _radialBodies[i].Position;
        bool nowInFluid = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].InFluid
            : _radialBodies[i].IsInWater;
        bool nowHitWall = _dimension == GlitchPatrolDimension.TestSeed
            ? (_overworldBodies[i].HitWallX || _overworldBodies[i].HitWallZ)
            : _radialBodies[i].HitWall;
        bool nowGrounded = _dimension == GlitchPatrolDimension.TestSeed
            ? _overworldBodies[i].IsGrounded
            : _radialBodies[i].IsGrounded;

        bool finitePos = float.IsFinite(newPos.X) && float.IsFinite(newPos.Y) && float.IsFinite(newPos.Z);
        float stepDist = finitePos ? Vector3.Distance(prevPos, newPos) : 0.0f;
        if (!finitePos || stepDist > 12.0f) stepDist = 0.0f;

        _totalDistances[i] += stepDist;
        _walkPhases[i] += stepDist * 2.4f;
        _lastPositions[i] = newPos;

        // Reward forward terrain traversal & hazard avoidance; penalize fluid/wall/fall
        float forwardAlignment = stepDist > 0.001f
            ? MathF.Max(0.0f, Vector3.Dot(Vector3.Normalize(newPos - prevPos), Vector3.Normalize(nav.GoalPosition - prevPos + new Vector3(1e-4f, 0f, 0f))))
            : 0.0f;
        evo.TraversalRewardAccum += stepDist * (0.65f + 0.55f * forwardAlignment);
        if (!nowInFluid && !nowHitWall && nowGrounded)
        {
            evo.HazardAvoidanceAccum += 0.02f;
        }
        if (nowInFluid) evo.PenaltyAccum += 0.05f;
        if (nowHitWall) evo.PenaltyAccum += 0.02f;

        // Stuck check every 10 ticks
        if ((microTickIndex % 10UL) == 0UL)
        {
            float anchorDist = finitePos ? Vector3.Distance(newPos, _stuckAnchors[i]) : 0.0f;
            if (anchorDist < 0.22f)
            {
                _stuckTicks[i] += 10;
                evo.PenaltyAccum += 0.18f;
                if (_stuckTicks[i] == 40 || _stuckTicks[i] == 80)
                {
                    evo.CurlSign = -evo.CurlSign;
                }
            }
            else
            {
                _stuckTicks[i] = 0;
                _stuckAnchors[i] = newPos;
            }
        }

        // Waypoint advance
        float goalDistSq = Vector3.DistanceSquared(nav.GoalPosition, newPos);
        if (goalDistSq < 9.0f || _stuckTicks[i] >= 150)
        {
            if (goalDistSq < 9.0f) evo.TraversalRewardAccum += 2.0f;
            _stuckTicks[i] = 0;
            _stuckAnchors[i] = newPos;
            _waypointIndices[i] = (_waypointIndices[i] + 1) % WaypointsPerBot;
            nav.GoalPosition = _waypoints[i * WaypointsPerBot + _waypointIndices[i]];
        }

        evo.FitnessScore = evo.TraversalRewardAccum + evo.HazardAvoidanceAccum - evo.PenaltyAccum;

        // 3. Multi-horizon somatic tracking + online policy distillation (0B GC)
        float speedNorm = Math.Clamp(vel.Length() / 6.0f, 0.0f, 1.0f);
        _sliders[i] = new BotSomaticSliders
        {
            Flow = _stuckTicks[i] > 30 ? -0.8f : Math.Clamp(speedNorm * 2.0f - 1.0f, -1.0f, 1.0f),
            Safety = nowInFluid ? -0.6f : 0.8f,
            Novelty = Math.Clamp(stepDist * 10.0f, -0.3f, 0.9f),
            Energy = 0.75f,
            Openness = nowHitWall ? -0.4f : 0.65f
        };

        int bx = (int)MathF.Floor(newPos.X);
        int by = (int)MathF.Floor(newPos.Y);
        int bz = (int)MathF.Floor(newPos.Z);
        var hSnap = new BotHorizonSnapshot
        {
            TickIndex = microTickIndex,
            Position = newPos,
            Discomfort = _sliders[i].ComputeDiscomfort(),
            Flow = _sliders[i].Flow,
            Safety = _sliders[i].Safety,
            Novelty = _sliders[i].Novelty,
            Energy = _sliders[i].Energy,
            Openness = _sliders[i].Openness,
            MaterialUnderFeet = (ushort)world.GetVoxel(bx, by - 1, bz).Material,
            ActiveGoalId = (byte)_somaticPolicies[i].ActiveGoal
        };
        _horizons[i].RecordTick(in hSnap, out _triggers[i]);

        var load = new AllostaticLoadVector
        {
            CircadianLoad01 = 0.1f,
            MetabolicLoad01 = 0.1f,
            FatigueLoad01 = 0.1f,
            NociceptiveLoad01 = nowInFluid ? 0.6f : (stuckNorm * 0.5f),
            PharmacokineticLoad01 = 0.0f,
            CognitiveLoad01 = Math.Clamp(_sliders[i].ComputeDiscomfort(), 0.0f, 1.0f)
        };

        _somaticPolicies[i].EvaluateAndAdapt(
            microTickIndex,
            newPos,
            ref _sliders[i],
            in _horizons[i],
            in _triggers[i],
            in load,
            fluxBus: null,
            ref _policies[i],
            heat01: obs.HeatDamageSlider,
            pressure01: stuckNorm);

        if (((microTickIndex + (ulong)i) % 15UL) == 0UL)
        {
            // Distill from successful traversal or active escape tangent
            Vector2 teacherMove = _stuckTicks[i] >= 30
                ? new Vector2(-moveDir.Y * evo.CurlSign, moveDir.X * evo.CurlSign)
                : moveDir;
            var teacherIntent = new NeuroActionIntent
            {
                MoveX = Math.Clamp(teacherMove.X, -1.0f, 1.0f),
                MoveZ = Math.Clamp(teacherMove.Y, -1.0f, 1.0f),
                SeekFoodWeight = 0.15f,
                FleeHazardWeight = nowInFluid ? 0.90f : 0.25f,
                ManipulateObjectWeight = _stuckTicks[i] >= 30 ? 0.80f : 0.35f,
                SocializeOrTeachWeight = 0.30f
            };
            float lr = stepDist > 0.03f ? 0.035f : 0.06f;
            _policies[i].ObserveDemonstration(in obs, in teacherIntent, lr);
            evo.PolicyBlendWeight01 = Math.Clamp(0.15f + (_policies[i].ObservedSamples / 300.0f) * 0.50f, 0.15f, 0.65f);
        }

        // 4. Core geometry, fluid overlap, and stuck/clipping anomaly checks (0B GC)
        DetectCoreAnomalies(i, microTickIndex, world, stratigraphy, in hollowConfig, newPos, worldMoveDir, finitePos);
    }

    private void DetectCoreAnomalies(
        int botIndex,
        ulong tick,
        VoxelWorld world,
        GeologicalStratigraphyGenerator? stratigraphy,
        in HollowSphereConfig hollowConfig,
        in Vector3 pos,
        in Vector3 lookDir,
        bool finitePos)
    {
        if (!finitePos)
        {
            TryRecordAnomaly(tick, botIndex, GlitchAnomalyKind.StuckOrClipping, Vector3.Zero, Vector3.UnitZ, 1.0f, 999);
            return;
        }

        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y + 0.15f);
        int bz = (int)MathF.Floor(pos.Z);

        // A. Clipping or sustained stuck check
        bool clippedSolid = false;
        if (_dimension == GlitchPatrolDimension.TestSeed)
        {
            Voxel foot = world.GetVoxel(bx, by, bz);
            Voxel head = world.GetVoxel(bx, by + 1, bz);
            clippedSolid = (foot.IsSolid && head.IsSolid) || pos.Y < -64.0f;
        }
        else
        {
            Voxel foot = world.GetVoxel(bx, by, bz);
            Vector3 up = _radialBodies[botIndex].Up;
            int hx = (int)MathF.Floor(pos.X + up.X * 1.1f);
            int hy = (int)MathF.Floor(pos.Y + up.Y * 1.1f);
            int hz = (int)MathF.Floor(pos.Z + up.Z * 1.1f);
            Voxel head = world.GetVoxel(hx, hy, hz);
            float distFromCenter = Vector3.Distance(pos, hollowConfig.SphereCenter);
            bool fellOutsideShell = hollowConfig.EffectiveOuterRadius > 1.0f && distFromCenter > (hollowConfig.EffectiveOuterRadius + 16.0f);
            clippedSolid = (foot.IsSolid && head.IsSolid) || fellOutsideShell;
        }

        if (clippedSolid || _stuckTicks[botIndex] >= 90)
        {
            if (TryRecordAnomaly(
                tick,
                botIndex,
                GlitchAnomalyKind.StuckOrClipping,
                pos,
                lookDir,
                clippedSolid ? 0.95f : 0.70f,
                clippedSolid ? -1 : _stuckTicks[botIndex]))
            {
                _lastAnomalyKind[botIndex] = GlitchAnomalyKind.StuckOrClipping;
                _evolution[botIndex].PenaltyAccum += 1.0f;
            }
        }

        // B. Terrain tear / missing neighbor chunk seam check (every 15 ticks per bot)
        if (((tick + (ulong)botIndex) % 15UL) == 0UL)
        {
            ChunkCoord curCoord = VoxelWorld.WorldToChunk(bx, by, bz, out int lx, out int ly, out int lz);
            if (world.TryGetChunk(curCoord, out VoxelChunk? curChunk))
            {
                int edgeDx = lx <= 1 ? -1 : (lx >= VoxelChunk.SizeX - 2 ? 1 : 0);
                int edgeDz = lz <= 1 ? -1 : (lz >= VoxelChunk.SizeZ - 2 ? 1 : 0);
                if (edgeDx != 0 || edgeDz != 0)
                {
                    ChunkCoord neighborCoord = curCoord.Step(edgeDx, 0, edgeDz);
                    if (!world.TryGetChunk(neighborCoord, out VoxelChunk? neighborChunk))
                    {
                        if (TryRecordAnomaly(tick, botIndex, GlitchAnomalyKind.TerrainTearOrGap, pos, lookDir, 0.80f, 1))
                        {
                            _lastAnomalyKind[botIndex] = GlitchAnomalyKind.TerrainTearOrGap;
                        }
                    }
                    else if (_dimension == GlitchPatrolDimension.TestSeed && stratigraphy != null)
                    {
                        int nx = edgeDx > 0 ? bx + 1 : (edgeDx < 0 ? bx - 1 : bx);
                        int nz = edgeDz > 0 ? bz + 1 : (edgeDz < 0 ? bz - 1 : bz);
                        int expectedSurf = stratigraphy.GetSurfaceElevation(nx, nz);
                        bool hasAnySolidNearSurface = false;
                        for (int sy = expectedSurf - 4; sy <= expectedSurf + 2; sy++)
                        {
                            if (world.GetVoxel(nx, sy, nz).IsSolid)
                            {
                                hasAnySolidNearSurface = true;
                                break;
                            }
                        }

                        if (!hasAnySolidNearSurface && neighborChunk.GetVoxel(nx & 15, Math.Clamp(expectedSurf & 15, 0, 15), nz & 15).IsAir)
                        {
                            if (TryRecordAnomaly(tick, botIndex, GlitchAnomalyKind.TerrainTearOrGap, new Vector3(nx + 0.5f, expectedSurf + 0.5f, nz + 0.5f), lookDir, 0.75f, 2))
                            {
                                _lastAnomalyKind[botIndex] = GlitchAnomalyKind.TerrainTearOrGap;
                            }
                        }
                    }
                }
            }
        }

        // C. Fluid-solid / fluid-disc overlap check (every 20 ticks per bot)
        if (((tick + (ulong)(botIndex * 3)) % 20UL) == 0UL)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dz = -2; dz <= 2; dz += 2)
                {
                    for (int dx = -2; dx <= 2; dx += 2)
                    {
                        Voxel v = world.GetVoxel(bx + dx, by + dy, bz + dz);
                        if (v.IsSolid && v.FluidVolume > 0)
                        {
                            if (TryRecordAnomaly(
                                tick,
                                botIndex,
                                GlitchAnomalyKind.FluidDiscOverlap,
                                new Vector3(bx + dx + 0.5f, by + dy + 0.5f, bz + dz + 0.5f),
                                lookDir,
                                0.78f,
                                v.FluidVolume))
                            {
                                _lastAnomalyKind[botIndex] = GlitchAnomalyKind.FluidDiscOverlap;
                            }
                            return;
                        }
                    }
                }
            }
        }
    }

    private void EvolveSquadPolicies(ulong tick)
    {
        if (_activeBotCount < 2) return;

        int leaderIdx = 0;
        float bestFitness = _evolution[0].FitnessScore;
        for (int i = 1; i < _activeBotCount; i++)
        {
            if (_evolution[i].FitnessScore > bestFitness)
            {
                bestFitness = _evolution[i].FitnessScore;
                leaderIdx = i;
            }
        }

        ref readonly DistilledPolicyWeights leaderPolicy = ref _policies[leaderIdx];
        ref readonly SimBotPotentialNavigator leaderNav = ref _navigators[leaderIdx];

        for (int i = 0; i < _activeBotCount; i++)
        {
            if (i == leaderIdx) continue;
            if (bestFitness - _evolution[i].FitnessScore < 2.0f) continue;

            BlendPolicyWeights(ref _policies[i], in leaderPolicy, _worldSeed ^ tick ^ (ulong)i);
            _navigators[i].AttractiveGain = Math.Clamp(_navigators[i].AttractiveGain * 0.75f + leaderNav.AttractiveGain * 0.25f, 0.5f, 2.5f);
            _navigators[i].RepulsiveGain = Math.Clamp(_navigators[i].RepulsiveGain * 0.75f + leaderNav.RepulsiveGain * 0.25f, 1.0f, 5.0f);
            _navigators[i].HazardGain = Math.Clamp(_navigators[i].HazardGain * 0.75f + leaderNav.HazardGain * 0.25f, 2.0f, 8.0f);
            _navigators[i].CurlGain = Math.Clamp(_navigators[i].CurlGain * 0.75f + leaderNav.CurlGain * 0.25f, 0.3f, 2.0f);
            _evolution[i].Generation++;
        }
    }

    private static unsafe void BlendPolicyWeights(
        ref DistilledPolicyWeights student,
        in DistilledPolicyWeights teacher,
        ulong seed)
    {
        for (int o = 0; o < DistilledPolicyWeights.OutputCount; o++)
        {
            float jitter = (DeterministicUnit(seed, (ulong)(o + 100)) - 0.5f) * 0.04f;
            student.Biases[o] = Math.Clamp(student.Biases[o] * 0.75f + teacher.Biases[o] * 0.25f + jitter, -4.0f, 4.0f);
        }
        for (int w = 0; w < DistilledPolicyWeights.WeightCount; w++)
        {
            float jitter = (DeterministicUnit(seed, (ulong)w) - 0.5f) * 0.03f;
            student.Weights[w] = Math.Clamp(student.Weights[w] * 0.75f + teacher.Weights[w] * 0.25f + jitter, -4.0f, 4.0f);
        }
    }

    private bool TryRecordAnomaly(
        ulong tick,
        int botIndex,
        GlitchAnomalyKind kind,
        Vector3 position,
        Vector3 lookDirection,
        float severity01,
        int detailCode)
    {
        int kindSlot = (botIndex * 5) + (int)kind;
        ulong lastTick = _lastAnomalyTickByKind[kindSlot];
        if (lastTick > 0UL && tick >= lastTick && (tick - lastTick) < AnomalyEmitCooldownTicks)
        {
            return false;
        }
        _lastAnomalyTickByKind[kindSlot] = tick == 0UL ? 1UL : tick;

        Vector3 dir = lookDirection.LengthSquared() > 1e-6f
            ? Vector3.Normalize(lookDirection)
            : Vector3.UnitZ;

        _anomalyRing[_anomalyHead] = new GlitchAnomalyEvent
        {
            TickIndex = tick,
            BotIndex = botIndex,
            Dimension = _dimension,
            Kind = kind,
            Position = position,
            LookDirection = dir,
            Severity01 = Math.Clamp(severity01, 0.0f, 1.0f),
            DetailCode = detailCode
        };

        _anomalyHead = (_anomalyHead + 1) % MaxAnomalyRing;
        if (_anomalyCount < MaxAnomalyRing) _anomalyCount++;
        _totalAnomaliesDetected++;
        return true;
    }

    private void PublishSnapshot(ulong tick)
    {
        _snapshotWriteIdx = 1 - _snapshotWriteIdx;
        GlitchPatrolSnapshotFrame frame = _snapshotFrames[_snapshotWriteIdx];

        frame.TickIndex = tick;
        frame.WorldSeed = _worldSeed;
        frame.Dimension = _dimension;
        frame.ActiveBotCount = _activeBotCount;
        frame.AnomalyCount = _anomalyCount;
        frame.TotalAnomaliesDetected = _totalAnomaliesDetected;
        frame.Initialized = _initialized;

        float fitnessSum = 0.0f;
        uint maxGen = 1U;
        for (int i = 0; i < MaxBots; i++)
        {
            if (i >= _activeBotCount)
            {
                frame.Bots[i] = default;
                continue;
            }

            Vector3 pos, vel, up, fwd, right;
            byte grounded, inFluid;
            if (_dimension == GlitchPatrolDimension.TestSeed)
            {
                pos = _overworldBodies[i].Position;
                vel = _overworldBodies[i].Velocity;
                up = Vector3.UnitY;
                Vector3 horiz = new(vel.X, 0.0f, vel.Z);
                fwd = horiz.LengthSquared() > 1e-4f ? Vector3.Normalize(horiz) : Vector3.UnitZ;
                right = Vector3.Normalize(Vector3.Cross(up, fwd));
                grounded = _overworldBodies[i].IsGrounded ? (byte)1 : (byte)0;
                inFluid = _overworldBodies[i].InFluid ? (byte)1 : (byte)0;
            }
            else
            {
                pos = _radialBodies[i].Position;
                vel = _radialBodies[i].Velocity;
                up = _radialBodies[i].Up;
                fwd = _radialBodies[i].Forward;
                right = _radialBodies[i].Right;
                grounded = _radialBodies[i].IsGrounded ? (byte)1 : (byte)0;
                inFluid = _radialBodies[i].IsInWater ? (byte)1 : (byte)0;
            }

            fitnessSum += _evolution[i].FitnessScore;
            if (_evolution[i].Generation > maxGen) maxGen = _evolution[i].Generation;

            frame.Bots[i] = new GlitchPatrolBotSnapshotItem
            {
                BotIndex = i,
                Active = 1,
                Dimension = _dimension,
                ActiveGoal = _somaticPolicies[i].ActiveGoal,
                Position = pos,
                Velocity = vel,
                Up = up,
                Forward = fwd,
                Right = right,
                GoalPosition = _navigators[i].GoalPosition,
                WalkCyclePhase = _walkPhases[i],
                FitnessScore = _evolution[i].FitnessScore,
                Generation = _evolution[i].Generation,
                DistilledSamples = _policies[i].ObservedSamples,
                TotalDistanceMeters = _totalDistances[i],
                StuckTicks = _stuckTicks[i],
                IsGrounded = grounded,
                InFluid = inFluid,
                LastAnomalyKind = _lastAnomalyKind[i]
            };
        }

        frame.AverageFitness = _activeBotCount > 0 ? fitnessSum / _activeBotCount : 0.0f;
        frame.MaxGeneration = maxGen;

        // Copy chronological anomalies into preallocated snapshot array (0B GC)
        int start = (_anomalyHead - _anomalyCount + MaxAnomalyRing) % MaxAnomalyRing;
        for (int a = 0; a < _anomalyCount; a++)
        {
            frame.Anomalies[a] = _anomalyRing[(start + a) % MaxAnomalyRing];
        }

        _snapshotBuffer.Publish(frame);
    }

    private static SimBotPotentialNavigator CreateNavigator(Vector3 goal, int botIndex)
    {
        var nav = SimBotPotentialNavigator.CreateDefault(goal);
        nav.CurlGain = 0.75f + (botIndex % 3) * 0.15f;
        nav.HazardGain = 4.2f;
        return nav;
    }

    private static Vector3 ResolveOverworldClearSpawn(
        float x,
        float fallbackY,
        float z,
        VoxelWorld? world,
        GeologicalStratigraphyGenerator? stratigraphy)
    {
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        int baseY = stratigraphy != null ? stratigraphy.GetSurfaceElevation(ix, iz) : (int)MathF.Floor(fallbackY);

        if (world != null)
        {
            for (int dy = -6; dy <= 12; dy++)
            {
                int cy = baseY + dy;
                if (world.GetVoxel(ix, cy - 1, iz).IsSolid &&
                    world.GetVoxel(ix, cy, iz).IsAir &&
                    world.GetVoxel(ix, cy + 1, iz).IsAir)
                {
                    return new Vector3(ix + 0.5f, cy + 0.05f, iz + 0.5f);
                }
            }
        }

        return new Vector3(ix + 0.5f, baseY + 1.5f, iz + 0.5f);
    }

    private static Vector3 ResolveRadialClearSpawn(
        Vector3 approxPos,
        VoxelWorld? world,
        in HollowSphereConfig hollowConfig)
    {
        Vector3 dir = Vector3.Normalize(approxPos - hollowConfig.SphereCenter);
        if (!float.IsFinite(dir.X)) dir = -Vector3.UnitY;

        float innerR = hollowConfig.InnerRadius > 1.0f
            ? HollowSphereGenerator.EvaluateLocalInnerRadius(in hollowConfig, dir)
            : Vector3.Distance(approxPos, hollowConfig.SphereCenter);

        if (world != null && hollowConfig.InnerRadius > 1.0f)
        {
            for (float dr = 1.0f; dr <= 10.0f; dr += 1.0f)
            {
                Vector3 foot = hollowConfig.SphereCenter + dir * MathF.Max(2.0f, innerR - dr);
                Vector3 head = hollowConfig.SphereCenter + dir * MathF.Max(2.0f, innerR - dr - 1.2f);
                Voxel vf = world.GetVoxel((int)MathF.Floor(foot.X), (int)MathF.Floor(foot.Y), (int)MathF.Floor(foot.Z));
                Voxel vh = world.GetVoxel((int)MathF.Floor(head.X), (int)MathF.Floor(head.Y), (int)MathF.Floor(head.Z));
                if (!vf.IsSolid && !vh.IsSolid)
                {
                    return foot;
                }
            }
        }

        return hollowConfig.SphereCenter + dir * MathF.Max(2.0f, innerR - 2.0f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float CheckLocalMagmaProximity01(VoxelWorld world, in Vector3 pos)
    {
        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y);
        int bz = (int)MathF.Floor(pos.Z);
        for (int dy = -1; dy <= 1; dy++)
        {
            Voxel v = world.GetVoxel(bx, by + dy, bz);
            if (v.Material == Chimera.Core.Macro.Materials.MaterialId.LiquidMagma) return 1.0f;
        }
        return 0.0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float DeterministicUnit(ulong seed, ulong salt)
    {
        ulong z = seed ^ (salt * 0x9E3779B97F4A7C15UL);
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z & 0xFFFFFFUL) / (float)0x1000000UL;
    }
}
