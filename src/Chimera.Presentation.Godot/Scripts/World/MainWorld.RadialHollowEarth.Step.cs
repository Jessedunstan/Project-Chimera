using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;


/// <summary>
/// Simulation tick, chunk streaming, snapshot copy, fluid sampling, and hero physics step helpers for Radial Hollow Earth.
/// </summary>
public partial class MainWorld
{
    private readonly HollowSphereErosionWorkspace _radialErosionWorkspace = new();
    private readonly HollowSphereErosionWorkspace _overworldErosionWorkspace = new();
    private HollowErosionStepReceipt _lastRadialErosionReceipt;
    private ulong _radialLastCarveGrassDirtyTick;
    private int _radialCarvedSinceGrassDirty;
    private bool _radialCarveGrassPending;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct RadialDragonSunVisualState
    {
        public float SunTimeSec;
        public float SolarPulse01;
        public float SeedPhaseRad;
        public float SunspotDrift;
        public float PlayerProximity01;
        public float FlareReach;
        public float FlareActivity01;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct RadialLowlandMistSnapshotState
    {
        public float MistTimeSec;
        public float SunPulse01;
        public SVector4 Ring0;
        public SVector4 Ring1;
        public SVector4 Ring2;
        public SVector4 Ring3;
        public SVector4 Meta0;
        public SVector4 Meta1;
        public SVector4 Meta2;
        public SVector4 Meta3;
    }

    private static readonly StringName UniformSunTimeSec = new("u_sun_time_sec");
    private static readonly StringName UniformSunPulse = new("u_sun_pulse");
    private static readonly StringName UniformSunSeedPhase = new("u_sun_seed_phase");
    private static readonly StringName UniformSunspotDrift = new("u_sunspot_drift");
    private static readonly StringName UniformPlayerProximity = new("u_player_proximity");
    private static readonly StringName UniformFlareReach = new("u_flare_reach");
    private static readonly StringName UniformFlareActivity = new("u_flare_activity");
    private static readonly StringName UniformSunCoreRadius = new("u_sun_core_radius");
    private static readonly StringName UniformMistTimeSec = new("u_mist_time_sec");
    private static readonly StringName UniformShockwaveRing0 = new("u_shockwave_ring0");
    private static readonly StringName UniformShockwaveRing1 = new("u_shockwave_ring1");
    private static readonly StringName UniformShockwaveRing2 = new("u_shockwave_ring2");
    private static readonly StringName UniformShockwaveRing3 = new("u_shockwave_ring3");
    private static readonly StringName UniformShockwaveMeta0 = new("u_shockwave_meta0");
    private static readonly StringName UniformShockwaveMeta1 = new("u_shockwave_meta1");
    private static readonly StringName UniformShockwaveMeta2 = new("u_shockwave_meta2");
    private static readonly StringName UniformShockwaveMeta3 = new("u_shockwave_meta3");

    private LowlandMistShockwaveEngine? _radialLowlandMistEngine;
    private bool _mistPrevWasGrounded;
    private RadialDragonSunVisualState _radialSunVisualWorker;
    private RadialDragonSunVisualState _radialSunVisualSnapshot;
    private RadialLowlandMistSnapshotState _radialMistShockwaveWorker;
    private RadialLowlandMistSnapshotState _radialMistShockwaveSnapshot;

    private ulong _radialDragonSunCoreUpgradedInstanceId;
    private ShaderMaterial? _radialDragonSunPhotosphereMat;
    private MeshInstance3D? _radialDragonSunFlaresMesh;
    private ShaderMaterial? _radialDragonSunFlareMat;
    private ulong _radialDragonSunFlareBuiltSeed;
    private float _radialDragonSunFlareBuiltRadius;

    private readonly MeshInstance3D?[] _radialLowlandMistQuadrants = new MeshInstance3D?[RadialShellQuadrantCount];
    private readonly GVector3[] _radialLowlandMistQuadCenters = new GVector3[RadialShellQuadrantCount];
    private readonly float[] _radialLowlandMistQuadRadii = new float[RadialShellQuadrantCount];
    private ShaderMaterial? _radialLowlandMistMaterial;
    private ulong _radialLowlandMistBuiltSeed;
    private float _radialLowlandMistBuiltInnerR;
    private ulong _radialLowlandMistBuiltRootId;

    private static void SeedRadialHollowEarthSprings(in HollowSphereConfig config, RadialFluidSimulator fluidSim)
    {
        ReadOnlySpan<SVector3> springDirs =
        [
            SVector3.Normalize(new SVector3(0.02f, -1.0f, 0.015f)),
            SVector3.Normalize(new SVector3(1.0f, 0.02f, -0.02f)),
            SVector3.Normalize(new SVector3(-0.02f, 1.0f, 0.02f))
        ];

        for (int s = 0; s < springDirs.Length; s++)
        {
            SVector3 dir = springDirs[s];
            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            SVector3 pos = config.SphereCenter + (dir * MathF.Max(2.0f, innerR - 1.5f));
            int cx = (int)MathF.Floor(pos.X);
            int cy = (int)MathF.Floor(pos.Y);
            int cz = (int)MathF.Floor(pos.Z);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    fluidSim.AddWater(cx + dx, cy, cz + dz, depth: 6);
                }
            }
        }
    }

    private int StreamRadialChunksAroundUnsafe(SVector3 centerPos, int chunkRadius, int maxCarves, SVector3 velocity = default)
    {
        if (_radialHollowLoop == null || !_radialHollowLoop.World.StreamsChunks) return 0;

        VoxelWorld world = _radialHollowLoop.World;
        ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(centerPos.X),
            (int)MathF.Floor(centerPos.Y),
            (int)MathF.Floor(centerPos.Z),
            out _, out _, out _);

        int effectiveTangRadius = Math.Clamp(chunkRadius, 2, 12);
        if (maxCarves < int.MaxValue &&
            _radialStreamRingComplete &&
            centerChunk.Equals(_radialLastStreamCenterChunk) &&
            _radialLastStreamRadius == effectiveTangRadius)
        {
            return 0;
        }

        long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        bool velocityShiftedWhileCarving = !_radialStreamRingComplete &&
            SVector3.DistanceSquared(velocity, _radialLastStreamVelocity) > 64.0f &&
            (nowTicks - _radialLastVelocityPlannerTicks) >= System.Diagnostics.Stopwatch.Frequency;
        if (!centerChunk.Equals(_radialLastStreamCenterChunk) ||
            _radialLastStreamRadius != effectiveTangRadius ||
            velocityShiftedWhileCarving)
        {
            var cfg = effectiveTangRadius == s_radialSurfaceStreamConfig.TangentialRadiusChunks
                ? s_radialSurfaceStreamConfig
                : new RadialSurfaceStreamConfig(
                    tangentialRadiusChunks: effectiveTangRadius,
                    surfaceDepthChunks: s_radialSurfaceStreamConfig.SurfaceDepthChunks,
                    undergroundDepthExpandChunks: s_radialSurfaceStreamConfig.UndergroundDepthExpandChunks,
                    undergroundEntryDepthMeters: s_radialSurfaceStreamConfig.UndergroundEntryDepthMeters,
                    maxChunks: _radialPlannedChunksScratch.Length);
            FindNearestPlanetoidRetentionBounds(centerPos, out SVector3 pCenter, out float pKeepR);
            bool hasActivePlanetoid = pKeepR > 0.0f;
            _radialPlannedChunkCount = _radialSurfacePlanner.CollectPrioritizedSurfaceChunks(
                in _radialHollowConfig,
                centerPos,
                _radialPlannedChunksScratch,
                in cfg,
                hasActivePlanetoid: hasActivePlanetoid,
                planetoidCenter: pCenter,
                planetoidRetentionRadius: pKeepR,
                velocity: velocity);
            _radialLastStreamCenterChunk = centerChunk;
            _radialLastStreamRadius = effectiveTangRadius;
            _radialLastStreamVelocity = velocity;
            _radialLastVelocityPlannerTicks = nowTicks;
            _radialStreamRingComplete = false;
        }

        if (maxCarves == int.MaxValue)
        {
            _radialBatchCarveCoordsScratch.Clear();
            _radialBatchCarveChunksScratch.Clear();
            for (int i = 0; i < _radialPlannedChunkCount; i++)
            {
                ChunkCoord target = _radialPlannedChunksScratch[i];
                if (!world.TryGetChunk(target, out _))
                {
                    _radialBatchCarveCoordsScratch.Add(target);
                    _radialBatchCarveChunksScratch.Add(world.RentDetachedChunk(target));
                }
            }

            int batchCount = _radialBatchCarveChunksScratch.Count;
            if (batchCount > 1)
            {
                HollowSphereConfig cfgLocal = _radialHollowConfig;
                FloatingPlanetoidField fieldLocal = _radialPlanetoidField;
                Parallel.For(0, batchCount, i =>
                {
                    fieldLocal.CarveDetachedChunkWithPlanetoids(_radialBatchCarveChunksScratch[i], in cfgLocal);
                });
            }
            else if (batchCount == 1)
            {
                _radialPlanetoidField.CarveDetachedChunkWithPlanetoids(_radialBatchCarveChunksScratch[0], in _radialHollowConfig);
            }

            for (int i = 0; i < batchCount; i++)
            {
                VoxelChunk carvedChunk = _radialBatchCarveChunksScratch[i];
                world.InsertGeneratedChunkRaw(carvedChunk, markIsosurfaceFaceNeighborsDirty: true);
                TrackRadialLoadedChunkUnsafe(carvedChunk.Coord);
            }
            _radialBatchCarveCoordsScratch.Clear();
            _radialBatchCarveChunksScratch.Clear();

            if (effectiveTangRadius >= RadialActiveStreamChunkRadius)
            {
                _radialStreamRingComplete = true;
            }
            return batchCount;
        }

        EnsureRadialChunkGenPool(world);
        bool allLoadedOrQueued = true;
        for (int i = 0; i < _radialPlannedChunkCount; i++)
        {
            ChunkCoord target = _radialPlannedChunksScratch[i];
            if (world.TryGetChunk(target, out _) || _radialChunkGenPool!.Contains(target))
            {
                continue;
            }
            if (!_radialChunkGenPool.TrySubmit(target))
            {
                allLoadedOrQueued = false;
                break;
            }
        }

        int carved = 0;
        _radialStreamWatch.Restart();
        while (carved < maxCarves && _radialChunkGenPool!.TryTakeNext(out VoxelChunk finishedChunk))
        {
            world.InsertGeneratedChunkRaw(finishedChunk, markIsosurfaceFaceNeighborsDirty: true);
            TrackRadialLoadedChunkUnsafe(finishedChunk.Coord);
            carved++;
            if (_radialStreamWatch.Elapsed.TotalMilliseconds >= RadialMaxStreamCarveBudgetMs)
            {
                break;
            }
        }

        if (effectiveTangRadius >= RadialActiveStreamChunkRadius && allLoadedOrQueued && _radialChunkGenPool!.InFlightCount == 0)
        {
            _radialStreamRingComplete = true;
        }

        return carved;
    }

    private int CarveImmediateTeleportBubbleUnsafe(SVector3 centerPos, int maxCarves)
    {
        if (_radialHollowLoop == null || !_radialHollowLoop.World.StreamsChunks || maxCarves <= 0) return 0;

        VoxelWorld world = _radialHollowLoop.World;
        ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(centerPos.X),
            (int)MathF.Floor(centerPos.Y),
            (int)MathF.Floor(centerPos.Z),
            out _, out _, out _);

        _radialBatchCarveCoordsScratch.Clear();
        _radialBatchCarveChunksScratch.Clear();

        for (int dz = -1; dz <= 1 && _radialBatchCarveChunksScratch.Count < maxCarves; dz++)
        {
            for (int dy = -1; dy <= 1 && _radialBatchCarveChunksScratch.Count < maxCarves; dy++)
            {
                for (int dx = -1; dx <= 1 && _radialBatchCarveChunksScratch.Count < maxCarves; dx++)
                {
                    ChunkCoord target = centerChunk.Step(dx, dy, dz);
                    if (!world.TryGetChunk(target, out _))
                    {
                        _radialBatchCarveCoordsScratch.Add(target);
                        _radialBatchCarveChunksScratch.Add(world.RentDetachedChunk(target));
                    }
                }
            }
        }

        int batchCount = _radialBatchCarveChunksScratch.Count;
        if (batchCount > 1)
        {
            HollowSphereConfig cfgLocal = _radialHollowConfig;
            FloatingPlanetoidField fieldLocal = _radialPlanetoidField;
            Parallel.For(0, batchCount, i =>
            {
                fieldLocal.CarveDetachedChunkWithPlanetoids(_radialBatchCarveChunksScratch[i], in cfgLocal);
            });
        }
        else if (batchCount == 1)
        {
            _radialPlanetoidField.CarveDetachedChunkWithPlanetoids(_radialBatchCarveChunksScratch[0], in _radialHollowConfig);
        }

        for (int i = 0; i < batchCount; i++)
        {
            VoxelChunk carvedChunk = _radialBatchCarveChunksScratch[i];
            world.InsertGeneratedChunkRaw(carvedChunk, markIsosurfaceFaceNeighborsDirty: true);
            TrackRadialLoadedChunkUnsafe(carvedChunk.Coord);
        }

        _radialBatchCarveCoordsScratch.Clear();
        _radialBatchCarveChunksScratch.Clear();
        return batchCount;
    }

    private void EnsureRadialChunkGenPool(VoxelWorld world)
    {
        if (_radialChunkGenPool != null) return;
        int workers = Math.Clamp(System.Environment.ProcessorCount - 1, 2, 6);
        int capacity = Math.Max(64, workers * 16);
        _radialChunkGenPool = new ChunkGenerationPool(
            world,
            workers,
            capacity,
            chunk => _radialPlanetoidField.CarveDetachedChunkWithPlanetoids(chunk, in _radialHollowConfig));
    }

    /// <summary>
    /// 60Hz simulation worker hook for <c>--radial-hollow-earth</c>. Allocates 0 bytes in steady state.
    /// </summary>
    public void StepRadialHollowEarth(ulong microTick)
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized)
        {
            InitRadialHollowEarth();
        }

        RadialInput moveInput;
        bool mineReq;
        bool placeReq;
        bool strikeReq;
        bool waterReq;
        bool summonMountReq;
        bool toggleMountReq;
        bool jumpHeldReq;
        int pendingPlanetoid;
        SVector3 aimDir;
        SVector3? pendingSpawn;

        lock (_radialInputLock)
        {
            moveInput = _radialPendingMoveInput;
            mineReq = _radialQueuedMine;
            placeReq = _radialQueuedPlace;
            strikeReq = _radialQueuedStrike;
            waterReq = _radialQueuedWater;
            summonMountReq = _radialQueuedSummonMount;
            toggleMountReq = _radialQueuedToggleMount;
            jumpHeldReq = _radialPendingJumpHeld;
            pendingPlanetoid = _radialPendingPlanetoidIndex;
            aimDir = _radialQueuedAimDir;
            pendingSpawn = _radialPendingHemisphereSpawn;

            _radialQueuedMine = false;
            _radialQueuedPlace = false;
            _radialQueuedStrike = false;
            _radialQueuedWater = false;
            _radialQueuedSummonMount = false;
            _radialQueuedToggleMount = false;
            _radialPendingPlanetoidIndex = -1;
            _radialPendingHemisphereSpawn = null;
        }

        bool teleportedThisTick = false;
        int workerRemeshBatchCount = 0;
        IVoxelMesher? workerMesher = null;

        lock (_radialHollowLock)
        {
            if (_radialHollowLoop == null) return;

            if (pendingPlanetoid >= 0 && pendingPlanetoid < _radialPlanetoidField.Count)
            {
                var pEntry = _radialPlanetoidField.GetEntry(pendingPlanetoid);
                _radialPlanetoidField.ComputePlanetoidSpawnPoint(
                    _radialHollowLoop.World,
                    pendingPlanetoid,
                    SVector3.Zero,
                    out _,
                    out _,
                    out RadialBodyState pBody);
                _radialHollowLoop.SetPlayerBody(in pBody);
                _radialStreamRingComplete = false;
                _radialLastStreamRadius = -1;
                _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, pEntry.Center, pEntry.EffectiveOuterRadius + 32.0f, maxPrune: int.MaxValue);
                CarveImmediateTeleportBubbleUnsafe(_radialHollowLoop.PlayerBody.Position, maxCarves: RadialTeleportImmediateCarves);
                StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialTeleportStreamChunkRadius, maxCarves: RadialMaxStreamCarvesPerTick);
                _radialHollowMeshDirty = true;
                teleportedThisTick = true;
                _grassAndDetailDirty = true;
                _radialGrassDirty0 = true;
                _radialGrassDirty1 = true;
                _radialGrassDirty2 = true;
                _radialUnderstoryDirty = true;
                _radialCarveGrassPending = false;
                _radialCarvedSinceGrassDirty = 0;
                _radialLastCarveGrassDirtyTick = microTick;
                _lastRadialMutationPos = _radialHollowLoop.PlayerBody.Position;
                System.Threading.Interlocked.Increment(ref _radialVoxelMutationEpoch);
            }
            else if (pendingSpawn.HasValue)
            {
                SVector3 spawnPos = ComputeRadialShellSpawnPosition(in _radialHollowConfig, pendingSpawn.Value);
                var hBody = new RadialBodyState(spawnPos, _radialHollowConfig.SphereCenter, gravitySign: 1.0f)
                {
                    Velocity = SVector3.Zero
                };
                hBody.Flags |= RadialCollisionFlags.Grounded;
                _radialHollowLoop.SetPlayerBody(in hBody);
                _radialStreamRingComplete = false;
                _radialLastStreamRadius = -1;
                _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
                PruneFarRadialChunksUnsafe(spawnPos, maxPrune: int.MaxValue);
                CarveImmediateTeleportBubbleUnsafe(spawnPos, maxCarves: RadialTeleportImmediateCarves);
                StreamRadialChunksAroundUnsafe(spawnPos, RadialTeleportStreamChunkRadius, maxCarves: RadialMaxStreamCarvesPerTick);
                _radialHollowMeshDirty = true;
                teleportedThisTick = true;
                _grassAndDetailDirty = true;
                _radialGrassDirty0 = true;
                _radialGrassDirty1 = true;
                _radialGrassDirty2 = true;
                _radialUnderstoryDirty = true;
                _radialCarveGrassPending = false;
                _radialCarvedSinceGrassDirty = 0;
                _radialLastCarveGrassDirtyTick = microTick;
                _lastRadialMutationPos = spawnPos;
                System.Threading.Interlocked.Increment(ref _radialVoxelMutationEpoch);
            }

            if (summonMountReq)
            {
                _radialHollowLoop.TryCastSummonFlyingMountSpell(aimDir);
            }
            if (toggleMountReq)
            {
                _radialHollowLoop.TryMountOrDismount();
            }

            if (mineReq || strikeReq)
            {
                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, Math.Max(0, _hotbarSlots.Length - 1));
                lock (_hotbarLock)
                {
                    if (slotIdx < _hotbarSlots.Length)
                    {
                        _radialHollowLoop.SetPlayerStriker(in _hotbarSlots[slotIdx].CurrentGeometry);
                    }
                }

                if (TryProcessRadialFloraStrikeOnWorker(microTick, aimDir, out bool blockVoxelAndEntityStrike) && blockVoxelAndEntityStrike)
                {
                    mineReq = false;
                    strikeReq = false;
                }
            }

            MaterialId placeMat = ResolveRadialPlacementMaterial();
            var loopInput = new HollowEarthPlayerInput(
                moveDirection: moveInput.MoveDirection,
                jump: moveInput.Jump,
                mineRequested: mineReq,
                placeRequested: placeReq,
                strikeRequested: strikeReq,
                injectWaterRequested: waterReq,
                forceStructuralScan: false,
                useExplicitTarget: false,
                placeMaterial: placeMat,
                aimDirection: aimDir,
                moveSpeed: moveInput.MoveSpeed,
                jumpSpeed: moveInput.JumpSpeed,
                crouch: _cameraController?.IsCrouching ?? false);

            if (!_radialHollowLoop.IsRidingFlyingMount && !_radialHollowLoop.IsRidingSkyManta)
            {
                ref RadialBodyState jumpBody = ref _radialHollowLoop.PlayerBody;
                SVector3 localUp = jumpBody.Up.LengthSquared() > 1e-6f ? SVector3.Normalize(jumpBody.Up) : -SVector3.UnitY;
                float gravityAccel = RadialGravityCollider.DefaultGravityAccel;
                if (_radialHollowLoop.HasFloatingPlanetoids)
                {
                    _radialPlanetoidField.EvaluateGravity(jumpBody.Position, out _, out float pAccel, out _);
                    if (float.IsFinite(pAccel) && pAccel > 0.1f)
                    {
                        gravityAccel = pAccel;
                    }
                }

                SuperJumpStepResult sjRes = StepHeroSuperJump(
                    1.0f / 60.0f,
                    jumpHeldReq && !jumpBody.IsInWater,
                    jumpBody.IsGrounded,
                    jumpBody.Position,
                    ref jumpBody.Velocity,
                    gravityAccel,
                    moveInput.JumpSpeed,
                    useRadialGravity: true,
                    radialCenter: jumpBody.Position + localUp);

                if (sjRes.SuppressNormalJump)
                {
                    loopInput = new HollowEarthPlayerInput(
                        moveDirection: loopInput.MoveDirection,
                        jump: false,
                        mineRequested: loopInput.MineRequested,
                        placeRequested: loopInput.PlaceRequested,
                        strikeRequested: loopInput.StrikeRequested,
                        injectWaterRequested: loopInput.InjectWaterRequested,
                        forceStructuralScan: loopInput.ForceStructuralScan,
                        useExplicitTarget: loopInput.UseExplicitTarget,
                        placeMaterial: loopInput.PlaceMaterial,
                        aimDirection: loopInput.AimDirection,
                        moveSpeed: loopInput.MoveSpeed,
                        jumpSpeed: loopInput.JumpSpeed,
                        crouch: loopInput.Crouch);
                }

                if (sjRes.ShouldLaunch)
                {
                    jumpBody.Flags &= ~RadialCollisionFlags.Grounded;
                }
            }

            HollowEarthTickSummary summary = _radialHollowLoop.Tick(microTick, in loopInput);
            PublishRadialHeroPoseSnapshotUnsafe(microTick);
            StepTreePhenologyOnWorker(microTick);

            _lastRadialErosionReceipt = HollowSphereErosion.StepHollowEarthErosion(
                _radialHollowLoop.World,
                _radialHollowLoop.FluidSimulator,
                in _radialHollowConfig,
                _radialErosionWorkspace,
                microTick,
                _radialHollowLoop.PlayerBody.Position,
                dtSeconds: 1.0f / 60.0f,
                particleRadiusMeters: 0.0001f,
                maxReachesPerTick: 6);
            _fluvialSlurrySample = _radialErosionWorkspace.RepresentativeSample;
            _fluvialSlurryTelemetry = _radialErosionWorkspace.CumulativeTelemetry;

            if (summary.CaveInTriggered != 0)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.8f, 36.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.StructuralCaveIn, sourcePillarId: 1));
            }
            if (summary.MinedSuccess != 0 || summary.StrikeSuccess != 0)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.1f, 28.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.KineticShockwave, sourcePillarId: 2));
            }
            if (waterReq || _lastRadialErosionReceipt.CaveBreakthroughs > 0)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.0f, 24.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.HydrologyPressure, sourcePillarId: 3));
            }

            SVector3 activeStreamVelocity = _radialHollowLoop.IsRidingFlyingMount
                ? _radialHollowLoop.FlyingMount.Velocity
                : _radialHollowLoop.PlayerBody.Velocity;
            int newlyCarved = StreamRadialChunksAroundUnsafe(
                _radialHollowLoop.PlayerBody.Position,
                RadialActiveStreamChunkRadius,
                maxCarves: RadialMaxStreamCarvesPerTick,
                velocity: activeStreamVelocity);

            if (_radialHollowLoop.World.ChunkCount > RadialMaxChunkCountBeforePrune ||
                _radialLoadedChunks.Count > 1100)
            {
                FindNearestPlanetoidRetentionBounds(_radialHollowLoop.PlayerBody.Position, out SVector3 pCenter, out float pKeepR);
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, pCenter, pKeepR, maxPrune: 32);
            }

            int curMined = _radialHollowLoop.TotalVoxelsMined;
            int curPlaced = _radialHollowLoop.TotalVoxelsPlaced;
            int curCaveIns = _radialHollowLoop.TotalCaveInsTriggered;
            ulong coreEpoch = _radialHollowLoop.VoxelMutationEpoch;
            bool voxelMutated = mineReq || placeReq ||
                                summary.MinedSuccess != 0 || summary.PlacedSuccess != 0 || summary.CaveInTriggered != 0 ||
                                _lastRadialErosionReceipt.MutatedWorld ||
                                curMined != _radialLastTotalMined || curPlaced != _radialLastTotalPlaced || curCaveIns != _radialLastTotalCaveIns ||
                                coreEpoch != _radialLastCoreMutationEpoch;

            if (voxelMutated)
            {
                _radialLastTotalMined = curMined;
                _radialLastTotalPlaced = curPlaced;
                _radialLastTotalCaveIns = curCaveIns;
                _radialLastCoreMutationEpoch = coreEpoch;
                _radialHollowMeshDirty = true;
                _grassAndDetailDirty = true;
                _radialGrassDirty0 = true;
                _radialGrassDirty1 = true;
                _radialGrassDirty2 = true;
                _radialUnderstoryDirty = true;
                _radialCarveGrassPending = false;
                _radialCarvedSinceGrassDirty = 0;
                _radialLastCarveGrassDirtyTick = microTick;
                _lastRadialMutationPos = _radialHollowLoop.PlayerBody.Position;
                System.Threading.Interlocked.Increment(ref _radialVoxelMutationEpoch);
                RevalidateRadialFloraGroundOnWorkerUnsafe(_lastRadialMutationPos);
            }
            else if (newlyCarved > 0)
            {
                _radialHollowMeshDirty = true;
                _radialCarveGrassPending = true;
                _radialCarvedSinceGrassDirty += newlyCarved;
            }

            if (_radialCarveGrassPending)
            {
                ulong elapsedTicks = microTick >= _radialLastCarveGrassDirtyTick
                    ? microTick - _radialLastCarveGrassDirtyTick
                    : 30UL;
                bool strideElapsed = elapsedTicks >= 30UL;
                bool batchThresholdElapsed = _radialCarvedSinceGrassDirty >= 24 && elapsedTicks >= 10UL;
                bool ringFinishedSettled = _radialStreamRingComplete && elapsedTicks >= 8UL;
                if (_radialLastCarveGrassDirtyTick == 0UL || strideElapsed || batchThresholdElapsed || ringFinishedSettled)
                {
                    _grassAndDetailDirty = true;
                    _radialGrassDirty0 = true;
                    _radialGrassDirty1 = true;
                    _radialGrassDirty2 = true;
                    _radialCarveGrassPending = false;
                    _radialCarvedSinceGrassDirty = 0;
                    _radialLastCarveGrassDirtyTick = microTick;
                    RevalidateRadialFloraGroundOnWorkerUnsafe(_radialHollowLoop.PlayerBody.Position);
                }
            }

            if (waterReq || _lastRadialErosionReceipt.MutatedWorld)
            {
                _radialFluidUpdateDivider = 0;
            }
            StepRadialSunAndLowlandMistOnWorkerUnsafe(microTick, teleportedThisTick, in summary);
            CopyRadialSnapshotUnsafe(microTick);

            if (_radialHollowMeshDirty)
            {
                int remeshBudget = teleportedThisTick ? RadialTeleportMaxRemeshChunks : RadialMaxRemeshChunksPerTick;
                workerRemeshBatchCount = PrepareWorkerRadialRemeshBatchUnsafe(remeshBudget, out workerMesher);
            }
        }

        if (workerRemeshBatchCount > 0 && workerMesher != null)
        {
            ExecuteWorkerRadialRemeshBatchOutsideLock(workerMesher, workerRemeshBatchCount);
        }
    }

    /// <summary>
    /// Overworld surface &amp; subterranean <see cref="FluidSlurryErosionEngine"/> routing hook (0B steady-state GC).
    /// Bridges <see cref="_fluvialHydrologyEngine"/> and <see cref="_voxelWorld"/> through <see cref="HollowSphereErosion"/>
    /// so surface streams carve fractally through soil -&gt; clay -&gt; caves/bedrock.
    /// </summary>
    private HollowErosionStepReceipt StepOverworldSlurryErosionUnsafe(ulong microTick, float dtSeconds)
    {
        if (_voxelWorld == null || !_fluvialGridInitialized)
        {
            return default;
        }

        HollowErosionStepReceipt receipt = HollowSphereErosion.StepOverworldErosion(
            _voxelWorld,
            _fluvialHydrologyEngine,
            _fluvialSampleOriginX,
            _fluvialSampleOriginY,
            _fluvialSampleOriginZ,
            _overworldErosionWorkspace,
            microTick,
            _heroKinematicBody.Position,
            _config.Seed,
            dtSeconds,
            particleRadiusMeters: 0.0001f,
            maxReachesPerTick: 6);

        _fluvialSlurrySample = _overworldErosionWorkspace.RepresentativeSample;
        _fluvialSlurryTelemetry = _overworldErosionWorkspace.CumulativeTelemetry;
        if (receipt.MutatedWorld)
        {
            RequestRemesh(RemeshWriter.HydrologySync);
        }
        return receipt;
    }

    private void PublishRadialHeroPoseSnapshotUnsafe(ulong microTick)
    {
        if (_radialHollowLoop == null) return;
        RadialBodyState playerBody = _radialHollowLoop.PlayerBody;
        lock (_radialSnapshotLock)
        {
            _radialFlyingMountSnapshot = _radialHollowLoop.FlyingMount;
            _radialHollowSnapshot.LastTick = microTick;
            _radialHollowSnapshot.PlayerBody = playerBody;
        }
    }

    private void CopyRadialSnapshotUnsafe(ulong microTick)
    {
        if (_radialHollowLoop == null) return;

        RadialBodyState playerBody = _radialHollowLoop.PlayerBody;
        DragonSunSample sunSample = _radialHollowLoop.DragonSun.EvaluateSurface(playerBody.Position, playerBody.Up, microTick);
        var entities = _radialHollowLoop.Entities;
        int count = Math.Min(entities.Length, _radialEntitiesSnapshot.Length);

        // Refresh visible fluid sample every 24 ticks (2.5 Hz) into _radialFluidSnapshot before locking snapshot handoff
        if ((_radialFluidUpdateDivider++ % 24) == 0)
        {
            SampleRadialFluidCellsUnsafe();
        }

        lock (_radialSnapshotLock)
        {
            _radialFlyingMountSnapshot = _radialHollowLoop.FlyingMount;
            _radialSunVisualSnapshot = _radialSunVisualWorker;
            _radialMistShockwaveSnapshot = _radialMistShockwaveWorker;
            for (int i = 0; i < count; i++)
            {
                _radialEntitiesSnapshot[i] = entities[i];
            }

            _radialHollowSnapshot = new RadialHollowSnapshotState
            {
                LastTick = microTick,
                PlayerBody = playerBody,
                PlayerSun = sunSample,
                Summary = new HollowEarthTickSummary(
                    microTickIndex: microTick,
                    stateHash: 0UL,
                    minedSuccess: 0,
                    placedSuccess: 0,
                    strikeSuccess: 0,
                    caveInTriggered: 0,
                    caveInCount: _radialHollowLoop.TotalCaveInsTriggered,
                    aliveGrazers: CountAliveByRole(entities, HollowEarthEntityRole.ManaGrazer) +
                                  CountAliveByRole(entities, HollowEarthEntityRole.ManaTitanGrazer),
                    alivePredators: CountAliveByRole(entities, HollowEarthEntityRole.Predator) +
                                    CountAliveByRole(entities, HollowEarthEntityRole.AbyssalManaWyrm) +
                                    CountAliveByRole(entities, HollowEarthEntityRole.LuminousStalker),
                    totalWaterVolume: _radialHollowLoop.FluidSimulator.TotalWaterVolume,
                    maxFluidPressureKPa: _radialHollowLoop.FluidSimulator.MaxPressureHeadObserved,
                    playerSunDot: sunSample.SunDot,
                    playerSunClassification: sunSample.Classification),
                EntityCount = count
            };
        }
    }

    private static int CountAliveByRole(ReadOnlySpan<HollowEarthEntityState> entities, HollowEarthEntityRole role)
    {
        int total = 0;
        for (int i = 0; i < entities.Length; i++)
        {
            if (entities[i].Alive != 0 && entities[i].Role == role) total++;
        }
        return total;
    }

    private void SampleRadialFluidCellsUnsafe()
    {
        if (_radialHollowLoop == null) return;
        var sim = _radialHollowLoop.FluidSimulator;
        SVector3 playerPos = _radialHollowLoop.PlayerBody.Position;
        bool playerMovedEnough = float.IsNaN(_radialLastFluidSamplePos.X) ||
            SVector3.DistanceSquared(playerPos, _radialLastFluidSamplePos) >= 36.0f;
        if (sim.ActiveCellCount <= 0 && !playerMovedEnough)
        {
            return;
        }

        _radialLastFluidSamplePos = playerPos;
        _radialFluidSnapshot.Clear();

        int collected = sim.CollectActiveFluidCells(playerPos, maxRadiusMeters: 56.0f, _radialActiveFluidSampleScratch.AsSpan());
        for (int i = 0; i < collected; i++)
        {
            ref readonly RadialActiveFluidCellSample sample = ref _radialActiveFluidSampleScratch[i];
            _radialFluidSnapshot.Add(new RadialFluidRenderCell(sample.WorldX, sample.WorldY, sample.WorldZ, sample.WaterDepth));
        }
    }

    /// <summary>
    /// Physics-process hook for <c>--radial-hollow-earth</c>: captures radial WASD+Space intent and
    /// syncs the authoritative <see cref="RadialBodyState"/> to <see cref="CameraController"/>.
    /// </summary>
    private void StepRadialHollowEarthHeroPhysics()
    {
        if (!IsRadialHollowEarthActive || _cameraController == null) return;

        RadialHollowSnapshotState snap;
        RadialDragonSunVisualState sunSnap;
        RadialLowlandMistSnapshotState mistSnap;
        lock (_radialSnapshotLock)
        {
            snap = _radialHollowSnapshot;
            sunSnap = _radialSunVisualSnapshot;
            mistSnap = _radialMistShockwaveSnapshot;
        }

        if (!_isPaused && (!_autoCaptureRadialHollowEarthProof || _autoCaptureRadialFlightDigProof))
        {
            RadialInput input = _cameraController.GetRadialInputIntent(in snap.PlayerBody);
            bool rawJumpHeld = input.Jump;
            var sj = GetHeroSuperJumpState();
            if (sj.IsActive &&
                !snap.PlayerBody.IsInWater &&
                !_cameraController.IsFlyingMountActive &&
                rawJumpHeld &&
                (snap.PlayerBody.IsGrounded || sj.IsCharging))
            {
                input = new RadialInput(
                    input.MoveDirection,
                    jump: false,
                    input.MoveSpeed,
                    input.JumpSpeed,
                    input.TerminalVelocity);
            }

            GVector3 gFwd = _cameraController.RadialForward;
            SVector3 camFwd = new SVector3(gFwd.X, gFwd.Y, gFwd.Z);
            lock (_radialInputLock)
            {
                _radialPendingMoveInput = input;
                _radialPendingJumpHeld = rawJumpHeld;
                if (camFwd.LengthSquared() > 1e-6f)
                    _radialQueuedAimDir = camFwd;
            }
        }
        else
        {
            lock (_radialInputLock)
            {
                _radialPendingMoveInput = RadialInput.Idle;
                _radialPendingJumpHeld = false;
            }
        }

        _cameraController.ApplyAuthoritativeRadialBody(in snap.PlayerBody, snap.LastTick);
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: snap.PlayerBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = snap.PlayerBody.Velocity,
            Flags = snap.PlayerBody.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None
        };
        SyncTreePhenologyPresentationUnsafe();
        SyncRadialDragonSunAndLowlandMistPresentationUnsafe(in snap, in sunSnap, in mistSnap);
    }

    private float ComputeRadialDragonSunCoreRadius()
    {
        if (_radialHollowConfig.InnerRadius >= 1500.0f)
        {
            float refRadius = _radialHollowLoop?.DragonSun.Config.ReferenceRadius ?? 1000.0f;
            return Math.Clamp(refRadius, 120.0f, _radialHollowConfig.InnerRadius * 0.35f);
        }
        float sunMeshScale = _radialHollowConfig.InnerRadius > 160.0f
            ? Math.Clamp(_radialHollowConfig.InnerRadius / 56.0f, 1.0f, 48.0f)
            : 1.0f;
        return 1.65f * sunMeshScale;
    }

    private void StepRadialSunAndLowlandMistOnWorkerUnsafe(ulong microTick, bool resetRings, in HollowEarthTickSummary summary)
    {
        if (_radialHollowLoop == null) return;

        DragonSunLighting sun = _radialHollowLoop.DragonSun;
        float timeSec = microTick * Chimera.Core.Common.SimulationConstants.FixedMicroDeltaTime;
        float solarPulse01 = sun.EvaluateSolarPulse01(microTick);

        ulong seedHash = HollowEarthSeedMirror.SplitMix64(sun.Config.Seed ^ 0x51A9E7D3B4C2019FUL);
        float seedPhaseRad = ((seedHash & 0xFFFFFFUL) / (float)0x1000000UL) * MathF.Tau;

        RadialBodyState playerBody = _radialHollowLoop.PlayerBody;
        SVector3 activePos = _radialHollowLoop.IsRidingFlyingMount
            ? _radialHollowLoop.FlyingMount.Position
            : playerBody.Position;
        SVector3 activeVel = _radialHollowLoop.IsRidingFlyingMount
            ? _radialHollowLoop.FlyingMount.Velocity
            : playerBody.Velocity;

        DragonSunSample sunSample = sun.EvaluateSurface(activePos, playerBody.Up, microTick);

        // Delegate Dragon Sun sunspot, flare, and proximity boost state to Core DragonSunLighting (0-byte GC).
        Span<SunspotSample> sunspots = stackalloc SunspotSample[DragonSunLighting.MaxSunspots];
        Span<SolarFlareArc> flares = stackalloc SolarFlareArc[DragonSunLighting.MaxSolarFlares];
        DragonSunPhenomenaSummary phenomena = sun.EvaluateSolarPhenomena(
            microTick,
            sunSample.DistanceToSun,
            sunspots,
            flares,
            out _,
            out _);

        float proximityBoost = phenomena.ProximityBoostFactor; // 1.0 far -> 3.5 close
        float proximity01 = Math.Clamp((proximityBoost - 1.0f) / 2.5f, 0.0f, 1.0f);
        float flareReach = 0.80f + (0.40f * solarPulse01) + (0.62f * (proximityBoost - 1.0f));
        float flareActivity01 = Math.Clamp(0.42f + (0.30f * solarPulse01) + (0.38f * phenomena.PeakFlareIntensity), 0.30f, 1.55f);

        _radialSunVisualWorker = new RadialDragonSunVisualState
        {
            SunTimeSec = timeSec,
            SolarPulse01 = solarPulse01,
            SeedPhaseRad = seedPhaseRad,
            SunspotDrift = timeSec * 0.24f,
            PlayerProximity01 = proximity01,
            FlareReach = flareReach,
            FlareActivity01 = flareActivity01
        };

        // Delegate lowland/swamp mist shockwave rings to Core LowlandMistShockwaveEngine (0-byte steady-state GC).
        if (resetRings ||
            _radialLowlandMistEngine == null ||
            _radialLowlandMistEngine.Config.Seed != _radialHollowConfig.Seed)
        {
            bool isLargeScale = _radialHollowConfig.InnerRadius >= 1500.0f;
            var mistConfig = new LowlandMistConfig(
                seed: _radialHollowConfig.Seed,
                seaLevelElevation: 0.0f,
                basinElevationCeiling: 28.0f,
                mistCeilingHeightMeters: 22.0f,
                baseMistDensity: 0.88f,
                shockwaveTriggerSpeedMs: 2.0f,
                dashImpulseThresholdMs: 2.4f,
                shockwaveEmitCooldownTicks: 10u,
                ringInitialRadiusMeters: 1.5f,
                ringMaxRadiusMeters: isLargeScale ? 68.0f : 36.0f,
                ringBaseExpansionSpeedMs: isLargeScale ? 18.0f : 12.0f,
                ringBandHalfWidthMeters: 4.5f,
                ringLifetimeSeconds: 3.2f);
            _radialLowlandMistEngine = new LowlandMistShockwaveEngine(in mistConfig);
            _mistPrevWasGrounded = playerBody.IsGrounded;
        }

        SVector3 center = _radialHollowConfig.SphereCenter;
        SVector3 radialOffset = activePos - center;
        float radialDist = radialOffset.Length();
        SVector3 radialDir = radialDist > 1e-4f ? radialOffset / radialDist : -SVector3.UnitY;
        SVector3 radialUp = -radialDir;
        float waterTableR = _radialHollowConfig.InnerRadius + 0.35f;
        float heightAboveSea = waterTableR - radialDist;

        bool inOrAboveMistBand = heightAboveSea >= -10.0f && heightAboveSea <= 58.0f;
        bool landedThisTick = playerBody.IsGrounded && !_mistPrevWasGrounded;
        _mistPrevWasGrounded = playerBody.IsGrounded;
        bool fluxImpulse = summary.CaveInTriggered != 0 || summary.StrikeSuccess != 0;

        SVector3 mistSurfaceOrigin = center + (radialDir * (waterTableR - Math.Clamp(heightAboveSea, 0.0f, 12.0f)));
        SVector3 mistStepVel = inOrAboveMistBand ? activeVel : SVector3.Zero;
        bool burst = (inOrAboveMistBand && landedThisTick) || (fluxImpulse && heightAboveSea <= 90.0f);
        _radialLowlandMistEngine.Step(microTick, mistSurfaceOrigin, mistStepVel, radialUp, forceShockwaveBurst: burst);

        Span<MistShockwaveRing> activeRings = stackalloc MistShockwaveRing[LowlandMistShockwaveState.MaxShockwaveRings];
        int ringCount = _radialLowlandMistEngine.CopyActiveRings(activeRings);

        // Select up to the 4 freshest active shockwave rings (largest RingId) without allocating.
        Span<int> topIndices = stackalloc int[4];
        Span<int> topIds = stackalloc int[4];
        for (int k = 0; k < 4; k++)
        {
            topIndices[k] = -1;
            topIds[k] = int.MinValue;
        }

        for (int i = 0; i < ringCount; i++)
        {
            int id = activeRings[i].RingId;
            for (int k = 0; k < 4; k++)
            {
                if (id > topIds[k])
                {
                    for (int s = 3; s > k; s--)
                    {
                        topIds[s] = topIds[s - 1];
                        topIndices[s] = topIndices[s - 1];
                    }
                    topIds[k] = id;
                    topIndices[k] = i;
                    break;
                }
            }
        }

        _radialMistShockwaveWorker = new RadialLowlandMistSnapshotState
        {
            MistTimeSec = timeSec,
            SunPulse01 = solarPulse01,
            Ring0 = topIndices[0] >= 0 ? PackCoreMistRing(in activeRings[topIndices[0]]) : new SVector4(0.0f, 0.0f, 0.0f, -1.0f),
            Ring1 = topIndices[1] >= 0 ? PackCoreMistRing(in activeRings[topIndices[1]]) : new SVector4(0.0f, 0.0f, 0.0f, -1.0f),
            Ring2 = topIndices[2] >= 0 ? PackCoreMistRing(in activeRings[topIndices[2]]) : new SVector4(0.0f, 0.0f, 0.0f, -1.0f),
            Ring3 = topIndices[3] >= 0 ? PackCoreMistRing(in activeRings[topIndices[3]]) : new SVector4(0.0f, 0.0f, 0.0f, -1.0f),
            Meta0 = topIndices[0] >= 0 ? PackCoreMistMeta(in activeRings[topIndices[0]]) : SVector4.Zero,
            Meta1 = topIndices[1] >= 0 ? PackCoreMistMeta(in activeRings[topIndices[1]]) : SVector4.Zero,
            Meta2 = topIndices[2] >= 0 ? PackCoreMistMeta(in activeRings[topIndices[2]]) : SVector4.Zero,
            Meta3 = topIndices[3] >= 0 ? PackCoreMistMeta(in activeRings[topIndices[3]]) : SVector4.Zero
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStepCoreMist(float e0, float e1, float x)
    {
        if (e1 <= e0) return x >= e0 ? 1.0f : 0.0f;
        float t = Math.Clamp((x - e0) / (e1 - e0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SVector4 PackCoreMistRing(in MistShockwaveRing r) =>
        r.IsActive
            ? new SVector4(r.Origin.X, r.Origin.Y, r.Origin.Z, r.CurrentRadiusMeters)
            : new SVector4(0.0f, 0.0f, 0.0f, -1.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SVector4 PackCoreMistMeta(in MistShockwaveRing r)
    {
        if (!r.IsActive) return SVector4.Zero;
        float ageFrac = Math.Clamp(r.AgeSeconds / MathF.Max(1e-4f, r.MaxAgeSeconds), 0.0f, 1.0f);
        float radiusFrac = Math.Clamp(r.CurrentRadiusMeters / MathF.Max(1e-4f, r.MaxRadiusMeters), 0.0f, 1.0f);
        float lifeFade = (1.0f - SmoothStepCoreMist(0.35f, 1.0f, ageFrac)) * (1.0f - SmoothStepCoreMist(0.70f, 1.0f, radiusFrac));
        return new SVector4(r.Strength01 * lifeFade, r.BandHalfWidthMeters, r.MaxRadiusMeters, 1.0f);
    }

    private void SyncRadialDragonSunAndLowlandMistPresentationUnsafe(
        in RadialHollowSnapshotState snap,
        in RadialDragonSunVisualState sunSnap,
        in RadialLowlandMistSnapshotState mistSnap)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;

        float sunCoreRadius = ComputeRadialDragonSunCoreRadius();
        SVector3 sc = _radialHollowConfig.SphereCenter;
        GVector3 gCenter = new(sc.X, sc.Y, sc.Z);

        // 1. Upgrade Dragon Sun Core photosphere shader once per mesh instance (moving sunspots + granulation)
        if (_radialDragonSunCoreMesh != null && IsInstanceValid(_radialDragonSunCoreMesh))
        {
            ulong curId = _radialDragonSunCoreMesh.GetInstanceId();
            if (curId != _radialDragonSunCoreUpgradedInstanceId || _radialDragonSunPhotosphereMat == null)
            {
                _radialDragonSunPhotosphereMat = CreateRadialDragonSunPhotosphereShaderMaterial(sunSnap.SeedPhaseRad);
                _radialDragonSunCoreMesh.MaterialOverride = _radialDragonSunPhotosphereMat;
                _radialDragonSunCoreUpgradedInstanceId = curId;
            }
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformSunTimeSec, sunSnap.SunTimeSec);
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformSunPulse, sunSnap.SolarPulse01);
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformSunSeedPhase, sunSnap.SeedPhaseRad);
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformSunspotDrift, sunSnap.SunspotDrift);
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformPlayerProximity, sunSnap.PlayerProximity01);
            _radialDragonSunPhotosphereMat.SetShaderParameter(UniformFlareActivity, sunSnap.FlareActivity01);
        }

        // 2. Ensure & sync Dragon Sun Aetheric Solar Flares (warping loops + detaching drifting wisps)
        bool needRebuildFlares = _radialDragonSunFlaresMesh == null ||
            !IsInstanceValid(_radialDragonSunFlaresMesh) ||
            _radialDragonSunFlareBuiltSeed != _radialHollowConfig.Seed ||
            MathF.Abs(_radialDragonSunFlareBuiltRadius - sunCoreRadius) > 0.1f;
        if (needRebuildFlares)
        {
            if (_radialDragonSunFlaresMesh != null && IsInstanceValid(_radialDragonSunFlaresMesh))
            {
                _radialDragonSunFlaresMesh.QueueFree();
            }
            _radialDragonSunFlareMat = CreateRadialDragonSunSolarFlareShaderMaterial(sunCoreRadius);
            _radialDragonSunFlaresMesh = new MeshInstance3D
            {
                Name = "RadialDragonSunSolarFlares",
                Position = gCenter,
                Mesh = BuildProceduralRadialDragonSunFlareMesh(sunCoreRadius, _radialHollowConfig.Seed),
                MaterialOverride = _radialDragonSunFlareMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(_radialDragonSunFlaresMesh);
            _radialDragonSunFlareBuiltSeed = _radialHollowConfig.Seed;
            _radialDragonSunFlareBuiltRadius = sunCoreRadius;
        }
        if (_radialDragonSunFlareMat != null)
        {
            _radialDragonSunFlareMat.SetShaderParameter(UniformSunTimeSec, sunSnap.SunTimeSec);
            _radialDragonSunFlareMat.SetShaderParameter(UniformSunPulse, sunSnap.SolarPulse01);
            _radialDragonSunFlareMat.SetShaderParameter(UniformSunSeedPhase, sunSnap.SeedPhaseRad);
            _radialDragonSunFlareMat.SetShaderParameter(UniformPlayerProximity, sunSnap.PlayerProximity01);
            _radialDragonSunFlareMat.SetShaderParameter(UniformFlareReach, sunSnap.FlareReach);
            _radialDragonSunFlareMat.SetShaderParameter(UniformFlareActivity, sunSnap.FlareActivity01);
            _radialDragonSunFlareMat.SetShaderParameter(UniformSunCoreRadius, sunCoreRadius);
        }

        // 3. Ensure & sync Rolling Low-Land / Swamp Mist Blanket quadrants + shockwave dispersion uniforms
        ulong rootId = _radialHollowRoot.GetInstanceId();
        bool needRebuildMist = _radialLowlandMistMaterial == null ||
            _radialLowlandMistBuiltRootId != rootId ||
            _radialLowlandMistBuiltSeed != _radialHollowConfig.Seed ||
            MathF.Abs(_radialLowlandMistBuiltInnerR - _radialHollowConfig.InnerRadius) > 0.5f;
        if (needRebuildMist)
        {
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                if (_radialLowlandMistQuadrants[q] != null && IsInstanceValid(_radialLowlandMistQuadrants[q]))
                {
                    _radialLowlandMistQuadrants[q]!.QueueFree();
                }
                _radialLowlandMistQuadrants[q] = null;
            }
            _radialLowlandMistMaterial = CreateRadialLowlandMistBlanketShaderMaterial(in _radialHollowConfig);
            int mistFaceSegs = _radialHollowConfig.InnerRadius >= 1500.0f ? 72 : 48;
            var mistQuadMeshes = new ArrayMesh?[RadialShellQuadrantCount];
            BuildProceduralRadialLowlandMistBlanketQuadrants(
                in _radialHollowConfig,
                faceSegs: mistFaceSegs,
                mistQuadMeshes,
                _radialLowlandMistQuadCenters,
                _radialLowlandMistQuadRadii);
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                if (mistQuadMeshes[q] == null) continue;
                var qInst = new MeshInstance3D
                {
                    Name = $"RadialHollowLowlandMist_Q{q}",
                    Position = gCenter,
                    Mesh = mistQuadMeshes[q],
                    MaterialOverride = _radialLowlandMistMaterial,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _radialHollowRoot.AddChild(qInst);
                _radialLowlandMistQuadrants[q] = qInst;
            }
            _radialLowlandMistBuiltRootId = rootId;
            _radialLowlandMistBuiltSeed = _radialHollowConfig.Seed;
            _radialLowlandMistBuiltInnerR = _radialHollowConfig.InnerRadius;
        }

        if (_radialLowlandMistMaterial != null)
        {
            _radialLowlandMistMaterial.SetShaderParameter(
                UniformPlayerPos,
                new GVector3(snap.PlayerBody.Position.X, snap.PlayerBody.Position.Y, snap.PlayerBody.Position.Z));
            _radialLowlandMistMaterial.SetShaderParameter(UniformSunPulse, mistSnap.SunPulse01);
            _radialLowlandMistMaterial.SetShaderParameter(UniformMistTimeSec, mistSnap.MistTimeSec);
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveRing0, new global::Godot.Vector4(mistSnap.Ring0.X, mistSnap.Ring0.Y, mistSnap.Ring0.Z, mistSnap.Ring0.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveRing1, new global::Godot.Vector4(mistSnap.Ring1.X, mistSnap.Ring1.Y, mistSnap.Ring1.Z, mistSnap.Ring1.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveRing2, new global::Godot.Vector4(mistSnap.Ring2.X, mistSnap.Ring2.Y, mistSnap.Ring2.Z, mistSnap.Ring2.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveRing3, new global::Godot.Vector4(mistSnap.Ring3.X, mistSnap.Ring3.Y, mistSnap.Ring3.Z, mistSnap.Ring3.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveMeta0, new global::Godot.Vector4(mistSnap.Meta0.X, mistSnap.Meta0.Y, mistSnap.Meta0.Z, mistSnap.Meta0.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveMeta1, new global::Godot.Vector4(mistSnap.Meta1.X, mistSnap.Meta1.Y, mistSnap.Meta1.Z, mistSnap.Meta1.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveMeta2, new global::Godot.Vector4(mistSnap.Meta2.X, mistSnap.Meta2.Y, mistSnap.Meta2.Z, mistSnap.Meta2.W));
            _radialLowlandMistMaterial.SetShaderParameter(UniformShockwaveMeta3, new global::Godot.Vector4(mistSnap.Meta3.X, mistSnap.Meta3.Y, mistSnap.Meta3.Z, mistSnap.Meta3.W));
        }

        Camera3D? cam = _cameraController?.Camera ?? GetViewport()?.GetCamera3D();
        if (cam != null)
        {
            Span<Plane> frustum = stackalloc Plane[5];
            ExtractZeroAllocFrustumPlanes(cam, frustum);
            GVector3 gCamPos = cam.GlobalPosition;
            SVector3 camPos = new(gCamPos.X, gCamPos.Y, gCamPos.Z);
            for (int q = 0; q < RadialShellQuadrantCount; q++)
            {
                MeshInstance3D? mistInst = _radialLowlandMistQuadrants[q];
                if (mistInst == null || !IsInstanceValid(mistInst)) continue;
                bool vis = IsShellQuadrantVisible(camPos, _radialLowlandMistQuadCenters[q], _radialLowlandMistQuadRadii[q], frustum);
                if (mistInst.Visible != vis) mistInst.Visible = vis;
            }
        }
    }
}
