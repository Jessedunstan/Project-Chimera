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
        lock (_radialSnapshotLock)
        {
            snap = _radialHollowSnapshot;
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
    }
}
