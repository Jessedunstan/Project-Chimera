using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Core.Navigation;

/// <summary>
/// Unmanaged summary telemetry produced by an autonomous SimBot playtest run.
/// Consolidates physical traversal, kinematic grounding, seam continuity, and Teleological Anti-Beetle audits.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SimBotPlaytestReport
{
    public ulong TicksExecuted;
    public int WaypointsReached;
    public int JumpCount;
    public int FluidEscapeCount;
    public int MaxStuckTicks;
    public int ChunksVisited;
    public float TotalDistanceMeters;
    public Vector3 FinalPosition;
    public SimBotPlaytestTelemetry Telemetry;

    public readonly bool PassedAllPlaytestGates =>
        TotalDistanceMeters > 15.0f &&
        !Telemetry.HasGeometricBlindnessDefect &&
        Telemetry.TrappedHeadroomViolations == 0 &&
        !float.IsNaN(FinalPosition.X) &&
        !float.IsNaN(FinalPosition.Y) &&
        !float.IsNaN(FinalPosition.Z);
}

/// <summary>
/// Phase 11 Sprint 2: Autonomous Headless & Live SimBot Playtest Harness.
/// Drives an embodied kinematic SimBot via <see cref="SimBotPotentialNavigator"/> and swept
/// <see cref="AabbVoxelCollider"/> physics across real procedurally generated voxel worlds,
/// while continuously running Teleological Anti-Beetle normal & chunk-seam audits with 0-byte steady-state GC allocation.
/// </summary>
public sealed class SimBotPlaytestHarness
{
    private const int WaypointCount = 8;

    private KinematicBodyState _body;
    private SimBotPotentialNavigator _navigator;
    private readonly Vector3[] _waypoints = new Vector3[WaypointCount];
    private int _currentWaypointIndex;
    private int _stuckTicks;
    private int _maxStuckTicks;
    private int _waypointsReached;
    private int _jumpCount;
    private int _fluidEscapeCount;
    private int _chunksVisited;
    private int _lastChunkX = int.MinValue;
    private int _lastChunkZ = int.MinValue;
    private float _totalDistanceMeters;
    private ulong _ticksExecuted;
    private Vector3 _lastCheckPos;
    private Vector2 _stuckAnchorXZ;
    private float _curlSign = 1.0f;
    private SimBotPlaytestTelemetry _telemetry;
    private BotMultiHorizonRingBuffer _horizons;
    private BotReflectionTrigger _lastReflectionTrigger;

    public Vector3 Position => _body.Position;
    public Vector3 Velocity => _body.Velocity;
    public Vector3 CurrentGoal => _navigator.GoalPosition;
    public bool IsGrounded => _body.IsGrounded;
    public bool InFluid => _body.InFluid;
    public float FacingYawRadians { get; private set; }
    public float WalkCyclePhase { get; private set; }
    public SimBotPlaytestTelemetry Telemetry => _telemetry;
    public BotReflectionTrigger LastReflectionTrigger => _lastReflectionTrigger;

    public void GetHorizons(
        out BotHorizonSnapshot now,
        out BotHorizonSnapshot sec1Ago,
        out BotHorizonSnapshot min1Ago,
        out BotHorizonSnapshot hour1Ago) =>
        _horizons.GetHorizons(out now, out sec1Ago, out min1Ago, out hour1Ago);

    public SimBotPlaytestHarness(
        Vector3 spawnFeetPos,
        GeologicalStratigraphyGenerator? stratigraphy = null,
        float patrolRadiusMeters = 26.0f)
    {
        _body = new KinematicBodyState(
            feetPosition: spawnFeetPos,
            halfExtents: new Vector3(0.30f, 0.90f, 0.30f));
        _lastCheckPos = spawnFeetPos;
        _stuckAnchorXZ = new Vector2(spawnFeetPos.X, spawnFeetPos.Z);

        // Procedurally derive an 8-point orbital exploration circuit anchored to spawn & real terrain elevation (Law V)
        for (int i = 0; i < WaypointCount; i++)
        {
            float angle = (i / (float)WaypointCount) * MathF.PI * 2.0f;
            float r = patrolRadiusMeters * (0.75f + 0.25f * ((i & 1) == 0 ? 1.0f : 0.65f));
            float wx = spawnFeetPos.X + MathF.Cos(angle) * r;
            float wz = spawnFeetPos.Z + MathF.Sin(angle) * r;
            float wy = stratigraphy != null
                ? stratigraphy.GetSurfaceElevation((int)MathF.Floor(wx), (int)MathF.Floor(wz)) + 1.5f
                : spawnFeetPos.Y;
            _waypoints[i] = new Vector3(wx, wy, wz);
        }

        _currentWaypointIndex = 0;
        _navigator = SimBotPotentialNavigator.CreateDefault(_waypoints[0]);
    }

    /// <summary>
    /// Advances the embodied SimBot by exactly one discrete 60Hz micro-tick against <paramref name="world"/>.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, IVoxelVolume world)
    {
        _ticksExecuted++;
        Vector3 prevPos = _body.Position;

        // 1. Evaluate continuous potential steering force F_total = F_att + F_rep + F_hazard + F_circ
        Vector3 force = SimBotPotentialNavigator.ComputeSteeringForce(in _navigator, in _body.Position, world, _curlSign);
        Vector2 moveDir = new(force.X, force.Z);
        float horizLenSq = moveDir.LengthSquared();
        if (horizLenSq > 1e-5f)
        {
            float invLen = 1.0f / MathF.Sqrt(horizLenSq);
            moveDir *= invLen;
            FacingYawRadians = MathF.Atan2(moveDir.X, moveDir.Y);
        }
        else
        {
            // Fallback direct bearing toward active waypoint if balanced at saddle point
            Vector2 toGoal = new(_navigator.GoalPosition.X - _body.Position.X, _navigator.GoalPosition.Z - _body.Position.Z);
            float gLenSq = toGoal.LengthSquared();
            if (gLenSq > 1e-4f)
            {
                moveDir = toGoal / MathF.Sqrt(gLenSq);
                FacingYawRadians = MathF.Atan2(moveDir.X, moveDir.Y);
            }
        }

        // 2. Embodied obstacle & fluid reflex (authentic jump/swim via swept AABB physics, zero teleportation)
        bool hitWall = _body.HitWallX || _body.HitWallZ;
        bool needFluidSwim = _body.InFluid;
        bool wantJump = (hitWall && _body.IsGrounded && _stuckTicks < 40) || needFluidSwim || (_stuckTicks > 25 && (_stuckTicks % 30 == 0));

        if (wantJump && _body.IsGrounded) _jumpCount++;
        if (needFluidSwim) _fluidEscapeCount++;

        var input = new KinematicInput(
            moveDirection: moveDir,
            jump: wantJump,
            dive: false,
            moveSpeed: 4.8f);

        AabbVoxelCollider.Step(world, ref _body, in input);

        // 3. Accumulate physical traversal telemetry & gait phase
        float stepDist = Vector3.Distance(prevPos, _body.Position);
        _totalDistanceMeters += stepDist;
        WalkCyclePhase += stepDist * 2.4f;

        int cx = (int)MathF.Floor(_body.Position.X / VoxelChunk.SizeX);
        int cz = (int)MathF.Floor(_body.Position.Z / VoxelChunk.SizeZ);
        if (cx != _lastChunkX || cz != _lastChunkZ)
        {
            _lastChunkX = cx;
            _lastChunkZ = cz;
            _chunksVisited++;
        }

        // 4. Verify 2-block open-air headroom clearance (catches trapped-inside-solid-rock spawns)
        if ((microTickIndex % 30UL) == 0UL)
        {
            int bx = (int)MathF.Floor(_body.Position.X);
            int by = (int)MathF.Floor(_body.Position.Y + 0.15f);
            int bz = (int)MathF.Floor(_body.Position.Z);
            Voxel footCell = world.GetVoxel(bx, by, bz);
            Voxel headCell = world.GetVoxel(bx, by + 1, bz);
            if (footCell.IsSolid && headCell.IsSolid)
            {
                _telemetry.RecordTrappedHeadroom();
            }
        }

        // 5. Stuck watchdog & waypoint progression (tracks horizontal XZ progress so jumping in place at a cliff still counts as stuck)
        if ((microTickIndex % 10UL) == 0UL)
        {
            Vector2 posXZ = new(_body.Position.X, _body.Position.Z);
            float horizProgress = Vector2.Distance(posXZ, _stuckAnchorXZ);
            if (horizProgress < 0.25f)
            {
                _stuckTicks += 10;
                if (_stuckTicks > _maxStuckTicks) _maxStuckTicks = _stuckTicks;
                if (_stuckTicks == 40 || _stuckTicks == 80)
                {
                    _curlSign = -_curlSign;
                }
            }
            else
            {
                _stuckTicks = 0;
                _stuckAnchorXZ = posXZ;
            }
            _lastCheckPos = _body.Position;
        }

        float dxGoal = _navigator.GoalPosition.X - _body.Position.X;
        float dzGoal = _navigator.GoalPosition.Z - _body.Position.Z;
        bool reachedWaypoint = (dxGoal * dxGoal + dzGoal * dzGoal) < (2.5f * 2.5f);
        bool skipBlockedWaypoint = _stuckTicks >= 120;

        if (reachedWaypoint || skipBlockedWaypoint)
        {
            if (reachedWaypoint) _waypointsReached++;
            _stuckTicks = 0;
            _curlSign = 1.0f;
            _stuckAnchorXZ = new Vector2(_body.Position.X, _body.Position.Z);
            _currentWaypointIndex = (_currentWaypointIndex + 1) % WaypointCount;
            _navigator.GoalPosition = _waypoints[_currentWaypointIndex];
        }

        // 6. Update 1s/1m/1h multi-horizon somatic ring buffer (0-byte GC)
        float speedNorm = Math.Clamp(_body.Velocity.Length() / 6.0f, 0.0f, 1.0f);
        var sliders = new BotSomaticSliders
        {
            Flow = _stuckTicks > 30 ? -0.8f : Math.Clamp(speedNorm * 2.0f - 1.0f, -1.0f, 1.0f),
            Safety = _body.InFluid ? -0.5f : 0.8f,
            Novelty = _waypointsReached > 0 ? 0.5f : 0.1f,
            Energy = 0.7f,
            Openness = (_body.HitWallX || _body.HitWallZ) ? -0.4f : 0.6f
        };
        int hbx = (int)MathF.Floor(_body.Position.X);
        int hby = (int)MathF.Floor(_body.Position.Y - 0.1f);
        int hbz = (int)MathF.Floor(_body.Position.Z);
        var hSnap = new BotHorizonSnapshot
        {
            TickIndex = microTickIndex,
            Position = _body.Position,
            Discomfort = sliders.ComputeDiscomfort(),
            Flow = sliders.Flow,
            Safety = sliders.Safety,
            Novelty = sliders.Novelty,
            Energy = sliders.Energy,
            Openness = sliders.Openness,
            MaterialUnderFeet = (ushort)world.GetVoxel(hbx, hby, hbz).Material,
            ActiveGoalId = 1
        };
        _horizons.RecordTick(in hSnap, out _lastReflectionTrigger);
    }

    /// <summary>
    /// Runs the Teleological Anti-Beetle Geometric & Chunk-Seam Audit across a set of Dual-Contoured meshes.
    /// Samples all vertex normals (targeting N >= 1,000) and verifies active adjacent chunks emit bridging triangles across seams.
    /// </summary>
    public void AuditMeshesTeleologically(List<ChunkMeshData> meshes, VoxelWorld world)
    {
        for (int m = 0; m < meshes.Count; m++)
        {
            ChunkMeshData mesh = meshes[m];
            ReadOnlySpan<Vector3> normals = mesh.NormalsSpan;
            for (int i = 0; i < normals.Length; i++)
            {
                _telemetry.RecordSurfaceNormal(in normals[i]);
            }

            // Seam continuity audit: if this chunk and its +X neighbor both contain solid boundary voxels at x=15 / x=0
            // with an air interface (surface terrain), verify at least one triangle bridges x=16.
            if (mesh.IndexCount > 0 && world.TryGetChunk(mesh.Coord.Step(1, 0, 0), out VoxelChunk? posXChunk) &&
                world.TryGetChunk(mesh.Coord, out VoxelChunk? curChunk))
            {
                bool hasSharedSurfaceSeamX = false;
                for (int z = 2; z < 14 && !hasSharedSurfaceSeamX; z += 2)
                {
                    for (int y = 1; y < 14; y++)
                    {
                        if (curChunk.GetVoxel(15, y, z).IsSolid && curChunk.GetVoxel(15, y + 1, z).IsAir &&
                            posXChunk.GetVoxel(0, y, z).IsSolid && posXChunk.GetVoxel(0, y + 1, z).IsAir)
                        {
                            hasSharedSurfaceSeamX = true;
                            break;
                        }
                    }
                }

                if (hasSharedSurfaceSeamX)
                {
                    bool foundBridgeX = false;
                    ReadOnlySpan<int> indices = mesh.IndicesSpan;
                    ReadOnlySpan<Vector3> verts = mesh.VerticesSpan;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        Vector3 v0 = verts[indices[i]];
                        Vector3 v1 = verts[indices[i + 1]];
                        Vector3 v2 = verts[indices[i + 2]];
                        if (MathF.Min(v0.X, MathF.Min(v1.X, v2.X)) < 16.0f &&
                            MathF.Max(v0.X, MathF.Max(v1.X, v2.X)) >= 16.0f)
                        {
                            foundBridgeX = true;
                            break;
                        }
                    }

                    if (!foundBridgeX)
                    {
                        _telemetry.RecordSeamViolation();
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SimBotPlaytestReport BuildReport() => new()
    {
        TicksExecuted = _ticksExecuted,
        WaypointsReached = _waypointsReached,
        JumpCount = _jumpCount,
        FluidEscapeCount = _fluidEscapeCount,
        MaxStuckTicks = _maxStuckTicks,
        ChunksVisited = _chunksVisited,
        TotalDistanceMeters = _totalDistanceMeters,
        FinalPosition = _body.Position,
        Telemetry = _telemetry
    };
}
